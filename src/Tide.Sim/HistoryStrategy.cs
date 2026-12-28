namespace Tide.Sim;

public enum ArchiveValidity
{
    ContextSimilar,
    ConditionsIncomplete,
    InsufficientIntel,
    PremiseVanished,
    OutcomeUncertain
}

public enum VictoryMode
{
    Adaptive,
    Fixed,
    Sandbox
}

public enum VisionAxis
{
    SelfReliance,
    WorldPeace,
    IndustrialPower,
    EconomicHegemony,
    GlobalPower,
    SharedFuture
}

public enum CombineOp
{
    All,
    Any,
    AtLeastK,
    Weighted
}

public sealed record ButterflyConfig(
    DisclosureContent Show = DisclosureContent.All,
    string Audience = "world",
    int Day = 7,
    DiplomaticStance Stance = DiplomaticStance.Neutral,
    int VerifyDay = 0,
    int Growth = 8,
    int UkChairs = 1,
    int ChairDays = 21,
    int TravelDays = 1,
    bool GermanMandate = true,
    bool FrenchOffer = true,
    int Horizon = 90);

public sealed record ButterflyFact(int Day, string Id, string Detail);

public sealed record ButterflyResult(
    int? AsiaInquiryDay,
    int? FrenchOfferDay,
    int? BritishGuaranteeDay,
    int? DecisionDay,
    string Decision,
    ButterflyFact[] Log,
    string CausalSummary);

public sealed record TradeReviewEvent(int Day, string Action);

public sealed record ConflictNode(string Id, bool Active, string[] Fighting, string[] Areas);

public sealed record ConflictComponent(string[] Wars, string[] Countries, string[] Areas, bool GlobalCandidate);

public sealed record HistoricalArchiveSpec(
    string Id,
    string Title,
    string OriginalDate,
    string[] UniquePremises,
    string[] RequiredConditions,
    Dictionary<string, int> ContextWeights,
    string Summary);

public sealed record ArchiveAssessment(
    string Id,
    string Title,
    string OriginalDate,
    ArchiveValidity Validity,
    string ValidityLabel,
    int? MinMatchPercent,
    int? MaxMatchPercent,
    string Explanation);

public sealed record GoalNode(
    string? LeafId = null,
    CombineOp? Op = null,
    GoalNode[]? Children = null,
    int K = 1,
    int[]? Weights = null);

public sealed record StrategyDirective(
    VictoryMode Mode = VictoryMode.Adaptive,
    string VisionTitle = "和平崛起",
    string OriginalVisionTitle = "和平崛起",
    int[]? AxisWeights = null,
    int UkChairsOverride = 1,
    int VerifyDayOverride = 0,
    int TradeExtensionDays = 0,
    int RevisionCount = 0)
{
    public int[] EffectiveWeights => AxisWeights is { Length: 6 } w && w.Sum() > 0
        ? w
        : [25, 20, 25, 15, 5, 10];
}

public sealed record AxisStanding(
    VisionAxis Axis,
    string Name,
    int ScorePercent,
    int Weight,
    string Evidence);

public sealed record StrategySnapshot(
    int Day,
    StrategyDirective Directive,
    ButterflyResult Butterfly,
    TradeReviewEvent[] TradeReviews,
    ArchiveAssessment[] Archives,
    AxisStanding[] Axes,
    int WeightedScorePercent,
    bool FloorMet,
    bool? OverallPassed,
    string VerdictSummary,
    string CombinedBriefing);

/// <summary>
/// Pure C# implementation of GDD 05 (cross-region butterfly effect, future historical archive
/// validity, trade-delivery joint verification, war merging) and GDD 08 (6-axis flexible
/// national vision, combinatorial goal trees, dynamic adaptation, and full sandbox mode),
/// matching checks/history.js, checks/history_trade.py, and checks/strategy.py.
/// </summary>
public static class HistoryStrategyEngine
{
    public static readonly (VisionAxis Axis, string Name)[] AxisCatalog =
    [
        (VisionAxis.SelfReliance, "守成自立"),
        (VisionAxis.WorldPeace, "世界和平"),
        (VisionAxis.IndustrialPower, "工业强国"),
        (VisionAxis.EconomicHegemony, "经济霸权"),
        (VisionAxis.GlobalPower, "全球强权"),
        (VisionAxis.SharedFuture, "人类命运共同体")
    ];

    public static readonly Dictionary<string, int[]> VisionWeightPresets = new(StringComparer.Ordinal)
    {
        ["和平崛起"] = [25, 25, 20, 15, 5, 10],
        ["守成自立"] = [45, 15, 25, 10, 0, 5],
        ["工业强国"] = [20, 10, 40, 20, 5, 5],
        ["经济霸权"] = [15, 10, 25, 40, 5, 5],
        ["全球秩序"] = [15, 15, 15, 15, 25, 15]
    };

    public static string ValidityLabel(ArchiveValidity v) => v switch
    {
        ArchiveValidity.ContextSimilar => "背景相近",
        ArchiveValidity.ConditionsIncomplete => "条件未齐",
        ArchiveValidity.InsufficientIntel => "关键情报不足",
        ArchiveValidity.PremiseVanished => "原事件前提消失",
        _ => "走向未定"
    };

    public static string ModeLabel(VictoryMode m) => m switch
    {
        VictoryMode.Adaptive => "动态战役",
        VictoryMode.Fixed => "固定愿景",
        _ => "完全自由沙盒"
    };

    // --- GDD 05 H1: Cross-region Butterfly Effect (exact parity with checks/history.js) ---

    public static int Utility(int g, int b, int s, int p, int c, int r) =>
        35 * g + 20 * b + 25 * s + 20 * p - 25 * c - 30 * r;

    private static string PickAction(int current, (string Id, bool Allowed, int Cost, int Value)[] choices)
    {
        var best = choices
            .Where(c => c.Allowed)
            .OrderByDescending(c => c.Value)
            .ThenBy(c => c.Cost)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        return best.Id != null && best.Value >= current + 800 ? best.Id : "hold";
    }

    public static ButterflyResult SimulateButterflyEffect(ButterflyConfig? config = null)
    {
        var cfg = config ?? new ButterflyConfig();
        var log = new List<ButterflyFact>();
        var pending = new List<(int Arrival, string Id)>();
        var delivered = new HashSet<string>(StringComparer.Ordinal);
        int[] streak = new int[DiplomacyEngine.Powers.Length];
        int pressure = 16, asiaUntil = 0;
        int? asiaDay = null, offerDay = null, britishDay = null, decisionDay = null;
        string decision = "hold";

        void Fact(int day, string id, string detail) => log.Add(new(day, id, detail));
        void Send(int day, string id, int lag) => pending.Add((day + lag, id));

        int baseWait = Utility(50, 50, 50, 50, 20, 10);

        for (int d = 1; d <= cfg.Horizon; d++)
        {
            foreach (var msg in pending)
            {
                if (msg.Arrival == d)
                {
                    delivered.Add(msg.Id);
                    Fact(d, msg.Id, "送达");
                }
            }
            if (d == cfg.Day) Fact(d, "visit", cfg.Show.ToString());
            if (cfg.VerifyDay > 0 && d == cfg.VerifyDay) Fact(d, "verified", "完成互惠核验");
            if (d % 7 != 0) continue;

            var activeStance = cfg.VerifyDay > 0 && d > cfg.VerifyDay ? DiplomaticStance.Pledge : cfg.Stance;
            bool isWorld = cfg.Audience == "world";
            string[] aud = isWorld ? [] : [ResolveAudienceCode(cfg.Audience)];
            var refPlan = new DisclosurePlan("h1", "H1", cfg.Day, cfg.Show, activeStance, aud, isWorld);
            var dipSnap = DiplomacyEngine.SimulateReference(refPlan, endDay: d);

            var members = new List<string>();
            for (int i = 0; i < DiplomacyEngine.Powers.Length; i++)
            {
                streak[i] = dipSnap.Powers[i].Ready ? streak[i] + 1 : 0;
                if (streak[i] >= 2) members.Add(DiplomacyEngine.Powers[i].Name);
            }

            bool support = members.Count >= 3 && members.Contains("英国");
            if (asiaDay != null && d < asiaUntil && !support)
            {
                asiaUntil = d;
                Fact(d, "released", "东亚问询失去主持条件");
            }

            int used = (d < asiaUntil ? 1 : 0) + (britishDay != null && decision == "hold" ? 1 : 0);
            for (int seat = used; seat < cfg.UkChairs; seat++)
            {
                string next = PickAction(baseWait,
                [
                    ("asia", support && asiaDay == null, 25, Utility(80, 55, 70, 75, 25, 15)),
                    ("europe", delivered.Contains("request") && britishDay == null, 25, Utility(75, 45, 80, 70, 25, 10))
                ]);
                if (next == "hold") break;
                if (next == "asia")
                {
                    asiaDay = d;
                    asiaUntil = d + cfg.ChairDays;
                    Fact(d, "asia", string.Join("、", members));
                }
                else
                {
                    britishDay = d;
                    Send(d, "guarantee", cfg.TravelDays);
                    Fact(d, "europe", decision == "hold" ? "发出欧洲复审承诺" : "改发事后磋商函");
                }
            }

            if (decision != "hold") continue;
            pressure = Math.Min(100, pressure + cfg.Growth);
            if (cfg.FrenchOffer && offerDay == null && pressure >= 48)
            {
                offerDay = d;
                Send(d, "request", 1);
                Send(d, "proposal", 1);
                Fact(d, "france", "提出欧洲条约复审并请英国主持");
            }

            bool backed = delivered.Contains("guarantee");
            var talks = ("talks", delivered.Contains("proposal"), 25,
                backed ? Utility(70, 50, 70, 65, 25, 10) : Utility(38, 50, 35, 40, 25, 25));
            var unilateral = ("unilateral", cfg.GermanMandate && pressure >= 64, 25,
                Utility(pressure, 60, 65, 70, 25, backed ? 75 : 25));

            decision = PickAction(baseWait, [talks, unilateral]);
            if (decision != "hold")
            {
                decisionDay = d;
                Fact(d, "decision", decision);
            }
        }

        string summary = decision switch
        {
            "unilateral" when asiaDay != null =>
                $"蝴蝶效应传导：第 {asiaDay} 日英国主持东亚问询占用唯一高级议席，欧洲复审承诺推迟至第 {britishDay} 日发出，德国于第 {decisionDay} 日采取单方面行动。",
            "talks" when asiaDay != null =>
                $"传导被阻断：虽有第 {asiaDay} 日东亚问询，但凭额外议席或及时核验，英国于第 {britishDay} 日发出承诺，欧洲于第 {decisionDay} 日走向谈判。",
            "talks" =>
                $"欧洲按原轨协商：未触发东亚议程挤占，英国第 {britishDay} 日主持复审，第 {decisionDay} 日各方转入条约谈判。",
            _ => "欧洲局势仍在观望，尚未形成决定性单边行动。"
        };

        return new ButterflyResult(asiaDay, offerDay, britishDay, decisionDay, decision, log.ToArray(), summary);
    }

    // --- GDD 05 H2: Trade Delivery Joint Verification (exact parity with checks/history_trade.py) ---

    public static TradeReviewEvent[] EvaluateTradeVerification(
        SupplyDayRow[] history, int extensionDays = 0, int delayDays = 1, int buyerCount = 3)
    {
        var shipped = new List<int>();
        int[] streak = new int[buyerCount];
        var events = new List<TradeReviewEvent>();
        bool opened = false;
        int clear = 0;

        foreach (var row in history)
        {
            int day = row.Day;
            if (row.Shipped > 0) shipped.Add(day + delayDays);
            if (day % 7 != 0) continue;

            bool anyLate = false;
            int voters = 0;
            for (int offset = 0; offset < buyerCount; offset++)
            {
                int lateCount = 0, maxLate = 0;
                for (int n = offset; n < day / 3; n += buyerCount)
                {
                    int due = 3 * (n + 1) + extensionDays + delayDays;
                    if (day > due && (n >= shipped.Count || shipped[n] > day))
                    {
                        lateCount++;
                        maxLate = Math.Max(maxLate, day - due);
                    }
                }
                if (lateCount > 0) anyLate = true;
                bool alarm = lateCount >= 2 && maxLate >= 7;
                streak[offset] = alarm ? streak[offset] + 1 : 0;
                if (streak[offset] >= 2) voters++;
            }

            if (!opened && voters >= 3)
            {
                opened = true;
                events.Add(new(day, "提议核验"));
            }
            clear = !anyLate ? clear + 1 : 0;
            if (opened && clear >= 2)
            {
                events.Add(new(day, "撤回草案"));
                opened = false;
            }
        }
        return events.ToArray();
    }

    // --- GDD 05 War Merging Connected Components ---

    public static ConflictComponent[] MergeActiveConflicts(IEnumerable<ConflictNode> conflicts)
    {
        var groups = new List<(List<string> Wars, HashSet<string> Countries, HashSet<string> Areas)>();
        foreach (var w in conflicts.Where(c => c.Active))
        {
            var g = (
                Wars: new List<string> { w.Id },
                Countries: new HashSet<string>(w.Fighting, StringComparer.Ordinal),
                Areas: new HashSet<string>(w.Areas, StringComparer.Ordinal));

            for (int i = groups.Count - 1; i >= 0; i--)
            {
                var other = groups[i];
                if (!other.Countries.Any(c => g.Countries.Contains(c))) continue;
                groups.RemoveAt(i);
                g.Wars.AddRange(other.Wars);
                foreach (var c in other.Countries) g.Countries.Add(c);
                foreach (var a in other.Areas) g.Areas.Add(a);
            }
            groups.Add(g);
        }

        return groups.Select(g =>
        {
            var wars = g.Wars.Order(StringComparer.Ordinal).ToArray();
            var countries = g.Countries.Order(StringComparer.Ordinal).ToArray();
            var areas = g.Areas.Order(StringComparer.Ordinal).ToArray();
            return new ConflictComponent(wars, countries, areas, areas.Length >= 2 && countries.Length >= 4);
        })
        .OrderBy(c => c.Wars[0], StringComparer.Ordinal)
        .ToArray();
    }

    // --- GDD 05 Future Archive Entry Validity (never gated by calendar date!) ---

    public static ArchiveAssessment AssessArchive(HistoricalArchiveSpec spec, Dictionary<string, bool?> observations)
    {
        var absent = spec.UniquePremises.Where(k => observations.TryGetValue(k, out var v) && v == false).ToArray();
        if (absent.Length > 0)
        {
            return new(spec.Id, spec.Title, spec.OriginalDate, ArchiveValidity.PremiseVanished,
                ValidityLabel(ArchiveValidity.PremiseVanished), null, null,
                $"原前提已消失（{string.Join("、", absent)}），原历史事件不再重现；{spec.Summary}");
        }

        var unknown = spec.UniquePremises.Concat(spec.RequiredConditions)
            .Where(k => !observations.TryGetValue(k, out var v) || v == null).ToArray();
        var unmet = spec.RequiredConditions
            .Where(k => observations.TryGetValue(k, out var v) && v == false).ToArray();

        int total = 0, yes = 0, maybe = 0;
        foreach (var (k, w) in spec.ContextWeights)
        {
            total += w;
            if (observations.TryGetValue(k, out var v))
            {
                if (v == true) yes += w;
                else if (v == null) maybe += w;
            }
            else maybe += w;
        }

        int? minPct = total > 0 ? 100 * yes / total : null;
        int? maxPct = total > 0 ? 100 * (yes + maybe) / total : null;

        var state = unmet.Length > 0 ? ArchiveValidity.ConditionsIncomplete
            : unknown.Length > 0 ? ArchiveValidity.InsufficientIntel
            : minPct >= 75 ? ArchiveValidity.ContextSimilar
            : ArchiveValidity.OutcomeUncertain;

        string explain = state switch
        {
            ArchiveValidity.ContextSimilar => $"背景吻合度 {minPct}%–{maxPct}%，具备较高战略预警价值。{spec.Summary}",
            ArchiveValidity.ConditionsIncomplete => $"必要条件未齐（尚缺 {string.Join("、", unmet)}），局势可能改道。{spec.Summary}",
            ArchiveValidity.InsufficientIntel => $"关键情报不足（待核实 {string.Join("、", unknown)}），需加强驻外观察。",
            _ => $"当前吻合度 {minPct}%–{maxPct}%，历史走向已明显分化。{spec.Summary}"
        };

        return new(spec.Id, spec.Title, spec.OriginalDate, state, ValidityLabel(state), minPct, maxPct, explain);
    }

    // --- GDD 08 Combinatorial Goal Tree & Weighted Grading ---

    public static (int? ScorePermille, bool? Passed) GradeWeighted(
        double?[] values, int[] weights, double floor = 0.5, double target = 0.8)
    {
        if (values.Length != weights.Length || weights.Any(w => w < 0) || weights.Sum() <= 0)
            throw new ArgumentException("权重配置无效");

        double num = 0;
        int den = 0;
        bool allAboveFloor = true;
        for (int i = 0; i < values.Length; i++)
        {
            if (weights[i] == 0) continue;
            if (values[i] is not double v) return (null, null);
            num += weights[i] * v;
            den += weights[i];
            if (v + 1e-9 < floor) allAboveFloor = false;
        }

        double score = num / den;
        int permille = (int)Math.Round(score * 1000.0);
        return (permille, score + 1e-9 >= target && allAboveFloor);
    }

    public static bool? EvaluateGoalTree(GoalNode? node, Dictionary<string, double?> facts, VictoryMode mode)
    {
        if (mode == VictoryMode.Sandbox || node == null) return null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        double? Visit(GoalNode cur)
        {
            if (cur.LeafId != null)
            {
                if (!seen.Add(cur.LeafId))
                    throw new InvalidOperationException($"同一成果重复记入：{cur.LeafId}");
                return facts.TryGetValue(cur.LeafId, out var v) ? v : null;
            }
            var kids = cur.Children ?? [];
            var vals = kids.Select(Visit).ToArray();
            if (cur.Op == CombineOp.Weighted)
            {
                var (_, ok) = GradeWeighted(vals, cur.Weights ?? Enumerable.Repeat(1, vals.Length).ToArray());
                return ok is bool b ? (b ? 1.0 : 0.0) : null;
            }
            int k = cur.Op switch
            {
                CombineOp.All => vals.Length,
                CombineOp.Any => 1,
                CombineOp.AtLeastK => cur.K,
                _ => throw new ArgumentException("未知组合算子")
            };
            if (k < 1 || k > vals.Length) throw new ArgumentException("不合法的组合阈值 K");
            int yes = vals.Count(v => v is >= 0.999999);
            int unk = vals.Count(v => v == null);
            if (yes >= k) return 1.0;
            return yes + unk >= k ? null : 0.0;
        }

        var ans = Visit(node);
        return ans == null ? null : ans >= 0.999999;
    }

    // --- Unified Live Session Evaluation ---

    public static StrategySnapshot EvaluateSession(CampaignSession session, StrategyDirective? overrideDir = null)
    {
        var dir = overrideDir ?? session.StrategyDirective;
        var w = session.World;
        var dip = DiplomacyEngine.EvaluateSession(session);
        var mil = MilitaryEngine.EvaluateSession(session);
        var gov = IndustrySocietyEngine.EvaluateSession(session);

        // Live Butterfly Effect simulation seeded by session's disclosure posture & player overrides.
        var latestDisc = session.Disclosures.LastOrDefault();
        var bfShow = latestDisc?.Content ?? (w.Plan.Visit == Visit.Demonstration ? DisclosureContent.All : DisclosureContent.Fair);
        var bfStance = latestDisc?.Stance ?? (w.Plan.Visit == Visit.Talks ? DiplomaticStance.Pledge : DiplomaticStance.Neutral);
        var bf = SimulateButterflyEffect(new ButterflyConfig(
            Show: bfShow,
            Stance: bfStance,
            VerifyDay: dir.VerifyDayOverride,
            UkChairs: dir.UkChairsOverride));

        // Live H2 trade verification derived from S6-C active supply chain plan!
        var (_, supHist) = IndustrySocietyEngine.SimulateSupplyChain(gov.ActiveSupplyPlan);
        var tradeReviews = EvaluateTradeVerification(supHist, extensionDays: dir.TradeExtensionDays);

        // Live Future Historical Archives (6 signature 1936-1945 dossiers) — coupled with WorldMap & Theater!
        var wm = session.WorldMap;
        var gc = session.GrandCampaign;
        int worldPartners = WorldMapEngine.CountTradePartners(wm, dip);
        int worldWars = wm != null ? WorldMapEngine.GetAtWarNations(wm).Length : 0;
        int capturedForeign = wm != null
            ? WorldAtlas.Default.Regions.Count(r => r.OwnerCode != WorldMapEngine.PlayerNationCode
                && wm.RegionControllers.GetValueOrDefault(r.Id) == WorldMapEngine.PlayerNationCode)
            : 0;
        bool jpnHomeLost = wm != null && wm.RegionControllers.GetValueOrDefault("JPN_HOME") != "JPN";
        bool deiCaptured = wm != null && wm.RegionControllers.GetValueOrDefault("DEI_OIL") == WorldMapEngine.PlayerNationCode;
        bool seaBlockaded = (session.TheaterDirective.BlockedZones?.Length ?? 0) > 0;

        bool japanWary = dip.Powers.Single(p => p.Code == "JPN").Risk >= 55;
        bool eurUnilateral = bf.Decision == "unilateral";
        bool anyFutureLeaked = dip.ConfirmedFutureCount > 0 || (gc?.HasDecisionChoice("reveal_archive") ?? false);
        var archives = new ArchiveAssessment[]
        {
            AssessArchive(
                new("lugouqiao", "卢沟桥事变", "1937-07", ["华北旧式驻军格局"], ["边境武装接触"], new() { ["地区紧张"] = 60, ["误判风险"] = 40 },
                    "现代国防体系已于 1936 年元旦接管全境，旧战局条件不复存在，但可能转化为新型外交/海空对峙。"),
                new() { ["华北旧式驻军格局"] = false, ["边境武装接触"] = japanWary, ["地区紧张"] = japanWary }),
            AssessArchive(
                new("rhineland_review", "欧洲条约复审危机", "1936-03", ["欧洲凡尔赛体系"], ["英国议程空席"], new() { ["法方复审提案"] = 50, ["德方单边压力"] = 50 },
                    eurUnilateral ? "东亚问询挤占英方议席，德国已倾向单边行动。" : "英方保持欧陆复审承诺，欧洲存在通过谈判降温的空间。"),
                new() { ["欧洲凡尔赛体系"] = true, ["英国议程空席"] = !eurUnilateral, ["法方复审提案"] = true, ["德方单边压力"] = true }),
            AssessArchive(
                new("munich", "慕尼黑会议与捷克危机", "1938-09", ["中欧领土争端"], ["英法绥靖倾向"], new() { ["历史资料未披露"] = 60, ["欧洲重整军备"] = 40 },
                    anyFutureLeaked ? "未来档案已部分外流，英法正重新评估对德让步风险。" : "尚未向欧洲披露未来档案，欧陆仍沿自身矛盾演化。"),
                new() { ["中欧领土争端"] = true, ["英法绥靖倾向"] = !anyFutureLeaked, ["历史资料未披露"] = !anyFutureLeaked, ["欧洲重整军备"] = null }),
            AssessArchive(
                new("poland_1939", "波兰走廊与欧战爆发", "1939-09", ["欧陆多边互保"], ["德苏边界格局"], new() { ["德国单边升级"] = 60, ["苏联西顾空间"] = 40 },
                    "苏联远东压力与英国外交重心变化，会间接改写欧陆危机节奏。"),
                new() { ["欧陆多边互保"] = true, ["德苏边界格局"] = null, ["德国单边升级"] = eurUnilateral, ["苏联西顾空间"] = true }),
            AssessArchive(
                new("pacific_1941", "太平洋海运与油料封锁", "1941-12", ["日本南进能源需求"], ["美日东亚对抗"], new() { ["日本高警戒"] = 50, ["海运封锁风险"] = 50 },
                    jpnHomeLost || deiCaptured
                        ? "西太平洋海权格局已被彻底改写，原历史南进油料争夺前提不复存在。"
                        : "现代中国的油气需求与远洋护航已改变日本与英美对太平洋航线的算计。"),
                new()
                {
                    ["日本南进能源需求"] = !(jpnHomeLost || deiCaptured),
                    ["美日东亚对抗"] = japanWary && !jpnHomeLost ? true : null,
                    ["日本高警戒"] = japanWary && !jpnHomeLost,
                    ["海运封锁风险"] = seaBlockaded || dip.Coalition.Stage >= CoalitionStage.TradeRestrictions
                }),
            AssessArchive(
                new("postwar_order", "战后国际组织重建", "1945-10", ["全球性秩序真空"], ["多国经济协定"], new() { ["中国工业主导"] = 50, ["多边互惠合作"] = 50 },
                    "可能提前演化出以现代中国工业与标准为核心的多极国际合作架构。"),
                new() { ["全球性秩序真空"] = false, ["多国经济协定"] = worldPartners >= 3 })
        };

        // Live 6-Axis Strategic Scores (0..100%) — couples dynamically with GrandCampaign & WorldMap!
        int sowPct = w.Day >= session.Scenario.Rules.SowDay
            ? 100 * w.Planted / Math.Max(1, session.Scenario.Rules.FarmDemand)
            : 100;
        int selfRel, peace, indPow, econHeg, globPow, shared;
        string[] evidences;
        if (gc is { Active: true })
        {
            selfRel = Math.Clamp((gc.TotalShortageDays == 0 ? 45 : Math.Max(10, 45 - gc.TotalShortageDays / 20)) + gc.HouseholdCoveragePct * 55 / 100, 0, 100);
            peace = Math.Clamp((gc.CoalitionStageIndex <= (int)CoalitionStage.JointProposal ? 55 : Math.Max(10, 55 - gc.CoalitionStageIndex * 6)) + (bf.Decision != "unilateral" ? 25 : 0) + Math.Max(0, 20 - Math.Max(0, gc.Crisis - 20) / 2) - worldWars * 12, 0, 100);
            indPow = Math.Clamp((gc.SubstitutionComplete ? 55 : gc.DomesticSubstitutionProgress / 2) + Math.Min(35, gc.ControlUnits / 6) + (gc.Goods >= 1000 ? 10 : 5), 0, 100);
            econHeg = Math.Clamp(worldPartners * 9 + Math.Min(35, gc.Treasury / 2500) + (gc.Trust >= 60 ? 15 : 5), 0, 100);
            globPow = Math.Clamp(gc.MilitaryReadinessPct * 55 / 100 + mil.TenDayWargame.HeldCount * 10 + (gc.Fuel >= 3000 ? 10 : 0) + Math.Min(15, capturedForeign * 4), 0, 100);
            shared = Math.Clamp(gc.SatisfactionPermille / 120 + (gc.CoalitionStageIndex <= (int)CoalitionStage.InformationSharing ? 20 : 5) - worldWars * 8, 0, 100);
            evidences =
            [
                $"大战略 {gc.Date.Year} · {GrandSupplyRecord.Read(w, gc).Breakdown} · 百户覆盖 {gc.HouseholdCoveragePct}%",
                $"联署阶梯 {gc.CoalitionStageIndex} · 交战 {worldWars} 国 · {gc.WorldOrderTitle}",
                $"国产替代 {gc.DomesticSubstitutionProgress}% · 备件 {gc.ControlUnits} · 工业品 {gc.Goods:N0}",
                $"财政 {gc.Treasury:N0} · 合作国 {worldPartners} · 信任 {gc.Trust}",
                $"战备 {gc.MilitaryReadinessPct}% · 实控外区 {capturedForeign} · 防线 {mil.TenDayWargame.HeldCount}/3",
                $"满意度 {gc.Satisfaction:F1} · 立场 {DiplomacyEngine.StanceLabel(bfStance)}"
            ];
        }
        else
        {
            selfRel = Math.Clamp((w.TotalFuelGap == 0 ? 50 : 15) + gov.City.Sold * 50 / 9000, 0, 100);
            peace = Math.Clamp((dip.Coalition.Stage <= CoalitionStage.JointProposal ? 55 : 20) + (bf.Decision != "unilateral" ? 25 : 0) + Math.Max(0, 20 - Math.Max(0, w.Crisis - 25) / 2) - worldWars * 12, 0, 100);
            indPow = Math.Clamp(gov.Supply.TotalJobs * 45 / 540 + gov.Supply.DeliveredOrders * 40 / 60 + (gov.City.PowerLoss == 0 ? 15 : 0), 0, 100);
            econHeg = Math.Clamp(worldPartners * 10 + (tradeReviews.Length == 0 ? 25 : 10) + (w.Trust >= 60 ? 15 : 5), 0, 100);
            globPow = Math.Clamp(mil.TenDayWargame.HeldCount * 22 + mil.Schedule.CompletedCount * 30 / Math.Max(1, mil.Schedule.TotalJobs) + Math.Min(12, capturedForeign * 4), 0, 100);
            shared = Math.Clamp((w.Rescued ? 30 : 15) + (dip.Coalition.Stage <= CoalitionStage.InformationSharing ? 25 : 10) + (bfStance == DiplomaticStance.Pledge ? 25 : 10) + sowPct / 5 - worldWars * 8, 0, 100);
            evidences =
            [
                w.TotalFuelGap == 0 ? $"零断供 · 百户采购 {gov.City.Sold:N0}/9,000" : $"累计缺油 {w.TotalFuelGap:N0} · 百户 {gov.City.Sold:N0}",
                $"{dip.Coalition.StageLabel} · 欧洲{(bf.Decision == "talks" ? "走向谈判" : bf.Decision == "unilateral" ? "单边行动" : "观望")}",
                $"运力 {gov.Supply.TotalJobs}/540 · 订单 {gov.Supply.DeliveredOrders}/60",
                $"商谈合作 {worldPartners} 国 · 核验预警 {tradeReviews.Length} 次",
                $"十日防线 {mil.TenDayWargame.HeldCount}/3 · 多线排班 {mil.Schedule.CompletedCount}/{mil.Schedule.TotalJobs}",
                $"{(w.Rescued ? "已实施人道救援" : "民船接力")} · 立场 {DiplomacyEngine.StanceLabel(bfStance)}"
            ];
        }

        int[] weights = dir.EffectiveWeights;
        int[] rawScores = [selfRel, peace, indPow, econHeg, globPow, shared];

        var axes = new AxisStanding[6];
        for (int i = 0; i < 6; i++)
            axes[i] = new(AxisCatalog[i].Axis, AxisCatalog[i].Name, rawScores[i], weights[i], evidences[i]);

        var (permille, weightedOk) = GradeWeighted(rawScores.Select(s => (double?)(s / 100.0)).ToArray(), weights);
        int weightedPct = (permille ?? 0) / 10;
        bool floorMet = axes.Where(a => a.Weight > 0).All(a => a.ScorePercent >= 50);
        bool? overall = dir.Mode == VictoryMode.Sandbox ? null : weightedOk;

        string verdict = dir.Mode == VictoryMode.Sandbox
            ? $"完全自由沙盒模式：已关闭胜负评分、强制失败与 1949 时限，当前六维参考均分 {weightedPct}%。"
            : overall == true
                ? $"战略愿景「{dir.VisionTitle}」达标（加权 {weightedPct}% ≥ 80%，且全部加权方向 ≥ 50% 底线）。"
                : !floorMet
                    ? $"战略愿景「{dir.VisionTitle}」未达底线（加权 {weightedPct}%，存在加权方向低于 50% 红线）。"
                    : $"战略愿景「{dir.VisionTitle}」推进中（加权 {weightedPct}% / 目标 80%）；可在动态战役中调整权重。";

        string briefing = dir.Mode == VictoryMode.Sandbox
            ? "白泽与麒麟联合简报：当前已进入完全自由沙盒模式，历史档案馆继续实时追踪世界因果演化，胜负判定与失败红线均已解除。"
            : $"白泽汇报：6 份未来档案中 {archives.Count(a => a.Validity == ArchiveValidity.PremiseVanished)} 份原前提已消失；麒麟汇报：「{dir.VisionTitle}」当前加权评分 {weightedPct}%（{ModeLabel(dir.Mode)}）。";

        return new StrategySnapshot(
            w.Day, dir, bf, tradeReviews, archives, axes,
            weightedPct, floorMet, overall, verdict, briefing);
    }

    private static string ResolveAudienceCode(string audience)
    {
        if (int.TryParse(audience, out int idx) && idx >= 0 && idx < DiplomacyEngine.Powers.Length)
            return DiplomacyEngine.Powers[idx].Code;
        return audience;
    }
}
