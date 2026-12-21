using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.IO.Compression;
namespace SkillManager;

record Publication(string Index,string Skill,string Summary,string Bundle,string Digest,string[] Files){
    public string Address=>Index+"#"+Skill;
    public string Type=>Bundle==""?"files":"archive";
}
sealed partial class Engine{
    static readonly HttpClient viaSystemProxy=new(new SocketsHttpHandler{UseProxy=true,UseCookies=false,AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(20),DefaultRequestHeaders={{"User-Agent","SkillManager-Desktop/1.2.1"}}};
    static readonly HttpClient publishers=new(new SocketsHttpHandler{
        UseProxy=false,UseCookies=false,AllowAutoRedirect=false,PooledConnectionLifetime=TimeSpan.FromMinutes(3),
        ConnectCallback=async (ctx,ct)=>{
            var dst=ctx.DnsEndPoint;
            Require(PublicSite(dst.Host)&&dst.Port==443);
            var ips=(await Dns.GetHostAddressesAsync(dst.Host,ct)).Where(PublicIp).OrderBy(ip=>ip.AddressFamily==AddressFamily.InterNetwork?0:1);
            foreach(var ip in ips.Take(4)){
                var s=new Socket(ip.AddressFamily,SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
                try{await s.ConnectAsync(ip,443,ct);return new NetworkStream(s,true);}
                catch(SocketException){s.Dispose();}
                catch{s.Dispose();throw;}
            }
            throw new IOException(T("无法连接公开发布站点","No accessible public endpoint"));
        }
    }){Timeout=TimeSpan.FromSeconds(20),DefaultRequestHeaders={{"User-Agent","SkillManager-Desktop/1.2.1"}}};
    internal static bool PublicIp(IPAddress ip){
        if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
        byte[] b=ip.GetAddressBytes();
        if(b.Length==16)return (b[0]&224)==32&&!(b[0]==32&&(b[1]==2||b[1]==1&&b[2]<2));
        return b[0] is not (0 or 10 or 127)&&b[0]<224&&!(b[0]==169&&b[1]==254||b[0]==192&&b[1] is 0 or 168||b[0]==172&&b[1] is >=16 and <=31||
            b[0]==100&&b[1] is >=64 and <=127||b[0]==198&&b[1] is 18 or 19);
    }
    public static bool PublicSite(string host)=>host.Length<=253&&Uri.CheckHostName(host)==UriHostNameType.Dns&&
        Regex.IsMatch(host,@"^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$",RegexOptions.IgnoreCase)&&
        !Regex.IsMatch(host,@"\.(?:localhost|local|internal|invalid|test|lan|home|arpa)$",RegexOptions.IgnoreCase);
    public static bool PublicationLink(string address,out string index,out string name){
        var m=Regex.Match(address,@"^(https://([^/:?#]+)/\.well-known/(?:agent-skills|skills)/index\.json)#([a-zA-Z0-9_.-]+)$");
        index=m.Groups[1].Value;name=m.Groups[3].Value;
        return m.Success&&PublicSite(m.Groups[2].Value)&&SafeName(name);
    }
    static async Task<byte[]> ReadSite(string url,int max,CancellationToken ct){
        var uri=new Uri(url);
        Require(uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo==""&&uri.Fragment==""&&PublicSite(uri.Host));
        // With a configured proxy the proxy resolves the origin, including local DNS tunnel mappings.
        var proxy=HttpClient.DefaultProxy;
        bool proxied=!proxy.IsBypassed(uri)&&proxy.GetProxy(uri) is Uri hop&&hop!=uri;
        return await GetRemote(url,ct,max,proxied?viaSystemProxy:publishers);
    }
    internal static Publication ParsePublication(string index,string name,JsonElement doc){
        Require(PublicationLink(index+"#"+name,out _,out _));
        var list=J(doc,"skills");
        Require(list.ValueKind==JsonValueKind.Array&&list.GetArrayLength()<=15000);
        var rows=list.EnumerateArray().Where(x=>Same(Str(x,"name"),name)).Take(2).ToArray();
        Require(rows.Length==1,T("发布目录没有唯一匹配的技能","Expected one matching skill in the directory"));
        var row=rows[0];
        string summary=ShortText(Str(row,"description")),url=Str(row,"url"),hash=Str(row,"digest");
        if(Str(row,"type")=="archive"||url!=""){
            var host=new Uri(index);var file=new Uri(host,url);
            Require(file.Scheme=="https"&&file.IsDefaultPort&&file.Host==host.Host&&file.UserInfo==""&&file.Fragment==""&&
                file.AbsolutePath.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(hash,@"^sha256:[a-fA-F0-9]{64}$"),
                T("压缩包必须同站发布，并提供 SHA-256","Expected a same-site ZIP and SHA-256 digest"));
            return new(index,name,summary,file.AbsoluteUri,hash[7..],[]);
        }
        var items=J(row,"files");Require(items.ValueKind==JsonValueKind.Array&&items.GetArrayLength() is >0 and <=512);
        var files=items.EnumerateArray().Select(x=>x.GetString()??"").ToArray();
        Require(files.Contains("SKILL.md")&&files.Distinct(StringComparer.OrdinalIgnoreCase).Count()==files.Length);
        foreach(string file in files){
            Require(file.Length<=320&&!file.Any(char.IsControl)&&file.IndexOfAny(['?','#','%','*','"','<','>','|'])<0);
            Child(Path.GetTempPath(),file);
        }
        return new(index,name,summary,"","",files);
    }
    static async Task<Publication> ReadPublication(string index,string name,CancellationToken ct){
        var bytes=await ReadSite(index,5000000,ct);
        return ParsePublication(index,name,JsonSerializer.Deserialize<JsonElement>(bytes));
    }
    public static async Task<Publication> Discover(Offer o,CancellationToken ct){
        Require(o.Website&&SafeName(o.Slug));
        foreach(var segment in new[]{"agent-skills","skills"}){
            try{return await ReadPublication($"https://{o.Repo}/.well-known/{segment}/index.json",o.Slug,ct);}
            catch(Exception)when(segment=="agent-skills"&&!ct.IsCancellationRequested){}
        }
        throw new IOException("No source");
    }
    internal static void VerifyBundle(Publication pub,byte[] data){
        Require(Same(Convert.ToHexString(SHA256.HashData(data)),pub.Digest),T("压缩包校验失败，已停止","Package digest mismatch"));
    }
    async Task<string> PullSite(Publication pub,CancellationToken ct){
        string dir=Work();
        if(pub.Bundle!=""){
            byte[] bytes=await ReadSite(pub.Bundle,50000000,ct);
            VerifyBundle(pub,bytes);
            using var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
            string prefix=zip.GetEntry("SKILL.md")!=null?"":pub.Skill+"/";
            Require(zip.GetEntry(prefix+"SKILL.md")!=null&&zip.Entries.Count<=4000);
            Extract(zip,dir,prefix);
        }else{
            string root=new Uri(new Uri(pub.Index),U(pub.Skill)+"/").AbsoluteUri;long total=0;
            await Parallel.ForEachAsync(pub.Files,new ParallelOptions{CancellationToken=ct,MaxDegreeOfParallelism=4},async(file,token)=>{
                string url=root+string.Join('/',file.Split('/').Select(U));
                var bytes=await ReadSite(url,12000000,token);
                Require(Interlocked.Add(ref total,bytes.Length)<=80000000);
                string path=Child(dir,file);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
                await output.WriteAsync(bytes,token);
            });
        }
        ct.ThrowIfCancellationRequested();
        Require(Same(Library.Header(dir).name,pub.Skill),T("发布目录与技能名称不符","Directory and SKILL.md names differ"));
        return dir;
    }
}
