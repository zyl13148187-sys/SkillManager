namespace SkillManager;
static partial class Tests {
    public static async Task Sites(string folder){
        string real=Engine.Home;
        var home=Directory.CreateDirectory(Path.Combine(folder,"sites-"+Guid.NewGuid().ToString("N"))).FullName;
        Engine.Home=home;var root=Path.Combine(home,"app");
        var log=Path.Combine(folder,"sites.txt");File.WriteAllText(log,"");
        void Pass(bool ok,string text){File.AppendAllText(log,(ok?"PASS ":"FAIL ")+text+"\n");if(!ok)throw new Exception(text);}
        void Reject(Action a,string title){
            try{a();}catch(InvalidOperationException){Pass(true,title);return;}
            throw new Exception(title);
        }
        try{
            string index="https://example.org/.well-known/agent-skills/index.json";
            Reject(()=>Engine.ParsePublication(index,"one",JsonSerializer.SerializeToElement(new{skills=new[]{new{name="one",files=new[]{"SKILL.md","../x"}}}})),"reject traversal");
            Reject(()=>Engine.ParsePublication(index,"one",JsonSerializer.SerializeToElement(new{skills=new[]{new{name="one",type="archive",url="https://unexpected.org/one.zip",digest="sha256:"+new string('a',64)}}})),"reject different host");
            Reject(()=>Engine.VerifyBundle(new(index,"one","","",new string('1',64),[]),[1,2,3]),"reject tampered ZIP");
            Pass(!Engine.PublicSite("127.0.0.1")&&!Engine.PublicIp(System.Net.IPAddress.Loopback)&&!Engine.PublicIp(System.Net.IPAddress.Parse("192.168.1.2")),"local address filtering");
            var samples=new (string host,string slug)[]{
                ("claude-agent-kit.surge.sh","claude-pdf-extraction"),("playwright-e2e-pro.surge.sh","playwright-pdf-generation"),
                ("security-owasp-kit.surge.sh","pdf-svg-sanitization"),("langchain-rag-kit.surge.sh","unstructured-pdf-parsing"),
                ("fastapi-pydantic-kit.surge.sh","fastapi-pdf-weasyprint"),("open.feishu.cn","lark-event")
            };
            using(var c=new Engine(root)){
                Pass(c.P.Translate&&Under(Engine.UserSkills,home),"translation default and test scope");
                c.P.Translate=false;c.Db.Save();
                foreach(var (host,slug) in samples){
                    var o=Chinese.Describe(slug,host,"","","skills.sh") with{Slug=slug};
                    var pkg=await c.Preview(o,default);
                    Pass(pkg.Item.Site!=null&&pkg.Item.Site.Summary.Length>0&&pkg.Snap.Files.Count>1,slug+" preview "+pkg.Item.Site?.Type+" "+pkg.Snap.Files.Count+" files");
                    c.Install(pkg);c.Scan();
                    var e=c.Scope("Codex").Single(x=>x.Name==slug);
                    Pass(Engine.PublicationLink(e.M.Source,out _,out _)&&e.M.Source==pkg.Item.Address,slug+" install and source");
                }
            }
            using var restart=new Engine(root);restart.Scan();
            Pass(!restart.P.Translate&&restart.Checkable("Codex").Count==samples.Length,"settings and source persistence");
            foreach(var e in restart.Checkable("Codex")){
                await restart.Check(e,default);
                Pass(e.Remote==e.Before&&e.Remote!="",e.Name+" recheck");
                if(e.Name=="claude-pdf-extraction"||e.Name=="lark-event"){
                    File.AppendAllText(Path.Combine(e.Dir,"SKILL.md"),"\nQA edit");
                    await restart.Check(e,default);
                    Pass(e.Edited&&e.Ready,e.Name+" update detected");
                    restart.Apply(e);
                    Pass(restart.Backups().Any(b=>b.Info.Name==e.Name),e.Name+" update and backup");
                }
            }
        }finally{Engine.Home=real;}
    }
}
