using System.Net.Http;
namespace SkillManager;
sealed partial class Engine{
    bool archiveFallback;
    public int SelectiveRequests;
    internal Func<string,CancellationToken,Task<byte[]>>? TestRemote;
    async Task<byte[]> GetAwesomeFile(string url,CancellationToken ct){
        if(TestRemote!=null)return await TestRemote(url,ct);
        return await GetRemote(url,ct,16000000);
    }
    // Use GitHub's public file listing, verify each blob and keep the folder structure.
    // Switch to one archive per checking pass when the listing API is unavailable.
    async Task<string?> TryAwesomeFolder(string folder,CancellationToken token){
        if(archiveFallback||!folder.StartsWith("skills/",StringComparison.Ordinal))return null;
        var work=Work();
        var pinned=await PinnedFolder(folder,work,token);if(pinned!=null)return pinned;
        static string Enc(string path)=>string.Join('/',path.Split('/').Select(U));
        int dirs=0;
        var files=new List<(string path,string relative,string hash,long size)>();
        long total=0;
        async Task ListFolder(string parent){
            if(++dirs>16)throw new IOException("Large skill folder");
            var api="https://api.github.com/repos/"+AwesomeRepo+"/contents/"+Enc(parent)+"?ref=main";
            SelectiveRequests++;
            var listing=JsonSerializer.Deserialize<JsonElement>(await GetAwesomeFile(api,token));
            if(listing.ValueKind!=JsonValueKind.Array||listing.GetArrayLength() is 0 or >=1000)throw new IOException("Incomplete listing");
            foreach(var item in listing.EnumerateArray()){
                string name=Str(item,"name"),path=Str(item,"path"),kind=Str(item,"type");
                Require(path==parent+"/"+name&&name.Length>0&&!name.Contains('/')&&!name.Contains('\\')&&!name.Any(char.IsControl));
                string relative=path[(folder.Length+1)..];Child(work,relative);
                if(kind=="dir"){await ListFolder(path);continue;}
                if(kind!="file"||J(item,"submodule_git_url").ValueKind==JsonValueKind.String)throw new IOException("Unsupported file type");
                string hash=Str(item,"sha");long size=Num(item,"size")??long.MaxValue;
                if(!Regex.IsMatch(hash,"^[0-9a-f]{40}$")||size>16000000||files.Count>=150||(total+=size)>80000000)throw new IOException("Large file set");
                files.Add((path,relative,hash,size));
            }
        }
        try{
            await ListFolder(folder);
            Require(files.Any(f=>f.relative=="SKILL.md"));
            await Parallel.ForEachAsync(files,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=token},async(item,ct)=>{
                var bytes=await GetAwesomeFile("https://raw.githubusercontent.com/"+AwesomeRepo+"/main/"+Enc(item.path),ct);
                using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                digest.AppendData(Encoding.ASCII.GetBytes("blob "+bytes.Length+"\0"));digest.AppendData(bytes);
                if(bytes.Length!=item.size||!Same(Convert.ToHexString(digest.GetHashAndReset()),item.hash))throw new IOException("Git content mismatch");
                string dest=Child(work,item.relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                await using var target=new FileStream(dest,FileMode.CreateNew,FileAccess.Write);
                await target.WriteAsync(bytes,ct);
            });
            return work;
        }catch(Exception ex)when(!token.IsCancellationRequested&&ex is IOException or HttpRequestException or JsonException or OperationCanceledException){
            Log("AAS listing unavailable, using archive: "+ex.GetType().Name);
            Clean(work);archiveFallback=true;return null;
        }
    }
}
