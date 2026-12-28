using Tide.Sim;

namespace Tide.Tests;

public sealed class S6BMilitaryTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void TenReferenceDuels_AndSixAdvantageBoundaries_MatchWarBalancePy()
    {
        // All 10 golden duel cases from checks/war_balance.py
        (CombatSideSpec L, CombatSideSpec R, int P1, int P2, int Days, int LOrg, int ROrg)[] cases =
        [
            (new("MG"), new("EG"), 183, 8, 1, 96, 20),
            (new("MG"), new("LG"), 179, 27, 2, 92, 0),
            (new("MA"), new("EA"), 209, 6, 1, 96, 20),
            (new("MA"), new("LA"), 209, 16, 1, 96, 20),
            (new("MS"), new("ES"), 196, 11, 1, 96, 20),
            (new("MS"), new("LS"), 196, 26, 2, 92, 0),
            (new("MG", Obstruction: 40), new("LG", Count: 3, Prepared: true), 118, 101, 5, 25, 25),
            (new("MG", Obstruction: 40, Support: 20), new("LG", Count: 3, Prepared: true), 149, 101, 4, 56, 8),
            (new("MG", Obstruction: 40, Isolated: true), new("LG", Count: 3, Prepared: true), 55, 101, 3, 20, 71),
            (new("EG"), new("EG"), 30, 30, 5, 25, 25)
        ];

        foreach (var c in cases)
        {
            var res = MilitaryEngine.SimulateDuel(c.L, c.R);
            Assert.Equal(c.P1, res.Days[0].LeftPower);
            Assert.Equal(c.P2, res.Days[0].RightPower);
            Assert.Equal(c.Days, res.Days.Length);
            Assert.Equal(c.LOrg, res.FinalLeftOrg);
            Assert.Equal(c.ROrg, res.FinalRightOrg);
        }

        // All 6 advantage tier boundary values
        Assert.Equal(
            [AdvantageTier.Stalemate, AdvantageTier.Slight, AdvantageTier.Slight, AdvantageTier.Clear, AdvantageTier.Clear, AdvantageTier.Overwhelming],
            new[] { 124, 125, 199, 200, 399, 400 }.Select(k => MilitaryEngine.Classify(k, 100)).ToArray());
    }

    [Fact]
    public void ContinuousRotations_AndSevenNationScheduling_MatchWarBalancePy()
    {
        var waves = MilitaryEngine.SimulateRotations("LG", 3, 3);
        Assert.Equal(3, waves.Length);
        Assert.Equal((3, 79, 97, 0), (waves[0].DaysFought, waves[0].ModernOrg, waves[0].ModernCondition, waves[0].EnemyOrg));
        Assert.Equal((3, 54, 93, 9), (waves[1].DaysFought, waves[1].ModernOrg, waves[1].ModernCondition, waves[1].EnemyOrg));
        Assert.Equal((3, 21, 87, 31), (waves[2].DaysFought, waves[2].ModernOrg, waves[2].ModernCondition, waves[2].EnemyOrg));

        // Unshifted 7-nation simultaneous pressure tops out at 5 even with infinite resources
        var unshifted = MilitaryEngine.SolveSchedule(MilitaryEngine.StandardSevenJobs);
        Assert.Equal(5, unshifted.CompletedCount);
        Assert.Equal(2400, unshifted.FuelCost);
        Assert.Equal(752, unshifted.GoodsCost);

        var infiniteRes = MilitaryEngine.SolveSchedule(MilitaryEngine.StandardSevenJobs, fuelBudget: 99999, goodsBudget: 99999);
        Assert.Equal(5, infiniteRes.CompletedCount);

        // Adding 1 naval group reaches 6; adding 1 air + 2 naval reaches 7
        Assert.Equal(6, MilitaryEngine.SolveSchedule(MilitaryEngine.StandardSevenJobs, capacityPool: "GGGAASSS").CompletedCount);
        Assert.Equal(7, MilitaryEngine.SolveSchedule(MilitaryEngine.StandardSevenJobs, capacityPool: "GGGAAASSSS").CompletedCount);

        // Diplomatic stagger of US (D8) & Italy (D9) reaches 7/7 with exact 3520 fuel & 1072 goods!
        var shifted = MilitaryEngine.SolveSchedule(MilitaryEngine.BuildStaggeredJobs(true));
        Assert.Equal(7, shifted.CompletedCount);
        Assert.Equal(3520, shifted.FuelCost);
        Assert.Equal(1072, shifted.GoodsCost);
    }

    [Fact]
    public void TenDayCoalitionFronts_MatchAllFourWarBalanceScenarios()
    {
        Assert.Equal(3, MilitaryEngine.SimulateTenDayCampaign(ForceEra.PreWar, rotateLandDay7: false).HeldCount);
        Assert.Equal(2, MilitaryEngine.SimulateTenDayCampaign(ForceEra.LateWar, rotateLandDay7: false).HeldCount);
        Assert.Equal(3, MilitaryEngine.SimulateTenDayCampaign(ForceEra.LateWar, rotateLandDay7: true).HeldCount);
        Assert.Equal(3, MilitaryEngine.SimulateTenDayCampaign(ForceEra.LateWar, rotateLandDay7: false, absentPowerTag: "德").HeldCount);
    }

    [Fact]
    public void SessionIntegration_EscortOccupation_DiplomacyAbsence_AndDirectivePersistence()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(35);

        // On Day 35 of port-escort, S1 carrier group must show BusyInCampaign = true (escort active D32-D60)
        var snap = session.EvaluateMilitary();
        var s1 = snap.Formations.Single(f => f.Id == "S1");
        Assert.True(s1.BusyInCampaign);

        // Commit custom military directive and verify SaveStore roundtrip
        var customDir = new MilitaryDirective(ForceEra.LateWar, RotateLandDay7: false, StaggerSchedule: false, SyncDiplomacyAbsences: false, ManualAbsentPower: "德");
        var rc = session.Submit(CommandEnvelope.MilitaryOrder(session.NextRequestId("test"), customDir), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        Assert.Equal(3, session.EvaluateMilitary().TenDayWargame.HeldCount); // Germany absent -> holds 3/3 even without rotation!

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s6b_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "S6B军务存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.Equal(customDir, loaded.Session.MilitaryDirective);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }
}
