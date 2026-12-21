using System.IO.Compression;
namespace SkillManager;

sealed partial class Engine {
    static readonly Lazy<Dictionary<string,Dictionary<string,string?>>> manifests=new(()=>{
        using var data=typeof(Engine).Assembly.GetManifestResourceStream("SkillManager.awesome-files.json.gz")!;
        using var gz=new GZipStream(data,CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,string?>>>(gz)!;
    });
    string? activeRevision;
    DateTimeOffset revisionAt;
    public int ManifestDownloads;
    public static string EmbeddedRevision=>snapshot.Value.Commit;
    static string? MainBranch(byte[] data){
        var match=Regex.Match(Encoding.ASCII.GetString(data),@"(?:\A|\n)[0-9a-f]{4}([0-9a-f]{40}) refs/heads/main(?:\x00|\n|$)");
        return match.Success?match.Groups[1].Value:null;
    }
    async Task<string?> PinnedFolder(string folder,string dest,CancellationToken ct){
        if(!seedByPath.Value.ContainsKey(folder)||TestRemote!=null)return null;
        try{
            if(activeRevision==null||DateTimeOffset.UtcNow-revisionAt>TimeSpan.FromMinutes(3)){
                var data=await GetRemote("https://github.com/"+AwesomeRepo+".git/info/refs?service=git-upload-pack",ct,5000000);
                activeRevision=MainBranch(data)??"";
                revisionAt=DateTimeOffset.UtcNow;
            }
            if(activeRevision!=EmbeddedRevision||!manifests.Value.TryGetValue(folder,out var files)||files.Count>80)return null;
            var revision=activeRevision;
            long size=0;
            await Parallel.ForEachAsync(files,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=ct},async(item,token)=>{
                Require(item.Value!=null);
                var path=Child(dest,item.Key);
                string relative=string.Join('/',(folder+"/"+item.Key).Split('/').Select(U));
                var bytes=await GetAwesomeFile("https://raw.githubusercontent.com/"+AwesomeRepo+"/"+revision+"/"+relative,token);
                Require(Same(Convert.ToHexString(SHA256.HashData(bytes)),item.Value!)&&Interlocked.Add(ref size,bytes.Length)<=80000000,T("文件校验失败，已停止下载","File verification failed"));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
                await stream.WriteAsync(bytes,token);
            });
            ManifestDownloads++;
            return dest;
        }catch(Exception ex)when(!ct.IsCancellationRequested&&ex is IOException or System.Net.Http.HttpRequestException or OperationCanceledException){
            Clean(dest);Directory.CreateDirectory(dest);Log("AAS pinned file unavailable, requesting listing");
            return null;
        }
    }
}
