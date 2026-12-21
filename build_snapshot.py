from pathlib import Path
import json,gzip,re,zipfile,hashlib
d=Path('checks')
sections="""0|development 开发工具|code 代码|code-quality 代码质量|coding 编程|core-dev 核心开发|developer-tools 开发者工具|development-and-testing 开发测试|testing 测试|test-automation 自动测试|debugging 调试|backend 后端|frontend 前端开发|front-end 前端|fullstack 全栈开发|api-integration API集成|web-development Web开发|web 网站|app-builder 应用构建|mobile 移动端|game-development 游戏开发|architecture 软件架构|framework 框架|super-code 编程语言|quality 质量|tool-quality 工具质量|reverse-engineering 逆向工程
1|design 设计|design-it 设计实践|creative 创意|graphics-processing 图形处理|media 媒体|media-processing 媒体处理|video 视频
2|content 内容创作|content-writing 内容写作|writing 写作|document-processing 文档处理|document-verification 文档核对|office-productivity 办公效率|presentation-processing 演示文稿|spreadsheet-processing 电子表格|knowledge-management 知识管理|productivity 效率工具
3|data 数据|data-ai 数据与AI|data-engineering 数据工程|data-science 数据科学|database 数据库|database-processing 数据库处理|databases 多数据库|engineering 工程|analysis 分析|science 科学|research 研究
4|agent-behavior 智能体行为|agent-evaluation 智能体评估|agent-orchestration 智能体编排|agent-persona 智能体角色|agent-squad 智能体团队|agent-tooling 智能体工具|ai 人工智能|ai-agents AI智能体|ai-ml 机器学习|ai-research AI研究|ai-testing AI测试|context-optimization 上下文优化|memory 记忆|mcp MCP|ml-ops 机器学习运维|orchestration 编排|prompt-engineering 提示工程|reasoning 推理|skill discovery 技能发现|skill-authoring 技能编写|voice-agents 语音助手|meta 元技能|andruia Andruia
5|automation 自动化|devops 开发运维|cloud 云服务|browser-automation 浏览器自动化|workflow 工作流|workflow-automation 工作流自动化|workflow-bundle 工作流套件|granular-workflow-bundle 分步工作流|operations 运维|reliability 可靠性|security 安全|pentest-tools 安全测试|tools 工具
6|ai-powered seo AI搜索优化|backlink & link-building 外链建设|blockchain 区块链|business 商业|business-strategy 商业策略|career-jobs 职业与求职|collaboration 协作|communication 沟通|community 社群|competitor analysis 竞品分析|consulting 咨询|content seo 内容搜索优化|ecommerce 电商|education 教育|finance 金融|growth 增长|health 健康|keyword research 关键词研究|learning 学习|legal 法律|leiloeiro 拍卖|lifestyle 生活|local seo 本地搜索优化|marketing 营销|monopoly 大富翁|on-page optimization 页面优化|payments 支付|personal-development 个人发展|planning 规划|product 产品|product-management 产品管理|project management 项目管理实践|project-management 项目管理|schema & structured data 结构化数据|seo 搜索优化|seo performance 搜索效果|seo utility 搜索工具|shopping 购物|technical seo 技术搜索优化|travel 旅行
8|uncategorized 未分类|general 通用"""
cats={}
for row in sections.splitlines():
 c,*items=row.split('|')
 for item in items:
  k,name=item.rsplit(' ',1);cats[k]=dict(Bucket=int(c),Zh=name)
import io
z=zipfile.ZipFile(io.BytesIO((d/'new.zip').read_bytes()));root=z.namelist()[0]
indexed=json.loads(z.read(root+'skills_index.json'))
extras=[]
for name,zh in [('assembly-instructions','将家具零件清单和模型整理成分步装配说明，核对连接关系、零件数量与缺失配件。'),('ikea-style-manual','用离线 HTML 和内联 SVG 制作可打印的分步操作手册，配上步骤编号和正误示例。')]:
 path='skills/'+name
 head=z.read(root+path+'/SKILL.md').decode()
 extras.append(dict(name=name,description=re.search(r'(?m)^description: "(.+)"',head)[1],path=path,category='design',risk=re.search(r'(?m)^risk: (.+)',head)[1],zh=zh,plugin={}))
zh=dict(map(json.loads,(d/'zhdata.jsonl').read_text('utf8').splitlines()))
q=d/'refined.jsonl'
if q.exists():zh.update(dict(map(json.loads,q.read_text('utf8').splitlines())))
special={line.split('|')[0]:line.split('|')[1] for line in Path("catalog.tsv").read_text('utf-8-sig').splitlines() if '|' in line}
special.update({'00-andruia-consultant':'梳理 AI 项目的代码与限制，推荐适用技能，输出西班牙语实施计划。','2d-games':'规划二维游戏的精灵图、图块地图、碰撞物理、相机和动画。','3d-games':'规划三维游戏的渲染、着色器、物理系统和相机。','python-pro':'使用现代 Python 编写异步程序、分析性能瓶颈并优化部署。','bash-scripting':'编写可复用的 Bash 脚本，检查错误处理、输入校验和测试。','agent-orchestrator':'组织多个智能体协作，划分任务并跟踪执行状态。','ai-agent-tool-routing':'设计智能体工具注册与调用规则，核对参数、权限和执行边界。'})
special.update({
 'a7s-analytics':'配置 A7s 网站分析工具，迁移历史分析数据并检查统计结果。',
 'agentapigate-web-data-mcp':'通过 AgentAPIGate 的只读 MCP 接口查询搜索结果、新闻、企业、岗位和电商数据。',
 'blender-pixel-art-style':'为 Blender 模型设计像素风格，处理低分辨率纹理和像素渲染。',
 'blender-animation':'在 Blender 中设置关键帧、运动节奏和动画曲线。',
 'blender-geometry-nodes':'使用 Blender 几何节点设计程序化建模和实例分布流程。',
 'blender-hard-surface':'为机械及工业产品创建 Blender 硬表面模型，处理边缘、倒角和表面细节。',
 'ingest-youtube':'将 YouTube 视频字幕整理为可检索的 Markdown 笔记。',
 'leiloeiro-avaliacao':'整理拍卖房产的估值依据，比较不同估价情景。',
 'leiloeiro-edital':'审核司法及非司法拍卖公告，归纳条款和风险。',
 'leiloeiro-juridico':'梳理房产拍卖的法律争议、程序问题和相关法规。',
 'leiloeiro-mercado':'分析房产拍卖市场的流动性、折价和投资回报。',
 'leiloeiro-risco':'整理房产拍卖风险并按指标评分。',
 'leiloeiro-ia':'整理司法与非司法房产拍卖的信息及分析材料。',
 'viral-generator-builder':'设计可分享的在线工具，如名称生成器、小测验和计算器。',
 'trtc-push':'接入和排查腾讯云即时通信的 TIMPush 消息推送服务。',
 'image-studio':'根据画面风格和使用条件选择可用的图像生成工具。',
 'docker-expert':'优化 Docker 镜像和多阶段构建，检查容器配置、安全性及编排方式。',
 'docker-compose':'使用 Docker Compose 定义、配置和运行多容器应用。',
 'docker-management':'管理 Docker 镜像、容器和相关资源。',
 'mermaid-expert':'使用 Mermaid 绘制流程图、时序图、实体关系图和架构图。',
 'brainstorming':'在设计或开发前梳理目标、约束与可行方案，明确实现方向。',
 'c4-component':'编写 C4 模型中的组件级架构文档。','c4-container':'梳理 C4 架构模型中的应用、服务与数据存储。',
 'favicon':'从源图像生成网站图标。','latex-paper-conversion':'把论文内容转换成 LaTeX 文档，整理公式、排版和引用。',
 'pdf-conversion-router':'根据 PDF 内容和目标格式选择转换工具与处理路线。',
 'pptx-deck-creation':'制作 PowerPoint 演示文稿，组织页面内容及视觉版式。',
 'python-pptx-generator':'使用 python-pptx 生成和编辑 PowerPoint 幻灯片。',
 'xlsx-formula-cache-verification':'检查 Excel 工作簿中的公式及其缓存计算结果。',
 'react-best-practices':'检查 React 应用的渲染、数据获取与性能优化。',
 'ai-agent-development':'设计和实现 AI 智能体，组织工具调用和任务执行流程。',
 'ai-agent-evaluation-benchmarking':'规划智能体评测任务，比较基准结果并跟踪性能变化。'})
records=[]
for x in indexed+extras:
 k=x['name'];en=x['description'].strip();cat=x['category'];assert cat in cats,cat
 text=special.get(k,x.get('zh',en if re.search('[一-龥]{3}',en) else zh.get(k,'')))
 if cat=='super-code' and k not in special:text='为 '+k+' 提供语言专项编码规范、实现模式和代码审查指南。'
 text=text.strip().replace('▁',' ').replace('⁇','').replace('<unk>','').replace('象征数学','符号数学').replace('Tree.js','Three.js').replace('超码指南','编程规范').replace('贝壳脚本','Shell 脚本')
 text=re.sub(r'(?<=[一-龥])\s+(?=[一-龥])','',text)
 text=re.sub(r'(?<=[一-龥]),\s*','，',text)
 text=re.sub(r'\.$','。',text)
 for src,to in [('多克集装箱','Docker 容器'),('管弦乐','编排'),('集装箱','容器'),('有机交通','自然搜索流量'),('有机流量','自然搜索流量'),('美人鱼图','Mermaid 图'),('混合器','Blender'),('贝壳','Shell'),('人工智能代理','AI 智能体'),('AI代理','AI 智能体'),('AI 代理','AI 智能体'),('工作流量','工作流'),('代号代码','代码')]:text=text.replace(src,to)
 if not re.search('[一-龥]{2}',text):print('review',k,text[:52],en[:61])
 plug=x['plugin'];tg=plug.get('targets',{})
 records.append(dict(Name=k,Folder=x['path'],Category=cat,EnglishText=en,ChineseText=text,Risk=x['risk'],Codex=tg.get('codex','unknown'),Claude=tg.get('claude','unknown'),Setup=plug.get('setup',{}).get('type')=='manual',Extra=not plug))
bundle=dict(Commit=z.comment.decode(),Categories=cats,Entries=records)
Path('awesome.json.gz').write_bytes(gzip.compress(json.dumps(bundle,ensure_ascii=False,separators=(',',':')).encode('utf-8'),compresslevel=7,mtime=0))
print(len(records),len(cats),Path('awesome.json.gz').stat().st_size)
prefix=root+'skills/'
names=set(x['Folder'] for x in records)
sources={name:{} for name in names}
for info in z.infolist():
 if info.is_dir() or not info.filename.startswith(prefix):continue
 filename=info.filename[len(root):]
 folder=filename.rsplit('/',1)[0]
 while folder.startswith('skills/'):
  if folder in names:sources[folder][filename[len(folder)+1:]]=None if ((info.external_attr>>16)&61440)==40960 else hashlib.sha256(z.read(info)).hexdigest()
  folder=folder.rsplit('/',1)[0]
assert all('SKILL.md' in x for x in sources.values())
Path('awesome-files.json.gz').write_bytes(gzip.compress(json.dumps(sources,separators=(',',':')).encode('utf8'),compresslevel=6,mtime=0))
print('files',sum(len(x) for x in sources.values()),'revision',bundle['Commit'])
