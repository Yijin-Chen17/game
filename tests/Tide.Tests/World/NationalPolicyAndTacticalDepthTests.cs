using Tide.Sim;
using Xunit;

namespace Tide.Tests;

public sealed class NationalPolicyAndTacticalDepthTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    [Fact]
    public void NationalLawsAndPolicyCards_EnforceCostsAndCooldownsAndModifyRealSeasonEconomy()
    {
        var baseline = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        baseline.EnsureWorldMap(Atlas);
        baseline.StepTo(12);

        var session = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        session.EnsureWorldMap(Atlas);

        // Initial 45 PP: switch TradeLaw -> OpenTrade (20 PP), equip card_eco_energy (12 PP), equip card_mil_logistics (12 PP)
        Assert.Equal(ReceiptStatus.Accepted, session.SetNationalLaw(Atlas, trade: TradeLawKind.OpenTrade).Status);
        Assert.Equal(5, WorldMapEngine.GetMaxActiveTradeDeals(session.WorldMap));

        // Immediate second law change blocked by 5-day cooldown
        Assert.Equal(ReceiptStatus.Rejected, session.SetNationalLaw(Atlas, eco: EconomyLawKind.PartialMobilization).Status);

        Assert.Equal(ReceiptStatus.Accepted, session.EquipPolicyCard(Atlas, "card_eco_energy").Status);
        Assert.Equal(ReceiptStatus.Accepted, session.EquipPolicyCard(Atlas, "card_mil_logistics").Status);
        Assert.Equal(10, WorldMapEngine.EffectiveRedeployOrgCost(session.WorldMap));

        // Step 12 days: PP regenerates, energy-saving card reduces daily traffic fuel demand by 14/day
        session.StepTo(12);
        int baseFuel = baseline.World.Stocks.Single(s => s.Id == "S").Fuel;
        int polFuel = session.World.Stocks.Single(s => s.Id == "S").Fuel;
        Assert.True(polFuel > baseFuel + 120,
            $"Energy-saving policy card should save substantial First Season fuel ({polFuel} vs {baseFuel}).");

        // Cooldown expired & PP regenerated: can now switch ConscriptionLaw -> TotalDefense (3 concurrent fronts!)
        Assert.Equal(ReceiptStatus.Accepted, session.SetNationalLaw(Atlas, con: ConscriptionLawKind.TotalDefense).Status);
        Assert.Equal(3, WorldMapEngine.GetMaxConcurrentPlayerOps(session.WorldMap));
    }

    [Fact]
    public void NationalFocusTree_EnforcesPrerequisitesCompletesOverTimeAndUnlocksPermanentSpirits()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        session.EnsureWorldMap(Atlas);

        // Tier 2 blocked until Tier 1 completes
        Assert.Equal(ReceiptStatus.Rejected, session.StartNationalFocus(Atlas, "foc_ind_grid").Status);

        // Start Tier 1 (10 days)
        Assert.Equal(ReceiptStatus.Accepted, session.StartNationalFocus(Atlas, "foc_ind_survey").Status);
        session.StepTo(10);

        var pol = NationalPolicyEngine.GetState(session.WorldMap);
        Assert.Null(pol.ActiveFocus);
        Assert.True(pol.HasFocus("foc_ind_survey"));
        Assert.True(pol.EraScore >= 10);

        // Tier 2 now unlocked; completing adds +1 permanent build slot and +15 MW power
        Assert.Equal(ReceiptStatus.Accepted, session.StartNationalFocus(Atlas, "foc_ind_grid").Status);
        session.StepTo(24);
        Assert.True(NationalPolicyEngine.GetState(session.WorldMap).HasFocus("foc_ind_grid"));
        Assert.True(RegionDevelopmentEngine.GetMaxBuildSlots(session.WorldMap) >= 3);
        Assert.True(NationalPolicyEngine.EvaluateModifiers(session.WorldMap).PowerMwBonus >= 15);
    }

    [Fact]
    public void CovertIntel_UnitVeterancy_AndOccupationPacification_DeliverTacticalAndEconomicPayoffs()
    {
        var state = WorldMapEngine.CreateInitial(Atlas);
        state = WorldMapEngine.ApplyAction(Atlas, state, 0, "declare_war", "JPN", "JPN_KOR").State;
        state = WorldMapEngine.AdvanceDay(Atlas, state, 3).State;

        var estBefore = WorldMapEngine.EstimateOperationPlan(Atlas, state, "JPN_KOR");

        // Covert Intel grants +15% Attack and -10% Enemy Defense
        var intelRes = WorldMapEngine.ApplyAction(Atlas, state, 3, "covert_intel", "JPN", "JPN_KOR");
        Assert.True(intelRes.Success);
        Assert.True(WorldMapEngine.IsIntelActive(intelRes.State, "JPN", 3));
        var estAfter = WorldMapEngine.EstimateOperationPlan(Atlas, intelRes.State, "JPN_KOR");
        Assert.True(estAfter.AttackPower > estBefore.AttackPower,
            $"Intel should boost attack power ({estAfter.AttackPower} > {estBefore.AttackPower}).");
        Assert.True(estAfter.DefensePower < estBefore.DefensePower,
            $"Intel should reduce enemy defense ({estAfter.DefensePower} < {estBefore.DefensePower}).");

        // Launch and complete assault on JPN_KOR -> units gain combat Xp & veterancy rank
        var launch = WorldMapEngine.ApplyAction(Atlas, intelRes.State, 3, "strike_region", "JPN", "JPN_KOR");
        Assert.True(launch.Success);
        var postBattle = WorldMapEngine.AdvanceDay(Atlas, launch.State, 12).State;
        Assert.Equal(WorldMapEngine.PlayerNationCode, WorldMapEngine.GetRegionController(Atlas, postBattle, "JPN_KOR"));
        Assert.True(WorldMapEngine.GetFormations(postBattle).Any(f => f.Xp >= 25 && WorldMapEngine.VeterancyRank(f) >= 1),
            "Formations that fight and capture a region should earn Veterancy Rank 1+.");

        // Occupation pacification boosts overseas resource extraction by +25% once compliance >= 80%
        var deiOwned = postBattle with
        {
            RegionControllers = new Dictionary<string, string>(postBattle.RegionControllers, StringComparer.Ordinal)
            {
                ["DEI_OIL"] = WorldMapEngine.PlayerNationCode
            }
        };
        var (oilBefore, _, _, _) = GrandCampaignEngine.EvaluateOverseasYield(Atlas, deiOwned, false, false, false);
        var pac1 = WorldMapEngine.ApplyAction(Atlas, deiOwned, 12, "pacify_region", "HOL", "DEI_OIL");
        Assert.True(pac1.Success);
        var pac2 = WorldMapEngine.ApplyAction(Atlas, pac1.State, 12, "pacify_region", "HOL", "DEI_OIL");
        Assert.True(pac2.Success);
        Assert.True(WorldMapEngine.GetRegionCompliance(Atlas, pac2.State, "DEI_OIL") >= 80);
        var (oilAfter, _, _, _) = GrandCampaignEngine.EvaluateOverseasYield(Atlas, pac2.State, false, false, false);
        Assert.True(oilAfter > oilBefore, $"Pacifying DEI_OIL >= 80% should boost extracted oil ({oilAfter} > {oilBefore}).");
    }

    [Fact]
    public void SaveLoad_RoundTripsNationalPolicyFocusesIntelAndCompliance()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Plans[0]);
        session.EnsureWorldMap(Atlas);
        Assert.Equal(ReceiptStatus.Accepted, session.SetNationalLaw(Atlas, eco: EconomyLawKind.PartialMobilization).Status);
        Assert.Equal(ReceiptStatus.Accepted, session.EquipPolicyCard(Atlas, "card_eco_builders").Status);
        Assert.Equal(ReceiptStatus.Accepted, session.StartNationalFocus(Atlas, "foc_mil_doctrine").Status);
        Assert.Equal(ReceiptStatus.Accepted, session.ApplyWorldMapAction(Atlas, "covert_intel", "JPN", "JPN_HOME").Receipt.Status);
        session.StepTo(4);

        string tempFile = Path.Combine(Path.GetTempPath(), $"tide_pol_test_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tempFile, session, "PolicyRoundTrip", new UiBookmark("S", 1));
            var loaded = SaveStore.Load(tempFile, BaseScenario);
            var pol = NationalPolicyEngine.GetState(loaded.Session.WorldMap);

            Assert.Equal(EconomyLawKind.PartialMobilization, pol.EconomyLaw);
            Assert.Equal("card_eco_builders", pol.EcoCardId);
            Assert.NotNull(pol.ActiveFocus);
            Assert.Equal("foc_mil_doctrine", pol.ActiveFocus!.Id);
            Assert.Equal(4, pol.ActiveFocus.DaysElapsed);
            Assert.True(WorldMapEngine.IsIntelActive(loaded.Session.WorldMap, "JPN", 4));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
            string bak = tempFile + ".bak";
            if (File.Exists(bak)) File.Delete(bak);
        }
    }
}
