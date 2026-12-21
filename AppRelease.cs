using System.Diagnostics;
using System.Net;
using System.Net.Http;

namespace SkillManager;

static class AppRelease {
    const string Repo="zyl13148187-sys/SkillManager";
    const string Root="https://github.com/"+Repo+"/releases/";
    public const string Latest=Root+"latest";
    const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
    public static readonly Version Current=Version.Parse(typeof(AppRelease).Assembly.GetName().Version!.ToString(3));
    public static string UserAgent=>"SkillManager-Desktop/"+Current;
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(7),MaxResponseContentBufferSize=1024*1024
    };

    // A release can supply a version number only. Never launch a URL returned by the network.
    public static ProcessStartInfo Browser()=>new(Latest){UseShellExecute=true};
    static Version ParseTag(string? tag){
        if(tag!=null && Regex.IsMatch(tag,@"\A[vV]?[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}\z")
            && Version.TryParse(tag.TrimStart('v','V'),out var version))return version;
        throw new InvalidDataException("Expected a stable release tag");
    }
    public static async Task<Version> ReadAsync(CancellationToken token,HttpClient? client=null){
        client??=Client;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        using var head=new HttpRequestMessage(HttpMethod.Head,Latest);
        head.Headers.UserAgent.ParseAdd(UserAgent);
        head.Headers.CacheControl=new(){NoCache=true};
        try {
            using var response=await client.SendAsync(head,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){
                var target=response.Headers.Location??throw new InvalidDataException("Missing release tag");
                var url=new Uri(new Uri(Latest),target);
                const string prefix=Root+"tag/";
                if(!url.AbsoluteUri.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException("Unexpected redirect");
                return ParseTag(url.AbsoluteUri[prefix.Length..]);
            }
        }catch(HttpRequestException){}catch(OperationCanceledException) when(!deadline.IsCancellationRequested){}
        // Some networks block HEAD. A public REST lookup needs no account or marketplace credentials.
        deadline.Token.ThrowIfCancellationRequested();
        using var get=new HttpRequestMessage(HttpMethod.Get,Api);
        get.Headers.UserAgent.ParseAdd(UserAgent);
        using var reply=await client.SendAsync(get,deadline.Token).ConfigureAwait(false);
        reply.EnsureSuccessStatusCode();
        using var json=JsonDocument.Parse(await reply.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false));
        var data=json.RootElement;
        if(data.GetProperty("draft").GetBoolean()||data.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("Unpublished or preview version");
        return ParseTag(data.GetProperty("tag_name").GetString());
    }
}
