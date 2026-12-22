using System.Windows.Threading;
namespace SkillManager;
static class Program {
    [STAThread]
    public static int Main(string[] args){
        #if VERIFY_ORIGINS
        if(args.Contains("--verify-origins")){Engine.VerifyOrigins().GetAwaiter().GetResult();return 0;}
#endif
        bool language=args.Contains("--language-test")||args.Contains("--install-language")||args.Contains("--audit-chinese")||args.Contains("--fill-chinese");
        bool releaseTest=args.Contains("--release-test");
        bool qa=args.Contains("--qa"),net=args.Contains("--net-test"),market=args.Contains("--market-test"),online=args.Contains("--online-test"),sites=args.Contains("--sites-test"),gitTest=args.Contains("--github-test"),awesome=args.Contains("--awesome-test");
        string root=AppContext.BaseDirectory;
        string test=Path.Combine(root,"QA");
        try{
            if(qa||net||market||online||sites||gitTest||awesome||releaseTest||language){
                Directory.CreateDirectory(test);
                if(language)return Tests.Language(args,root,test).GetAwaiter().GetResult();
                if(releaseTest){Tests.ReleaseCheck(test,args.Contains("--live-release")).GetAwaiter().GetResult();return 0;}
                if(awesome){Tests.Awesome(test).GetAwaiter().GetResult();return 0;}
                if(gitTest){Tests.GitHub(test,args.Contains("--vault-test")).GetAwaiter().GetResult();return 0;}
                if(sites){Tests.Sites(test).GetAwaiter().GetResult();return 0;}
                if(online){Tests.Online(test).GetAwaiter().GetResult();return 0;}
                if(market){Tests.Market(test).GetAwaiter().GetResult();return 0;}
                if(net){Tests.Remote(test).GetAwaiter().GetResult();return 0;}
                Tests.Local(test).GetAwaiter().GetResult();
            }
            using var gate=new Mutex(true,qa?"SkillManager.QA."+Environment.ProcessId:"Local\\SkillManager.Personal.1",out bool first);
            if(!first){MessageBox.Show("Skill 管理器已运行 / Skill Manager is already running.");return 1;}
            var app=new Application();
            if(qa)root=Path.Combine(test,Guid.NewGuid().ToString("N"));
            using var core=new Engine(root);
            if(qa&&args.Contains("--qa-pack")){
                core.Books.Offline.Install(Path.Combine(AppContext.BaseDirectory,"archives"),null,default).GetAwaiter().GetResult();
                core.P.FallbackChinese=false;
            }
            app.DispatcherUnhandledException+=(_,e)=>{
                core.Log(e.Exception.ToString());
                if(qa){File.WriteAllText(Path.Combine(test,"error.log"),e.Exception.ToString());app.Shutdown(2);}
                else MessageBox.Show(e.Exception.Message,AppName,MessageBoxButton.OK,MessageBoxImage.Error);
                e.Handled=true;
            };
            if(qa&&File.Exists(Path.Combine(test,"baseline.json"))){
                var snapshot=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(Path.Combine(test,"baseline.json")))!;
                core.P.Items=snapshot.Items;
            }
            if(!core.P.NewTheme){core.P.Dark=true;core.P.NewTheme=true;}
            var window=new Main(core);
            window.ContentRendered+=Handler;
            async void Handler(object? sender,EventArgs ev){
                window.ContentRendered-=Handler;
                if(!qa)window.StartReleaseChecks();
                await window.Init();
                if(qa){
                    await window.Qa(test);
                    app.Shutdown();
                }
            }
            if(qa){window.ShowInTaskbar=false;window.Left=-6000;window.Top=-6000;window.WindowStartupLocation=WindowStartupLocation.Manual;window.ShowActivated=false;}
            return app.Run(window);
        }catch(Exception ex){
            if(qa||net||market||online||sites||gitTest||awesome||releaseTest||language)File.WriteAllText(Path.Combine(test,"error.log"),ex.ToString());
            else MessageBox.Show(ex.Message,"Skill Manager");
            return 2;
        }
    }
}
sealed partial class Main {
    public async Task Qa(string folder){
        File.WriteAllLines(Path.Combine(folder,"scan.txt"),All.Select(e=>$"{e.Name}\t{e.Location}\t{e.Zh.StartsWith("尚无")}\t{e.M.Source!=""}\t{e.Dup}\t{e.CanToggle}\t{e.Nested}"));
        async Task Shot(string name){
            await Dispatcher.InvokeAsync(UpdateLayout,DispatcherPriority.ApplicationIdle);
            var visual=(FrameworkElement)Content;
            var screen=new RenderTargetBitmap((int)visual.ActualWidth,(int)visual.ActualHeight,96,96,PixelFormats.Pbgra32);
            screen.Render(visual);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(screen));using var file=File.Create(Path.Combine(folder,name+".png"));png.Save(file);
        }
        await Shot("zh");
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=OwnedWindows.Cast<Window>().Last();ShotWindow(w,Path.Combine(folder,"translation-settings.png"));w.Close();
        }));
        TranslationDialog();
        await DescriptionUiTrial(folder);
        await ReleaseTrial(folder,Shot);
        File.WriteAllLines(Path.Combine(folder,"scope.txt"),new[]{"Unique directories "+core.All.Count,"Read errors "+core.Errors}
            .Concat(core.All.SelectMany(e=>e.Agents).Distinct().Order().Select(a=>a+"  "+core.Scope(a).Count+" / "+core.Checkable(a).Count+" linked")));
        var original=Agent;
        if(core.Scope("Claude Code").Count>0){
            All[0].Pick=true;SetAgent("Claude Code");
            if(core.All.Any(x=>x.Pick)||shown.Any(x=>!x.Agents.Contains("Claude Code")))throw new Exception("Agent switch");
            SetAgent(original);UpdateLayout();
        }
        await Bench(folder);
        Nav(9);await Shot("market");
        ChooseAwesome();await Shot("awesome");
        libraryFilter=2;MarketRows();await Shot("installed");libraryFilter=0;MarketRows();
        if(!InAwesome||sections.Length!=133||core.IndexRequests!=0||core.ArchiveRequests!=0)throw new Exception("Offline catalog");
        query.Text="符号数学";delay.Stop();MarketRows();
        if(!visibleOffers.Any(o=>o.Name=="sympy"))throw new Exception("Chinese query");
        query.Text="";delay.Stop();category=Array.IndexOf(sections,"super-code");Build();await Shot("languages");
        if(category<=0||visibleOffers.Any(o=>o.Awesome?.Category!="super-code"))throw new Exception("Category filter");
        query.Text="csharp";delay.Stop();MarketRows();
        if(visibleOffers.Count!=1||visibleOffers[0].Folder!="skills/super-code/csharp"||core.IndexRequests!=0||core.ArchiveRequests!=0)throw new Exception("Folder filter");
        File.WriteAllText(Path.Combine(folder,"awesome-ui.txt"),"PASS Built-in catalog, Chinese search, 132 categories, nested skill. Index requests 0, archive downloads 0.");
        Nav(9);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=OwnedWindows.Cast<Window>().Last();ShotWindow(w,Path.Combine(folder,"github.png"));w.Close();
        }));
        AccountDialog();
        GitHubWindowTrial(folder);
        string live=Path.Combine(folder,"query.json");
        if(Environment.GetCommandLineArgs().Contains("--online-ui")){
            query.Text="pdf";delay.Stop();await FindOnline();
            await descriptions;
            await Shot("online");
            var batch=visibleOffers.Where(o=>o.Website).ToList();
            File.WriteAllLines(Path.Combine(folder,"language.txt"),batch.Select(o=>o.Name+" "+o.Site?.Type+" "+o.Title));
            if(batch.FirstOrDefault(o=>o.Site!=null&&o.Translation!="") is Offer detail){
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var w=OwnedWindows.Cast<Window>().Last();
                    ShotWindow(w,Path.Combine(folder,"publisher.png"));w.Close();
                }));
                OfferView(detail);await descriptions;
            }
            if(batch.Count!=0&&batch.All(o=>o.Site==null||o.Translation==""))throw new Exception("No website translation");
            Switch(true,true);await descriptions;await Shot("online-en");
            if(batch.Any(o=>o.SourceText!=""&&!ChineseText(o.SourceText)&&o.Title!=o.SourceText))throw new Exception("Original English lost");
            Switch(false,true);await descriptions;
            File.WriteAllLines(Path.Combine(folder,"online-ui.txt"),online!.GroupBy(o=>o.Origin).Select(g=>g.Key+" "+g.Count()).Append(marketNote));
            if(online!.Count==0||visibleOffers[0].Installs!=online!.Max(x=>x.Installs))throw new Exception("Live ranking");
            Nav(9);
        }else if(File.Exists(live)){
            online=JsonSerializer.Deserialize<List<Offer>>(File.ReadAllText(live))!;
            search=submitted="pdf";Build();await Shot("online");
            if(visibleOffers.Count==0||visibleOffers.First().Installs!=online.Max(o=>o.Installs))throw new Exception("install ranking");
            Nav(9);
        }
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=OwnedWindows.Cast<Window>().Last();
            ShotWindow(w,Path.Combine(folder,"feeds.png"));w.Close();
        }));
        ManageFeeds();
        query.Text="jupyter";delay.Stop();MarketRows();
        await Dispatcher.InvokeAsync(UpdateLayout,DispatcherPriority.ApplicationIdle);
        if(!Controls<TextBlock>(marketBody).Any(t=>t.Text=="jupyter-notebook"))throw new Exception("market search "+marketCount.Text);
        Nav(0);
        if(All.Count>1){All[0].Pick=true;All[1].Pick=true;RenderRows();}
        Switch(true,true);Width=1110;Height=700;
        await Shot("en");Nav(9);await Shot("market-en");marketPage=1;MarketRows();if(!marketCount.Text.Contains(proposals!.Count.ToString()))throw new Exception("market paging");
        foreach(int n in new[]{1,2,3,4,5,6,7,8}){Nav(n);UpdateLayout();}
        await Shot("settings");
        Switch(false,false);Nav(0);query.Text="pdf";RenderRows();
        if(shown.Any(i=>i.Name.Contains("pdf"))){
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var d=OwnedWindows.Cast<Window>().Last();d.UpdateLayout();
                var v=(FrameworkElement)d.Content;((DockPanel)v).Background=B(Bg);var r=new RenderTargetBitmap((int)d.ActualWidth,(int)d.ActualHeight,96,96,PixelFormats.Pbgra32);
                r.Render(v);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(r));using var f=File.Create(Path.Combine(folder,"details.png"));png.Save(f);d.Close();
            }));
            Details(shown.First(i=>i.Name.Contains("pdf")));
        }
        File.WriteAllText(Path.Combine(folder,"ui.txt"),$"passed: {All.Count} skills, {core.Errors} scan errors, {shown.Count} PDF search matches");
        await UiTrial(folder);
    }
}
