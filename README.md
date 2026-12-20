# 句场 · SentenceGym

面向英语学习的 Windows 桌面工具：句子 / 词组练习、词卡、语法与发音内容，内置学习卡组。

## 技术栈

- .NET 9 WPF（C#），WebView2，System.Speech
- Python 内容管道（`pipeline/`）：抓英文文章 → AI 拆句与标注 → 生成卡组 JSON 导入应用

## 目录

- `Views/` `Services/` `Controls/` `Models*.cs` 等 — WPF 应用源码
- `Resources/` — 卡组、词汇、语法、发音等 JSON 数据
- `Assets/` — 图片等界面素材
- `pipeline/` — 自动化内容生成脚本（详见 `pipeline/README.md`）

## 构建

```powershell
dotnet build SentenceGym.csproj -c Release
```

## 打包

```powershell
.\Pack-Portable.ps1
```

## 说明

仓库不包含构建产物与原始大数据集（见 `.gitignore`）。