using System.IO.Compression;
using System.Net;
using System.Net.Http;
namespace SkillManager;

record AwesomeGroup(int Bucket,string Zh);
record AwesomeIndex(string Commit,Dictionary<string,AwesomeGroup> Categories,AwesomeEntry[] Entries);
record AwesomeEntry(string Name,string Folder,string Category,string EnglishText,string ChineseText,string Risk,string Codex,string Claude,bool Setup,bool Extra){
    public bool Blocked(string target)=>(target switch{"Codex"=>Codex,"Claude Code"=>Claude,_=>""})=="blocked";
    public string RiskText=>English?Risk:Risk switch{"critical"=>"高风险","offensive"=>"攻击性","safe"=>"低风险","none"=>"无标注",_=>"未知"};
}
sealed partial class Engine{
    public const string AwesomeRepo="sickn33/agentic-awesome-skills";
    public const string AwesomeLabel="Agentic Awesome";
    public static bool Indexed(string key)=>key==AwesomeRepo||Channels.Contains(key);
    const string IndexUrl="https://raw.githubusercontent.com/"+AwesomeRepo+"/main/skills_index.json";
    static readonly Lazy<AwesomeIndex> snapshot=new(()=>{
        using var raw=typeof(Engine).Assembly.GetManifestResourceStream("SkillManager.awesome.json.gz")!;
        using var stream=new GZipStream(raw,CompressionMode.Decompress);
        return JsonSerializer.Deserialize<AwesomeIndex>(stream)!;
    });
    static readonly Lazy<Dictionary<string,AwesomeEntry>> seedByPath=new(()=>snapshot.Value.Entries.ToDictionary(x=>x.Folder,StringComparer.OrdinalIgnoreCase));
    public static AwesomeGroup Group(string key)=>snapshot.Value.Categories.GetValueOrDefault(key)??new(8,key);
    public static string CategoryName(string key)=>English?key:Group(key).Zh;
    public string AwesomeFile=>Path.Combine(Root,"Data","agentic-awesome-index.json");
    public string AwesomeStamp="";
    public int IndexRequests,ArchiveRequests;
    static List<Offer> ToOffers(IEnumerable<AwesomeEntry> data){
        var list=new List<Offer>(4000);
        foreach(var item in data){
            var group=Group(item.Category);
            var zh=item.ChineseText!=""?item.ChineseText:Chinese.Describe(item.Name,AwesomeRepo,item.Folder,item.EnglishText,"Local").Zh;
            list.Add(new(item.Name,AwesomeRepo,item.Folder,group.Bucket,zh,item.EnglishText){Awesome=item});
        }
        return list;
    }
    static List<Offer> ParseAwesome(byte[] raw){
        using var json=JsonDocument.Parse(raw);
        var data=json.RootElement;
        Require(data.ValueKind==JsonValueKind.Array&&data.GetArrayLength()>=snapshot.Value.Entries.Length*4/5&&data.GetArrayLength()<=30000,
            T("索引条数异常，保留已有目录","Unexpected index size. Kept previous catalog."));
        var rows=new List<AwesomeEntry>(data.GetArrayLength()+2);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in data.EnumerateArray()){
            string name=Str(e,"name"),path=Str(e,"path"),desc=Str(e,"description").Trim(),cat=Str(e,"category");
            Require(SafeName(name)&&Regex.IsMatch(path,@"^skills/[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*$")&&
                path.Length<=512&&!path.Contains("..")&&seen.Add(path)&&desc.Length<=10000&&cat.Length<=100,T("无效的技能目录记录","Invalid skill index record"));
            Child(Path.GetTempPath(),path);
            if(cat=="")cat="uncategorized";
            string zh=seedByPath.Value.TryGetValue(path,out var old)&&old.EnglishText==desc?old.ChineseText:"";
            var plugin=J(e,"plugin");var targets=J(plugin,"targets");
            rows.Add(new(name,path,cat,desc,zh,Str(e,"risk"),Str(targets,"codex"),Str(targets,"claude"),Str(J(plugin,"setup"),"type")=="manual",false));
        }
        foreach(var x in snapshot.Value.Entries.Where(x=>x.Extra&&!seen.Contains(x.Folder)))rows.Add(x);
        return ToOffers(rows);
    }
    public List<Offer> ReadAwesome(){
        AwesomeStamp="";
        if(File.Exists(AwesomeFile))try{
            Require(new FileInfo(AwesomeFile).Length<=18_000_000);
            var rows=ParseAwesome(File.ReadAllBytes(AwesomeFile));
            AwesomeStamp=File.GetLastWriteTime(AwesomeFile).ToString("yyyy-MM-dd HH:mm");
            return rows;
        }catch(Exception ex){Log("INDEX fallback "+ex.Message);}
        return ToOffers(snapshot.Value.Entries);
    }
    internal List<Offer> SaveAwesome(byte[] raw,CancellationToken ct){
        Require(raw.Length<=18_000_000);
        var rows=ParseAwesome(raw);
        ct.ThrowIfCancellationRequested();
        string temp=AwesomeFile+"."+Guid.NewGuid().ToString("N")+".new";
        try{
            File.WriteAllBytes(temp,raw);ct.ThrowIfCancellationRequested();PublishFile(temp,AwesomeFile,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
        AwesomeStamp=DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        return rows;
    }
    public async Task<List<Offer>> RefreshAwesome(CancellationToken ct){
        IndexRequests++;
        var data=await GetRemote(IndexUrl,ct,18_000_000);
        return SaveAwesome(data,ct);
    }
    internal static bool AllowedFor(Offer offer,string target)=>offer.Awesome?.Blocked(target)!=true;
    public static string Restriction(string agent)=>T("发布者标记此技能不支持 "+agent+"。可查看详情或切换安装目标。","Publisher marks this skill incompatible with "+agent+". Review details or change the target.");
}
sealed partial class Main {
    bool InAwesome=>feedKey==Engine.AwesomeRepo;
    string[] sections=[];
    int libraryFilter;
    static bool FromAwesome(Entry e)=>Same(e.M.Source.TrimEnd('/'),"https://github.com/"+Engine.AwesomeRepo);
    FrameworkElement MarketOrder(){
        if(!InAwesome)return Combo(T("安装量优先|下载量优先|星标优先|名称排序","Most installs|Downloads|Most stars|Name").Split('|'),marketSort,i=>{marketSort=i;marketPage=0;MarketRows();}).M(8);
        return Combo(T("全部技能|名称排序|已安装|可安装|不兼容","All skills|Name|Installed|Available|Incompatible").Split('|'),libraryFilter,i=>{libraryFilter=i;marketPage=0;MarketRows();}).M(8);
    }
    void AwesomeCheckButton(){
        var count=core.Checkable(Agent).Count(FromAwesome);
        var button=Btn(T($"检查本库更新 · {count}",$"Updates · {count}"),()=>_=CheckNet(null,true),"","\uE895",
            T($"仅检查与 {ScopeLabel} 关联的本库技能，切换后清空旧勾选。",$"Check {ScopeLabel} skills from this repository. Clears prior selections."));
        button.Height=32;button.IsEnabled=count>0&&checking==null;
        accountSlot.Content=button;
    }
    IEnumerable<Offer> LibraryItems(IEnumerable<Offer> data){
        if(!InAwesome||libraryFilter<=1)return data;
        var scope=core.Scope(core.Target);
        var installed=scope.Where(FromAwesome).Select(e=>e.M.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var taken=scope.SelectMany(e=>new[]{e.Name,Path.GetFileName(e.Dir)}).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return data.Where(o=>libraryFilter switch{2=>installed.Contains(o.Folder),3=>Engine.AllowedFor(o,core.Target)&&!taken.Contains(o.Name)&&!installed.Contains(o.Folder),_=>!Engine.AllowedFor(o,core.Target)});
    }
    List<Offer> LoadCatalog()=>[..core.ReadOffers().Where(o=>o.Repo!=Engine.AwesomeRepo),..core.ReadAwesome()];
    void ChooseAwesome(){
        EndSearch();ResetMarket();libraryFilter=0;feedKey=InAwesome?"":Engine.AwesomeRepo;search="";Build();
    }
    FrameworkElement CatalogHeading(TextBlock title,List<Feed> feeds){
        bool has=feeds.Any(f=>f.Key==Engine.AwesomeRepo);
        if(!has)return title;
        var link=Btn(InAwesome?T("全部来源","All sources"):Engine.AwesomeLabel,ChooseAwesome,"link",InAwesome?"\uE72B":"\uE8F1");
        link.Height=31;
        return InAwesome?GridOf("a *",link.M(0,0,8),Txt(Engine.AwesomeLabel,16,Ink,true)):
            GridOf("a a *",title,link.M(7),Txt(string.Join("   /   ",feeds.Where(f=>f.Service).Select(f=>f.Label)),12,Muted));
    }
    FrameworkElement SectionSelector(){
        if(!InAwesome)return Combo([T("全部分类","Categories"),..Cats],category,i=>{category=i;marketPage=0;MarketRows();}).M(8);
        var groups=proposals!.Where(o=>o.Awesome!=null).GroupBy(o=>o.Awesome!.Category).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).ToArray();
        sections=["",..groups.Select(g=>g.Key)];
        category=Math.Clamp(category,0,groups.Length);
        var selector=Combo([T($"全部分类 · {groups.Length}",$"Categories · {groups.Length}"),..groups.Select(g=>Engine.CategoryName(g.Key)+"  ·  "+g.Count())],
            category,i=>{category=i;marketPage=0;MarketRows();});
        selector.IsTextSearchEnabled=true;
        return selector.M(8);
    }
    bool CategoryMatches(Offer o)=>category==0||(InAwesome?o.Awesome?.Category==sections[category]:o.Cat==category-1);
    FrameworkElement Jump(int pages){
        if(pages<10)return Txt($" {marketPage+1}  /  {pages} ",13,Ink,true).M(8,0,8);
        var n=Edit((marketPage+1).ToString());n.Width=60;n.MaxLength=5;n.TextAlignment=TextAlignment.Center;
        n.ToolTip=T("输入页码，按回车跳转","Enter a page number and press Enter");
        n.GotKeyboardFocus+=(_,_)=>n.SelectAll();
        n.KeyDown+=(_,args)=>{if(args.Key!=Key.Enter)return;args.Handled=true;
            if(int.TryParse(n.Text,out int p)){marketPage=Math.Clamp(p,1,pages)-1;MarketRows();}else n.Text=(marketPage+1).ToString();};
        return Row(n.M(7,0,7),Txt("/ "+pages,13,Ink,true).M(0,0,7));
    }
}
