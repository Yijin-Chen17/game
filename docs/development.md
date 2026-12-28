# 开发与打包指南

[回到首页](../README.md) · [设计文档](README.md) · [世界地图规则](世界地图战争与贸易规则.md)

在仓库根目录工作。首次使用请按[源码运行说明](../README.md#从源码运行)安装工具链。构建入口是 [Tide1936.sln](../Tide1936.sln)，客户端使用 Godot 4.8 .NET，SDK 版本见 [global.json](../global.json)。

## 代码结构

```mermaid
flowchart LR
    Content["content · 剧本与地图"] --> Sim["Tide.Sim · 规则与日结"]
    Sim --> Game["game · Godot 客户端"]
    Sim --> CLI["Tide.Headless · 命令行模拟"]
    Sim --> Tests["Tide.Tests · 回归测试"]
    Art["content · 插画与字体"] --> Game
    CLI --> Output["artifacts · 账本、截图与导出包"]
    Game --> Output
```

[模拟内核](../src/Tide.Sim/)与[测试项目](../tests/Tide.Tests/)按相同的领域划分目录。跨系统入口保留在各自的项目根目录。一次玩家操作从 [Session.cs](../src/Tide.Sim/Session.cs) 进入，命令定义在 [Commands.cs](../src/Tide.Sim/Commands.cs)。追查预演和正式日结的差异时，从 [Forecast.cs](../src/Tide.Sim/Forecast.cs) 对照相应领域的结算逻辑。

| 模块 | 关注的问题 | 从哪里读起 |
| --- | --- | --- |
| [FirstSeason](../src/Tide.Sim/FirstSeason/) | 首季订单、火车排队、仓储、春耕 | [日结](../src/Tide.Sim/FirstSeason/Campaign.cs) · [运力](../src/Tide.Sim/FirstSeason/Transport.cs) · [测试](../tests/Tide.Tests/FirstSeason/) |
| [World](../src/Tide.Sim/World/) | 世界政区、外交、作战、国策和建设 | [地图行动](../src/Tide.Sim/World/WorldMap.cs) · [区域开发](../src/Tide.Sim/World/RegionDevelopment.cs) · [测试](../tests/Tide.Tests/World/) |
| [GrandCampaign](../src/Tide.Sim/GrandCampaign/) | 续局资源、长期工程和历史提案 | [长期结算](../src/Tide.Sim/GrandCampaign/GrandCampaign.cs) · [测试](../tests/Tide.Tests/GrandCampaign/) |
| [CivilEconomy](../src/Tide.Sim/CivilEconomy/) | 治理草案、银行清算、投资时机和项目比较 | [治理预测](../src/Tide.Sim/CivilEconomy/GovernanceForecast.cs) · [测试](../tests/Tide.Tests/CivilEconomy/) |
| [City](../src/Tide.Sim/City/) | 江海市百户试算、工资到账、补差和购物记录 | [政策试算](../src/Tide.Sim/City/CityPolicyAudit.cs) · [测试](../tests/Tide.Tests/City/) |

- **客户端**　[Main.cs](../game/Main.cs) 负责场景、输入和时间推进。[UI](../game/UI/) 存放面板和地图组件。[实机截图](../game/Main.Captures.cs)、[冒烟测试](../game/Main.Smoke.cs)和[界面检查](../game/Main.UiAudit.cs)各有独立入口。
- **内容**　[首季剧本](../content/base/first_telegram.json)、[世界政区](../content/scenarios/world_1936.json)和[东亚通道](../content/scenarios/east_asia_1936.json)定义开局数据。正式客户端和网页原型共用 [content/art](../content/art/) 的四张插画。
- **辅助工具**　[命令行程序](../src/Tide.Headless/)可离线运行模拟。[checks](../checks/) 存放独立校验脚本，[Tide.TestRunner](../tools/Tide.TestRunner/) 用于 Windows 进程内测试。`.tools/` 维护本地 SDK 与缓存，`artifacts/` 存放运行输出。

## 验证改动

macOS 使用 [scripts/tide](../scripts/tide)。Windows 使用 [scripts/tide.ps1](../scripts/tide.ps1)，首次运行或更改依赖后先执行 `restore`。例如在 PowerShell 中执行 `powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 test`。

| 任务 | 会运行什么 |
| --- | --- |
| `./scripts/tide build` | 编译解决方案 |
| `./scripts/tide editor` | 用项目工具链启动 Godot 编辑器 |
| `./scripts/tide test` | 编译、xUnit、首季模拟和 Godot 冒烟测试 |
| `./scripts/tide smoke` | 核对[六条路线](../tests/smoke.expected)和[客户端流程](../tests/smoke-markers.expected) |
| `./scripts/tide audit-ui` | 检查按钮命中、尺寸、重叠和[交互流程](../tests/ui-markers.expected) |
| `./scripts/tide captures` | 列出可用的[截图任务](../scripts/capture-tasks.txt) |
| `./scripts/tide capture-opening` | 生成 `artifacts/prototype-opening.png`，需要图形环境 |
| `./scripts/tide bench --out artifacts/perf-report.md` | 测量模拟性能和确定性 |
| `./scripts/tide balance --out artifacts/balance-report.md` | 对比 12 条长期战役路线 |
| `./scripts/tide sim --help` | 查看模拟参数、治理和城市试算命令 |

R102 在 Apple Silicon 上通过 552 项单元测试、14 个客户端冒烟标记和 3,368 次界面检查。界面检查覆盖按钮与交互流程，Windows 真机运行情况仍待验证。

## 复现首季结果

生成六条路线的逐日账本，将油港护航方案存到第 60 日，再读档推进至第 90 日。最后一条命令会对照原账本检查后 30 日，结果应为 `REPLAY_IDENTICAL`。

```bash
./scripts/tide sim --out artifacts/ledger
./scripts/tide sim --plan port-escort --days 60 --save artifacts/d60.tidesave.json
./scripts/tide sim --load artifacts/d60.tidesave.json --days 90 --compare artifacts/ledger/port-escort.jsonl
```

| 路线 | 方案 | 第 90 日港油 | 累计缺油 | 春耕用油 |
| --- | --- | ---: | ---: | ---: |
| `port-escort` | 油港扩建，护航 | 1,000 | 0 | 2,000 |
| `port-stay` | 油港扩建，留港 | 0 | 0 | 2,000 |
| `rail-escort` | 铁路改造，护航 | 0 | 2,000 | 2,000 |
| `rail-stay` | 铁路改造，留港 | 0 | 0 | 2,000 |
| `small` | 快速小单，留港 | 0 | 0 | 2,000 |
| `grain-first` | 油港护航，加运粮食 | 1,000 | 0 | 1,000 |

要复现备用线的影响，先检查[示例扩展包](../content/mods/relief/)新增的线路，再启用分流。`grain-first` 春耕用油会从 1,000 份提高至 2,000 份。

```bash
./scripts/tide packcheck --mods content/mods/relief --trace example.relief:reserve_train
./scripts/tide sim --mods content/mods/relief --plan grain-first --allow-relief
```

## 导出桌面客户端

以下脚本在 Apple Silicon Mac 上运行。首次导出需要安装对应版本的 Godot 导出模板。

```bash
./scripts/install-mac.sh --templates
./scripts/package-win-playtest.sh
```

[单文件试玩脚本](../scripts/package-win-playtest.sh)使用 [Windows Playtest 预设](../game/export_presets.cfg)，将资源、.NET 运行环境和第三方声明打进 `artifacts/playtest/Tide1936.exe`。图标来自 [SVG 徽记](../game/tide.svg)与[多尺寸 ICO](../game/tide.ico)。发布 ZIP 时只需压缩这个 EXE。

常规桌面导出使用另一组命令。

```bash
./scripts/tide export
./scripts/package-mac.sh
```

[桌面打包脚本](../scripts/package-mac.sh)会验证 macOS 应用签名、运行冒烟测试并检查两个压缩包。`artifacts/Tide1936-macOS.zip` 包含 Apple Silicon 应用，`artifacts/Tide1936-Windows-x64.zip` 需要整体解压，保留 EXE 同目录的 PCK 和数据目录。

## 设计原型与资源

使用 Node.js 从仓库根目录运行独立原型。网页原型的离线版内嵌插画，修改插画或网页源码后先重新打包。

```bash
node prototypes/ui/pack.mjs
node prototypes/ui/test.mjs
node prototypes/simulation/ledger.mjs
```

[地图生成脚本](../scripts/build-world.py)只在重建边界时使用。安装 Shapely 2，准备 Natural Earth 的 `ne_110m_admin_0_countries.geojson`，再运行 `python3 scripts/build-world.py ne_110m_admin_0_countries.geojson`。脚本会更新世界政区 JSON。资源出处见[第三方说明](../content/NOTICE.txt)。
