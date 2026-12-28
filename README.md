<div align="center">

<img src="game/tide.svg" width="96" height="96" alt="旭日与潮汐徽记">

# 潮汐 1936

**如果现代中国在 1936 年元旦醒来，上海港的第一封急电，你会怎么回？**

[**下载 Windows 试玩版 · ZIP（98 MB）**](https://github.com/Yijin-Chen17/game/releases/download/r102-windows-playtest/Tide1936-R102-Windows-x64.zip)　·　[单文件 EXE（219 MB）](https://github.com/Yijin-Chen17/game/releases/download/r102-windows-playtest/Tide1936.exe)　·　[版本说明](https://github.com/Yijin-Chen17/game/releases/tag/r102-windows-playtest)

R102 公开试玩　·　Windows x64　·　简体中文　·　单人离线

[第一次游玩](#第一次游玩)　·　[战略地图](#战略地图)　·　[从源码运行](#从源码运行)　·　[开发指南](docs/development.md)　·　[反馈问题](https://github.com/Yijin-Chen17/game/issues/new)

</div>

![1936 年元旦的世界全景，右侧是上海港发来的第一封急电](docs/images/world.png)

《潮汐 1936》是一款架空历史大战略游戏。你主持国家协调委员会，手里有现代化的电网、工厂和舰队，原有的全球供应链却已中断。首季剧本《第一封回电》给你 90 天，既要维持每天的交通供油，又要赶在第 65 日播种前，把 2,000 份燃油送到农区。

到了第 90 日，你可以回看哪些决定改变了结局，或带着现有库存、工程和外交关系走向 1949 年，再进入自由沙盒。

## 第一次游玩

Windows 10 / 11 x64 用户下载上方 **ZIP 或 EXE 任选其一**。ZIP 解压后双击 `Tide1936.exe`，单文件版可直接运行。两者都内含游戏资源和 .NET 运行环境。R102 是未签名的试玩版，由 macOS 交叉导出。

1. **先练一次。** 在主菜单选择「新手演练」，跟着提示选国家、签约、调兵和谈判。演练使用独立战局。
2. **回复上海港。** 选择「开始新战役」和「油港扩建 · 护航」，进入世界地图，点右侧「处理来电」。按 `C` 打开调度台，选择「至期末」看供油和春耕预测。
3. **试试多运一车粮。** 在「主干直达」下切换「常规运粮」与「加运1000」，打开「车次时刻表」查看第二列油车哪天能卸货。选好后点「确认执行草案」。
4. **推进时间。** 按空格运行或暂停，按 `.` 推进一天。点「下一封来电」可快进到下一个决策。重要决定前按 `L` 存档，按 `F1` 查看行动指南。

![第 60 日的调度台，第二列油车预计在播种后一天才能使用](docs/images/dispatch.png)

**同样剩下 1,000 份港油，为什么春耕只完成了一半？** 在默认的油港护航方案下，加运的粮食与油车共用铁路。第二列油车到站后还要卸货，等到第 66 日可以用油时，播种已经结束。你可以从存档另开分支，试试改变发车路线。

## 战略地图

| 商路与交涉 · `R` | 工民治理 · `N` |
| --- | --- |
| [![签约前比较次日到货与季末库存](docs/images/trade.png)](docs/images/trade.png) | [![比较政策草案对就业、财政和物资的影响](docs/images/governance.png)](docs/images/governance.png) |
| 每天用工业品换油，可能挤占第 30 日签约的预算。先看看签约前会差多少，再决定是否改签。 | 比较立即签发与周结后签发的差异。江海市百户试算还能追到一户人家的工资、补贴和购物记录。 |

- **世界与战区**　世界图有 19 个势力、30 个可交互战略区。按 `Tab` 切换长三角调度图，按 `T` 查看东亚 15 区的运输通道与封锁情况。
- **外交与作战**　点外国领土或国名发起交涉。宣战后要用两天展开部队，按 `G` 调防，点战役条查补给与兵力。停战时可以用撤军换取关系改善。[战争与贸易规则](docs/世界地图战争与贸易规则.md)
- **建设与国策**　选中己方政区，点「本土建设开发」查看工期、成本和增产。按 `P` 调整法令、政策卡和国策，按 `Y` 查看续局与国家工程。

<details>
<summary>更多快捷键</summary>

| 按键 | 操作 |
| --- | --- |
| `1` 至 `5` | 调整时间流速 |
| `WASD`、方向键、滚轮 | 平移、缩放地图 |
| `Ctrl / Cmd + F` 或 `/` | 检索国家、地区、节点和运单 |
| `B`、`E`、`V` | 内阁、来电、外交 |
| `H`、`M` | 档案与愿景、扩展包 |
| `Esc` | 返回上一层或打开暂停菜单 |

</details>

## 从源码运行

游戏使用 **Godot 4.8 .NET** 和 **C# / .NET 10**。在仓库根目录执行下列命令。首次安装需要联网，脚本将工具链放在项目内的 `.tools/`。

**macOS · Apple Silicon**

```bash
./scripts/install-mac.sh
./scripts/tide run
```

**Windows · x64 PowerShell**

```powershell
powershell -ExecutionPolicy Bypass -File scripts/install-win.ps1
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 restore
powershell -ExecutionPolicy Bypass -File scripts/tide.ps1 run
```

| 想了解什么 | 从这里开始 |
| --- | --- |
| 地图、操作界面和新手演练 | [Godot 客户端](game/) · [界面组件](game/UI/) |
| 首季结算、城市试算和长期战役 | [模拟内核](src/Tide.Sim/) · [对应测试](tests/Tide.Tests/) |
| 复现一局、检查平衡、导出试玩版 | [命令行工具](src/Tide.Headless/) · [开发与打包指南](docs/development.md) |
| 剧本、地图数据与扩展包 | [内容目录](content/) · [备用运输线示例](content/mods/relief/) |
| 游戏规则、设计稿和早期原型 | [文档索引](docs/README.md) · [原型目录](prototypes/) |

## 试玩反馈

遇到问题请[提交 Issue](https://github.com/Yijin-Chen17/game/issues/new)，附上版本、操作系统、游戏内日期、操作步骤，以及预期和实际结果。涉及库存或到货时间时，一张带日期的账本或时刻表截图最有帮助。

地图采用 [Natural Earth](https://www.naturalearthdata.com/) 数据，按剧本合并战略区。地图边界为游戏设定。字体、引擎及第三方资源信息见[来源说明](content/NOTICE.txt)、[Noto Sans SC 许可](content/fonts/OFL.txt)和 [Godot 许可](content/licenses/Godot-LICENSE.txt)。
