using System.IO.Compression;
using System.Net.Http;
namespace SkillManager;

sealed partial class Engine {
    static readonly HttpClient client=new(){Timeout=TimeSpan.FromSeconds(65),DefaultRequestHeaders={{"User-Agent","SkillManager-Desktop/1.2.3"}}};
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> archives=new();
    public static string Repo(string source){
        var m=Regex.Match(source.Trim(),@"^https://github\.com/([A-Za-z0-9_-]+/[A-Za-z0-9_.-]+?)(?:\.git)?/?$",RegexOptions.IgnoreCase);
        Require(m.Success&&!m.Groups[1].Value.EndsWith("/.."),T("请填写 https://github.com/作者/仓库 或本地完整路径","Enter https://github.com/owner/repo or a local path"));
        return m.Groups[1].Value;
    }
    public static void Validate(Meta m){
        if(m.Source=="")return;
        if(PublicationLink(m.Source,out _,out _))Require(m.Branch==""&&m.Folder=="",T("站点目录无需分支和子目录","Site sources need no branch or folder"));
        else if(ClawAddress(m.Source,out _,out _))Require(m.Branch==""&&m.Folder=="",T("ClawHub 来源请留空分支和子目录","Leave branch and path empty for ClawHub"));
        else if(!Path.IsPathFullyQualified(m.Source))Repo(m.Source);
        if(m.Folder!="")Child(Path.GetTempPath(),m.Folder);
        Require(Regex.IsMatch(m.Branch,@"^[\w./-]*$")&&!m.Branch.Contains(".."));
    }
    async Task<string> Download(string repo,string branch,CancellationToken token){
        string uri="https://codeload.github.com/"+repo+"/zip/"+(branch==""?"HEAD":string.Join('/',branch.Split('/').Select(Uri.EscapeDataString)));
        long limit=Same(repo,"sickn33/agentic-awesome-skills")?400000000:160000000;
        if(!archives.TryGetValue(uri,out var file)){
            ArchiveRequests++;file=Path.Combine(Temp,Guid.NewGuid()+".zip");
            using var resp=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token);
            resp.EnsureSuccessStatusCode();
            Require((resp.Content.Headers.ContentLength??0)<=limit,T("仓库归档过大","Repository archive too large"));
            await using var f=File.Create(file);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(limit>160000000?10:3));
            await using var stream=await resp.Content.ReadAsStreamAsync(timeout.Token);
            var buffer=new byte[65536];int n;
            while((n=await stream.ReadAsync(buffer,timeout.Token))>0){
                Require(f.Length+n<=limit);
                await f.WriteAsync(buffer.AsMemory(0,n),token);
            }
            archives[uri]=file;
        }
        return file;
    }
    async Task<string> Fetch(string repo,string branch,string sub,CancellationToken token){
        if(Same(repo,AwesomeRepo)&&branch==""){
            var selected=await TryAwesomeFolder(sub,token);if(selected!=null)return selected;
        }
        string file=await Download(repo,branch,token);
        using var zip=ZipFile.OpenRead(file);
        string prefix=zip.Entries[0].FullName.Split('/')[0]+"/"+(sub==""?"":sub+"/");
        string dest=Work();
        Extract(zip,dest,prefix);
        return dest;
    }
    public void ResetNet(){
        archiveFallback=false;activeRevision=null;
        foreach(var f in archives.Values)if(Under(f,Temp))try{File.Delete(f);}catch(IOException){}
        archives.Clear();
    }
    public static void Reset(Entry e){
        e.Pick=false;e.Problem=e.Stage=e.Remote=e.Before=e.Hash=e.Why=e.Checked="";e.Edited=e.Ambiguous=false;
    }
    public async Task Check(Entry e,CancellationToken token){
        Reset(e);
        var m=e.M;
        Validate(m);Require(m.Source!=""&&!m.Local);
        var now=Tree(e.Dir);
        e.Before=now.Hash;
        string source;
        if(Path.IsPathFullyQualified(m.Source)){
            source=m.Folder==""?m.Source:Child(m.Source,m.Folder);
            Require(!Same(source,e.Dir)&&!Under(source,e.Dir)&&!Under(e.Dir,source));
            var local=Tree(source);string dst=Work();CopyTree(source,dst,local);source=dst;
        }else if(PublicationLink(m.Source,out string index,out string skill)){
            Require(Same(skill,e.Name));
            var live=await ReadPublication(index,skill,token);
            Require(m.PublisherId==""||m.PublisherId==live.Type,T("发布格式已变更，请核实来源","Publisher changed the package format. Verify the source."));
            source=await PullSite(live,token);
            m.PublisherId=live.Type;
        }else if(ClawAddress(m.Source,out var handle,out var slug)){
            var live=await PullClaw(handle,slug,m.PublisherId,token);
            source=live.dir;
            if(m.PublisherId=="")m.PublisherId=live.publisher;
        }else{
            var repo=Repo(m.Source);
            source=await Fetch(repo,m.Branch,m.Folder,token);
            if(m.Baseline==""&&Regex.IsMatch(m.Commit,@"^[a-fA-F0-9]{40}$")){
                try{m.Baseline=Tree(await Fetch(repo,m.Commit,m.Folder,token)).Hash;}
                catch(Exception ex)when(!token.IsCancellationRequested){Log("BASELINE "+ex.Message);}
            }
        }
        token.ThrowIfCancellationRequested();
        AdaptStage(e,source,now);
        var remote=Tree(source);
        var (name,_,ver)=Library.Header(source);
        Require(Same(name,e.Name),
            T("来源名称不一致，请核对 ","Different skill name. Verify source ")+name);
        bool cacheOnly=CacheOnly(now,remote);
        e.Hash=ver;e.Remote=cacheOnly?e.Before:remote.Hash;e.Stage=source;
        if(e.Remote==e.Before)m.Baseline=e.Before;
        e.Ambiguous=m.Baseline==""||now.Files.Keys.Except(remote.Files.Keys).Any();
        e.Edited=!e.Ambiguous&&e.Before!=m.Baseline;
        e.Checked=DateTime.Now.ToString("g");
        e.Why=string.Format(T("新增 {0}   修改 {1}   删除 {2}","Added {0}   Changed {1}   Removed {2}"),
            remote.Files.Keys.Except(now.Files.Keys).Count(),
            remote.Files.Count(x=>now.Files.TryGetValue(x.Key,out var v)&&x.Value!=v),
            now.Files.Keys.Except(remote.Files.Keys).Count());
        if(cacheOnly)e.Why=T("仅本机 Python 缓存不同","Local Python cache only");
        Log("CHECK "+e.Name+" "+e.Why);
    }
    public void Apply(Entry e){
        Guard(e);Require(e.Ready);
        var b=Pack(e,"update",e.Before);
        Swap(e,e.Stage,e.Remote,b.Info.Hash);
        e.M.Baseline=e.Remote;e.M.Ignore="";e.M.Commit="";
        Db.Save();Log("UPDATE "+e.Dir+" "+Short(e.Remote));Reset(e);
    }
}
