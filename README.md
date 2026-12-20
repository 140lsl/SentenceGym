# 句场 · SentenceGym

> 把看懂，练成说得出。

句场是一款面向英语学习者的 Windows 桌面工具：以「句子」为最小练习单位，通过逐词打字复原、词卡、语法拆解和每日新闻，把能看懂的内容练成说得出的句子。

## 功能特性

- **句子练习（课程库）**：整句逐词打字复原，拼错标红停留订正、答对进入词卡页；内置 50 组主题卡组（基础、场景、进阶、轻松入门等）。
- **三条练词路径**：入门轨道（100 课 × 10 词 = 1000 高频词，一课一解锁）、四级轨道（445 课 × 10 词 = 4451 词，全部开放可当字典）、高频词页。与句子练习共用同一 `PracticeView` 引擎，界面、快捷键、判错与订正规则完全一致。
- **语法与拆句**：句法成分标注（主谓宾 / 主系表）、语法规则与语法课、语块（chunks）练习。
- **发音与朗读**：发音课程、IPA 音标数据，配合 System.Speech 朗读。
- **每日新闻**：内置每日新闻全文（B1 阅读加餐），逐词色块展示「成分 · 词性」，点任意词弹出词卡（音标 / 词性 / 释义 / 句中角色），可一键保存到课程。
- **复习与统计**：错题本、错题练习、快速演练、复习队列，XP / 等级 / 今日进度（如「今日 0/10 句」）。
- **AI 助教与对话**：内置 AI 助教、对话练习页面（WebView2）。
- **导入导出与收件箱**：支持课程 / 数据导入导出；外部（定时任务）生成的卡组 JSON 写入 Inbox 后由应用自动导入。

## 技术栈

| 层 | 技术 |
|---|---|
| 桌面应用 | C# / .NET 9（`net9.0-windows`）+ WPF，WebView2，System.Speech |
| 内容管道 | Python 3（`pipeline/`）：抓文章 → AI 拆句与标注 → 生成卡组 JSON |
| 数据 | JSON 卡组 / 词表 / 语法库，位于 `Resources/` |

## 目录结构

```
SentenceGym/
├─ Views/            WPF 页面（Dashboard、Practice、Courses、Grammar、Vocab、NewsArticle、Stats…）
├─ Services/         业务服务（DataStore、CourseStore、VocabStore、SpeechService…）
├─ Controls/         自定义控件
├─ Models*.cs        数据模型
├─ Resources/        内置学习数据：decks / words / grammar / pronunciation / chunks.json
├─ Assets/           界面素材
├─ pipeline/         自动化内容管道（详见 pipeline/README.md）
├─ packaging/        便携版说明等打包物料
├─ Pack-Portable.ps1 一键打便携版 zip
└─ SmokeTest.ps1     冒烟测试
```

## 快速开始

环境要求：Windows 10 / 11，.NET 9 SDK。

```powershell
# 构建
dotnet build SentenceGym.csproj -c Release

# 运行
dotnet run --project SentenceGym.csproj

# 打包便携版（self-contained，产出 dist/SentenceGym-<版本>-win-x64-portable.zip）
.\Pack-Portable.ps1
```

## 数据目录

- 默认：`%LOCALAPPDATA%\SentenceGym\`
- 可用环境变量 `SENTENCEGYM_DATA_DIR` 覆盖
- 便携模式：程序目录存在 `portable.flag` 时，在同级 `data\` 下读写

## 内容管道

`pipeline/` 是配套的自动化内容生产线：定时抓取英文文章 → AI 拆句、翻译、标注音标 / 词性 / 成分 → 生成卡组 JSON 写入应用收件箱（Inbox）→ 应用轮询导入、归档。完整用法、卡组 JSON 格式与各轮语料扩写记录见 [`pipeline/README.md`](pipeline/README.md)。

## 数据来源与致谢

- 场景课补充句来自 [Tatoeba](https://tatoeba.org) 中英句对，许可证 CC-BY 2.0 FR（保留署名）
- 词表 / 音标 / 释义：ECDICT（四级考纲）、有道四级词书
- 其余来源与署名见 `pipeline/README.md` 与 `packaging/PORTABLE-README.txt`

## 仓库说明

本仓库不包含构建产物与原始大数据集（`bin/`、`obj/`、`dist/`、`pipeline/.venv/`、`pipeline/data/_src/`、`pipeline/data/ud/`、`pipeline/data/backups/` 等，见 `.gitignore`）。