using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
namespace SkillManager;
sealed partial class Main {
    static IEnumerable<T> Controls<T>(DependencyObject root) where T:DependencyObject{
        if(root is T t)yield return t;
        for(int n=0;n<VisualTreeHelper.GetChildrenCount(root);n++)
            foreach(var item in Controls<T>(VisualTreeHelper.GetChild(root,n)))yield return item;
    }
    static void ShotWindow(Window w,string file){
        w.UpdateLayout();
        var grid=(FrameworkElement)w.Content;
        if(grid is Panel panel)panel.Background=B(Bg);
        var pic=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
        var backdrop=new DrawingVisual();
        using(var ctx=backdrop.RenderOpen())ctx.DrawRectangle(B(Bg),null,new Rect(0,0,pic.PixelWidth,pic.PixelHeight));
        pic.Render(backdrop);pic.Render(grid);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(pic));
        using var f=File.Create(file);encoder.Save(f);
    }
    public async Task UiTrial(string folder){
        var orig=Engine.Home;
        string trial=Path.Combine(folder,"Ui-"+Guid.NewGuid().ToString("N"));
        try{
            Engine.Home=trial;
            var first=Tests.Seed(Engine.UserSkills,"demo-one","v1");
            var other=Tests.Seed(Engine.UserSkills,"demo-two","v1");
            foreach(var name in new[]{"demo-one","demo-two"}){
                var release=Tests.Seed(Path.Combine(trial,"release"),name,"v2");
                P.Get(Path.Combine(Engine.UserSkills,name)).Source=release;
            }
            Nav(0);await Reload();
            if(All.Count!=2||All.Any(e=>!Under(e.Dir,trial)))throw new Exception("Unexpected test scope");
            await CheckNet();UpdateLayout();
            if(shown.Count!=2||!shown.All(e=>e.Ready))throw new Exception("Update list");
            var tick=Controls<CheckBox>(rows).First(c=>AutomationProperties.GetName(c)=="demo-one");
            tick.IsChecked=true;tick.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            UpdateLayout();
            if(Picks.Count!=1||Picks[0].Dir!=first)throw new Exception("Selection");
            ShotWindow(this,Path.Combine(folder,"updates.png"));
            var act=Controls<Button>(foot).Single(t=>AutomationProperties.GetName(t)=="更新所选");
            if(!act.IsEnabled)throw new Exception("Action not active");
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var confirm=OwnedWindows.Cast<Window>().Single();
                try{
                    ShotWindow(confirm,Path.Combine(folder,"confirm.png"));
                    var button=Controls<Button>(confirm).Single(b=>AutomationProperties.GetName(b)=="确认 · 更新");
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }catch{confirm.Close();throw;}
            }));
            act.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            for(int i=0;i<200&&busy;i++)await Task.Delay(50);
            if(busy||File.ReadAllText(Path.Combine(first,"data.txt"))!="v2"||File.ReadAllText(Path.Combine(other,"data.txt"))!="v1")throw new Exception("Update target");
            if(core.Backups().Count!=1)throw new Exception("Backup count");
            await CheckNet();
            if(All.Count(e=>e.Ready)!=1)throw new Exception("Recheck");
            Nav(6);ShotWindow(this,Path.Combine(folder,"backups.png"));
            await MarketUiTrial(folder);File.WriteAllText(Path.Combine(folder,"ui-flow.txt"),"PASS   2 checked for updates / 1 selected / confirmed / 1 changed / 1 untouched / 1 backup / recheck OK");
        }finally{Engine.Home=orig;}
    }
}
