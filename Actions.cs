using Microsoft.Win32;
namespace SkillManager;
sealed partial class Main {
    Window Dialog(string title,int width=700,int height=620){
        var w=new Window{Title=title,Owner=this,Width=Math.Min(width,SystemParameters.WorkArea.Width-32),Height=Math.Min(height,SystemParameters.WorkArea.Height-42),MinWidth=500,MinHeight=340,ShowInTaskbar=false};
        Basic(w);w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        w.PreviewKeyDown+=(_,a)=>{if(a.Key==Key.Escape)w.Close();};return w;
    }
    void Info(string text)=>MessageBox.Show(this,text,AppName,MessageBoxButton.OK,MessageBoxImage.Information);
    bool Ask(string text)=>MessageBox.Show(this,text,AppName,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Inspect(string title,string value){
        var w=Dialog(title,820,645);var t=Edit(value,true,true);t.FontFamily=new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");
        w.Content=Dock(Txt(title,18,Ink,true).M(0,0,0,14),t,Btn(T("关闭","Close"),w.Close).M(0,12)).M(20,18,20,16);w.ShowDialog();
    }
    async Task Run(string label,Func<CancellationToken,Task> job,bool cancel=false){
        if(busy||checking!=null){if(checking!=null)Info(T("请先停止更新检查。","Stop the update check first."));return;}
        running=new();delay.Stop();
        var host=(FrameworkElement)Content;
        var toast=Stack(Txt(label,16,Ink,true),new ProgressBar{IsIndeterminate=true,Height=5,Width=310}.M(0,16,0,10));
        var progress=Txt("",12,Muted);progress.MaxWidth=390;toast.Children.Add(progress);
        if(cancel)toast.Children.Add(Btn(T("取消","Cancel"),()=>running?.Cancel()).M(0,10));
        var card=Box(toast,Paper,14,24,Edge);card.VerticalAlignment=V.Center;card.HorizontalAlignment=H.Center;
        var panel=new Grid();Content=null;host.IsEnabled=false;panel.Children.Add(host);panel.Children.Add(Box(card,"#600C1931",0));Content=panel;
        report=new Progress<string>(s=>progress.Text=s);
        string message="";
        try{await job(running.Token);}
        catch(OperationCanceledException){message=T("已取消","Cancelled");}
        catch(Exception ex){message=ex.Message;core.Log("ERROR "+ex);}
        finally{
            running.Dispose();running=null;report=null;panel.Children.Clear();Build();
            if(message!=""){status.Text=message;Info(message);}
        }
    }
    IProgress<string>? report;
    async Task Reload(){await Run(T("扫描本机技能","Scanning folders"),()=>Task.Run(core.Scan));}
    Task Run(string s,Func<Task> f)=>Run(s,_=>f());
    async Task CheckNet(Entry? target=null,bool awesomeOnly=false){
        if(checking!=null||busy)return;
        var list=core.Checkable(Agent).Where(e=>(target==null||e==target)&&(!awesomeOnly||FromAwesome(e))).ToArray();
        if(list.Length==0){Info(T("没有可检查的来源，请先在详情中关联仓库或文件夹。","Link a repository or local folder in Details first."));return;}
        if(awesomeOnly)foreach(var item in core.All)item.Pick=false;
        if(target==null)Nav(1);
        if(awesomeOnly){query.Text=Engine.AwesomeRepo;delay.Stop();RenderRows();}
        using var cancel=new CancellationTokenSource();
        checking=cancel;agentPicker.IsEnabled=false;
        int errors=0,done=0;
        checkMessage=T("正在检查更新…","Checking for updates…");status.Text=checkMessage;
        UpdateHeading();if(page<6)Actions();
        var token=cancel.Token;
        var work=list.Select(e=>(original:e,copy:e.PreviewCopy())).GroupBy(pair=>pair.copy.M.Source,StringComparer.OrdinalIgnoreCase).ToArray();
        try{
            core.ResetNet();
            await Task.Run(()=>Parallel.ForEachAsync(work,new ParallelOptions{MaxDegreeOfParallelism=3,CancellationToken=token},async (group,ct)=>{
                string? failedDownload=null;
                foreach(var pair in group){
                    ct.ThrowIfCancellationRequested();
                    var e=pair.copy;
                    try{
                        if(failedDownload!=null){Engine.Reset(e);e.Problem=failedDownload;}
                        else await core.Check(e,ct);
                    }catch(Exception ex)when(!ct.IsCancellationRequested){
                        e.Problem=ex.Message;if(ex is System.Net.Http.HttpRequestException)failedDownload=e.Problem;
                        core.Log("CHECK ERROR "+e.Name+" "+e.Problem);
                    }
                    await Dispatcher.InvokeAsync(()=>{
                        if(ct.IsCancellationRequested)return;
                        if(e.Problem!="")errors++;
                        pair.original.Receive(e);
                        done++;
                        status.Text=checkMessage=T($"正在检查 {done} / {list.Length}    ·    ",$"Checking {done} / {list.Length}    ·    ")+e.Name;
                        if(page==1&&(done%10==0||done==list.Length))RenderRows(false,true);
                        else if(page<6)foreach(var row in Controls<SkillLine>(rows))row.Refresh();
                    });
                }
            }),token);
            if(target==null&&!awesomeOnly)P.CheckTimes[Agent]=P.Last=DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            core.Db.Save();
        }catch(OperationCanceledException){ }
        catch(Exception ex){errors++;core.Log(ex.Message);Info(ex.Message);}
        finally{
            checking=null;checkMessage="";
            Build();
            status.Text=token.IsCancellationRequested?T($"已停止，检查完成 {done} 项",$"Stopped after {done} checks"):T($"已检查 {done} 项，差异 {list.Count(x=>x.Ready)} 项，失败 {errors} 项。",$"Checked {done} · changes {list.Count(x=>x.Ready)} · errors {errors}.");
        }
    }
    string Describe(Entry e)=>e.Name+"    "+e.Location+"    "+e.Dir;
    async void Toggle(bool enable){
        if(Agent is not ("Codex" or "*"))return;
        var list=Picks;
        if(list.Any(e=>!e.CanToggle||e.M.Locked)){Info(T("请取消勾选锁定项及没有 Codex 入口的项目。","Uncheck locked items and items without a Codex entry."));return;}
        if(!Ask(T("将备份并修改当前用户的 Codex 配置。重启 Codex 后生效，其他应用不变。","This backs up and changes user Codex settings. Restart Codex to apply. Other apps are unaffected.")+
            "\n\n"+(enable?T("启用","Enable"):T("停用","Disable"))+" × "+list.Count+"\n"+string.Join("\n",list.Take(10).Select(Describe))))return;
        bool ok=false;await Run(T("保存配置","Saving settings"),()=>Task.Run(()=>{core.Toggle(list,enable);list.ForEach(e=>e.Pick=false);ok=true;}));if(ok)status.Text=T("已保存，请重启 Codex。","Saved. Restart Codex.");
    }
    async Task Batch(string type,List<Entry> items){
        if(items.Count==0)return;
        if(items.Any(i=>!Engine.InScope(i,Agent)))throw new InvalidOperationException("Scope changed");
        string title=Reason(type);
        if(type!="backup"){
            if(items.All(i=>i.Kind==2&&!i.M.Locked)){
                if(Ask(T("这些技能由 CC Switch 管理。现在逐项备份并打开 CC Switch？请在其已安装列表中完成操作。","Managed by CC Switch. Back up these items and open CC Switch? Finish the operation in Installed.")+"\n\n"+string.Join(", ",items.Select(e=>e.Name))))await Handoff(items);
                return;
            }
            try{
                foreach(var e in items){
                    if(e.Kind==2)throw new InvalidOperationException(e.Name+T(" 是 CC Switch 共享副本，请在详情中备份，再到 CC Switch 执行卸载或更新。"," is managed by CC Switch. Back up in Details and update or uninstall in CC Switch."));
                    core.Guard(e);
                    if(type=="update"&&!e.Ready)throw new InvalidOperationException(e.Name+T(" 未通过更新检查，请取消勾选或先检查更新。"," is not ready. Uncheck it or check updates first."));
                }
            }catch(Exception ex){Info(ex.Message);return;}
            var w=Dialog(title,820,565);
            var notes=Stack();
            foreach(var e in items){
                var label=Stack(Txt(e.Name,14,Ink,true),Txt(e.Dir,12,Muted,false,true));
                if(e.IsShared)label.Children.Add(Txt(T("共享文件，将同时影响 ","Shared files affect ")+e.Audience,12,Gold,true,true));
                if(type=="update"){
                    label.Children.Add(Txt(Short(e.Before)+" → "+Short(e.Remote)+"     "+e.Why,12,Blue));
                    label.Children.Add(Txt(e.M.Source+"  /  "+e.M.Folder,12,Muted));
                    if(e.Ambiguous||e.Edited)label.Children.Add(Txt(e.Edited?T("检测到本地改动","Local edits detected"):T("缺少基准或上游移除了文件，请核对差异","Missing baseline or files removed upstream. Review the diff."),13,Gold,true));
                }
                notes.Children.Add(Box(GridOf("* a",label,type=="update"?Btn(T("对比","Diff"),()=>Inspect(e.Name,Engine.Diff(e.Dir,e.Stage))):new Border()),Paper,9,13,Edge).M(0,0,4,8));
            }
            var ok=Btn(T("确认","Confirm")+" · "+title,()=>w.DialogResult=true,type=="delete"?"danger":"main");
            string warning=type=="update"?T("将替换所选目录，包括本地修改。请核实来源和差异，确认信任后再继续。","Selected folders and local edits will be replaced. Verify the source and changes first."):
                T("将移除以下目录，可能影响其他读取这些文件的应用。","These folders will be removed. Other apps using them may be affected.");
            w.Content=Dock(Stack(Txt(title+"  ·  "+items.Count,20,Ink,true),Txt(warning,13,Red,false,true).M(0,10,0,15)),Scroll(notes),
                GridOf("* a a",Txt(T("每项均先备份并校验","Each item is backed up and verified first"),12,Green),Btn(T("取消","Cancel"),w.Close).M(0,0,8),ok).M(0,12)).M(22,20,22,20);
            if(w.ShowDialog()!=true)return;
        }
        List<string> fails=[];int done=0;
        await Run(title,()=>Task.Run(()=>{
            foreach(var e in items){
                report?.Report($"{done+fails.Count+1} / {items.Count}   {e.Name}");
                try{
                    if(type=="backup")core.Pack(e,"backup");
                    else if(type=="delete")core.Delete(e);
                    else core.Apply(e);
                    e.Pick=false;done++;
                }catch(Exception ex){fails.Add(e.Name+"   "+ex.Message);core.Log("FAIL "+e.Dir+" "+ex.Message);}
            }
            if(type!="backup")RefreshChanged(items);
        }));
        status.Text=title+T($"成功 {done} 项，失败 {fails.Count} 项",$" · {done} succeeded, {fails.Count} failed");
        if(fails.Count>0)Inspect(title,string.Join("\n",fails));
    }
    void RefreshChanged(List<Entry> changed){
        var saved=core.All.Except(changed).ToDictionary(e=>e.Dir,StringComparer.OrdinalIgnoreCase);core.Scan();
        for(int i=0;i<core.All.Count;i++)if(saved.TryGetValue(core.All[i].Dir,out var e)){e.Dup=core.All[i].Dup;e.Agents=core.All[i].Agents;e.Paths=core.All[i].Paths;core.All[i]=e;}
    }
    static string Reason(string s)=>s switch{"update"=>T("更新","Update"),"delete"=>T("删除","Delete"),"restore"=>T("恢复","Restore"),_=>T("备份","Backup")};
    async Task Recover(Backup b){
        if(!Ask(T("恢复到原路径。如果当前目录存在，会先备份当前版本。","Restore to the original path? The current version will be backed up first.")+"\n\n"+b.Info.Dir))return;
        await Run(Reason("restore"),()=>Task.Run(()=>{core.Restore(b);core.Scan();}));
    }
}
