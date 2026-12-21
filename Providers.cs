using System.Net;
using System.Net.Http;
using System.IO.Compression;
namespace SkillManager;

record Feed(string Key,string Label,string Branch="",string Folder="",bool Enabled=true){
    public bool Service=>Key is "skills.sh" or "ClawHub" or "GitHub";
    public bool Owner=>Key.StartsWith("clawhub:",StringComparison.Ordinal);
    public bool Builtin=>Service||Engine.Indexed(Key);
    public static List<Feed> Defaults()=>[new("skills.sh","skills.sh"),new("ClawHub","ClawHub"),new("GitHub","GitHub"),new(Engine.AwesomeRepo,Engine.AwesomeLabel),..Engine.Channels.Select(x=>new Feed(x,x))];
    public static Feed Create(string addr,string label,string branch,string folder){
        addr=addr.Trim().TrimEnd('/');branch=branch.Trim();folder=folder.Trim().Trim('/');label=label.Trim();
        string key;
        var claw=Regex.Match(addr,@"^https://clawhub\.ai/@?([A-Za-z0-9][\w.-]{0,80})$",RegexOptions.IgnoreCase);
        if(claw.Success){
            key="clawhub:"+claw.Groups[1].Value;
            if(branch!=""||folder!="")throw new ArgumentException(T("作者来源不需要分支和目录","No branch or folder for author feeds"));
        }else{
            key=Engine.Repo(addr.Contains("://")?addr:"https://github.com/"+addr);
            if(!Engine.ValidRepo(key))throw new ArgumentException("owner/repo");
            Engine.Validate(new(){Source="https://github.com/"+key,Folder=folder,Branch=branch});
        }
        return new(key,label==""?key:label[..Math.Min(label.Length,64)],branch,folder);
    }
}
sealed partial class Engine {
    public List<Feed> Feeds{get{if(P.Feeds.Count==0)P.Feeds=Feed.Defaults();
        if(!P.Feeds.Any(f=>Same(f.Key,AwesomeRepo)&&f.Folder==""&&f.Branch=="")){
            P.Feeds.Add(new(AwesomeRepo,AwesomeLabel));
        }
        return P.Feeds;}}
    public static bool ValidRepo(string repo)=>Regex.IsMatch(repo??"",@"^[A-Za-z0-9_-][A-Za-z0-9_.-]{0,99}/[A-Za-z0-9_.-]{1,140}$")&&!repo!.Contains("..")&&!repo.EndsWith("/.");
    static JsonElement J(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var r)?r:default;
    static string Str(JsonElement e,string key)=>J(e,key).ValueKind==JsonValueKind.String?J(e,key).GetString()!:"";
    static long? Num(JsonElement e,string key)=>J(e,key).ValueKind==JsonValueKind.Number&&J(e,key).TryGetInt64(out var n)&&n>=0?n:null;
    static string U(string s)=>Uri.EscapeDataString(s);
    static string ShortText(string v,int n=600){v=Regex.Replace(v,@"\s+"," ").Trim();return v[..Math.Min(n,v.Length)];}
    static async Task<byte[]> GetRemote(string url,CancellationToken token,int max=5_000_000,HttpClient? transport=null){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);stop.CancelAfter(TimeSpan.FromSeconds(30));
        using var r=await (transport??client).GetAsync(url,HttpCompletionOption.ResponseHeadersRead,stop.Token);
        if(!r.IsSuccessStatusCode)throw new IOException(r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests?
            T("访问受限或达到请求限额，请稍后重试","Rate limit or access restriction. Retry later."): $"HTTP {(int)r.StatusCode}");
        Require((r.Content.Headers.ContentLength??0)<=max,T("远端响应过大","Response too large"));
        using var input=await r.Content.ReadAsStreamAsync(stop.Token);using var output=new MemoryStream();
        byte[] buf=new byte[65536];int n;
        while((n=await input.ReadAsync(buf,stop.Token))>0){Require(output.Length+n<=max);output.Write(buf,0,n);}
        return output.ToArray();
    }
    static async Task<JsonElement> Json(string url,CancellationToken token)=>JsonSerializer.Deserialize<JsonElement>(await GetRemote(url,token));
    public static bool ClawAddress(string path,out string owner,out string slug){
        var m=Regex.Match(path,@"^https://clawhub\.ai/([A-Za-z0-9_.-]+)/skills/([A-Za-z0-9_.-]+)$",RegexOptions.IgnoreCase);
        owner=m.Groups[1].Value;slug=m.Groups[2].Value;
        return m.Success&&SafeName(owner)&&SafeName(slug);
    }
    static Offer? FromClaw(JsonElement j){
        string owner=Str(j,"ownerHandle"),slug=Str(j,"slug");
        if(!SafeName(owner)||!SafeName(slug))return null;
        var t=J(j,"trust");
        if(Str(t,"installability") is not ("" or "installable")||Str(t,"clawHubVerdict") is "malicious" or "suspicious")return null;
        var native=J(j,"native");var stats=J(j,"stats");if(stats.ValueKind!=JsonValueKind.Object)stats=J(J(native,"skill"),"stats");
        string desc=ShortText(Str(j,"summary"));
        return Chinese.Describe(slug,owner+"/"+slug,"",desc,"ClawHub") with{
            Slug=slug,Installs=Num(stats,"installs")??Num(stats,"installsAllTime"),Downloads=Num(stats,"downloads")??Num(j,"downloads"),
            PublisherId=""
        };
    }
    public static async Task<List<Offer>> SearchService(Feed source,string term,CancellationToken token,GitHubSession? github=null,IProgress<string>? feedback=null,bool refresh=false){
        List<Offer> items=[];
        string q=U(Chinese.Query(term));
        if(source.Key=="skills.sh"){
            Require(term.Trim().Length>=2,T("skills.sh 至少需要两个字符","Enter at least two characters for skills.sh"));
            var root=await Json("https://skills.sh/api/search?q="+q+"&limit=60",token);
            foreach(var j in J(root,"skills").EnumerateArray()){
                var repo=Str(j,"source");var slug=Str(j,"skillId");var name=Str(j,"name");
                if(!SafeName(slug)||(!ValidRepo(repo)&&!Regex.IsMatch(repo,@"^[A-Za-z0-9_.-]{2,140}$")))continue;
                if(!SafeName(name))name=slug;
                items.Add(Chinese.Describe(name,repo,"",ShortText(Str(j,"description")),"skills.sh") with{Slug=slug,Installs=Num(j,"installs")});
            }
        }else if(source.Key=="GitHub"){
            string exact=term.Trim().Replace("https://github.com/","").Trim('/');
            if(ValidRepo(exact))return [Chinese.Describe(exact.Split('/')[1],exact,"","Open this repository to find SKILL.md files.","GitHub") with{Repository=true}];
            var root=await (github??new GitHubSession()).Search(q,token,feedback,refresh);
            foreach(var j in J(root,"items").EnumerateArray()){
                string repo=Str(j,"full_name");if(!ValidRepo(repo)||J(j,"private").ValueKind!=JsonValueKind.False||Str(j,"visibility") is not ("" or "public"))continue;
                items.Add(Chinese.Describe(Str(j,"name"),repo,"",ShortText(Str(j,"description")),"GitHub") with{Repository=true,Stars=Num(j,"stargazers_count")});
            }
        }else if(source.Key=="ClawHub"||source.Owner){
            bool list=source.Owner||q.Length==0;
            string url=source.Owner?"skills?owner="+U(source.Key[8..])+"&limit=100":list?"skills?limit=100&sort=downloads&nonSuspiciousOnly=true":"search?q="+q+"&limit=50&nonSuspiciousOnly=true";
            var root=await Json("https://clawhub.ai/api/v1/"+url,token);
            foreach(var j in J(root,list?"items":"results").EnumerateArray()){
                var o=FromClaw(j);
                if(o!=null&&(!source.Owner||Same(o.Repo.Split('/')[0],source.Key[8..])&&Chinese.Match(o,term)))items.Add(o);
            }
        }
        return items;
    }
    public static async Task<string> PublicSummary(Offer item,CancellationToken token){
        if(item.SourceText!=""||item.Origin!="skills.sh")return item.SourceText;
        var html=Encoding.UTF8.GetString(await GetRemote(item.Link,token,2_000_000));
        var match=Regex.Match(html,"<meta name=\"description\" content=\"([^\"]{1,1800})\"",RegexOptions.IgnoreCase);
        return ShortText(WebUtility.HtmlDecode(match.Groups[1].Value));
    }
    public static async Task<string> TranslatePublic(string text,CancellationToken token,bool toEnglish=false){
        if(string.IsNullOrWhiteSpace(text)||!toEnglish&&Regex.IsMatch(text,@"[\u4e00-\u9fff]{3}"))return text;
        string part=ShortText(text,230);
        while(Encoding.UTF8.GetByteCount(part)>480)part=part[..^1];
        var j=await Json("https://api.mymemory.translated.net/get?q="+U(part)+"&langpair="+(toEnglish?"zh-CN%7Cen":"en%7Czh-CN"),token);
        var value=WebUtility.HtmlDecode(Str(J(j,"responseData"),"translatedText"));
        Require(Num(j,"responseStatus")==200&&(toEnglish?Regex.IsMatch(value,"[a-zA-Z]{3}"):Regex.IsMatch(value,@"[\u4e00-\u9fff]")),T("翻译暂不可用","Translation unavailable"));
        return ShortText(value,500);
    }
    public async Task<List<Offer>> BrowseRepo(Feed f,CancellationToken token){
        Require(ValidRepo(f.Key));Validate(new(){Source="https://github.com/"+f.Key,Branch=f.Branch,Folder=f.Folder});
        if(Same(f.Key,AwesomeRepo)&&f.Branch==""&&f.Folder=="")return ReadAwesome();
        if(Channels.Contains(f.Key)&&f.Branch==""&&f.Folder=="")return await CatalogFrom(f.Key,token);
        string file=await Download(f.Key,f.Branch,token);
        using var z=ZipFile.OpenRead(file);var found=new List<Offer>();string root=z.Entries[0].FullName.Split('/')[0]+"/";
        foreach(var entry in z.Entries){
            token.ThrowIfCancellationRequested();
            if(!entry.FullName.StartsWith(root,StringComparison.Ordinal)||!entry.FullName.EndsWith("/SKILL.md",StringComparison.Ordinal)||entry.Length>1_000_000)continue;
            string folder=entry.FullName[root.Length..^8].TrimEnd('/');
            if(f.Folder!=""&&folder!=f.Folder&&!folder.StartsWith(f.Folder+"/",StringComparison.Ordinal))continue;
            if(folder.Contains("..")||folder.Contains('\\')||folder.Contains(':')||folder.StartsWith('/')||folder.Split('/').Any(v=>v is ".git" or "node_modules" or "__pycache__"))continue;
            using var read=new StreamReader(entry.Open());var b=new char[14000];string data=new(b,0,read.ReadBlock(b,0,b.Length));
            string n=Regex.Match(data,@"(?m)^name:[ \t]*(.+)$").Groups[1].Value.Trim(' ','\r','"','\'');
            if(!SafeName(n))continue;
            string description=Regex.Match(data,@"(?m)^description:[ \t]*(.*(?:\n[ \t]+[^\n]+)*)").Groups[1].Value.Trim(' ','\r','"','\'','|','>');
            found.Add(Chinese.Describe(n,f.Key,folder,ShortText(description),"Custom") with{Branch=f.Branch});
            if(found.Count>=2500)break;
        }
        Require(found.Count>0,T("未找到可安装的 SKILL.md，请核对分支和子目录。","No valid SKILL.md. Check branch and subfolder."));
        return found;
    }
}
