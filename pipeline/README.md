# 句场 · 自动化内容管道

每天定时抓取英文文章 → AI 分析成练习卡组 → 自动进句场课程库。

## 架构（关键设计）

```
定时任务(我)
  ├─ fetch_article.py 抓文章（RSS/直链）→ 原始文章存档 pipeline/archive/
  ├─ AI 分析：拆句 + 翻译 + 音标/词性/成分标注
  └─ 写卡组 JSON → DataDir/Inbox/*.json
                        ↓ 应用每 30 秒轮询
句场 MainWindow → DataStore.ImportInbox() → CustomDecks → 课程库可见
                        ↓
                  处理过的文件移入 Inbox/archive/
```

**为什么用收件箱而不是直接写 state.json？**
state.json 只有应用一个写入者。定时任务若直接改它，应用内存里的旧数据会在下次保存时覆盖掉新卡组。收件箱模式让应用自己决定何时导入、如何存档，彻底无竞态。

## 数据目录

- 默认：`%LOCALAPPDATA%\SentenceGym\`（可用环境变量 `SENTENCEGYM_DATA_DIR` 覆盖）
- 收件箱：`<DataDir>\Inbox\` —— 定时任务把卡组 JSON 丢这里
- 归档：`<DataDir>\Inbox\archive\` —— 应用导入后自动移入
- 原文存档：`<DataDir>\pipeline\archive\`
- 去重记录：`<DataDir>\pipeline\seen.json`

## fetch_article.py 用法

```bash
# 列出各源最新文章（不抓正文）
python pipeline/fetch_article.py --list --count 3

# 抓指定源最新未读文章（正文优先原页，失败回退 RSS 摘要）
python pipeline/fetch_article.py --source npr-science

# 抓指定文章直链（用于微信公众号等）
python pipeline/fetch_article.py --url "https://mp.weixin.qq.com/s/xxxx"
```

可用源：
- 新闻短文：`npr-science` / `npr-health` / `npr-education` / `npr-technology` / `npr-world`
- 英语学习短文：`english-culture`（实测可达，正文约 5000 字符，很适合拆句）
- 每日一句：`affirmation`（JSON API，返回单句励志语，拆成 1-3 句精标）

> 网络受限实测：BBC / VOA / BreakingNewsEnglish / 沪江英语在本机均不可达，勿再加入。
> 微信公众号：无可用读取连接器；用户给文章直链时用 `--url` 抓取。

## 内置卡组再生成

内置 50 组卡组（**15,080 句、103,923 张词卡**）从人类可读数据生成：

```bash
# 编辑 pipeline/data/decks_source.json（英文|中文|Hint）后重新生成
python pipeline/gen_decks.py            # 输出到 Resources/decks/*.json
python pipeline/gen_decks.py --validate # 校验并查看音标/释义覆盖率

# 第一轮手写扩写：把 pipeline/data/expansions/*.json 追加进 decks_source.json
python pipeline/merge_expansions.py

# 第二轮开源语料匹配：用 Tatoeba 选句重建场景课补充段
python pipeline/match_tatoeba.py        # 从语料库重新选句，输出 data/oss_expansions/*.json
python pipeline/merge_oss.py            # 场景课 = 原始 10 句 + 开源 50 句，考试课保持不变

# 第三轮进阶扩句：Tatoeba 12 门（3600 句）+ 词书例句 3 门（900 句）
python pipeline/add_extra_sentences.py  # 5–15 词，陈述/问答分课，按词频和句长排序
python pipeline/add_wordbook_sentences.py # learn_extras + band4 例句，翻译更稳

# 第四轮轻松入门：3 门 × 300 句 = 900 句，每天 8 句的低负担短句
python pipeline/add_easy_sentences.py
```

### 1054 个基础词循环（基础加练 · 词汇 01–04）

`pipeline/add_word_cycle.py` 直接读 `Resources/words/band1–3.json` 的现成例句，生成四门词汇循环课：

| 卡组 | 级别 | 词/句 | 来源 |
|---|---|---|---|
| `basics-words-01` | A1 | 224 | band1 最高频词 |
| `basics-words-02` | A1 | 340 | band2 前半 |
| `basics-words-03` | A1 | 340 | band2 后半 |
| `basics-words-04` | A2 | 150 | band3 表达/动作词 |

排序规则：**实义词优先、语法词靠后；同一组内按例句词数从短到长**，避免“the / a”这类目标词先出现。生成后运行 `python pipeline/add_word_cycle.py && python pipeline/gen_decks.py` 即可。

```bash
python pipeline/add_word_cycle.py      # 合并 4 门词汇循环课
python pipeline/gen_decks.py           # 生成 Resources/decks/*.json
```

练习时 `BuildDeckSession` 按课内顺序取新句（每次 8 句），优先复习到期句；不再随机抽新句，保证“由简入难”的连续体验。

### 轻松入门 · 每天 8 句（easy-01–03）

在 1054 个基础词的循环之外，再给“刚开始、怕负担”的入口加三条极短句微习惯课：

| 卡组 | 级别 | 句数 | 词数 | 节奏 |
|---|---|---|---|---|
| `easy-01` | A0 | 300 | 2–3 词 | 每天 8 句，约 38 天 |
| `easy-02` | A0 | 300 | 4 词 | 每天 8 句，约 38 天 |
| `easy-03` | A1 | 300 | 5–6 词 | 每天 8 句，约 38 天 |

共 900 句、约 113 天。选句只取核心高频词平均排名 ≤ 500 的 Tatoeba 英中句对；2 词句单独走自然度白名单，3 词以上拒绝从句片段、残句、完成时和“情态动词 + 光杆及物动词”结尾；`CLEAN_BAD` / `BAD_PHRASES` 再挡掉不友好、别扭或不适龄的内容。`easy-01` 的前 80 句来自 `pipeline/data/easy01_head.json` 的人工精修场景句（问候、道谢、吃饭、出门、需要帮忙），生成时固定排在最前，不从语料池重排。`DataStore.BuildDeckSession` 每节固定取 8 句新句，所以 300 句约对应 38 天。

### 30 天新手线（虚拟课）

`DataStore.BuildEasyPath` 在应用启动时拼出一条虚拟课 `easy-path`，不改源数据、不重复句子：

- 前 100 句：`easy-01` 的人工精修 head + 短句（2–3 词）
- 中间 100 句：`easy-02` 的前 100 句（4 词）
- 最后 100 句：`easy-03` 的 50 句 5 词 + 50 句 6 词

虚拟课和 `easy-01/02/03` 的记忆键按规范化英文文本统一（`DataStore.CanonicalSentenceId`），同一句在虚拟课和原课共用一个记忆键，所以进度、复习和词句联动都共享；课程库把 `easy-path` 排在最前。每日目标默认 8 句，`BuildDeckSession` 仍然最多 2 句到期复习 + 6 句新句，整节不超过 8 句。

卡组进度另记一本 `DeckSeen`（deckId → 在这门课里实际练过的句键）：句子记忆全库共享，但“这门课学了多少”只看本课曝光，避免走完 `easy-path` 后把 `easy-01/02/03` 算成整门学完，也避免 `GetRecommendedDeck` 提前跳课。旧 state 首次升级时按句子原归属卡组和最后练过的那门补一次曝光。

### 内置每日新闻 · 多篇全文（B1 阅读加餐）

应用内新增了一个不依赖 Python 的新闻入口，新闻不写进 `decks_source.json`、也不占系统课程名额；它每天独立抓取、在课程库顶部展示：

- 源：`NASA` / `ScienceDaily` / `NPR Science` 三个公开 RSS；每源最多 2 篇，每天最多 6 篇。
- 流程：启动后后台拉取 → 按站点正文容器（NASA `entry-content`、ScienceDaily `story_text`、NPR `storytext`）提取全文 → 去导航、图片说明、页脚和广告 → 按句拆分并过滤 → 每篇保留完整正文，不再压成 8 句摘要。
- 缓存：`%LocalAppData%\SentenceGym\news\news-YYYYMMDD.json`；当天已缓存就直接用，断网回退最近一份，首次离线使用内置样例。
- 呈现：课程库顶部单独一栏「每日新闻 · 多篇全文」，每张卡显示来源、日期、标题、摘要和句数，提供「全文阅读」「保存到课程」；「更新今日新闻」会替换未保存的当天文章。
- 全文阅读页：默认是一屏「逐词色块」——每个词一个柔和色块，上方标「成分·词性」，块内是英文词，下方给中文；每句末尾再给出句型胶囊（如 `主谓补`）和一句结构说明。右上角「隐藏成分」一关就是纯原文；点任意词块会在右下角浮出单词卡（音标 / 词性 / 释义 / 句中角色 / 来源）。正文不再另设右栏，避免默认窗口被裁切。
- 全文练习：不再按每日 8 句截断，从第一篇读到末篇。
- 保存边界：点「保存到课程」后文章进入 `Data.CustomDecks`，**刷新今日新闻不会删除**；不保存则只留在当天缓存，下次刷新自动换掉。
- 翻译边界：内置新闻只提供英文原句和单词释义，**不做假翻译**；需要中文译文时仍走 `fetch_article.py` 导入自定义文章，或后续接翻译服务。
- 定位：B1 阅读加餐，**不进入 30 天新手线**；30 天线仍是每天约 8 句。

### 开源语料与署名（CC-BY 2.0 FR）

场景课补充句来自 **Tatoeba**（https://tatoeba.org ）的中英句对，许可证 **CC-BY 2.0 FR**，
可商用，条件是保留署名。具体句子的 `cmn_id / eng_id` 记录在
`pipeline/data/oss_sources.json`，对应关系随选句生成一起更新。应用设置页「内容来源」和
`packaging/PORTABLE-README.txt` 都带同一份署名，发布包不能删掉这段。

流程：`pipeline/data/_src/tatoeba/` 下三个官方导出（cmn 句表、eng 句表、cmn-eng 链接表）
→ `tatoeba_eng_cmn.jsonl`（78127 组去重句对）→ `match_tatoeba.py` 按主题锚点 + 实用短语
+ 质量门槛（无人名、无生词、6–11 词、拒感叹句/敏感词）打分选句 → `merge_oss.py` 并入。

考试课（专升本 / 四六级 / 考研）不参与开源匹配：口语语料里符合倒装、强调句、not only 等
句型的句子极少且提示易错配，因此保留人工编写的 60 句句型训练句。

补充词典分两层：

| 文件 | 内容 |
|---|---|
| `pipeline/data/lexicon_full.json` / `details_full.json` | 最早 190 句用到的词（音标 / 词性释义） |
| `pipeline/data/lexicon_expand.json` | 由 `build_lexicon_expand.py` 生成：ECDICT 四级考纲 3805 词 + 内置高频词表 band1–3 + `lexicon_manual.json` 人工补齐的 174 个常用词（音标/词性/释义） |

> `gen_decks.py` 另外把 `Resources/words/band4.json` 当作四级词兜底，保证 band1–3 例句里的支持词也有音标/释义。

```bash
python pipeline/build_lexicon_expand.py   # 重建 lexicon_expand.json
```

`gen_decks.py` 查词顺序：内置词典 → 补充词典 → 屈折变形回退（`IRREGULAR` 表 + 去 s/ed/ing 规则）。查不到就留空，不硬猜。
当前 15,080 句 **103,923 / 103,923 张词卡全部有音标与释义**。

**扩写规则（重要）**：新句建议追加到数组末尾，保持课内“由短到长”的节奏。句子记忆键已改为按规范化英文文本生成（`DataStore.CanonicalSentenceId`），不再依赖 `{卡组id}-{序号}`，所以插入中间不会错位已有进度；但同一句英文在全库共用一个记忆键，重复句不会在复习队列里出现两次。

## 卡组 JSON 格式（写进 Inbox 的文件）

应用按 `SentenceItem` 结构反序列化。字段：

```json
{
  "Id": "article-20261117-a1b2c3",
  "Title": "每日文章 · 旅行与流感",
  "Subtitle": "自动抓取分析 · 2026-11-17 · NPR",
  "Level": "B1",
  "AccentKey": "violet",
  "IsCustom": true,
  "Sentences": [
    {
      "Id": "s-0001",
      "English": "More people are getting the flu than usual this fall.",
      "Chinese": "今年秋天得流感的人比往常多。",
      "Hint": "more...than usual 是比较结构，表示比平常更……",
      "Words": [
        {
          "Text": "More",
          "Phonetic": "/mɔːr/",
          "PartOfSpeech": "限定词",
          "Meaning": "更多的",
          "Grammar": "much 的比较级，修饰可数/不可数名词"
        }
      ]
    }
  ]
}
```

### 字段要求（务必遵守）

- `Id`：卡组用 `article-YYYYMMDD-随机6位`；句子 Id 可写 `s-0001` 递增，应用导入后会在启动时按规范化英文文本重算统一句键，实际存储不依赖这个序号。
- `Title`：建议 `每日文章 · <中文主题>`，应用按标题去重，同标题不会重复导入。
- `AccentKey`：固定 `violet`（紫色，区分内置卡组）。
- `Sentences`：一篇文章拆 **5-10 句**，每句 6-16 词为宜；太短没练头，太长难记。
- `Words`：**必须逐词覆盖英文句子的每个词**，顺序一致。这是答案页词卡高亮的数据源。
  - `Phonetic`：国际音标，用 `/.../` 包裹。拿不准可留空，应用会用内置词典补。
  - `PartOfSpeech`：中文词性，如 `名词` / `动词` / `形容词` / `介词` / `连词`。
  - `Meaning`：中文释义，结合句中含义，不要只给词典第一义。
  - `Grammar`：句中的语法点/成分说明（如"主语" "谓语" "现在进行时"），没有可留空。
- `Hint`：整句的语法/搭配提示，帮学习者理解结构。

### 拆句与翻译规范

1. **优先选完整、能独立的句子**，跳过图片说明、订阅广告、记者署名。
2. 中文翻译要自然口语化，不要逐字硬翻。
3. 专业名词（如 Voyager 1、CDC）保留原文或加简短注释。
4. 句子之间尽量有语义连贯，读起来像一小段对话/叙述。
5. 全部内容面向中文母语学习者，解释用中文。

## 每天定时任务的完整步骤

1. 运行 `python pipeline/fetch_article.py --source <轮换源>`，解析 JSON 拿到 `title` / `text` / `url` / `archived_to`。
2. 若 `text` 少于 80 字符，换一个源重试一次；仍太短则跳过当天。
3. 按上述规范把 `text` 拆成 5-10 句，逐词标注，生成卡组 JSON。
4. 写入 `<DataDir>\Inbox\<日期>-<主题>.json`（UTF-8）。
5. 同时在 `<DataDir>\pipeline\daily\` 留一份人类可读的 Markdown 存档。
6. 轮换源顺序：science → health → education → technology → world → 回到 science。

## 课程（两条轨道）

侧边栏「课程」里有两条互相独立的轨道，和「课程库」（整句卡组）都不是一回事：

| | 入门轨道 | 四级轨道 | 课程库 |
|---|---|---|---|
| 练什么 | 高频单词，词卡练习 | 四级全量单词，词卡练习 | 整句，逐词打字复原 |
| 规模 | 100 课 × 10 词 = 1000 词 | 445 课 × 10 词 = 4451 词（尾课少量词并入上一课） | 按主题自行挑 |
| 怎么排 | 按频率从高到低 | 按词频从高到低（含考纲补充词） | — |
| 怎么进 | 一课一解锁 | **全部开放**，当字典用 | 任意进入 |

三条练词路径（入门轨道、四级轨道、高频词页）和句子练习**共用同一个 `PracticeView` 引擎**，
界面、快捷键、判错与订正规则完全一致，只是把「一句」换成「一词」：
看中文释义拼出单词 → 拼错标红停留订正 → 答案页词卡 → 掌握/生词/重答/下一题。

数据层在 `Services/CourseStore.cs`，用 `CourseTrack` 区分：

- 词源：
  - `Starter` → `VocabStore.CourseWords`（可出题词按梯队顺序取前 1000）
  - `Cet4` → `VocabStore.Cet4Words`（四级全量按 `Cet4Rank` 排序）
  **这个顺序就是课号的定义**，改词表会重排课次，但同一版本软件在任意电脑上课程一致。
- 切分：每 10 词一课；末课不足 10 词也能正常显示。
- 完成：本课 10 词**全部达到已掌握**。课程里一次拼对即过掌握线（`RecordAnswer(markMastered: true)`，
  Level 取 `max(level, 3)`，复习排到 4 天后），因为课程是精学；
  词表页的随机训练仍按普通升级节奏。
- 解锁：入门轨道第 1 课默认开，后续课在上一课完成、或本课已有掌握词时开
  （后一条保证零散练过的词不挡门）；四级轨道**全程开放**，避免 446 课锁成一条长队。
- **进度不另建账本**：直接读 `DataStore.Data.Words` 的记忆状态。
  两条轨道、高频词页、覆盖率四处共用同一口径，不会出现数字打架。

界面：`Views/CourseView.xaml(.cs)` 是课程地图，顶部两个按钮切轨道；
入门显示 100 课网格，四级按每 100 课一段分页（5 段）。
点课走 `MainWindow.StartLessonLearn(lesson, track)` → 未学过的课先进 `LearnView`，学完再进 `PracticeView`。
`MainWindow.CourseTrack` 记住当前轨道，练习页答完或退出时据此回到正确的轨道。

## 四级词表（Resources/words/band4.json）

4451 词，是**两个源取并集**，因为单靠任何一个都不全：

| 源 | 词数 | 提供 | 缺什么 |
|---|---|---|---|
| ECDICT `tag=cet4` | 3805 | 考纲口径、音标、释义、词频 | 没有例句 |
| 有道四级词书 `CET4_2` | 3739 | 更口语的释义、**例句与翻译** | 漏掉高中基础词（state / media / budget） |

合并规则：词集取并集（宁可多不可漏）；音标/释义/例句优先用有道的，有道没有的用 ECDICT 兜底；
排序按 ECDICT 的当代语料库词频（`be`=1、`state`=76、`vapour`=4442）。

重建流程（换电脑也能复原）：

```bash
# 1) 下载有道四级词书（2.5MB）到 _src，只需一次
#    https://github.com/kajweb/dict  → book/1521164635506_CET4_2.zip
# 2) 下载 ECDICT 的 ecdict.csv（66MB）到 _src，只需一次
#    https://github.com/skywind3000/ECDICT → ecdict.csv
python pipeline/build_cet4_ecdict.py     # 抽出 3805 考纲词 + 2.6 万词频表 → cet4_ecdict.json
python pipeline/gen_cet4.py              # 合并两源 → Resources/words/band4.json
```

`pipeline/data/cet4_ecdict.json`（890KB）是入库的中间产物，日常重建只需要它 + `_src/cet4.zip`，
不必再下 66MB 的 ecdict.csv。

**去重规则**（`VocabStore.Deduplicate`）：同一个词只保留最先出现的那一档，
四级表里那些本来就收在高频档的词不会重复收录，只把 `Cet4Rank` 回填到原词条上。
记忆键是 `w{Band}:{word}`，重复收录会让同一个词有两个键、进度被劈成两半。

## 词表缺口核查（1000 词到底够不够）

用 ECDICT 的当代语料库词频做过一次对照（面向「高频 1000 词」这个锚点）：

| 口径 | 结果 |
|---|---|
| 语料库词频前 1000 词 | 高频三档命中 **606 / 987**（lemma 归并后）≈ **61%** |
| 缺口 381 个 | 语法词/代词/数词 59 个（his / them / two 这类，本就会用，只是没单列词条）+ **真实词 322 个** |
| 缺口性质 | 生活口语词几乎不缺（restaurant / apologize / hug 都在）；缺的是**新闻与书面高频实词**：state / system / program / policy / court / crime / disease / budget / election / organization… |
| 四级表补上多少 | 322 里的 **249 个（77%）** |
| 补齐后 | 4096 / 4451 覆盖四级考纲，其余是考纲外的口语补充词 |

结论：**1000 词对「日常对话」够用，对「看懂新闻」不够**——缺的正是那批书面高频词。
这也是加四级轨道的真正理由，不是「多背几个词」，而是把新闻里反复出现的骨架词补上。

仍未进表的少数词（science / side / set / single）属于中考/高考词，不在四级考纲标签里；
需要时可另开一条「高考基础词」轨道，不要混进四级序号。

## 学习模块（先学后测）

练词的完整链路是 **学 → 练 → 复**，三段各有归属，不要混在一起：

| 阶段 | 入口 | 做什么 | 记什么 |
|---|---|---|---|
| 学 | `Views/LearnView.xaml(.cs)` | 整课 10 张词卡：音标、大字、词性、中文、例句、构词 | `WordMemory.IntroducedAt` |
| 练 | `PracticeView` 词题模式 | 看中文拼拼写，拼错停留订正 | `Level` / `DueDate` |
| 复 | 「间隔复习」页的单词区块 | 到期词直接检验，不再讲解 | `DueDate` 按等级推后 |

**为什么要先学**：直接考陌生词只能靠猜，那是测不是学。所以点课时先判断
`VocabStore.IsIntroducedAll(words)`——整课都学过就直接测，否则先进学习页。

学习页只负责「见过一面」，**不判对错、不打分**：

- 认识 / 不认识都会往前翻，区别只在「不认识」额外调 `MarkNew` 让复习优先出现
- 学到第 10 张出现「开始测试」，也可以随时「跳过学习，直接测试」
- 键盘：`← →` 翻页，空格发音，`Enter` 认识并下一个，`Esc` 退出
- 卡片上的「听写这句」把该词例句做成单句练习，答完回到原来那张卡（`PracticeView.ReturnToLearn`）

### 间隔排期

单词和句子**共用同一张间隔表**（`{ 1, 2, 4, 7, 15, 30 }` 天），但各记各的到期日：

| 动作 | Level | 下次复习 |
|---|---|---|
| 一次拼对 | +1（上限 5） | 按新等级：1 / 2 / 4 / 7 / 30 天后 |
| 课程精学（`markMastered`） | 至少 3（刚过掌握线） | 4 天后 |
| 拼错 | −1 | **今天**（回炉，不按等级往后排） |
| 点「掌握」 | 5 | 30 天后 |
| 点「生词」 | 0 | 今天 |

课程精学取 `max(level, 3)` 而不是直接拉满 5 是有意的：3 是课程完成线，
同时把复习排到 4 天后——比一次拼对就排到 30 天合理得多，也保留了后续升级空间。

### 构词拆解（Resources/words/morphology.json）

`Services/Morphology.cs` 给词卡提供「前缀 + 词根 + 后缀」提示，规则**刻意保守**：

1. 先试整词后缀（`really = real + -ly`），再试前缀
2. 前缀后剩余部分必须对上**明确词根**（`re + port`）、或词表里的**真实单词**、或「词表词 + 后缀」
3. 词干至少 4 个字母，拦掉 `water = wat + er`、`busy = bus + y` 这种硬凑
4. 多义词**不给中文释义**——`recall` 的 `call` 是「叫」不是「打电话」，挑错义项比不写更误导
5. `Blocked` 黑名单收掉规则拦不住的（`number = numb + er`、`flower = flow + er`）

宁可空着也不瞎拆：错词源比没有词源更坏。当前 1000 课内词有 74 个能拆（7.4%），
比例低是语言事实——最高频的 1000 词绝大多数是 get / make / take 这类不可再拆的基础词。

## 高频词表（Resources/words/）

「高频词」页签的数据源，与句子卡组分开维护。三个文件按频率梯队分档，程序自动合并：

| 文件 | 梯队 | 含义 |
|---|---|---|
| `band1.json` | 第 1–300 位 | 骨架词：功能词、万能动词、代词介词 |
| `band2.json` | 第 301–1000 位 | 生活词：日常话题的名词动词形容词 |
| `band3.json` | 第 1001–3000 位 | 表达词：态度、原因、分歧、考证阅读主力 |
| `band4.json` | 四级全量 | 四级轨道专用（4451 词），不参与高频词三档 |
| `pairs.json` | — | 易混词辨析组，每组一道手写辨析题 |

`band4.json` 额外带一个 `r` 字段（四级序号 1..4451），课程按它切课。
高频词页的档位列表会跳过 `band >= 4`，所以四级只出现在课程页的第二条轨道里。

词条字段（`CoreWord`）：

```json
{ "w": "watch", "i": "/wɑːtʃ/", "p": "v.", "z": "观看（动态的东西）",
  "e": "I watch movies at night.", "ez": "我晚上看电影。" }
```

出题规则（`Services/VocabStore.cs`）：把 `e` 里首次出现的该词（原形或其屈折形态）挖成 `____`，
保留中文翻译当语义提示；题目带 `answer` 但**界面不再给选项**，要自己按首字母提示打出来。
写新词条有两条硬要求：

1. **例句必须含该词的原形或规则变形**（`works` / `happened` / `studying` 都认，
   靠 `Inflections()` 规则生成 + `Irregular` 表补不规则动词）。例句完全不含该词才会出不了题。
2. **例句至少 4 个词**，否则没有语境，挖空会变成猜谜。

答案取句中的实际形态（`Prices ____ again` 答案是 `increased` 而不是 `increase`）。
满足不了的词条会被自动排除，不计入该档的掌握总数——所以补词时优先补语境完整的例句。

辨析组字段（`ConfusableGroup`）：`title` 只写差异不写定义，`tip` 一句话讲清分界，
`items[].pat` 给搭配结构，`quiz` 是手写题（`stem` 用 `___` 占位，`answer` 必填；
`options` 字段保留兼容，现在作答不显示选项）。

### 作答方式：词卡练习（复用句子练习引擎）

高频词与入门课程都把每个词做成「一句」交给 `PracticeView`（`Models.Words.cs` 的
`WordPracticeItem` → `SentenceItem` 适配）。所以词题和句子题**同一套交互**：

| 环节 | 行为 |
|---|---|
| 题干 | 中文释义，大字显示；「普通」档按词一格，「简单」档按字母格带首字母提示 |
| 作答 | 自己拼出单词（Enter 提交），Ctrl+' 发音、Ctrl+; 看答案，快捷键与句子练习一致 |
| 拼错 | 整词标红、停在本页，改完重新提交，不翻页、不记一次答对 |
| 拼对 | 进入答案页词卡：**短语式标签 + 音标 + 大字单词 + 彩色词性下划线 + 中文释义**，点词可查详细词卡 |
| 掌握/生词 | Ctrl+M 掌握（等级拉满、课程同步解锁）、Alt+N 生词（等级归零、下次优先），Ctrl+; 重答 |
| 计分 | **只有一次拼对**才加掌握等级和经验；订正成功算见过但不算掌握，连击不恢复 |

**记账分流**（`PracticeView.RecordResult`）：句子题记 `DataStore.Data.Memory`，
词题记 `DataStore.Data.Words`（词账）。课程里一次拼对即 `markMastered: true`（Level 至少 3），
词表随机训练按普通升级节奏。两条账互不串，课程/高频词页/覆盖率只看词账。

练词入口现在统一先过学习页（见上一节「学习模块」）：
`StartLessonLearn` / `StartVocabLearn` 会先判断这批词是否都学过，没学过先进 `LearnView`，
学完再进 `PracticeView`；「易混辨析」没有单张词卡可讲，直接进测试。

词性缩写经 `VocabStore.PosLabel()` 转中文后决定是否上色（`n.`→名词、`v.`→动词、
`adj.`→形容词……），与句子答案页的 `PosColor()` 同一套配色。

覆盖率口径：`VocabStore` 内置 Nation 的口语语料锚点（1000 词族≈85%、2000≈90%、3000≈95%），
按**已掌握词数**线性插值，是估算值。当前词表 1055 条（唯一 1054）、可出题约 1045 条，全部学完约 85%。

### 为什么锚在 1000 词族（中英对照）

目标不是刷词汇量，而是“像普通人一样生活、聊天、看懂新闻”。Nation 的口语语料显示 1000 词族已覆盖约 85%，
再往上冲 3000/8000 是读学术文献和拿文学学位的量级，对日常对话收益骤减。

中文不能直接拿“词”对标英语“词族”：中文的“字”才是意义单位，能搭积木组新词；
英语的 `electricity / computer / television / telephone` 是四个独立词条，中文认得“电”一个字就够。

| 覆盖率 | 英语（词族） | 中文（常用字） |
|---|---|---|
| 80% | 约 300 | 595 字 |
| 85% | **1000（本项目锚点）** | 约 700 字 |
| 90% | 2000 | 964 字 |
| 99% | 7000+ | 2394 字 |

中文数据来源：教育部《中国语言生活状况报告》10.07 亿字语料统计；《现代汉语常用字表》3500 字覆盖 99.48%。
按“词”算，中文最常用的约 2000 词覆盖约 80%，但新词可由已认识的字推导；英语没有这个机制。
所以本工具把 1000 词族 / 85% 设为终点线，不追求 3000、8000。

### 查词 · 关系图（找单词和词组）

高频词页顶部「查词 · 关系图」进入。左侧是全部 1054 个唯一词的索引，输入英文片段或中文释义即时筛选，
圆点显示未学 / 在学 / 已掌握；右侧是放射状关系图；下方是选中词的音标、词性、释义与例句。

图里有两类关系，右上角可分别开关：

| 关系 | 颜色 | 来源 |
|---|---|---|
| 易混词组 | 橙 | `pairs.json` 的辨析组，组内词两两相连，如 say / tell / speak / talk |
| 例句同现 | 紫 | 两个词出现在同一条例句中就连边，粗细代表同现次数 |

词表本身是 1055 个单词、没有独立短语条目，所以「词组」在这里体现为**易混词组**这一层关系。
例句同现会先用 `WordForms.Lemmas()` 把 `said / making` 之类还原成原形再连边，并过滤 the / a / and 等停用词，
避免每个词都连到功能词上。点任意节点即切到该词，「练这个词」会跳到词卡练习页单独练这一个词。

数据层在 `Services/VocabGraph.cs`，惰性构建一次，索引与关系查询只读，不写 state.json。

维护脚本：

| 脚本 | 用途 |
|---|---|
| `apply_patch.py` | 把 `tmp/patch_band*.json` 里的重写例句回填到词表 |
| `merge_new.py` | 把 `tmp/new_*.json` 的新词合并进来，自动去重 + 质量校验 |

`merge_new.py` 里的 `ADVANCED` 集合决定新词归第 2 档还是第 3 档，
`forms()` 必须与 `VocabStore.TryBlank` 的形态生成保持一致，改了一边要同步另一边。

## 句子成分分析（Resources/grammar/）

「成分分析」页签的规则与词典，完全离线。管线五段：分词 → 词典匹配 → 词性消歧 → 槽位切分 → 结构匹配。

### 文件

| 文件 | 位置 | 说明 |
|---|---|---|
| `rules.json` | 程序目录 | 内置规则集：功能词表 + 词性标注规则 + 句型模式 |
| `user_rules.json` | `%LOCALAPPDATA%\SentenceGym\Grammar\` | 用户规则，同 id 覆盖内置，其余追加 |
| `user_lexicon*.json` | 同上 | 用户补充词典，优先于核心词表 |

界面上的「导入词典 / 规则」按文件里是否含 `patterns` 自动分流，存到用户目录，立刻重载。

### 词性标签

`N` 名词 / `V` 动词 / `ADJ` 形容词 / `ADV` 副词 / `DET` 限定词 / `ART` 冠词 / `PRON` 代词 /
`PREP` 介词 / `CONJ` 连词 / `MODAL` 情态动词 / `AUX` 助动词 / `BE` 系动词 / `TO` 不定式标记 /
`NUM` 数词 / `QW` 疑问词

一个词写多个词性就会进入歧义队列：先按词典顺序给先验分，再由 `tagging` 规则加分决定，同分则标「词性歧义」。

### 槽位与句型

分析器把句子切成槽位序列，再和 `patterns` 里的 `seq` 比对（完全匹配 / 前缀匹配 / 忽略状语匹配）：

| 槽位 | 含义 |
|---|---|
| `SUBJ` | 主语 |
| `V` / `COP` | 谓语 / 系动词 |
| `OBJ` / `OBJ2` | 宾语 / 直接宾语（仅授予类动词后成立） |
| `PRED` | 表语 |
| `COMP` | 宾语补足语（仅 make / keep 这类动词后成立） |
| `ADV` | 状语 |
| `AUX` | 提到主语前的助动词（疑问倒装） |
| `FRAG` | 片段（找不到谓语） |

补句型就是往 `patterns` 里加一条：

```json
{ "id": "p-sv", "name": "主谓", "seq": ["SUBJ", "V"],
  "structure": "主谓", "note": "不及物动词作谓语。",
  "roles": { "SUBJ": "主语", "V": "谓语" } }
```

### 两条硬约束

1. **双宾与宾补有动词白名单**（`DativeVerbs` / `ComplementVerbs`）。不加白名单的话，`bought a car last month` 会被误判成双宾。
2. **未收录词一律标「词典未收录」**，词性只按后缀推断，绝不假装匹配成功。界面会把它们列进「待补充的部分」，可一键导出词典模板。

`WordForms`（屈折形态）由出题模块和句法分析共用，改规则时两边会同时生效。

### 分句处理（新闻体 / 日常对话）

引擎不再把整句当成一个槽位序列，而是先切分句再逐句分析：

| 分句类型 | 触发 | 例子 |
|---|---|---|
| 主句 | 默认 | `I stayed at home` |
| 并列分句 | and / but / or / so / yet，且前后都能独立成句 | `I went there and it was crowded` |
| 宾语从句 | that 前是动词 | `I think that he is right` |
| 定语从句 | who / which / whose 前有名词 | `the man who called you` |
| 状语从句 | because / if / when / after… | `because it was raining` |
| 口语碎片 | 整句没有谓语 | `Me too.` / `What about you?` |

关系从句嵌在主句中间时（`The man [who called you] is my brother`），
从句覆盖的 token 会被记进 `ClauseSpan.Skip`，主句收集 token 时跳过它们，
所以主句仍然是完整的 `The man is my brother`（主系表），不会被切碎。

并列连词只有前后都含谓语时才切，避免把 `bread and butter`、
`a teacher and a good friend` 这类名词并列误切成两个分句。

两条词性硬约束（优先级高于词典投票）：
1. 冠词/形容词后的词一律按名词——词表里 `book / meeting / measures` 只收了动词义，
   靠投票救不回来，必须按英语语法直接覆盖。
2. be + 过去分词且无表语 → 被动谓语（`The report was published` 是主谓，不是主系表）。

---

## 拆句数据（句块拆解页）

`pipeline/chunk_all.py` 用**一条规则**跑全部 50 门课，产出 `pipeline/data/chunks.json`：

- 简单句切「主语 · 谓语 · 宾语/补语 · 方式 · 地点 · 时间」
- 疑问句统一「助动词 · 主语 · 谓语 · 其余」
- 从句、并列、多句粘连统一标 `complex`，在应用里按整句练，不强行切
- 骨架名由实际出现的角色序列自动归纳，积木按全库出现次数排序

再跑 `python pipeline/gen_chunks_resource.py` 转成 `Resources/chunks.json`（PascalCase，随构建复制到输出目录）。

应用侧对应：

| 文件 | 作用 |
|---|---|
| `Models.Chunks.cs` | ChunkSentence / ChunkPart / ChunkBlock / ChunkSkeleton |
| `Services/ChunkStore.cs` | 唯一数据入口，三个玩法共用 |
| `Views/ChunkView.xaml(.cs)` | 拆句默写 / 积木仓库 / 换块造句 |
| 导航 `09 句子工作台 · 句块拆解` | `MainWindow.NavigateTo("chunks")` |

当前数据：7633 句，可切块 5219 句，整句练 2414 句，骨架 70 类，积木 420 块。
改动切块规则后，依次跑 `chunk_all.py` → `gen_chunks_resource.py`，重新构建即可全量更新。

---

## 应用侧新增：拼图画布 / 日夜主题 / 声音

- **拼单词画布**：`Views/ChunkView.xaml(.cs)` 的「① 拆句练习」把线性色块换成了大画布，拼的单位从“意群块”改成**单词**：整句逐词撒在画布上、可拖动，点「检测顺序」按“先上后下、同排从左到右”判定，红框标出位置不对的词；词底下仍标着它属于哪个意群。复合句不拆，直接按整句练。
- **日夜主题**：`Services/ThemeService.cs` 管理两套色板（日间纸感 / 夜间墨面）。`App.xaml` 里所有语义色改成 `DynamicResource`，切换时整界面即时换色，不用重启；设置页「外观」里切换。
- **朗读缓存**：`Services/SpeechService.cs` 用 SAPI 合成 WAV 存到 `%LocalAppData%\SentenceGym\tts`，用 `SoundPlayer` 播放。启动预热前 3 课 24 句，每进一题再预热当前句 + 后 3 句，点发音不再现合成。
- **点击音效**：`Services/ClickSound.cs` 首次生成 45ms 的「嗒」声，`App.OnStartup` 用 `ButtonBase.Click` 类处理器全局挂上；设置页「外观」里有开关。

## 应用侧新增：自由练习台（外接素材）

`Views/WordLabView.xaml(.cs)`，工作台「自由练习」模式：

- **素材**：多行文本框直接粘 B 站评论 / 网页句子 / 自己写的句子；也可填网址「打开网页」或「抓正文」（静态页有效，B 站评论区是动态加载，抓不到就复制评论粘贴）。
- **拼单词**：把素材里的英文拆成单词，随机撒在画布上，拖动排序后点「检测顺序」，按阅读顺序逐词判定；也可以不拖，直接点词库里打乱的词、按顺序点进「你的句子」，点「检测点选」判定。
- **直接打英文**：下方输入框边打边比，对上的词标绿加粗，第一个错词给出提示（“第 5 个词对不上，应该是「environment.」”）。
- 素材没有英文时，在「参考英文」里补一句，两个玩法都按这句判。\n- 一段素材里有多句时，自动挑最长、最像完整句子的那条英文作目标，避免把整段评论拼成一坨。

## 深度解析：依存句法 sidecar（任意句）

「09 成分分析」新增「深度解析（依存句法）」，不再只靠词典和规则：任意输入一句英文，本地 spaCy 解析，逐词给出依存关系和中文成分。

- 引擎：`pipeline/parser_service.py` + `pipeline/.venv`（spaCy 3.8 + `en_core_web_sm`，约 209 MB）。
- 启动：应用 `Services/ParserService.cs` 自动向上查找 `pipeline/`，拉起 `.venv\Scripts\python.exe -X utf8 parser_service.py`，stdout 首行 `{"ready":true}` 后按行收发 JSON；单句约 4–10 ms，结果按句子缓存。
- 请求 `{"text":"...","id":1}`；响应 `{"ok":true,"tokens":[...],"clauses":[...],"structure":"主谓宾","ms":5.2}`。词条包含 `dep`（UD 标签）、`head`（中心词下标）、`role`（中文成分）。
- 映射：`nsubj→主语`、`dobj→宾语`、`dative→间接宾语`、`amod→定语`、`advmod/obl→状语`、`attr/acomp→表语`、`xcomp→补语`；`advcl/ccomp/relcl/csubj` 分别归到状语/宾语/定语/主语从句；使役动词后的 `ccomp` 和 `nsubj` 改判为宾语补足语和宾语。
- 局限：`en_core_web_sm` 依存准确率约九成，并列、省略、短语动词（如 `look forward to`）会标错；界面明确写“机器解析”，并可点「分析成分」对照规则结论。
- 发布时要连同 `.venv`（或 PyInstaller 打包的 sidecar）一起带；当前开发态直接用仓库内的 venv。

## 规则后处理（模型之外的第二层）

`parser_service.py` 在 spaCy 解析结果上再走一遍规则，专门修模型常错的几类：

- **短语动词 / 多词介词 / 组合连词**：`look forward to`、`give up`、`because of`、`in front of`、`as far as`、`even though` 等按词元序列圈成一个 `phrase`，中间的小词不再被标成状语；`look forward to` 后面的动名词改判「宾语（动名词）」。
- **并列传播**：`conj` 继承中心词成分，`oranges`、`turned` 这类并列项不再只剩「并列成分」。
- **关系从句**：`relcl` 里关系代词和另一个主语并存时，把 `that/which/whom` 改判宾语；`whose` 判定语；`why/where/when` 作引导词。
- **介词 vs 引导词**：`until midnight`、`before lunch` 里带 `pobj` 的 `mark` 改判介词。
- **整句特征**：祈使句（省略主语 you）、疑问句倒装、there be、It is ... that 强调句、形式主语 it、被动语态，写进 `notes` 并覆盖结构名。
- **不确定标记**：同一谓语挂多个主语时，把相关词标 `uncertain`，界面显示「待确认」。

评测脚本 `eval/eval_parser.py`：100 个针对上述现象的硬案例，同一批句子分别跑裸模型和加规则版本。

```
.venv\Scripts\python.exe -X utf8 eval\eval_parser.py
```

2026-11-19 结果：裸模型 35/100，加规则 100/100。注意这 100 句是按规则覆盖范围挑的硬案例，不代表任意开放文本 100%；真实长句仍会错，界面保留「机器解析 + 待确认」提示。

## 人工纠错闭环（2026-11-19）

- 成分分析页的词卡可以点击，弹出角色菜单（主语 / 谓语 / 宾语 / 表语 / 各类从句 / 功能词等），选中后立即改判。
- 纠错按句子保存到 `%LOCALAPPDATA%\SentenceGym\corrections.json`：`SHA1(句子)` 作键，记录词下标、原词、机器原判和人工改判；重启后同一句会自动套用。
- 词卡上出现「已校正」标记，结果卡显示「已校正 N 处」，结构名按改后的角色重算；菜单里的「恢复机器判断」可撤掉该词的人工改判。
- 这份数据目前只用于当前显示，还没有接回评测或微调；后续可导出做规则回归集。


## 句子工作台（2026-11-19 合并）

原来的「09 成分分析 / 10 句块拆解 / 11 自由练习」三页合并为一个导航入口「09 句子工作台」，页面顶部固定一条模式切换条：

- **成分分析**：规则分析 + 深度依存解析 + 点词纠错。
- **句块拆解**：课程句拆块默写；外部句子会自动转成单词级拼图，不要求入库。
- **自由练习**：粘贴素材 / 抓网页 / 点选组句 / 边打边比。
- 三个模式共享当前句：切换时自动带过去；顶部「朗读当前句」对三种模式都有效。
- 旧入口 `SG_SHOT=chunks / chunkslib / chunksbuild / lab` 仍保留，方便调试与直达子页。

## 公开评测材料（2026-11-19 下载）

- `pipeline/data/ud/UD_English-EWT-master/`：UD English EWT，16,622 句，CC BY-SA 4.0，train/dev/test 已就位。
- `pipeline/data/ud/UD_English-ESL-master/`：UD English ESL / Treebank of Learner English，5,124 句，CC BY-SA 4.0，含原始句与改错句。
- 来源、许可和使用约束见 `pipeline/data/ud/README.md`；这两套只做解析器评测，不混入课程句库。
- 现有课程句库仍以 Tatoeba（CC BY 2.0 FR）和 OPUS 为主；扩句优先从这两个来源补，不拿树库句子冒充课程内容。
