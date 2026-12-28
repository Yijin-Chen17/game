<div align="center">

# 潮汐 1936 · 《第一封回电》

**确定性架空历史大战略 · 供应链调度 · 多年度耦合推演**

基于纯 C# 独立模拟内核（`Tide.Sim`）与 Godot 4.8 (.NET) 客户端构建。  
客户端、无头命令行仿真器与自动化测试套件共用同一套可回放、可审计的确定性核心代码。

![.NET 10](https://img.shields.io/badge/.NET-10.0.405-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Godot 4.8](https://img.shields.io/badge/Godot-4.8_Mono-478CBF?style=flat-square&logo=godotengine&logoColor=white)
![xUnit](https://img.shields.io/badge/xUnit-166%20passed-2ea44f?style=flat-square)
![Platform](https://img.shields.io/badge/Platform-macOS%20%7C%20Windows%20x64-0d262b?style=flat-square)
![Offline](https://img.shields.io/badge/Runtime-100%25%20Offline-d7b06b?style=flat-square)

[快速开始](#快速开始) · [核心特性](#核心特性) · [架构设计](#架构设计) · [上手指南](#第一次游玩) · [命令参考](#命令参考) · [工程导览](#工程导览) · [设计文档](#设计文档索引)

</div>

---

## 项目简介

1936 年元旦，现代工业体系与海空编队在未预期的异变中锚定吴淞口岸。玩家主持**国家协调委员会（神兽内阁六席）**，面对两重交织的历史命题：

1. **首季 90 天能源保供与春耕考核（微观调度循环）**：在合同、护航、预留、运力与电网优先级之间做出权衡，保证连续基础供油不断档，并在第 65 日前将 2,000 份春耕燃油准时运抵农区。
2. **1936–1949+ 十四年大战略与全球棋局（宏观耦合循环）**：在 19 国 30 区世界地图与东亚 15 区战略拓扑上推进多跳运输、外交披露、三军排班、180 日控制件国产替代、国家战略工程建设以及动态历史危机拍板，支持抵达 1949 年后无缝转入 **1950+ 无限沙盒**。

项目采用**严格分层架构**：全部规则结算、寻路、预测、回放、存读档校验与基准审计均位于零 Godot 依赖的 `Tide.Sim` 类库中，保证跨平台结果比特级一致。

### 界面预览

> 下图来自仓库内置的设计预览（`ui09/screens/`）。本地运行 `capture-*` 命令可在 `artifacts/` 生成最新 Godot 实机渲染图。

| 全球战略总览 | 调度工作台与方案对比 | 神兽内阁议事厅 |
| :---: | :---: | :---: |
| ![全球战略总览](ui09/screens/05-world.png) | ![调度工作台与方案对比](ui09/screens/02-dispatch.png) | ![神兽内阁议事厅](ui09/screens/03-cabinet.png) |

| 长三角战略地图 | 第一封回电急电弹窗 |
| :---: | :---: |
| ![长三角战略地图](ui09/screens/01-map.png) | ![第一封回电急电弹窗](ui09/screens/04-telegram.png) |

---

## 核心特性

### 1. 确定性物流经济与隔离预测（M0–M3）
- 四节点（海外油港 / 上海港 / 江淮工厂 / 内陆农区）与多线路共同载量、在途排队、卸货入库及分批等待模型。
- 稳定 `Revision` / `RequestId` 幂等命令回执与窗口校验，支持手动增发/撤回运单与临时封路。
- **隔离沙盒异步预测**：在调度工作台实时对比基线与草案（7 日 / 30 日 / 至期末），高亮首个差异日与《两列油车》时刻表，绝不污染正式战局状态。
- 原子写盘 `.tidesave.json`（SHA-256 完整性校验 + `.bak` 自动回滚备份 + MOD 内容指纹锁 + 任意历史决策节点分叉）。

### 2. 叙事演出、神兽内阁与多视角报刊（M4 & Lore）
- **1936.01.01 三幕序幕演播**（`PrologueView`）与 **1949 盛典式《时代终章史册》**（`GrandEpilogueModal`）。
- 六席神兽内阁（**麒麟 / 精卫 / 青鸟 / 白虎 / 应龙 / 白泽**）：晨会实时简报、五席正式审议投票与硬冲突阻断、「议事录与时代百科」动态圆桌辩论。
- 待批急电、事实锚定的**中外双视角新闻剪报**、可回溯大事记年表与第 90 日麒麟因果复盘。

### 3. 1936 全球政区图、多日作战与贸易联动
- 覆盖 **19 个势力、30 个可交互战略区**，支持政治 / 石油 / 外交 / 军事多图层切换与和平/战争情绪联动。
- 商贸协定、海空威慑、宣战冷却（2 日战备展开 / 5 日全局冷却）、多阶段夺控（燃油与工业品按日消耗，连续断供 3 日撤退）、战报弹窗与 15 日停战休战期。
- 独立沙盒**新手演练**（`TutorialOverlay`），可完整练习签约、宣战、进攻、增援、停战与三组合同对比，绝不改动正式存档。

### 4. 四大战略司局核心模拟（S6-A / B / C / D）
- **外交（S6-A）**：七大列强五维暴露矩阵（A 异常 / E 工业 / M 军力 / F 未来 / L 依赖）、国内四派柱状图、七阶联合对抗阶梯与主动公开排程。
- **军务（S6-B）**：七支现役现代编队（陆 3 · 空 2 · 海 2）、代差推演、七国 13 日多线档期甘特图与十日三战区轮换防线。
- **工民（S6-C）**：180 日控制件断供《第九十一件》、装备四维能力矩阵、后方维修周期、90 日百户城区民生账单、银行清算与农季榨油瓶颈。
- **档案与愿景（S6-D）**：六份未来历史档案动态有效性判定、跨区蝴蝶效应（H1/H2）、六维发展方向自由组合与完全自由沙盒模式。

### 5. 东亚十五区拓扑与十四年耦合主循环（S7-A / B / C）
- **12 陆区 + 3 海区 + 27 条廊道**，支持东海封锁后南洋油运经华南珠三角自动多跳绕行、7 大区域电网西电东送与四大港口泊位争用。
- **1936–1949+ 跨系统每日真实耦合总账**、多年国力演化折线图、多尺度时间推进（`+7d / +30d / +90d / +1y / 下个历史节点 / 1949 年底 / 1950+ 沙盒`）。
- **国家战略工程施工队列**（并行上限 2 项，竣工永久改变每日耦合账目）与 **动态历史危机 / 列强 AI 自主提案**交互拍板（如东海封锁联动战区指令）。

### 6. 声明式 JSON 扩展包（M5）
- 内置 `PackCompiler` / `PackCheck`，支持依赖拓扑排序、字段冲突检测、来源反查表与存档指纹隔离。
- 随仓库附带官方示例包 `content/mods/relief`（`example.relief`）：仅安装不改变原 6 条基准路线；启用「备用线分流」后，第 7 组参考路线可实现 0 缺油且 2,000 春耕达标。

### 7. 客户端体验、程序化音频与工程质量（S8）
- **统一层级与防遮挡交互**：常驻左上态势预警卡（`ObjectiveHudWidget`）、六司局顶部切换条（`BureauNavBar`）、全局 Toast（`ActionFeedbackHub`）、KPI 单日浮动差值与危机脉冲（`FeedbackOverlay`）、右键快捷菜单与全局快速检索（`Ctrl/Cmd+F` 或 `/`）。
- **多轨程序化 PCM 音频引擎**（`AudioManager`）：内置环境氛围、战争情绪切换与拟音音效，无头模式自动静音，设置持久化于 `user://settings.json`。
- **内置自动化 QA 门禁**：xUnit 单元测试（166 项）、6 条黄金路线逐日比对、Godot 14 项 `--smoke` 烟雾校验、`--audit-ui` 全界面真实鼠标命中检测、以及 GDD 10 P0/W1/W2/W3/A08 性能与确定性基准审计。

---

## 架构设计

```mermaid
flowchart LR
    subgraph Data["content/ (数据与资源)"]
        B["base/first_telegram.json"]
        S["scenarios/east_asia_1936.json<br/>scenarios/world_1936.json"]
        M["mods/relief/ (JSON 扩展包)"]
    end

    subgraph Core["src/Tide.Sim (纯 C# · 零 Godot 依赖)"]
        SIM["Campaign / Ledger / Transport<br/>Session / Commands / Forecast / Replay"]
        STRAT["Diplomacy / Military / IndustrySociety<br/>HistoryStrategy / TheaterMap / WorldMap"]
        GRAND["GrandCampaign / GrandDecisions<br/>Events / NarrativeLore / SituationDirector"]
        INFRA["Persistence / ContentPacks<br/>Benchmark / BalanceAudit"]
    end

    subgraph Hosts["宿主与验证层"]
        CLI["src/Tide.Headless<br/>(sim · packcheck · bench · balance)"]
        GODOT["game/ (Godot 4.8 Mono)<br/>30+ UI 视图 · 世界/长三角双画布 · AudioManager"]
        TEST["tests/Tide.Tests (166 xUnit)<br/>tools/Tide.TestRunner (进程内运行器)"]
    end

    Data --> Core
    Core --> CLI
    Core --> GODOT
    Core --> TEST
    CLI --> ART["artifacts/<br/>(账本 JSONL · 基准报告 · 截图 · 导出包)"]
    GODOT --> ART
```

### 关键设计约束
- **模拟与表现彻底解耦**：`Tide.Sim` 开启 `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`，不引用任何 Godot 类型，所有核心计算均可脱离图形环境复现与单测。
- **单一权威状态与确定性**：所有状态变更经由 `CommandEnvelope` 提交并生成幂等回执；跨平台通过 `BenchmarkEngine` 验证 A08 顺序无关性与逐日账本一致。
- **UI 层级一致性**：`Main.cs` 的场景树添加顺序与 `ZIndex` 严格对齐，保证 Godot 4 GUI 逆序命中检测与视觉层级 100% 一致。

---

## 快速开始

仓库在项目本地 `.tools/` 目录维护完全隔离的工具链（`.NET SDK 10.0.405` 与 `Godot 4.8-stable Mono`），**不修改系统 `PATH` 或全局 NuGet 配置**。首次安装与包还原需要联网，安装后可完全离线运行。

### macOS（Apple Silicon）

```bash
# 首次安装工具链（仅开发和测试可省略 --templates）
./scripts/install-mac.sh --templates

# 构建并运行完整测试门禁
./scripts/tide test

# 启动游戏客户端
./scripts/tide run
```

> 本地开发也可直接双击根目录的 `启动潮汐1936.command`。若存在本地导出包（`artifacts/` 不纳入 Git 管理），Mac 可直接打开 `artifacts/mac/Tide1936.app` 或解压 `artifacts/Tide1936-macOS.zip`（本地临时签名，未做发行公证）。

### Windows（x64 / PowerShell）

```powershell
# 首次安装本地 .NET 10.0.405 与 Godot 4.8-stable Mono win64 至 .tools\
powershell -ExecutionPolicy Bypass -File scripts/install-win.ps1

# 还原依赖（使用独立 NuGet 配置与锁文件，不污染 macOS 锁文件）
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 restore

# 构建并运行完整测试门禁（含进程内 xUnit 运行器 Tide.TestRunner）
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 test

# 启动游戏客户端
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 run
```

> 若使用交叉导出的 `artifacts/Tide1936-Windows-x64.zip`，请完整解压并保留同目录下的 `.pck` 与 `data` 文件夹后运行 `Tide1936.exe`。

---

## 第一次游玩

1. 启动后进入**主菜单**，可直接在预览世界图上点击国名查看势力；点击**「开始新战役」**配置初始方案、动态/沙盒模式与是否开启演练（演练独立运行，不改动正式战局）。
2. 进入战局后，点右侧**「处理来电」**（或按 `E`）回复上海港急电；按 `C` 打开调度台比较合同、护航与春耕方案，点**「至期末」**预览预测结果，再点**「确认执行草案」**。
3. 使用 `空格` 启停计时，或点右下**「下一封来电」**快进至下一关键节点（第 30 日签约、第 32 日护航启航、第 61 日春耕发车、第 65 日播种）。点击顶栏日期可直接跳转至关键节点并自动暂停。
4. 按 `R` 打开**商路与交涉**，选国家后比较工业互惠、石油易货、粮贸互换。选我方政区点**「本土建设开发」**可预览开工成本与竣工收益。两处都会提示第 30 日签约时可能缺少的工业品。按 `P` 调整国家政策。
5. 在**世界地图**点击外国领土或国名，进行海空威慑、宣战（2 日战备展开后进攻）或停战谈判。详见 [docs/世界地图战争与贸易规则.md](docs/世界地图战争与贸易规则.md)。
6. 占领后点**「调防增援」**或按 `G` 选择编队，核对两地守军变化再确认。红色战役条表示敌军反攻，点它可查看前线兵力和剩余天数。
7. 按 `Y` 预览续局和国家工程。选择**「结束首季并转入续局」**会结束首季调度并推进一天，也可等首季结算后再继续。
8. 按 `Tab` 在世界政区图与长三角调度图间切换，按 `F1` 打开**行动指南**获取实时局势建议与快捷导航。

### 六条基准黄金路线（90 日无头结算）

推荐先对比 `port-escort` 与 `grain-first`（两者期末港存均为 1,000 份，但后者抢道导致春耕延误一半），再试 `rail-escort`（仓内尚有预留油，却发生 2,000 份基础交通缺口）：

| 路线 ID | 方案名称 | 上海港油量节点（D31 / D60 / D61 / D90） | 燃油缺口 | 春耕完成 | 满意度 | 判定 |
| --- | --- | :---: | :---: | :---: | :---: | :---: |
| `port-escort` | 油港扩建 · 护航 | `6000 / 6000 / 4900 / 1000` | `0` | `2000` | `79.50` | 通过 |
| `port-stay` | 油港扩建 · 留港 | `6000 / 5000 / 3900 / 0` | `0` | `2000` | `81.50` | 通过 |
| `rail-escort` | 铁路改造 · 护航 | `6000 / 2000 / 1000 / 0` | `2000` | `2000` | `40.50` | 未达标 |
| `rail-stay` | 铁路改造 · 留港 | `6000 / 4000 / 2934 / 0` | `0` | `2000` | `81.50` | 通过 |
| `small` | 快速小单 · 留港 | `6000 / 5000 / 3900 / 0` | `0` | `2000` | `81.50` | 通过 |
| `grain-first` | 油港护航 · 加运粮食 | `6000 / 6000 / 5900 / 1000` | `0` | `1000` | `75.50` | 未达标 |

> 启用示例扩展包 `content/mods/relief` 并开启「备用线分流」后，`grain-first` 的第 7 组参考路线可达成 `6000 / 6000 / 5400 / 1000`、燃油缺口 `0`、春耕 `2000` 通过。

### 快捷键一览

| 快捷键 / 操作 | 功能说明 |
| --- | --- |
| `空格` | 切换运行 / 暂停 |
| `1` – `5` | 切换流速（每游戏日 `8 / 4 / 2 / 1 / 0.25` 秒，调速不自动解除暂停） |
| `.`（句号） | 单步推进 1 游戏日并停在当晚 |
| `WASD` / 方向键 / 滚轮 / 右键 | 平移地图 / 光标缩放 / 节点与线路右键快捷菜单 |
| `Ctrl/Cmd + F` 或 `/` | 打开全局快速检索（国家、地区、节点、线路、内阁与运单） |
| `Tab` | 切换 1936 全球世界政区图 / 长三角调度图 |
| `C` / `B` / `E` | 调度工作台 / 神兽内阁 / 来电与新闻收件箱 |
| `V` / `G` / `N` | 外交（七国公开规划） / 军务（编队与战区） / 工民（断供与民生） |
| `T` / `H` / `Y` | 东亚 15 区战区图 / 未来档案馆与愿景 / 1936–1949 大战略续局 |
| `L` / `M` / `F1` | 国家档案库（存读档与分支） / 扩展包管理器 / 行动指南 |
| `Esc` | 逐级关闭弹窗、检索、工作台，或唤出游戏内暂停主菜单 |

---

## 命令参考

将下方 `./scripts/tide` 替换为 `powershell -ExecutionPolicy Bypass -File scripts/tide.ps1` 即可在 Windows 执行同名任务：

| 类别 | 命令 | 说明 |
| --- | --- | --- |
| **构建与运行** | `./scripts/tide build` | 编译完整解决方案（`Tide1936.sln`） |
| | `./scripts/tide run` | 启动 Godot 客户端窗口 |
| | `./scripts/tide editor` | 以项目隔离 SDK 启动 Godot 编辑器 |
| | `./scripts/tide test` | 全量验证：编译 + xUnit + 6 局无头模拟 + Godot `--smoke` + `smoke.expected` 比对 |
| | `./scripts/tide smoke` | 单独运行 Godot 无头全链路冒烟测试（14 项 `*_SMOKE_OK`） |
| **无头模拟** | `./scripts/tide sim --out artifacts/ledger` | 运行全部预设并导出逐日 JSONL 账本 |
| | `./scripts/tide sim --plan rail-escort --days 61 --out artifacts/partial` | 运行指定方案与天数 |
| | `./scripts/tide sim --plan port-escort --days 60 --save artifacts/d60.tidesave.json` | 模拟至第 60 日并保存权威存档 |
| | `./scripts/tide sim --load artifacts/d60.tidesave.json --days 90 --compare artifacts/ledger/port-escort.jsonl` | 读档续跑并与基准账本逐日比对 |
| **MOD 校验** | `./scripts/tide packcheck --mods content/mods/relief --trace example.relief:reserve_train` | 校验扩展包依赖/冲突并反查条目来源 |
| | `./scripts/tide sim --mods content/mods/relief --plan grain-first --allow-relief` | 带扩展包运行第 7 组参考路线 |
| **性能与平衡** | `./scripts/tide bench --out artifacts/perf-report.md` | Release 模式运行 P0/W1/W2/W3/A08 基准与确定性校验 |
| | `./scripts/tide balance --out artifacts/balance-report.md` | 运行 12 条 1936–1949/1954 长局路线平衡审计 |
| **UI 审计与截图** | `./scripts/tide audit-ui` | 全界面 57 个状态真实鼠标命中检测（遮挡 / 零尺寸 / 重叠） |
| | `./scripts/tide capture-<name>` | 渲染指定界面 PNG 至 `artifacts/`（如 `capture-trade`、`capture-build-preview`、`capture-policy`、`capture-worldmap`、`capture-deployment`、`capture-diplomacy`、`capture-grand`、`capture-grand-crisis`、`capture-playtest`、`capture-mainmenu` 等） |
| **导出与打包** | `./scripts/tide export` | 导出 macOS `.app` 与 Windows x64 `.exe`（需导出模板） |
| | `./scripts/package-mac.sh` | macOS 签名校验、复测并生成分发压缩包 |

> 注：Windows 端额外提供 `capture-prologue`、`capture-cabinet-lore`、`capture-grand-epilogue` 截图任务；更新世界地图国家轮廓时，可运行 `python scripts/build-world.py`（仅重建底图数据时依赖 `Shapely`，游戏本身完全离线运行）。

---

## 工程导览

```text
.
├── Tide1936.sln                    # 完整开发解决方案（核心 / 命令行 / Godot / 测试）
├── content/
│   ├── base/first_telegram.json    # 首季四节点基础剧本
│   ├── scenarios/
│   │   ├── east_asia_1936.json     # 东亚 15 区拓扑、7 大区域电网、四大港口数据
│   │   ├── world_1936.json         # 全球 19 国 30 区疆界与邻接数据
│   │   └── relief.jpg              # 世界地形阴影底图
│   ├── mods/relief/                # 官方示例声明式扩展包 (example.relief)
│   ├── fonts/ & licenses/          # Noto Sans SC 字体、OFL 及引擎许可
│   └── NOTICE.txt                  # 资源与来源声明
├── src/
│   ├── Tide.Sim/                   # 纯 C# 确定性模拟内核（23 个模块，零 Godot 依赖）
│   └── Tide.Headless/              # 命令行仿真、PackCheck、Bench 与 Balance 入口
├── game/
│   ├── project.godot               # Godot 4.8 项目配置
│   ├── Main.cs                     # 场景装配、层级调度、时钟、快捷键与冒烟/UI审计
│   └── UI/                         # 31 个视图与控件（双地图画布、六司局、内阁、音频、菜单、演练等）
├── tests/
│   ├── Tide.Tests/                 # 23 个测试类，共 166 项 xUnit 测试
│   └── smoke.expected              # 六条黄金路线冒烟回归基准
├── tools/Tide.TestRunner/          # 进程内 xUnit 运行器（适配受限沙盒环境）
├── scripts/                        # 跨平台安装、构建、测试、打包与底图生成脚本
├── docs/                           # GDD 01–10 全套设计文档与世界地图规则
└── ui09/                           # UI 设计预览资产与静态截图
```

### 核心模块速查（`src/Tide.Sim/`）

| 模块 | 职责 |
| --- | --- |
| `Scenario.cs` · `Campaign.cs` · `Ledger.cs` · `Transport.cs` | 剧本校验、日结主循环、仓储账本、共同载量队列、在途卸货与社会反馈 |
| `Commands.cs` · `Session.cs` · `Forecast.cs` · `Replay.cs` | 幂等命令回执、自动节点快照与分支、隔离沙盒预测、确定性回放差异定位 |
| `Events.cs` · `NarrativeLore.cs` · `SituationDirector.cs` | 90 日叙事急电链、新闻剪报、三幕序幕与终章史册、实时态势与待办预警 |
| `Diplomacy.cs` · `Military.cs` · `IndustrySociety.cs` · `HistoryStrategy.cs` | 第 06 阶段核心：七国五维暴露、一对多排班战区、180 日断供与百户民生、蝴蝶效应与愿景沙盒 |
| `TheaterMap.cs` · `GrandCampaign.cs` · `GrandDecisions.cs` · `WorldMap.cs` | 第 07 阶段核心：东亚 15 区多跳寻路、1936–1949+ 耦合总账与战略工程、动态危机与 AI 提案、全球 19 国 30 区外交战争引擎 |
| `Persistence.cs` · `ContentPacks.cs` · `Benchmark.cs` · `BalanceAudit.cs` | 原子存档与 SHA-256 校验、JSON 扩展包编译校验、性能与 A08 确定性压测、14 年路线平衡审计 |

---

## 质量与验证状态

本地验证结果（基于 `6684cea` 的商路与地区建设更新）

- **编译**：`Tide.Sim`、`Tide.Headless`、`Tide.Tests`、`Tide1936` 全部 **0 警告 / 0 错误**
- **单元测试（xUnit）**：**166 / 166 通过**
- **无头基准路线**：6 / 6 黄金路线精确匹配 [tests/smoke.expected](tests/smoke.expected)
- **Godot 烟雾测试（`--smoke`）**：14 / 14 阶段标记全部通过（`M2–M5`、`S6-A/B/C/D`、`S7-A/B/C`、`S8`、`WORLD_MENU`）
- **UI 命中审计（`--audit-ui`）**：57 个界面状态、**1,086 次按钮检查**达成 `blocked=0, tiny=0, overlaps=0`

---

## 设计文档索引

完整设计体系见 [docs/README.md](docs/README.md)，包含游戏设计大纲、开发路线、世界地图战争与贸易规则，以及覆盖核心系统、军事、外交、科技工业、情报谍报、国内治理、历史演化、战略目标、UI 交互与技术架构的 10 份专题 GDD。

---

## 许可与数据来源

- **世界地图底图**：由 Natural Earth [110m 国家轮廓](https://www.naturalearthdata.com/downloads/110m-cultural-vectors/110m-admin-0-countries/) 与 [50m 地形阴影](https://www.naturalearthdata.com/downloads/50m-raster-data/50m-shaded-relief/) 离线生成（采用现代海岸线与剧本分区，不代表 1936 年精确国界）。
- **字体与第三方许可**：[资源来源说明](content/NOTICE.txt) · [Noto Sans SC (SIL OFL)](content/fonts/OFL.txt) · [Godot Engine 许可](content/licenses/Godot-LICENSE.txt)。
