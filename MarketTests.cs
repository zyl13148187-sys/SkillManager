namespace SkillManager;
static partial class Tests {
    public static async Task Market(string folder){
        string real=Engine.Home;
        var isolated=Directory.CreateDirectory(Path.Combine(folder,"market-"+Guid.NewGuid().ToString("N"))).FullName;
        Engine.Home=isolated;
        string root=Path.Combine(isolated,"app");
        List<string> lines=[];
        void Check(bool b,string message){if(!b)throw new Exception(message);lines.Add("PASS   "+message);}
        void Block(Action a,string message){
            try{a();}catch(InvalidOperationException){lines.Add("PASS   "+message);return;}
            throw new Exception("Expected rejection "+message);
        }
        try{
            using(var engine=new Engine(root)){
                engine.Scan();
                Check(engine.All.Count==0&&Under(Engine.UserSkills,isolated),"isolated directory");
                var all=new List<Offer>();
                foreach(var r in Engine.Channels){
                    var offers=await engine.CatalogFrom(r,default);
                    Check(offers.Count>0,r+" "+offers.Count);
                    all.AddRange(offers);
                }
                engine.SaveCatalog(all);
                var seed=Offer.Seed();
                Check(seed.Count==106&&seed.All(o=>o.Zh.Length>=3),"106 embedded bilingual entries");
                Check(engine.ReadOffers().Count==all.Count,"market cache reload");
                int passed=0;
                foreach(var offer in all){
                    var pkg=await engine.Preview(offer,default);
                    if(pkg.Snap.Files.Count==0||pkg.Item.Name!=offer.Name)throw new Exception(offer.Name);
                    passed++;
                }
                Check(passed==all.Count,"preview and validate "+passed+" current packages");
                var first=await engine.Preview(all.First(o=>o.Name=="jupyter-notebook"),default);
                File.AppendAllText(Path.Combine(first.Stage,"SKILL.md"),"changed");
                Block(()=>engine.Install(first),"reject post-preview changes");
                var selected=await engine.Preview(all.First(o=>o.Name=="jupyter-notebook"),default);
                engine.Install(selected);engine.Scan();
                Check(engine.All.Count==1&&engine.All[0].Name==selected.Item.Name,"install into isolated Codex");
                Block(()=>engine.Install(selected),"reject duplicate, no overwrite");
                Block(()=>engine.Install(selected with{Item=selected.Item with{Name="../x"}}),"reject unsafe name");
                var item=engine.All.Single();
                await engine.Check(item,CancellationToken.None);
                Check(!item.Ready&&item.Before==item.Remote,"market install recheck");
            }
            using var second=new Engine(root);second.Scan();
            var installed=second.All.Single();
            Check(installed.M.Source=="https://github.com/openai/skills"&&installed.M.Baseline==Engine.Tree(installed.Dir).Hash&&installed.M.Folder=="skills/.curated/jupyter-notebook","source and baseline survive restart");
            second.Delete(installed);second.Scan();
            Check(second.All.Count==0&&second.Backups().Count==1,"market uninstall with backup");
            second.Restore(second.Backups().Single());second.Scan();
            Check(second.All.Single().M.Source==installed.M.Source,"restore market package");
        }finally{
            File.WriteAllLines(Path.Combine(folder,"market-test.txt"),lines);
            Engine.Home=real;
        }
    }
}
