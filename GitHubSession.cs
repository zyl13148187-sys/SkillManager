using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
namespace SkillManager;

sealed class GitHubSession {
    static readonly HttpClient shared=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=5_000_000
    };
    const string Api="https://api.github.com/";
    readonly HttpClient http;
    readonly GitHubVault? vault;
    readonly object sync=new();
    readonly SemaphoreSlim single=new(1);
    readonly Dictionary<string,(DateTimeOffset time,JsonElement json)> cache=new(StringComparer.OrdinalIgnoreCase);
    string key="";
    int generation;
    DateTimeOffset block;
    public string Account{get;private set;}="";
    public bool Remembered{get;private set;}
    public bool Invalid{get;private set;}
    public string StorageWarning{get;private set;}="";
    public record Budget(int Left,int Limit,DateTimeOffset Reset);
    public Budget? Quota{get;private set;}
    public DateTimeOffset BlockedUntil{get{lock(sync)return block;}}
    public bool Cached{get;private set;}
    internal Func<TimeSpan,CancellationToken,Task> Delay=Task.Delay;
    public GitHubSession(GitHubVault? credentials=null,HttpClient? service=null){
        vault=credentials;http=service??shared;
        if(vault==null)return;
        try{
            var current=vault.Load();
            if(current.key!=""){key=current.key;Account=current.user;Remembered=true;}
        }catch(IOException e){StorageWarning=e.Message;}
    }
    public static string QuotaText(Budget? q){
        if(q==null||q.Reset<=DateTimeOffset.UtcNow)return T("尚未查询","Not checked");
        return T($"剩余 {q.Left} / {q.Limit}   ·   {q.Reset.LocalDateTime:HH:mm:ss} 重置",$"{q.Left} / {q.Limit} left   ·   resets {q.Reset.LocalDateTime:HH:mm:ss}");
    }
    static HttpRequestMessage Request(string route,string secret){
        var req=new HttpRequestMessage(HttpMethod.Get,Api+route);
        req.Headers.UserAgent.ParseAdd("SkillManager-Desktop/1.2.3");
        req.Headers.Accept.Add(new("application/vnd.github+json"));
        if(secret!="")req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",secret);
        return req;
    }
    static string Field(JsonElement j,string name)=>j.TryGetProperty(name,out var x)&&x.ValueKind==JsonValueKind.String?x.GetString()!:"";
    static async Task<JsonElement> Read(HttpResponseMessage r,CancellationToken ct){
        try{return JsonSerializer.Deserialize<JsonElement>(await r.Content.ReadAsByteArrayAsync(ct));}
        catch(JsonException){throw new IOException(T("GitHub 响应格式异常","Unexpected response from GitHub"));}
    }
    static IOException Expired()=>new(T("GitHub 授权无效或已过期，请重新登录。","GitHub authorization is invalid or expired. Sign in again."));
    static void Status(HttpResponseMessage r){
        if(r.StatusCode==HttpStatusCode.Unauthorized)throw Expired();
        if(!r.IsSuccessStatusCode)throw new IOException(T("GitHub 请求失败，状态码 ","GitHub request failed. HTTP ")+(int)r.StatusCode);
    }
    public async Task Login(string token,bool remember,CancellationToken ct){
        string candidate=token.Trim();
        if(!Regex.IsMatch(candidate,@"\A[A-Za-z0-9_.-]{20,1024}\z"))throw new IOException(T("请填写有效的访问令牌，无需输入密码。","Enter a valid access token. No password is required."));
        using var req=Request("user",candidate);
        using var res=await http.SendAsync(req,ct);
        Status(res);
        var login=Field(await Read(res,ct),"login");
        if(!Regex.IsMatch(login,@"^[A-Za-z0-9_-]{1,100}$"))throw Expired();
        lock(sync){
            ct.ThrowIfCancellationRequested();
            if(remember){
                if(vault==null)throw new IOException("No credential store");
                vault.Store(login,candidate);
            }else if(Remembered||StorageWarning!="")vault?.Clear();
            Reset();Account=login;key=candidate;Remembered=remember;
        }
    }
    void Reset(){
        cache.Clear();generation++;key=Account=StorageWarning="";Quota=null;
        Cached=Remembered=Invalid=false;block=default;
    }
    public void Logout(){lock(sync){if(Remembered||StorageWarning!="")vault?.Clear();Reset();}}
    public async Task Refresh(CancellationToken ct){
        string secret;int stamp;
        lock(sync){secret=key;stamp=generation;}
        using var req=Request("rate_limit",secret);
        using var res=await http.SendAsync(req,ct);
        if(res.StatusCode==HttpStatusCode.Unauthorized)lock(sync){if(generation==stamp)Invalid=true;}
        Status(res);
        var json=await Read(res,ct);
        var s=json.GetProperty("resources").GetProperty("search");
        var budget=new Budget(s.GetProperty("remaining").GetInt32(),s.GetProperty("limit").GetInt32(),
            DateTimeOffset.FromUnixTimeSeconds(s.GetProperty("reset").GetInt64()));
        lock(sync){
            ct.ThrowIfCancellationRequested();
            if(generation!=stamp)return;
            Quota=budget;Invalid=false;
            if(budget.Left==0&&budget.Reset>block)block=budget.Reset.AddSeconds(1);
        }
    }
    static long Header(HttpResponseMessage r,string name)=>
        r.Headers.TryGetValues(name,out var values)&&long.TryParse(values.FirstOrDefault(),out long n)?n:-1;
    static Budget? FromHeaders(HttpResponseMessage res){
        long left=Header(res,"X-RateLimit-Remaining"),limit=Header(res,"X-RateLimit-Limit"),at=Header(res,"X-RateLimit-Reset");
        return left>=0&&left<=limit&&limit is >0 and <=int.MaxValue&&at is >0 and <253402300799?
            new((int)left,(int)limit,DateTimeOffset.FromUnixTimeSeconds(at)):null;
    }
    static IOException Limited(DateTimeOffset at)=>new(T($"搜索暂时限流，可于 {at.LocalDateTime:HH:mm:ss} 后重试。",$"Search rate limited. Retry after {at.LocalDateTime:HH:mm:ss}."));
    public async Task<JsonElement> Search(string encoded,CancellationToken ct,IProgress<string>? progress=null,bool refresh=false){
        await single.WaitAsync(ct);
        try{
            int stamp;string secret;
            lock(sync){
                stamp=generation;secret=key;Cached=false;
                if(Invalid)throw Expired();
                if(!refresh&&cache.TryGetValue(encoded,out var hit)&&DateTimeOffset.UtcNow-hit.time<TimeSpan.FromMinutes(3)){
                    Cached=true;return hit.json;
                }
            }
            bool waited=false;
            while(true){
                ct.ThrowIfCancellationRequested();
                var until=BlockedUntil;
                var wait=until-DateTimeOffset.UtcNow;
                if(wait>TimeSpan.Zero){
                    if(waited||wait>TimeSpan.FromSeconds(90))throw Limited(until);
                    progress?.Report(T($"GitHub 限流，{until.LocalDateTime:HH:mm:ss} 自动重试一次，可停止搜索。",$"GitHub rate limited. Retrying once at {until.LocalDateTime:HH:mm:ss}. Stop search to cancel."));
                    await Delay(wait,ct);waited=true;
                }
                ct.ThrowIfCancellationRequested();
                lock(sync){if(stamp!=generation)throw new OperationCanceledException();}
                using var req=Request("search/repositories?q="+encoded+"+topic:agent-skills+is:public&sort=stars&per_page=30",secret);
                using var res=await http.SendAsync(req,ct);
                var budget=FromHeaders(res);
                bool limited=res.StatusCode==HttpStatusCode.TooManyRequests||res.StatusCode==HttpStatusCode.Forbidden&&
                    (budget?.Left==0||res.Headers.RetryAfter!=null||(await res.Content.ReadAsStringAsync(ct)).Contains("rate limit",StringComparison.OrdinalIgnoreCase));
                lock(sync){
                    if(stamp!=generation)throw new OperationCanceledException();
                    if(res.StatusCode==HttpStatusCode.Unauthorized)Invalid=true;
                    if(budget!=null)Quota=budget;
                    if(limited||budget?.Left==0){
                        var now=DateTimeOffset.UtcNow;
                        var retry=res.Headers.RetryAfter;
                        var next=retry?.Date??now+(retry?.Delta??TimeSpan.Zero);
                        if(budget?.Left==0&&budget.Reset>next)next=budget.Reset;
                        block=next>now?next.AddSeconds(1):now.AddMinutes(1);
                    }
                }
                if(limited){
                    if(waited)throw Limited(BlockedUntil);
                    continue;
                }
                Status(res);
                var data=await Read(res,ct);
                if(!data.TryGetProperty("items",out var arr)||arr.ValueKind!=JsonValueKind.Array)throw new IOException("GitHub search response");
                lock(sync){
                    if(stamp!=generation)throw new OperationCanceledException();
                    if(cache.Count>=20)cache.Remove(cache.Keys.First());
                    cache[encoded]=(DateTimeOffset.UtcNow,data);
                }
                return data;
            }
        }finally{single.Release();}
    }
    async Task<JsonElement> OAuth(string path,Dictionary<string,string> args,CancellationToken ct){
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://github.com/login/"+path){Content=new FormUrlEncodedContent(args)};
        request.Headers.UserAgent.ParseAdd("SkillManager-Desktop/1.2.3");
        request.Headers.Accept.Add(new("application/json"));
        using var response=await http.SendAsync(request,ct);Status(response);return await Read(response,ct);
    }
    public async Task Device(string id,bool remember,Action<string> show,CancellationToken ct){
        id=id.Trim();
        if(!Regex.IsMatch(id,"^[a-zA-Z0-9]{10,64}$"))throw new IOException(T("请填写 OAuth 应用的 Client ID。","Enter the OAuth app Client ID."));
        var start=await OAuth("device/code",new(){["client_id"]=id},ct);
        string code=Field(start,"device_code"),user=Field(start,"user_code");
        if(code==""||!Regex.IsMatch(user,"^[A-Z0-9-]{6,20}$")||Field(start,"verification_uri")!="https://github.com/login/device")
            throw new IOException(T("请确认 Client ID 正确且已启用设备授权。","Check the client ID and enable device flow."));
        int seconds=Math.Clamp(start.GetProperty("interval").GetInt32(),5,900);
        var deadline=DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(start.GetProperty("expires_in").GetInt32(),1,1800));
        ct.ThrowIfCancellationRequested();show(user);
        while(DateTimeOffset.UtcNow.AddSeconds(seconds)<deadline){
            await Delay(TimeSpan.FromSeconds(seconds),ct);
            var answer=await OAuth("oauth/access_token",new(){
                ["client_id"]=id,["device_code"]=code,["grant_type"]="urn:ietf:params:oauth:grant-type:device_code"
            },ct);
            switch(Field(answer,"error")){
                case "authorization_pending":continue;
                case "slow_down":seconds+=5;continue;
                case "":await Login(Field(answer,"access_token"),remember,ct);return;
                default:throw new IOException(T("设备授权被拒绝或已过期。","Device access denied or expired."));
            }
        }
        throw new IOException(T("授权码已过期。","Device code expired."));
    }
}
