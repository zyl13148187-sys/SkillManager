# Skill Manager 1.2.5

Translation tests on Windows x64
1. Run `SkillManager.exe --install-language` in a dedicated release folder to download and validate the offline runtime. `--from-archives` reads the six verified ZIP files named in OfflineChinese.cs from an adjacent archives folder instead.
2. Run `--language-test` for local translation, cache, endpoint, privacy defaults and simulated chat tests. `--qa` tests UI and batch filling. Add `--qa-pack` with the six archives present for a clean offline UI test. The `--online-ui` option queries public markets.
3. `--audit-chinese` reports counts and missing names in QA. `--fill-chinese` uses the local model for missing entries and writes the separate cache. Keep the entire QA, Data, archives and Backups folders private.



Run `SkillManager.exe --release-test` for isolated version and redirect tests. Add `--live-release` to read the public GitHub release tag. The `--qa` UI test simulates a new version, intercepts the browser launch and checks both languages. Publish stable versions as vMAJOR.MINOR.PATCH and mark the release as Latest. The application version is read from the project assembly.

Build on Windows x64 with the SDK in global.json. The WPF application uses the Windows SQLite library. No external database server, Python, Node.js or third-party UI libraries are required.

```powershell
dotnet restore
dotnet publish -c Release --no-restore -o .\release
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--qa' -Wait -WindowStyle Hidden
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--awesome-test' -Wait -WindowStyle Hidden
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--github-test' -Wait -WindowStyle Hidden
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--sites-test' -Wait -WindowStyle Hidden
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--online-test' -Wait -WindowStyle Hidden
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--qa','--online-ui' -Wait -WindowStyle Hidden
Start-Process -FilePath .\release\SkillManager.exe -ArgumentList '--net-test' -Wait -WindowStyle Hidden
```

Run verification in a fresh output folder. The local QA switch uses isolated fixtures and reads workstation skill metadata to check inventory and render UI previews. It changes only its own test folders. QA output contains local paths, so keep the QA folder private. The network smoke test downloads the public vercel-labs/skills repository into temporary storage and exercises an isolated find-skills copy. The network test does not execute the downloaded skill. Exit code 0 means the test completed. Inspect QA/error.log only for a failed run.

The icon is included. To regenerate it run make-icon.ps1 in Windows PowerShell or PowerShell with WPF support. catalog.tsv is embedded, with category numbers followed by name|description lines. Source builds use .NET 10 with single-file compression and native library extraction.
Version 1.1 embeds catalog-market.json. Use --market-test in a fresh output directory to fetch the four public catalogs, validate every preview and exercise installation and restoration in a private QA folder. This test does not execute downloaded code. --qa additionally exercises the virtualized list and a simulated marketplace confirmation using isolated fixtures. Never distribute QA, Data or local profile files.

The two compressed resources are already included. No Python or external model is required to build or run the app. For optional catalog regeneration, put the upstream ZIP at checks/new.zip and its skills_index.json at checks/index.json. Use Argos en-zh 1.9 model files in checks/zh with CTranslate2 and SentencePiece. Run localize.py for refined.jsonl, use an empty checks/zhdata.jsonl as the initial translation fallback, then run build_snapshot.py. Review translations and upstream categories before release. See 使用说明.md for the source revision and attribution. --awesome-test checks cache recovery, two public skills in a separate fixture and selective updates. It may download the repository archive if individual files cannot be verified.
