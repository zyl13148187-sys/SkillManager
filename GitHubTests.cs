using System.Net;
using System.Net.Http;
namespace SkillManager;
static partial class Tests {
    internal sealed class SimulatedGitHub:HttpMessageHandler{
        public Queue<Func<HttpRequestMessage,HttpResponseMessage>> Responses=new();
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Calls++;
            return Task.FromResult(Responses.Dequeue()(req));
        }
    }
    public static async Task GitHub(string folder,bool windows){
        var lines=new List<string>();
        void Test(bool ok,string what){if(!ok)throw new Exception(what);lines.Add("PASS "+what);}
        const string fake="unit_test_placeholder_0123456789";
        long reset=DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds();
        var handler=new SimulatedGitHub();
        using var client=new HttpClient(handler);
        var vault=windows?new GitHubVault(Path.Combine(folder,"test-"+Guid.NewGuid().ToString("N"))):null;
        var session=new GitHubSession(vault,client);
        HttpResponseMessage Reply(object item,int status=200)=>new((HttpStatusCode)status){Content=new StringContent(JsonSerializer.Serialize(item))};
        void Expect(string url,object body,bool auth=true,int status=200){
            handler.Responses.Enqueue(req=>{
                Test(req.RequestUri!.GetLeftPart(UriPartial.Path)==url&&req.Headers.Authorization?.ToString()==(auth?"Bearer "+fake:null),"request scope "+req.RequestUri.AbsolutePath);
                return Reply(body,status);
            });
        }
        const string api="https://api.github.com/";
        const string service="https://github.com/login/";
        var results=new {items=new[]{
            new{full_name="sample/public",name="public",description="public",@private=false},
            new{full_name="sample/hidden",name="hidden",description="hidden",@private=true}
        }};
        var source=new Feed("GitHub","GitHub");
        try{
            Expect(api+"user",new{login="demo"});
            await session.Login(fake,windows,default);
            Test(session.Account=="demo"&&session.Remembered==windows,"verified login");
            if(windows){
                session=new GitHubSession(vault,client);
                Test(session.Account=="demo"&&session.Remembered,"Windows credential round trip, isolated test key");
            }
            Expect(api+"rate_limit",new{resources=new{search=new{limit=30,remaining=25,reset}}});
            await session.Refresh(default);
            Test(session.Quota is {Limit:30,Left:25},"search quota distinct from core");
            handler.Responses.Enqueue(req=>{
                Test(req.RequestUri!.Host=="api.github.com"&&req.RequestUri.Query.Contains("is:public")&&req.Headers.Authorization?.Parameter==fake,"authenticated public search");
                var r=Reply(results);
                r.Headers.Add("X-RateLimit-Remaining","24");r.Headers.Add("X-RateLimit-Limit","30");r.Headers.Add("X-RateLimit-Reset",reset.ToString());
                return r;
            });
            var found=await Engine.SearchService(source,"pdf",default,session);
            Test(found.Count==1&&found[0].Name=="public"&&session.Quota?.Left==24,"exclude private results and update headers");
            var n=handler.Calls;
            await Engine.SearchService(source,"pdf",default,session);
            Test(n==handler.Calls&&session.Cached,"repeat query cache");
            Expect(api+"search/repositories",results);
            await Engine.SearchService(source,"pdf",default,session,null,true);
            Test(!session.Cached&&handler.Calls==n+1,"explicit refresh bypass");
            Expect(api+"user",new{},true,401);
            try{await session.Login(fake,false,default);throw new Exception();}catch(IOException ex){Test(!ex.Message.Contains(fake)&&session.Account=="demo","failed login leaves verified account unchanged");}
            Expect(api+"search/repositories",new{},true,401);
            try{await session.Search("invalid",default);throw new Exception();}catch(IOException){Test(session.Invalid,"expired authorization detected");}
            session.Logout();
            Test(session.Account==""&&session.Quota==null&&new GitHubSession(vault,client).Account=="","logout and credential removal");
            Expect(api+"search/repositories",results,false);
            await Engine.SearchService(source,"pdf",default,session);
            Test(!session.Cached,"anonymous after logout");
            var delays=new List<TimeSpan>();
            session.Delay=(span,ct)=>{delays.Add(span);return Task.CompletedTask;};
            handler.Responses.Enqueue(req=>{
                var r=Reply(new{},429);r.Headers.Add("Retry-After","4");return r;
            });
            Expect(api+"search/repositories",results,false);
            await session.Search("rate",default);
            Test(delays.Count==1&&delays[0]>=TimeSpan.FromSeconds(4),"retry after rate limit");
            session.Logout();delays.Clear();
            Expect(api+"search/repositories",new{message="secondary rate limit"},false,403);
            Expect(api+"search/repositories",new{},false,429);
            try{await session.Search("rate2",default);throw new Exception();}catch(IOException){Test(delays.Count==1&&delays[0].TotalSeconds>58,"secondary rate limit single retry");}
            using(var stop=new CancellationTokenSource()){
                session.Delay=(span,ct)=>{stop.Cancel();return Task.FromCanceled(ct);};
                try{await session.Search("cancel",stop.Token);throw new Exception();}catch(OperationCanceledException){Test(true,"cancel pending retry");}
            }
            session.Logout();delays.Clear();
            session.Delay=(span,ct)=>{delays.Add(span);return Task.CompletedTask;};
            Expect(service+"device/code",new{interval=5,expires_in=900,device_code="simulated",user_code="TEST-ONLY",verification_uri="https://github.com/login/device"},false);
            Expect(service+"oauth/access_token",new{error="authorization_pending"},false);
            Expect(service+"oauth/access_token",new{error="slow_down"},false);
            Expect(service+"oauth/access_token",new{access_token=fake},false);
            Expect(api+"user",new{login="demo"});
            await session.Device("testclientidentifier",false,c=>Test(c=="TEST-ONLY","device code display"),default);
            Test(session.Account=="demo"&&delays.Count==3&&delays.Last().TotalSeconds==10,"device flow polling and slow_down");
            Test(!session.Remembered&&new GitHubSession(vault,client).Account==""&&handler.Responses.Count==0,"session-only sign-in");
            session.Logout();
        }finally{
            vault?.Clear();
            File.WriteAllLines(Path.Combine(folder,"github-test.txt"),lines);
        }
    }
}
