using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Net.Http;
namespace SkillManager;
sealed partial class Main {
    void GitHubWindowTrial(string folder){
        var handler=new Tests.SimulatedGitHub();
        handler.Responses.Enqueue(_=>new System.Net.Http.HttpResponseMessage(){Content=new StringContent("{\"login\":\"demo\"}")});
        handler.Responses.Enqueue(_=>new System.Net.Http.HttpResponseMessage(){Content=new StringContent(JsonSerializer.Serialize(new{resources=new{search=new{limit=30,remaining=25,reset=DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds()}}}))});
        using var http=new HttpClient(handler);
        var simulated=new GitHubSession(null,http);
        int step=0;
        var timer=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=TimeSpan.FromMilliseconds(120)};
        var until=DateTime.UtcNow.AddSeconds(12);
        timer.Tick+=(_,_)=>{
            var dialog=OwnedWindows.Cast<Window>().LastOrDefault();
            if(DateTime.UtcNow>until){timer.Stop();dialog?.Close();return;}
            if(dialog==null)return;
            var label=step switch{0=>"设备授权",1=>"访问令牌",2=>"验证并登录",3=>"退出登录",_=>"关闭"};
            var button=Controls<Button>(dialog).FirstOrDefault(b=>AutomationProperties.GetName(b)==label);
            if(button==null||!button.IsEnabled)return;
            if(step==2)Controls<PasswordBox>(dialog).Single().Password="unit_test_placeholder_0123456789";
            if(step==3&&(simulated.Account!="demo"||simulated.Quota?.Left!=25))return;
            if(step==4)timer.Stop();
            step++;button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        };
        timer.Start();
        try{AccountDialog(simulated);}finally{timer.Stop();}
        if(step!=5||simulated.Account!=""||handler.Calls!=2)throw new Exception("Sign-in window test "+step);
        File.WriteAllText(Path.Combine(folder,"github-ui.txt"),"PASS WPF simulated device tab, token sign-in, quota and logout");
    }
}
