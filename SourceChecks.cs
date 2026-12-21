#if VERIFY_ORIGINS
namespace SkillManager;
sealed partial class Engine {
    internal static async Task VerifyOrigins(){
        var dir=Path.GetFullPath("sources-v1");
        using var core=new Engine(Path.Combine(dir,"audit"));
        core.Db.P=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(Path.Combine(dir,"prefs.json")))!;
        core.Db.Save();
        core.Scan();
        var list=new List<string>();
        var links=core.All.Where(x=>x.M.Source!=""&&!x.Protected&&!x.M.Local).ToList();
        Console.WriteLine($"entries {core.All.Count} checks {links.Count} errors {core.Errors}");
        foreach(var e in links){
            if(!Path.IsPathFullyQualified(e.M.Source)){
                string r=Repo(e.M.Source);
                string f=Path.Combine(dir,r.Replace('/','_')+".zip");
                if(!File.Exists(f))throw new FileNotFoundException(f);
                core.archives["https://codeload.github.com/"+r+"/zip/HEAD"]=f;
            }
            try{
                await core.Check(e,default);
                list.Add($"{e.Dir}\t{e.State}\t{e.Why}\t{e.Ready}\t{e.Before}");
            }catch(Exception ex){
                list.Add($"{e.Dir}\tERROR\t{ex.Message}");
            }
        }
        File.WriteAllLines(Path.Combine(dir,"checked.tsv"),list);
        int bad=list.Count(x=>x.Contains("\tERROR\t"));
        Console.WriteLine($"checked {list.Count} failed {bad}, differences {links.Count(e=>e.Ready)}");
        if(bad!=0||links.Count!=66||core.All.Count!=125||core.Errors!=0)throw new Exception("Verification failed.");
    }
}
#endif
