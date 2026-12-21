namespace SkillManager;
sealed partial class Main {
    readonly Dictionary<string,(TextBlock text,Button action)> cards=[];
    List<Offer>? proposals;
    int marketPage;
    int PageSize=>ActualHeight>0&&ActualHeight<804?6:9;
    ScrollViewer marketScroll=new();
    ContentControl marketBody=new();
    TextBlock marketCount=Txt("");
    static string Maker(Offer o)=>o.Repo.Split('/')[0] switch{"anthropics"=>"Anthropic","openai"=>"OpenAI","vercel-labs"=>"Vercel","mattpocock"=>"Matt Pocock",_=>o.Repo.Split('/')[0]};
    static int Rank(Offer o){
        if(o.Awesome!=null)return o.Name switch{"sympy"=>21,"geospatial-python"=>22,"threejs-skills"=>23,"python-pro"=>24,"assembly-instructions"=>25,"requirements-writing"=>26,"csharp"=>27,"2d-games"=>28,"3d-games"=>29,_=>80};
        var order=Array.IndexOf(new[]{"jupyter-notebook","doc-coauthoring","web-design-guidelines","winui-app","tdd","webapp-testing","transcribe","algorithmic-art","playwright","aspnet-core","react-best-practices","code-review"},o.Folder.Split('/').Last());
        return order>=0?order:60;
    }
    void MarketRows(bool translate=true){
        if(page!=9||proposals==null)return;
        cards.Clear();var list=SelectOffers();
        int pages=Math.Max(1,(list.Length+PageSize-1)/PageSize);marketPage=Math.Clamp(marketPage,0,pages-1);
        marketCount.Text=T($"共 {list.Length} 项",$"{list.Length} results")+(online==null&&!InAwesome?T($"  ·  {list.Select(x=>x.Repo).Distinct().Count()} 个仓库",$"  ·  {list.Select(x=>x.Repo).Distinct().Count()} repositories"):"");
        var tiles=new Grid();
        for(int i=0;i<3;i++)tiles.ColumnDefinitions.Add(new());
        int idx=0;
        foreach(var offer in list.Skip(marketPage*PageSize).Take(PageSize)){
            if(idx%3==0)tiles.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var col=Accent(offer.Cat);
            var emblem=Box(Icon(Glyph(offer.Cat),col,19),Faint(col),10,10);
            var title=Stack(Txt(offer.Name,15,Ink,true),Txt(offer.Origin is "Local" or "Custom"?Maker(offer):offer.Origin+"  /  "+Maker(offer),12,Muted).M(0,3)).M(11);
            var description=Txt(offer.Title!=""?offer.Title:offer.Code,13.5,Muted,false,true);description.LineHeight=19;description.Height=39;description.ToolTip=offer.Title;
            bool installed=core.Scope(core.Target).Any(e=>offer.Address!=""&&Same(e.M.Source.TrimEnd('/'),offer.Address)&&
                (offer.Origin=="skills.sh"?Same(e.Name,offer.Name):e.M.Folder==offer.Folder));
            bool conflict=core.HasName(offer.Name);
            var action=Btn(!Engine.AllowedFor(offer,core.Target)?T("不兼容","Incompatible"):offer.Repository?T("浏览仓库","Browse"):!offer.Supported?T("仅查看","View only"):offer.Issue!=""?T("重试解析","Retry"):installed?T("已安装","Installed"):conflict?T("同名已存在","Name in use"):offer.Awesome!=null?T("预览安装","Preview"):offer.Website?offer.Site==null?T("解析来源","Resolve"):T("预览安装","Preview"):T("查看详情","Review"),()=>OfferView(offer),conflict?"flat":"link");
            cards[offer.Id]=(description,action);action.Height=31;action.Padding=new(8,0,8,0);
            var tile=Box(Stack(GridOf("a *",emblem,title),description.M(0,11,0,6),GridOf("* a",Badge(offer.Awesome!=null?offer.Section:offer.Origin=="Local"&&online==null?Cats[offer.Cat]:offer.Metric,col),action)),Dark?"#9A202841":Paper,14,15,Edge);
            tile.Cursor=Cursors.Hand;tile.MouseEnter+=(_,_)=>tile.BorderBrush=B(Blue);tile.MouseLeave+=(_,_)=>tile.BorderBrush=B(Edge);
            tile.MouseLeftButtonUp+=(_,ev)=>{if(!ev.Handled){ev.Handled=true;OfferView(offer);}};
            Grid.SetRow(tile,idx/3);Grid.SetColumn(tile,idx%3);tiles.Children.Add(tile.M(idx%3==0?0:6,0,idx%3==2?2:6,11));idx++;
        }
        marketBody.Content=list.Length==0?Txt(T("没找到匹配项，试试其他关键词。","No matches. Try another query."),15,Muted).M(10,25):tiles;
        marketScroll.ScrollToTop();
        Button Arrow(int step,string glyph,string tip){
            var b=Btn("",()=>{marketPage+=step;MarketRows();},"",glyph,tip);b.IsEnabled=marketPage+step>=0&&marketPage+step<pages;return b;
        }
        foot.Content=GridOf("* a",Txt(T("安装前请查看来源与文件，不会覆盖已有目录。","Review files first. Existing folders will not be replaced."),12,Muted),
            Row(Arrow(-1,"\uE76B",T("上一页","Previous")),Jump(pages),Arrow(1,"\uE76C",T("下一页","Next")))).M(0,9);
        if(checking==null){
            status.Text=marketNote!=""?marketNote:InAwesome?T("本地索引 · ","Local index · ")+(core.AwesomeStamp==""?T("随程序内置","Bundled"):core.AwesomeStamp)+T("   ·   刷新目录仅更新索引，点击预览时下载文件。","   ·   Refresh updates the index. Preview downloads files."):T("安装量按来源公布的数据排序，下载量和星标单独显示。","Install counts, downloads and stars are separate metrics.");status.ToolTip=status.Text;
        }
        if(translate&&(searching==null||githubWait!="")&&!busy)descriptions=TranslateItems(visibleOffers.Where(o=>(online!=null&&o.Origin!="Local"||o.Awesome?.ChineseText=="")&&NeedsDetails(o)).ToArray());
    }
    async Task RefreshMarket(){
        if(!CanDownload())return;
        if(InAwesome){
            ResetMarket();
            await Run(T("正在刷新 Agentic Awesome 索引","Refreshing Agentic Awesome index"),async ct=>{
                var entries=await Task.Run(()=>core.RefreshAwesome(ct),ct);
                proposals=[..proposals!.Where(o=>o.Awesome==null),..entries];
                marketNote=T($"索引已更新，共 {entries.Count} 项。",$"Updated local index · {entries.Count} skills.");
            },true);
            return;
        }
        if(online!=null||feedKey!=""&&!Engine.Indexed(feedKey)){EndSearch();core.ResetNet();await FindOnline(true);return;}
        ResetMarket();var next=new List<Offer>(proposals??LoadCatalog());List<string> errors=[];bool done=false;
        await Run(T("刷新公开技能目录","Refreshing catalog"),ct=>Task.Run(async()=>{
            core.ResetNet();
            foreach(var repo in Engine.Channels.Append(Engine.AwesomeRepo).Where(r=>(feedKey==""||feedKey==r)&&core.Feeds.Any(f=>f.Key==r&&f.Enabled))){
                ct.ThrowIfCancellationRequested();
                report?.Report(repo);
                try{
                    var items=repo==Engine.AwesomeRepo?await core.RefreshAwesome(ct):await core.CatalogFrom(repo,ct);next.RemoveAll(x=>x.Repo==repo);next.AddRange(items);
                }catch(Exception ex)when(!ct.IsCancellationRequested){errors.Add(repo+"   "+ex.Message);}
            }
            ct.ThrowIfCancellationRequested();core.SaveCatalog(next.Where(o=>o.Awesome==null).ToList());proposals=next;done=true;
        }),true);
        if(done){
            status.Text=T($"已载入 {next.Count} 项，{errors.Count} 个仓库保留原目录。",$"{next.Count} loaded. Kept prior entries for {errors.Count} repositories.");
            if(errors.Count!=0)Inspect(T("未刷新的仓库","Refresh errors"),string.Join("\n",errors));
        }
    }
    bool CanDownload(){
        if(checking!=null){Info(T("后台正在检查更新，请等待完成或在更新中心停止检查。","An update check is in progress. Wait or stop it in Updates."));return false;}
        return !busy;
    }
    void OfferView(Offer offer){
        if(offer.Repository){_=Browse(offer);return;}
        EndSearch();
        if(offer.Website&&offer.Site==null){
            _=ResolveAndReview(offer);return;
        }
        bool conflict=core.HasName(offer.Name);
        var w=Dialog(offer.Name,690,offer.Website||offer.Awesome!=null?650:490);
        var go=Btn(T("下载并预览","Download preview"),()=>w.DialogResult=true,"main","\uE8B7");go.IsEnabled=!conflict&&offer.Supported&&Engine.AllowedFor(offer,core.Target);
        var lead=Txt(offer.Title,14,Muted,false,true);
        var original=Txt("",13,Muted,false,true);
        var title=Stack(Txt(offer.Name,21,Ink,true),lead.M(0,7),original.M(0,9));
        void RefreshText(){
            lead.Text=offer.Title==""?offer.Code:offer.Title;
            original.Text=!English&&offer.Title!=offer.SourceText?offer.SourceText:"";
        }
        RefreshText();
        if(offer.Origin!="Local"&&NeedsDetails(offer))w.Loaded+=async(_,_)=>{
            await TranslateItems([offer]);
            if(w.IsVisible)RefreshText();
        };
        var url=Edit(offer.Link,true,true);url.Height=60;
        var body=Stack(title,Labelled(T("公开来源","Public source")+"  ·  "+offer.Metric,url),
            Txt(conflict?T("已有同名技能。请在「我的技能」中核对，当前目录不会被替换。","Name already present. Check My skills. This folder will not be replaced."):
                T("先下载到临时目录。下一步可查看完整说明和文件列表，再决定是否安装。","Download to temporary storage. Review instructions and files before installing."),13,conflict?Gold:Muted,false,true).M(0,14));
        if(offer.Awesome is {} entry){
            body.Children.Add(Txt(entry.Folder,13,Blue,true,true).M(0,12));
            body.Children.Add(Txt(T("上游风险标签 · ","Upstream risk · ")+entry.RiskText+"     Codex · "+entry.Codex+"     Claude · "+entry.Claude,13,Gold,false,true).M(0,8));
            if(entry.Blocked(core.Target))body.Children.Add(Txt(Engine.Restriction(core.Target),13,Red,true,true).M(0,8));
            if(entry.Setup)body.Children.Add(Txt(T("上游提示需要手动配置，请阅读技能说明。","Manual setup required. Review SKILL.md."),13,Gold,false,true).M(0,9));
            if(entry.Extra)body.Children.Add(Txt(T("按仓库实际目录补录，上游索引尚未收录。","Found in the repository outside its published index."),13,Muted,false,true).M(0,9));
            body.Children.Add(Txt(T("中文为参考译文。若单项下载受限，预览会回退到完整仓库归档。","The Chinese summary is a translation. Preview can fall back to a full archive."),12,Muted,false,true).M(0,9));
        }
        if(offer.Site is {} pub){
            var src=Edit(pub.Bundle!=""?pub.Bundle:pub.Address,true,true);src.Height=58;
            body.Children.Add(Labelled(pub.Bundle!=""?T("发布站点 · ZIP 下载后核对 SHA-256","Publisher ZIP · SHA-256 checked after download"):T($"发布站点 · {pub.Files.Length} 个文件，未提供整包校验值",$"Publisher · {pub.Files.Length} files, no archive digest"),src));
        }
        if(offer.Issue!="")body.Children.Add(Txt(offer.Issue,12,Gold,false,true));
        if(!English&&!P.Translate&&offer.Origin!="Local"&&offer.Translation==""&&!offer.HasChinese)body.Children.Add(Btn(T("用 MyMemory 翻译公开简介","Translate public summary with MyMemory"),()=>{w.Tag="zh";w.Close();},"link").M(0,10));
        if(!offer.Supported)body.Children.Add(Txt(T("未提供可验证的仓库，请查看来源页面。","No verifiable repository. See source page."),13,Gold));
        w.Content=Dock(Badge(Maker(offer)+"   /   "+offer.Section,Blue).M(0,0,0,13),Scroll(body),GridOf("* a a",new Border(),Btn(T("关闭","Close"),w.Close).M(0,0,8),go).M(0,14)).M(22,20,22,20);
        var accept=w.ShowDialog();EndSearch();if(accept==true)_=PreviewOffer(offer);else if(w.Tag as string=="zh")_=TranslateItems([offer],true);else MarketRows();
    }
    async Task PreviewOffer(Offer offer){
        if(!CanDownload())return;
        Package? pkg=null;
        await Run(T("正在下载预览","Downloading preview"),ct=>Task.Run(async()=>{
            report?.Report(offer.Code);
            pkg=await core.Preview(offer,ct);
        }),true);
        if(pkg==null)return;offer=pkg.Item;
        var w=Dialog(offer.Name,840,730);
        var text=Edit(pkg.Summary,true,true);
        var files=string.Join("\r\n",pkg.Snap.Files.Keys);var dest=Path.Combine(Engine.InstallFolder(core.Target),offer.Name);
        var go=Btn(T("确认安装","Install skill"),()=>w.DialogResult=true,"main","\uE896");
        var top=Stack(Txt(offer.Name,21,Ink,true),Txt(offer.Code+(offer.Site?.Type=="archive"?T("   ·   SHA-256 校验通过","   ·   SHA-256 verified"):""),12,Muted).M(0,5),
            Txt(T("安装到所选 Agent 的个人目录。技能可以包含脚本和操作指令，请先核对内容及许可。","Installs for the selected agent. Review instructions, scripts and licensing before proceeding."),13,Gold,false,true).M(0,9),
            Row(Btn("SKILL.md",()=>text.Text=pkg.Summary),Btn(T($"文件清单 · {pkg.Snap.Files.Count}",$"Files · {pkg.Snap.Files.Count}"),()=>text.Text=files).M(9),
            Btn(T("查看临时目录","Open preview folder"),()=>Open(pkg.Stage),"link")).M(0,12,0,9));
        w.Content=Dock(top,text,GridOf("* a a",Txt(dest,12,Muted),Btn(T("取消","Cancel"),w.Close).M(8,0,8),go).M(0,14)).M(22,22,22,22);
        if(w.ShowDialog()!=true)return;
        bool ok=false;
        await Run(T("正在安装","Installing"),()=>Task.Run(()=>{core.Install(pkg);RefreshChanged([]);ok=true;}));
        if(ok)status.Text=offer.Name+T(" 已安装并关联更新源，请重新加载 "," installed and linked. Reload ")+core.Target;
    }
}
