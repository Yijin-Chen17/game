# 潮汐 1936 · 《第一封回电》

当前已完成 **M0–M5 原型**、**第 06 阶段正式切片（S6-A/B/C/D）**、**第 07 阶段东亚大战略扩展（S7-A/B/C）** 与 **第 08 阶段性能压测、多路线平衡调优与试玩打磨**。涵盖东亚十五区（12 陆区 + 3 海区）战略拓扑与多跳寻路、西电东送 7 大区域电网、四大港口泊位争用、1936–1949+ 多年度跨系统每日耦合主循环、6 组条件触发历史危机与七国 AI 自主商贸/限贸提案、GDD 10 全套 P0/W1/W2/W3/A08 性能与确定性基准、12 条十四年路线平衡审计、以及 F1 行动指南。命令行、Godot 与测试项目共用同一套纯 C# 模拟代码。

## 直接试玩

在已完成本次构建的 Mac 上，打开 [Tide1936.app](artifacts/mac/Tide1936.app)。开发时也可以双击 [启动潮汐1936.command](启动潮汐1936.command)，它会先编译当前源码。导出包只保存在本机的 artifacts 目录，不加入源码管理。

- [Mac 压缩包](artifacts/Tide1936-macOS.zip) 为本地临时签名，未做发行公证。已在 Apple Silicon 上实际启动并跑完六局，未在 Intel Mac 上实测。
- [Windows x64 压缩包](artifacts/Tide1936-Windows-x64.zip) 需要完整解压，保留 .pck 和 data 目录，运行 Tide1936.exe。已在 macOS 交叉导出，尚未在 Windows 主机上运行。
### 第一次玩

1. 在[主菜单](artifacts/prototype-mainmenu.png)直接点世界地图上的国名预览势力。选「开始新战役」进入[全球全景](artifacts/prototype-opening.png)。可以在开局前关闭演练，或随时按 Esc 重练。演练从独立初始状态开始，不写入正式战局。
2. 点右侧金色「处理来电」回复上海港。按 C 比较燃油合同、护航与春耕运输，用「至期末」预览缺油和播种结果。改了方案后点「确认执行草案」。默认方案可直接运行。
3. 用空格启停或按「下一封来电」快进。第 30 日签约，第 32 日船队启航，第 61 日发春耕油车，第 65 日播种。点日期可选择按预案跳过来电直达季末。
4. 在[世界地图](artifacts/prototype-worldmap.png)选外国领土或国名。商贸协定改善好感，在续局中增加工业品出口需求。首季进口燃油用调度台，定向披露用七国交涉，防线排班用军务。宣战后推进 2 日，选临海或陆地接壤地区，点「进攻」核对前线兵力和军需。出击每天从库存扣油和工业品，连续断供 3 日撤退。停战可保留占领区或撤军换取好感。详见[世界地图战争与贸易规则](docs/世界地图战争与贸易规则.md)。
5. 点左侧「世界」返回全景，按 Tab 切换长三角图，按 F1 查看[行动指南](artifacts/prototype-playtest.png)。[演练](artifacts/prototype-tutorial.png)最后一步可比较三组合同的 90 日结果。

世界地图按剧本保留 19 个势力、30 个可交互战略区。灰色陆地只作地理背景。底图由 Natural Earth [国家轮廓](https://www.naturalearthdata.com/downloads/110m-cultural-vectors/110m-admin-0-countries/)和[地形阴影](https://www.naturalearthdata.com/downloads/50m-raster-data/50m-shaded-relief/)生成，采用现代海岸线与剧本分区，不代表 1936 年精确国界。[重建脚本](scripts/build-world.py)只在更新轮廓时需要 Shapely，游戏离线运行。

### 其他界面

- [S7-C 1936–1949 多年度危机与七国 AI 自主提案](artifacts/prototype-grand-crisis.png) 展示 1937 东亚安全照会交互拍板卡片、白虎实时建议、三路战略选择与东海封锁联动。
- [S7-B 十四年大战略续局与多年国力曲线](artifacts/prototype-grand.png) 展示 1936–1949 跨系统每日真实耦合总账、14 年国力演化折线图、动态世界编年史与 1950+ 无限沙盒入口。
- [S7-A 东亚十五区战略地图与多跳寻路](artifacts/prototype-theater.png) 展示 12 陆区 + 3 海区 + 27 廊道、东海封锁后南洋油运经华南珠三角自动绕行、7 大区域电网西电东送与四大港口泊位争用。
- [S6-D 未来档案馆与自由战略愿景](artifacts/prototype-vision.png) 展示 6 份未来历史档案动态有效性判定、跨区蝴蝶效应（H1/H2）、六大发展方向自由组合与完全自由沙盒模式。
- [S6-C 全球供应链断供与民生治理总控台](artifacts/prototype-governance.png) 展示 180 日控制件断供《第九十一件》、装备四维能力矩阵、后方维修周期、90 日百户城区采购账单、银行清算与农季榨油瓶颈。
- [S6-B 现代军事一对多编队与多战区推演](artifacts/prototype-military.png) 展示七支现役现代编队、七国 13 日多线档期甘特图、十日三战区 25 敌编队防线与白虎简报。
- [S6-A 七国反应与主动公开规划器](artifacts/prototype-diplomacy.png) 展示七大列强五维暴露（A/E/M/F/L）、国内四派柱状图、七阶联合对抗进度条与青鸟公开推演。
- [M5 扩展包管理器与备用燃油专线](artifacts/prototype-mods.png) 展示声明式 JSON MOD 启用、实时 `PackCheck` 依赖/冲突校验与来源反查表、地图北侧备用线弧线与右侧扩展线路档案。
- [M4 五席正式审议](artifacts/prototype-council.png) 展示麒麟主持审议、精卫/青鸟/白虎/应龙/白泽五席逐一投票表决、硬冲突阻断与一键颁布。
- [M4 急电与本季新闻剪报](artifacts/prototype-inbox.png) 展示待批急电横幅、局内动态报纸剪报与可回溯大事记收件箱。
- [M4 第一封回电急电弹窗](artifacts/prototype-telegram.png) 展示 1936 年元旦客轮入港急电、青鸟实时外交建议与先预览后发送的交互（不预提交状态）。
- [M4 第 90 日麒麟复盘](artifacts/prototype-epilogue.png) 展示动态新闻头条、因果追溯、点击即查的 90 日账本年表与白泽一键回溯开新分支。
- [M3 线路拾取与车次时刻表](artifacts/prototype-m3.png) 展示点击主干铁路 SA 打开「线路档案」与《两列油车》时刻表（双向载量条 + 发车/到站晚/次晨可用与晚到一天标红）。
- [M2 指令与推演截图](artifacts/prototype-m2.png) 展示第 60 日晚在调度工作台对比「加运 1,000 份粮」草案（双柱对比 + 地图预警高亮）。
- [神兽内阁截图](artifacts/prototype-cabinet.png) 展示六位神兽（麒麟、精卫、青鸟、白虎、应龙、白泽）实时会报与档案纸简报。
- [档案与分支截图](artifacts/prototype-saves.png) 展示国家档案库、自动决策回溯节点与崩溃安全存档列表。
- [东亚海陆图总览](artifacts/prototype.png) 展示新版可缩放/平移战略地图、图例滤镜、铜制节点徽章与实时在途流向。
- 本版使用 [GDD 09 的插画](ui09/Art-Prompts.md) 作示意地图与侧栏图。四个点位和航线用于规则验证，不是正式地理数据。

| 操作 | 用途 |
| --- | --- |
| 左侧「世界」 | 从长三角或其他面板返回世界全景并重置缩放 |
| 点上海港、江淮工厂、内陆农区或海外油港 | 查看本地库存、预留、待收批次或合同到货日 |
| 空格、运行、暂停 | 切换计时。运行中也可点地图 |
| 数字 1–5 | 每游戏日 8、4、2、1 或 0.25 秒，调速不自动解除暂停 |
| 句号或 +1 日 | 结算一天，停在当晚；点击顶栏日期可跳转至指定关键节点并自动暂停 |
| WASD / 方向键 / 滚轮 / 右键 | 平移地图、围绕光标缩放、打开节点或线路右键快捷菜单 |
| 点击铁路或海路线 | 直接拾取线路，右侧切换为「线路档案」，可查载量并临时封闭或恢复通行 |
| Ctrl/Cmd + F 或 `/` 或「检索」 | 快速定位国家、地区、节点、线路、神兽内阁与待发运单（输入时不穿透快捷键） |
| C / B / E / V / G / N / T / H / Y / L / M / Tab / F1 | 分别切换「调度」「内阁」「来电」「外交」「军务」「工民」「东亚15区」「档案馆与愿景」「1936–1949大战略」「档案」「扩展」「1936 全球世界政区图」「行动指南」 |
| Esc | 逐级关闭教程、检索、弹窗、工作台或打开游戏内暂停主菜单 |
| 到期末 | 执行剩余计划，显示连续保供和春耕是否同时达标 |
| 重开 | 用当前方案重新开始（未保存的进度不自动覆写手动存档） |

推荐先比较「油港扩建 · 护航」与「油港护航 · 加运粮食」。两局上海港期末都剩 1,000 份燃油，第二局的最后一批到站时已经错过播种。再试「铁路改造 · 护航」，3 月 1 日上海仓里仍有油，基础交通却已因预留而短缺。

## 项目本地开发环境

本机已装好 Godot 4.8 stable .NET、.NET SDK 10.0.405、xUnit 与两个平台的导出依赖。开发工具位于 .tools/，脚本仅在子进程内设置 HOME、PATH、DOTNET_ROOT 和依赖缓存。未改系统 PATH 或全局 NuGet 源。启动 Godot 编辑器请用下列 editor 命令以确保找到本项目 SDK。导入和编辑器使用英文区域设置，避免这台 Mac 在默认区域设置下遇到的编辑器启动问题。游戏界面为中文。

从新的 Apple Silicon Mac 检出完整仓库时，先运行下面的安装命令。首次安装与还原需要联网。安装器检查 Microsoft SDK 的 SHA-512 和 Godot 下载包的 SHA-256。只开发和测试时可以省略 --templates。下载来源见 [Microsoft SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) 和 [Godot 4.8](https://godotengine.org/download/archive/4.8-stable/)。

```bash
./scripts/install-mac.sh --templates
./scripts/tide test
```

已安装的环境从项目根目录直接使用以下命令。

```bash
./scripts/tide run
./scripts/tide editor
./scripts/tide build
./scripts/tide test
./scripts/tide sim --plan rail-escort --days 61 --out artifacts/partial
./scripts/tide sim --out artifacts/ledger
./scripts/tide sim --plan port-escort --days 60 --save artifacts/d60.tidesave.json
./scripts/tide sim --load artifacts/d60.tidesave.json --days 90 --compare artifacts/ledger/port-escort.jsonl
./scripts/tide packcheck --mods content/mods/relief --trace example.relief:reserve_train
./scripts/tide sim --mods content/mods/relief --plan grain-first --allow-relief
./scripts/tide capture
./scripts/tide capture-mainmenu
./scripts/tide capture-opening
./scripts/tide capture-worldmap
./scripts/tide capture-tutorial
./scripts/tide capture-m2
./scripts/tide capture-mods
./scripts/tide capture-diplomacy
./scripts/tide capture-military
./scripts/tide capture-governance
./scripts/tide capture-vision
./scripts/tide capture-theater
./scripts/tide capture-grand
./scripts/tide bench --out artifacts/perf-report.md
./scripts/tide balance --out artifacts/balance-report.md
./scripts/tide capture-playtest
./scripts/tide capture-grand-crisis
./scripts/tide export
./scripts/package-mac.sh
```

### Windows 本地运行与验证

项目现已提供隔离的 Windows 工具链与 PowerShell 任务脚本（自动安装 `.NET SDK 10.0.405` 与 `Godot 4.8-stable Mono win64` 至项目 `.tools/` 目录，不改动系统 PATH）：

```powershell
powershell -ExecutionPolicy Bypass -File scripts/install-win.ps1
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 restore
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 test
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 bench
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 balance
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 run
```

> **近期重大体验与系统演进**：已新增 1936.01.01 三幕序幕演播（`PrologueView`）、左上常驻态势与可点击预警卡（`ObjectiveHudWidget` / `SituationDirector`）、统一六司局顶部导航栏（`BureauNavBar`）、全局 Toast 与 KPI 浮动增量反馈（`FeedbackOverlay`）、纯 C# 程序化航海钟/电报房音效（`SoundManager` + 顶栏静音按钮）、内阁「议事录与时代百科」第三页签（`NarrativeLore`）、中外双视角报刊剪报、1936–1949 **12 组跨时代分支事件与列强 AI 提案**、**四大国家战略工程**主动投建系统、高频只读评估单槽缓存、以及 1949 盛典式《时代终章史册》（`GrandEpilogueModal`）。

test 先编译整个解决方案，再执行 xUnit、六局命令行模拟、Godot 无窗口启动与六局终值比对。测试运行器使用本机回环通信。capture 从实际渲染窗口生成 PNG。export 需要匹配版本的 .NET 导出模板。package-mac.sh 在当前 Mac 对独立应用做签名校验和测试，再将两个输出目录和许可文件分别打包。修改源码后应重新 export 再打包。

## 工程导览

| 位置 | 用途 |
| --- | --- |
| [docs/README.md](docs/README.md) | 全部设计文档索引（游戏设计大纲、开发路线及 GDD 01–10） |
| [Tide1936.sln](Tide1936.sln) | 开发用完整解决方案，含核心、命令行、Godot、测试 |
| [game/project.godot](game/project.godot) · [Main.cs](game/Main.cs) | Godot 项目、绘制、时钟、点击和客户端集成测试。game 下另有供编辑器使用的解决方案 |
| [Scenario.cs](src/Tide.Sim/Scenario.cs) | 读入和校验剧本、验证四节点和合同、按期分摊整数预算 |
| [Campaign.cs](src/Tide.Sim/Campaign.cs) | 日期、合同、一次性扣费、生产、电力、当地消费、社会反馈和总账 |
| [Ledger.cs](src/Tide.Sim/Ledger.cs) · [Transport.cs](src/Tide.Sim/Transport.cs) | 仓储、共同载量、运输队列、在途与卸货、分批等待、手动增发/撤回与日末报告 |
| [Commands.cs](src/Tide.Sim/Commands.cs) · [Session.cs](src/Tide.Sim/Session.cs) | 稳定 Revision / RequestId、幂等命令回执、窗口校验、自动决策节点快照与世界线分支 |
| [Forecast.cs](src/Tide.Sim/Forecast.cs) · [Replay.cs](src/Tide.Sim/Replay.cs) · [Events.cs](src/Tide.Sim/Events.cs) | 隔离沙盒异步预测与车次排程、确定性回放差异定位、90 日叙事事件链、大事记年表与麒麟复盘引擎 |
| [TheaterMap.cs](src/Tide.Sim/TheaterMap.cs) · [GrandCampaign.cs](src/Tide.Sim/GrandCampaign.cs) · [GrandDecisions.cs](src/Tide.Sim/GrandDecisions.cs) | 第 07 阶段大战略核心：东亚 15 区多跳最早到达寻路/西电东送电网/港口争用、1936–1949+ 跨系统每日耦合主循环、6 组动态多年度危机与七国 AI 自主提案 |
| [Diplomacy.cs](src/Tide.Sim/Diplomacy.cs) · [Military.cs](src/Tide.Sim/Military.cs) · [IndustrySociety.cs](src/Tide.Sim/IndustrySociety.cs) · [HistoryStrategy.cs](src/Tide.Sim/HistoryStrategy.cs) | 第 06 阶段核心模拟：七国五维暴露与联署、一对多三军排班与十日战区、180 日断供与百户民生/银行/农季、跨区蝴蝶效应、未来档案馆与六维愿景/沙盒 |
| [Persistence.cs](src/Tide.Sim/Persistence.cs) · [ContentPacks.cs](src/Tide.Sim/ContentPacks.cs) | 原子写盘、SHA-256 完整性校验、`.bak` 备份恢复、MOD 内容指纹锁、声明式 JSON 扩展包编译、拓扑排序与字段冲突校验 |
| [Program.cs](src/Tide.Headless/Program.cs) | 不依赖 Godot 的命令行入口。支持 `packcheck` 子命令及 --content、--mods、--allow-relief、--plan、--days、--out、--orders、--load、--save、--compare、--forecast |
| [first_telegram.json](content/base/first_telegram.json) · [east_asia_1936.json](content/scenarios/east_asia_1936.json) · [relief MOD](content/mods/relief/manifest.json) | 首季四节点基础剧本、东亚十五区 P1 战略拓扑数据，以及官方示例扩展包 `example.relief` |
| [WorldMap.cs](src/Tide.Sim/WorldMap.cs) · [world_1936.json](content/scenarios/world_1936.json) | 1936 全球 19 国 30 区疆界地图数据、陆海可达性判定与外交/宣战/海空夺控/停战规则引擎 |
| [Benchmark.cs](src/Tide.Sim/Benchmark.cs) · [BalanceAudit.cs](src/Tide.Sim/BalanceAudit.cs) | 第 08 阶段性能与平衡套件：GDD 10 P0/W1/W2/W3/A08 压测与确定性校验、12 条 1936–1949/1954 长局平衡审计与报告生成 |
| [tests/Tide.Tests/](tests/Tide.Tests/) · [smoke.expected](tests/smoke.expected) | **115 项 xUnit 测试**（M1–M5 55 + S6 24 + S7 10 + S8 5 + 世界地图攻防 21）与 Godot 全链路冒烟校验 |
| [测试日志](artifacts/verification.log) · [每日账本示例](artifacts/ledger/port-escort.jsonl) | 当前机器生成的结果，可通过 test 重新生成 |

改基础数据后重新 build。客户端将 JSON、地图、列车插画、中文字体嵌入程序集，命令行把同一份 JSON 复制到输出目录。若只想试参数，复制 JSON，用 --content 指向副本。日账 JSONL 每行一天，记录当地库存、批次、变动来源、当天缺口、累计欠供和民生读数。海外货物卸货才计入国内资产。默认的列车和轮船动画只表示已进入模拟的在途批次。

## 已知范围

- 当前为四节点首季原型模型，直接运输、经单个中间节点转运及声明式扩展备用线路均已可用；全图最早到达搜索、多国 AI 与大地图拓扑将在后续阶段接入。
- M2–M4 已开放单项命令编辑、草案隔离预测、原子存读档、旧版迁移、历史节点世界线分支、90 日叙事急电链、五席正式审议、动态新闻剪报与麒麟执政复盘。JSONL 为日结账本，权威存读档使用 `.tidesave.json`。
- M5 已完整接入声明式 JSON 内容包加载器、命令行 `PackCheck`、扩展包管理器 UI、存档内容指纹锁与官方示例包 `example.relief`：仅安装扩展包不改变原 6 条基准路线，启用「备用线分流」后「油港护航 · 加运粮食」可与 [GDD 10](docs/潮汐1936-游戏技术架构与原型开发设计文档.md) 第 7 组参考账目逐日一致（期末港存 1,000、累计缺油 0、春耕 2,000 达标）。
- [字体与引擎来源](content/NOTICE.txt) · [Noto Sans SC 许可](content/fonts/OFL.txt) · [Godot 许可](content/licenses/Godot-LICENSE.txt)。
