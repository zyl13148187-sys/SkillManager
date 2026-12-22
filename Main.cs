using System.Windows.Threading;
using System.Windows.Automation;
namespace SkillManager;
sealed partial class Main:Window {
    readonly Engine core;
    Prefs P=>core.P;

    int page,category,source,sort;
    string search="";
    string[] Pages=>T("我的技能|更新中心|已启用|已停用|重复技能|来源待确认|备份与恢复|操作记录|设置|技能市场","My skills|Updates|Enabled|Disabled|Duplicates|Unlinked|Backups|Activity|Settings|Marketplace").Split('|');
    readonly string[] icons=["\uECA5","\uE895","\uE73E","\uE769","\uE8C8","\uE71B","\uE896","\uE81C","\uE713","\uE719"];
    ContentControl center=new(),foot=new();
    TextBlock status=Txt(""),counter=Txt("");
    List<Entry> shown=[];
    ListBox rows=new();
    CheckBox select=new();
    TextBox query=new();
    Border empty=new();
    CancellationTokenSource? running,checking;
    DispatcherTimer delay=new(){Interval=TimeSpan.FromMilliseconds(115)};
    bool busy=>running!=null;
    public Main(Engine engine){
        core=engine;github=new GitHubSession(new GitHubVault(core.Root));core.Target=Engine.Targets().Contains(P.Agent)?P.Agent:"Codex";
        Width=Math.Min(1330,SystemParameters.WorkArea.Width-24);Height=Math.Min(865,SystemParameters.WorkArea.Height-32);
        MinWidth=Math.Min(1030,SystemParameters.WorkArea.Width-30);MinHeight=Math.Min(630,SystemParameters.WorkArea.Height-30);
        delay.Tick+=(_,_)=>{delay.Stop();if(!busy&&page<6)RenderRows();else if(!busy&&page==9)MarketRows();};
        SizeChanged+=(_,a)=>{
            if(page==9&&!busy&&a.PreviousSize.Height>0&&((a.PreviousSize.Height<804)!=(a.NewSize.Height<804))){
                marketPage=marketPage*(a.PreviousSize.Height<804?6:9)/PageSize;MarketRows();
            }
        };
        Closed+=(_,_)=>{StopReleaseChecks();wordsCts?.Cancel();};
        Closing+=(_,a)=>{if(busy||checking!=null){running?.Cancel();checking?.Cancel();a.Cancel=true;}else EndSearch();};
        PreviewKeyDown+=(_,a)=>{
            if(busy)return;
            if(a.Key==Key.F5){a.Handled=true;if(page==9)_=RefreshMarket();else _=Reload();}
            if(a.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&(page<6||page==9)){query.Focus();query.SelectAll();a.Handled=true;}
        };
        Theme(P.Dark);Basic(this);Title=AppName;Content=Txt(T("   正在读取技能库…","   Opening library…"),15,Muted);
    }
    public async Task Init(){await Reload();if(P.Auto&&!busy)await CheckNet();}
    void Nav(int i){
        if(page==9){ResetMarket();feedKey="";}
        if(busy)return;
        page=i;search="";source=category=0;marketPage=0;delay.Stop();Build();
    }
    TextBlock Caption(string text)=>Txt(text,12,Muted,true);
    string checkMessage="";
    ContentControl headActions=new();
    void UpdateHeading(){
        if(page==9)headActions.Content=MarketButtons();
        else if(page<6)headActions.Content=checking!=null?
            Btn(T("停止检查","Stop check"),()=>checking?.Cancel(),"danger","\uE71A"):
            Row(ChineseButton(),Btn(T("刷新","Rescan"),()=>_=Reload(),"","\uE72C").M(0,0,9),Btn(T("检查更新","Check updates"),()=>_=CheckNet(),"main","\uE895"));
        else headActions.Content=null;
    }
    void Build(){
        MarkDuplicates();Title=AppName+"    ·    "+AppRelease.Current;
        var mark=Atmosphere.Logo();
        var logo=GridOf("36 *",mark,Stack(Txt(AppName,English?15:17,Ink,true),Txt("SKILL MANAGER  /  "+AppRelease.Current,9.5,Muted,true).M(0,3)).M(9)).M(8,9,0,14);
        var nav=Stack(logo,ScopeSelect());
        var stats=new Dictionary<int,int>{{0,All.Count},{1,All.Count(e=>e.Ready)},{2,All.Count(Enabled)},{3,All.Count(e=>e.Off)},{4,All.Count(e=>e.Dup)},{5,All.Count(e=>e.M.Source==""&&!e.M.Local&&!e.Protected)}};
        foreach(int i in new[]{0,9,1,2,3,4,5,6,7,8}){
            if(i==2||i==6)nav.Children.Add(Txt(i==2?T("技能状态","STATUS"):T("管理","MANAGEMENT"),11.5,Muted,true).M(12,16,0,7));
            var b=Btn(Pages[i],()=>Nav(i),page==i?"selected":"nav",icons[i]);
            b.HorizontalAlignment=H.Stretch;
            var layer=new Grid().M(0,0,0,2);layer.Children.Add(b);
            if(stats.TryGetValue(i,out int count)&&(count>0||i!=1)){
                var n=Txt(count.ToString(),12,page==i?"#E1EAFF":Muted).M(0,0,14);n.HorizontalAlignment=H.Right;n.IsHitTestVisible=false;layer.Children.Add(n);
            }
            nav.Children.Add(layer);
        }
        var bottom=GridOf("* a",Btn(T("English","简体中文"),()=>Switch(!English,P.Dark),"flat","\uE774"),Btn("",()=>Switch(English,!Dark),"flat",Dark?"\uE706":"\uE708",T("切换明暗模式","Switch theme"))).M(0,6,0,3);
        releaseNotice=new(){HorizontalContentAlignment=H.Stretch};
        releaseSettings=null;
        DrawRelease();
        var sidebar=Box(Dock(new Border(),Scroll(nav),Stack(releaseNotice,bottom)),Rail,0,13,Edge);sidebar.BorderThickness=new(0,0,1,0);
        center=new(){HorizontalContentAlignment=H.Stretch,VerticalContentAlignment=V.Stretch};
        foot=new(){HorizontalContentAlignment=H.Stretch};
        status=Txt(checking!=null?checkMessage:core.Errors>0?T($"有 {core.Errors} 处读取异常，详见操作记录",$"{core.Errors} read errors. See Activity."):page<6?T("双击查看详情    ·    Ctrl + F 搜索","Double-click for details    ·    Ctrl + F to search"):"",12,core.Errors>0?Gold:Muted);
        string sub=page switch{
            9=>T("搜索公开技能，预览文件后安装到指定 Agent。","Discover skills and choose an installation target."),
            1=>T("检查后可预览文件差异，只更新勾选项。","Review changes and update selected skills only."),
            4=>T("按名称查找独立副本，共享链接已合并。","Independent copies by name. Shared links are merged."),
            5=>T("在详情里关联原始仓库或本地发布目录。","Link a repository or release directory in Details."),
            6=>T("更新、删除和覆盖恢复前自动备份。","Verified backups before updates, deletion and restore."),
            7=>T("查看最近的本机操作。","Review local actions."),
            8=>T("外观、更新策略和扫描位置。","Appearance, update preferences and scan locations."),
            _=>T($"共 {All.Count} 项    /    已启用 {All.Count(Enabled)} 项    /    {ScopeLabel}   ·   {core.Checkable(Agent).Count} 项可检查",$"{All.Count} skills    /    {All.Count(Enabled)} enabled    /    {ScopeLabel}   ·   {core.Checkable(Agent).Count} linked")
        };
        headActions=new(){VerticalAlignment=V.Center};UpdateHeading();
        var heading=Header(sub);
        var body=Dock(heading,center,Stack(foot,status.M(1,10,0,1))).M(28,23,28,13);
        var grid=GridOf("196 *",sidebar,body);grid.Background=Atmosphere.Sky();
        if(Width<1030){grid.Width=1120;grid.Height=735;Content=new Viewbox{Stretch=Stretch.Uniform,Child=grid};}
        else Content=grid;
        if(page<6)LibraryView();else if(page==9)MarketView();else ToolsPage();
        QueueChinese();
    }
    public void Switch(bool en,bool dark){
        English=P.En=en;P.Dark=dark;core.Db.Save();Theme(dark);Basic(this);category=source=marketPage=0;Build();
    }
    bool Enabled(Entry e)=>e.CanToggle&&!e.Off;
    const string Cols="39 8* 10* 122 93 49";
    FrameworkElement Search(string placeholder){
        query=Edit(search);query.Background=Brushes.Transparent;query.BorderThickness=new(0);query.Padding=new(5,0,6,0);
        var hint=Txt(placeholder,13,Muted).M(7);hint.IsHitTestVisible=false;hint.Visibility=search==""?Visibility.Visible:Visibility.Hidden;
        query.TextChanged+=(_,_)=>{search=query.Text;marketPage=0;hint.Visibility=search.Length==0?Visibility.Visible:Visibility.Hidden;delay.Stop();delay.Start();};
        var input=new Grid();input.Children.Add(query);input.Children.Add(hint);
        AutomationProperties.SetName(query,placeholder);
        var box=Box(GridOf("a *",Icon("\uE721",Muted).M(13),input),Paper,9,1,Edge);
        query.GotKeyboardFocus+=(_,_)=>box.BorderBrush=B(Blue);query.LostKeyboardFocus+=(_,_)=>box.BorderBrush=B(Edge);return box;
    }
    string[] catNames=[];
    void LibraryView(){
        catNames=All.Select(x=>x.Category).Distinct().Order().ToArray();
        if(category>catNames.Length)category=0;
        var filters=GridOf("* 157 164 150",Search(T("搜索名称、说明或来源","Search by name or source")),
            Combo([T("全部分类","All categories"),..catNames],category,i=>{category=i;RenderRows();}).M(10),
            Combo([T("全部来源","All locations"),..Sources,"GitHub",T("本地更新源","Local source"),T("自建","Personal"),T("锁定","Locked"),T("受保护","Protected"),"WorkBuddy","Qoder","OpenAI","ClawHub","skills.sh",T("缺少中文介绍","Missing Chinese")],source,i=>{source=i;RenderRows();}).M(10),
            Combo(T("个人优先|最近修改|按来源|已勾选优先|名称排序","Personal first|Last modified|Location|Checked first|Name").Split('|'),sort,i=>{sort=i;RenderRows();}).M(10)).M(0,0,0,14);
        select=Tick("",false,b=>{foreach(var x in shown)x.Pick=b;RenderRows(true);});AutomationProperties.SetName(select,T("选择当前列表","Select visible"));
        counter=Caption("");
        var heading=Box(GridOf(Cols,select,counter,Caption(page==1?T("版本差异","Changes"):T("功能介绍","Description")),Caption(T("位置与来源","Source")),Caption(T("状态","Status")),new Border()).M(15,6,9,6),Soft,10);
        rows=VirtualList();
        empty=Box(Stack(Txt(page==1?T("检查已关联的技能","Check your linked skills"):T("没有符合条件的技能","No matches"),16,Ink,true),
            Txt(page==1?T("点击右上角「检查更新」，在这里查看版本差异。","Check for updates to review changes here."):T("试试其他关键字或筛选条件。","Try a different filter or keyword."),13,Muted).M(0,7)),Paper,12,18);
        empty.VerticalAlignment=V.Center;empty.HorizontalAlignment=H.Center;empty.IsHitTestVisible=false;
        var layer=new Grid();layer.Children.Add(rows);layer.Children.Add(empty);
        center.Content=Dock(filters,Box(Dock(heading,layer),Paper,12,2,Edge));
        RenderRows();
    }
    void RenderRows(bool retain=false,bool noJump=false){
        if(!retain||sort==3){
            var list=All.Where(e=>page switch{1=>e.Ready||e.Problem!=""||e.Remote!="",2=>Enabled(e),3=>e.Off,4=>e.Dup,5=>e.M.Source==""&&!e.M.Local&&!e.Protected,_=>true})
                .Where(e=>(source switch {0=>true,8=>e.M.Source.StartsWith("https://github.com/",StringComparison.OrdinalIgnoreCase),9=>Path.IsPathFullyQualified(e.M.Source),10=>e.M.Local,11=>e.M.Locked,12=>e.Protected,13=>e.M.Provider=="WorkBuddy",14=>e.M.Provider.StartsWith("Qoder"),16=>e.M.Provider=="ClawHub",17=>e.M.Provider=="skills.sh",18=>e.MissingZh,15=>e.M.Provider.StartsWith("OpenAI"),_=>source==e.Kind+1})&&
                    (category==0||catNames[category-1]==e.Category)&&(search.Length==0||string.Join(' ',e.Name,e.Zh,e.About,e.M.Zh,e.M.Note,e.M.Provider,e.M.Origin,e.M.OriginEn,e.Location,e.Dir,e.M.Source,e.Category).Contains(search.Trim(),StringComparison.OrdinalIgnoreCase)));
            shown=(sort switch{1=>list.OrderByDescending(e=>e.Modified),2=>list.OrderBy(e=>e.Kind),3=>list.OrderByDescending(e=>e.Pick),4=>list.OrderBy(e=>e.Name),_=>list.OrderByDescending(e=>page==1&&e.Ready).ThenBy(e=>page==0&&e.Protected)}).ToList();
            counter.Text=T("技能","Skill")+"  ·  "+shown.Count;
            empty.Visibility=shown.Count==0?Visibility.Visible:Visibility.Collapsed;
            rows.ItemsSource=shown.Select(e=>new LineModel(this,e)).ToArray();
            if(!retain&&!noJump&&shown.Count>0)rows.ScrollIntoView(rows.Items[0]);
        }else foreach(var r in Controls<SkillLine>(rows))r.SyncTick();
        Actions();
    }
    List<Entry> Picks=>All.Where(i=>i.Pick).ToList();
    void Actions(){
        var items=Picks;int n=items.Count;
        int hidden=items.Except(shown).Count();
        int picked=shown.Count(i=>i.Pick);
        select.IsChecked=picked==0?false:picked==shown.Count?true:null;
        Button Act(string text,Action go,string kind="",bool enabled=true){
            var b=Btn(text,go,kind).M(7);b.IsEnabled=checking==null&&enabled;return b;
        }
        if(n==0){
            foot.Content=GridOf("* a",Txt(T("勾选技能可批量启用、停用、备份或删除","Select skills to enable, disable, back up or delete"),12,Muted),
                Txt(T("上次检查  ","Last check  ")+(P.Last==""?"—":P.Last),12,Muted)).M(0,15,0,2);
            return;
        }
        foot.Content=GridOf("* a",Row(Txt(T($"已选 {n} 项",$"{n} selected")+(hidden>0?T($"（隐藏 {hidden}）",$" ({hidden} hidden)"):""),13,Ink,true),Btn(T("清空","Clear"),()=>{All.ForEach(e=>e.Pick=false);RenderRows(true);},"link")),
            Row(Act(T("启用","Enable"),()=>Toggle(true),"",Agent is "Codex" or "*"),Act(T("停用","Disable"),()=>Toggle(false),"",Agent is "Codex" or "*"),
            Act(T("备份","Backup"),()=>_=Batch("backup",Picks)),Act(T("删除","Delete"),()=>_=Batch("delete",Picks),"danger"),
            Act(T("更新所选","Update selected"),()=>_=Batch("update",Picks),"main",items.Any(x=>x.Ready)))).M(0,12);
    }
}
