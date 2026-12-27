namespace Tide.Sim;

public sealed record PrologueSlide(
    string ActTag,
    string Timestamp,
    string Title,
    string Body,
    string Footnote,
    EventArtKind Art);

public sealed record CabinetDialogueLine(
    int AdvisorIndex,
    string Name,
    string Role,
    string Line,
    string? DataTag = null);

public sealed record CabinetDebateScene(
    string Id,
    string Title,
    string Setting,
    CabinetDialogueLine[] Lines);

public sealed record CodexEntry(
    string Category,
    string Title,
    string Tag,
    string Summary);

public sealed record GrandEpilogueBeastLine(
    int AdvisorIndex,
    string Name,
    string Role,
    string Farewell);

public sealed record GrandEpilogueReport(
    string WorldOrderTitle,
    string Headline,
    string EraVerdict,
    int EndYear,
    int TotalDays,
    int EndFuel,
    int EndTreasury,
    int EndControlUnits,
    double FinalSatisfaction,
    int ShortageDays,
    string[] Chapters,
    GrandEpilogueBeastLine[] BeastFarewells,
    string Outlook1950s);

/// <summary>
/// Pure-C# lore, prologue sequence, multi-beast roundtable debates, era codex entries,
/// and 1936–1949 Grand Epilogue generator grounded in docs/潮汐1936-游戏设计大纲.md.
/// Strictly uses mythological beast names (no real-person names).
/// </summary>
public static class NarrativeLore
{
    public static readonly PrologueSlide[] PrologueSlides =
    [
        new(
            "序幕 · 壹",
            "1936 年 1 月 1 日  00:01  ·  长江口",
            "空白的雷达，与旧世界的汽笛",
            "跨年钟声刚落，上海港务中心的远洋 AIS 屏幕在三秒内全部熄灭。原定今晨靠泊的三艘现代超大型油轮没有出现在东海。取而代之的，是无线电公用频段里传来的一阵沙哑摩尔斯码——一艘烧煤的远洋客轮请求领港，船长在电报里焦急地发问：\n「黄浦江两岸的高塔是什么？这里……还是上海吗？」",
            "通信、导航与本土在轨卫星仍正常运转；境外现代供应商、航线与结算网络已一夜消失。",
            EventArtKind.Port),
        new(
            "序幕 · 贰",
            "1936 年 1 月 1 日  03:40  ·  华东与全国干网",
            "接住一个落入 1936 年的现代国家",
            "这不是一场轻松的碾压剧本。十四亿人的日常口粮、医院用电、铁路干线与现代机群，从这一刻起必须靠存量与重建支撑。海运油源骤断，旧世界的列强仍带着昨日的野心与猜忌隔海张望——你不仅掌握压倒性的代差，也必须替每一批燃油、每一趟专列、每一座工厂找到新的落脚点。",
            "首季核心目标（90 日）：稳住上海港基础交通连续不断供，并在 3 月 5 日晨前送达 2,000 份春耕用油。",
            EventArtKind.Train),
        new(
            "序幕 · 叁",
            "1936 年 1 月 1 日  06:00  ·  国家协调委员会",
            "六神兽受命，第一封回电将改写世纪",
            "为统筹跨时代的非常局面，国家协调委员会以《山海经》仁兽与祥瑞为代号召集中枢六席：麒麟主持全局，精卫总管工交，青鸟执掌外事，白虎统辖防务，应龙护佑农时，白泽守护未来档案馆。\n天色微明，沪港 001 号急电已经放在你的案头。你的第一封回电，将决定世界如何第一次看见现代中国。",
            "本局支持随时暂停、预测推演、历史节点回溯与 1936–1949 十四年大战略续局。",
            EventArtKind.Port)
    ];

    public static readonly CodexEntry[] WorldCodexEntries =
    [
        new("穿越边界", "平行时间线整体替换", "世界设定", "以 2025 年末为数据基准，中国大陆 31 个省级行政区的现代人口、城镇、农田、电网、铁路、工厂与部队完整保留。替换区内旧政权与驻军不再重复生成，故原历史中的部分事变已失去发生条件。"),
        new("穿越边界", "太空、海域与结算断层", "规则约束", "中国自主运行的在轨导航与通信卫星随行；境外现代供应商、海外基地与远洋商船不随行，港内船舶保留。国内账户与本地资料完整可用，跨境贸易须重启实物、贵金属或新清算协议。"),
        new("穿越边界", "未来档案馆与动态历史", "核心机制", "旧时代档案保留原样作为参考，但历史事件严格「按条件触发」。随着玩家的外交公开与工业援建，档案状态会在「条件仍在」「走向未定」「条件消失」间动态演变。"),
        new("神兽内阁", "麒麟 · 国家协调委员会主席", "仁兽 · 全局", "玉角金鳞，深青立领。在各部门争抢同一批燃油、预算与运力时负责拍板与统筹，始终紧盯「哪一条承诺会最先落空」。"),
        new("神兽内阁", "精卫 · 工业建设主管", "衔石 · 工交", "橙色工装、肩背蓝图。信奉实打实的吨位与轨距，关切电气化改造、控制件国产替代与双向铁道的每一份运力余量。"),
        new("神兽内阁", "青鸟 · 外交事务主管", "信使 · 外事", "青羽朱冠，衔白信。擅长用克制的公开策略化解列强戒心，算清「哪一句话能换来提前装船，又不会惊动七国联署」。"),
        new("神兽内阁", "白虎 · 国防事务主管", "兵符 · 军务", "白毛墨纹，藏蓝制服。直面现代装备压倒性优势与后勤油料瓶颈的矛盾——单挑必胜，但同时兑现几条战线的承诺才是考验。"),
        new("神兽内阁", "应龙 · 农业与民生主管", "行雨 · 民生", "水蓝双翼，麦穗胸针。始终提醒中枢：油船到码头不等于油到田头，错过了 3 月 5 日播种窗口，秋收的代价无人能替农区承担。"),
        new("神兽内阁", "白泽 · 科研与档案总馆长", "辨物 · 档案", "额间金目，墨绿书册。守护着来自未来的知识与历史卷宗，善于在关键分叉点提示因果回溯与自由愿景的远期回响。"),
        new("代差图鉴", "陆军合成旅（99A 等）", "地面压制", "具备极强的机动、防护与信息协同能力，正面交锋拥有代差优势；长期制约在于燃油消耗、旧桥梁承载与精密备件维修工时。"),
        new("代差图鉴", "现代空军与战略空运", "制空投送", "歼-20/歼-16/运-20 可实现一日跨战区部署与远程救援威慑；制约在于高级机场容量、航空燃油与电子元器件库存。"),
        new("代差图鉴", "远洋航母打击群与补给舰", "海路生命线", "山东舰、055 型驱逐舰与综合补给舰足以护卫东亚与南洋航道；一旦执行护航任务，将长时间占用船坞档期与港内机动名额。"),
        new("列强棋局", "英美法 · 秩序与商贸派", "旧体系核心", "高度关注远东航运安全与自身经济利益。若中国展示克制且履行合同，它们更倾向商谈标准与贸易；若高强度军事威慑则会转向联署警戒。"),
        new("列强棋局", "德意 · 装备与重工渴求派", "工业机会主义", "急于获取现代机床、精密材料与工业标准，在政治立场与商业诱惑间摇摆，是最容易通过定向贸易拆解联合封锁的切入口。"),
        new("列强棋局", "日苏 · 近邻安全焦虑派", "地缘敏感方", "身处东亚核心震荡带，对现代海空力量的现身反应最为剧烈。东北与华北旧格局消解后，其战略选择将彻底脱离原历史轨道。")
    ];

    public static CabinetDebateScene BuildCabinetDebate(CampaignSession session)
    {
        var w = session.World;
        var r = session.Scenario.Rules;
        var port = w.Stocks.Single(x => x.Id == "S");
        var factory = w.Stocks.Single(x => x.Id == "F");
        int freeFuel = port.Fuel - port.Held;

        if (session.GrandCampaign is { Active: true } gc)
        {
            return new CabinetDebateScene(
                "debate_grand",
                gc.PendingDecision != null ? "紧急御前议事 · 历史转折" : "年度大战略联席复议",
                $"1936–1949 续局 · {gc.Date:yyyy 年 M 月}",
                [
                    new(0, "麒麟", "协调主席", $"诸位，国家已走过 {gc.Day} 日，当前世局定调为「{gc.WorldOrderTitle}」。财政余 {gc.Treasury:N0}、燃油 {gc.Fuel:N0}，任何一步都在书写新史。"),
                    new(1, "精卫", "工业主管", gc.SubstitutionComplete ? "精密控制件已实现全线自主，旧世界卡不住我们的母机与机车了。" : $"国产替代刚到 {gc.DomesticSubstitutionProgress}%，控制件库存 {gc.ControlUnits}，不能轻易把家底透支在无度援建上。"),
                    new(2, "青鸟", "外交主管", gc.CoalitionStageIndex >= 3 ? "列强已经开始协同施压！必须分化一两家重工需求国，否则海运代价会越来越重。" : "外事态势尚算稳健，可以用成套成品换取能源和标准话语权。"),
                    new(5, "白泽", "档案总馆长", "旧年表早已失去参照意义——我们此刻写下的每一条批示，就是后人翻开的《潮汐档案》。")
                ]);
        }

        if (w.Complete)
        {
            return new CabinetDebateScene(
                "debate_epilogue",
                "首季九十日封账圆桌",
                "1936 年 3 月 30 日 · 国家协调委员会",
                [
                    new(0, "麒麟", "协调主席", w.Won ? "九十日大考交卷：基础交通零断供，春耕用油如期落地。各位，这一季站稳了。" : "账本摆在桌上。有成绩也有硬缺口，今天只论因果，不推责任。"),
                    new(4, "应龙", "农业主管", w.Planted >= r.FarmDemand ? $"农区 {w.Planted:N0} 份油全部入土，秋收底盘保住了。" : $"农区实播仅 {w.Planted:N0} 份，晚到那批油错过了节气，这笔账要记进全年口粮里。"),
                    new(3, "白虎", "国防主管", w.Rescued ? "护航与近海救援两头兼顾，百姓亲眼看见了舰队的用处。" : "主力舰队受档期所限未能出动救援，提醒我们以后绝不能把海上名额排得太满。"),
                    new(5, "白泽", "档案总馆长", "若想验证另一条道路，我已留存每个关键节点的快照；若准备好了，就向十四年大战略启程吧。")
                ]);
        }

        if (w.Day >= r.ReserveDay - 5 && w.Day <= r.SowDay)
        {
            return new CabinetDebateScene(
                "debate_sowing",
                "《同一批柴油》",
                $"第 {w.Day} 日 · 国家协调委员会紧急晨会",
                [
                    new(3, "白虎", "国防主管", $"航路护航与港口备战都得看油表。上海港现在可调拨只有 {freeFuel:N0} 份，不能全凭乐观预计。"),
                    new(4, "应龙", "农业主管", $"油船就算到了码头，离田头还差两天车程！3 月 5 日晨前农区凑不齐 {r.FarmDemand:N0} 份，今年春耕就得塌一半。", $"目标 {r.FarmDemand:N0}"),
                    new(1, "精卫", "工业主管", $"主干铁路双向共用 1,060 份/日，常规粮运已经占了 60。要是这时候再插一列加运粮车，第二班油车铁定晚到一天。"),
                    new(0, "麒麟", "协调主席", "把船期、铁路空位和春耕截止日叠到同一张图上。今天的命令，先到「调度」预演一遍再落笔。")
                ]);
        }

        if (w.Day >= r.SailDay && w.Day <= Math.Max(r.RescueDay + 5, 50))
        {
            return new CabinetDebateScene(
                "debate_escort_rescue",
                "《一艘船，两头急》",
                $"第 {w.Day} 日 · 东海海防与应急联席",
                [
                    new(3, "白虎", "国防主管", w.FleetAt(session.StrategicDay)?.UnitId == "S1"
                        ? $"主力舰队已排定远洋护航，预计占档至第 {w.FleetBusyThrough} 日。近海若有突发险情，必须早做民船接力准备。"
                        : "近海救援需要 S2 驱逐支队。若它正在作战或整备，就得安排民船接力。",
                        $"危机 {w.Crisis}"),
                    new(2, "青鸟", "外交主管", "一艘客轮遇险虽小，但全世界都在盯着上海港怎么反应——及时救回乘客，比十份外交照会都更能证明我们的克制与力量。"),
                    new(4, "应龙", "农业主管", "别忘了港口日消耗！护航油费一次性预付出去后，月底春耕还得留足两千份自由油。", $"自由油 {freeFuel:N0}"),
                    new(0, "麒麟", "协调主席", "统筹海权与民心，切记把舰队返港日期和春耕发车日标在同一张日历上。")
                ]);
        }

        if (w.Day >= r.ContractDay - 5 && w.Day < r.SailDay)
        {
            return new CabinetDebateScene(
                "debate_contract",
                "《第一批机床卖给谁》",
                $"第 {w.Day} 日 · 工业与外贸联席会",
                [
                    new(1, "精卫", "工业主管", $"江淮工厂库里堆着 {factory.Goods:N0} 件工业品。拿去扩建海外油港，二月底就能接大油船；投给电气化铁路，二月起就能省下三分之一油耗。", $"厂存 {factory.Goods:N0}"),
                    new(2, "青鸟", "外交主管", $"别忘了信任度门槛。现在信任是 {w.Trust}，小单要 {r.SmallTrust} 才能签；而危机一旦冲到 {r.CrisisThreshold}，护航油费就得暴涨。", $"信任 {w.Trust} / 危机 {w.Crisis}"),
                    new(3, "白虎", "国防主管", "提醒各位：铁路改造方案的海外油船要 4 月 30 日才靠岸。想在首季里让油罐见涨，手里必须有够硬的备用账。"),
                    new(0, "麒麟", "协调主席", "不要只盯着眼前的两千件设备——要问哪份合同能让我们在三月一日仍然有油可用。")
                ]);
        }

        if (w.Day >= 7 && w.Day < r.ContractDay - 5)
        {
            return new CabinetDebateScene(
                "debate_observers",
                "《外滩的望远镜》",
                $"第 {w.Day} 日 · 外事与供应链清查会",
                [
                    new(2, "青鸟", "外交主管", $"各国领事馆的电报机昼夜不停。目前信任 {w.Trust}、危机 {w.Crisis}——越早拿到可靠贸易核验，月底合同就越有余地。", $"信任 {w.Trust}"),
                    new(1, "精卫", "工业主管", $"跨境断供满周了，江淮厂区正在转产备战，库存已有 {factory.Goods:N0} 件工业品。选好「油港」还是「铁路」，决定了二月的生死线。"),
                    new(5, "白泽", "档案总馆长", "我已对比过原历史档案：东北与华北旧格局消解后，原本将在明年触发的旧战局正一点点偏离轨道。"),
                    new(0, "麒麟", "协调主席", "先稳住外事窗口与国内民心，把两千件工业品留到最值当的位置。")
                ]);
        }

        return new CabinetDebateScene(
            "debate_opening",
            "《零点之后的上海港》",
            $"第 {w.Day} 日 · 国家协调委员会初会",
            [
                new(2, "青鸟", "外交主管", "那艘燃煤客轮的船长还在外滩等回话。放他进港接受采访，全世界第二天就会知道上海换了个天地——信任来得快，猜忌也来得快。", $"危机 {w.Crisis}"),
                new(3, "白虎", "国防主管", "只要补给不断，我们海陆空对旧世界拥有压倒性优势。真正危险的不是正面对峙，而是消息走漏后各国抢着封锁油路。"),
                new(4, "应龙", "农业主管", "不管外面怎么议论，港内实存燃油是真金白银。先记好日子：三月五号春耕，少一滴油田里都动不起来。"),
                new(0, "麒麟", "协调主席", "对外保持克制、对内守住账本。先接好这第一封回电，历史就从今天开始改写。")
            ]);
    }

    public static GrandEpilogueReport BuildGrandEpilogue(CampaignSession session)
    {
        var gc = session.GrandCampaign
            ?? throw new InvalidOperationException("尚未进入 1936–1949 大战略续局，无法生成时代终章。");
        var completed = (gc.CompletedProjectIds ?? []).Select(id => NationalProjectCatalog.Find(id)?.Name ?? id)
            .Concat((gc.CompletedProjects ?? []).Except(gc.CompletedProjectIds ?? [], StringComparer.Ordinal)
                .Select(id => GrandProjectCatalog.All.FirstOrDefault(p => p.Id == id)?.ShortName ?? id)).ToArray();
        string headline = gc.TotalShortageDays == 0 && gc.Satisfaction >= 90
            ? $"《十四年零断供铸就盛世：{gc.WorldOrderTitle}》"
            : gc.CoalitionStageIndex >= (int)CoalitionStage.TradeRestrictions
                ? "《风浪十四载，于重压与封锁中辟出新路》"
                : $"《潮汐十余年：世界迈入「{gc.WorldOrderTitle}」》";

        string verdict = gc.TotalShortageDays == 0 ? "时代典范" : gc.Satisfaction >= 75 ? "稳健立世" : "负重前行";
        string projNote = completed.Length > 0
            ? $"期间主动落成 {completed.Length} 项国家级战略工程（{string.Join("、", completed)}），为后续数十年打下自主骨架。"
            : gc.ActiveProjects is { Length: > 0 } active
                ? $"仍有 {active.Length} 项工程在建，包括{active[0].Name}。"
                : "期间主要依靠既有工业存量与外交周旋维持平衡，尚未开工大型新增国家工程。";

        string[] chapters =
        [
            "一、立足 1936（破局与续命）：1936 年元旦，上海港在空白的雷达屏幕与旧世界的汽笛声中接住了一整个现代国家。从《第一封回电》起，中枢以克制和实证化解了初潮断供与春耕争道，顺利将现代工业火种渡过首个冬季。",
            $"二、经略十余载（耦合与自立）：至 {gc.Date:yyyy年M月}（第 {gc.Day:N0} 日），全国战略燃油储备达 {gc.Fuel:N0} 份，精密控制件{(gc.SubstitutionComplete ? "已完成全线国产替代" : $"替代进度 {gc.DomesticSubstitutionProgress}%")}（实存 {gc.ControlUnits:N0}），累计断供 {gc.TotalShortageDays} 日。{projNote}",
            $"三、改写世界线（外事与秩序）：面对旧世界的猜测与试探，中国在多次重大历史节点做出独立抉择，使全球终局定格于「{gc.WorldOrderTitle}」。当前民生满意度 {gc.Satisfaction:F2}，财政结余 {gc.Treasury:N0}，国际信任 {gc.Trust}。",
            "四、1950 年代前瞻：这段本不属于任何旧史书的十四年已经落卷，真正的现代工业文明正在新世纪的晨光中自主生长。"
        ];

        var farewells = new GrandEpilogueBeastLine[]
        {
            new(0, "麒麟", "国家协调委员会主席", "十四年来每一笔承诺都记在案头——幸不辱命，我们守住了这张总账。"),
            new(1, "精卫", "工业建设主管", gc.SubstitutionComplete ? "从今天起，没有任何旧世界的封锁能卡住我们的母机与轨道！" : "工业底座已稳，下一十年把剩余备件彻底收归国产。"),
            new(2, "青鸟", "外交事务主管", $"世界终于不再把我们看作突然出现的异象，而是「{gc.WorldOrderTitle}」里无法忽视的对话者。"),
            new(3, "白虎", "国防事务主管", gc.MilitaryReadinessPct >= 85 ? "三军完好，海路畅通——用实力止战，是我们送给这个时代最好的礼物。" : "虽然经历过艰苦消耗，但我们的防线始终屹立不倒。"),
            new(4, "应龙", "农业与民生主管", $"百户覆盖 {gc.HouseholdCoveragePct}%、满意度 {gc.Satisfaction:F2}。稻香和灯火，就是我们穿过两个时代最想护住的东西。"),
            new(5, "白泽", "科研与档案总馆长", "旧年表已经合上，新的《潮汐档案》正在等你写下 1950 年代的第一行字。")
        };

        string outlook = session.StrategyDirective.Mode == VictoryMode.Sandbox
            ? "自由沙盒模式持续运行中：可继续向 1950 年代及更远未来自由演进。"
            : "可随时保存终章档案，或一键步入 1950+ 无限沙盒继续经略。";

        return new GrandEpilogueReport(
            gc.WorldOrderTitle, headline, verdict,
            gc.Date.Year, gc.Day, gc.Fuel, gc.Treasury, gc.ControlUnits,
            gc.Satisfaction, gc.TotalShortageDays, chapters, farewells, outlook);
    }
}
