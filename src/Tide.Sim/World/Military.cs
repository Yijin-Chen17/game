namespace Tide.Sim;

public enum MilitaryDomain { Ground, Air, Sea }

public enum ForceEra { Modern, PreWar, LateWar }

public enum AdvantageTier { Overwhelming, Clear, Slight, Stalemate }

public sealed record UnitCard(
    string Code,
    string Name,
    MilitaryDomain Domain,
    ForceEra Era,
    int Observe,
    int Command,
    int Effect,
    int Protection,
    int DailyFuel,
    int DailyGoods);

public sealed record CombatSideSpec(
    string CardCode,
    int Count = 1,
    int Org = 100,
    int Condition = 100,
    int Obstruction = 0,
    int Support = 0,
    bool Prepared = false,
    bool Isolated = false);

public sealed record DuelDayRow(
    int Day,
    int LeftPower,
    int RightPower,
    AdvantageTier Tier,
    int LeftOrg,
    int LeftCondition,
    int RightOrg,
    int RightCondition);

public sealed record DuelResult(
    DuelDayRow[] Days,
    int FinalLeftOrg,
    int FinalLeftCondition,
    int FinalRightOrg,
    int FinalRightCondition,
    bool LeftActive,
    bool RightActive);

public sealed record RotationWaveResult(
    int WaveIndex,
    int DaysFought,
    int ModernOrg,
    int ModernCondition,
    int EnemyOrg);

public sealed record TheaterJob(
    string PowerTag,
    string PowerCode,
    string Title,
    int StartDay,
    string RequiredDomains);

public sealed record ScheduleSolution(
    string[] CompletedTags,
    int CompletedCount,
    int TotalJobs,
    int FuelCost,
    int GoodsCost,
    Dictionary<string, string[]> UnitAssignments,
    string Summary);

public sealed record FrontWave(int ArrivalDay, string PowerTag, string PowerCode);

public sealed record TheaterOutcome(
    MilitaryDomain Domain,
    string TheaterName,
    bool Held,
    int WavesCleared,
    int TotalWaves,
    int FinalOrg,
    int FinalCondition,
    int FuelUsed,
    int GoodsUsed);

public sealed record TenDayCampaignResult(
    ForceEra EnemyEra,
    bool LandRotatedDay7,
    string? AbsentPowerTag,
    TheaterOutcome[] Theaters,
    int HeldCount,
    int TotalFuelUsed,
    int TotalGoodsUsed,
    string Summary);

public sealed record StandingFormation(
    string Id,
    string Name,
    MilitaryDomain Domain,
    string CardCode,
    string HomeSite,
    string LiveStatus,
    bool BusyInCampaign,
    int Org,
    int Condition);

public sealed record MilitaryDirective(
    ForceEra WargameEra = ForceEra.LateWar,
    bool RotateLandDay7 = true,
    bool StaggerSchedule = true,
    bool SyncDiplomacyAbsences = true,
    string? ManualAbsentPower = null);

public sealed record MilitarySnapshot(
    int Day,
    StandingFormation[] Formations,
    MilitaryDirective Directive,
    ScheduleSolution Schedule,
    TenDayCampaignResult TenDayWargame,
    string[] CoalitionActivePowers,
    string BaihuBriefing);

/// <summary>
/// Pure C# implementation of GDD 02 one-vs-many military combat, multi-theater
/// schedule conflict resolution, and 10-day coalition multi-wave front defense
/// (exact integer parity with checks/war_balance.py).
/// </summary>
public static class MilitaryEngine
{
    public static readonly Dictionary<string, UnitCard> Cards = new(StringComparer.Ordinal)
    {
        ["MG"] = new("MG", "现代合成旅", MilitaryDomain.Ground, ForceEra.Modern, 88, 86, 82, 80, 60, 18),
        ["EG"] = new("EG", "1936 步兵师集群", MilitaryDomain.Ground, ForceEra.PreWar, 28, 28, 32, 24, 12, 6),
        ["LG"] = new("LG", "二战后期装甲师", MilitaryDomain.Ground, ForceEra.LateWar, 48, 50, 48, 40, 20, 9),
        ["MA"] = new("MA", "现代制空联队", MilitaryDomain.Air, ForceEra.Modern, 96, 94, 90, 90, 80, 36),
        ["EA"] = new("EA", "1936 螺旋桨机群", MilitaryDomain.Air, ForceEra.PreWar, 22, 24, 28, 20, 15, 7),
        ["LA"] = new("LA", "二战后期航空队", MilitaryDomain.Air, ForceEra.LateWar, 44, 46, 46, 36, 25, 10),
        ["MS"] = new("MS", "现代航母/驱逐编队", MilitaryDomain.Sea, ForceEra.Modern, 94, 90, 86, 88, 100, 22),
        ["ES"] = new("ES", "1936 战列舰队", MilitaryDomain.Sea, ForceEra.PreWar, 30, 32, 42, 30, 35, 10),
        ["LS"] = new("LS", "二战后期特混舰队", MilitaryDomain.Sea, ForceEra.LateWar, 50, 50, 55, 42, 45, 14)
    };

    public static readonly TheaterJob[] StandardSevenJobs =
    [
        new("日", "JPN", "东海警戒防务", 1, "GS"),
        new("苏", "SOV", "北疆边防威慑", 2, "GA"),
        new("英", "GBR", "远东航道护航", 3, "S"),
        new("德", "GER", "技术观察协防", 3, "G"),
        new("美", "USA", "太平洋远海警戒", 4, "AS"),
        new("意", "ITA", "外海商路巡航", 5, "S"),
        new("法", "FRA", "南部边境防空", 6, "GA")
    ];

    public static readonly Dictionary<MilitaryDomain, FrontWave[]> TenDayFronts = new()
    {
        [MilitaryDomain.Ground] = [new(1, "日", "JPN"), new(4, "苏", "SOV"), new(7, "德", "GER")],
        [MilitaryDomain.Sea] = [new(1, "英", "GBR"), new(3, "美", "USA"), new(5, "意", "ITA"), new(8, "日", "JPN")],
        [MilitaryDomain.Air] = [new(1, "法", "FRA"), new(3, "美", "USA"), new(5, "德", "GER"), new(7, "英", "GBR")]
    };

    public static string TierLabel(AdvantageTier tier) => tier switch
    {
        AdvantageTier.Overwhelming => "压倒",
        AdvantageTier.Clear => "明显",
        AdvantageTier.Slight => "微弱",
        _ => "僵持"
    };

    public static string DomainLabel(MilitaryDomain d) => d switch
    {
        MilitaryDomain.Ground => "陆军",
        MilitaryDomain.Air => "空军",
        _ => "海军"
    };

    public static AdvantageTier Classify(int a, int b)
    {
        if (a == 0 && b == 0) return AdvantageTier.Stalemate;
        int high = Math.Max(a, b);
        int low = Math.Min(a, b);
        if (high >= 4 * low) return AdvantageTier.Overwhelming;
        if (high >= 2 * low) return AdvantageTier.Clear;
        if (4 * high >= 5 * low) return AdvantageTier.Slight;
        return AdvantageTier.Stalemate;
    }

    private sealed class MutableSide(CombatSideSpec spec)
    {
        public string Code { get; } = spec.CardCode;
        public int Count { get; } = spec.Count;
        public int Org { get; set; } = spec.Org;
        public int Condition { get; set; } = spec.Condition;
        public int Obstruction { get; } = spec.Obstruction;
        public int Support { get; } = spec.Support;
        public bool Prepared { get; } = spec.Prepared;
        public bool Isolated { get; } = spec.Isolated;
        public bool Active => Org >= 30 && Condition >= 50;

        public int Power(MutableSide opponent)
        {
            var card = Cards[Code];
            int n = Isolated ? Math.Min(card.Observe, 55) : card.Observe;
            int c = Isolated ? Math.Min(card.Command, 50) : card.Command;
            int contact = Math.Clamp(70 + n - Cards[opponent.Code].Protection - Obstruction + Support, 20, 120);
            int ready = Math.Min(Condition, 50 + Org / 2);
            long one = (long)card.Effect * (100 + c) * contact * ready / 1_000_000L;
            return (int)(Count * one * (Prepared ? 125 : 100) / 100);
        }
    }

    private static (int WinnerOrg, int WinnerWear, int LoserOrg, int LoserWear) BaseCost(AdvantageTier tier) => tier switch
    {
        AdvantageTier.Overwhelming => (4, 0, 55, 10),
        AdvantageTier.Clear => (7, 1, 34, 6),
        AdvantageTier.Slight => (11, 2, 23, 4),
        _ => (15, 3, 15, 3)
    };

    public static DuelResult SimulateDuel(CombatSideSpec leftSpec, CombatSideSpec rightSpec, int maxDays = 7)
    {
        var left = new MutableSide(leftSpec);
        var right = new MutableSide(rightSpec);
        if (Cards[left.Code].Domain != Cards[right.Code].Domain)
            throw new ArgumentException("交战双方必须属于同一军种域");

        var rows = new List<DuelDayRow>();
        for (int day = 1; day <= maxDays; day++)
        {
            if (!left.Active || !right.Active) break;
            StepDuelOneDay(left, right, day, rows);
        }
        return new DuelResult(rows.ToArray(), left.Org, left.Condition, right.Org, right.Condition, left.Active, right.Active);
    }

    private static void StepDuelOneDay(MutableSide left, MutableSide right, int day, List<DuelDayRow>? rows)
    {
        int a = left.Power(right);
        int b = right.Power(left);
        var tier = Classify(a, b);
        var (lo, lw, ro, rw) = BaseCost(tier);
        if (tier == AdvantageTier.Overwhelming)
        {
            int high = Math.Max(a, b);
            int low = Math.Min(a, b);
            ro += low > 0 ? Math.Clamp(5 * high / low - 35, 0, 25) : 25;
        }
        if (a < b) (lo, lw, ro, rw) = (ro, rw, lo, lw);

        left.Org = Math.Max(0, left.Org - lo);
        left.Condition = Math.Max(0, left.Condition - lw);
        right.Org = Math.Max(0, right.Org - ro);
        right.Condition = Math.Max(0, right.Condition - rw);
        rows?.Add(new DuelDayRow(day, a, b, tier, left.Org, left.Condition, right.Org, right.Condition));
    }

    public static RotationWaveResult[] SimulateRotations(string enemyCardCode, int waveSize, int waves)
    {
        var domainChar = enemyCardCode[^1];
        var modern = new MutableSide(new CombatSideSpec("M" + domainChar));
        var results = new List<RotationWaveResult>();
        for (int w = 1; w <= waves; w++)
        {
            if (!modern.Active) break;
            var enemy = new MutableSide(new CombatSideSpec(enemyCardCode, Count: waveSize));
            int days = 0;
            while (days < 7 && modern.Active && enemy.Active)
            {
                days++;
                StepDuelOneDay(modern, enemy, days, null);
            }
            results.Add(new RotationWaveResult(w, days, modern.Org, modern.Condition, enemy.Org));
            if (enemy.Active) break;
        }
        return results.ToArray();
    }

    /// <summary>
    /// Computes the maximum schedulable subset of multi-theater jobs given standing unit pool
    /// (default 3G + 2A + 2S), 4-day mission + 1-day turnaround window, and fuel/goods budget.
    /// Matches checks/war_balance.py schedules() exactly.
    /// </summary>
    public static ScheduleSolution SolveSchedule(
        TheaterJob[] jobs,
        string capacityPool = "GGGAASS",
        int fuelBudget = 3600,
        int goodsBudget = 1100,
        bool requireFirstJob = true) =>
        SolveForRoster(jobs, BuildUnitIds(capacityPool), fuelBudget, goodsBudget, requireFirstJob);

    private static ScheduleSolution SolveForRoster(TheaterJob[] jobs, string[] unitList,
        int fuelBudget = 3600, int goodsBudget = 1100, bool requireFirstJob = true)
    {
        if (jobs.Length == 0)
            return new([], 0, 0, 0, 0, new(), "当前无多线任务压力。");

        var capCounts = CountChars(new string(unitList.Select(id => id[0]).ToArray()));

        for (int k = jobs.Length; k >= 1; k--)
        {
            foreach (var subset in Combinations(jobs, k))
            {
                if (requireFirstJob && subset[0] != jobs[0]) continue;
                if (!FitsCapacity(subset, capCounts)) continue;

                int fuel = 0, goods = 0;
                foreach (var job in subset)
                {
                    foreach (char d in job.RequiredDomains)
                    {
                        var card = Cards["M" + d];
                        fuel += 4 * card.DailyFuel;
                        goods += 4 * card.DailyGoods;
                    }
                }
                if (fuel > fuelBudget || goods > goodsBudget) continue;

                var roster = AssignConcreteUnits(subset, unitList);
                var tags = subset.Select(j => j.PowerTag).ToArray();
                string summary = tags.Length == jobs.Length
                    ? $"全部 {tags.Length}/{jobs.Length} 项多线任务可按期履约（耗油 {fuel:N0}、工业品 {goods:N0}）。"
                    : $"档期或资源受限：最多履约 {tags.Length}/{jobs.Length} 项（可履约：{string.Join("、", tags)}），其余任务受海空档期重叠阻塞。";
                return new ScheduleSolution(tags, tags.Length, jobs.Length, fuel, goods, roster, summary);
            }
        }

        return new([], 0, jobs.Length, 0, 0, new(), "预算或兵力不足，无法安排任何任务。");
    }

    public static TheaterJob[] BuildStaggeredJobs(bool staggerUsItaly = true) =>
        StandardSevenJobs.Select(j => staggerUsItaly
            ? j.PowerTag switch
            {
                "美" => j with { StartDay = 8 },
                "意" => j with { StartDay = 9 },
                _ => j
            }
            : j).ToArray();

    /// <summary>
    /// 10-day simultaneous 3-theater multi-wave coalition battle (25 enemy formations in 11 waves).
    /// Matches checks/war_balance.py campaign() exactly.
    /// </summary>
    public static TenDayCampaignResult SimulateTenDayCampaign(
        ForceEra enemyEra = ForceEra.LateWar,
        bool rotateLandDay7 = false,
        string? absentPowerTag = null)
    {
        char ageChar = enemyEra == ForceEra.PreWar ? 'E' : 'L';
        var outcomes = new List<TheaterOutcome>();
        int totalFuel = 0, totalGoods = 0;

        foreach (var (domain, arrivals) in new[]
        {
            (MilitaryDomain.Ground, TenDayFronts[MilitaryDomain.Ground]),
            (MilitaryDomain.Sea, TenDayFronts[MilitaryDomain.Sea]),
            (MilitaryDomain.Air, TenDayFronts[MilitaryDomain.Air])
        })
        {
            char dChar = domain switch { MilitaryDomain.Ground => 'G', MilitaryDomain.Air => 'A', _ => 'S' };
            string modernCode = "M" + dChar;
            string enemyCode = $"{ageChar}{dChar}";
            int waveSize = domain == MilitaryDomain.Ground ? 3 : 2;
            var modern = new MutableSide(new CombatSideSpec(modernCode));
            var queue = new Queue<MutableSide>();
            int cleared = 0, fuel = 0, goods = 0;
            int expectedWaves = arrivals.Count(a => a.PowerTag != absentPowerTag);

            for (int day = 1; day <= 10; day++)
            {
                if (rotateLandDay7 && domain == MilitaryDomain.Ground && day == 7)
                    modern = new MutableSide(new CombatSideSpec("MG"));

                foreach (var wave in arrivals)
                {
                    if (day == wave.ArrivalDay && wave.PowerTag != absentPowerTag)
                        queue.Enqueue(new MutableSide(new CombatSideSpec(enemyCode, Count: waveSize)));
                }

                if (!modern.Active) break;
                fuel += Cards[modernCode].DailyFuel;
                goods += Cards[modernCode].DailyGoods;

                if (queue.Count > 0)
                {
                    var head = queue.Peek();
                    StepDuelOneDay(modern, head, day, null);
                    if (!head.Active)
                    {
                        queue.Dequeue();
                        cleared++;
                    }
                }
            }

            bool held = modern.Active && queue.Count == 0;
            string tName = domain switch
            {
                MilitaryDomain.Ground => "陆上主防线（3 师团波次）",
                MilitaryDomain.Sea => "东海远洋防线（2 舰队波次）",
                _ => "华东制空走廊（2 航空波次）"
            };
            outcomes.Add(new TheaterOutcome(domain, tName, held, cleared, expectedWaves, modern.Org, modern.Condition, fuel, goods));
            totalFuel += fuel;
            totalGoods += goods;
        }

        int heldCount = outcomes.Count(o => o.Held);
        string summary = heldCount == 3
            ? (enemyEra == ForceEra.PreWar
                ? "面对 1936 战前七国 25 支编队分批进攻，三军现代编队凭借代差全线守住 3/3 战区。"
                : rotateLandDay7
                    ? "面对二战后期装备车轮战，第 7 日陆军及时换防接替，成功守住 3/3 战区。"
                    : !string.IsNullOrEmpty(absentPowerTag)
                        ? $"外交成功稳住{absentPowerTag}方不参战，剩余六国攻势被我方三军全线击退（3/3 守住）。"
                        : "三战区全线守住 3/3。")
            : $"面对二战后期多批车轮战，陆军在连续硬顶第三波时组织力耗尽，仅守住 {heldCount}/3 战区（建议第 7 日换防或外交分化一国）。";

        return new TenDayCampaignResult(enemyEra, rotateLandDay7, absentPowerTag, outcomes.ToArray(), heldCount, totalFuel, totalGoods, summary);
    }

    public static MilitarySnapshot EvaluateSession(CampaignSession session, MilitaryDirective? overrideDirective = null)
    {
        var dir = overrideDirective ?? session.MilitaryDirective;
        var w = session.World;
        var r = session.Scenario.Rules;
        var duty = w.FleetAt(session.StrategicDay);
        bool escortActive = duty?.UnitId == "S1";
        bool rescueActive = duty?.UnitId == "S2";
        bool escortPlanned = !session.InContinuation && w.Plan.Escort && w.Plan.Contract != "small" && w.Day < r.SailDay;

        var formations = new StandingFormation[]
        {
            new("G1", "东海合成旅", MilitaryDomain.Ground, "MG", "S", dir.RotateLandDay7 ? "一线值班 (D1–D6)" : "一线持续驻守", false, 100, 100),
            new("G2", "辽沈重装旅", MilitaryDomain.Ground, "MG", "A", "北疆机动待命", false, 100, 100),
            new("G3", "中原预备旅", MilitaryDomain.Ground, "MG", "F", dir.RotateLandDay7 ? "第 7 日换防预备队" : "战略预备待命", false, 100, 100),
            new("A1", "华东制空联队", MilitaryDomain.Air, "MA", "S", "东海防空识别巡逻", false, 100, 100),
            new("A2", "南部预警联队", MilitaryDomain.Air, "MA", "F", "全域态势感知值班", false, 100, 100),
            new("S1", "东海航母打击群", MilitaryDomain.Sea, "MS", "S",
                escortActive ? $"远洋护航中（D{r.SailDay}–D{w.FleetBusyThrough}占用）" : escortPlanned ? $"已排定护航（D{r.SailDay}启航）" : "留港战备待命",
                escortActive, 100, 100),
            new("S2", "远洋驱逐支队", MilitaryDomain.Sea, "MS", "S",
                rescueActive ? $"近海救援中（至第 {w.FleetBusyThrough} 日）" : w.Rescued ? "近海救援归建待命" : "东海常规巡航",
                rescueActive, 100, 100)
        };

        if (session.WorldMap?.Formations is { Length: > 0 } liveForms)
        {
            var atlas = WorldAtlas.Default;
            var byId = liveForms.ToDictionary(f => f.Id, StringComparer.Ordinal);
            for (int i = 0; i < formations.Length; i++)
            {
                if (!byId.TryGetValue(formations[i].Id, out var lf)) continue;
                bool busy = formations[i].BusyInCampaign || !string.IsNullOrEmpty(lf.AssignedOpId)
                    || WorldMapEngine.IsDefending(session.WorldMap, lf) || lf.ReadyDay > session.StrategicDay;
                string rName = atlas.FindRegion(lf.RegionId)?.Name ?? lf.RegionId;
                string liveText = !string.IsNullOrEmpty(lf.AssignedOpId)
                    ? (lf.StatusLabel.Contains(rName) ? lf.StatusLabel : $"{lf.StatusLabel} · {rName}")
                    : formations[i].BusyInCampaign
                        ? formations[i].LiveStatus
                        : (lf.StatusLabel.Contains(rName) ? lf.StatusLabel : $"{lf.StatusLabel} ({rName})");
                formations[i] = formations[i] with
                {
                    HomeSite = lf.RegionId,
                    LiveStatus = liveText,
                    BusyInCampaign = busy,
                    Org = lf.Org,
                    Condition = lf.Condition
                };
            }
        }

        var dip = DiplomacyEngine.EvaluateSession(session);
        var coalitionCodes = dip.Coalition.EligiblePowers;
        string? effectiveAbsent = dir.ManualAbsentPower;
        if (effectiveAbsent == null && dir.SyncDiplomacyAbsences)
        {
            // If Germany is in cooperative trade and not coalition-eligible, it stays out of the 10-day front!
            var ger = dip.Powers.Single(p => p.Code == "GER");
            if (!ger.CoalitionEligible && ger.ActionLabel == "商谈合作")
                effectiveAbsent = "德";
        }

        // Keep actual identifiers, even when the first unit in a domain is already assigned.
        var available = formations.Where(f => !f.BusyInCampaign &&
            (2 * f.Org + f.Condition) / 3 >= WorldMapEngine.MinAttackReadiness).Select(f => f.Id).ToArray();
        var schedule = SolveForRoster(BuildStaggeredJobs(dir.StaggerSchedule), available);
        if (duty is { } mission) schedule.UnitAssignments[mission.UnitId] = [mission.Mission];
        var wargame = SimulateTenDayCampaign(dir.WargameEra, dir.RotateLandDay7, effectiveAbsent);

        string briefing = available.Length < formations.Length
            ? $"白虎汇报：{(duty is { } fleet ? $"{fleet.UnitId} 正在{fleet.Mission}，" : "")}目前 {available.Length}/{formations.Length} 支编队可用，多线任务可履约 {schedule.CompletedCount}/{schedule.TotalJobs} 项。十日兵推另按满编测算。"
            : wargame.HeldCount < 3
                ? $"白虎警示：按当前二战后期车轮战推演，陆军连续硬顶三波会在第 9 日耗尽组织力（守住 {wargame.HeldCount}/3）。建议签发「第 7 日换防预案」或由青鸟稳住一国。"
                : schedule.CompletedCount < schedule.TotalJobs
                    ? $"白虎汇报：单挑任何列强我军皆为压倒优势，但七国同步施压会触发海空档期重叠（仅履约 {schedule.CompletedCount}/7）；开启「外交错峰排班」即可 7/7 全胜。"
                    : $"白虎汇报：七支现代编队整备完好，错峰排班（7/7）与十日三战区防线（3/3）均已核验通过，单兵代差与全局换防双保险就位。";

        return new MilitarySnapshot(session.StrategicDay, formations, dir, schedule, wargame, coalitionCodes, briefing);
    }

    private static Dictionary<char, int> CountChars(string s)
    {
        var d = new Dictionary<char, int>();
        foreach (char c in s) d[c] = d.GetValueOrDefault(c) + 1;
        return d;
    }

    private static string[] BuildUnitIds(string pool)
    {
        var counts = new Dictionary<char, int>();
        var list = new List<string>();
        foreach (char c in pool)
        {
            int n = counts.GetValueOrDefault(c) + 1;
            counts[c] = n;
            list.Add($"{c}{n}");
        }
        return list.ToArray();
    }

    private static bool FitsCapacity(TheaterJob[] subset, Dictionary<char, int> cap)
    {
        foreach (var anchor in subset)
        {
            int t = anchor.StartDay;
            var used = new Dictionary<char, int>();
            foreach (var job in subset)
            {
                if (job.StartDay <= t && t < job.StartDay + 5)
                {
                    foreach (char d in job.RequiredDomains)
                    {
                        int next = used.GetValueOrDefault(d) + 1;
                        if (next > cap.GetValueOrDefault(d)) return false;
                        used[d] = next;
                    }
                }
            }
        }
        return true;
    }

    private static Dictionary<string, string[]> AssignConcreteUnits(TheaterJob[] subset, string[] unitIds)
    {
        var busyUntil = unitIds.ToDictionary(u => u, _ => 0, StringComparer.Ordinal);
        var assigned = unitIds.ToDictionary(u => u, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var job in subset.OrderBy(j => j.StartDay))
        {
            foreach (char d in job.RequiredDomains)
            {
                string? freeUnit = unitIds.FirstOrDefault(u => u[0] == d && busyUntil[u] < job.StartDay);
                if (freeUnit != null)
                {
                    busyUntil[freeUnit] = job.StartDay + 4; // 4 mission days + 1 turnaround day
                    assigned[freeUnit].Add(job.PowerTag);
                }
            }
        }
        return assigned.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray(), StringComparer.Ordinal);
    }

    private static IEnumerable<TheaterJob[]> Combinations(TheaterJob[] items, int k)
    {
        var buf = new TheaterJob[k];
        IEnumerable<TheaterJob[]> Recurse(int start, int depth)
        {
            if (depth == k)
            {
                yield return [.. buf];
                yield break;
            }
            for (int i = start; i <= items.Length - (k - depth); i++)
            {
                buf[depth] = items[i];
                foreach (var res in Recurse(i + 1, depth + 1))
                    yield return res;
            }
        }
        return Recurse(0, 0);
    }
}
