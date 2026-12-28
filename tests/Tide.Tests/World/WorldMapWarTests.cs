using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class WorldMapWarTests
{
    private static string ResolveContentPath(string fileName)
    {
        string basePath = Path.Combine(AppContext.BaseDirectory, "content", "scenarios", fileName);
        if (File.Exists(basePath))
            return basePath;

        string? dir = AppContext.BaseDirectory;
        while (dir != null)
        {
            string candidate = Path.Combine(dir, "content", "scenarios", fileName);
            if (File.Exists(candidate))
                return candidate;
            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new FileNotFoundException($"找不到剧本数据文件：{fileName}");
    }

    private static readonly WorldAtlas Atlas = WorldAtlas.Load(File.ReadAllText(ResolveContentPath(WorldAtlas.FileName)));

    private static Scenario LoadBaseScenario() =>
        Scenario.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static WorldMapState AdvanceUntilOperationDone(WorldMapState state, string regionId, ref int day, int maxDays = 20)
    {
        for (int i = 0; i < maxDays && WorldMapEngine.FindActiveOperationForRegion(state, regionId) != null; i++)
        {
            day++;
            state = WorldMapEngine.AdvanceDay(Atlas, state, day).State;
        }
        return state;
    }

    [Fact]
    public void World1936Atlas_LoadsCleanly_AndSatisfiesGeographicAndTopologyInvariants()
    {
        Assert.Equal("world_1936", Atlas.Id);
        Assert.True(Atlas.Regions.Length >= 24, $"Expected >= 24 regions, got {Atlas.Regions.Length}");
        Assert.True(Atlas.Nations.Length >= 14, $"Expected >= 14 nations, got {Atlas.Nations.Length}");

        var chinaRegions = Atlas.Regions.Where(r => r.OwnerCode == "CHN").ToArray();
        Assert.True(chinaRegions.Length >= 4, $"Expected >= 4 CHN regions, got {chinaRegions.Length}");
        Assert.Contains(chinaRegions, r => r.Id == "CHN_EAST");
        Assert.Contains(chinaRegions, r => r.Id == "CHN_NORTH");
        Assert.Contains(chinaRegions, r => r.Id == "CHN_SOUTH");
        Assert.Contains(chinaRegions, r => r.Id == "CHN_WEST");

        string[] requiredIds =
        [
            "CHN_EAST", "CHN_NORTH", "CHN_SOUTH", "CHN_WEST",
            "JPN_HOME", "JPN_KOR",
            "SOV_WEST", "SOV_SIB", "SOV_FE",
            "GBR_HOME", "FRA_HOME", "GER_HOME", "ITA_HOME", "POL_HOME", "ESP_HOME", "TUR_HOME",
            "IND_RAJ", "SEA_IND", "DEI_OIL", "AUS_DOM",
            "USA_WEST", "USA_EAST", "CAN_DOM", "BRA_HOME", "AFR_NORTH", "AFR_SOUTH"
        ];
        var regionIds = Atlas.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string id in requiredIds)
            Assert.Contains(id, regionIds);

        foreach (var r in Atlas.Regions)
        {
            Assert.True(r.Polygon.Length >= 5, $"Polygon too small for {r.Id}");
            foreach (var pt in r.Polygon)
            {
                Assert.Equal(2, pt.Length);
                Assert.InRange(pt[0], 0.0, 1.0);
                Assert.InRange(pt[1], 0.0, 1.0);
            }

            Assert.NotEmpty(r.Neighbors);
            foreach (string nb in r.Neighbors)
            {
                Assert.NotEqual(r.Id, nb);
                Assert.Contains(nb, regionIds);
            }

            var hit = WorldMapEngine.HitTestRegion(Atlas, r.CenterX, r.CenterY);
            Assert.NotNull(hit);
            Assert.Equal(r.Id, hit.Id);
        }

        var chn = Atlas.Nation("CHN");
        Assert.True(chn.MilitaryPower >= 900);
        Assert.All(Atlas.Nations.Where(n => n.Code != "CHN"),
            n => Assert.InRange(n.MilitaryPower, 30, 120));
    }

    [Fact]
    public void FullDiplomacyAndWarLifecycle_TimedPrepAndMultiDayAssault_WorksDeterministically()
    {
        var initial = WorldMapEngine.CreateInitial(Atlas);
        Assert.Equal("JPN", initial.RegionControllers["JPN_KOR"]);
        Assert.Equal("JPN", initial.RegionControllers["JPN_HOME"]);
        Assert.Equal(WorldDiplomaticStatus.Neutral, initial.NationRelations["JPN"]);
        int initialJpnStrength = initial.NationStrength["JPN"];
        int initialJpnOpinion = initial.NationOpinions["JPN"];

        // 1. Trade improves opinion by +18 and establishes TradePartner status
        var rTrade = WorldMapEngine.ApplyAction(Atlas, initial, day: 5, "trade", "JPN");
        Assert.True(rTrade.Success);
        Assert.Equal(WorldDiplomaticStatus.TradePartner, rTrade.State.NationRelations["JPN"]);
        Assert.Equal(initialJpnOpinion + 18, rTrade.State.NationOpinions["JPN"]);
        Assert.Single(rTrade.State.RecentOps);
        Assert.False(rTrade.State.RecentOps[0].IsWarEvent);
        Assert.Equal(WorldDiplomaticStatus.Neutral, initial.NationRelations["JPN"]);

        // 2. Deterrence lowers opinion by 10 and raises tension/threat
        var rDeter = WorldMapEngine.ApplyAction(Atlas, rTrade.State, day: 8, "deter", "JPN");
        Assert.True(rDeter.Success);
        Assert.Equal(initialJpnOpinion + 8, rDeter.State.NationOpinions["JPN"]);
        Assert.True(rDeter.State.WorldTension > initial.WorldTension);

        // 3. Declare war sets AtWar, drops opinion by 55, enforces prep & cooldown
        // Threatening a partner broke the pact. D10 is a peaceful review (+4), before D12's declaration.
        Assert.Equal(WorldDiplomaticStatus.Embargoed, rDeter.State.NationRelations["JPN"]);
        var preWar = WorldMapEngine.AdvanceDay(Atlas, rDeter.State, 12).State;
        Assert.Equal(initialJpnOpinion + 12, preWar.NationOpinions["JPN"]);
        var rWar = WorldMapEngine.ApplyAction(Atlas, rDeter.State, day: 12, "declare_war", "JPN");
        Assert.True(rWar.Success);
        Assert.Equal(WorldDiplomaticStatus.AtWar, rWar.State.NationRelations["JPN"]);
        Assert.Equal(Math.Clamp(preWar.NationOpinions["JPN"] - 55, -100, 100), rWar.State.NationOpinions["JPN"]);
        Assert.Equal(12 + WorldMapEngine.WarPrepDays, WorldMapEngine.GetWarReadyDay(rWar.State, "JPN"));
        Assert.Equal(12 + WorldMapEngine.WarDeclareCooldownDays, rWar.State.NextWarDeclareDay);
        Assert.True(rWar.LogEntry!.IsWarEvent);
        Assert.Contains("JPN", WorldMapEngine.GetAtWarNations(rWar.State));

        // 4. Advance past 2-day mobilization prep, launch multi-day strike, verify NOT captured immediately
        int day = 12 + WorldMapEngine.WarPrepDays;
        var preStrike = WorldMapEngine.AdvanceDay(Atlas, rWar.State, day).State;
        var rLaunch = WorldMapEngine.ApplyAction(Atlas, preStrike, day, "strike_region", "JPN", "JPN_KOR");
        Assert.True(rLaunch.Success);
        Assert.NotNull(rLaunch.StartedOperation);
        Assert.Equal("JPN", rLaunch.State.RegionControllers["JPN_KOR"]);
        Assert.Single(WorldMapEngine.GetPlayerActiveOperations(rLaunch.State));

        // Advance day-by-day until battle completes
        var afterCapture = AdvanceUntilOperationDone(rLaunch.State, "JPN_KOR", ref day);
        Assert.Equal("CHN", afterCapture.RegionControllers["JPN_KOR"]);
        Assert.True(afterCapture.NationStrength["JPN"] < initialJpnStrength);
        Assert.NotEmpty(WorldMapEngine.GetBattleReports(afterCapture));
        Assert.Contains(WorldMapEngine.GetBattleReports(afterCapture),
            b => b.TargetRegionId == "JPN_KOR" && b.IsPlayerAttack && b.Headline.Contains("朝鲜半岛"));
        Assert.Equal(5, WorldMapEngine.GetControlledRegions(Atlas, afterCapture, "CHN").Length);

        // 5. Peace ends AtWar -> Neutral, establishes truce, keeps occupied frontline intact
        int prePeaceOp = afterCapture.NationOpinions["JPN"];
        var rPeace = WorldMapEngine.ApplyAction(Atlas, afterCapture, day, "peace", "JPN");
        Assert.True(rPeace.Success);
        Assert.Equal(WorldDiplomaticStatus.Neutral, rPeace.State.NationRelations["JPN"]);
        Assert.Equal(day + WorldMapEngine.PeaceTruceDays, WorldMapEngine.GetTruceUntilDay(rPeace.State, "JPN"));
        Assert.Equal(Math.Clamp(prePeaceOp + 10, -100, 100), rPeace.State.NationOpinions["JPN"]);
        Assert.Equal("CHN", rPeace.State.RegionControllers["JPN_KOR"]);
        Assert.Empty(WorldMapEngine.GetAtWarNations(rPeace.State));

        // 6. Liberate & return restores controller to original owner, boosts opinion +25, reduces tension
        int preReturnOp = rPeace.State.NationOpinions["JPN"];
        int preReturnTension = rPeace.State.WorldTension;
        var rReturn = WorldMapEngine.ApplyAction(Atlas, rPeace.State, day + 2, "liberate_return", "JPN", "JPN_KOR");
        Assert.True(rReturn.Success);
        Assert.Equal("JPN", rReturn.State.RegionControllers["JPN_KOR"]);
        Assert.Equal(Math.Clamp(preReturnOp + 25, -100, 100), rReturn.State.NationOpinions["JPN"]);
        Assert.True(rReturn.State.WorldTension < preReturnTension);
        Assert.Equal(4, WorldMapEngine.GetControlledRegions(Atlas, rReturn.State, "CHN").Length);

        // 7. Round-trip serialization with Scenario.JsonOptions preserves all new fields
        string json = JsonSerializer.Serialize(rReturn.State, Scenario.JsonOptions);
        var roundTrip = JsonSerializer.Deserialize<WorldMapState>(json, Scenario.JsonOptions);
        Assert.NotNull(roundTrip);
        Assert.Equal(rReturn.State.RegionControllers["JPN_KOR"], roundTrip.RegionControllers["JPN_KOR"]);
        Assert.Equal(rReturn.State.NationRelations["JPN"], roundTrip.NationRelations["JPN"]);
        Assert.Equal(rReturn.State.WorldTension, roundTrip.WorldTension);
        Assert.Equal(rReturn.State.NextWarDeclareDay, roundTrip.NextWarDeclareDay);
        Assert.Equal(WorldMapEngine.GetTruceUntilDay(rReturn.State, "JPN"), WorldMapEngine.GetTruceUntilDay(roundTrip, "JPN"));
        Assert.Equal(WorldMapEngine.GetBattleReports(rReturn.State).Length, WorldMapEngine.GetBattleReports(roundTrip).Length);
    }

    [Fact]
    public void WarTimeLimits_PreventSingleDayWorldConquest()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);

        // Declare war on JPN at day 1
        var warJpn = WorldMapEngine.ApplyAction(Atlas, state, 1, "declare_war", "JPN");
        Assert.True(warJpn.Success);
        state = warJpn.State;

        // Global declare-war cooldown (5 days) blocks declaring war on ITA immediately
        var earlyWarIta = WorldMapEngine.ApplyAction(Atlas, state, 2, "declare_war", "ITA");
        Assert.False(earlyWarIta.Success);
        Assert.Contains("冷却", earlyWarIta.Message);

        // War prep period (2 days) blocks attacking before day 3
        var earlyStrike = WorldMapEngine.ApplyAction(Atlas, state, 1, "strike_region", "JPN", "JPN_KOR");
        Assert.False(earlyStrike.Success);
        Assert.Contains("展开", earlyStrike.Message);

        // Distant coastal strike takes strictly longer than adjacent overland strike
        state = WorldMapEngine.AdvanceDay(Atlas, state, 3).State;
        var estNear = WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_KOR");
        var estFar = WorldMapEngine.EstimateOperationPlan(Atlas, state, "GBR_HOME");
        Assert.True(estNear.Reachable && estFar.Reachable);
        Assert.True(estFar.TotalDays > estNear.TotalDays,
            $"Expected distant strike ({estFar.TotalDays}d) > adjacent strike ({estNear.TotalDays}d)");

        // Max concurrent player operations cap = 2
        var op1 = WorldMapEngine.ApplyAction(Atlas, state, 3, "strike_region", "JPN", "JPN_KOR");
        Assert.True(op1.Success);
        var op2 = WorldMapEngine.ApplyAction(Atlas, op1.State, 3, "strike_region", "JPN", "JPN_HOME");
        Assert.True(op2.Success);

        // Declare war on ITA after cooldown expires (day 6), wait prep (day 8), 3rd op must be blocked
        var warIta = WorldMapEngine.ApplyAction(Atlas, op2.State, 6, "declare_war", "ITA");
        Assert.True(warIta.Success);
        var op3Blocked = WorldMapEngine.ApplyAction(Atlas, warIta.State, 8, "strike_region", "ITA", "ITA_HOME");
        Assert.False(op3Blocked.Success);
        Assert.Contains("上限", op3Blocked.Message);

        // Aborting an operation frees a slot immediately
        var aborted = WorldMapEngine.ApplyAction(Atlas, warIta.State, 8, "abort_operation", "JPN", "JPN_HOME");
        Assert.True(aborted.Success);
        var op3Ok = WorldMapEngine.ApplyAction(Atlas, aborted.State, 8, "strike_region", "ITA", "ITA_HOME");
        Assert.True(op3Ok.Success);

        // Truce blocks immediate re-declaration after peace
        var peaceJpn = WorldMapEngine.ApplyAction(Atlas, op3Ok.State, 8, "peace", "JPN");
        Assert.True(peaceJpn.Success);
        var reWarBlocked = WorldMapEngine.ApplyAction(Atlas, peaceJpn.State, 15, "declare_war", "JPN");
        Assert.False(reWarBlocked.Success);
        Assert.Contains("休战", reWarBlocked.Message);
    }

    [Fact]
    public void ThirdPartyNations_EvaluateAndReactToAggression_AndRestraint()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);

        // Attacking Australia (Commonwealth) should severely alarm GBR and raise tension
        var tradeGbr = WorldMapEngine.ApplyAction(Atlas, state, 1, "trade", "GBR");
        Assert.True(tradeGbr.Success);
        var warAus = WorldMapEngine.ApplyAction(Atlas, tradeGbr.State, 2, "declare_war", "AUS", "AUS_DOM");
        Assert.True(warAus.Success);
        Assert.NotNull(warAus.Reactions);
        Assert.Contains(warAus.Reactions!, r => r.NationCode == "GBR");
        Assert.True(WorldMapEngine.GetNationThreat(warAus.State, "GBR") > WorldMapEngine.GetNationThreat(tradeGbr.State, "GBR"));
        Assert.True(warAus.State.NationOpinions["GBR"] < tradeGbr.State.NationOpinions["GBR"]);
        // GBR should have dropped trade partnership or worse
        Assert.NotEqual(WorldDiplomaticStatus.TradePartner, warAus.State.NationRelations["GBR"]);

        // Escalating by declaring war on CAN (Commonwealth + Americas) pushes GBR/USA into embargo/coalition/war
        var day = 2 + WorldMapEngine.WarDeclareCooldownDays + 1;
        var st2 = WorldMapEngine.AdvanceDay(Atlas, warAus.State, day).State;
        var warCan = WorldMapEngine.ApplyAction(Atlas, st2, day, "declare_war", "CAN", "CAN_DOM");
        Assert.True(warCan.Success);
        Assert.True(warCan.State.WorldTension >= 30);
        Assert.True(
            WorldMapEngine.IsInCoalition(warCan.State, "GBR")
            || warCan.State.NationRelations["GBR"] is WorldDiplomaticStatus.Embargoed or WorldDiplomaticStatus.AtWar);
        Assert.True(warCan.State.NationOpinions["USA"] < st2.NationOpinions["USA"]);

        // Restraint: capturing and then returning a territory lowers tension and logs ApproveRestraint
        var st3 = WorldMapEngine.AdvanceDay(Atlas, warCan.State, day + 3).State;
        var launch = WorldMapEngine.ApplyAction(Atlas, st3, day + 3, "strike_region", "AUS", "AUS_DOM");
        Assert.True(launch.Success, launch.Message);
        {
            int curDay = day + 3;
            var captured = AdvanceUntilOperationDone(launch.State, "AUS_DOM", ref curDay);
            int tensionHigh = captured.WorldTension;
            var returned = WorldMapEngine.ApplyAction(Atlas, captured, curDay + 1, "liberate_return", "AUS", "AUS_DOM");
            Assert.True(returned.Success);
            Assert.True(returned.State.WorldTension < tensionHigh);
            Assert.Contains(returned.Reactions ?? [], r => r.Kind == WorldReactionKind.ApproveRestraint);
        }
    }

    [Fact]
    public void EnemyCounterAttack_AndLegacySaveCompat_WorkCleanly()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        var warJpn = WorldMapEngine.ApplyAction(Atlas, state, 1, "declare_war", "JPN");
        int day = 3;
        state = WorldMapEngine.AdvanceDay(Atlas, warJpn.State, day).State;
        state = WorldMapEngine.ApplyAction(Atlas, state, day, "strike_region", "JPN", "JPN_KOR").State;
        state = AdvanceUntilOperationDone(state, "JPN_KOR", ref day);
        Assert.Equal("CHN", state.RegionControllers["JPN_KOR"]);

        // Advance day-by-day to let JPN trigger a counter-attack (checked every 4 days)
        bool sawCounterAttack = false;
        for (int i = 0; i < 8; i++)
        {
            day++;
            var adv = WorldMapEngine.AdvanceDay(Atlas, state, day);
            state = adv.State;
            if (adv.Reactions.Any(r => r.Kind == WorldReactionKind.CounterAttack))
                sawCounterAttack = true;
        }
        Assert.True(sawCounterAttack, "Expected JPN to attempt a counter-attack on occupied JPN_KOR");

        // Legacy 5-field WorldMapState JSON deserializes cleanly with defaults
        var legacyObj = new
        {
            regionControllers = state.RegionControllers,
            nationRelations = state.NationRelations,
            nationOpinions = state.NationOpinions,
            nationStrength = state.NationStrength,
            recentOps = Array.Empty<WorldOperationLog>()
        };
        string legacyJson = JsonSerializer.Serialize(legacyObj, Scenario.JsonOptions);
        var loadedLegacy = JsonSerializer.Deserialize<WorldMapState>(legacyJson, Scenario.JsonOptions);
        Assert.NotNull(loadedLegacy);
        Assert.Equal(10, loadedLegacy.WorldTension);
        Assert.Empty(WorldMapEngine.GetActiveOperations(loadedLegacy));
        Assert.Empty(WorldMapEngine.GetCoalitionMembers(loadedLegacy));
        Assert.Empty(WorldMapEngine.GetBattleReports(loadedLegacy));
    }

    [Fact]
    public void SessionStep_AdvancesAttachedWorldMapOperations()
    {
        var scenario = LoadBaseScenario();
        var session = new CampaignSession(scenario, scenario.Plans[0]);
        session.EnsureWorldMap(Atlas);

        var (warRc, warRes) = session.ApplyWorldMapAction(Atlas, "declare_war", "JPN", "JPN_KOR");
        Assert.True(warRc.Status == ReceiptStatus.Accepted && warRes.Success);

        session.Step();
        session.Step();
        var (launchRc, launchRes) = session.ApplyWorldMapAction(Atlas, "strike_region", "JPN", "JPN_KOR");
        Assert.True(launchRc.Status == ReceiptStatus.Accepted && launchRes.Success);
        Assert.Equal("JPN", session.WorldMap!.RegionControllers["JPN_KOR"]);

        bool captured = false;
        for (int i = 0; i < 15 && !session.World.Complete; i++)
        {
            session.Step();
            if (session.LastWorldDayResult?.CompletedBattles.Any(b => b.TargetRegionId == "JPN_KOR" && b.AttackerWon) == true)
            {
                captured = true;
                break;
            }
        }
        Assert.True(captured);
        Assert.Equal("CHN", session.WorldMap!.RegionControllers["JPN_KOR"]);
        // Core 90-day domestic simulation stays untouched
        Assert.Equal(0, session.World.TotalFuelGap);
    }

    [Fact]
    public void InvalidActions_AndInlandReachability_ReturnCleanErrorsWithoutMutatingState()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);

        var warSelf = WorldMapEngine.ApplyAction(Atlas, state, day: 1, "declare_war", "CHN");
        Assert.False(warSelf.Success);
        Assert.Same(state, warSelf.State);
        Assert.Empty(state.RecentOps);

        var strikePeace = WorldMapEngine.ApplyAction(Atlas, state, day: 2, "strike_region", "JPN", "JPN_KOR");
        Assert.False(strikePeace.Success);
        Assert.Same(state, strikePeace.State);
        Assert.Equal("JPN", state.RegionControllers["JPN_KOR"]);

        var warJpn = WorldMapEngine.ApplyAction(Atlas, state, day: 3, "declare_war", "JPN");
        Assert.True(warJpn.Success);
        var tradeAtWar = WorldMapEngine.ApplyAction(Atlas, warJpn.State, day: 4, "trade", "JPN");
        Assert.False(tradeAtWar.Success);
        Assert.Same(warJpn.State, tradeAtWar.State);

        var warPol = WorldMapEngine.ApplyAction(Atlas, state, day: 5, "declare_war", "POL");
        Assert.True(warPol.Success);
        Assert.False(WorldMapEngine.CanStrikeRegion(Atlas, warPol.State, "POL_HOME"));
        var strikePol = WorldMapEngine.ApplyAction(Atlas, warPol.State, day: 8, "strike_region", "POL", "POL_HOME");
        Assert.False(strikePol.Success);
        Assert.Same(warPol.State, strikePol.State);
        Assert.Equal("POL", warPol.State.RegionControllers["POL_HOME"]);

        Assert.True(WorldMapEngine.CanStrikeRegion(Atlas, state, "GBR_HOME"));

        var returnOwn = WorldMapEngine.ApplyAction(Atlas, state, day: 7, "liberate_return", "CHN", "CHN_EAST");
        Assert.False(returnOwn.Success);
        Assert.Same(state, returnOwn.State);

        var returnUnoccupied = WorldMapEngine.ApplyAction(Atlas, state, day: 8, "liberate_return", "JPN", "JPN_HOME");
        Assert.False(returnUnoccupied.Success);
        Assert.Same(state, returnUnoccupied.State);

        var cur = state;
        for (int i = 1; i <= 30; i++)
        {
            var res = WorldMapEngine.ApplyAction(Atlas, cur, day: i, "deter", "GBR");
            Assert.True(res.Success);
            cur = res.State;
        }
        Assert.Equal(WorldMapEngine.MaxRecentOps, cur.RecentOps.Length);
        Assert.Equal(7, cur.RecentOps[0].Day);
        Assert.Equal(30, cur.RecentOps[^1].Day);
    }

    [Fact]
    public void Atlas_HitsIslandsAndContinentsButLeavesOceansAndBackgroundOut()
    {
        string? Hit(double lon, double lat) =>
            WorldMapEngine.HitTestRegion(Atlas, (lon + 180) / 360, (90 - lat) / 180)?.Id;
        Assert.Equal("JPN_HOME", Hit(142.5, 43));
        Assert.Equal("USA_WEST", Hit(-150, 63));
        Assert.Equal("CHN_EAST", Hit(120, 31));
        Assert.Equal("AFR_NORTH", Hit(10, 25));
        Assert.Equal("ARG_HOME", Hit(-66, -43));
        Assert.Equal("DEI_OIL", Hit(110, -7.5));
        Assert.Equal("AUS_DOM", Hit(147, -42));
        Assert.Null(Hit(-145, 0));
        Assert.Null(Hit(-42, 72));
    }

    [Fact]
    public void Peace_WithdrawsOnlyCounterpartTerritories_AndTradingCannotFarmOpinion()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        var deal = WorldMapEngine.ApplyAction(Atlas, state, 1, "trade", "JPN");
        var duplicate = WorldMapEngine.ApplyAction(Atlas, deal.State, 2, "trade", "JPN");
        Assert.False(duplicate.Success);
        Assert.Same(deal.State, duplicate.State);
        state = deal.State;

        // Declare war on JPN on day 3, then USA on day 8 (respecting 5-day cooldown)
        state = WorldMapEngine.ApplyAction(Atlas, state, 3, "declare_war", "JPN").State;
        state = WorldMapEngine.AdvanceDay(Atlas, state, 8).State;
        state = WorldMapEngine.ApplyAction(Atlas, state, 8, "declare_war", "USA").State;

        Assert.False(WorldMapEngine.ApplyAction(Atlas, state, 10, "peace_withdraw", "JPN").Success);

        int day = 11;
        state = WorldMapEngine.AdvanceDay(Atlas, state, day).State;
        // Strike JPN_KOR and JPN_HOME (max 2 concurrent)
        state = WorldMapEngine.ApplyAction(Atlas, state, day, "strike_region", "JPN", "JPN_KOR").State;
        state = WorldMapEngine.ApplyAction(Atlas, state, day, "strike_region", "JPN", "JPN_HOME").State;
        state = AdvanceUntilOperationDone(state, "JPN_KOR", ref day);
        state = AdvanceUntilOperationDone(state, "JPN_HOME", ref day);

        // Now capture USA_WEST
        var west = WorldMapEngine.ApplyAction(Atlas, state, day, "strike_region", "USA", "USA_WEST");
        Assert.True(west.Success, west.Message);
        state = AdvanceUntilOperationDone(west.State, "USA_WEST", ref day);
        Assert.True(state.BattleReports!.Last(b => b.TargetRegionId == "USA_WEST").AttackerWon,
            state.BattleReports!.Last(b => b.TargetRegionId == "USA_WEST").Summary);

        var hold = WorldMapEngine.ApplyAction(Atlas, state, day, "peace", "JPN");
        var peace = WorldMapEngine.ApplyAction(Atlas, state, day, "peace_withdraw", "JPN");
        Assert.True(peace.Success);
        Assert.Equal(hold.State.NationOpinions["JPN"] + 50, peace.State.NationOpinions["JPN"]);
        Assert.Equal(WorldDiplomaticStatus.Neutral, peace.State.NationRelations["JPN"]);
        Assert.Equal(WorldDiplomaticStatus.AtWar, peace.State.NationRelations["USA"]);
        Assert.Equal("CHN", peace.State.RegionControllers["USA_WEST"]);
        Assert.Equal("JPN", peace.State.RegionControllers["JPN_KOR"]);
        Assert.Equal("JPN", peace.State.RegionControllers["JPN_HOME"]);
        Assert.Equal("CHN", hold.State.RegionControllers["JPN_HOME"]);
        Assert.Equal("CHN", state.RegionControllers["JPN_HOME"]);
    }

    [Fact]
    public void SeaRoutesAreNotLandBorders_AndAdvancingIsIdempotent()
    {
        var state = WorldMapEngine.ApplyAction(Atlas, WorldMapEngine.CreateInitial(Atlas), 0, "declare_war", "JPN").State;
        var land = WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_KOR");
        var sea = WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_HOME");
        Assert.Equal("CHN_NORTH", land.OriginRegionId);
        Assert.Equal(new WorldSupplyCost(60, 18), land.Supply);
        Assert.Equal(new WorldSupplyCost(100, 22), sea.Supply);
        Assert.True(sea.TotalDays > land.TotalDays);
        state = WorldMapEngine.AdvanceDay(Atlas, state, 2).State;
        var plan = WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_KOR");
        state = WorldMapEngine.ApplyAction(Atlas, state, 2, "strike_region", "JPN", "JPN_KOR").State;
        Assert.Same(state, WorldMapEngine.AdvanceDay(Atlas, state, 2).State);
        Assert.Same(state, WorldMapEngine.AdvanceDay(Atlas, state, 1).State);
        var jump = WorldMapEngine.AdvanceDay(Atlas, state, 2 + plan.TotalDays);
        var battle = Assert.Single(jump.CompletedBattles);
        Assert.Equal(plan.EstAttackerLoss, battle.AttackerLoss);
        Assert.Equal(plan.EstDefenderLoss, battle.DefenderLoss);
        Assert.Equal(state.NationStrength["CHN"] - battle.AttackerLoss, jump.State.NationStrength["CHN"]);
        for (int d = 3; d <= jump.State.CurrentDay; d++) state = WorldMapEngine.AdvanceDay(Atlas, state, d).State;
        Assert.Equal(JsonSerializer.Serialize(state), JsonSerializer.Serialize(jump.State));
    }

    [Fact]
    public void EmbargoRequiresDeescalation_AndDeclarationPreviewDoesNotDependOnClickedProvince()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        state.NationRelations["GBR"] = WorldDiplomaticStatus.Embargoed;
        state.NationThreat!["GBR"] = 39;
        state.NationOpinions["GBR"] = -32;
        Assert.False(WorldMapEngine.ApplyAction(Atlas, state, 0, "trade", "GBR").Success);
        Assert.False(WorldMapEngine.ApplyAction(Atlas, state, 0, "declare_war", "GBR", "USA_WEST").Success);
        var first = WorldMapEngine.ApplyAction(Atlas, state, 0, "declare_war", "GBR", "GBR_HOME");
        var second = WorldMapEngine.ApplyAction(Atlas, state, 0, "declare_war", "GBR", "IND_RAJ");
        Assert.True(first.Success && second.Success);
        Assert.Equal(first.Reactions, second.Reactions);
        Assert.False(WorldMapEngine.ApplyAction(Atlas, first.State, 0, "deter", "GBR").Success);
        var calm = WorldMapEngine.AdvanceDay(Atlas, state, 5);
        Assert.True(WorldMapEngine.ApplyAction(Atlas, calm.State, 5, "trade", "GBR").Success);
    }

    [Fact]
    public void InterventionRequiresNoticeAndOngoingWar_AndRespectsBilateralTruce()
    {
        var s = WorldMapEngine.CreateInitial(Atlas) with { CoalitionMembers = ["GBR", "USA"], WorldTension = 95 };
        s.NationRelations["JPN"] = WorldDiplomaticStatus.AtWar;
        foreach (string code in s.CoalitionMembers!)
        {
            s.NationRelations[code] = WorldDiplomaticStatus.Embargoed;
            s.NationThreat![code] = 100;
            s.NationOpinions[code] = -100;
        }
        var alerted = WorldMapEngine.AdvanceDay(Atlas, s, 1);
        Assert.True(alerted.ShouldPause);
        Assert.Equal(4, alerted.State.InterventionDays!["GBR"]);
        Assert.False(alerted.State.InterventionDays.ContainsKey("USA"));
        var peace = WorldMapEngine.ApplyAction(Atlas, alerted.State, 1, "peace", "JPN");
        Assert.Empty(WorldMapEngine.GetAtWarNations(WorldMapEngine.AdvanceDay(Atlas, peace.State, 10).State));
        var war = WorldMapEngine.AdvanceDay(Atlas, alerted.State, 4).State;
        Assert.Equal(WorldDiplomaticStatus.AtWar, war.NationRelations["GBR"]);
        var treaty = WorldMapEngine.ApplyAction(Atlas, war, 4, "peace", "GBR");
        Assert.True(treaty.Success);
        Assert.DoesNotContain("GBR", WorldMapEngine.GetCoalitionMembers(treaty.State));
        var after = WorldMapEngine.AdvanceDay(Atlas, treaty.State with { CoalitionMembers = ["GBR"] }, 18);
        Assert.NotEqual(WorldDiplomaticStatus.AtWar, after.State.NationRelations["GBR"]);
    }

    [Fact]
    public void WeakenedArmyCanLoseOffenseAndCounterattack_EvenInOneWar()
    {
        var s = WorldMapEngine.CreateInitial(Atlas);
        s.NationStrength["CHN"] = 200;
        s.NationRelations["JPN"] = WorldDiplomaticStatus.AtWar;
        var launch = WorldMapEngine.ApplyAction(Atlas, s, 0, "strike_region", "JPN", "JPN_KOR");
        var failed = WorldMapEngine.AdvanceDay(Atlas, launch.State, launch.StartedOperation!.TotalDays);
        Assert.False(Assert.Single(failed.CompletedBattles).AttackerWon);
        Assert.Equal("JPN", failed.State.RegionControllers["JPN_KOR"]);
        s.RegionControllers["JPN_KOR"] = "CHN";
        var counter = WorldMapEngine.AdvanceDay(Atlas, s, 4);
        Assert.Single(counter.State.ActiveOperations!);
        var returned = WorldMapEngine.ApplyAction(Atlas, counter.State, 4, "liberate_return", "JPN", "JPN_KOR");
        Assert.Empty(returned.State.ActiveOperations!);
        var recaptured = WorldMapEngine.AdvanceDay(Atlas, counter.State, 4 + WorldMapEngine.CounterAttackTotalDays);
        Assert.True(Assert.Single(recaptured.CompletedBattles).AttackerWon);
        Assert.Equal("JPN", recaptured.State.RegionControllers["JPN_KOR"]);
    }

    private static CampaignSession LaunchAt(Scenario scenario, int plan, int day)
    {
        var session = new CampaignSession(scenario, scenario.Plans[plan]);
        session.StepTo(day - 2);
        Assert.True(session.ApplyWorldMapAction(Atlas, "declare_war", "JPN").Result.Success);
        session.StepTo(day);
        Assert.True(session.ApplyWorldMapAction(Atlas, "strike_region", "JPN", "JPN_KOR").Result.Success);
        return session;
    }

    [Fact]
    public void SupplyIsChargedOnce_AndSavedBattleAndCheckpointResumeWithoutFutureInformation()
    {
        var scenario = LoadBaseScenario();
        var session = LaunchAt(scenario, 0, 2);
        var report = session.Step();
        var costs = report.Entries.Where(e => e.Reason == "战役补给").ToArray();
        Assert.Equal(2, costs.Length);
        Assert.Contains(costs, e => e.Site == "S" && e.Item == Cargo.Fuel && e.Change == -60);
        Assert.Contains(costs, e => e.Site == "F" && e.Item == Cargo.Goods && e.Change == -18);
        var clone = session.CloneIsolated();
        string file = Path.Combine(Path.GetTempPath(), $"tide-battle-{Guid.NewGuid():N}.json");
        try
        {
            SaveStore.Save(file, session, "战役中途");
            var loaded = SaveStore.Load(file, scenario).Session;
            foreach (var run in new[] { session, clone, loaded })
            {
                run.StepTo(8);
                Assert.Equal("CHN", run.WorldMap!.RegionControllers["JPN_KOR"]);
                Assert.Equal(session.AvailableWorldSupply, run.AvailableWorldSupply);
            }
            var fork = loaded.ForkBranch(777, "回到决战前", 6);
            Assert.Equal(6, fork.WorldMap!.CurrentDay);
            Assert.Equal("JPN", fork.WorldMap.RegionControllers["JPN_KOR"]);
            Assert.Equal(4, Assert.Single(fork.WorldMap.ActiveOperations!).DaysElapsed);
            fork.StepTo(8);
            Assert.Equal(session.AvailableWorldSupply, fork.AvailableWorldSupply);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void FuelShortagePausesThenWithdrawsWithoutTakingGoodsOrChangingOwnership()
    {
        var session = LaunchAt(LoadBaseScenario(), 2, 62);
        for (int i = 1; i <= WorldMapEngine.SupplyDelayLimit; i++)
        {
            var report = session.Step();
            Assert.DoesNotContain(report.Entries, e => e.Reason == "战役补给");
            Assert.True(session.LastWorldDayResult!.ShouldPause);
            if (i < WorldMapEngine.SupplyDelayLimit)
                Assert.Equal(0, Assert.Single(session.WorldMap!.ActiveOperations!).DaysElapsed);
        }
        Assert.False(Assert.Single(session.LastWorldDayResult!.CompletedBattles).AttackerWon);
        Assert.Empty(session.WorldMap!.ActiveOperations!);
        Assert.Equal("JPN", session.WorldMap.RegionControllers["JPN_KOR"]);
    }

    [Fact]
    public void GrandCampaignSettlesOperationsDailyAndPausesAtBattle()
    {
        var map = TheaterTopology.Load(File.ReadAllText(ResolveContentPath(TheaterTopology.FileName)));
        var live = LaunchAt(LoadBaseScenario(), 0, 90);
        var control = live.CloneIsolated();
        Assert.True(control.ApplyWorldMapAction(Atlas, "abort_operation", "JPN", "JPN_KOR").Result.Success);
        live.AdvanceGrandCampaignDays(map, 1);
        control.AdvanceGrandCampaignDays(map, 1);
        Assert.Equal(60, control.GrandCampaign!.Fuel - live.GrandCampaign!.Fuel);
        Assert.Equal(18, control.GrandCampaign.Goods - live.GrandCampaign.Goods);
        live.AdvanceGrandCampaignDays(map, 50, true);
        Assert.Equal(live.GrandCampaign.Day, live.WorldMap!.CurrentDay);
        Assert.Single(live.LastWorldDayResult!.CompletedBattles);
        Assert.Equal(96, live.GrandCampaign.Day);
    }

    [Fact]
    public void ReplayUsesActualOrdersAndRejectsFabricatedSuccess()
    {
        var scenario = LoadBaseScenario();
        var session = new CampaignSession(scenario, scenario.Plans[0]);
        var invalid = CommandEnvelope.WorldAction(session.NextRequestId(), "strike_region", "JPN", "JPN_HOME", "已占领");
        Assert.Equal(ReceiptStatus.Rejected, session.Submit(invalid, session.CurrentRevision).Status);
        Assert.Null(session.WorldMap);
        var command = CommandEnvelope.WorldAction(session.NextRequestId(), "declare_war", "JPN");
        var revision = session.CurrentRevision;
        var receipt = session.Submit(command, revision);
        Assert.Equal(ReceiptStatus.Accepted, receipt.Status);
        Assert.Equal(receipt with { Status = ReceiptStatus.DuplicateAccepted }, session.Submit(command, revision));
        Assert.Single(session.WorldMap!.RecentOps);
        Assert.Equal(WorldDiplomaticStatus.AtWar, session.WorldMap.NationRelations["JPN"]);
    }

    [Fact]
    public void GrandExportsCountPartnersOnceAndExcludeEmbargoes()
    {
        var map = TheaterTopology.Load(File.ReadAllText(ResolveContentPath(TheaterTopology.FileName)));
        var scenario = LoadBaseScenario();
        var session = new CampaignSession(scenario, scenario.Plans[0]);
        session.EnsureWorldMap(Atlas);
        var control = session.CloneIsolated();
        var dip = DiplomacyEngine.EvaluateSession(session);
        Assert.True(session.ApplyWorldMapAction(Atlas, "trade", "AUS").Result.Success);
        Assert.Equal(dip.TradePartnersCount + 1, WorldMapEngine.CountTradePartners(session.WorldMap, dip));
        var blocked = session.CloneIsolated();
        Assert.True(blocked.ApplyWorldMapAction(Atlas, "declare_war", "AUS").Result.Success);
        Assert.Equal(dip.TradePartnersCount, WorldMapEngine.CountTradePartners(blocked.WorldMap, dip));
        var state = WorldMapEngine.CreateInitial(Atlas);
        state.NationRelations["AUS"] = WorldDiplomaticStatus.Embargoed;
        Assert.Equal(dip.TradePartnersCount, WorldMapEngine.CountTradePartners(state, dip));
        control.AdvanceGrandCampaignDays(map, 1);
        session.AdvanceGrandCampaignDays(map, 1);
        Assert.Equal(control.GrandCampaign!.Goods - 5, session.GrandCampaign!.Goods);
        Assert.Equal(control.GrandCampaign.Treasury + 20, session.GrandCampaign.Treasury);
    }

    [Fact]
    public void SimultaneousBattlesReturnBothReports_AndReturningLaunchBaseCancelsOtherFront()
    {
        var s = WorldMapEngine.CreateInitial(Atlas);
        s.NationRelations["JPN"] = s.NationRelations["SOV"] = WorldDiplomaticStatus.AtWar;
        foreach (var (code, region) in new[] { ("JPN", "JPN_KOR"), ("SOV", "SOV_FE") })
            s = WorldMapEngine.ApplyAction(Atlas, s, 0, "strike_region", code, region).State;
        var day = WorldMapEngine.AdvanceDay(Atlas, s, 6);
        Assert.Equal(2, day.CompletedBattles.Length);
        Assert.All(day.CompletedBattles, r => Assert.Equal(6, r.EndDay));

        var later = WorldMapEngine.CreateInitial(Atlas);
        later.RegionControllers["JPN_HOME"] = "CHN";
        later.NationRelations["USA"] = WorldDiplomaticStatus.AtWar;
        var launch = WorldMapEngine.ApplyAction(Atlas, later, 0, "strike_region", "USA", "USA_WEST");
        Assert.Equal("JPN_HOME", launch.StartedOperation!.OriginRegionId);
        var withdrawn = WorldMapEngine.ApplyAction(Atlas, launch.State, 0, "liberate_return", "JPN", "JPN_HOME");
        Assert.True(withdrawn.Success);
        Assert.Empty(withdrawn.State.ActiveOperations!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EarlierMapSavesStillVerify_AndEditedSavesAreRejected(bool fiveFields)
    {
        var scenario = LoadBaseScenario();
        var session = new CampaignSession(scenario, scenario.Plans[0]);
        session.StepTo(3);
        session.EnsureWorldMap(Atlas);
        string file = Path.Combine(Path.GetTempPath(), $"tide-legacy-{Guid.NewGuid():N}.json");
        try
        {
            SaveStore.Save(file, session, "旧版地图");
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var world = root["session"]!["worldMap"]!.AsObject();
            if (fiveFields)
                foreach (var key in world.Select(kv => kv.Key).Skip(5).ToArray()) world.Remove(key);
            else
                Assert.True(world.Remove("recentReactions"));
            var original = JsonSerializer.SerializeToUtf8Bytes(new
            {
                header = root["header"], contentLock = root["contentLock"], session = root["session"]
            }, Scenario.JsonOptions);
            root["integrityHash"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(original));
            File.WriteAllText(file, root.ToJsonString());
            var loaded = SaveStore.Load(file, scenario).Session;
            Assert.Equal(3, loaded.WorldMap!.CurrentDay);
            loaded.Step();
            Assert.Equal(4, loaded.WorldMap.CurrentDay);
            world["nationStrength"]!["CHN"] = 999;
            File.WriteAllText(file, root.ToJsonString());
            Assert.Equal(PreflightStatus.Corrupted, SaveStore.Preflight(file, scenario).Status);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ReplayConsumesIdenticalSuppliesAndAbortStopsCosts()
    {
        var scenario = LoadBaseScenario();
        var session = LaunchAt(scenario, 0, 2);
        session.Step();
        session.ApplyWorldMapAction(Atlas, "abort_operation", "JPN", "JPN_KOR");
        var next = session.Step();
        Assert.DoesNotContain(next.Entries, e => e.Reason == "战役补给");
        var commands = session.CommandLog.Select(c => new ScheduledCommand(c.Day, c.Envelope)).ToArray();
        var replayed = ReplayVerifier.Replay(scenario, scenario.Plans[0], commands, 4);
        Assert.Contains(replayed[2].Entries, e => e.Reason == "战役补给");
        Assert.True(ReplayVerifier.CompareReports(session.History, replayed).Identical);
    }
}
