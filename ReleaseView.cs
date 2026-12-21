using System.Diagnostics;
using System.Net.Http;
using System.Windows.Threading;
namespace SkillManager;

sealed partial class Main {
    readonly DispatcherTimer releaseTimer=new(DispatcherPriority.Background);
    ContentControl releaseNotice=new();
    ContentControl? releaseSettings;
    CancellationTokenSource? releaseRequest;
    Version? latestRelease, dismissedRelease;
    bool releaseStopped, releaseFailed;
    bool HasUpgrade=>latestRelease!=null && latestRelease>AppRelease.Current;

    public void StartReleaseChecks(){
        if(releaseStopped)return;
        releaseTimer.Tick+=ReleaseTick;
        ScheduleRelease(TimeSpan.FromSeconds(3));
    }
    void ScheduleRelease(TimeSpan delay){
        releaseTimer.Stop();
        if(releaseStopped||!P.CheckAppUpdates)return;
        releaseTimer.Interval=delay;
        releaseTimer.Start();
    }
    void ReleaseTick(object? sender,EventArgs e){
        releaseTimer.Stop();
        if(P.CheckAppUpdates)_=CheckRelease();
    }
    void StopReleaseChecks(){
        releaseStopped=true;
        releaseTimer.Stop();
        releaseTimer.Tick-=ReleaseTick;
        releaseRequest?.Cancel();
    }
    void SetReleaseAuto(bool enable){
        P.CheckAppUpdates=enable;
        core.Db.Save();
        if(enable)ScheduleRelease(TimeSpan.FromSeconds(1));
        else {
            releaseTimer.Stop();
            releaseRequest?.Cancel();
            dismissedRelease=latestRelease;
            DrawRelease();
        }
    }

    async Task CheckRelease(bool manual=false,HttpClient? testClient=null){
        if(releaseStopped || releaseRequest!=null || (!manual&&!P.CheckAppUpdates))return;
        releaseTimer.Stop();
        using var request=new CancellationTokenSource();
        releaseRequest=request;
        DrawRelease();
        try {
            var result=await AppRelease.ReadAsync(request.Token,testClient);
            if(request.IsCancellationRequested)return;
            latestRelease=result;
            releaseFailed=false;
            if(manual)dismissedRelease=null;
        }catch(Exception e) when(e is HttpRequestException or OperationCanceledException or IOException or InvalidDataException
            or JsonException or KeyNotFoundException or InvalidOperationException or FormatException){
            if(!request.IsCancellationRequested)releaseFailed=true;
        }finally{
            releaseRequest=null;
            if(!releaseStopped){
                DrawRelease();
                ScheduleRelease(releaseFailed?TimeSpan.FromMinutes(30):TimeSpan.FromHours(6));
            }
        }
    }
    Action<ProcessStartInfo> openRelease=info=>Process.Start(info);
    void VisitLatest(){
        try{openRelease(AppRelease.Browser());}
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException){
            Info(T("无法打开默认浏览器，请访问：","Could not open your default browser. Visit:")+"\n"+AppRelease.Latest);
        }
    }

    void DrawRelease(){
        releaseNotice.Content=null;
        if(HasUpgrade&&dismissedRelease!=latestRelease){
            var later=Btn("",()=>{dismissedRelease=latestRelease;DrawRelease();},"flat","\uE711",T("本次运行不再提示此版本","Dismiss this version for this session"));
            later.Width=26;later.Height=26;later.Padding=new Thickness(0);
            var title=Txt(T("发现新版本","Update available"),13,Blue,true);
            var go=Btn(T("前往下载","Download"),VisitLatest,"main","\uE8A7",AppRelease.Latest);
            go.Height=32;
            releaseNotice.Content=Box(Stack(GridOf("* a",title,later),Txt("v"+latestRelease,14,Ink,true).M(0,0,0,8),go),
                Faint(Blue),10,10,Edge).M(0,6,0,2);
        }
        if(releaseSettings==null)return;
        bool pending=releaseRequest!=null;
        string label=pending?T("正在检查 GitHub 正式版…","Checking GitHub releases…"):
            releaseFailed?T("检查失败，请稍后重试或打开发布页。","Check failed. Retry or open the releases page."):
            HasUpgrade?T($"可更新至 v{latestRelease}",$"Version {latestRelease} available"):
            latestRelease==null?T("从 GitHub 检查最新正式版","Check GitHub for the latest stable release"):
            T("当前已是最新版本","You're up to date");
        var check=Btn(T("检查软件更新","Check for updates"),()=>_=CheckRelease(true),HasUpgrade?"":"main","\uE72C");
        check.IsEnabled=!pending;
        var visit=Btn(HasUpgrade?T("前往下载","Download"):T("最新发布页","Latest release"),VisitLatest,HasUpgrade?"main":"link","\uE8A7",AppRelease.Latest);
        var state=Stack(Txt("Skill Manager  v"+AppRelease.Current,14,Ink,true),Txt(label,13,releaseFailed?Gold:HasUpgrade?Blue:Muted,false,true).M(0,4));
        releaseSettings.Content=GridOf("* a a",state.M(0,0,8),check.M(0,0,8),visit);
    }
}
