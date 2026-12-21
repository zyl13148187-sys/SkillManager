namespace SkillManager;
sealed partial class Main {
    readonly GitHubSession github;
    ContentControl accountSlot=new();
    string githubWait="";
    void AccountButton(){
        string name=github.Invalid?T("GitHub 重新登录","GitHub · sign in"):github.Account==""?T("GitHub 登录","Sign in to GitHub"):"@"+github.Account;
        if(name.Length>22)name=name[..20]+"…";
        var label=github.Quota is {} q&&q.Reset>DateTimeOffset.UtcNow?$"  ·  {q.Left}/{q.Limit}":"";
        var b=Btn(name+label,()=>AccountDialog(),"","\uE77B",T("GitHub 仓库搜索额度  ","GitHub repository quota  ")+GitHubSession.QuotaText(github.Quota));
        b.Height=32;b.Padding=new(10,0,10,0);
        accountSlot.Content=b;
    }
    void AccountDialog(GitHubSession? simulated=null){
        var github=simulated??this.github;
        if(busy)return;
        if(searching!=null){EndSearch();marketNote=T("搜索已停止。","Search stopped.");}
        var w=Dialog(T("GitHub 登录与搜索额度","GitHub account and search quota"),626,590);
        var panel=new ContentControl{HorizontalContentAlignment=H.Stretch};
        var note=Txt(github.StorageWarning,13,Gold,false,true);
        var code=Txt("",21,Blue,true);
        
        var closer=Btn(T("关闭","Close"),w.Close);
        var cancel=Btn(T("取消","Cancel"),()=>{},"danger");
        var remember=github.Remembered;
        bool device=false,changed=false;
        string id=P.GitHubClientId;
        CancellationTokenSource? pending=null;
        cancel.Visibility=Visibility.Collapsed;
        cancel.Click+=(_,_)=>pending?.Cancel();
        w.Closed+=(_,_)=>pending?.Cancel();
        void BrowseGitHub(string route){
            try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/"+route){UseShellExecute=true});}
            catch{note.Text=T("无法打开默认浏览器。","Cannot open the default browser.");}
        }
        void Paint(){
            var logged=github.Account!="";var state=Txt("",13,Muted,false,true);var quota=Txt("",13,Blue,true);
            state.Text=logged?"@"+github.Account+(github.Invalid?T("   ·   授权过期","   ·   expired"):github.Remembered?T("   ·   已记住","   ·   remembered"):T("   ·   仅本次","   ·   session only")):T("匿名搜索","Anonymous search");
            quota.Text=GitHubSession.QuotaText(github.Quota);
            var stack=Stack();
            var line=Row(Btn(T("刷新额度","Refresh quota"),()=>_=Work(false,github.Refresh),"link","\uE72C"));
            if(logged||github.StorageWarning!="")line.Children.Add(Btn(T("退出登录","Sign out"),()=>{
                try{github.Logout();changed=true;remember=false;note.Text=T("本机登录已清除。可到 GitHub 设置撤销令牌。","Cleared locally. Revoke the token in GitHub settings if needed.");Paint();}
                catch(Exception ex){note.Text=ex.Message;}
            },"danger").M(8));
            stack.Children.Add(Box(GridOf("* a",Stack(state,quota.M(0,5)),line),Paper,10,13,Edge));
            if(logged&&!github.Invalid){
                stack.Children.Add(Txt(T("已登录。联网搜索将使用此账号的公开仓库搜索额度。","Signed in. Public repository searches use this account’s quota."),15,Ink,true,true).M(0,21));
                stack.Children.Add(Txt(T("最近相同搜索缓存 3 分钟。点击刷新目录可重新查询。达到上限时会根据 GitHub 返回的时间等待，最多自动重试一次。","Identical queries are cached for 3 minutes. Refresh to bypass the cache. A rate-limited search retries once after GitHub’s delay."),13,Muted,false,true).M(0,10));
                stack.Children.Add(Txt(T("退出仅清除此管理器的登录，不会退出浏览器或影响 Git。","Signing out here leaves Git and browser sessions unchanged."),13,Muted,false,true).M(0,14));
            }else{
                stack.Children.Add(Txt(T("公开仓库搜索通常从每分钟 10 次提高到 30 次，实际以 GitHub 返回为准。","Public repository searches usually increase from 10 to 30 per minute. Actual limits may vary."),13,Muted,false,true).M(0,14));
                stack.Children.Add(Row(
                    Btn(T("访问令牌","Access token"),()=>{device=false;Paint();},device?"":"main"),
                    Btn(T("设备授权","Device flow"),()=>{device=true;Paint();},device?"main":"").M(8)).M(0,15,0,8));
                var field=new PasswordBox{Background=B(Paper),Foreground=B(Ink),CaretBrush=B(Blue),Padding=new(10,6,10,6),Height=39,MaxLength=1024};
                var clientId=Edit(id);clientId.TextChanged+=(_,_)=>id=clientId.Text;
                if(!device){
                    stack.Children.Add(GridOf("* a",Txt(T("在 GitHub 创建细粒度令牌，保留“仅公开仓库”，无需额外权限。","Create a fine-grained token with Public repositories only and no extra permissions."),13,Muted,false,true).M(0,0,10),
                        Btn(T("新建令牌","Create token"),()=>BrowseGitHub("settings/personal-access-tokens/new?name=Skill%20Manager%20Search&expires_in=30"),"link","\uE8A7")).M(0,4));
                    stack.Children.Add(Labelled(T("粘贴令牌，勿填写账号密码","Paste token, not your password"),field));
                }else{
                    stack.Children.Add(GridOf("* a",Txt(T("需要你自己的 GitHub OAuth App。请启用 Device Flow，只填写 Client ID。","Use your own GitHub OAuth app with Device Flow enabled. Enter only its client ID."),13,Muted,false,true).M(0,0,10),
                        Btn(T("应用设置","OAuth apps"),()=>BrowseGitHub("settings/developers"),"link","\uE8A7")).M(0,4));
                    stack.Children.Add(Labelled("OAuth Client ID",clientId));
                }
                stack.Children.Add(Tick(T("记住登录，保存到 Windows 凭据管理器","Remember in Windows Credential Manager"),remember,v=>remember=v).M(0,10));
                stack.Children.Add(GridOf("* a",Txt(T("只用于 GitHub API，不写入便携目录。","GitHub API only. No token in the portable folder."),12,Muted,false,true).M(0,0,9),
                    Btn(device?T("浏览器授权","Open browser"):T("验证并登录","Verify & sign in"),()=>_=Work(true,async ct=>{
                        if(device){
                            await github.Device(id,remember,v=>{
                                code.Text=v;note.Text=T("在 GitHub 核对应用名称并输入此代码。","Check the app name and enter this code on GitHub.");
                                BrowseGitHub("login/device");
                            },ct);
                            P.GitHubClientId=id.Trim();core.Db.Save();
                        }else{
                            string value=field.Password;field.Clear();
                            await github.Login(value,remember,ct);
                        }
                    }),"main")).M(0,12));
            }
            panel.Content=stack;
        }
        async Task Work(bool login,Func<CancellationToken,Task> task){
            if(pending!=null)return;
            using var cts=new CancellationTokenSource();pending=cts;
            panel.IsEnabled=false;cancel.Visibility=Visibility.Visible;
            note.Text=T("正在联系 GitHub…","Contacting GitHub…");
            try{
                await task(cts.Token);
                if(login){changed=true;note.Text=T("登录成功。","Signed in.");
                    try{await github.Refresh(cts.Token);}catch{note.Text=T("已登录，可稍后刷新额度。","Signed in. Refresh quota later.");}}
                else note.Text=T("额度已刷新。","Quota updated.");
            }catch(OperationCanceledException){note.Text=cts.IsCancellationRequested?T("已取消。","Cancelled."):T("请求超时。","Request timed out.");}
            catch(IOException ex){note.Text=ex.Message;}
            catch{note.Text=T("GitHub 暂时无法连接，请稍后重试。","GitHub is unavailable. Please retry later.");}
            finally{
                pending=null;code.Text="";panel.IsEnabled=true;cancel.Visibility=Visibility.Collapsed;
                if(w.IsVisible)Paint();
            }
        }
        Paint();
        w.Content=Dock(GridOf("* a",Atmosphere.Heading("GitHub",26),Badge(T("仓库搜索","Repository search"),Blue)).M(0,0,0,16),
            Scroll(panel),Stack(code,GridOf("* a a",note,cancel.M(8,0,8),closer).M(0,10))).M(23,19,23,20);
        w.ShowDialog();
        if(changed&&simulated==null){marketNote=T("GitHub 登录状态已更新。再次联网搜索即可生效。","GitHub sign-in updated. Search again to use this session.");}
        MarketRows();
    }
}
