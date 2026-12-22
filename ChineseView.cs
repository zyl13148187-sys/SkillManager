using System.Net.Http;
namespace SkillManager;
sealed partial class Main {
    CancellationTokenSource? wordsCts;
    List<Entry>? attempted;
    string wordState="";
    int PendingChinese=>All.Count(e=>e.MissingZh);
    static string WordError(Exception ex)=>ex switch {
        OperationCanceledException=>T("操作取消或超时","Cancelled or timed out"),
        IOException or InvalidDataException or ArgumentException=>ex.Message,
        HttpRequestException=>T("服务不可用，请检查网络和服务地址。","Check connection and endpoint."),
        _=>T("翻译失败，请检查语言包、密钥、接口和模型。","Check the pack, credentials, endpoint and model.")
    };
    FrameworkElement ChineseButton(){
        if(page!=0)return new Border();
        var n=PendingChinese;
        return Btn(wordsCts!=null?T("停止翻译","Stop translating"):n>0?T($"补齐中文 · {n}",$"Translate · {n}"):T("翻译设置","Translation"),
            ()=>{if(wordsCts!=null)wordsCts.Cancel();else if(n>0)StartFill(false);else TranslationDialog();},"","\uE775").M(0,0,9);
    }
    FrameworkElement TranslationSection(){
        var total=core.All.Count(x=>x.MissingZh);
        var note=T($"全库缺少中文 {total} 项  ·  已缓存 {core.Books.Count} 条",$"{total} missing across agents  ·  {core.Books.Count} cached");
        return GridOf("* a a",Stack(Txt(note,14,Ink,true),Txt(wordState!=""?wordState:PackStatus(),12,Muted,false,true).M(0,5)).M(0,0,9),
            Btn(T("翻译设置","Translation settings"),TranslationDialog).M(0,0,8),
            Btn(wordsCts!=null?T("停止翻译","Stop translating"):T("全库补齐中文","Fill all missing"),()=>{if(wordsCts!=null)wordsCts.Cancel();else StartFill(true);},"main"));
    }
    string PackStatus()=>core.Books.Offline.Ready?T("离线语言包已就绪","Offline pack ready"):T("未安装离线语言包","Offline pack not installed");
    void QueueChinese(){
        if(releaseStopped||qaWords||!P.AutoChinese||English||wordsCts!=null||attempted==core.All||(!core.Books.Offline.Ready&&!P.SendLocal))return;
        attempted=core.All;
        if(core.All.Any(e=>e.MissingZh))_=FillChinese(core.All.Where(e=>e.MissingZh).ToList());
    }
    bool qaWords=Environment.GetCommandLineArgs().Contains("--qa");
    void StartFill(bool all){
        var work=(all?core.All:All).Where(e=>e.MissingZh).ToList();
        if(work.Count==0){Info(T("中文介绍已齐全。","No missing Chinese descriptions."));return;}
        if(!core.Books.Offline.Ready&&!P.SendLocal){TranslationDialog();return;}
        _=FillChinese(work);
    }
    async Task FillChinese(List<Entry> work){
        if(wordsCts!=null)return;
        using var cts=new CancellationTokenSource();wordsCts=cts;
        var ct=cts.Token;
        int ok=0,bad=0;string error="";
        var inventory=core.All;
        void ShowStatus(){
            if(releaseStopped||busy||page==9||checking!=null)return;
            status.Text=wordState;
            if(page<6)UpdateHeading();
            else if(page==8&&wordsCts==null)ToolsPage();
        }
        wordState=T("正在补齐中文介绍…","Translating missing descriptions…");
        ShowStatus();
        try{
            foreach(var e in work){
                if(ct.IsCancellationRequested||inventory!=core.All||releaseStopped)break;
                if(!e.MissingZh)continue;
                try{
                    var result=await core.Books.Make(P,e.Name,e.About,true,false,ct);
                    if(ct.IsCancellationRequested||releaseStopped||inventory!=core.All)break;
                    if(!e.MissingZh)continue;
                    core.Books.Record(ChineseBooks.Key(e),result);e.Zh=result;ok++;
                    if(ok%10==0)await Task.Run(core.Books.Save);
                }catch(Exception ex){
                    if(ct.IsCancellationRequested)break;
                    bad++;error=WordError(ex);
                }
                wordState=T($"中文介绍  {ok+bad} / {work.Count}    失败 {bad}",$"Chinese  {ok+bad} / {work.Count}    Failed {bad}");
                if(!busy&&page<6&&checking==null&&!releaseStopped){
                    status.Text=wordState;
                    if((ok+bad)%5==0)RenderRows(false,true);
                }
            }
            if(ok>0)await Task.Run(core.Books.Save);
            wordState=T($"已补齐 {ok} 项",$"Translated {ok}")+(ct.IsCancellationRequested?T(" · 已停止"," · Stopped"):"")+(bad>0?T($" · {bad} 项失败  ",$" · {bad} failed  ")+error:"");
        }catch(Exception ex){wordState=WordError(ex);}
        finally{
            wordsCts=null;
            if(!releaseStopped){
                ShowStatus();
                if(!busy&&page<6)RenderRows(false,true);
                if(attempted==null||inventory!=core.All)QueueChinese();
            }
        }
    }

    void TranslationDialog(){
        var w=Dialog(T("翻译设置","Translation settings"),750,P.Translator>=2?786:570);
        void Fit(bool showAi){w.Height=Math.Min(showAi?786:570,SystemParameters.WorkArea.Height-42);}
        using var token=new CancellationTokenSource();
        w.Closed+=(_,_)=>token.Cancel();
        int mode=Math.Clamp(P.Translator,0,4);
        var url=Edit(P.ChatEndpoint);var model=Edit(P.ChatModel);
        var secret=new PasswordBox{Background=B(Paper),Foreground=B(Ink),Padding=new Thickness(9,6,9,6),Height=36,MaxLength=1200};
        bool auto=P.AutoChinese,online=P.Translate,fallback=P.FallbackChinese;
        var message=Txt("",12,Blue,false,true);
        var pack=Txt(PackStatus(),14,Ink,true);
        var allow=Tick(T("允许向已选服务发送本机技能名称和简介（可能计费）","Allow sending local names and descriptions to providers (charges may apply)"),P.SendLocal,_=>{});
        var ai=Stack();
        var keyHint=Txt("",12,Muted,false,true);
        var clear=Tick(T("删除此地址保存的密钥","Forget saved key for this endpoint"),false,_=>{});
        void RefreshSecret(){
            secret.Clear();clear.IsChecked=false;
            try{
                var stored=core.Books.Vault(url.Text).Load().key!="";
                keyHint.Text=stored?T("已保存在 Windows 凭据管理器，留空保留","Stored in Windows Credential Manager. Leave blank to keep."):T("密钥仅保存在 Windows 凭据管理器","Keys are stored only in Windows Credential Manager");
            }catch{keyHint.Text=T("请检查服务地址或 Windows 凭据管理器。","Check the endpoint or Windows Credential Manager.");}
        }
        url.TextChanged+=(_,_)=>{allow.IsChecked=false;RefreshSecret();};
        var choice=Combo([T("离线优先 · Argos","Offline first · Argos"),"MyMemory","DeepSeek · AI","OpenAI · AI",T("兼容接口 · AI","Compatible API · AI")],mode,i=>{
            mode=i;allow.IsChecked=false;
            if(i==2){url.Text="https://api.deepseek.com";model.Text="deepseek-v4-flash";}
            if(i==3){url.Text="https://api.openai.com/v1";model.Text="gpt-4.1-mini";}
            if(i==4){url.Text="";model.Text="";}
            ai.Visibility=i>=2?Visibility.Visible:Visibility.Collapsed;Fit(i>=2);RefreshSecret();
        });
        ai.Children.Add(GridOf("3* 2*",Labelled(T("服务地址","Base URL"),url).M(0,0,9),Labelled(T("模型","Model"),model)));
        ai.Children.Add(Labelled(T("API 密钥","API key"),secret));
        ai.Children.Add(keyHint.M(0,4));ai.Children.Add(clear);
        ai.Visibility=mode>=2?Visibility.Visible:Visibility.Collapsed;
        if(mode>=2)RefreshSecret();
        string ReadKey()=>secret.Password.Length>0?secret.Password.Trim():clear.IsChecked==true?"":core.Books.Vault(url.Text).Load().key;
        var install=Btn(T("安装语言包","Install pack"),()=>{});
        var test=Btn(T("测试连接","Test connection"),()=>{});
        var save=Btn(T("保存","Save"),()=>{},"main");
        void SetBusy(bool working){
            save.IsEnabled=test.IsEnabled=choice.IsEnabled=ai.IsEnabled=!working;
            install.IsEnabled=!working&&!core.Books.Offline.Ready;
        }
        SetBusy(false);
        install.Click+=async(_,_)=>{
            SetBusy(true);message.Text=T("正在下载…","Downloading…");
            try{
                var progress=new Progress<string>(s=>message.Text=T("下载并校验  ","Downloading and verifying  ")+s);
                await Task.Run(()=>core.Books.Offline.Install(null,progress,token.Token));
                pack.Text=PackStatus();message.Text=T("已安装，点击保存后可后台补译。","Ready. Save to start background translation.");
            }catch(Exception ex){message.Text=WordError(ex);}
            finally{SetBusy(false);}
        };
        test.Click+=async(_,_)=>{
            SetBusy(true);message.Text=T("正在测试…","Testing…");
            try{
                const string sample="Create and edit spreadsheets with formulas and charts.";
                var result=mode switch{
                    0=>await core.Books.Offline.Translate(sample,token.Token),
                    1=>await Engine.TranslatePublic(sample,token.Token),
                    _=>await ChineseBooks.Summarize(url.Text,model.Text,ReadKey(),"Spreadsheet",sample,token.Token)
                };
                message.Text=ChineseBooks.Valid(result)?T("测试成功  ·  ","Connected  ·  ")+result:T("未返回中文","No Chinese response");
            }catch(Exception ex){message.Text=WordError(ex);}
            finally{SetBusy(false);}
        };
        save.Click+=(_,_)=>{
            try{
                if(mode>=2){
                    if(string.IsNullOrWhiteSpace(model.Text))throw new ArgumentException(T("请填写模型名称。","Enter the model name."));
                    var vault=core.Books.Vault(url.Text);
                    if(clear.IsChecked==true)vault.Clear();
                    else if(secret.Password.Trim()!="")vault.Store("translation",secret.Password.Trim());
                }
                wordsCts?.Cancel();
                P.Translator=mode;P.ChatEndpoint=url.Text.Trim();P.ChatModel=model.Text.Trim();
                P.SendLocal=allow.IsChecked==true;P.AutoChinese=auto;P.Translate=online;P.FallbackChinese=fallback;
                core.Db.Save();attempted=null;wordState="";w.DialogResult=true;
            }catch(Exception ex){message.Text=WordError(ex);}
        };
        var panel=Stack(
            Box(GridOf("* a",Stack(pack,Txt(T("首次下载约 120 MB，校验后在本地运行，无需单独安装 Python。","About 120 MB once. Runs locally with its own Python runtime."),12,Muted,false,true).M(0,5)),install.M(10)),Tint,11,15),
            Labelled(T("翻译引擎","Provider"),choice),ai,
            Txt(T("AI 引擎生成简短用途说明。服务不可用时优先回退到已安装的离线包。","AI providers summarize skills. When unavailable, the installed offline pack is used."),12,Muted,false,true).M(0,7,0,9),
            Tick(T("后台补齐本机缺少的中文介绍","Fill missing local descriptions in the background"),auto,v=>auto=v),
            Tick(T("自动翻译市场当前页的公开简介","Translate public summaries on the current market page"),online,v=>online=v),
            Tick(T("允许用 MyMemory 作为在线备用","Allow MyMemory online fallback"),fallback,v=>fallback=v),
            allow,Txt(T("默认只在本机处理本地技能。开启上项后，所选在线引擎及已启用的备用服务可能收到名称与简介。不会上传文件、路径或备注。","Local processing is the default. If enabled, the chosen and fallback services may receive names and descriptions. Files, paths and notes are excluded."),12,Muted,false,true).M(0,6));
        w.Content=Dock(Txt(T("中文介绍与翻译","Chinese descriptions"),22,Ink,true).M(0,0,0,16),
            Scroll(panel.M(0,0,10)),GridOf("a * a a",test,message.M(12,0,10),Btn(T("关闭","Close"),w.Close).M(0,0,8),save).M(0,14)).M(24,20,24,22);
        if(w.ShowDialog()==true)Build();
    }
}
