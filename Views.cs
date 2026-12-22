using Microsoft.Win32;
namespace SkillManager;
sealed partial class Main {
    static FrameworkElement Labelled(string name,FrameworkElement value){
        System.Windows.Automation.AutomationProperties.SetName(value,name);
        return Stack(CaptionStatic(name).M(0,12,0,5),value);
    }
    static TextBlock CaptionStatic(string text)=>Txt(text,12,Muted,true);
    void Details(Entry e){
        var m=e.M;
        var w=Dialog(e.Name,850,805);
        var content=Stack();
        void Add(UIElement item)=>content.Children.Add(item);
        string initial=e.ChineseInfo;
        var zh=Edit(initial,true);zh.Height=78;
        string proposed="";
        var tag=Edit(m.Tag);var note=Edit(m.Note);
        var sourceBox=Edit(m.Source);var branch=Edit(m.Branch);var sub=Edit(m.Folder);
        bool locked=m.Locked,local=m.Local;
        string? external=e.Kind==7&&!e.Linked&&!e.Nested&&!e.GitFolder?Engine.OtherDirs().FirstOrDefault(r=>Same(Path.GetDirectoryName(e.Dir)!,r.Value)).Key:null;
        bool manage=external!=null&&m.InstalledFor==external;
        var protect=Tick(T("锁定此技能","Lock changes"),locked,x=>locked=x);
        var custom=Tick(T("自建技能，跳过更新","Local only, skip updates"),local,x=>local=x);
        bool Save(){
            if(checking!=null){MessageBox.Show(w,T("请在检查完成后保存。","Wait for checks to finish before saving."));return false;}
            var edited=zh.Text.Trim();
            if(edited!=initial.Trim()&&edited!=""&&!ChineseBooks.Valid(edited)){MessageBox.Show(w,T("请填写中文介绍或留空。","Enter a Chinese description or clear the field."));return false;}
            string src=local?"":sourceBox.Text.Trim(),br=branch.Text.Trim(),folder=sub.Text.Trim().Replace('\\','/').Trim('/');
            try{Engine.Validate(new(){Source=src,Branch=br,Folder=folder});}
            catch(Exception ex){MessageBox.Show(w,ex.Message);return false;}
            if(external!=null&&manage!=(m.InstalledFor==external)){
                if(manage&&MessageBox.Show(w,T("允许管理器更新和删除此目录？请避免与原客户端同时维护同一副本。","Allow updates and deletion here? Avoid concurrent changes in the original client.")+"\n\n"+e.Dir,AppName,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
                m.InstalledFor=manage?external:"";Engine.Reset(e);
            }
            if(m.Source!=src||m.Branch!=br||m.Folder!=folder||m.Local!=local){
                m.Ignore=m.Commit=m.Baseline="";m.PublisherId=m.Provider=m.Origin=m.OriginEn="";Engine.Reset(e);
            }
            
            m.Source=src;m.Folder=folder;m.Branch=br;m.Local=local;m.Tag=tag.Text.Trim();m.Note=note.Text.Trim();m.Locked=locked;
            if(zh.Text.Trim()!=initial.Trim()){
                var value=zh.Text.Trim();
                
                if(value==proposed&&proposed!=""){core.Books.Record(ChineseBooks.Key(e),value);core.Books.Save();e.Zh=value;value="";}
                m.TranslationSource="";m.Zh=value;
            }
            core.Db.Save();category=0;return true;
        }
        Add(GridOf("* a a",Txt(e.Location+"    /    "+e.Category,14,Blue,true),
            Btn(T("打开目录","Open folder"),()=>Open(e.Dir),"link","\uE8B7"),
            Btn(T("查看原文","SKILL.md"),()=>Inspect(e.Name,File.ReadAllText(Path.Combine(e.Dir,"SKILL.md"))),"link","\uE8A5")));
        Add(Txt(string.Join("\n",e.Paths.Prepend(e.Dir).Distinct().Take(3))+(e.Paths.Count>3?T($"\n其余 {e.Paths.Count-3} 个链接见下方关联列表",$"\nAdditional links · {e.Paths.Count-3}"):""),12,Muted,false,true).M(0,6));
        Add(Txt(T("版本  ","Version  ")+(e.Version!=""?e.Version:m.Commit!=""?Short(m.Commit):e.Before!=""?Short(e.Before):"—")+
          T("     文件修改时间  ","     Modified  ")+File.GetLastWriteTime(Path.Combine(e.Dir,"SKILL.md")).ToString("g"),12,Muted).M(0,5));
        Add(Txt(T("关联 Agent    ","Agents    ")+e.Audience,13,Blue,true,true).M(0,8));
        if(m.Origin!="")Add(Box(Stack(Txt(T("安装来源与核对依据","Installation source & evidence"),13,Blue,true),Txt(English&&m.OriginEn!=""?m.OriginEn:m.Origin,13,Ink,false,true).M(0,5)),Tint,8,12).M(0,12));
        if(e.Kind==2){
            Add(Box(GridOf("* a",Txt(T("共享主副本。停用只调整 Codex 配置。请先备份，再到 CC Switch 的已安装列表中更新或卸载。","Shared master. Disable changes Codex only. Back up here, then use CC Switch → Installed for updates or removal."),13,Gold,false,true),
                Btn(T("备份并打开 CC Switch","Back up & launch"),()=>{w.Tag="cc";w.Close();}).M(10)),Faint(Gold),8,12).M(0,12));
        }else if(external!=null){
            Add(Tick(T("允许管理此独立目录的更新和删除","Allow updates and removal for this folder"),manage,x=>manage=x).M(0,12));
            Add(Txt(T("仅对该目录生效。请在下方核实更新来源，未授权时保持文件只读。","Applies to this folder only. Check the source below. Files remain read-only until enabled."),13,Gold,false,true));
        }else if(e.Protected)Add(Txt(T("受保护的系统、插件、链接或子目录。请通过原管理工具维护。","Protected system, plugin, linked or nested skill. Use its original manager."),13,Gold,false,true).M(0,10));
        if(e.Kind==1)Add(Txt(T("Agents 目录可能被多个应用使用。直接替换文件不会同步改写外部安装工具的锁文件。","Other agents may share these files. External installer lock files are left untouched."),12,Muted,false,true).M(0,9));
        Add(Labelled(T("中文功能介绍","Chinese description"),zh));
        var retry=Btn(T("重新翻译","Retranslate"),()=>{},"link");
        using var detailToken=new CancellationTokenSource();
        w.Closed+=(_,_)=>detailToken.Cancel();
        var noteText=Txt("",12,Muted,false,true);
        retry.Click+=async(_,_)=>{
            retry.IsEnabled=false;noteText.Text=T("正在处理…","Translating…");
            try{
                var result=await core.Books.Make(P,e.Name,e.About,true,true,detailToken.Token);
                if(detailToken.IsCancellationRequested)return;
                zh.Text=proposed=result;noteText.Text=T("预览译文，保存后生效。","Preview. Save to apply.");
            }catch(Exception ex){noteText.Text=WordError(ex);}
            finally{retry.IsEnabled=true;}
        };
        Add(GridOf("* a a",noteText,Btn(T("简介原文","Original"),()=>Inspect(e.Name,e.About),"link"),retry));
        if(English)Add(Txt(e.About,13,Muted,false,true).M(0,7));
        Add(GridOf("* 2*",Labelled(T("自定义分类","Custom category"),tag).M(0,0,12),Labelled(T("备注 / 标签","Notes / tags"),note)));
        Add(Row(protect,custom.M(20)).M(0,10));
        if(!e.Protected||external!=null){
            Add(Labelled(T("更新来源   ·   GitHub、ClawHub、站点索引或本地文件夹","Update source   ·   GitHub, ClawHub, site index or local folder"),
                GridOf("* a",sourceBox,Btn(T("浏览","Browse"),()=>{var d=new OpenFolderDialog();if(d.ShowDialog(w)==true){sourceBox.Text=d.FolderName;sub.Text="";}}).M(9))));
            Add(GridOf("* 2*",Labelled(T("分支或提交号（留空用默认分支）","Branch or commit (optional)"),branch).M(0,0,10),Labelled(T("仓库内技能子目录（不含 SKILL.md）","Subfolder containing SKILL.md"),sub)));
            if(e.Candidate!="")Add(Txt(T("文档提及的仓库，未经确认  ","Unverified links in documentation  ")+e.Candidate,12,Gold,false,true).M(0,8));
            if(e.Problem!="")Add(Txt(e.Problem,13,Red,false,true).M(0,10));
            if(e.Remote!=""){
                Add(Txt($"{Short(e.Before)}  →  {Short(e.Remote)}   {e.Hash}     {e.Why}",13,Blue,true,true).M(0,12));
                Add(Txt(e.Checked+"    "+e.State,12,Muted));
                Add(Row(Btn(T("文件差异","File changes"),()=>Inspect(e.Name,Engine.Diff(e.Dir,e.Stage)),"link"),
                    Btn(m.Ignore==e.Remote?T("取消忽略","Unignore"):T("忽略此版本","Ignore version"),()=>{if(checking!=null)return;m.Ignore=m.Ignore==e.Remote?"":e.Remote;core.Db.Save();w.Tag="saved";w.Close();},"link")));
            }
        }
        foreach(var other in All.Where(i=>i!=e&&Same(i.Name,e.Name))){
            Add(GridOf("* a",Txt(other.Dir,12,Muted,false,true),Btn(T("比较副本","Compare"),()=>Inspect(e.Name,Engine.Diff(e.Dir,other.Dir)),"link")).M(0,8));
        }
        var check=Btn(T("保存并检查","Save & check"),()=>{if(Save()){w.Tag="check";w.Close();}});
        check.Visibility=e.Protected?Visibility.Collapsed:Visibility.Visible;
        var tools=GridOf("a a * a a",
            Btn(T("备份","Backup"),()=>{w.Tag="backup";w.Close();}).M(0,0,8),check,new Border(),
            Btn(T("取消","Cancel"),w.Close).M(0,0,8),Btn(T("保存","Save"),()=>{if(Save()){w.Tag="saved";w.Close();}},"main")).M(0,16);
        w.Content=Dock(GridOf("* a",Txt(e.Name,21,Ink,true),Badge(e.State,Blue)).M(0,0,0,12),
            Scroll(Box(content,Paper,10,17,Edge).M(0,0,6)),tools).M(21,20,21,18);
        w.ShowDialog();if(page<6){if(w.Tag as string=="saved")Build();else {foreach(var line in Controls<SkillLine>(rows))line.Refresh();Actions();}}else Build();
        if(w.Tag as string=="check")_=CheckNet(e);
        if(w.Tag as string=="backup")_=Batch("backup",[e]);
        if(w.Tag as string=="cc")_=Handoff([e]);
    }
    async Task Handoff(List<Entry> items){
        bool ok=false;
        await Run(T("正在备份共享技能","Backing up shared skills"),()=>Task.Run(()=>{
            foreach(var entry in items){report?.Report(entry.Name);core.Pack(entry,"CC Switch");}
            ok=true;
        }));
        if(ok)LaunchShared();
    }
    void LaunchShared(){
        string p=P.CCPath;
        if(!File.Exists(p)){
            var d=new OpenFileDialog{Filter="CC Switch|cc-switch.exe;CC Switch.exe",Title=T("选择已安装的 CC Switch 程序","Locate CC Switch executable")};
            if(d.ShowDialog()!=true)return;
            P.CCPath=p=d.FileName;core.Db.Save();
        }
        if(!Same(Path.GetFileName(p),"cc-switch.exe")&&!Same(Path.GetFileName(p),"CC Switch.exe"))return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p){UseShellExecute=true});
    }
    void ToolsPage(){
        if(page==7){
            var t=Edit(File.Exists(core.LogPath)?string.Join("\n",File.ReadLines(core.LogPath).TakeLast(2000).Reverse()):T("暂无记录","No activity yet"),true,true);
            center.Content=Dock(GridOf("* a",Caption(T("最近 2,000 条记录","Latest 2,000 events")),Btn(T("日志目录","Open logs"),()=>Open(Path.GetDirectoryName(core.LogPath)!))).M(0,0,0,12),t);
            return;
        }
        if(page==6){
            var backups=core.Backups().Where(b=>{
                if(Agent=="*")return true;
                var e=core.All.FirstOrDefault(x=>Same(x.Dir,b.Info.Dir));
                if(e==null){e=new Entry{Dir=b.Info.Dir,Name=b.Info.Name,Kind=b.Info.Kind,About="",Zh="",M=b.Info.Settings};Engine.AssignAgents(e,Engine.OtherDirs());}
                return Engine.InScope(e,Agent);
            }).ToList();
            var heading=GridOf("* a a",Txt($"{backups.Count}   /   {backups.Sum(b=>b.Bytes)/1048576d:F1} MB",15,Ink,true),
                Btn(T("打开备份目录","Open backups"),()=>Open(core.BackupRoot)).M(0,0,8),Btn(T("备份全部个人技能","Backup personal skills"),()=>Batch("backup",All.Where(x=>!x.Protected).ToList()),"main")).M(0,0,0,14);
            var list=Stack();
            if(backups.Count==0)list.Children.Add(Box(Txt(T("暂无备份。更新、删除或覆盖恢复前会自动创建备份。","No backups. Updates, deletions and overwrites create verified backups."),14,Muted),Paper,10,22));
            foreach(var b in backups){
                var h=b.Info;
                var label=Stack(Txt(h.Name,14,Ink,true),Txt($"{h.Time:yyyy-MM-dd HH:mm:ss}   ·   {Reason(h.Reason)}   ·   {b.Bytes/1024d:N1} KB   ·   {Short(h.Hash)}",12,Muted).M(0,3),Txt(h.Dir,12,Muted).M(0,3));
                var diff=Btn(T("比较","Compare"),()=>Inspect(h.Name,Engine.Diff(h.Dir,core.Unpack(b))),"link");
                diff.IsEnabled=Directory.Exists(h.Dir);
                var restore=Btn(T("恢复","Restore"),()=>Recover(b));restore.IsEnabled=!h.Protected;
                restore.ToolTip=h.Protected?T("请用原管理器导入备份中的 files 文件夹","Import the files folder using the original manager"):null;
                var del=Btn(T("移除备份","Remove"),()=>{if(Ask(T("永久删除此备份？","Permanently delete backup?")+"\n"+h.Name+"   "+h.Time)){core.Drop(b);ToolsPage();}},"danger");
                list.Children.Add(Box(GridOf("* a a a",label,diff,restore.M(6,0,8),del),Paper,10,14,Edge).M(0,0,7,8));
            }
            center.Content=Dock(heading,Scroll(list));return;
        }
        var settings=Stack();
        var index=Path.Combine(core.Root,"资料","安装来源清单.html");
        if(File.Exists(index))settings.Children.Add(Btn(T("查看全部安装来源及待确认项","View installation sources and unresolved items"),()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(index){UseShellExecute=true}),"main").M(0,0,7,12));
        void Section(string title,params UIElement[] children)=>settings.Children.Add(Box(Stack([Txt(title,16,Ink,true).M(0,0,0,12),..children]),Paper,12,18,Edge).M(0,0,7,14));
        Section(T("显示","Appearance"),Row(Btn("简体中文",()=>Switch(false,Dark),English?"":"main"),Btn("English",()=>Switch(true,Dark),English?"main":"").M(9),
            Btn(T("浅色","Light"),()=>Switch(English,false),Dark?"":"main").M(22),Btn(T("深色","Dark"),()=>Switch(English,true),Dark?"main":"").M(9)));
        releaseSettings=new(){HorizontalContentAlignment=H.Stretch};
        DrawRelease();
        Section(T("软件更新","App updates"),releaseSettings,
            Tick(T("启动后及运行期间每 6 小时自动检查软件新版本","Check for app updates at startup and every 6 hours"),P.CheckAppUpdates,SetReleaseAuto).M(0,6));
        Section(T("中文介绍","Chinese descriptions"),TranslationSection());
        Section(T("技能更新与备份","Skill updates & backups"),Tick(T("启动时检查已关联来源，仅下载用于比较的临时文件","Check linked sources on startup. Only download previews."),P.Auto,v=>{P.Auto=v;core.Db.Save();}),
            Txt(T("默认手动检查，始终只更新勾选项。备份验证失败会中止该项操作。GitHub 检查使用公开仓库，不上传本地文件。","Manual by default. Only selected items update. A failed backup blocks replacement. GitHub checks use public repositories and do not upload local files."),13,Muted,false,true).M(0,6),
            GridOf("* a",Txt(core.Root,12,Muted),Btn(T("打开数据目录","Open data"),()=>Open(core.Root))).M(0,8));
        var paths=Stack();
        foreach(string p in P.Roots.ToList())paths.Children.Add(GridOf("* a",Txt(p,13,Ink,false,true),Btn(T("移除","Remove"),()=>{P.Roots.Remove(p);core.Db.Save();_=Reload();},"link")));
        Section(T("附加扫描目录","Additional folders"),Txt(T("选择项目根目录或存放多项技能的专用目录。移除扫描位置不会删除文件。","Choose a project or dedicated skills directory. Removing a location preserves its files."),13,Muted,false,true),
            paths,Btn(T("添加目录","Add folder"),()=>{
                var picker=new OpenFolderDialog();
                if(picker.ShowDialog(this)!=true)return;
                var p=picker.FolderName;
                if(Same(p,Engine.Home)||Same(p,Path.GetPathRoot(p)!)||Under(core.Root,p)||Under(p,core.Root)||Same(p,core.Root)){Info(T("请选择具体的技能目录","Choose a specific skill collection"));return;}
                if(!P.Roots.Contains(p,StringComparer.OrdinalIgnoreCase))P.Roots.Add(p);
                core.Db.Save();_=Reload();
            }).M(0,10));
        Section(T("识别范围","Scan coverage"),Txt(T("扫描 Codex、Agents、CC Switch、其他 Agent 的标准技能目录和插件缓存。已启用表示在默认目录找到入口且用户配置未停用，项目设置、插件授权以及当前会话加载情况可能不同。内置、插件和嵌套项默认保护。","Scans Codex, Agents, CC Switch, other agents’ skill folders and cached plugins. Enabled means a detected entry without a user-level disable rule. Project settings, plugin permissions and actual runtime availability may differ. Bundled, plugin and nested items are protected."),13,Muted,false,true),
            Btn(T("选择 CC Switch 程序","Choose CC Switch executable"),()=>{P.CCPath="";LaunchShared();}).M(0,10));
        center.Content=Scroll(settings);
    }
}
