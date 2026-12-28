# 《潮汐 1936》文档索引

- **第一次试玩**　[下载和开局](../README.md) · [世界地图战争与贸易规则](世界地图战争与贸易规则.md)
- **参与开发**　[环境、代码结构、测试与打包](development.md) · [资源与许可](../content/NOTICE.txt)
- **查阅迭代记录**　[策略体验审计 R01–R16](夜间策略体验对标审计-20261228.md)

下列设计稿包含规划中的系统。当前可玩的内容和操作入口见[项目首页](../README.md)。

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
| GDD 09 | [UI交互与地图视觉设计文档](潮汐1936-UI交互与地图视觉设计文档.md) | [prototypes/ui/](../prototypes/ui/)（[离线样稿](../prototypes/ui/潮汐1936-界面预览.html) · [插画提示词](../prototypes/ui/Art-Prompts.md)） |
| GDD 10 | [游戏技术架构与原型开发设计文档](潮汐1936-游戏技术架构与原型开发设计文档.md) | [prototypes/simulation/](../prototypes/simulation/)（[账本示例](../prototypes/simulation/ledger.mjs) · [AI 基准](../prototypes/simulation/ai-bench.mjs)） |

## 配套材料

- [正式资源](../content/)包括剧本、地图、字体、示例扩展包和[共享插画](../content/art/)。
- [系统检查](../checks/)收录设计文档的独立试算脚本和客户端验证工具。
- [交互原型](../prototypes/ui/)与[技术实验](../prototypes/simulation/)分别对应 GDD 09 和 GDD 10。运行方法见[开发指南](development.md)。
