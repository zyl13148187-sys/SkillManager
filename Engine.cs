namespace SkillManager;

sealed partial class Engine:IDisposable {
    public static string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string UserSkills=>Path.Combine(Home,".codex","skills");
    public static string AgentSkills=>Path.Combine(Home,".agents","skills");
    public static string Shared=>Path.Combine(Home,".cc-switch","skills");
    static string Config=>Path.Combine(Home,".codex","config.toml");
    public readonly string Root,BackupRoot,Temp,LogPath;
    public Store Db;
    public readonly ChineseBooks Books;
    public Prefs P=>Db.P;
    public List<Entry> All=[];
    public int Errors;
    public Engine(string root){
        Root=Path.GetFullPath(root);
        Db=new(Path.Combine(Root,"Data"));
        Books=new(Root);
        BackupRoot=Path.Combine(Root,"Backups");
        LogPath=Path.Combine(Root,"Logs","events.log");
        Temp=Path.Combine(Path.GetTempPath(),"SkillManager-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Temp);
        Directory.CreateDirectory(BackupRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
    }
    public void Log(string text){
        try{lock(Db)File.AppendAllText(LogPath,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"    "+text.ReplaceLineEndings(" ")+"\r\n");}catch(IOException){}
    }
    public void Dispose(){Books.Dispose();Db.Dispose();Clean(Temp);}
    static bool Link(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0;
    static void Clean(string p){try{if(Directory.Exists(p)&&!Link(p))Directory.Delete(p,true);}catch{}}
    static string Read(string p)=>File.Exists(p)?File.ReadAllText(p):"";
    static string Field(JsonElement v,string k)=>v.ValueKind==JsonValueKind.Object&&v.TryGetProperty(k,out var a)?a.ToString():"";
    public void Scan(){
        Errors=0;
        var seen=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        var locks=new Dictionary<string,JsonElement>(StringComparer.OrdinalIgnoreCase);
        try{
            var s=Read(Path.Combine(Home,".agents",".skill-lock.json"));
            if(s!="")foreach(var k in JsonSerializer.Deserialize<JsonElement>(s).GetProperty("skills").EnumerateObject())locks[k.Name]=k.Value;
        }catch(Exception ex){Errors++;Log(ex.Message);}
        string config=Read(Config);
        void Walk(string p,int kind,int depth,bool nested=false,string? alias=null,bool viaLink=false){
            if(depth>14||!Directory.Exists(p)||Under(p,Path.Combine(Root,"Data"))||Under(p,BackupRoot)||Same(p,Root))return;
            try{
                if(Link(p)){
                    if(depth==0 || kind is 3 or 4 || nested)return;
                    string? target=new DirectoryInfo(p).ResolveLinkTarget(true)?.FullName;
                    if(target==null||Same(target,p))return;
                    Walk(target,Under(target,Shared)?2:kind,depth+1,nested,p,!Under(target,Shared));return;
                }
                if(File.Exists(Path.Combine(p,"SKILL.md"))){
                    if(seen.TryGetValue(p,out var old)){
                        if(!old.Paths.Contains(alias??p))old.Paths.Add(alias??p);
                        return;
                    }
                    var (name,about,version)=Library.Header(p);
                    var (cat,zh)=Library.Lookup(name,p,about);
                    var m=P.Get(p);
                    var e=new Entry{Dir=p,Paths=[alias??p],Name=name,About=about,Zh=zh,Version=version,Kind=kind,Cat=cat,M=m,Nested=nested,Linked=viaLink};
                    e.GitFolder=Directory.Exists(Path.Combine(p,".git"))||File.Exists(Path.Combine(p,".git"));
                    e.Modified=File.GetLastWriteTimeUtc(Path.Combine(p,"SKILL.md")).Ticks;
                    seen[p]=e;
                    if(kind==1&&Same(Path.GetDirectoryName(p)!,AgentSkills)&&locks.TryGetValue(Path.GetFileName(p),out var v)&&Field(v,"sourceType")=="github"&&!m.Local&&m.Source==""){
                        var path=Field(v,"skillPath").Replace('\\','/');
                        if(path.EndsWith("SKILL.md")&&Regex.IsMatch(Field(v,"source"),@"^[\w.-]+/[\w.-]+$")){
                            m.Source="https://github.com/"+Field(v,"source");m.Folder=path[..^8].Trim('/');
                            m.Commit=Field(v,"commit");
                        }
                    }
                    if(m.Source==""&&!m.Local&&kind!=4){
                        string raw=Read(Path.Combine(p,".git","config"));
                        var readme=Path.Combine(p,"README.md");
                        if(File.Exists(readme)&&new FileInfo(readme).Length<1200000)raw+="\n"+Read(readme);
                        raw+="\n"+about;
                        var urls=Regex.Matches(raw,@"https://github\.com/[\w.-]+/[\w.-]+").Select(x=>x.Value.TrimEnd('.')).Distinct().Take(5);
                        e.Candidate=string.Join("   ",urls);
                    }
                    nested=true;
                }
                foreach(var d in Directory.GetDirectories(p)){
                    var n=Path.GetFileName(d);
                    if(n is ".git" or "node_modules" or ".venv" or "__pycache__" || n.StartsWith(".sm-"))continue;
                    if(n.StartsWith('.')&&n!=".system"&&kind!=4)continue;
                    Walk(d,n==".system"?3:kind,depth+1,nested,null,viaLink);
                }
            }catch(Exception ex){Errors++;Log(p+" "+ex.Message);}
        }
        Walk(Shared,2,0);Walk(UserSkills,0,0);Walk(AgentSkills,1,0);
        Walk(Path.Combine(Home,".codex","plugins","cache"),4,0);
        foreach(string root in P.Roots){
            string a=Path.Combine(root,".agents","skills"),c=Path.Combine(root,".codex","skills");
            if(Directory.Exists(a)||Directory.Exists(c)){Walk(a,5,0);Walk(c,5,0);}
            else Walk(root,6,0);
        }
        var otherRoots=OtherDirs();
        foreach(var other in otherRoots.Values){
            Walk(other,7,0);
            var parent=Path.GetDirectoryName(other)!;
            if(Directory.Exists(parent)&&!Link(parent))Walk(CacheOf(other),4,0);
        }
        All=seen.Values.OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Kind).ToList();
        foreach(var g in All.GroupBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1))foreach(var e in g)e.Dup=true;
        foreach(var e in All){
            Books.Apply(e);
            AssignAgents(e,otherRoots);
            e.Off=e.HasCodex&&Disabled(config,e);

        }
    }
    public static bool Disabled(string cfg,Entry e){
        bool off=false;
        foreach(Match block in Regex.Matches(cfg,@"(?ms)^\s*\[\[\s*skills\.config\s*\]\][^\n]*\n(.*?)(?=^\s*\[|\z)")){
            string s=block.Groups[1].Value;
            var m=Regex.Match(s,"(?m)^\\s*(path|name)\\s*=\\s*(['\"])(.*?)\\2");
            if(!m.Success)continue;
            string key=m.Groups[3].Value;
            if(m.Groups[2].Value=="\""){try{key=JsonSerializer.Deserialize<string>("\""+key+"\"")!;}catch(JsonException){continue;}}
            key=key.Replace('/','\\');
            if(m.Groups[1].Value=="name"?Same(key,e.Name):e.Paths.Append(e.Dir).Any(p=>Same(key,Path.Combine(p,"SKILL.md")))){
                var b=Regex.Match(s,@"(?m)^\s*enabled\s*=\s*(true|false)");
                if(b.Success)off=b.Groups[1].Value=="false";
            }
        }
        return off;
    }
    public void Toggle(List<Entry> entries,bool enable){
        if(entries.Count==0)return;
        if(entries.Any(e=>!e.CanToggle||e.M.Locked||e.Kind is 3 or 4))throw new InvalidOperationException(T("所选项目不支持此操作","Unsupported selection"));
        Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
        if(File.Exists(Config)&&Link(Config))throw new IOException(Config);
        byte[] initial=File.Exists(Config)?File.ReadAllBytes(Config):[];
        var prev=new UTF8Encoding(false,true).GetString(initial);
        string s=prev;
        foreach(var e in entries){
            string id=Short(Digest(Encoding.UTF8.GetBytes(e.Dir)));
            s=Regex.Replace(s,@"(?ms)^# SkillManager "+id+@"\r?\n.*?^# /SkillManager "+id+@"\r?\n?","");
            if(Disabled(s,e)==enable){
                s=s.TrimEnd()+"\r\n\r\n# SkillManager "+id+"\r\n";
                foreach(string path in e.Paths.Append(e.Dir).Where(p=>e.Kind==5||Under(p,UserSkills)||Under(p,AgentSkills)||Same(p,e.Dir)).Distinct(StringComparer.OrdinalIgnoreCase)){
                    var file=Path.Combine(path,"SKILL.md").Replace('\\','/');
                    s+="[[skills.config]]\r\npath = "+JsonSerializer.Serialize(file)+"\r\nenabled = "+(enable?"true":"false")+"\r\n";
                }
                s+="# /SkillManager "+id+"\r\n";
            }
        }
        if(s!=prev){
            string tmp=Config+".sm-"+Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp,s,new UTF8Encoding(false));
            if(File.Exists(Config)){
                if(!File.ReadAllBytes(Config).SequenceEqual(initial))throw new IOException(T("配置文件已更改","Configuration changed"));
                string save=Path.Combine(BackupRoot,"Config");
                Directory.CreateDirectory(save);
                File.WriteAllBytes(Path.Combine(save,DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+".toml"),initial);
                PublishFile(tmp,Config,true,initial);
            }else if(initial.Length==0)PublishFile(tmp,Config);
            else throw new IOException(Config);
        }
        foreach(var e in entries){e.Off=Disabled(s,e);Log((enable?"ON ":"OFF ")+e.Dir);}
    }
}
