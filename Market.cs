using System.IO.Compression;
namespace SkillManager;
record Offer(string Name,string Repo,string Folder,int Cat,string Zh,string En){
    [System.Text.Json.Serialization.JsonIgnore]
    public AwesomeEntry? Awesome {get;init;}
    public string Section=>Awesome==null?Cats[Cat]:Engine.CategoryName(Awesome.Category);
    public string Origin {get;init;}="Local";
    public string Branch {get;init;}="";
    public long? Installs {get;init;}
    public long? Downloads {get;init;}
    public long? Stars {get;init;}
    public string Slug {get;init;}="";
    public string PublisherId {get;init;}="";
    public bool Repository {get;init;}
    public string Translation {get;set;}="";
    public Publication? Site {get;set;}
    public string Issue {get;set;}="";
    public bool Website=>Origin=="skills.sh"&&Engine.PublicSite(Repo);
    public bool Supported=>Website||Engine.ValidRepo(Repo);
    public string Original {get;set;}="";
    public string SourceText=>Original!=""?Original:Site?.Summary is {Length:>0} summary?summary:En;
    public string EnglishSummary {get;set;}="";
    public string Title=>English?(EnglishSummary!=""?EnglishSummary:SourceText):Translation!=""?Translation:Zh;
    public bool HasChinese=>!Zh.StartsWith("用途提示")&&!Zh.StartsWith("暂无中文")&&Regex.IsMatch(Zh,@"[\u4e00-\u9fff]{2}");
    public string Id=>Origin+"|"+Repo+"|"+Branch+"|"+Folder+"|"+Slug+"|"+Name;
    public string Address=>Website?Site?.Address??"":Origin=="ClawHub"?"https://clawhub.ai/"+Repo.Split('/')[0]+"/skills/"+Slug:"https://github.com/"+Repo;
    public string Metric=>Installs is long n?T($"安装 {n:N0}",$"{n:N0} installs"):Downloads is long d?T($"下载 {d:N0}",$"{d:N0} downloads"):Stars is long s?$"★ {s:N0}":T("安装量 —","Installs —");
    public string Code=>Website?Repo+"/"+Slug:Repo+(Folder!=""?"/"+Folder:"");
    public string Link=>Origin=="ClawHub"?Address:Origin=="skills.sh"?"https://skills.sh/"+Repo+"/"+Slug:Address+(Folder==""?"":"/tree/"+(Branch==""?"HEAD":Branch)+"/"+string.Join('/',Folder.Split('/').Select(Uri.EscapeDataString)));
    public static List<Offer> Seed(){
        using var stream=typeof(Offer).Assembly.GetManifestResourceStream("SkillManager.catalog-market.json")!;
        return JsonSerializer.Deserialize<List<Offer>>(stream)!;
    }
}
record Package(Offer Item,string Stage,string Summary,Snapshot Snap);
sealed partial class Engine {
    public static readonly string[] Channels=["openai/skills","anthropics/skills","vercel-labs/agent-skills","mattpocock/skills"];
    static bool SafeName(string n)=>Regex.IsMatch(n,@"^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,95}$")&&!n.EndsWith('.')&&!Regex.IsMatch(n,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase);
    public string MarketFile=>Path.Combine(Root,"Data","catalog.json");
    public List<Offer> ReadOffers(){
        try{
            if(File.Exists(MarketFile)){
                var cached=JsonSerializer.Deserialize<List<Offer>>(File.ReadAllText(MarketFile));
                if(cached is {Count:>0}&&cached.All(o=>ValidRepo(o.Repo)&&SafeName(o.Name)))return cached;
            }
        }catch(Exception ex){Log("CATALOG "+ex.Message);}
        return Offer.Seed();
    }
    public void SaveCatalog(List<Offer> items){
        var tmp=MarketFile+".new";
        File.WriteAllText(tmp,JsonSerializer.Serialize(items));PublishFile(tmp,MarketFile,true);
    }
    public bool HasName(string name)=>Conflicts(name,Target);
    public static List<Offer> ParseCatalog(string zipPath,string repo){
        using var z=ZipFile.OpenRead(zipPath);
        string root=z.Entries[0].FullName.Split('/')[0]+"/";
        var known=Offer.Seed().Where(x=>x.Repo==repo).ToDictionary(o=>o.Folder);
        List<Offer> list=[];
        foreach(var item in z.Entries){
            if(!item.FullName.StartsWith(root+"skills/",StringComparison.Ordinal)||!item.FullName.EndsWith("/SKILL.md",StringComparison.Ordinal)||item.Length>1_000_000)continue;
            if(repo=="openai/skills"&&!item.FullName.StartsWith(root+"skills/.curated/",StringComparison.Ordinal))continue;
            string sub=item.FullName[root.Length..^9];
            if(!Regex.IsMatch(sub,@"^[\w./-]+$")||sub.Contains("..")||sub.Contains("//"))continue;
            using var sr=new StreamReader(item.Open());char[] b=new char[16000];var text=new string(b,0,sr.ReadBlock(b,0,b.Length));
            var match=Regex.Match(text,@"(?m)^name:[ \t]*(.+)$");
            string name=match.Groups[1].Value.Trim(' ','\r','\'','"');
            if(!SafeName(name))continue;
            if(known.TryGetValue(sub,out var seed)&&Same(name,seed.Name))list.Add(seed);
            else{
                string desc=Regex.Match(text,@"(?m)^description:[ \t]*(.+)$").Groups[1].Value.Trim(' ','\r','\'','"');
                if(desc.Length<6)desc=name;desc=desc[..Math.Min(300,desc.Length)];
                list.Add(Chinese.Describe(name,repo,sub,desc,"Local"));
            }
            Require(list.Count<=1800);
        }
        Require(list.Count>0,T("未读取到有效技能，已保留原目录","No valid skills, previous catalog retained"));
        return list;
    }
    public async Task<List<Offer>> CatalogFrom(string repo,CancellationToken token){
        Require(ValidRepo(repo));
        return ParseCatalog(await Download(repo,"",token),repo);
    }
    public async Task<Package> Preview(Offer offer,CancellationToken token){
        Require(AllowedFor(offer,Target),Restriction(Target));
        Require(offer.Supported&&SafeName(offer.Name)&&!HasName(offer.Name),T("同名技能或目录已存在","A skill or folder with this name already exists"));
        return await ResolvePreview(offer,token);
    }
    public Package InspectPackage(Offer offer,string dir){
        Require(Under(dir,Temp)&&offer.Supported&&(!offer.Website||offer.Site!=null&&PublicationLink(offer.Address,out _,out _))&&SafeName(offer.Name)&&!offer.Repository);
        var header=Library.Header(dir);
        Require(Same(header.name,offer.Name),T("技能名称已变化，请刷新目录","Skill name changed. Refresh the catalog."));
        var snapshot=Tree(dir);
        Require(snapshot.Files.Count<=4000&&snapshot.Files.Keys.All(k=>!k.Contains(':')));
        string text=File.ReadAllText(Path.Combine(dir,"SKILL.md"));
        Require(text.Length<1_000_000);
        return new(offer,dir,text,snapshot);
    }
    public void Install(Package package){
        var offer=package.Item;
        Require(AllowedFor(offer,Target),Restriction(Target));
        var again=InspectPackage(offer,package.Stage);
        Require(again.Snap.Hash==package.Snap.Hash,T("预览后文件发生变化","Files changed after preview"));
        string destination=InstallFolder(Target);string d=Child(destination,offer.Name);
        Require(!HasName(offer.Name),T("已有同名技能，安装已取消","Skill already installed"));
        Directory.CreateDirectory(destination);
        Require(!Link(destination)&&!Link(Path.GetDirectoryName(destination)!)&&Allowed(d));
        var old=P.Items.GetValueOrDefault(d.ToUpperInvariant());
        Require(old?.Locked!=true,T("目标目录已锁定","Destination is locked"));
        var meta=new Meta{Source=offer.Address,Folder=offer.Folder,Branch=offer.Branch,PublisherId=offer.PublisherId,InstalledFor=Target,Provider=offer.Origin is "Local" or "Custom"?"GitHub":offer.Origin,Baseline=package.Snap.Hash,
            Zh=offer.Translation.Length>0?offer.Translation:offer.Zh,Origin="技能市场 · "+offer.Code+" · "+DateTime.Now.ToString("yyyy-MM-dd"),
            OriginEn="Marketplace · "+offer.Code+" · "+DateTime.Now.ToString("yyyy-MM-dd")};
        var entry=new Entry{Kind=Target=="Codex"?0:7,Dir=d,Name=offer.Name,About=offer.En,Zh=offer.Zh,M=meta};
        Swap(entry,package.Stage,package.Snap.Hash,null);
        P.Items[d.ToUpperInvariant()]=meta;
        try{Db.Save();}
        catch{
            if(old!=null)P.Items[d.ToUpperInvariant()]=old;else P.Items.Remove(d.ToUpperInvariant());
            if(Tree(d).Hash==package.Snap.Hash)Swap(entry,null,null,package.Snap.Hash);
            throw;
        }
        Log("INSTALL "+offer.Code+" → "+d);
    }
}
