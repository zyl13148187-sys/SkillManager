using System.IO.Compression;
namespace SkillManager;
static partial class Tests {
    internal static string Seed(string root,string name,string value){
        var p=Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        File.WriteAllText(Path.Combine(p,"SKILL.md"),$"---\nname: {name}\ndescription: Test skill\nversion: {value}\n---\n# Hello");
        File.WriteAllText(Path.Combine(p,"data.txt"),value);return p;
    }
    public static async Task Remote(string test){
        string path=Path.Combine(test,"Remote"+Guid.NewGuid().ToString("N"));var real=Engine.Home;Engine.Home=path;
        try{
            using Engine engine=new(Path.Combine(path,"manager"));
            Seed(Engine.AgentSkills,"find-skills","0.0");engine.Scan();
            var e=engine.All.Single();
            e.M.Source="https://github.com/vercel-labs/skills";e.M.Folder="skills/find-skills";
            await engine.Check(e,CancellationToken.None);
            if(!e.Ready)throw new Exception("expected changes");
            engine.Apply(e);await engine.Check(e,CancellationToken.None);
            if(e.Before!=e.Remote)throw new Exception("mismatch");
            File.WriteAllText(Path.Combine(test,"remote.txt"),"public GitHub check, apply, recheck OK "+e.Remote);
        }finally{Engine.Home=real;}
    }
    public static async Task Local(string test){
        string path=Path.Combine(test,"Local"+Guid.NewGuid().ToString("N"));var real=Engine.Home;Engine.Home=path;
        List<string> logs=[];
        void Ok(bool b,string label){if(!b)throw new Exception(label);logs.Add("PASS "+label);}
        void Block(Action action,string name){
            bool blocked=false;try{action();}catch{blocked=true;}Ok(blocked,name);
        }
        try{
            var root=Path.Combine(path,"manager");
            var a=Seed(Engine.UserSkills,"alpha","v1");var b=Seed(Engine.AgentSkills,"beta","5");
            Seed(Engine.AgentSkills,"alpha","3");Seed(Path.Combine(Engine.UserSkills,".system"),"built-in","3");Seed(Engine.Shared,"shared","7");
            var next=Seed(Path.Combine(path,"remote"),"alpha","v2");
            string config=Path.Combine(path,".codex","config.toml");
            File.WriteAllText(config,"# untouched\n[abc]\nenabled = true\n");
            using(var c=new Engine(root)){
                c.Scan();
                var e=c.All.Single(i=>i.Dir==a);var other=c.All.Single(i=>i.Dir==b);
                Ok(c.All.Count==5&&c.All.Count(i=>i.Dup)==2,"inventory and duplicate detection");
                c.Toggle([e,other],false);
                Ok(e.Off&&other.Off&&File.ReadAllText(config).Contains("# untouched"),"disable multiple, preserve config");
                c.Toggle([e],true);
                Ok(!e.Off&&Engine.Disabled(File.ReadAllText(config),other)&&!Engine.Disabled(File.ReadAllText(config),e),"re-enable selectively");
                Block(()=>c.Delete(c.All.First(x=>x.Kind==3)),"system protection");
                Block(()=>c.Delete(c.All.First(x=>x.Kind==2)),"shared protection");
                Ok(!c.Allowed(Path.Combine(path,"outside")),"path guard");
                e.M.Locked=true;Block(()=>c.Delete(e),"locked protection");e.M.Locked=false;
                e.M.Source=next;await c.Check(e,default);
                Ok(e.Ready&&e.Ambiguous,"first check requests review");
                Ok(Engine.Diff(a,next).Contains("v2"),"diff content");
                e.M.Ignore=e.Remote;Ok(!e.Ready,"ignore by content");e.M.Ignore="";
                string old=e.Before;File.AppendAllText(Path.Combine(a,"SKILL.md"),"x");
                Block(()=>c.Apply(e),"changed between preview and write");
                Seed(Engine.UserSkills,"alpha","v1");
                c.TestFault=true;Block(()=>c.Apply(e),"injected post-swap failure");c.TestFault=false;
                Ok(Engine.Tree(a).Hash==old,"rollback original hash");
                c.Apply(e);
                Ok(Engine.Tree(a).Hash==Engine.Tree(next).Hash&&File.ReadAllText(Path.Combine(b,"data.txt"))=="5","only selected updated");
                var restore=c.Backups().First();Ok(restore.Info.Hash==old,"verified pre-update backup");
                await c.Check(e,default);Ok(!e.Ready&&e.Before==e.Remote,"same source skip");
                File.AppendAllText(Path.Combine(a,"data.txt"),"local");
                await c.Check(e,default);Ok(e.Edited,"local edit detected");
                c.Restore(restore);c.Scan();e=c.All.Single(x=>x.Dir==a);
                Ok(Engine.Tree(a).Hash==old&&c.Backups().First().Info.Reason=="restore","restore with undo");
                c.Delete(e);c.Scan();Ok(!Directory.Exists(a),"remove and rescan");
                var del=c.Backups().First();c.Restore(del);Ok(Engine.Tree(a).Hash==old,"undelete");
                using(var z=ZipFile.Open(del.File,ZipArchiveMode.Update))z.CreateEntry("files/../leak");
                Block(()=>c.Restore(del),"unsafe ZIP rejected");
                c.Drop(del);Ok(!File.Exists(del.File),"remove backup");
                var cfg="[[skills.config]]\nname = 'alpha'\nenabled = false\n";
                File.WriteAllText(config,cfg);c.Scan();var alpha=c.All.Single(i=>i.Dir==a);
                Ok(alpha.Off,"name-level disable recognition");c.Toggle([alpha],true);Ok(!alpha.Off&&Engine.Disabled(File.ReadAllText(config),c.All.Single(i=>i.Name=="alpha"&&i.Dir!=a)),"path override for duplicate name");
                var otherRoot=Path.Combine(path,"custom");Seed(otherRoot,"extra","1");
                var project=Path.Combine(path,"sample-project");Seed(Path.Combine(project,".agents","skills"),"project-skill","1");
                c.P.Roots.Add(otherRoot);c.P.Roots.Add(project);c.Scan();
                Ok(c.All.Any(x=>x.Kind==5)&&c.All.Any(x=>x.Kind==6),"custom and project scan");
                Block(()=>Engine.Validate(new(){Source="https://github.com/x/y",Folder="../a"}),"invalid source traversal");
                Block(()=>Engine.Validate(new(){Source="https://invalid.example/xyz"}),"untrusted host");
                Ok(c.Backups().All(x=>File.Exists(x.File)),"backup index");
                c.P.Dark=true;c.Db.Save();
            }
            using var store=new Engine(root);Ok(store.P.Dark,"SQLite settings persistence");
            File.WriteAllLines(Path.Combine(test,"tests.txt"),logs);
        }finally{Engine.Home=real;}
    }
}
