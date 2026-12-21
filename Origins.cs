namespace SkillManager;
sealed partial class Engine {
    // Only adjust the preview, never the installed files. Windows line endings
    // and generated Python bytecode do not constitute an upstream release.
    static void AdaptStage(Entry e,string stage,Snapshot before){
        string path=Path.Combine(stage,"SKILL.md");
        if(Same(e.M.Source.TrimEnd('/'),"https://github.com/sickn33/agentic-awesome-skills")&&File.Exists(path)){
            string local=File.ReadAllText(Path.Combine(e.Dir,"SKILL.md"));
            string incoming=File.ReadAllText(path);
            var head=new Regex(@"\A---[ \t]*\r?\n.*?\r?\n---[ \t]*(?=\r?\n|\z)",RegexOptions.Singleline);
            var old=head.Match(local);var next=head.Match(incoming);
            if(old.Success&&old.Value.Contains("aas-path: "+e.M.Folder,StringComparison.Ordinal)){
                Require(next.Success&&Same(Library.Header(stage).name,e.Name),T("仓库入口格式或名称已变，请手工核对","Upstream header changed. Review manually."));
                string body=incoming[next.Length..];
                if(body.Trim().ReplaceLineEndings("\n")==local[old.Length..].Trim().ReplaceLineEndings("\n"))body=local[old.Length..];
                File.WriteAllText(path,old.Value+body,new UTF8Encoding(false));
            }
        }
        foreach(var key in before.Files.Keys){
            string next=Path.Combine(stage,key),old=Path.Combine(e.Dir,key);
            if(!File.Exists(next)||new FileInfo(next).Length>2_000_000||new FileInfo(old).Length>2_000_000)continue;
            if(key is not ("LICENSE" or ".gitignore") && Path.GetExtension(key).ToLowerInvariant() is not (".ps1" or ".md" or ".txt" or ".yaml" or ".yml" or ".py" or ".json" or ".csv" or ".js" or ".ts" or ".toml" or ".sh"))continue;
            byte[] x=File.ReadAllBytes(old),y=File.ReadAllBytes(next);
            if(x.AsSpan().SequenceEqual(y)||x.Contains((byte)0)||y.Contains((byte)0))continue;
            if(Encoding.Latin1.GetString(x).Replace("\r\n","\n")==Encoding.Latin1.GetString(y).Replace("\r\n","\n"))File.WriteAllBytes(next,x);
        }
    }
    static bool CacheOnly(Snapshot before,Snapshot remote){
        var missing=before.Files.Keys.Except(remote.Files.Keys).ToArray();
        return missing.Length>0 && missing.All(k=>k.Split('/').Contains("__pycache__")&&k.EndsWith(".pyc")) &&
            remote.Files.All(k=>before.Files.TryGetValue(k.Key,out var old)&&old==k.Value);
    }
}
