namespace SkillManager;
static partial class Tests {
    public static async Task Online(string folder){
        string real=Engine.Home;
        var home=Directory.CreateDirectory(Path.Combine(folder,"online-"+Guid.NewGuid().ToString("N"))).FullName;
        Engine.Home=home;var root=Path.Combine(home,"manager");
        var log=Path.Combine(folder,"online-test.txt");File.WriteAllText(log,"");
        void Pass(bool ok,string text){File.AppendAllText(log,(ok?"PASS ":"FAIL ")+text+"\n");if(!ok)throw new Exception(text);}
        var failures=new List<string>();
        async Task Trial(string name,Func<Task> action){
            try{await action();}catch(Exception ex){File.AppendAllText(log,"FAIL "+name+" "+ex.Message+"\n");failures.Add(name+" "+ex);}
        }
        try{
            var author=Feed.Create("https://clawhub.ai/steipete","Steve","","");
            var custom=Feed.Create("vercel-labs/skills","Vercel CLI","","skills");
            Directory.CreateDirectory(Engine.InstallFolder("Claude Code"));
            using(var c=new Engine(root)){
                c.Scan();Pass(c.All.Count==0&&Under(Engine.UserSkills,home),"test isolation");
                c.Feeds.Add(author);c.Feeds.Add(custom);c.Feeds[0]=c.Feeds[0] with{Enabled=false};c.Db.Save();
                async Task Install(Offer item,string target){
                    c.Target=target;
                    var pkg=await c.Preview(item,default);
                    c.Install(pkg);c.Scan();
                    var e=c.Scope(target).Single(x=>x.Name==pkg.Item.Name);
                    Pass(!e.Protected&&e.M.Source==item.Address&&Under(e.Dir,home),item.Origin+" install "+target+" / "+e.Name);
                    c.ResetNet();await c.Check(e,default);
                    Pass(e.Before==e.Remote&&e.Before!=""&&!e.Ready,item.Origin+" verified recheck");
                    if(item.Origin=="ClawHub"){
                        Pass(e.M.PublisherId!="","publisher pinned");
                        var md=Path.Combine(e.Dir,"SKILL.md");File.AppendAllText(md,"\nTest change\n");
                        await c.Check(e,default);Pass(e.Edited&&e.Ready,"detect local edit");
                        c.Apply(e);Pass(c.Backups().Count==1&&Engine.Tree(e.Dir).Hash==pkg.Snap.Hash,"apply with verified backup");
                    }
                }
                await Trial("skills.sh",async()=>{
                    var all=await Engine.SearchService(new("skills.sh","skills.sh"),"pdf",default);
                    File.WriteAllText(Path.Combine(folder,"query.json"),JsonSerializer.Serialize(all));
                    var o=all.First(x=>x.Repo=="anthropics/skills"&&x.Slug=="pdf");
                    Pass(o.Installs>0&&o.Zh.Length>2,"skills.sh "+all.Count+" / "+o.Metric);
                    await Install(o,"Codex");
                });
                await Trial("ClawHub",async()=>{
                    var all=await Engine.SearchService(new("ClawHub","ClawHub"),"天气",default);
                    var o=all.First(x=>x.Repo=="steipete/weather");
                    Pass(o.Installs>0,"ClawHub "+all.Count+" / "+o.Metric);
                    await Install(o,"Claude Code");
                });
                await Trial("author",async()=>{
                    var all=await Engine.SearchService(author,"weather",default);
                    Pass(all.Count>0&&all.All(o=>o.Repo.StartsWith("steipete/")),"ClawHub owner filter");
                });
                await Trial("GitHub search",async()=>{
                    var all=await Engine.SearchService(new("GitHub","GitHub"),"pdf",default);
                    Pass(all.Count>0&&all.All(o=>o.Repository&&o.Installs==null&&o.Stars!=null),"GitHub repositories "+all.Count);
                });
                await Trial("custom",async()=>{
                    var all=await c.BrowseRepo(custom,default);
                    Pass(all.All(x=>x.Folder.StartsWith("skills/")),"custom folder "+all.Count);
                    await Install(all.First(x=>x.Name=="find-skills"),"Codex");
                });
                await Trial("translation",async()=>{
                    var zh=await Engine.TranslatePublic("Create PDF reports",default);
                    Pass(zh.Length>0,"Chinese translation "+zh);
                });
                await Trial("summary",async()=>{
                    var body=await Engine.PublicSummary(Chinese.Describe("pdf","anthropics/skills","","","skills.sh") with{Slug="pdf",En=""},default);
                    Pass(body.Length>8,"skills.sh public summary");
                });
            }
            using var second=new Engine(root);second.Scan();
            Pass(second.Feeds.Contains(custom)&&second.Feeds.Contains(author)&&!second.Feeds[0].Enabled,"sources survive restart");
            Pass(second.Checkable("Codex").All(x=>Under(x.Dir,Engine.UserSkills))&&second.Checkable("Claude Code").All(x=>Under(x.Dir,Engine.InstallFolder("Claude Code"))),"scope isolation");
            if(failures.Count>0)throw new Exception(string.Join("\n",failures));
            Pass(second.Checkable("Codex").Count==2&&second.Checkable("Claude Code").Count==1&&second.Scope("*").Count==3,"3 tracked packages");
        }finally{Engine.Home=real;}
    }
}
