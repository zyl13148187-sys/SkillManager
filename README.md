# Skill Manager · 技能管理器

在 Windows 上集中管理 Codex 等 AI 助手的技能。按 Agent 查看已安装的技能，核对来源和文件差异，只更新选中的项目。支持中文和英文界面。

**[下载 Windows x64 免安装包](https://github.com/zyl13148187-sys/SkillManager/releases/download/v1.2.5/SkillManager-1.2.5-win-x64.zip)** · [发布记录](https://github.com/zyl13148187-sys/SkillManager/releases) · [使用说明](使用说明.md) · [构建与测试](BUILD.md)

## 开始使用

1. 将 ZIP 解压到当前用户可写的独立文件夹，运行 `SkillManager.exe`。无需单独安装 .NET。
2. 在「我的技能」左侧选择关联的 Agent，查看技能的功能、路径和来源。可以停用或重新启用技能。
3. 进入「技能市场」，选择安装目标。搜索技能，点击「下载并预览」，检查文件和来源后再安装。
4. 点击「检查更新」，在更新中心查看差异，勾选需要的项目，再点击「更新所选」。更新前程序会自动备份。若有本地修改，请先确认差异。

## 中文介绍与翻译

在「设置 → 中文介绍 → 翻译设置」点击「安装语言包」。首次下载约 120 MB，程序会从 Python、PyPI 和 Argos 的官方分发地址获取固定版本，逐包校验 SHA-256。安装后无需单独配置 Python 或 API 密钥。保留 Data 文件夹即可复用语言包和缓存。

- 「我的技能」可按当前 Agent 补齐中文，来源下拉框可筛选「缺少中文介绍」。在设置中可一次补齐全部 Agent。
- 双击技能可看原文、重新翻译或手动编辑。手工说明优先保留，原文变化时旧的自动译文不会用于新文本。英文界面优先显示原文。
- 本机简介默认仅离线处理。市场公开简介默认允许使用 MyMemory 备用，可关闭。DeepSeek、OpenAI 及兼容接口为可选服务，启用前请核对地址、费用及隐私要求。

The optional English-to-Chinese pack runs locally. Install it from **Settings → Chinese descriptions → Translation settings**. Cloud summaries are optional. Sending local descriptions to an online provider requires a separate opt-in. See [使用说明](使用说明.md) for setup and third-party notices.

## 检查软件更新

v1.2.4 起，程序会在启动后和运行期间每 6 小时检查 GitHub 最新正式版。发现新版本后，点击左下角「前往下载」即可在默认浏览器打开[最新发布页](https://github.com/zyl13148187-sys/SkillManager/releases/latest)。也可以在「设置 → 软件更新」手动检查或关闭自动检查。

旧版用户请先手动下载一次。关闭程序，备份原文件夹并解压新版到原目录，保留 `Data` 和 `Backups`。程序不会自动覆盖本地文件。

## 技能市场

| 来源 | 用法 |
| --- | --- |
| Agentic Awesome | 内置 3,884 个技能目录、132 个分类。可离线搜索中英文介绍、路径和分类，按兼容性或安装状态筛选。 |
| skills.sh、ClawHub、GitHub | 在线发现技能。可在「管理来源」中选择启用的来源。GitHub 登录为可选功能。 |

在 Agentic Awesome 中，搜索和翻页只读取本地索引。「刷新目录」只下载上游 JSON 索引。安装和检查更新时优先获取所需文件，接口受限时可能下载整个仓库归档。中文说明多为机器翻译，具体用途请核对原文和技能文件。

第三方技能可能包含脚本。请检查来源、权限和文件内容，风险标签不能代替代码审查。请勿在反馈中上传数据库、备份、令牌或含个人路径的截图。

## English

Skill Manager is a portable, bilingual Windows x64 desktop app for AI agent skills. Extract the [release ZIP](https://github.com/zyl13148187-sys/SkillManager/releases/tag/v1.2.5) to a writable folder and launch `SkillManager.exe`. Filter by agent, browse the offline catalog or search online, preview files before installation and apply selected updates with automatic backups.

App updates are checked at startup and every six hours. Click **Download** to open the latest GitHub release in your default browser. Use **Settings → App updates** for manual checks or to turn off background checks.

To build from source on Windows, see [BUILD.md](BUILD.md). The application uses WPF and .NET 10. The bundled catalog is ready to use without running the optional Python tools.

## 数据来源与署名

内置目录基于 [sickn33 及贡献者的 Agentic Awesome Skills](https://github.com/sickn33/agentic-awesome-skills/tree/48166ac8e2f4cd87d3168d5e46a6421e3b8ee7d5)，对说明做了摘要、翻译和分类整理，补录了两个目录。参见[上游内容许可](https://github.com/sickn33/agentic-awesome-skills/blob/48166ac8e2f4cd87d3168d5e46a6421e3b8ee7d5/LICENSE-CONTENT)、[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 和 [第三方来源及例外](https://github.com/sickn33/agentic-awesome-skills/blob/48166ac8e2f4cd87d3168d5e46a6421e3b8ee7d5/docs/sources/sources.md)。各技能的许可以上游对应目录为准。
