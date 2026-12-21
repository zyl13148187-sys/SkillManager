namespace SkillManager;
static partial class Tests {
    public static async Task Awesome(string folder){
        string real=Engine.Home;var home=Directory.CreateDirectory(Path.Combine(folder,"awesome-"+Guid.NewGuid().ToString("N"))).FullName;
        var root=Path.Combine(home,"app");Engine.Home=home;
        var log=Path.Combine(folder,"awesome-test.txt");File.WriteAllText(log,"");
        void Pass(bool yes,string label){
            File.AppendAllText(log,(yes?"PASS ":"FAIL ")+label+"\n");
            if(!yes)throw new Exception(label);
        }
        try{
            using(var c=new Engine(root)){
                c.Scan();
                Pass(c.All.Count==0&&Under(Engine.UserSkills,home),"isolated skill directory");
                c.P.Feeds=Feed.Defaults().Where(x=>x.Key!=Engine.AwesomeRepo).ToList();
                c.P.Feeds[0]=c.P.Feeds[0] with{Enabled=false};
                Pass(c.Feeds.Count(x=>x.Key==Engine.AwesomeRepo)==1&&!c.Feeds[0].Enabled,"migrate saved feeds, retain disabled sources");
                var feed=c.Feeds.Single(x=>x.Key==Engine.AwesomeRepo);
                var baseline=await c.BrowseRepo(feed,default);
                Pass(baseline.Count==3884&&baseline.All(x=>x.Awesome!=null&&Regex.IsMatch(x.Zh,@"[\u4e00-\u9fff]{2}")),"3884 offline Chinese descriptions");
                Pass(baseline.Select(x=>x.Awesome!.Category).Distinct().Count()==132&&baseline.Count(x=>x.Awesome!.Extra)==2,"132 categories, two additional SKILL.md files");
                Pass(baseline.Count(o=>o.Awesome!.Blocked("Codex"))==95,"publisher compatibility");
                bool refused=false;
                try{await c.Preview(baseline.First(o=>o.Awesome!.Blocked("Codex")),default);}catch(InvalidOperationException){refused=true;}
                Pass(refused&&c.ArchiveRequests==0&&c.SelectiveRequests==0,"incompatible package stopped before download");
                var offline=baseline.Single(x=>x.Name=="csharp");
                Pass(offline.Folder=="skills/super-code/csharp"&&Chinese.Match(offline,"编程语言"),"nested folder and Chinese category search");
                for(int i=0;i<10;i++)PassSearch(baseline);
                void PassSearch(List<Offer> data){
                    if(!data.Any(x=>x.Name=="sympy"&&Chinese.Match(x,"符号数学")))throw new Exception("missing entry");
                }
                Pass(c.IndexRequests==0&&c.ArchiveRequests==0&&c.SelectiveRequests==0,"repeated offline queries make zero network calls");
                var refreshed=await c.RefreshAwesome(default);
                Pass(refreshed.Count>=3800&&c.IndexRequests==1&&c.ArchiveRequests==0&&c.SelectiveRequests==0,"live JSON refresh only "+refreshed.Count+" entries");
                var previous=File.ReadAllBytes(c.AwesomeFile);
                bool bad=false;
                try{c.SaveAwesome("[]"u8.ToArray(),default);}catch(InvalidOperationException){bad=true;}
                Pass(bad&&previous.SequenceEqual(File.ReadAllBytes(c.AwesomeFile)),"failed refresh preserves cache");
                var bytes=Encoding.UTF8.GetBytes("---\nname: csharp\ndescription: QA only\n---\nExample");
                var digest=Convert.ToHexString(SHA1.HashData(Encoding.ASCII.GetBytes("blob "+bytes.Length+"\0").Concat(bytes).ToArray())).ToLowerInvariant();
                c.TestRemote=(url,ct)=>Task.FromResult(url.StartsWith("https://api.github.com/")?
                    JsonSerializer.SerializeToUtf8Bytes(new[]{new{path=offline.Folder+"/SKILL.md",name="SKILL.md",type="file",sha=digest,size=bytes.Length}}):bytes);
                var demo=await c.Preview(offline,default);
                Pass(demo.Snap.Files.Count==1&&c.ArchiveRequests==0,"simulated selective fetch with Git blob verification");
                c.TestRemote=null;
                c.P.Feeds[c.Feeds.IndexOf(feed)]=feed with{Enabled=false};c.Db.Save();
            }
            using var restarted=new Engine(root);
            var library=restarted.ReadAwesome();
            Pass(restarted.AwesomeStamp!=""&&restarted.IndexRequests==0&&restarted.ArchiveRequests==0,"cache reused across restart");
            Pass(!restarted.Feeds.Single(x=>x.Key==Engine.AwesomeRepo).Enabled,"disabled setting retained");
            restarted.Scan();
            foreach(var name in new[]{"csharp","sympy"}){
                var pkg=await restarted.Preview(library.Single(o=>o.Name==name),default);
                restarted.Install(pkg);restarted.Scan();
                var item=restarted.All.Single(e=>e.Name==name);
                Pass(item.M.Folder==pkg.Item.Folder&&item.M.Source=="https://github.com/"+Engine.AwesomeRepo&&Under(item.Dir,home),"live preview and install "+name);
                File.AppendAllText(Path.Combine(item.Dir,"SKILL.md"),"\nQA local change");
            }
            var test=restarted.Checkable("Codex");Pass(test.Count==2,"two tracked skills");
            foreach(var e in test)await restarted.Check(e,default);
            Pass(test.All(e=>e.Ready&&e.Edited),"two modified packages detected");
            var untouched=test.Single(e=>e.Name=="sympy");
            var original=Engine.Tree(untouched.Dir).Hash;
            var chosen=test.Single(e=>e.Name=="csharp");chosen.Pick=true;
            foreach(var e in test.Where(e=>e.Pick))restarted.Apply(e);
            Pass(Engine.Tree(untouched.Dir).Hash==original&&Engine.Tree(chosen.Dir).Hash==chosen.M.Baseline&&restarted.Backups().Count==1,"selected update and automatic backup, unselected unchanged");
            await restarted.Check(chosen,default);
            Pass(!chosen.Ready&&chosen.Remote==chosen.Before,"recheck selected package");
            Pass(restarted.ArchiveRequests<=1,"archive count during live preview and checks "+restarted.ArchiveRequests+", folder listing requests "+restarted.SelectiveRequests+", verified manifest downloads "+restarted.ManifestDownloads);
            File.WriteAllBytes(restarted.AwesomeFile,"[]"u8.ToArray());
            Pass(restarted.ReadAwesome().Count==3884&&restarted.AwesomeStamp=="","corrupt cache fallback");
        }finally{Engine.Home=real;}
    }
}
