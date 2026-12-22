using System.Net;
using System.Net.Http;
using System.Windows.Threading;
namespace SkillManager;
sealed class ChatTestHandler:HttpMessageHandler {
    public int Calls;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg,CancellationToken ct){
        Calls++;
        var json=JsonDocument.Parse(await msg.Content!.ReadAsByteArrayAsync(ct));
        if(msg.Method!=HttpMethod.Post||msg.Headers.Authorization?.Parameter!="sample"||
            msg.RequestUri!.AbsolutePath!="/v1/chat/completions"||json.RootElement.GetProperty("model").GetString()!="example"||
            !json.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!.Contains("Test files"))
            throw new Exception("Invalid chat request");
        return new(HttpStatusCode.OK){Content=new StringContent("""{"choices":[{"message":{"content":"核对文件并记录结果。"}}]}""",Encoding.UTF8,"application/json")};
    }
}
static partial class Tests {
    public static async Task<int> Language(string[] args,string root,string test){
        using var e=new Engine(root);
        if(args.Contains("--install-language")){
            await e.Books.Offline.Install(args.Contains("--from-archives")?Path.Combine(root,"archives"):null,null,default);
            string result=await e.Books.Offline.Translate("Create, review and edit Excel spreadsheets with formulas and charts.",default);
            File.WriteAllText(Path.Combine(test,"language-smoke.txt"),result);
            if(!ChineseBooks.Valid(result))throw new Exception("Offline model");
            return 0;
        }
        if(args.Contains("--language-test")){
            await LanguageChecks(root,test,e.Books);
            return 0;
        }
        e.Scan();
        var missing=e.All.Where(x=>x.MissingZh).ToArray();
        if(args.Contains("--fill-chinese")){
            var prefs=new Prefs{FallbackChinese=false};
            foreach(var entry in missing){
                var v=await e.Books.Make(prefs,entry.Name,entry.About,true,false,default);
                e.Books.Record(ChineseBooks.Key(entry),v);
            }
            e.Books.Save();e.Scan();missing=e.All.Where(x=>x.MissingZh).ToArray();
        }
        File.WriteAllLines(Path.Combine(test,"audit.tsv"),missing.Select(x=>ChineseBooks.Key(x)+"\t"+x.Name));
        File.WriteAllText(Path.Combine(test,"audit.txt"),$"Total {e.All.Count} Errors {e.Errors} Missing {missing.Length} Cache {e.Books.Count}");
        return e.Errors==0?0:1;
    }
    static async Task LanguageChecks(string root,string test,ChineseBooks books){
        var lines=new List<string>();
        void Pass(bool ok,string what){if(!ok)throw new Exception(what);lines.Add("PASS "+what);}
        var p=JsonSerializer.Deserialize<Prefs>("{}")!;
        Pass(p.AutoChinese&&!p.SendLocal&&p.Translator==0,"migration: automatic offline only for local skills");
        var isolated=Path.Combine(test,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(isolated,"Data"));
        var x=new Entry{Dir=isolated,M=new(),Name="example",About="Original text",Zh="尚无中文简介，可在详情中补充。 Original text"};
        Pass(x.MissingZh&&!ChineseBooks.Valid("用途提示 · 示例"),"placeholders excluded");
        using(var privateBooks=new ChineseBooks(isolated)){
            foreach(int provider in new[]{0,1,2,3,4}){
                p.Translator=provider;p.ChatEndpoint="https://example.invalid/v1";
                try{await privateBooks.Make(p,"test","Not for upload",true,true,default);throw new Exception("leak");}
                catch(IOException ex){Pass(ex.Message.Contains("离线")||ex.Message.Contains("offline"),"no network for local provider "+provider);}
            }
            privateBooks.Record(ChineseBooks.Key(x),"原文说明");
            for(int i=0;i<1100;i++)privateBooks.Record(i.ToString(),"示例文字");
            privateBooks.Save();
        }
        using(var again=new ChineseBooks(isolated)){
            again.Apply(x);
            Pass(!x.MissingZh&&again.Count==1101&&x.ChineseInfo=="原文说明","persistence above 1000 items");
            x.M.Zh="手工编辑内容";again.Apply(x);Pass(x.ChineseInfo==x.M.Zh,"manual priority");
            x.About="Updated";x.Zh="";again.Apply(x);Pass(x.ChineseInfo=="手工编辑内容","manual persists after edit");
            x.M.Zh="";Pass(again.Find(x.Name,x.About)==null&&x.MissingZh,"changed text misses cache");
            x.M.TranslationSource="market";x.M.Zh="旧市场译文";again.Apply(x);
            x.About="Changed";again.Apply(x);Pass(x.MissingZh,"installed summary invalidated");
        }
        using var client=new HttpClient(new ChatTestHandler());
        var answer=await ChineseBooks.Summarize("https://example.org/v1","example","sample","test","Test files",default,client);
        Pass(answer=="核对文件并记录结果。","mock AI summary via compatible chat endpoint");
        foreach(var u in new[]{"http://example.org","https://user@example.org","https://example.org?x=key"}){
            try{ChineseBooks.Endpoint(u);throw new Exception("unsafe service address");}catch(ArgumentException){Pass(true,"invalid address rejected");}
        }
        Pass(ChineseBooks.Endpoint("http://localhost:1234/v1/chat/completions").AbsolutePath=="/v1/chat/completions","local compatible API");
        Pass(books.Offline.Ready,"language pack installed");
        var cred=new GitHubVault(isolated,"Translation-Test");
        try{cred.Store("test","example-credential");Pass(cred.Load().key=="example-credential","isolated Windows credential round trip");}
        finally{cred.Clear();}
        Pass(cred.Load().key=="","test credential removed");
        var formatted=await books.Make(new Prefs{FallbackChinese=false},"test","_Build reports using [Excel](https://example.com/abc)._",true,true,default);
        Pass(!formatted.Contains("example.com")&&!formatted.StartsWith("_"),"clean markdown");
        var phrases=new[]{"Review and improve the quality of source code.","Generate an Excel spreadsheet with formulas and charts.","Find files and search their contents."};
        var results=await Task.WhenAll(phrases.Select(s=>books.Make(new Prefs{FallbackChinese=false},"sample",s,true,true,default)));
        Pass(results.All(ChineseBooks.Valid)&&results.Distinct().Count()==3,"concurrent local translations with no API key");
        var mixed=await books.Make(new Prefs{FallbackChinese=false},"sample",string.Join(" ",Enumerable.Repeat(phrases[0],7))+" "+phrases[1],true,true,default);
        Pass(mixed.Length>30&&mixed.Contains("Excel"),"long description retains last sentence");
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        try{await books.Make(new Prefs(),"test","test",true,true,cancelled.Token);throw new Exception("cancellation");}
        catch(OperationCanceledException){Pass(true,"cancel translation");}
        File.WriteAllLines(Path.Combine(test,"language-test.txt"),lines);
    }
}

sealed partial class Main {
    async Task DescriptionUiTrial(string folder){
        var original=Agent;
        var oldMode=P.Translator;var prev=P.ChatEndpoint;var prevModel=P.ChatModel;
        var originalEnglish=English;
        var testEntry=new Entry{Dir=folder,Name="ui-language-example",About="Simple source.",Zh="尚无中文简介",M=new()};
        testEntry.Agents.Add("Codex");
        core.All.Add(testEntry);
        source=18;Build();UpdateLayout();
        if(!shown.Contains(testEntry)||shown.Any(e=>!e.MissingZh))throw new Exception("Missing Chinese filter");
        core.Books.Record(ChineseBooks.Key(testEntry),"测试中文介绍");
        await FillChinese([testEntry]);
        if(shown.Contains(testEntry)||testEntry.Info!="测试中文介绍")throw new Exception("Batch fill");
        core.All.Remove(testEntry);
        source=0;Build();
        P.Translator=3;P.ChatEndpoint="https://api.openai.com/v1";P.ChatModel="gpt-4.1-mini";
        Switch(true,true);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=OwnedWindows.Cast<Window>().Last();ShotWindow(w,Path.Combine(folder,"translation-ai-en.png"));w.Close();
        }));
        TranslationDialog();
        P.Translator=oldMode;P.ChatEndpoint=prev;P.ChatModel=prevModel;
        Switch(originalEnglish,true);
        if(Agent!=original)throw new Exception("Changed agent");
        File.WriteAllText(Path.Combine(folder,"language-ui.txt"),"PASS missing description filter, batch fill, English AI settings, preserve agent");
    }
}
