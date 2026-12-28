using System.Text;

namespace Tide.Sim;

public sealed record CivilStorageHeadroom(string Name, int? Stored, int? Capacity)
{
    public int? Headroom => Stored is int s && Capacity is int c ? Math.Max(0, c - s) : null;
    public int? AboveCapacity => Stored is int s && Capacity is int c ? Math.Max(0, s - c) : null;
}

public sealed record CivilRecordedLedgerPoint(string Label, int Day, int Fuel, int? Goods, int? Grain,
    int? Control, int? Treasury, decimal Satisfaction);

public sealed record CivilNationalInvestmentQuote(string Id, string Name, string Cost, string Status,
    bool CanStart, NationalProjectBalances? After, DateOnly? ExpectedCompletion, bool NeedsSandbox);

public sealed record CivilRegionalInvestmentQuote(RegionBuildingKind Kind, string Name, int? TargetLevel,
    RegionBuildCost? Cost, bool CanStart, string Status, WorldSupplyCost? After,
    int? ExpectedCompletionDay, DateOnly? ExpectedCompletionDate, string TimingNote, string PhaseRuleInput);

public sealed record CivilRegionInvestmentOptions(string RegionId, string Name, CivilRegionalInvestmentQuote[] Quotes);

public sealed record CivilInvestmentPlanningSnapshot(Revision Revision, bool InContinuation, int Day, DateOnly Date,
    CivilStorageHeadroom[] Headroom, CivilRecordedLedgerPoint[] RetainedHistory, int RetainedCount, string HistoryProvenance,
    WorldSupplyCost AvailableConstructionSupply, CivilNationalInvestmentQuote[] NationalProjects, CivilRegionInvestmentOptions[] Regions,
    GrandCivilDailyLedgerPoint[] RecentLedger);

/// <summary>Current factual account + retained samples + exact rule quotes; not a prediction of future history.</summary>
public static class CivilInvestmentPlanningReader
{
    private static readonly string[] NationalIds = ["proj_control_line", "proj_elec_rail", "proj_urban_grid"];
    private static readonly RegionBuildingKind[] CivilKinds =
        [RegionBuildingKind.OilProspecting, RegionBuildingKind.IndustrialPark, RegionBuildingKind.PowerGrid, RegionBuildingKind.GranaryFarm];

    public static bool IsCivilKind(RegionBuildingKind kind) => CivilKinds.Contains(kind);

    public static CivilInvestmentPlanningSnapshot Read(CampaignSession session, WorldAtlas atlas)
    {
        var overview = CivilEconomyOverviewReader.Read(session, atlas);
        bool continuation = overview.InContinuation;
        var gc = continuation ? session.GrandCampaign : null;
        int warehouseSumCapacity = checked(session.Scenario.Capacity * session.World.Stocks.Length);
        var stock = overview.Stocks;
        CivilStorageHeadroom[] headroom =
        [
            new("燃油", stock.Fuel, continuation ? GrandStockLimits.Fuel : warehouseSumCapacity),
            new("工业品", stock.Goods, continuation ? GrandStockLimits.Goods : warehouseSumCapacity),
            new("主粮", stock.Grain, continuation ? GrandStockLimits.Grain : warehouseSumCapacity),
            new("控制件", stock.Control, continuation ? GrandStockLimits.Control : null),
            new("财政", stock.Treasury, continuation ? GrandStockLimits.Treasury : null)
        ];

        CivilRecordedLedgerPoint[] history;
        string provenance;
        if (gc != null)
        {
            history = gc.YearlyHistory.GroupBy(p => p.Day).Select(g => g.Last()).OrderBy(p => p.Day).Select(p =>
                new CivilRecordedLedgerPoint($"{p.Year} · D{p.Day}", p.Day, p.Fuel, null, null,
                    p.ControlUnits, p.Treasury, p.SatisfactionPermille / 100m)).ToArray();
            provenance = "续局只保留真实初始化/年末账点；不补中间日，不反推出未记录的工品和粮。";
        }
        else
        {
            history = session.History.GroupBy(p => p.Day).Select(g => g.Last()).OrderBy(p => p.Day).Select(p =>
                new CivilRecordedLedgerPoint($"{p.Date:MM-dd} · D{p.Day}", p.Day,
                    p.Stocks.Sum(x => x.Fuel), p.Stocks.Sum(x => x.Goods), p.Stocks.Sum(x => x.Grain),
                    null, null, p.Satisfaction)).ToArray();
            provenance = "首季仅显示当前会话保留的实际日结；载档可能仅留最后一日，不补缺失历史。";
        }

        var national = NationalIds.Select<string, CivilNationalInvestmentQuote>(id =>
        {
            var def = NationalProjectCatalog.Find(id)!;
            if (gc == null)
                return new CivilNationalInvestmentQuote(id, def.Name, NationalProjectCatalog.CostSummary(def),
                    "续局开放", false, null, null, false);
            bool sandbox = session.StrategyDirective.Mode == VictoryMode.Sandbox;
            var active = gc.ActiveProjects?.FirstOrDefault(p => p.Id == id);
            if (gc.HasProject(id))
                return new(id, def.Name, NationalProjectCatalog.CostSummary(def), "已竣工", false, null, null, false);
            if (active != null)
            {
                var completion = gc.Date.AddDays(active.DaysRemaining);
                return new(id, def.Name, NationalProjectCatalog.CostSummary(def), $"在建 · 余{active.DaysRemaining}日",
                    false, null, completion, !sandbox && completion > GrandCampaignEngine.GrandEndDate);
            }
            var p = GrandCampaignEngine.PreviewNationalProject(gc, id, allowAfter1949: sandbox);
            return new(id, def.Name, NationalProjectCatalog.CostSummary(def), p.CanStart ? "可立项" : p.RejectionReason!,
                p.CanStart, p.After, p.ExpectedCompletionDate, p.CompletionRequiresSandbox);
        }).ToArray();

        var available = session.AvailableWorldSupply;
        var regions = new List<CivilRegionInvestmentOptions>();
        if (session.WorldMap is { } map)
            foreach (var region in WorldMapEngine.GetControlledRegions(atlas, map, WorldMapEngine.PlayerNationCode).OrderBy(r => r.Id, StringComparer.Ordinal))
            {
                var quotes = CivilKinds.Select(kind => QuoteRegion(session, atlas, map, region, kind, available, continuation)).ToArray();
                regions.Add(new(region.Id, region.Name, quotes));
            }

        return new(session.CurrentRevision, continuation, overview.Day, overview.Date, headroom,
            history.TakeLast(5).ToArray(), history.Length, provenance, available, national, regions.ToArray(),
            gc?.RecentCivilLedger?.ToArray() ?? []);
    }

    private static CivilRegionalInvestmentQuote QuoteRegion(CampaignSession session, WorldAtlas atlas, WorldMapState map,
        WorldRegionDef region, RegionBuildingKind kind, WorldSupplyCost available, bool continuation)
    {
        var spec = RegionDevelopmentEngine.Spec(kind);
        int level = RegionDevelopmentEngine.GetRegionDev(map, region.Id).LevelOf(kind);
        var attempted = RegionDevelopmentEngine.TryStartBuild(atlas, map, session.StrategicDay, region.Id, kind, available);
        if (level >= RegionDevelopmentEngine.MaxBuildingLevel)
            return new(kind, spec.Name, null, null, false, "已达满级", null, null, null, "", "无下一等级");
        int target = level + 1;
        var active = RegionDevelopmentEngine.GetActiveBuilds(map).FirstOrDefault(b => b.RegionId == region.Id && b.Kind == kind);
        if (active != null)
        {
            var (activeDue, activeDate, activeNote) = Completion(session, active.DaysRemaining, continuation);
            return new(kind, spec.Name, active.TargetLevel, new RegionBuildCost(active.GoodsSpent, active.FuelSpent, active.TotalDays),
                false, $"在建 · 余{active.DaysRemaining}日（已付）", null, activeDue, activeDate, activeNote,
                FormatPhaseRuleInput(atlas, map, region.Id, kind, continuation));
        }
        var cost = attempted.Ok ? attempted.Cost : RegionDevelopmentEngine.ComputeCost(map, kind, target);
        if (!attempted.Ok)
            return new(kind, spec.Name, target, cost, false, attempted.Message,
                null, null, null, "", FormatPhaseRuleInput(atlas, map, region.Id, kind, continuation));
        var (due, date, note) = Completion(session, cost.Days, continuation);
        return new(kind, spec.Name, target, cost, true, "可开工",
            new WorldSupplyCost(available.Fuel - cost.Fuel, available.Goods - cost.Goods), due, date,
            note, FormatPhaseRuleInput(atlas, map, region.Id, kind, continuation));
    }

    private static (int Due, DateOnly? Date, string Note) Completion(CampaignSession session, int remaining, bool continuation)
    {
        int due = session.StrategicDay + remaining;
        DateOnly? date = null;
        string note = "竣工次日才计入规则投入";
        if (continuation && session.GrandCampaign is { } gc)
        {
            date = gc.Date.AddDays(remaining);
            if (date > GrandCampaignEngine.GrandEndDate && session.StrategyDirective.Mode != VictoryMode.Sandbox)
                note = "需转沙盒后继续推进";
        }
        else if (due <= session.Scenario.Duration)
            date = session.Scenario.Start.AddDays(due - 1);
        else
            note = "跨首季，需继续续局推进";
        return (due, date, note);
    }

    // Existing rules differ by phase: power and direct granary-M inputs occur only in first
    // season; treasury contribution only enters the long ledger. Not actual stored yield/ROI.
    public static string FormatPhaseRuleInput(WorldAtlas atlas, WorldMapState state, string regionId,
        RegionBuildingKind kind, bool continuation)
    {
        var before = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, state);
        var after = RegionDevelopmentEngine.PreviewCompletedLevel(atlas, state, regionId, kind);
        var parts = new List<string>();
        void Add(string label, int delta) { if (delta != 0) parts.Add($"{label}{delta:+0;-0;0}"); }
        Add("油", after.DailyFuel - before.DailyFuel);
        Add("工", after.DailyGoods - before.DailyGoods);
        Add("粮", after.DailyGrain - before.DailyGrain);
        if (continuation) Add("财", after.DailyTreasury - before.DailyTreasury);
        else
        {
            Add("电", after.PowerMwBonus - before.PowerMwBonus);
            int sat = after.DailySatisfactionPermille - before.DailySatisfactionPermille;
            if (sat != 0) parts.Add($"首季M{sat / 100m:+0.00;-0.00;0}");
        }
        int speed = after.BuildSpeedBonusPct - before.BuildSpeedBonusPct;
        if (speed != 0) parts.Add($"建速{speed:+0;-0;0}%");
        Add("建设槽", after.MaxBuildSlots - before.MaxBuildSlots);
        return parts.Count > 0 ? string.Join(" · ", parts) : "无本阶段额外规则输入";
    }

    public static string FormatMarkdown(CivilInvestmentPlanningSnapshot s)
    {
        var b = new StringBuilder();
        b.AppendLine($"### {(s.InContinuation ? "续局" : "首季")} D{s.Day} {s.Date:yyyy-MM-dd}");
        string N(int? i) => i?.ToString("N0") ?? "—";
        b.AppendLine("当前库存/库容/余量：" + string.Join("；", s.Headroom.Select(x => $"{x.Name} {N(x.Stored)}/{N(x.Capacity)}/{N(x.Headroom)}")));
        b.AppendLine(s.InContinuation ? "续局为实际国家结算上限。" : "首季各节点按货类独立仓容；合计空余不可替代指定仓库可用量。");
        b.AppendLine($"保留记录数 {s.RetainedCount}（最多显示5）：{s.HistoryProvenance}");
        b.AppendLine("|已记录账点|油|工|粮|控|财|M|");
        b.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (var p in s.RetainedHistory)
            b.AppendLine($"|{p.Label}|{p.Fuel}|{N(p.Goods)}|{N(p.Grain)}|{N(p.Control)}|{N(p.Treasury)}|{p.Satisfaction:F2}|");
        foreach (var p in s.NationalProjects)
            b.AppendLine($"- 国家：{p.Name} · {p.Cost} · {p.Status} · 预计{(p.ExpectedCompletion?.ToString("yyyy-MM-dd") ?? "—")}");
        b.AppendLine($"可用于区域建设的实际油/工：{s.AvailableConstructionSupply.Fuel}/{s.AvailableConstructionSupply.Goods}。");
        foreach (var reg in s.Regions)
            foreach (var q in reg.Quotes)
                b.AppendLine($"- {reg.Name}/{q.Name} Lv{q.TargetLevel} · 工/油{q.Cost?.Goods}/{q.Cost?.Fuel} · {q.Status} · {q.ExpectedCompletionDate?.ToString("yyyy-MM-dd") ?? q.ExpectedCompletionDay?.ToString() ?? "—"} · 竣工规则输入 {q.PhaseRuleInput}");
        return b.ToString();
    }
}

public static class CivilInvestmentPlanningAudit
{
    public static (bool Passed, string Markdown) Run(Scenario scenario, TheaterTopology theater, WorldAtlas atlas, string planId)
    {
        var s = new CampaignSession(scenario, scenario.Select(planId));
        s.EnsureWorldMap(atlas);
        var errors = new List<string>();
        var rows = new List<CivilInvestmentPlanningSnapshot>();
        CivilInvestmentPlanningSnapshot Read()
        {
            var before = System.Text.Json.JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
            var r = CivilInvestmentPlanningReader.Read(s, atlas);
            if (before != System.Text.Json.JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions))
                errors.Add("预览修改正式状态。");
            rows.Add(r);
            return r;
        }
        var first = Read();
        var quote = first.Regions.Single(r => r.RegionId == "CHN_EAST").Quotes.Single(q => q.Kind == RegionBuildingKind.IndustrialPark);
        if (!quote.CanStart || s.StartRegionBuild(atlas, "CHN_EAST", RegionBuildingKind.IndustrialPark, "civil-plan-audit").Status != ReceiptStatus.Accepted ||
            quote.After != s.AvailableWorldSupply) errors.Add("民用区域真实开工与当前报价不符。");
        var second = Read();
        if (second.Regions.Single(r => r.RegionId == "CHN_EAST").Quotes.Single(q => q.Kind == RegionBuildingKind.IndustrialPark).CanStart)
            errors.Add("在建工程错误显示可重复开工。");
        s.StepTo(20);
        Read();
        s.StepTo(scenario.Duration);
        s.EnterGrandCampaignMode(theater, "civil-plan-audit");
        var seeded = Read();
        s.AdvanceGrandCampaignDays(theater, 1, false, "civil-plan-audit");
        var grand = Read();
        if (seeded.RetainedCount != grand.RetainedCount) errors.Add("续局普通日误造历史账点。");
        var national = grand.NationalProjects.Single(p => p.Id == "proj_urban_grid");
        if (!national.CanStart || s.StartNationalProject(national.Id, "civil-plan-audit").Status != ReceiptStatus.Accepted ||
            national.After != NationalProjectBalances.From(s.GrandCampaign!))
            errors.Add("国家民用工程真实投入与报价不符。");
        Read();
        var b = new StringBuilder();
        b.AppendLine($"# 民用实账趋势、库容与投资报价\n\n门禁：**{(errors.Count == 0 ? "PASS" : "FAIL")}**");
        foreach (string e in errors) b.AppendLine($"- {e}");
        foreach (var r in rows) b.AppendLine(CivilInvestmentPlanningReader.FormatMarkdown(r));
        return (errors.Count == 0, b.ToString());
    }
}
