using System.Net;
using System.Net.Http;

namespace SkillManager;

sealed class ReleaseStub(string tag,string? json=null):HttpMessageHandler {
    public int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
        Calls++;
        token.ThrowIfCancellationRequested();
        if(req.Headers.Authorization!=null||req.Content!=null||req.Headers.Contains("Cookie"))throw new Exception("Sensitive request");
        if(req.Method==HttpMethod.Head&&req.RequestUri!.AbsoluteUri==AppRelease.Latest){
            if(json!=null)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MethodNotAllowed));
            var response=new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location=new Uri(tag.StartsWith("https:")?tag:"/zyl13148187-sys/SkillManager/releases/tag/"+tag,UriKind.RelativeOrAbsolute);
            return Task.FromResult(response);
        }
        if(req.Method!=HttpMethod.Get||req.RequestUri!.AbsoluteUri!="https://api.github.com/repos/zyl13148187-sys/SkillManager/releases/latest")
            throw new Exception("Unexpected endpoint");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json!)});
    }
}

static partial class Tests {
    public static async Task ReleaseCheck(string dir,bool live){
        var log=new List<string>();
        void Verify(bool ok,string test){if(!ok)throw new Exception(test);log.Add("PASS "+test);}
        async Task<Version> Read(string tag,string? json=null){
            using var http=new HttpClient(new ReleaseStub(tag,json));
            return await AppRelease.ReadAsync(default,http);
        }
        Verify(JsonSerializer.Deserialize<Prefs>("{}")!.CheckAppUpdates,"existing preferences default to on");
        Verify(await Read("v1.10.0")>new Version(1,9,99),"numeric comparison");
        Verify(await Read("V"+AppRelease.Current)==AppRelease.Current,"same version");
        Verify(await Read("1.0.0")<AppRelease.Current,"older release");
        Verify(await Read("","""{"draft":false,"prerelease":false,"tag_name":"v2.0.1"}""")==new Version(2,0,1),"HEAD blocked, public REST fallback");
        foreach(string tag in new[]{"v1.2.5-rc1","v1.3","v1.5.0?download=1","https://example.org/releases/tag/v2.0.0","v99999999999.0.0"}){
            try{await Read(tag);throw new Exception("Invalid tag accepted");}
            catch(InvalidDataException){Verify(true,"reject "+tag);}
        }
        foreach(var json in new[]{"""{"draft":true,"prerelease":false,"tag_name":"v3.0.0"}""","""{"draft":false,"prerelease":true,"tag_name":"v3.0.0"}"""}){
            try{await Read("",json);throw new Exception("Unpublished version accepted");}
            catch(InvalidDataException){Verify(true,"ignore draft or prerelease");}
        }
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        using var mock=new HttpClient(new ReleaseStub("v9.0.0"));
        try{await AppRelease.ReadAsync(cancel.Token,mock);throw new Exception("Ignored cancellation");}
        catch(OperationCanceledException){Verify(true,"cancellation");}
        if(live){
            var remote=await AppRelease.ReadAsync(default);
            Verify(remote.Major>=0,"live "+AppRelease.Latest+" v"+remote+" / local v"+AppRelease.Current);
        }
        File.WriteAllLines(Path.Combine(dir,"release-test.txt"),log);
    }
}

sealed partial class Main {
    async Task ReleaseTrial(string folder,Func<string,Task> shot){
        var log=new List<string>();
        void Verify(bool ok,string test){if(!ok)throw new Exception(test);log.Add("PASS "+test);}
        var originalOpen=openRelease;
        int opens=0;
        openRelease=info=>{
            Verify(info.UseShellExecute && info.FileName=="https://github.com/zyl13148187-sys/SkillManager/releases/latest" && info.Arguments=="","default browser and fixed destination");
            opens++;
        };
        using var newer=new HttpClient(new ReleaseStub("v"+new Version(AppRelease.Current.Major,AppRelease.Current.Minor,AppRelease.Current.Build+1)));
        using var same=new HttpClient(new ReleaseStub("v"+AppRelease.Current));
        using var offline=new HttpClient(new ReleaseStub("","bad JSON"));
        StartReleaseChecks();
        Verify(releaseTimer.IsEnabled,"startup scheduled");
        await CheckRelease(false,newer);
        Verify(releaseTimer.Interval==TimeSpan.FromHours(6)&&releaseNotice.Content!=null&&opens==0,"background check, six-hour interval, no forced launch");
        Nav(8);await shot("release-demo");
        void Press(string text){
            UpdateLayout();
            Controls<Button>(releaseNotice).Single(x=>Controls<TextBlock>(x).Any(t=>t.Text==text)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Press("前往下载");
        Verify(opens==1,"click notice");
        Press("\uE711");Nav(0);
        await CheckRelease(false,newer);
        Verify(releaseNotice.Content==null,"dismissed release stays hidden across navigation and polling");
        Switch(true,true);Nav(8);
        await CheckRelease(true,newer);await shot("release-demo-en");
        Press("Download");
        Verify(opens==2,"English manual recheck");
        await CheckRelease(false,offline);
        Verify(releaseFailed&&releaseTimer.Interval==TimeSpan.FromMinutes(30)&&HasUpgrade,"retry and retain previous result");
        await CheckRelease(true,same);
        Verify(!releaseFailed&&!HasUpgrade&&releaseNotice.Content==null,"current version no prompt");
        SetReleaseAuto(false);
        var blocked=new ReleaseStub("v2.0.0");
        using var http=new HttpClient(blocked);
        await CheckRelease(false,http);
        Verify(!releaseTimer.IsEnabled&&blocked.Calls==0,"disable stops scheduled network checks");
        await CheckRelease(true,same);
        Verify(!releaseTimer.IsEnabled&&latestRelease==AppRelease.Current,"manual check while disabled");
        SetReleaseAuto(true);
        StopReleaseChecks();
        Verify(!releaseTimer.IsEnabled,"timer stopped at close");
        openRelease=originalOpen;
        Switch(false,true);await shot("release-settings");Nav(0);
        File.WriteAllLines(Path.Combine(folder,"release-ui.txt"),log);
    }
}
