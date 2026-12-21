namespace SkillManager;
sealed partial class Main {
    void ManageFeeds(){
        if(!CanDownload())return;
        EndSearch();
        var w=Dialog(T("管理市场来源","Marketplace sources"),800,790);
        var feeds=core.Feeds.ToList();bool translate=P.Translate;
        var stack=Stack();
        void EditFeed(Feed? item){
            var box=Dialog(T("设置来源","Configure source"),625,530);box.Owner=w;
            var address=Edit(item==null?"":item.Owner?"https://clawhub.ai/"+item.Key[8..]:item.Key);
            var label=Edit(item?.Label??"");var branch=Edit(item?.Branch??"");var folder=Edit(item?.Folder??"");
            var error=Txt("",13,Gold,false,true);
            void SaveItem(){
                try{
                    var f=Feed.Create(address.Text,label.Text,branch.Text,folder.Text) with{Enabled=item?.Enabled??true};
                    if(feeds.Any(x=>x!=item&&Same(x.Key,f.Key)))throw new ArgumentException(T("已添加该来源","Source already exists"));
                    if(item==null)feeds.Add(f);else feeds[feeds.IndexOf(item)]=f;
                    box.DialogResult=true;
                }catch(Exception ex){error.Text=ex.Message;}
            }
            box.Content=Dock(Txt(T("添加 GitHub 仓库或 ClawHub 作者","GitHub repository or ClawHub publisher"),18,Ink,true),
                Scroll(Stack(Labelled(T("地址 · owner/repo 或 https://clawhub.ai/作者","Address · owner/repo or https://clawhub.ai/handle"),address),
                Labelled(T("显示名称（选填）","Display name (optional)"),label),GridOf("* 2*",Labelled(T("分支（选填）","Branch (optional)"),branch).M(0,0,10),Labelled(T("仓库子目录（选填）","Subfolder (optional)"),folder)),
                Txt(T("只添加公开来源。作者来源无需填写分支和目录。可在市场按来源筛选并搜索。","Public sources only. Leave branch and folder blank for ClawHub."),13,Muted,false,true).M(0,18),error.M(0,10))),
                GridOf("* a a",new Border(),Btn(T("取消","Cancel"),box.Close).M(0,0,8),Btn(T("确定","OK"),SaveItem,"main"))).M(22,22,22,22);
            if(box.ShowDialog()==true)Paint();
        }
        void Paint(){
            stack.Children.Clear();
            foreach(var f in feeds){
                var controls=Row();
                if(!f.Builtin){
                    controls.Children.Add(Btn(T("编辑","Edit"),()=>EditFeed(f),"link"));
                    controls.Children.Add(Btn(T("移除","Remove"),()=>{feeds.Remove(f);Paint();},"danger"));
                }
                var title=Txt(f.Label,14,Ink,true);
                var desc=f.Service?T("在线搜索","Online search"):f.Owner?"ClawHub · @"+f.Key[8..]:"GitHub · "+f.Key+(f.Branch==""?"":" @ "+f.Branch)+(f.Folder==""?"":" / "+f.Folder);
                var tick=Tick("",f.Enabled,v=>{feeds[feeds.IndexOf(f)]=f with{Enabled=v};Paint();});
                stack.Children.Add(Box(GridOf("33 * a",tick,Stack(title,Txt(desc,12,Muted).M(0,3)),controls),Paper,8,11,Edge).M(0,0,8,7));
            }
        }
        Paint();
        void Save(){
            core.P.Feeds=feeds;P.Translate=translate;core.Db.Save();w.DialogResult=true;
        }
        var top=Stack(GridOf("* a",Txt(T("市场来源","Marketplace sources"),21,Ink,true),Btn(T("添加来源","Add source"),()=>EditFeed(null),"","\uE710")),
            Txt(T("取消勾选即可停用。移除来源会保留已安装技能和各自的更新链接。","Disable by unchecking. Removing a source keeps installed skills and their update links."),13,Muted,false,true).M(0,8,0,14));
        var bottom=Stack(Tick(T("自动翻译当前页公开简介，保留原文（使用 MyMemory）","Translate visible public summaries with MyMemory"),translate,v=>translate=v).M(0,10),
            GridOf("* a a",Txt(T("不会发送本机技能文件或备注。","Local files and notes are never sent."),12,Muted),Btn(T("取消","Cancel"),w.Close).M(0,0,9),Btn(T("保存","Save"),Save,"main")).M(0,10));
        w.Content=Dock(top,Scroll(stack),bottom).M(22,22,22,22);
        if(w.ShowDialog()==true){ResetMarket();feedKey="";Build();}else MarketRows();
    }
    Task descriptions=Task.CompletedTask;
    static bool ChineseText(string text)=>Regex.IsMatch(text,@"[\u4e00-\u9fff]{2}");
    bool NeedsDetails(Offer o)=>o.Website&&o.Site==null||o.SourceText==""&&o.Origin=="skills.sh"||
        P.Translate&&(English?o.EnglishSummary==""&&ChineseText(o.SourceText):!o.HasChinese&&o.Translation=="");
    async Task ResolveAndReview(Offer o){
        if(!CanDownload())return;
        o.Issue="";
        await Run(T("正在解析发布目录","Resolving publisher"),async ct=>{
            try{o.Site=await Engine.Discover(o,ct);}
            catch(Exception ex)when(!ct.IsCancellationRequested){
                o.Issue=T("未能确认发布目录，点按可重试。","Unable to verify publisher. Retry. ")+ex.Message;
                throw new IOException(o.Issue);
            }
        },true);
        if(o.Site!=null)OfferView(o);
    }
    async Task TranslateItems(Offer[] items,bool manual=false){
        translating?.Cancel();
        if(items.Length==0)return;
        using var cts=new CancellationTokenSource();translating=cts;var token=cts.Token;
        int ok=0;var failure="";
        bool en=English,translate=manual||P.Translate;
        using var limit=new SemaphoreSlim(4);
        async Task Fill(Offer o){
            await limit.WaitAsync();
            try{
                token.ThrowIfCancellationRequested();
                if(o.Website&&o.Site==null){
                    var site=await Engine.Discover(o,token);
                    token.ThrowIfCancellationRequested();
                    o.Site=site;o.Issue="";
                }
                var s=await Engine.PublicSummary(o,token);
                token.ThrowIfCancellationRequested();
                if(s.Length==0){failure=T("来源缺少公开说明","No public description");return;}
                o.Original=s;
                if(!translate||en&&(!ChineseText(s)||o.EnglishSummary!="")||!en&&(o.HasChinese||o.Translation!=""))return;
                var translated=await Engine.TranslatePublic(s,token,en);
                if(!en&&s.StartsWith("Production engineering guide, patterns, and best practices for ",StringComparison.OrdinalIgnoreCase)
                    &&o.Zh.StartsWith("用途提示 · ")&&o.Zh.Length>15){
                    var topic=Regex.Match(s,@" in ([^,]+?)(?:,| & |\.$)");
                    if(topic.Success)translated=topic.Groups[1].Value+" 实践指南，介绍如何"+o.Zh["用途提示 · ".Length..]+"。";
                }
                token.ThrowIfCancellationRequested();
                if(en)o.EnglishSummary=translated;else o.Translation=translated;
                P.Translations[(en?"en|":"")+o.Id]=translated;ok++;
            }catch(Exception ex){
                if(!token.IsCancellationRequested){
                    if(o.Website&&o.Site==null)o.Issue=ex.Message;
                    failure=ex.Message;
                }
            }finally{
                limit.Release();
                if(translating==cts&&!token.IsCancellationRequested&&page==9&&!busy&&English==en&&cards.TryGetValue(o.Id,out var card)){
                    card.text.Text=o.Title==""?o.Code:o.Title;card.text.ToolTip=card.text.Text;
                    if(o.Website&&card.action.Content is TextBlock caption&&caption.Text==T("解析来源","Resolve")){
                        caption.Text=o.Site==null?T("重试解析","Retry"):T("预览安装","Preview");
                        System.Windows.Automation.AutomationProperties.SetName(card.action,caption.Text);
                    }
                }
            }
        }
        await Task.WhenAll(items.Select(Fill));
        if(translating!=cts||token.IsCancellationRequested)return;
        translating=null;
        while(P.Translations.Count>1000)P.Translations.Remove(P.Translations.Keys.First());
        if(ok>0)try{core.Db.Save();}catch(Exception e){core.Log("Translation cache "+e.Message);}
        if(manual&&ok==0)Info(T("未能翻译。","Translation unavailable. ")+failure);
        if(page==9&&!busy&&manual){MarketRows(false);if(ok>0)OfferView(items[0]);}
        else if(page==9&&!busy&&!en&&translate&&failure!="")status.Text=T("部分简介或来源暂未解析，可在详情中重试。","Some descriptions or sources could not be loaded.");
    }
}
