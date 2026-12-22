using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
namespace SkillManager;

// Isolated Python runtime. Only fixed, hash-pinned archives are accepted.
sealed class OfflineChinese(string root):IDisposable {
    static readonly (string Name,string Url,string Hash)[] Packages=[
        ("python","https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip","4ACBED6DD1C744B0376E3B1CF57CE906F9DC9E95E68824584C8099A63025A3C3"),
        ("ctranslate2","https://files.pythonhosted.org/packages/d4/2b/f2338098f354b32a9bca0992af32c6746975da2f7246b3bcb01fab3aa4f8/ctranslate2-4.9.4-cp312-cp312-win_amd64.whl","df1bec3e2f3d675e1e3606bbc6be12f69bfb0c060a9c583227758ad2b364f8b0"),
        ("sentencepiece","https://files.pythonhosted.org/packages/b5/78/47be22c27976afed9f88cb9bcdb225abb37991c1ff442a9234e64e7a3d23/sentencepiece-0.2.3-cp312-cp312-win_amd64.whl","972af959c63cde446210a8935524806820c253afa4b0a97d83c206b857085f44"),
        ("pyyaml","https://files.pythonhosted.org/packages/53/e8/1f393fa258c0f26d284e8d511b928106754871d2b62a1bb3365aaf220540/pyyaml-6.0.5-cp312-cp312-win_amd64.whl","f570b8a68c24563f835c398a63114daabc93edac6d96500018bf944ebe6b3e17"),
        ("numpy","https://files.pythonhosted.org/packages/36/fa/8c9210162ca1b88529ab76b41ba02d433fd54fecaf6feb70ef9f124683f1/numpy-2.2.6-cp312-cp312-win_amd64.whl","c1f9540be57940698ed329904db803cf7a402f3fc200bfe599334c9bd84a40b2"),
        ("model","https://argos-net.com/v1/translate-en_zh-1_9.argosmodel","433E7C4F034D87FBE2353161E05F18646D7999452F801A4E1F0378522B9850AB"),
    ];
    public string Folder=>Path.Combine(root,"Data","zh-en2cn-1");
    public bool Ready=>File.Exists(Path.Combine(Folder,"ready.txt"))&&File.Exists(Path.Combine(Folder,"python.exe"));
    public async Task Install(string? archives,IProgress<string>? progress,CancellationToken token){
        if(Ready)return;
        if(Directory.Exists(Folder))throw new IOException(T("语言包目录不完整，请先移走损坏的目录。","Move the incomplete language pack folder before retrying."));
        var temp=Folder+"."+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(temp);
        try{
            using var web=new HttpClient{Timeout=TimeSpan.FromMinutes(8)};
            foreach(var (name,url,hash) in Packages){
                token.ThrowIfCancellationRequested();
                progress?.Report(name);
                var file=Path.Combine(archives??temp,name+".zip");
                if(archives==null){
                    using var r=await web.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                    r.EnsureSuccessStatusCode();
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                    deadline.CancelAfter(TimeSpan.FromMinutes(10));
                    await using var output=File.Create(file);
                    await using var source=await r.Content.ReadAsStreamAsync(deadline.Token);
                    var b=new byte[65536];int n;long total=0,last=0;
                    while((n=await source.ReadAsync(b,deadline.Token))!=0){
                        total+=n;
                        if(total>100_000_000)throw new InvalidDataException(name);
                        await output.WriteAsync(b.AsMemory(0,n),deadline.Token);
                        if(total-last>=1024*1024){progress?.Report(name+"  ·  "+total/1048576+" MB");last=total;}
                    }
                }
                await using(var stream=File.OpenRead(file)){
                    var actual=Convert.ToHexString(await SHA256.HashDataAsync(stream,token).ConfigureAwait(false));
                    if(!Same(actual,hash))throw new InvalidDataException(name+" SHA-256");
                    stream.Position=0;
                    ZipFile.ExtractToDirectory(stream,temp);
                }
                if(archives==null)File.Delete(file);
            }
            token.ThrowIfCancellationRequested();
            File.WriteAllText(Path.Combine(temp,"ready.txt"),"Argos en_zh 1.9");
            for(int attempt=0;;attempt++){
                try{Directory.Move(temp,Folder);break;}
                catch(IOException) when(attempt<16&&!Directory.Exists(Folder)){await Task.Delay(500,token);}
            }
        }finally{
            if(Directory.Exists(temp))try{Directory.Delete(temp,true);}catch(IOException){}
        }
    }
    const string Script="""
import sys,json,re
import ctranslate2 as ct, sentencepiece as sp
base='translate-en_zh-1_9/'
m=ct.Translator(base+'model',device='cpu',compute_type='int8',inter_threads=1,intra_threads=3)
v=sp.SentencePieceProcessor(model_file=base+'sentencepiece.model')
for line in sys.stdin:
    try:
        text=json.loads(line)
        parts=[]
        for s in re.split(r'(?<=[.?!;])\s+(?=[A-Z])|\n+',text):
            while len(s)>320:
                i=s.rfind(' ',80,320)
                if i<0:i=320
                parts.append(s[:i])
                s=s[i:].strip()
            if s.strip():parts.append(s.strip())
        outputs=m.translate_batch([v.encode(x,out_type=str) for x in parts],beam_size=3,max_batch_size=12,max_decoding_length=192,repetition_penalty=1.05)
        result=' '.join(v.decode(o.hypotheses[0]).strip() for o in outputs)
        print(json.dumps(result),flush=True)
    except Exception:
        print('""',flush=True)
""";
    readonly SemaphoreSlim gate=new(1,1);
    Process? child;
    bool disposed;
    long activity;
    void Stop(){
        try{if(child!=null&&!child.HasExited)child.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        child?.Dispose();child=null;
    }
    async Task Retire(long id){
        await Task.Delay(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        await gate.WaitAsync().ConfigureAwait(false);
        try{if(activity==id)Stop();}finally{gate.Release();}
    }
    public async Task<string> Translate(string text,CancellationToken ct){
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try{
            ObjectDisposedException.ThrowIf(disposed,this);
            if(!Ready)throw new IOException(T("请在翻译设置中安装离线语言包。","Install the offline pack in Translation settings."));
            if(child==null||child.HasExited){
                Stop();
                var info=new ProcessStartInfo(Path.Combine(Folder,"python.exe")){
                    WorkingDirectory=Folder,UseShellExecute=false,CreateNoWindow=true,
                    ArgumentList={"-I","-B","-X","utf8","-u","-c",Script},RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8
                };
                child=Process.Start(info)??throw new IOException();
                child.BeginErrorReadLine();
            }
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(75));
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(text).AsMemory(),timeout.Token).ConfigureAwait(false);
            string? raw=await child.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if(raw==null)throw new IOException(T("离线语言包启动失败，请检查运行环境。","Could not start offline translation."));
            _=Retire(++activity);
            return JsonSerializer.Deserialize<string>(raw)??"";
        }catch{Stop();throw;}finally{if(disposed)Stop();gate.Release();}
    }
    public void Dispose(){
        disposed=true;
        if(gate.Wait(0))try{Stop();}finally{gate.Release();}
    }
}
