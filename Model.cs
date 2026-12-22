global using System.IO;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Security.Cryptography;
global using System.Runtime.InteropServices;
global using static SkillManager.Lang;
namespace SkillManager;

static class Lang {
    public static bool English;
    public static string T(string zh,string en)=>English?en:zh;
    public static string[] Cats=>T("开发工具|界面与多媒体|文档办公|工程与数据|AI 与插件|系统与自动化|分析与生活|模板|其他","Development|Design & media|Documents|Engineering & data|AI & plugins|Automation|Research & life|Templates|Other").Split('|');
    public static string[] Sources=>T("独立目录|Agents|CC Switch|系统内置|插件缓存|项目|自定义","Local|Agents|CC Switch|Bundled|Plugin cache|Project|Custom").Split('|');
    public static string Short(string s)=>s[..Math.Min(10,s.Length)];
    public static string Digest(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
    public static bool Same(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
    public static bool Under(string path,string dir)=>Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
}
class Meta {
    public string TranslationSource {get;set;}="";
    public string InstalledFor {get;set;}="";
    public string PublisherId {get;set;}="";
    public string Origin {get;set;}="";
    public string OriginEn {get;set;}="";
    public string Provider {get;set;}="";
    public string Note {get;set;}="";
    public string Zh {get;set;}="";
    public string Tag {get;set;}="";
    public string Source {get;set;}="";
    public string Branch {get;set;}="";
    public string Folder {get;set;}="";
    public string Baseline {get;set;}="";
    public string Ignore {get;set;}="";
    public string Commit {get;set;}="";
    public bool Locked {get;set;}
    public bool Local {get;set;}
}
class Prefs {
    public string GitHubClientId {get;set;}="";
    public string Agent {get;set;}="Codex";
    public Dictionary<string,string> CheckTimes {get;set;}=new();
    public List<Feed> Feeds {get;set;}=[];
    public bool Translate {get;set;}=true;
    public bool AutoChinese {get;set;}=true;
    public bool FallbackChinese {get;set;}=true;
    public bool SendLocal {get;set;}
    public int Translator {get;set;}
    public string ChatEndpoint {get;set;}="https://api.deepseek.com";
    public string ChatModel {get;set;}="deepseek-v4-flash";
    public bool TranslationDefault121 {get;set;}
    public Dictionary<string,string> Translations {get;set;}=new();
    public string CCPath {get;set;}=""; public bool En {get;set;}
    public bool Dark {get;set;}=true;
    public bool NewTheme {get;set;}
    public bool Auto {get;set;}
    public bool CheckAppUpdates {get;set;}=true;
    public string Last {get;set;}="";
    public List<string> Roots {get;set;}=[];
    public Dictionary<string,Meta> Items {get;set;}=new();
    public Meta Get(string path){
        var k=path.ToUpperInvariant();
        if(!Items.TryGetValue(k,out var m)) Items[k]=m=new();
        return m;
    }
}
sealed class Store:IDisposable {
    const string Lib="winsqlite3.dll";
    [DllImport(Lib)] static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)]string n,out IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int length,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
    [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
    IntPtr db;
    string Run(string sql){
        if(sqlite3_prepare16_v2(db,sql,-1,out var p,0)!=0)throw Error();
        try {
            int rc=sqlite3_step(p);
            if(rc==100)return Marshal.PtrToStringUni(sqlite3_column_text16(p,0))??"";
            if(rc!=101)throw Error();
            return "";
        }finally{sqlite3_finalize(p);}
    }
    Exception Error()=>new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    public Prefs P;
    public Store(string root){
        Directory.CreateDirectory(root);
        if(sqlite3_open16(Path.Combine(root,"skills.db"),out db)!=0)throw Error();
        Run("create table if not exists settings(k integer primary key,v text)");
        var v=Run("select v from settings where k=1");
        P=v.Length==0?new():JsonSerializer.Deserialize<Prefs>(v)!;
        if(!P.TranslationDefault121){P.Translate=true;P.TranslationDefault121=true;}
        English=P.En;
    }
    public void Save()=>Run("insert or replace into settings values(1,'"+JsonSerializer.Serialize(P).Replace("'","''")+"')");
    public void Dispose(){if(db!=0)sqlite3_close(db);db=0;}
}
class Entry {
    public required string Dir,Name,About,Zh;
    public required Meta M;
    public int Kind,Cat;
    public List<string> Paths=[];
    public HashSet<string> Agents=new(StringComparer.OrdinalIgnoreCase);
    public bool HasCodex;
    public string Audience=>string.Join(" / ",Agents);
    public bool IsShared=>Agents.Count(x=>x!="CC Switch"&&x!=".agents")>1;
    public string Candidate="",Version="",Problem="",Remote="",Checked="",Before="",Hash="",Stage="",Why="";
    public bool Nested,Off,Dup,Pick,Edited,Ambiguous,Linked;
    public bool Ready=>Stage!="" && Remote!=Before && Remote!=M.Ignore && Problem=="" && !M.Locked && !Protected;
    public Entry PreviewCopy(){
        var e=(Entry)MemberwiseClone();e.M=JsonSerializer.Deserialize<Meta>(JsonSerializer.Serialize(M))!;return e;
    }
    public void Receive(Entry x){
        M.PublisherId=x.M.PublisherId;M.Baseline=x.M.Baseline;Remote=x.Remote;Stage=x.Stage;Before=x.Before;Problem=x.Problem;Why=x.Why;
        Hash=x.Hash;Checked=x.Checked;Edited=x.Edited;Ambiguous=x.Ambiguous;Pick=false;
    }
    public bool GitFolder; public long Modified;
    public bool Protected=>Kind==7&&M.InstalledFor==""||Kind is 3 or 4 || Nested || Linked || GitFolder;
    public bool CanToggle=>Paths.Any(p=>Under(p,Engine.UserSkills)||Under(p,Engine.AgentSkills)) || Kind==5;
    public string Category=>M.Tag!=""?M.Tag:Cats[Cat];
    public string ChineseInfo=>ChineseBooks.Valid(M.Zh)?M.Zh:Zh;
    public bool MissingZh=>!ChineseBooks.Valid(ChineseInfo);
    public string Info=>English && About!=""?About:ChineseInfo;
    public string State=>Reason switch{
        1=>T("可更新","Update"),2=>T("已锁定","Locked"),3=>T("已停用","Disabled"),4=>T("受保护","Protected"),
        5=>T("检查失败","Failed"),6=>Path.IsPathFullyQualified(M.Source)?T("副本一致","In sync"):T("已是最新","Current"),7=>T("已忽略","Ignored"),8=>T("未关联","Unlinked"),
        9=>T("本地修改","Modified"),10=>T("待核对","Review"),12=>T("外部更新","External"),11=>T("已发现","Found"),_=>T("已启用","Enabled")};
    public int Reason=>M.Locked?2:Problem!=""?5:Kind==2&&Ready?12:Ready?(Edited?9:Ambiguous?10:1):Remote!=""&&Remote==M.Ignore?7:Off?3:Protected?4:Remote!=""?6:!CanToggle?11:0;
    public string Location=>(Kind==7?Audience:Sources[Kind])+(Nested?" · "+T("子项","Nested"):"");
}
static class Library {
    static readonly Dictionary<string,(int,string)> data=new(StringComparer.OrdinalIgnoreCase);
    static Library(){
        using var s=new StreamReader(typeof(Library).Assembly.GetManifestResourceStream("SkillManager.catalog.tsv")!);
        int cat=8;
        while(s.ReadLine() is string l){
            if(int.TryParse(l,out int n)){cat=n;continue;}
            var t=l.Split('|',2);
            if(t.Length==2)data[t[0]]=(cat,t[1]);
        }
    }
    public static (string name,string about,string version) Header(string dir){
        using var sr=File.OpenText(Path.Combine(dir,"SKILL.md"));
        char[] b=new char[24000];string text=new(b,0,sr.ReadBlock(b,0,b.Length));
        var a=Regex.Split(text,@"(?m)^---\s*\r?$");
        string head=a.Length>2?a[1]:"";
        string Field(string key){
            var m=Regex.Match(head,@"(?m)^[ \t]*"+key+@":[ \t]*(.*(?:\n[ \t]+[^\n]+)*)");
            return Regex.Replace(m.Groups[1].Value,@"\s+"," ").Trim(' ','"','\'','>','|','-');
        }
        string name=Field("name"),desc=Field("description");
        if(name.Length==0||name.Length>128)name=Path.GetFileName(dir);
        if(desc=="")desc=Regex.Replace(a.Last().Trim(),@"\s+"," ");
        return (name,desc[..Math.Min(desc.Length,2600)],Field("version"));
    }
    public static (int,string) Lookup(string name,string path,string desc){
        if(data.TryGetValue(name,out var v)||data.TryGetValue(Path.GetFileName(path),out v))return v;
        if(Regex.IsMatch(desc,@"[\u4e00-\u9fa5]{3}"))return(8,desc);
        return (8,"尚无中文简介，可在详情中补充。 "+desc);
    }
}

