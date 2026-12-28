namespace Tide.Sim;

public enum DisclosureContent
{
    None,
    BatchReceipt,
    Fair,
    Fleet,
    Archive,
    All
}

public enum DiplomaticStance
{
    Pledge,
    Neutral,
    Exclusion,
    Rupture
}

public enum CoalitionStage
{
    None = 0,
    InformationSharing = 1,
    JointProposal = 2,
    CommonNote = 3,
    TradeRestrictions = 4,
    DefensePact = 5,
    InterventionApproved = 6,
    JointAction = 7
}

public enum DisclosurePolicyPreset
{
    CautiousContact,
    TargetedTrade,
    LimitedDeterrence,
    WarningCooperation,
    OpenAid
}

public sealed record PowerProfile(
    string Code,
    string Name,
    int RegionalStake,
    int TradeInterest,
    int PoliticalCost,
    string FocusSummary);

public sealed record DisclosureWorldDelta(
    int TensionDelta,
    Dictionary<string, int> OpinionDeltas,
    Dictionary<string, int> ThreatDeltas);

public sealed record DisclosurePlan(
    string Id,
    string Title,
    int Day,
    DisclosureContent Content,
    DiplomaticStance Stance,
    string[] Audience,
    bool IsWorld = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    DisclosureWorldDelta? AppliedWorldDelta = null);

public sealed record ExposureVector(int A, int E, int M, int F, int L)
{
    public int this[int index] => index switch
    {
        0 => A,
        1 => E,
        2 => M,
        3 => F,
        4 => L,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public ExposureVector Scale(int numerator, int denominator) => new(
        A * numerator / denominator,
        E * numerator / denominator,
        M * numerator / denominator,
        F * numerator / denominator,
        L * numerator / denominator);
}

public sealed record EvidenceReport(
    int ArrivalDay,
    string RootSource,
    ExposureVector Values,
    string Label);

public sealed record DomesticFactions(
    int Executive,
    int Security,
    int Business,
    int Public);

public sealed record PowerState(
    string Code,
    string Name,
    ExposureVector Exposure,
    int Risk,
    int Trade,
    int Vote,
    bool Ready,
    int SupportStreak,
    bool CoalitionEligible,
    string ActionLabel,
    DomesticFactions Factions);

public sealed record CoalitionStatus(
    CoalitionStage Stage,
    string StageLabel,
    int? FirstThresholdDay,
    string[] EligiblePowers,
    string[] PactPowers,
    string[] ActionPowers,
    string Summary);

public sealed record CharterOffer(
    string PowerCode,
    bool SameText,
    bool Acceptable,
    bool Mandate,
    bool Channel,
    bool Veto,
    bool Defense,
    bool Deposit,
    bool Incident,
    bool Consulted,
    bool WarVote,
    bool Ceasefire,
    bool Route,
    bool Reserve);

public sealed record CharterOutcome(
    string[] Signed,
    string[] DefensePact,
    string[] AtWar,
    string[] Dispatched);

public sealed record DiplomacySnapshot(
    int Day,
    PowerState[] Powers,
    CoalitionStatus Coalition,
    DisclosurePlan[] PlannedDisclosures,
    int ConfirmedAnomalyCount,
    int ConfirmedIndustryCount,
    int ConfirmedMilitaryCount,
    int ConfirmedFutureCount,
    int TradePartnersCount,
    string AdvisorNote);

public sealed record DiplomacyForecast(
    int BaseDay,
    int EndDay,
    DiplomacySnapshot Baseline,
    DiplomacySnapshot Draft,
    string Summary);

/// <summary>
/// Pure-simulation 7-nation diplomatic reaction, 5-dimension exposure (A/E/M/F/L),
/// source-deduplicated intelligence propagation, domestic 4-faction weighting,
/// and 7-stage coalition escalation engine (GDD 03 &amp; GDD 06).
/// </summary>
public static class DiplomacyEngine
{
    public static readonly PowerProfile[] Powers =
    [
        new("JPN", "日本", 30, 8,  4, "东亚前沿安全与陆海军动向"),
        new("SOV", "苏联", 26, 12, 4, "北疆稳定与远东铁路警觉"),
        new("GBR", "英国", 22, 18, 3, "远东海运航线与工业商贸"),
        new("USA", "美国", 16, 22, 6, "工业采购、中立倾向与太平洋利益"),
        new("FRA", "法国", 14, 14, 4, "东南亚殖民安全与欧陆牵制"),
        new("GER", "德国", 12, 20, 3, "现代机床设备与原料技术合作"),
        new("ITA", "意大利", 10, 10, 5, "地中海格局与外交观望")
    ];

    public static PowerProfile Profile(string code) =>
        Powers.Single(p => p.Code == code);

    public static ExposureVector DisplayPayload(DisclosureContent content) => content switch
    {
        DisclosureContent.None => new(0, 0, 0, 0, 0),
        DisclosureContent.BatchReceipt => new(35, 88, 0, 0, 12),
        DisclosureContent.Fair => new(75, 88, 0, 0, 25),
        DisclosureContent.Fleet => new(65, 22, 92, 0, 0),
        DisclosureContent.Archive => new(85, 20, 0, 80, 0),
        DisclosureContent.All => new(90, 85, 92, 78, 55),
        _ => new(0, 0, 0, 0, 0)
    };

    public static DisclosurePlan BuildPresetPlan(DisclosurePolicyPreset preset, int day, string id) => preset switch
    {
        DisclosurePolicyPreset.CautiousContact => new(
            id, "谨慎接触 · 限范围核验", day, DisclosureContent.BatchReceipt, DiplomaticStance.Pledge, ["GBR"]),
        DisclosurePolicyPreset.TargetedTrade => new(
            id, "定向贸易 · 英美批次验收单", day, DisclosureContent.BatchReceipt, DiplomaticStance.Pledge, ["GBR", "USA"]),
        DisclosurePolicyPreset.LimitedDeterrence => new(
            id, "有限威慑 · 东亚防务展示", day, DisclosureContent.Fleet, DiplomaticStance.Neutral, ["JPN", "GBR", "USA"]),
        DisclosurePolicyPreset.WarningCooperation => new(
            id, "预警合作 · 定向档案通报", day, DisclosureContent.Archive, DiplomaticStance.Pledge, ["GBR", "USA", "FRA"]),
        DisclosurePolicyPreset.OpenAid => new(
            id, "开放援建 · 全球民用工业展", day, DisclosureContent.Fair, DiplomaticStance.Pledge, [], IsWorld: true),
        _ => new(id, "中性展示", day, DisclosureContent.Fair, DiplomaticStance.Neutral, ["GBR", "USA"])
    };

    public static string StageLabel(CoalitionStage stage) => stage switch
    {
        CoalitionStage.None => "各行其是",
        CoalitionStage.InformationSharing => "1·互通消息",
        CoalitionStage.JointProposal => "2·联合提案",
        CoalitionStage.CommonNote => "3·共同照会",
        CoalitionStage.TradeRestrictions => "4·联合限制",
        CoalitionStage.DefensePact => "5·防务协定",
        CoalitionStage.InterventionApproved => "6·批准介入",
        CoalitionStage.JointAction => "7·联合行动",
        _ => "未知"
    };

    public static string ContentLabel(DisclosureContent c) => c switch
    {
        DisclosureContent.None => "暂不公开",
        DisclosureContent.BatchReceipt => "批次验收单",
        DisclosureContent.Fair => "民用工业展",
        DisclosureContent.Fleet => "现代舰队展示",
        DisclosureContent.Archive => "未来历史档案",
        DisclosureContent.All => "全维度综合公开",
        _ => "未知"
    };

    public static string StanceLabel(DiplomaticStance s) => s switch
    {
        DiplomaticStance.Pledge => "互惠通航承诺",
        DiplomaticStance.Neutral => "中性克制",
        DiplomaticStance.Exclusion => "排他限行",
        DiplomaticStance.Rupture => "强硬决裂",
        _ => "未知"
    };

    /// <summary>
    /// Deduplicated multi-source confidence aggregation: a + floor(b/2) + floor(c/4), clipped to [0, 100].
    /// Multiple reprints sharing the same RootSource only take the strongest single reading.
    /// </summary>
    public static int Confidence(IEnumerable<EvidenceReport> reports, int fieldIndex, int day)
    {
        var byRoot = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in reports)
        {
            if (r.ArrivalDay > day) continue;
            int v = r.Values[fieldIndex];
            if (!byRoot.TryGetValue(r.RootSource, out int prev) || v > prev)
                byRoot[r.RootSource] = v;
        }
        var top = byRoot.Values.OrderByDescending(x => x).ToArray();
        int a = top.Length > 0 ? top[0] : 0;
        int b = top.Length > 1 ? top[1] : 0;
        int c = top.Length > 2 ? top[2] : 0;
        return Clip(a + b / 2 + c / 4);
    }

    public static ExposureVector AggregateExposure(IEnumerable<EvidenceReport> reports, int day) => new(
        Confidence(reports, 0, day),
        Confidence(reports, 1, day),
        Confidence(reports, 2, day),
        Confidence(reports, 3, day),
        Confidence(reports, 4, day));

    /// <summary>
    /// Evaluates the live 7-nation diplomatic state directly from a CampaignSession's actual
    /// executed choices, scheduled disclosures, and current day (or any target day).
    /// </summary>
    public static DiplomacySnapshot EvaluateSession(CampaignSession session, int? targetDay = null,
        IEnumerable<DisclosurePlan>? extraDisclosures = null)
    {
        bool inGrand = session.GrandCampaign is { Active: true } && session.InContinuation;
        int rawDay = targetDay ?? (inGrand ? session.StrategicDay : session.World.Day);
        int evalDay = inGrand
            ? Math.Max(0, rawDay)
            : Math.Clamp(rawDay, 0, session.Scenario.Duration);
        var plan = session.World.Plan;
        var allDisclosures = session.Disclosures
            .Concat(extraDisclosures ?? [])
            .OrderBy(d => d.Day)
            .ToArray();

        int trust = inGrand ? session.GrandCampaign!.Trust : session.World.Trust;
        int crisis = inGrand ? session.GrandCampaign!.Crisis : session.World.Crisis;

        var snap = EvaluateCore(
            evalDay,
            allDisclosures,
            includeCampaignSignals: true,
            plan: plan,
            trust: trust,
            crisis: crisis,
            unauthorizedForward: null);

        return extraDisclosures == null && session.WorldMap != null
            ? MergeWorldMapIntoDiplomacy(snap, session.WorldMap)
            : snap;
    }

    private static DiplomacySnapshot MergeWorldMapIntoDiplomacy(DiplomacySnapshot snap, WorldMapState wm)
    {
        bool anyWorldActivity = wm.NationRelations.Values.Any(v => v is WorldDiplomaticStatus.AtWar or WorldDiplomaticStatus.Embargoed or WorldDiplomaticStatus.TradePartner)
            || (wm.CoalitionMembers?.Length ?? 0) > 0
            || wm.WorldTension > 10;
        if (!anyWorldActivity) return snap;

        var atlas = WorldAtlas.Default;
        var updated = new PowerState[snap.Powers.Length];
        for (int i = 0; i < snap.Powers.Length; i++)
        {
            var p = snap.Powers[i];
            int regionsLeft = wm.RegionControllers.Values.Count(v => v == p.Code);
            var status = wm.NationRelations.GetValueOrDefault(p.Code, WorldDiplomaticStatus.Neutral);
            int threat = wm.NationThreat?.GetValueOrDefault(p.Code, 0) ?? 0;

            if (regionsLeft == 0 && atlas.FindNation(p.Code) != null)
            {
                updated[i] = p with { Risk = 0, Trade = 0, Vote = 0, Ready = false, CoalitionEligible = false, ActionLabel = "已失实控" };
            }
            else if (status == WorldDiplomaticStatus.AtWar)
            {
                var exp = p.Exposure with { A = Math.Max(p.Exposure.A, 95), M = Math.Max(p.Exposure.M, 95) };
                updated[i] = p with { Exposure = exp, Risk = Math.Max(p.Risk, 90), Trade = 0, Vote = Math.Max(p.Vote, 85), Ready = true, CoalitionEligible = true, ActionLabel = "正式交战" };
            }
            else if (status == WorldDiplomaticStatus.Embargoed)
            {
                int r = Clip(Math.Max(p.Risk, 55 + threat / 3));
                int t = Math.Max(0, p.Trade - 25);
                bool inCoal = wm.CoalitionMembers?.Contains(p.Code, StringComparer.Ordinal) == true;
                updated[i] = p with { Risk = r, Trade = t, Vote = Clip(r - t / 5), Ready = inCoal || p.Ready, CoalitionEligible = inCoal || p.CoalitionEligible, ActionLabel = inCoal ? "联防禁运" : "贸易禁运" };
            }
            else if (status == WorldDiplomaticStatus.TradePartner)
            {
                int r = Math.Max(0, p.Risk - 8);
                int t = Clip(p.Trade + 15);
                updated[i] = p with { Risk = r, Trade = t, Vote = Clip(r - t / 5), ActionLabel = "商谈合作" };
            }
            else
            {
                updated[i] = p;
            }
        }

        var coalition = ComputeCoalitionStatus(snap.Day, updated, snap.Coalition.FirstThresholdDay, snap.PlannedDisclosures);
        if (updated.Any(p => p.ActionLabel == "正式交战") && coalition.Stage < CoalitionStage.DefensePact)
            coalition = coalition with { Stage = CoalitionStage.DefensePact, StageLabel = StageLabel(CoalitionStage.DefensePact) };
        int anom = updated.Count(p => p.Exposure.A >= 60);
        int ind = updated.Count(p => p.Exposure.E >= 60);
        int mil = updated.Count(p => p.Exposure.M >= 60);
        int fut = updated.Count(p => p.Exposure.F >= 60);
        int partners = updated.Count(p => p.ActionLabel == "商谈合作");
        string note = BuildQingniaoNote(updated, coalition, ind, mil, partners);
        return snap with
        {
            Powers = updated,
            Coalition = coalition,
            ConfirmedAnomalyCount = anom,
            ConfirmedIndustryCount = ind,
            ConfirmedMilitaryCount = mil,
            ConfirmedFutureCount = fut,
            TradePartnersCount = partners,
            AdvisorNote = note
        };
    }

    /// <summary>
    /// Exact standalone reference evaluation matching GDD 03 checks/diplomacy.js and GDD 06 checks/intelligence.js
    /// (without campaign milestone overrides, for deterministic rule verification).
    /// </summary>
    public static DiplomacySnapshot SimulateReference(
        DisclosurePlan plan,
        int endDay = 42,
        (string TargetPower, int ForwardDay)? unauthorizedForward = null)
    {
        return EvaluateCore(
            endDay,
            plan.Content == DisclosureContent.None ? [] : [plan],
            includeCampaignSignals: false,
            plan: null,
            trust: 50,
            crisis: 25,
            unauthorizedForward: unauthorizedForward);
    }

    public static DiplomacyForecast ForecastDisclosure(
        CampaignSession session,
        DisclosurePlan? draftPlan,
        int horizonDays)
    {
        bool inGrand = session.GrandCampaign is { Active: true } && session.InContinuation;
        int baseDay = inGrand ? session.StrategicDay : session.World.Day;
        int endDay = inGrand
            ? Math.Max(baseDay + 1, baseDay + horizonDays)
            : Math.Min(session.Scenario.Duration, Math.Max(baseDay + 1, baseDay + horizonDays));
        var baseline = EvaluateSession(session, endDay);
        var draft = draftPlan == null || draftPlan.Content == DisclosureContent.None
            ? baseline
            : EvaluateSession(session, endDay, [draftPlan]);

        int deltaElig = draft.Coalition.EligiblePowers.Length - baseline.Coalition.EligiblePowers.Length;
        int deltaInd = draft.ConfirmedIndustryCount - baseline.ConfirmedIndustryCount;
        int deltaMil = draft.ConfirmedMilitaryCount - baseline.ConfirmedMilitaryCount;
        int deltaTrade = draft.TradePartnersCount - baseline.TradePartnersCount;

        string summary = draftPlan == null || draftPlan.Content == DisclosureContent.None
            ? "未新增公开计划，各国按自然泄露节奏演化。"
            : deltaElig > 0
                ? $"警报：联署倾向国增加 {deltaElig} 国（{baseline.Coalition.StageLabel} → {draft.Coalition.StageLabel}），建议附加互惠承诺或缩小范围。"
                : deltaElig < 0
                    ? $"缓和：联署倾向国减少 {-deltaElig} 国，成功稳住地区格局（商谈合作国 {draft.TradePartnersCount}）。"
                    : deltaInd > 0 && deltaMil == 0
                        ? $"稳健：新增 {deltaInd} 国确认中国工业能力，商谈合作 {draft.TradePartnersCount} 国，且未触发军力警报。"
                        : $"变化：工业采信 {deltaInd:+0;-0;0}、军力采信 {deltaMil:+0;-0;0}、合作意愿 {deltaTrade:+0;-0;0}。";

        return new DiplomacyForecast(baseDay, endDay, baseline, draft, summary);
    }

    /// <summary>
    /// Separate-stage coalition charter voting matching checks/diplomacy.js charter():
    /// signing (>=3 unique mandates) -> defense pact (>=2 deposited) -> war authorization -> dispatch.
    /// </summary>
    public static CharterOutcome EvaluateCharter(DiplomacySnapshot snapshot, IEnumerable<CharterOffer> offers)
    {
        var eligibleSet = snapshot.Coalition.EligiblePowers.ToHashSet(StringComparer.Ordinal);
        var unique = new Dictionary<string, CharterOffer>(StringComparer.Ordinal);
        foreach (var o in offers)
        {
            if (!eligibleSet.Contains(o.PowerCode)) continue;
            if (!o.SameText || !o.Acceptable || !o.Mandate || !o.Channel || o.Veto) continue;
            unique[o.PowerCode] = o;
        }
        if (unique.Count < 3)
            return new([], [], [], []);

        var signed = unique.Keys.ToArray();
        var ratified = unique.Values.Where(o => o.Defense && o.Deposit).ToArray();
        var pact = ratified.Length >= 2 ? ratified : [];
        var atWar = pact.Where(o => o.Incident && o.Consulted && o.WarVote && !o.Ceasefire).ToArray();
        var dispatched = atWar.Where(o => o.Route && o.Reserve).ToArray();

        return new(
            signed,
            pact.Select(o => o.PowerCode).ToArray(),
            atWar.Select(o => o.PowerCode).ToArray(),
            dispatched.Select(o => o.PowerCode).ToArray());
    }

    private static DiplomacySnapshot EvaluateCore(
        int evalDay,
        DisclosurePlan[] disclosures,
        bool includeCampaignSignals,
        Plan? plan,
        int trust,
        int crisis,
        (string TargetPower, int ForwardDay)? unauthorizedForward)
    {
        int[] streaks = new int[Powers.Length];
        int? firstThreshold = null;
        var weeklyEligible = new List<string>();

        for (int weekDay = 7; weekDay <= evalDay; weekDay += 7)
        {
            weeklyEligible.Clear();
            for (int i = 0; i < Powers.Length; i++)
            {
                var st = ScorePower(i, weekDay, disclosures, includeCampaignSignals, plan, trust, crisis, unauthorizedForward, streaks[i], false);
                streaks[i] = st.Ready ? streaks[i] + 1 : 0;
                if (streaks[i] >= 2) weeklyEligible.Add(Powers[i].Code);
            }
            if (weeklyEligible.Count >= 3 && firstThreshold == null)
                firstThreshold = weekDay;
        }

        var eligibleSet = weeklyEligible.ToHashSet(StringComparer.Ordinal);
        var powerStates = new PowerState[Powers.Length];
        for (int i = 0; i < Powers.Length; i++)
        {
            powerStates[i] = ScorePower(i, evalDay, disclosures, includeCampaignSignals, plan, trust, crisis,
                unauthorizedForward, streaks[i], eligibleSet.Contains(Powers[i].Code));
        }

        var coalition = ComputeCoalitionStatus(evalDay, powerStates, firstThreshold, disclosures);
        int anom = powerStates.Count(p => p.Exposure.A >= 60);
        int ind = powerStates.Count(p => p.Exposure.E >= 60);
        int mil = powerStates.Count(p => p.Exposure.M >= 60);
        int fut = powerStates.Count(p => p.Exposure.F >= 60);
        int partners = powerStates.Count(p => p.ActionLabel == "商谈合作");

        string advisorNote = BuildQingniaoNote(powerStates, coalition, ind, mil, partners);
        return new DiplomacySnapshot(
            evalDay, powerStates, coalition, disclosures,
            anom, ind, mil, fut, partners, advisorNote);
    }

    private static PowerState ScorePower(
        int idx,
        int day,
        DisclosurePlan[] disclosures,
        bool includeCampaignSignals,
        Plan? plan,
        int trust,
        int crisis,
        (string TargetPower, int ForwardDay)? unauthorizedForward,
        int streak,
        bool coalitionEligible)
    {
        var profile = Powers[idx];
        var reports = BuildReportsFor(idx, disclosures, includeCampaignSignals, plan, unauthorizedForward);
        var exp = AggregateExposure(reports, day);

        // Determine active diplomatic stance at this day.
        var stance = ResolveStance(day, disclosures, includeCampaignSignals, plan);
        int riskShift = stance switch
        {
            DiplomaticStance.Pledge => -18,
            DiplomaticStance.Neutral => 0,
            DiplomaticStance.Exclusion => 12,
            DiplomaticStance.Rupture => 30,
            _ => 0
        };
        int tradeShift = stance switch
        {
            DiplomaticStance.Pledge => 12,
            DiplomaticStance.Neutral => 0,
            DiplomaticStance.Exclusion => -10,
            DiplomaticStance.Rupture => -25,
            _ => 0
        };

        // In live campaign mode, reflect dynamic crisis/trust feedback modestly without breaking reference math.
        if (includeCampaignSignals)
        {
            riskShift += (crisis - 25) / 4;
            tradeShift += (trust - 50) / 5;
        }

        int risk = Clip(profile.RegionalStake + (42 * exp.M + 12 * exp.E + 10 * exp.F + 8 * exp.L) / 100 + riskShift);
        int trade = Clip(profile.TradeInterest + (55 * exp.E + 15 * exp.L) / 100 + tradeShift);
        int vote = Clip(risk - profile.PoliticalCost - trade / 5);
        bool ready = exp.A >= 60 && vote >= 60;

        string action = exp.A < 30 ? "未获悉"
            : exp.A < 60 ? "派员核实"
            : ready ? "支持联署"
            : trade >= 50 ? "商谈合作"
            : risk >= 45 ? "要求保证"
            : "保持接触";

        // 4 domestic political forces (GDD 03 §6): Executive, Security, Business, Public.
        int security = Clip(profile.RegionalStake + exp.M * 65 / 100 + Math.Max(0, riskShift));
        int business = trade;
        int executive = Clip((risk * 55 + (100 - trade) * 25 + 20 * (100 - profile.PoliticalCost * 8)) / 100);
        int pub = Clip(28 + exp.A / 3 + exp.F / 4 - Math.Max(0, tradeShift));

        return new PowerState(
            profile.Code, profile.Name, exp, risk, trade, vote, ready,
            streak, coalitionEligible, action, new DomesticFactions(executive, security, business, pub));
    }

    private static List<EvidenceReport> BuildReportsFor(
        int powerIdx,
        DisclosurePlan[] disclosures,
        bool includeCampaignSignals,
        Plan? plan,
        (string TargetPower, int ForwardDay)? unauthorizedForward)
    {
        var code = Powers[powerIdx].Code;
        var list = new List<EvidenceReport>
        {
            new(4,  "border", new(32, 0,  0, 0,  0), "边境电讯异常"),
            new(12, "ship",   new(42, 18, 0, 0,  8), "商船抵港观察"),
            new(21, "goods",  new(36, 30, 0, 0, 12), "现代制成品流入"),
            new(35, "port",   new(40, 30, 0, 0, 18), "上海港务吞吐报告")
        };

        // Neighboring powers (Japan, USSR) detect border anomaly on Day 1.
        if (powerIdx < 2)
            list.Add(new(1, "border", new(72, 0, 0, 0, 0), "前线哨站直接目击"));

        if (includeCampaignSignals && plan != null)
        {
            if (plan.Interview)
                list.Add(new(2, "interview_d1", new(46, 20, 0, 0, 6), "客轮旅客专访报道"));

            if (plan.Visit == Visit.Observers)
                list.Add(new(8, "visit_d7", new(62, 68, 12, 0, 14), "外事观察团简报"));
            else if (plan.Visit == Visit.Talks)
                list.Add(new(8, "visit_d7", new(52, 42, 22, 0, 8), "双边外交会谈纪要"));
            else if (plan.Visit == Visit.Demonstration)
                list.Add(new(8, "visit_d7", new(65, 22, 92, 0, 0), "东海军事展示公报"));

            if (plan.Contract == "port")
                list.Add(new(31, "contract_d30", new(48, 44, 0, 0, 28), "海外油港扩建协议"));
            else if (plan.Contract == "rail")
                list.Add(new(31, "contract_d30", new(44, 52, 0, 0, 10), "华东电气化铁路改造"));

            if (plan.Escort)
            {
                bool closeObserver = code is "JPN" or "GBR" or "USA";
                list.Add(new(33, "escort_d32",
                    closeObserver ? new(58, 22, 76, 0, 16) : new(36, 14, 48, 0, 10),
                    "现代护航编队远海目击"));
            }
        }

        for (int idx = 0; idx < disclosures.Length; idx++)
        {
            var dp = disclosures[idx];
            if (dp.Content == DisclosureContent.None) continue;
            string root = disclosures.Length == 1 ? "visit" : $"disclosure_{dp.Id}";
            bool invited = dp.IsWorld || dp.Audience.Contains(code, StringComparer.Ordinal);
            var payload = DisplayPayload(dp.Content);

            if (dp.Content == DisclosureContent.BatchReceipt)
            {
                // GDD 06 N1b: invited buyers receive full batch certificate; uninvited see brief press note only.
                if (invited)
                    list.Add(new(dp.Day + 1, root, payload, $"定向验收单：{dp.Title}"));
                else
                    list.Add(new(dp.Day + 9, root, new(10, 18, 0, 0, 0), $"交货简讯：{dp.Title}"));

                if (unauthorizedForward is { } fwd && fwd.TargetPower == code && !invited)
                    list.Add(new(fwd.ForwardDay, root, payload, "越权转交验收单副本"));
            }
            else
            {
                list.Add(new(
                    dp.Day + (invited ? 1 : 9),
                    root,
                    invited ? payload : payload.Scale(45, 100),
                    invited ? $"受邀直击：{dp.Title}" : $"报刊转述：{dp.Title}"));
                list.Add(new(
                    dp.Day + 13,
                    root,
                    payload.Scale(30, 100),
                    $"外电续报：{dp.Title}"));
            }
        }

        return list;
    }

    private static DiplomaticStance ResolveStance(
        int day,
        DisclosurePlan[] disclosures,
        bool includeCampaignSignals,
        Plan? plan)
    {
        // Latest active player disclosure stance takes precedence after its day+1.
        for (int i = disclosures.Length - 1; i >= 0; i--)
        {
            if (day >= disclosures[i].Day + 1)
                return disclosures[i].Stance;
        }
        if (includeCampaignSignals && plan != null && day >= 8)
        {
            return plan.Visit switch
            {
                Visit.Demonstration => DiplomaticStance.Exclusion,
                Visit.Talks => DiplomaticStance.Pledge,
                _ => DiplomaticStance.Neutral
            };
        }
        return DiplomaticStance.Neutral;
    }

    private static CoalitionStatus ComputeCoalitionStatus(
        int day,
        PowerState[] powers,
        int? firstThreshold,
        DisclosurePlan[] disclosures)
    {
        var eligible = powers.Where(p => p.CoalitionEligible).Select(p => p.Code).ToArray();
        var highRisk = powers.Where(p => p.Ready).Select(p => p.Code).ToArray();
        bool anyConfirmed = powers.Any(p => p.Exposure.A >= 60);
        bool ruptureActive = disclosures.Any(d => day >= d.Day + 1 && d.Stance == DiplomaticStance.Rupture);
        bool exclusionActive = disclosures.Any(d => day >= d.Day + 1 && d.Stance == DiplomaticStance.Exclusion);

        CoalitionStage stage;
        string[] pact = [];
        string[] action = [];
        if (eligible.Length >= 5 && ruptureActive)
        {
            stage = CoalitionStage.DefensePact;
            pact = eligible.Take(3).ToArray();
        }
        else if (eligible.Length >= 4 && (exclusionActive || ruptureActive))
        {
            stage = CoalitionStage.TradeRestrictions;
        }
        else if (eligible.Length >= 3)
        {
            stage = CoalitionStage.CommonNote;
        }
        else if (highRisk.Length >= 2 || eligible.Length >= 1)
        {
            stage = CoalitionStage.JointProposal;
        }
        else if (anyConfirmed)
        {
            stage = CoalitionStage.InformationSharing;
        }
        else
        {
            stage = CoalitionStage.None;
        }

        string summary = stage switch
        {
            CoalitionStage.None => "各国尚处零散试探期，未建立跨国情报交换机制。",
            CoalitionStage.InformationSharing => "部分列强已确认中国异常并互通电文，尚未形成共同诉求。",
            CoalitionStage.JointProposal => $"已有 {Math.Max(highRisk.Length, eligible.Length)} 国讨论联合提案，仍可通过互惠承诺分化。",
            CoalitionStage.CommonNote => $"已有 {eligible.Length} 国连续两周满足联署条件，进入共同照会阶段。",
            CoalitionStage.TradeRestrictions => $"排他/强硬立场触发 {eligible.Length} 国讨论联合贸易与技术限制。",
            CoalitionStage.DefensePact => $"决裂局势推动 {pact.Length} 国筹签共同防务协定，需高度戒备。",
            _ => "多国联合介入机制已激活。"
        };

        return new CoalitionStatus(stage, StageLabel(stage), firstThreshold, eligible, pact, action, summary);
    }

    private static string BuildQingniaoNote(
        PowerState[] powers, CoalitionStatus coalition, int ind, int mil, int partners)
    {
        if (coalition.Stage >= CoalitionStage.TradeRestrictions)
            return $"青鸟警示：当前处于「{coalition.StageLabel}」，{coalition.EligiblePowers.Length} 国倾向联署。建议立即安排「互惠通航承诺」分化英美工商界。";
        if (coalition.Stage == CoalitionStage.CommonNote)
            return $"青鸟研判：{coalition.EligiblePowers.Length} 国已达共同照会门槛，但尚未进入防务协定；避免在此窗口展示舰队或拒绝对话。";
        if (partners >= 3 && mil == 0)
            return $"青鸟汇报：已有 {ind} 国确认我方工业能力、{partners} 国愿谈合作，且未触发军力警报，正是扩签原料贸易的黄金期。";
        var wary = powers.OrderByDescending(p => p.Vote).First();
        return $"青鸟汇报：当前最警惕方为{wary.Name}（联署票 {wary.Vote}、贸易意愿 {wary.Trade}）。善用「批次验收单」可只让买方确认交货而不惊动他国。";
    }

    private static int Clip(int value) => Math.Clamp(value, 0, 100);
}
