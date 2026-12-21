namespace SkillManager;
sealed partial class Engine {
    public static Dictionary<string,string> OtherDirs(){
        var dirs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        ["Claude Code"]=Path.Combine(Home,".claude","skills"),
        ["Qoder"]=Path.Combine(Home,".qoder","skills"),["Qoder CN"]=Path.Combine(Home,".qoder-cn","skills"),
        ["WorkBuddy"]=Path.Combine(Home,".workbuddy","skills"),["DSH"]=Path.Combine(Home,".dsh","skills"),
        ["OpenClaw"]=Path.Combine(Home,".openclaw","skills"),["Cursor"]=Path.Combine(Home,".cursor","skills"),
        ["Gemini CLI"]=Path.Combine(Home,".gemini","skills"),["OpenCode"]=Path.Combine(Home,".config","opencode","skills"),
        ["TRAE"]=Path.Combine(Home,".trae","skills"),["TRAE CN"]=Path.Combine(Home,".trae-cn","skills"),
        ["CodeBuddy"]=Path.Combine(Home,".codebuddy","skills"),["Windsurf"]=Path.Combine(Home,".codeium","windsurf","skills")
        };
        foreach(var name in "adal aider-desk augment autohand bob codeartsdoer codemaker codestudio commandcode continue forge grok hermes iflow inferencesh jazz junie kiro kode lingma mcpjam minimax moxby mux neovate ona openhands pochi qwen roo rovodev terramind tinycloud vibe zcode zencoder".Split(' '))
            dirs[char.ToUpperInvariant(name[0])+name[1..]]=Path.Combine(Home,"."+name,"skills");
        return dirs;
    }
    public static string CacheOf(string skills)=>Path.Combine(Path.GetDirectoryName(skills)!,"plugins","cache");
    public static string InstallFolder(string agent)=>agent=="Codex"?UserSkills:OtherDirs().TryGetValue(agent,out string? p)?p:throw new InvalidDataException(agent);
    public string Target="Codex";
    public static IEnumerable<string> Targets()=>new[]{"Codex"}.Concat(OtherDirs().Where(i=>Directory.Exists(i.Value)&&!Link(i.Value)).Select(i=>i.Key));
    public static void AssignAgents(Entry e,Dictionary<string,string> others){
        foreach(string p in e.Paths.Append(e.Dir)){
            if(Under(p,UserSkills)||Under(p,AgentSkills)||e.Kind==5||Under(p,Path.Combine(Home,".codex","plugins","cache")))e.Agents.Add("Codex");
            if(Under(p,AgentSkills))e.Agents.Add(".agents");
            foreach(var pair in others)if(p.StartsWith(pair.Value+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||e.Kind==4&&Under(p,CacheOf(pair.Value)))e.Agents.Add(pair.Key);
        }
        if(e.Kind==2)e.Agents.Add("CC Switch");
        if(e.Agents.Count==0)e.Agents.Add("Custom");
        e.HasCodex=e.Agents.Contains("Codex");
    }
    public bool DeclaredExternal(Entry e)=>e.Kind==7&&e.M.InstalledFor!=""&&OtherDirs().TryGetValue(e.M.InstalledFor,out var path)&&Same(Path.GetDirectoryName(e.Dir)!,path);
    public static bool InScope(Entry e,string agent)=>agent=="*"||e.Agents.Contains(agent);
    public List<Entry> Scope(string agent)=>agent=="*"?All:All.Where(e=>InScope(e,agent)).ToList();
    public List<Entry> Checkable(string agent)=>Scope(agent).Where(e=>e.M.Source!=""&&!e.M.Local&&!e.Protected).ToList();
    public bool Conflicts(string name,string target)=>All.Any(x=>InScope(x,target)&&(Same(x.Name,name)||Same(Path.GetFileName(x.Dir),name)))||
        Directory.Exists(Path.Combine(InstallFolder(target),name))||File.Exists(Path.Combine(InstallFolder(target),name));
}
sealed partial class Main {
    string Agent=>P.Agent;
    List<Entry> All=>core.Scope(Agent);
    string ScopeLabel=>Agent=="*"?T("全部 Agent","All agents"):Agent;
    void MarkDuplicates(){
        foreach(var e in core.All)e.Dup=false;
        foreach(var group in All.GroupBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1))
            foreach(var e in group)e.Dup=true;
    }
    void SetAgent(string value){
        if(value==Agent||checking!=null||busy)return;
        foreach(var e in core.All)e.Pick=false;
        P.Agent=value;P.Last=P.CheckTimes.GetValueOrDefault(value,"");
        core.Target=Engine.Targets().Contains(value)?value:"Codex";
        core.Db.Save();Nav(page);
    }
    ComboBox agentPicker=new();
    FrameworkElement ScopeSelect(){
        string[] options=["*","Codex",..core.All.SelectMany(e=>e.Agents).Where(i=>i!="Codex").Distinct().Order(),..new[]{Agent}];
        options=options.Distinct().ToArray();
        var combo=Combo(options.Select(o=>o=="*"?T("全部 Agent","All agents"):o).ToArray(),Array.IndexOf(options,Agent),i=>{if(i>=0)SetAgent(options[i]);});
        agentPicker=combo;combo.IsEnabled=checking==null;
        combo.ToolTip=T("列表、批量操作、检查更新和备份均按此范围执行。共享文件会影响所有使用它的应用。","Scopes the library, actions, backups and checks. Shared files affect other linked apps.");
        return Stack(Txt(T("关联 Agent","Agent scope"),11.5,Muted,true).M(10,0,0,4),combo).M(1,0,1,13);
    }
}
