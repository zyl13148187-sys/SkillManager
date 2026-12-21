namespace SkillManager;
sealed partial class Main {
    List<Offer>? online,inside;
    List<Offer> visibleOffers=[];
    string submitted="",feedKey="",marketNote="",openRepo="";
    int marketSort;
    bool installableOnly;
    CancellationTokenSource? searching,translating;
    ContentControl searchAction=new(),contextAction=new();
    void EndSearch(){
        searching?.Cancel();searching=null;translating?.Cancel();translating=null;
    }
    void ResetMarket(){
        EndSearch();online=inside=null;submitted=marketNote=openRepo="";marketPage=0;category=0;
    }
    FrameworkElement MarketButtons(){
        var targets=Engine.Targets().ToArray();
        if(!targets.Contains(core.Target))core.Target="Codex";
        var combo=Combo(targets,Array.IndexOf(targets,core.Target),i=>{core.Target=targets[i];MarketRows();});
        combo.Width=131;
        return Row(Txt(T("安装到","Install to"),12,Muted).M(0,0,8),combo,Btn(T("管理来源","Sources"),ManageFeeds,"","\uE713").M(12),Btn(T("刷新目录","Refresh"),()=>_=RefreshMarket(),"","\uE72C").M(8));
    }
    List<Feed> ActiveFeeds()=>core.Feeds.Where(f=>f.Enabled&&(feedKey==""||f.Key==feedKey)).ToList();
    static bool Listed(Feed f,Offer o)=>f.Service?o.Origin==f.Key:f.Owner?o.Origin=="ClawHub"&&Same(o.Repo.Split('/')[0],f.Key[8..]):Same(o.Repo,f.Key)&&o.Branch==f.Branch&&(f.Folder==""||o.Folder==f.Folder||o.Folder.StartsWith(f.Folder+"/"));
    void SearchLabel(){
        searchAction.Content=InAwesome?Btn(T("本地搜索","Search index"),()=>{delay.Stop();marketPage=0;MarketRows();},"main","\uE721"):searching==null?Btn(T("联网搜索","Search online"),()=>_=FindOnline(),"main","\uE721"):Btn(T("停止搜索","Stop search"),()=>{EndSearch();marketNote=T("已停止","Stopped");MarketRows();},"danger");
    }
    async Task FindOnline(bool refresh=false){
        if(InAwesome){delay.Stop();marketPage=0;MarketRows();return;}
        if(!CanDownload())return;
        var sources=ActiveFeeds();
        if(sources.Count==0){Info(T("请先启用来源","Enable a source first."));return;}
        string term=search.Trim();delay.Stop();
        if(term.Length>160){Info(T("关键词过长","Query too long"));return;}
        ResetMarket();submitted=term;core.ResetNet();
        var matched=proposals!.Where(o=>o.Origin=="Local"&&(term!=""||o.Awesome==null)&&sources.Any(f=>Listed(f,o))&&Chinese.Match(o,term)).ToList();
        online=matched;
        var work=sources.Where(f=>!Engine.Indexed(f.Key)&&(term!=""||f.Key is not ("GitHub" or "skills.sh"))).ToArray();
        using var cts=new CancellationTokenSource();searching=cts;
        var token=cts.Token;githubWait="";
        var feedback=new Progress<string>(msg=>{
            if(searching==cts){githubWait=marketNote=msg;MarketRows();}
        });
        var errors=new List<string>();int done=0;
        marketNote=T("正在查询已启用来源…","Searching enabled feeds…");
        MarketRows();
        using var throttle=new SemaphoreSlim(4);
        async Task FetchOne(Feed f){
            await throttle.WaitAsync();
            try{
                if(token.IsCancellationRequested)return;
                var result=await Task.Run(async()=>f.Service||f.Owner?await Engine.SearchService(f,term,token,github,feedback,refresh):(await core.BrowseRepo(f,token)).Where(o=>Chinese.Match(o,term)).ToList(),token);
                if(searching!=cts)return;
                online!.AddRange(result);
            }catch(Exception e)when(!token.IsCancellationRequested){errors.Add(f.Label+" · "+e.Message);}
            catch(Exception)when(token.IsCancellationRequested){}
            finally{
                throttle.Release();
                if(searching==cts){
                    if(f.Key=="GitHub")githubWait="";
                    done++;marketNote=githubWait!=""?githubWait:T($"已查询 {done} / {work.Length} 个在线来源",$"Searched {done} / {work.Length} online sources");
                    MarketRows();
                }
            }
        }
        await Task.WhenAll(work.Select(FetchOne));
        if(searching!=cts)return;
        searching=null;
        marketNote=errors.Count>0?string.Join("    |    ",errors):T("搜索完成。安装量仅比较本次返回的已知值，空缺项排在最后。","Search complete. Only returned entries with published install counts are ranked.");
        if(errors.Count==0&&github.Cached&&term!=""&&work.Any(f=>f.Key=="GitHub")&&!Engine.ValidRepo(term.Trim().Replace("https://github.com/","").Trim('/')))
            marketNote=T("GitHub 结果来自 3 分钟内的缓存，点击刷新目录可重新查询。","GitHub results cached for 3 minutes. Use Refresh to query again.");
        if(term==""&&(feedKey==""||feedKey is "skills.sh" or "GitHub"))marketNote=T("热门列表来自 ClawHub，搜索 skills.sh 和 GitHub 请填写关键词。","Enter a query to search skills.sh and GitHub. Popular items come from ClawHub.")+"  "+string.Join("  ",errors);
        MarketRows();
    }
    async Task Browse(Offer item){
        if(Same(item.Repo,Engine.AwesomeRepo)&&core.Feeds.Any(f=>f.Key==Engine.AwesomeRepo&&f.Enabled)){ChooseAwesome();return;}
        if(!CanDownload())return;
        EndSearch();
        await Run(T("读取仓库中的技能","Reading skills in repository"),async ct=>{
            var items=await Task.Run(()=>core.BrowseRepo(new(item.Repo,item.Repo),ct),ct);
            inside=items;openRepo=item.Repo;marketPage=category=0;marketNote="";
        },true);
    }
    void MarketView(){
        proposals??=LoadCatalog();
        var feeds=core.Feeds.Where(f=>f.Enabled).ToList();
        var opts=feeds.Select(f=>f.Key).Prepend("").ToArray();
        if(!opts.Contains(feedKey))feedKey="";
        var input=Search(InAwesome?T("搜索名称、用途、分类或路径","Search name, description or path"):T("搜索技能，回车联网查询","Search skills · Enter to go online"));
        query.TextChanged+=(_,_)=>{if(searching!=null||translating!=null){EndSearch();marketNote="";}};
        query.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;_=FindOnline();}};
        searchAction=new();contextAction=new();accountSlot=new();
        var filters=GridOf(InAwesome?"* a 185 175 125":"* a 155 132 140",input,searchAction.M(8),
            Combo([T("全部来源","All sources"),..feeds.Select(f=>f.Label)],Array.IndexOf(opts,feedKey),i=>{feedKey=opts[i];libraryFilter=0;ResetMarket();Build();if(feedKey!=""&&!Engine.Indexed(feedKey)&&search.Trim()==""&&feedKey is not ("skills.sh" or "GitHub"))_=FindOnline();}).M(10),
            SectionSelector(),
            MarketOrder()).M(0,0,0,11);
        marketCount=Txt("",13,Muted);
        marketBody=new(){HorizontalContentAlignment=H.Stretch};
        marketScroll=Scroll(marketBody);
        center.Content=Dock(Stack(filters,GridOf("* a a",contextAction,marketCount,accountSlot.M(14)).M(1,0,3,10)),marketScroll);
        MarketRows();
    }
    static IEnumerable<Offer> OrderMarket(IEnumerable<Offer> items,int sort)=>sort switch{
        1=>items.OrderByDescending(o=>o.Downloads).ThenBy(o=>o.Name),
        2=>items.OrderByDescending(o=>o.Stars).ThenBy(o=>o.Name),
        3=>items.OrderBy(o=>o.Name),
        _=>items.OrderByDescending(o=>o.Installs).ThenBy(Rank).ThenBy(o=>o.Name)
    };
    Offer[] SelectOffers(){
        var a=ActiveFeeds();
        SearchLabel();if(InAwesome)AwesomeCheckButton();else AccountButton();
        var data=inside??online??proposals!.Where(o=>o.Awesome!=null?a.Any(f=>f.Key==Engine.AwesomeRepo):a.Any(f=>Listed(f,o))).ToList();
        var term=online!=null&&submitted==search.Trim()?"":search.Trim();
        var list=OrderMarket(LibraryItems(data).DistinctBy(o=>o.Id).Where(o=>(online==null||!installableOnly||o.Supported&&o.Issue=="")&&CategoryMatches(o)&&Chinese.Match(o,term)),InAwesome?(libraryFilter==1?3:0):marketSort).ToArray();
        string label=inside!=null?openRepo:online!=null?T("联网结果","Online results")+(submitted!=""?"  ·  "+submitted:""):T("本地目录","Local catalog");
        var heading=Txt(label,16,Ink,true);
        contextAction.Content=online==null?CatalogHeading(heading,a):
            GridOf("a * a",Btn(inside!=null?T("返回结果","Back"):T("返回目录","Catalog"),()=>{
                EndSearch();if(inside!=null){inside=null;search=submitted;}else{ResetMarket();feedKey=search="";}category=marketPage=0;Build();
            },"link","\uE72B").M(0,0,8),heading,Tick(T("隐藏仅查看","Hide view-only"),installableOnly,v=>{installableOnly=v;marketPage=0;MarketRows();}).M(6,0,18));
        visibleOffers=list.Skip(Math.Clamp(marketPage,0,Math.Max(0,(list.Length-1)/PageSize))*PageSize).Take(PageSize).ToList();
        foreach(var o in visibleOffers){
            if(!o.HasChinese&&P.Translations.TryGetValue(o.Id,out var v))o.Translation=v;
            if(P.Translations.TryGetValue("en|"+o.Id,out var en))o.EnglishSummary=en;
        }
        return list;
    }
}
