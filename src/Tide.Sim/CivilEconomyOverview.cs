using System.Text;

namespace Tide.Sim;

public sealed record CivilLiveStocks(int Fuel, int Goods, int Grain, int? Control, int? Treasury);

public sealed record CivilSeasonSettlement(
    int CivilPowerGap, int GrainGap, int FuelGap, int PowerMargin,
    int DevFuelStored, int DevGoodsStored, int DevGrainStored);

public sealed record CivilGrandSettlement(int LocalControlOutput, int PlannedControlNet, int? StoredControlNet,
    GrandCivilEconomyDetails? Details);

public sealed record CivilRegionBuildingRow(string Name, int TargetLevel, int DaysRemaining, int GoodsPaid, int FuelPaid);

public sealed record CivilRegionOverviewRow(string RegionId, string Name,
    int OilLevel, int IndustryLevel, int PowerLevel, int GranaryLevel,
    CivilRegionalContribution RawRuleInput, CivilRegionBuildingRow[] ActiveBuildings);

public sealed record CivilMaintenanceDataContract(
    bool RegionalLevelsPresent,
    bool CombinedControlLedgerPresent,
    bool DistrictFacilityIdentityAndLifetimePresent,
    bool DistrictDemandAndActualServicePresent,
    bool DistrictStaffPowerAndRepairCapacityPresent,
    bool ActualRepairOrdersAndPaymentHistoryPresent,
    bool ExistingCivilControlDemandSeparatelyAccounted)
{
    // Regional levels and aggregate ledger alone are NOT evidence of facilities, service, or
    // disjoint discretionary maintenance charges; all prerequisites are required.
    public string[] MissingRequirements
    {
        get
        {
            var missing = new List<string>();
            if (!RegionalLevelsPresent) missing.Add("实存地区建设状态");
            if (!CombinedControlLedgerPresent) missing.Add("合计控件实际日账");
            if (!DistrictFacilityIdentityAndLifetimePresent) missing.Add("地区设施身份/寿命");
            if (!DistrictDemandAndActualServicePresent) missing.Add("当地服务需求与实供");
            if (!DistrictStaffPowerAndRepairCapacityPresent) missing.Add("人员/电力/维修工位");
            if (!ActualRepairOrdersAndPaymentHistoryPresent) missing.Add("真实工单与付款历史");
            if (!ExistingCivilControlDemandSeparatelyAccounted) missing.Add("已有民用控件耗用拆分");
            return missing.ToArray();
        }
    }

    public bool CanIntegratePilot => MissingRequirements.Length == 0;
}

public sealed record CivilEconomyOverview(
    Revision Revision, int Day, DateOnly Date, bool InContinuation, CivilLiveStocks Stocks,
    decimal Satisfaction, int? CoveragePct, int? EmploymentPct,
    CivilSeasonSettlement? SeasonSettlement, CivilGrandSettlement? GrandSettlement,
    CivilRegionOverviewRow[] Regions, CivilRegionalContribution? NationalRuleInput,
    int? RegionalYieldModifierPct, string GovernancePreset, bool AidEnabled, bool RetrainingEnabled,
    CivilMaintenanceDataContract MaintenanceContract);

/// <summary>Read-only bridge from real campaign state to civilian planning. No scenario trial is
/// interpreted as observed local service. The R10 sandbox is not used as a source of live data.</summary>
public static class CivilEconomyOverviewReader
{
    public static CivilEconomyOverview Read(CampaignSession session, WorldAtlas atlas)
    {
        bool continuation = session.InContinuation && session.GrandCampaign is { Active: true };
        var gc = continuation ? session.GrandCampaign : null;
        var world = session.World;
        var stocks = gc != null
            ? new CivilLiveStocks(gc.Fuel, gc.Goods, gc.Grain, gc.ControlUnits, gc.Treasury)
            : new CivilLiveStocks(world.Stocks.Sum(s => s.Fuel), world.Stocks.Sum(s => s.Goods),
                world.Stocks.Sum(s => s.Grain), null, null);

        CivilSeasonSettlement? season = null;
        if (gc == null && world.Latest is { } actual)
            season = new(actual.CivilGap, actual.GrainGap, actual.FuelGap, actual.PowerMargin,
                actual.NetChange(Cargo.Fuel, reference: "DEV"), actual.NetChange(Cargo.Goods, reference: "DEV"),
                actual.NetChange(Cargo.Grain, reference: "DEV"));

        CivilGrandSettlement? grand = null;
        if (gc != null && (gc.Day > world.Day || gc.LastFlow.Storage != null))
            grand = new(gc.LastFlow.DomesticControlOutput, gc.LastFlow.ControlDelta,
                gc.LastFlow.Storage?.Control, gc.LastFlow.CivilDetails);

        var rows = new List<CivilRegionOverviewRow>();
        CivilRegionalContribution? national = null;
        int? modifier = null;
        if (session.WorldMap is { } map)
        {
            foreach (var region in WorldMapEngine.GetControlledRegions(atlas, map, WorldMapEngine.PlayerNationCode)
                         .OrderBy(r => r.Id, StringComparer.Ordinal))
            {
                var dev = RegionDevelopmentEngine.GetRegionDev(map, region.Id);
                var raw = RegionDevelopmentEngine.EvaluateCivilRegionalContribution(region, dev);
                var active = RegionDevelopmentEngine.GetActiveBuilds(map)
                    .Where(b => b.RegionId == region.Id && IsCivilDevelopment(b.Kind))
                    .OrderBy(b => b.StartDay).ThenBy(b => b.Id, StringComparer.Ordinal)
                    .Select(b => new CivilRegionBuildingRow(RegionDevelopmentEngine.Spec(b.Kind).Name,
                        b.TargetLevel, b.DaysRemaining, b.GoodsSpent, b.FuelSpent)).ToArray();
                rows.Add(new(region.Id, region.Name, dev.OilLevel, dev.IndustryLevel, dev.PowerLevel, dev.GranaryLevel, raw, active));
            }
            var bonus = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, map);
            national = new(bonus.DailyFuel, bonus.DailyGoods, bonus.DailyGrain, bonus.PowerMwBonus,
                bonus.DailyTreasury, bonus.DailySatisfactionPermille);
            modifier = NationalPolicyEngine.EvaluateModifiers(map).RegionalDevYieldBonusPct;
        }

        var policy = session.GovernanceDirective;
        var city = policy.EffectiveCity;
        var contract = new CivilMaintenanceDataContract(session.WorldMap != null,
            grand?.Details != null && grand.StoredControlNet.HasValue,
            DistrictFacilityIdentityAndLifetimePresent: false,
            DistrictDemandAndActualServicePresent: false,
            DistrictStaffPowerAndRepairCapacityPresent: false,
            ActualRepairOrdersAndPaymentHistoryPresent: false,
            ExistingCivilControlDemandSeparatelyAccounted: false);
        return new(session.CurrentRevision, gc?.Day ?? world.Day, gc?.Date ?? world.CurrentDate,
            continuation, stocks, gc == null ? world.Satisfaction : gc.SatisfactionPermille / 100m,
            gc?.HouseholdCoveragePct, gc?.EmploymentPct, season, grand, rows.ToArray(), national, modifier,
            IndustrySocietyEngine.ResolveSupplyPreset(policy.SupplyPresetId).Name,
            city.PurchaseAid, city.JobRetraining, contract);
    }

    private static bool IsCivilDevelopment(RegionBuildingKind kind) =>
        kind is RegionBuildingKind.OilProspecting or RegionBuildingKind.IndustrialPark or
            RegionBuildingKind.PowerGrid or RegionBuildingKind.GranaryFarm;

    public static string FormatMarkdown(CivilEconomyOverview s)
    {
        string Unknown(int? n) => n?.ToString("N0") ?? "未建实账";
        var b = new StringBuilder();
        b.AppendLine($"### {(s.InContinuation ? "长期战役" : "首季")} · D{s.Day} ({s.Date:yyyy-MM-dd})");
        b.AppendLine($"当前实存（首季为本国节点仓内含锁定量；长局为当前已保存库存）：燃油{s.Stocks.Fuel}、工业品{s.Stocks.Goods}、主粮{s.Stocks.Grain}、控制件{Unknown(s.Stocks.Control)}、财政{Unknown(s.Stocks.Treasury)}。满意度{s.Satisfaction:F2}。");
        if (s.InContinuation)
            b.AppendLine($"民生覆盖{s.CoveragePct}%、就业{s.EmploymentPct}%仅为现有长局全国指标；初始控件/财政/覆盖/就业由工民试算种入，不是首季地区服务实测。");
        b.AppendLine($"生效治理指令：{s.GovernancePreset}、购买补差{(s.AidEnabled ? "开" : "关")}、转岗培训{(s.RetrainingEnabled ? "开" : "关")}。孤立工民试算库存不等于正式战役库存。");
        if (s.SeasonSettlement is { } first)
            b.AppendLine($"最近首季已结算：口粮缺{first.GrainGap}、基础燃油缺{first.FuelGap}、民用电缺{first.CivilPowerGap}、电力余量{first.PowerMargin}；DEV实入仓燃油/工业品/主粮={first.DevFuelStored}/{first.DevGoodsStored}/{first.DevGrainStored}。");
        else if (s.GrandSettlement is { } grand)
        {
            var d = grand.Details;
            b.AppendLine(d == null ? $"最近日结控件自产{grand.LocalControlOutput}、计划净额{grand.PlannedControlNet}；旧账无进口/总需分项。"
                : $"最近日结控件自产{grand.LocalControlOutput}+补入{d.ControlImports}−合计需求{d.CombinedControlDemand}=计划净额{grand.PlannedControlNet}；需求未拆分民用。");
            b.AppendLine(grand.StoredControlNet is int stored
                ? $"控件实际存量变动{stored}，超仓{GrandStorageMovement.Overflow(grand.PlannedControlNet, stored)}，未满足净额{GrandStorageMovement.Unmet(grand.PlannedControlNet, stored)}。当前库存可能含日结之后的命令扣拨，不能反推晨余额。"
                : "旧存档无实际存量变化字段，不能把计划净额称为实际。");
            if (d != null)
                b.AppendLine($"最近日结规则输入：区域燃油/工业品/主粮/财政 {d.RegionalFuelInput}/{d.RegionalGoodsInput}/{d.RegionalGrainInput}/{d.RegionalTreasuryInput}；民生购买补差/转岗培训计划费用{d.PurchaseAidPlannedExpense}/{d.RetrainingPlannedExpense}，非独立实付账或实际服务。");
        }
        else b.AppendLine("尚无本阶段已结算日。");
        if (s.NationalRuleInput is { } n)
        {
            b.AppendLine($"现有区域建设全国规则输入（政策增量{s.RegionalYieldModifierPct}%）：燃油/工业品/主粮/首季电力/续局财政 {n.Fuel}/{n.Goods}/{n.Grain}/{n.PowerMw}/{n.Treasury}。这是当前已建增量，非地区实供，电力余量不代表各设施实际供电。");
            b.AppendLine("|地区|已建油/工/电/农级|原始规则输入油/工/粮/电/财|民用在建|");
            b.AppendLine("|---|---|---|---|");
            foreach (var r in s.Regions)
            {
                var y = r.RawRuleInput;
                string active = r.ActiveBuildings.Length == 0 ? "—" : string.Join("、", r.ActiveBuildings.Select(a => $"{a.Name} Lv{a.TargetLevel} 剩{a.DaysRemaining}日"));
                b.AppendLine($"|{r.Name}|{r.OilLevel}/{r.IndustryLevel}/{r.PowerLevel}/{r.GranaryLevel}|{y.Fuel}/{y.Goods}/{y.Grain}/{y.PowerMw}/{y.Treasury}|{active}|");
            }
        }
        else b.AppendLine("未有实存世界地图状态；不推造区域建设数据。");
        var contract = s.MaintenanceContract;
        b.AppendLine(contract.CanIntegratePilot ? "接入数据项：已齐备，仍需通过守恒/兼容/界面验收。" :
            $"接入资格：**尚不具备** {string.Join("、", contract.MissingRequirements)}。不能把现有区域级数或独立沙盘拨料直接用作正式长局扣费与服务收益。");
        return b.ToString();
    }
}

public sealed record CivilEconomyAuditReport(CivilEconomyOverview[] Snapshots, string[] Errors)
{
    public bool Passed => Errors.Length == 0;
}

public static class CivilEconomyAudit
{
    public static CivilEconomyAuditReport Run(Scenario scenario, TheaterTopology theater, WorldAtlas atlas, string planId)
    {
        var session = new CampaignSession(scenario, scenario.Select(planId));
        session.EnsureWorldMap(atlas);
        var snapshots = new List<CivilEconomyOverview>();
        var errors = new List<string>();
        void Take()
        {
            var before = System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);
            var row = CivilEconomyOverviewReader.Read(session, atlas);
            if (row.MaintenanceContract.CanIntegratePilot ||
                before != System.Text.Json.JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions))
                errors.Add($"D{row.Day}：只读或接入合同门禁失败。");
            snapshots.Add(row);
        }
        Take();
        var industry = session.StartRegionBuild(atlas, "CHN_EAST", RegionBuildingKind.IndustrialPark, "civil-economy-audit");
        var power = session.StartRegionBuild(atlas, "CHN_SOUTH", RegionBuildingKind.PowerGrid, "civil-economy-audit");
        if (industry.Status != ReceiptStatus.Accepted || power.Status != ReceiptStatus.Accepted)
            errors.Add("实际首季民用建设无法开始。");
        Take();
        session.StepTo(Math.Min(20, scenario.Duration));
        Take();
        session.StepTo(scenario.Duration);
        if (session.EnterGrandCampaignMode(theater, "civil-economy-audit").Status != ReceiptStatus.Accepted)
            errors.Add("进入正式续局失败。");
        Take();
        if (session.AdvanceGrandCampaignDays(theater, 1, false, "civil-economy-audit", false).Status != ReceiptStatus.Accepted)
            errors.Add("正式续局日结失败。");
        Take();
        var grand = snapshots[^1].GrandSettlement;
        if (grand?.Details is not { } details || grand.StoredControlNet == null ||
            grand.LocalControlOutput + details.ControlImports - details.CombinedControlDemand != grand.PlannedControlNet)
            errors.Add("正式续局真实日结控件分项不能核对。");
        var project = session.StartNationalProject("proj_urban_grid", "civil-economy-audit");
        if (project.Status != ReceiptStatus.Accepted) errors.Add("正式续局民用工程无法立项。");
        Take();
        if (snapshots[^1].Stocks.Control != snapshots[^2].Stocks.Control - NationalProjectCatalog.Find("proj_urban_grid")!.ControlCost ||
            snapshots[^1].GrandSettlement != snapshots[^2].GrandSettlement)
            errors.Add("命令扣款后不能保持最近已结算日证据。");
        return new(snapshots.ToArray(), errors.ToArray());
    }

    public static string FormatMarkdown(CivilEconomyAuditReport report)
    {
        var b = new StringBuilder();
        b.AppendLine("# 正式战役民用实账与市政数据接入门槛");
        b.AppendLine($"\n实际入口、只读快照、分项核对：**{(report.Passed ? "PASS" : "FAIL")}**");
        foreach (string error in report.Errors) b.AppendLine($"- {error}");
        foreach (var snap in report.Snapshots) b.AppendLine($"\n{CivilEconomyOverviewReader.FormatMarkdown(snap)}");
        return b.ToString();
    }
}
