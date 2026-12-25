# 《潮汐 1936》设计文档索引

本目录集中存放《潮汐 1936》的游戏设计大纲、开发路线及 GDD 01–10 专题设计文档。

## 总览文档

| 文档 | 版本 / 主题 |
| --- | --- |
| [潮汐1936-游戏设计大纲.md](潮汐1936-游戏设计大纲.md) | 概念稿 v0.2：世界设定、神兽内阁与核心体验 |
| [潮汐1936-开发路线与首轮试玩.md](潮汐1936-开发路线与首轮试玩.md) | 对应大纲 v0.2：开发阶段与首轮纸面验证 |

## 系统设计文档（GDD 01–10）

| 编号 | 文档 | 配套材料 |
| --- | --- | --- |
| GDD 01 | [核心系统设计文档](潮汐1936-核心系统设计文档.md) | 专题剧本《第一封回电》 |
| GDD 02 | [军事与战争系统设计文档](潮汐1936-军事与战争系统设计文档.md) | [checks/war_balance.py](../checks/war_balance.py) |
| GDD 03 | [外交政治与国家AI系统设计文档](潮汐1936-外交政治与国家AI系统设计文档.md) | [checks/diplomacy.js](../checks/diplomacy.js) |
| GDD 04 | [科技装备与工业生产系统设计文档](潮汐1936-科技装备与工业生产系统设计文档.md) | [checks/industry.py](../checks/industry.py) |
| GDD 05 | [历史事件与动态世界演化系统设计文档](潮汐1936-历史事件与动态世界演化系统设计文档.md) | [checks/history.js](../checks/history.js) · [checks/history_trade.py](../checks/history_trade.py) |
| GDD 06 | [情报谍报与反情报系统设计文档](潮汐1936-情报谍报与反情报系统设计文档.md) | [checks/intelligence.js](../checks/intelligence.js) |
| GDD 07 | [国内社会人口与治理系统设计文档](潮汐1936-国内社会人口与治理系统设计文档.md) | [checks/society.py](../checks/society.py) |
| GDD 08 | [国家发展战略目标与胜利条件系统设计文档](潮汐1936-国家发展战略目标与胜利条件系统设计文档.md) | [checks/strategy.py](../checks/strategy.py) |
| GDD 09 | [UI交互与地图视觉设计文档](潮汐1936-UI交互与地图视觉设计文档.md) | [ui09/](../ui09/)（[离线样稿](../ui09/潮汐1936-界面预览.html) · [插画提示词](../ui09/Art-Prompts.md)） |
| GDD 10 | [游戏技术架构与原型开发设计文档](潮汐1936-游戏技术架构与原型开发设计文档.md) | [tech10/](../tech10/)（[账本示例](../tech10/ledger.mjs) · [AI 基准](../tech10/ai-bench.mjs)） |

## 保留在根目录的关联目录

- [`checks/`](../checks/)：各系统设计文档引用的独立试算与校验脚本。
- [`ui09/`](../ui09/)：GDD 09 交互样稿及当前 Godot 工程直接嵌入的插画资源（`game/Tide1936.csproj` 引用 `../ui09/art/*.png`）。
- [`tech10/`](../tech10/)：GDD 10 随附的 Node 账本、MOD 示例与性能测量脚本。

返回项目总览：[README.md](../README.md)。
