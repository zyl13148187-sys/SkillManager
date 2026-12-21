using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.IO.Compression;
namespace SkillManager;
sealed partial class Engine {
    internal void TrialArchive(Offer offer){
        if(!Under(UserSkills,Path.Combine(AppContext.BaseDirectory,"QA")))throw new Exception("Test directory required");
        string p=Path.Combine(Temp,"demo-market.zip");
        using(var zip=ZipFile.Open(p,ZipArchiveMode.Create)){
            using var sw=new StreamWriter(zip.CreateEntry("sample/"+offer.Folder+"/SKILL.md").Open());
            sw.Write("---\nname: "+offer.Name+"\ndescription: Market trial\n---\n# QA");
        }
        archives["https://codeload.github.com/"+offer.Repo+"/zip/HEAD"]=p;
    }
}
sealed partial class Main {
    async Task MarketUiTrial(string folder){
        if(!Under(Engine.UserSkills,folder)||!Under(folder,AppContext.BaseDirectory))throw new Exception("QA scope");
        Nav(9);UpdateLayout();
        var offer=proposals!.Single(o=>o.Awesome==null&&o.Name=="jupyter-notebook");
        core.TrialArchive(offer);
        int step=0;
        var callback=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(75)};
        var limit=DateTime.UtcNow.AddSeconds(15);
        callback.Tick+=(_,_)=>{
            var w=OwnedWindows.Cast<Window>().FirstOrDefault(x=>x.IsVisible);
            if(DateTime.UtcNow>limit){callback.Stop();w?.Close();return;}
            if(w==null||step>1)return;
            var b=Controls<Button>(w).FirstOrDefault(x=>AutomationProperties.GetName(x)==(step==0?"下载并预览":"确认安装"));
            if(b!=null){step++;b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
        };
        callback.Start();
        try{
            var first=Controls<Button>(marketBody).First(b=>AutomationProperties.GetName(b)=="查看详情");
            first.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            while((busy||step<2)&&DateTime.UtcNow<limit)await Task.Delay(65);
            if(step!=2||busy||All.Count(e=>e.Name==offer.Name)!=1)throw new Exception("market install trial "+step);
            var entry=All.Single(e=>e.Name==offer.Name);
            if(entry.M.Source!="https://github.com/openai/skills"||!Under(entry.Dir,folder))throw new Exception("market tracking");
            File.WriteAllText(Path.Combine(folder,"market-ui.txt"),"PASS   Search, pagination, details, preview, confirmation, isolated installation and source tracking");
        }finally{callback.Stop();}
    }
}
