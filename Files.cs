using System.IO.Compression;
namespace SkillManager;

record Manifest(string Name,string Dir,int Kind,string Hash,string Reason,DateTime Time,Meta Settings,bool Protected);
record Backup(string File,Manifest Info,long Bytes);
record Snapshot(SortedDictionary<string,string> Files,string Hash);
sealed partial class Engine {
    const long Limit=350_000_000;
    static void Require(bool ok,string? msg=null){
        if(!ok)throw new InvalidOperationException(msg??T("路径或内容不符合安全检查","Unsafe path or content"));
    }
    static string Child(string root,string name){
        Require(name.Length>0&&!name.Contains('\\')&&!name.Contains(':')&&!name.StartsWith('/')&&
            name.Split('/').All(n=>n.Length>0&&!n.EndsWith('.')&&!n.EndsWith(' ')&&!n.Equals(".git",StringComparison.OrdinalIgnoreCase)&&
            !Regex.IsMatch(n,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase)));
        var full=Path.GetFullPath(Path.Combine(root,name));
        Require(Under(full,root));return full;
    }
    public static Snapshot Tree(string root){
        var map=new SortedDictionary<string,string>(StringComparer.Ordinal);
        long size=0;
        void Visit(string dir,int depth){
            Require(depth<36&&!Link(dir));
            foreach(string p in Directory.EnumerateFileSystemEntries(dir)){
                Require(!Link(p),T("目录包含链接，已跳过操作 ","Linked file or directory ")+p);
                if(Directory.Exists(p)){Visit(p,depth+1);continue;}
                size+=new FileInfo(p).Length;Require(size<=Limit&&map.Count<18000);
                using var f=File.OpenRead(p);
                map.Add(Path.GetRelativePath(root,p).Replace('\\','/'),Convert.ToHexString(SHA256.HashData(f)));
            }
        }
        Visit(root,0);
        Require(map.Keys.Any(k=>Same(k,"SKILL.md")),T("缺少 SKILL.md","Missing SKILL.md"));
        return new(map,Digest(Encoding.UTF8.GetBytes(string.Join("\n",map.Select(k=>k.Value+" "+k.Key)))));
    }
    public static string Diff(string a,string b){
        var x=Tree(a).Files;var y=Tree(b).Files;
        var lines=new List<string>();
        foreach(var k in x.Keys.Union(y.Keys).Order()){
            if(!x.ContainsKey(k))lines.Add("＋  "+k);
            else if(!y.ContainsKey(k))lines.Add("−  "+k);
            else if(x[k]!=y[k]){
                lines.Add("≠  "+k);
                string l=Path.Combine(a,k),r=Path.Combine(b,k);
                if(new FileInfo(l).Length+new FileInfo(r).Length>300000||lines.Count>350)continue;
                string[] before=File.ReadAllLines(l),after=File.ReadAllLines(r);
                if(before.Concat(after).Any(v=>v.Contains('\0')))continue;
                int i=0,j=0;
                while(i<Math.Min(before.Length,after.Length)&&before[i]==after[i])i++;
                while(j<Math.Min(before.Length,after.Length)-i&&before[^(j+1)]==after[^(j+1)])j++;
                lines.Add("    @@ "+(i+1));
                foreach(var v in before.Skip(i).Take(before.Length-i-j).Take(16))lines.Add("    − "+v[..Math.Min(220,v.Length)]);
                foreach(var v in after.Skip(i).Take(after.Length-i-j).Take(16))lines.Add("    + "+v[..Math.Min(220,v.Length)]);
                if(Math.Max(before.Length,after.Length)-i-j>16)lines.Add("    …");
            }
        }
        return lines.Count==0?T("文件内容相同","Identical files"):string.Join("\n",lines);
    }
    public string Work()=>Directory.CreateDirectory(Path.Combine(Temp,Guid.NewGuid().ToString("N"))).FullName;
    static void Extract(ZipArchive z,string dest,string prefix){
        long size=0;int count=0;
        foreach(var f in z.Entries){
            if(!f.FullName.StartsWith(prefix,StringComparison.Ordinal)||f.FullName.EndsWith('/'))continue;
            string name=f.FullName[prefix.Length..];
            string path=Child(dest,name);
            size+=f.Length;
            Require(++count<18000&&size<=Limit&&((f.ExternalAttributes>>16)&0xF000)!=0xA000);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input=f.Open();using var output=new FileStream(path,FileMode.CreateNew);
            byte[] buf=new byte[65536];int n;long left=f.Length;
            while((n=input.Read(buf))>0){left-=n;Require(left>=0);output.Write(buf,0,n);}
            Require(left==0);
        }
        Require(File.Exists(Path.Combine(dest,"SKILL.md")),T("所选子目录缺少 SKILL.md","No SKILL.md at the selected folder"));
    }
    public string Unpack(Backup b){
        string dest=Work();
        using(var z=ZipFile.OpenRead(b.File))Extract(z,dest,"files/");
        Require(Tree(dest).Hash==b.Info.Hash,T("备份校验不一致","Backup verification failed"));
        return dest;
    }
    public Backup Pack(Entry e,string reason,string? expected=null){
        var snap=Tree(e.Dir);
        Require(expected==null||snap.Hash==expected,T("文件已变化，请重新检查","Files changed. Check again."));
        var head=new Manifest(e.Name,e.Dir,e.Kind,snap.Hash,reason,DateTime.Now,JsonSerializer.Deserialize<Meta>(JsonSerializer.Serialize(e.M))!,e.Protected||e.Kind==2);
        string path=Path.Combine(BackupRoot,head.Time.ToString("yyyyMMdd-HHmmss-ffff")+"-"+Guid.NewGuid().ToString("N")[..8]+".zip");
        var pending=path+".part";
        using(var z=ZipFile.Open(pending,ZipArchiveMode.Create)){
            foreach(var f in snap.Files.Keys)z.CreateEntryFromFile(Path.Combine(e.Dir,f),"files/"+f,CompressionLevel.Fastest);
            using var s=z.CreateEntry("manifest.json").Open();JsonSerializer.Serialize(s,head);
        }
        var b=new Backup(pending,head,new FileInfo(pending).Length);
        Clean(Unpack(b));
        PublishFile(pending,path);
        Log("BACKUP "+reason+" "+e.Dir+" → "+path);
        return b with{File=path};
    }
    public List<Backup> Backups(){
        List<Backup> list=[];
        foreach(string file in Directory.GetFiles(BackupRoot,"*.zip")){
            try{
                using var z=ZipFile.OpenRead(file);var m=z.GetEntry("manifest.json")!;
                Require(m.Length<1000000);
                using var s=m.Open();
                var head=JsonSerializer.Deserialize<Manifest>(s)!;
                Require(Path.IsPathFullyQualified(head.Dir)&&head.Hash.Length==64);
                list.Add(new(file,head,new FileInfo(file).Length));
            }catch(Exception ex){Log("BACKUP ERROR "+file+" "+ex.Message);}
        }
        return list.OrderByDescending(x=>x.Info.Time).ToList();
    }
    public void Drop(Backup b){
        Require(Same(Path.GetDirectoryName(b.File)!,BackupRoot)&&!Link(b.File)&&b.File.EndsWith(".zip"));
        File.Delete(b.File);Log("PURGE "+b.File);
    }
    public bool Allowed(string d){
        if(!Path.IsPathFullyQualified(d)||Under(d,BackupRoot)||Under(d,Path.Combine(Root,"Data"))||Under(Root,d)||Same(Root,d)||Under(d,Shared)||Under(d,Path.Combine(Home,".codex","plugins"))||Under(d,Path.Combine(UserSkills,".system")))return false;
        var roots=P.Roots.SelectMany(q=>Directory.Exists(Path.Combine(q,".agents","skills"))||Directory.Exists(Path.Combine(q,".codex","skills"))?
            new[]{Path.Combine(q,".agents","skills"),Path.Combine(q,".codex","skills")}:new[]{q}).Append(UserSkills).Append(AgentSkills).Concat(OtherDirs().Values);
        foreach(var r in roots){
            if(!Under(d,r)||!Directory.Exists(r)||Same(d,r))continue;
            var p=new DirectoryInfo(Path.GetFullPath(d));
            while(p!=null){
                if(p.Exists&&Link(p.FullName))return false;
                if(Same(p.FullName,r))return true;
                p=p.Parent;
            }
        }
        return false;
    }
    public void Guard(Entry e){
        Require(e.Kind!=7||DeclaredExternal(e));
        if(OtherDirs().Values.Any(root=>Under(e.Dir,root)))Require(DeclaredExternal(e));
        Require(!Directory.Exists(Path.Combine(e.Dir,".git"))&&!File.Exists(Path.Combine(e.Dir,".git"))&&!e.M.Locked&&!e.Protected&&e.Kind!=2&&Allowed(e.Dir)&&!All.Any(i=>Under(i.Dir,e.Dir)&&(!i.Nested||i.M.Locked)),
            T("锁定、共享、嵌套或受保护的技能不能直接替换","Locked, shared, nested or protected item"));
    }
    static void CopyTree(string source,string target,Snapshot snap){
        Directory.CreateDirectory(target);
        foreach(string k in snap.Files.Keys){
            string dest=Child(target,k);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(Path.Combine(source,k),dest);
        }
        Require(Tree(target).Hash==snap.Hash);
    }
    // Antivirus or the indexer may briefly hold a directory handle after ZIP verification.
    static void PublishFile(string source,string target,bool replace=false,byte[]? snapshot=null){
        for(int attempt=0;;attempt++){
            if(snapshot!=null&&(!File.Exists(target)||!File.ReadAllBytes(target).SequenceEqual(snapshot)))throw new IOException(T("配置已被外部修改","Configuration changed externally"));
            try{File.Move(source,target,replace);return;}
            catch(Exception ex) when(attempt<5 && (ex is UnauthorizedAccessException || ex is IOException io && (io.HResult&65535) is 5 or 32 or 33) &&
                File.Exists(source)&&!Link(source)){
                Thread.Sleep(65<<attempt);
            }
        }
    }
    static void RenameDirectory(string source,string destination){
        for(int attempt=0;;attempt++){
            try{Directory.Move(source,destination);return;}
            catch(Exception ex) when(attempt<5 && (ex is UnauthorizedAccessException || ex is IOException io && (io.HResult&65535) is 5 or 32 or 33) &&
                Directory.Exists(source)&&!Directory.Exists(destination)&&!Link(source)){
                Thread.Sleep(80<<attempt);
            }
        }
    }
    internal bool TestFault;
    void Swap(Entry e,string? source,string? hash,string? expected){
        Guard(e);
        string d=e.Dir,parent=Path.GetDirectoryName(d)!,uid=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(parent,".sm-new-"+uid),old=Path.Combine(parent,".sm-old-"+uid);
        bool moved=false,placed=false;
        try{
            if(source!=null){
                var snap=Tree(source);Require(snap.Hash==hash);
                CopyTree(source,stage,snap);
            }
            if(expected!=null){
                Require(Tree(d).Hash==expected,T("操作期间文件已变化","Files changed during operation"));
                RenameDirectory(d,old);moved=true;
            }else Require(!Directory.Exists(d));
            if(source!=null){RenameDirectory(stage,d);placed=true;Require(Tree(d).Hash==hash);}
            if(TestFault)throw new IOException("test failure");
        }catch{
            if(placed)RenameDirectory(d,stage);
            if(moved)RenameDirectory(old,d);
            Log("ROLLBACK "+d);throw;
        }finally{Clean(stage);}
        if(moved)Clean(old);
    }
    public void Delete(Entry e){
        Guard(e);var b=Pack(e,"delete");
        Swap(e,null,null,b.Info.Hash);Log("DELETE "+e.Dir);
    }
    public void Restore(Backup b){
        var h=b.Info;
        Require(!h.Protected&&Allowed(h.Dir));
        var e=All.FirstOrDefault(i=>Same(i.Dir,h.Dir));
        if(e==null){
            Require(!Directory.Exists(h.Dir));
            e=new Entry{Dir=h.Dir,Name=h.Name,About="",Zh="",M=P.Get(h.Dir),Kind=h.Kind};
        }
        Guard(e);
        Require(Same(e.Name,h.Name)&&h.Kind==e.Kind&&Same(e.Dir,h.Dir));
        string source=Unpack(b);
        var before=Directory.Exists(h.Dir)?Pack(e,"restore").Info.Hash:null;
        Swap(e,source,h.Hash,before);
        P.Items[h.Dir.ToUpperInvariant()]=h.Settings;
        Db.Save();Log("RESTORE "+b.File);
    }
}
