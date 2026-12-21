using System.IO.Compression;
namespace SkillManager;

static class Chinese {
    static readonly List<Offer> known=Offer.Seed();
    static readonly (string words,string hint,int cat)[] glossary=[
        ("pdf","处理 PDF 文档",2),("word docx","编写或编辑 Word 文档",2),("excel xlsx spreadsheet","处理电子表格",2),
        ("slides ppt pptx presentation","制作演示文稿",2),("document docs markdown","整理文档",2),("weather forecast","查询天气与预报",6),
        ("review","审查代码或内容",0),("github git","辅助代码仓库协作",0),("test testing playwright","执行或编写测试",0),
        ("frontend ui ux design","辅助界面设计",1),("image photo","生成或处理图像",1),("video","制作或处理视频",1),("audio speech","处理音频与语音",1),
        ("search find","搜索与发现资源",6),("research paper","检索和分析研究资料",6),("translate translation","翻译文本",2),("browser web","访问网页或操作浏览器",5),
        ("data analysis analytics","处理与分析数据",3),("cad autocad","辅助 CAD 绘图",3),("python javascript react code coding","辅助软件开发",0),
        ("email mail gmail","处理电子邮件",5),("calendar schedule","管理日程",5),("notion obsidian memory","整理笔记或记忆",4),
        ("workflow automation automate","自动化工作流",5),("mcp plugin agent agents","扩展智能助手能力",4),("creator builder","创建工具或技能",0)
    ];
    static readonly Dictionary<string,string> patterns=new(){
        ["ocr"]="识别扫描件中的文字",["pdf-to-docx"]="将 PDF 转换为 Word 文档",["pdf-to-word"]="将 PDF 转换为 Word 文档",
        ["pdf-to-markdown"]="将 PDF 内容转换为 Markdown",["pdf-merge"]="合并或拆分 PDF 文件",["pdf-extraction"]="提取 PDF 中的文本与数据",
        ["pdf-parsing"]="解析 PDF 文档结构与内容",["pdf-generation"]="把页面或内容导出为 PDF",["pdf-converter"]="转换 PDF 文件格式",
        ["pdf-form"]="填写或处理 PDF 表单",["pdf-weasyprint"]="用 WeasyPrint 将 HTML 转为 PDF",["svg-sanitization"]="清理 PDF 中的 SVG 内容",["pdf-compress"]="压缩 PDF 文件",["pdf-watermark"]="处理 PDF 水印",["chat-with-pdf"]="基于 PDF 内容回答问题",
        ["view-pdf"]="打开并查看 PDF 文档",["code-review"]="检查代码质量与潜在问题",["web-search"]="联网搜索资料",["image-generation"]="根据提示生成图片",
        ["web-design"]="设计网页布局与视觉样式",["find-skills"]="搜索可安装的智能体技能",["weather"]="查询实时天气或未来预报"
    };
    static readonly Dictionary<string,string> terms=new(){
        ["表格"]="excel",["文档"]="document",["演示"]="pptx",["天气"]="weather",["设计"]="design",["搜索"]="search",["绘图"]="cad",["船舶"]="ship",["图片"]="image",["图像"]="image",["视频"]="video",["代码"]="code",["开发"]="coding",["测试"]="test",["翻译"]="translation",["办公"]="office",["数据分析"]="data analysis",["自动化"]="automation",["浏览器"]="browser",["数据库"]="database",["邮件"]="email",["写作"]="writing",["金融"]="finance",["笔记"]="notes",["论文"]="paper",["技能"]="skills"
    };
    public static string Query(string term)=>terms.GetValueOrDefault(term.Trim(),term.Trim());
    public static bool Match(Offer o,string term){
        if(term.Trim()=="")return true;
        var text=string.Join(' ',o.Name,o.Repo,o.Folder,o.Zh,o.En,o.Translation,o.Origin,o.Awesome?.Category,o.Awesome==null?"":Engine.Group(o.Awesome.Category).Zh);
        return text.Contains(term.Trim(),StringComparison.OrdinalIgnoreCase)||text.Contains(Query(term),StringComparison.OrdinalIgnoreCase);
    }
    public static Offer Describe(string name,string repo,string folder,string en,string origin){
        var found=known.FirstOrDefault(o=>Same(o.Repo,repo)&&(folder!=""?o.Folder==folder:Same(o.Name,name)));
        var keys=Regex.Split(name.ToLowerInvariant(),@"[^a-z0-9]+");
        var hint=glossary.FirstOrDefault(row=>row.words.Split(' ').Intersect(keys).Any());
        var phrase=patterns.FirstOrDefault(x=>name.Contains(x.Key,StringComparison.OrdinalIgnoreCase)).Value??hint.hint;
        var zh=Regex.IsMatch(en,@"[\u4e00-\u9fff]{3}")?en:found?.Zh??(phrase!=null?"用途提示 · "+phrase:"暂无中文简介，点击详情可翻译公开说明。");
        return new(name,repo,folder,found?.Cat??(hint.hint==null?8:hint.cat),zh,en==""?found?.En??"":en){Origin=origin};
    }
}

sealed partial class Engine {
    async Task<(string dir,string publisher)> PullClaw(string owner,string slug,string pin,CancellationToken token){
        Require(SafeName(owner)&&SafeName(slug));
        string suffix="ownerHandle="+U(owner);
        var info=await Json("https://clawhub.ai/api/v1/skills/"+U(slug)+"?"+suffix,token);
        var detail=J(info,"skill");
        Require(Same(Str(J(info,"owner"),"handle"),owner)&&Same(Str(detail,"slug"),slug),T("发布者或技能不匹配","Skill or publisher mismatch"));
        var mod=J(info,"moderation");
        Require(J(mod,"isMalware").ValueKind!=JsonValueKind.True&&J(mod,"isSuspicious").ValueKind!=JsonValueKind.True&&
            Str(mod,"verdict") is not ("suspicious" or "malicious" or "blocked"),T("市场标记了风险，已中止下载","Blocked by marketplace moderation"));
        var data=await GetRemote("https://clawhub.ai/api/v1/download?slug="+U(slug)+"&"+suffix,token,50_000_000);
        using var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
        var dir=Work();Extract(zip,dir,"");
        string path=Path.Combine(dir,"_meta.json");
        Require(File.Exists(path)&&new FileInfo(path).Length<100000,T("缺少可核对的 ClawHub 元数据","Missing ClawHub package metadata"));
        var m=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path));string publisher=Str(m,"ownerId");
        Require(publisher!=""&&Same(Str(m,"slug"),slug)&&(pin==""||pin==publisher)&&Str(m,"version")!=""&&Str(m,"version")==Str(J(info,"latestVersion"),"version"),
            T("发布者或版本不一致，请重新核对来源","Publisher or version mismatch. Verify source."));
        return(dir,publisher);
    }
    async Task<Package> ResolvePreview(Offer offer,CancellationToken token){
        string dir;
        if(offer.Website){
            var site=offer.Site??await Discover(offer,token);
            Require(Same(new Uri(site.Index).Host,offer.Repo)&&Same(site.Skill,offer.Slug));
            dir=await PullSite(site,token);
            offer=offer with{Site=site,Name=site.Skill,En=site.Summary,PublisherId=site.Type};
        }else if(offer.Origin=="ClawHub"){
            Require(ClawAddress(offer.Address,out var h,out var s));
            var result=await PullClaw(h,s,offer.PublisherId,token);dir=result.dir;
            offer=offer with{PublisherId=result.publisher,Name=Library.Header(dir).name};
        }else{
            if(offer.Origin=="skills.sh"){
                var list=await BrowseRepo(new(offer.Repo,offer.Repo),token);
                var matches=list.Where(i=>Same(i.Name,offer.Slug)||Same(i.Folder.Split('/').Last(),offer.Slug)).ToArray();
                if(matches.Length==0)matches=list.Where(i=>Same(i.Name,offer.Name)).ToArray();
                Require(matches.Length==1,T("仓库内无法唯一定位，请按仓库地址搜索后选择目录","Ambiguous skill. Search by repository and select the folder."));
                offer=offer with{Folder=matches[0].Folder,Name=matches[0].Name,En=matches[0].En};
            }
            dir=await Fetch(offer.Repo,offer.Branch,offer.Folder,token);
        }
        token.ThrowIfCancellationRequested();
        Require(SafeName(offer.Name)&&!HasName(offer.Name),T("已存在同名技能或名称无效","Name in use or invalid"));
        return InspectPackage(offer,dir);
    }
}
