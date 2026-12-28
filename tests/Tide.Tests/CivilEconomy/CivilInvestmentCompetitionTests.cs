using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilInvestmentCompetitionTests
{
    private static readonly Scenario Sc = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"content","base",Scenario.FileName)));
    private static readonly TheaterTopology Theater = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"content","scenarios",TheaterTopology.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    private static CampaignSession Source(string? existing = null)
    {
        var s = new CampaignSession(Sc,Sc.Select("port-escort"));
        s.EnsureWorldMap(Atlas);
        s.StepTo(Sc.Duration);
        Assert.Equal(ReceiptStatus.Accepted,s.EnterGrandCampaignMode(Theater).Status);
        if (existing != null) Assert.Equal(ReceiptStatus.Accepted,s.StartNationalProject(existing).Status);
        return s;
    }
    private static string Fingerprint(CampaignSession s) => JsonSerializer.Serialize(s.CaptureSessionSnapshot(),Scenario.JsonOptions);
    private static CivilInvestmentOpportunityResult Compare(CampaignSession s,string left,string right,int days,CancellationToken ct=default)
        => CivilInvestmentOpportunity.CompareChoices(Sc,s.CaptureSessionSnapshot(),s.PackOrder,Theater,Atlas,left,right,days,ct);

    [Fact]
    public void TwoRealOrdersReuseIndependentOpeningBalancesAndEqualActualDailySessionCommands()
    {
        var s=Source("proj_elec_rail");
        var a=Source("proj_elec_rail");
        var b=Source("proj_elec_rail");
        string before=Fingerprint(s);
        var r=Compare(s,"proj_control_line","proj_urban_grid",30);
        Assert.True(r.Available);
        Assert.True(r.IsCompetition);
        Assert.Equal(s.CurrentRevision,r.BaseRevision);
        Assert.Equal(r.BaselineQuote!.Before,r.Quote!.Before);
        Assert.Equal(NationalProjectBalances.From(s.GrandCampaign!),r.Quote.Before);
        Assert.Equal(ReceiptStatus.Accepted,a.StartNationalProject("proj_control_line").Status);
        Assert.Equal(ReceiptStatus.Accepted,b.StartNationalProject("proj_urban_grid").Status);
        Assert.Equal(NationalProjectBalances.From(a.GrandCampaign!),r.BaselineQuote.After);
        Assert.Equal(NationalProjectBalances.From(b.GrandCampaign!),r.Quote.After);
        for(int i=0;i<30;i++)
        {
            Assert.Equal(ReceiptStatus.Accepted,a.AdvanceGrandCampaignDays(Theater,1,pauseForDecision:true).Status);
            Assert.Equal(ReceiptStatus.Accepted,b.AdvanceGrandCampaignDays(Theater,1,pauseForDecision:true).Status);
        }
        Assert.Equal(CivilInvestmentEndpoint.From(a.GrandCampaign!),r.Baseline);
        Assert.Equal(CivilInvestmentEndpoint.From(b.GrandCampaign!),r.Draft);
        Assert.Equal(0,r.Baseline!.FreeSlots);
        Assert.Equal(0,r.Draft!.FreeSlots);
        Assert.Equal(before,Fingerprint(s));
    }

    [Fact]
    public void InvestmentAccountingUsesAll120ClosesBeyondTheRollingSaveWindow()
    {
        var source = Source();
        var snapshot = source.CaptureSessionSnapshot();
        var r = CivilInvestmentOpportunity.Compare(Sc, snapshot, source.PackOrder, Theater, Atlas, "proj_control_line", 120);
        Assert.Equal(120, r.ComparedDays);
        Assert.All(r.BaselineLedger!.Lines, x => Assert.Equal(0, x.Cost));
        var actual = Source("proj_control_line");
        int accumulated = 0;
        for (int d = 0; d < 120; d++)
        {
            actual.AdvanceGrandCampaignDays(Theater, 1, pauseForDecision: true);
            accumulated += actual.GrandCampaign!.LastFlow.GoodsDelta;
        }
        var line = r.DraftLedger!.Goods;
        Assert.Equal(source.GrandCampaign!.Goods, line.Before);
        Assert.Equal(r.Quote!.Before.Goods - r.Quote.After!.Goods, line.Cost);
        Assert.Equal(accumulated, line.Flow.Plan);
        Assert.Equal(actual.GrandCampaign!.Goods, line.Flow.Closing);
        Assert.All(r.DraftLedger.Lines, x => Assert.True(x.Reconciles));
    }

    [Fact]
    public void AtCapacityEqualClosingBalancesCanConcealUnequalCostsAndOverflow()
    {
        var source = Source();
        var snap = source.CaptureSessionSnapshot() with { GrandCampaign = source.GrandCampaign! with
            { Goods = GrandStockLimits.Goods, ControlUnits = GrandStockLimits.Control } };
        var r = CivilInvestmentOpportunity.CompareChoices(Sc, snap, source.PackOrder, Theater, Atlas,
            "proj_control_line", "proj_urban_grid", 90);
        // Starting at capacity does not imply a return to capacity after the project cost.
        Assert.Equal(49554, r.BaselineLedger!.Goods.Flow.Closing);
        Assert.Equal(0, r.BaselineLedger.Goods.Flow.Overflow);
        var saturated = CivilInvestmentOpportunity.CompareChoices(Sc, snap, source.PackOrder, Theater, Atlas,
            "proj_elec_rail", "proj_urban_grid", 90);
        var a = saturated.BaselineLedger!.Control;
        var b = saturated.DraftLedger!.Control;
        Assert.Equal(GrandStockLimits.Control, a.Flow.Closing);
        Assert.Equal(a.Flow.Closing, b.Flow.Closing);
        Assert.NotEqual(a.Cost, b.Cost);
        Assert.NotEqual(a.Flow.Overflow, b.Flow.Overflow);
        Assert.Equal(b.Flow.Plan - a.Flow.Plan - (b.Cost - a.Cost), b.Flow.Overflow - a.Flow.Overflow);
        Assert.True(a.Reconciles && b.Reconciles);
    }

    [Fact]
    public void ActualPlaythroughCatchesUpThenReversesOnlyOnTheFollowingDay()
    {
        var source = Source("proj_elec_rail");
        var a = Source("proj_elec_rail");
        var b = Source("proj_elec_rail");
        a.StartNationalProject("proj_control_line");
        b.StartNationalProject("proj_urban_grid");
        var result = Compare(source,"proj_control_line","proj_urban_grid",120);
        Assert.Equal(120, result.Daily.Length);
        foreach (var row in result.Daily)
        {
            a.AdvanceGrandCampaignDays(Theater, 1, pauseForDecision: true);
            b.AdvanceGrandCampaignDays(Theater, 1, pauseForDecision: true);
            Assert.Equal(a.GrandCampaign!.Date, row.Date);
            Assert.Equal(b.GrandCampaign!.Goods - a.GrandCampaign.Goods, row.Difference(1));
        }
        var days = result.Daily;
        Assert.Equal(new[] { 100, 96, 0, -4, -24 }, new[] { 0, 89, 113, 114, 119 }.Select(i => days[i].Difference(1)));
        Assert.Equal(new InvestmentTurningPoints(100, new DateOnly(1936,7,22), new DateOnly(1936,7,23)),
            InvestmentTurningPoints.Read(days, 1));
        Assert.Null(InvestmentTurningPoints.Read(days[..114], 1).FirstReversal);
        Assert.Null(InvestmentTurningPoints.Read(days[..90], 1).FirstTie);
        Assert.Equal(default(InvestmentTurningPoints), InvestmentTurningPoints.Read(days, 2));
        Assert.Equal(default(InvestmentTurningPoints), InvestmentTurningPoints.Read([], 1));
        var reverse = Compare(source, "proj_urban_grid", "proj_control_line", 120);
        Assert.Equal(InvestmentTurningPoints.Read(days, 1) with { OpeningGap = -100 },
            InvestmentTurningPoints.Read(reverse.Daily, 1));
    }

    [Fact]
    public void SwapReversesEndpointAndSelectedEligibilityWithoutIndependentForecastDrift()
    {
        var s=Source("proj_elec_rail");
        var ab=Compare(s,"proj_control_line","proj_urban_grid",7);
        var ba=Compare(s,"proj_urban_grid","proj_control_line",7);
        Assert.True(ab.Available);
        Assert.True(ba.Available);
        Assert.Equal(ab.BaselineLedger,ba.DraftLedger);
        Assert.Equal(ab.DraftLedger,ba.BaselineLedger);
        Assert.Equal(ab.Baseline,ba.Draft);
        Assert.Equal(ab.Draft,ba.Baseline);
        Assert.Equal(ab.BaselineQuote,ba.Quote);
        Assert.Equal(ab.Quote,ba.BaselineQuote);
        foreach(var row in ab.Alternatives)
        {
            var reverse=ba.Alternatives.Single(x=>x.ProjectId==row.ProjectId);
            Assert.Equal(row.BaselineSelected,reverse.DraftSelected);
            Assert.Equal(row.DraftSelected,reverse.BaselineSelected);
            Assert.Equal(row.BaselineFirstEligible,reverse.DraftFirstEligible);
            Assert.Equal(row.DraftFirstEligible,reverse.BaselineFirstEligible);
        }
    }

    [Fact]
    public void SameOpeningWithTwoFreeSlotsDoesNotFalselyClaimProjectsAreExclusive()
    {
        var s=Source();
        var r=Compare(s,"proj_control_line","proj_urban_grid",7);
        Assert.True(r.Available);
        var control=r.Alternatives.Single(x=>x.ProjectId=="proj_control_line");
        var urban=r.Alternatives.Single(x=>x.ProjectId=="proj_urban_grid");
        Assert.True(control.BaselineSelected);
        Assert.Null(control.BaselineFirstEligible);
        Assert.Equal(r.BaseDate,control.DraftFirstEligible);
        Assert.True(urban.DraftSelected);
        Assert.Null(urban.DraftFirstEligible);
        Assert.Equal(r.BaseDate,urban.BaselineFirstEligible);
        Assert.Equal(1,r.Baseline!.FreeSlots);
        Assert.Equal(1,r.Draft!.FreeSlots);
    }

    [Fact]
    public void OneInvalidChoicePreventsBothEndpointsAndExplicitDuplicateIsRejected()
    {
        var s=Source("proj_elec_rail");
        string before=Fingerprint(s);
        var bad=Compare(s,"proj_elec_rail","proj_urban_grid",7);
        Assert.False(bad.Available);
        Assert.Contains("A案",bad.UnavailableReason);
        Assert.Null(bad.BaselineLedger);
        Assert.Null(bad.DraftLedger);
        Assert.False(bad.BaselineQuote!.CanStart);
        Assert.True(bad.Quote!.CanStart);
        Assert.Null(bad.Baseline);
        Assert.Null(bad.Draft);
        Assert.Empty(bad.Alternatives);
        var wrong=Compare(s,"proj_urban_grid","proj_elec_rail",7);
        Assert.False(wrong.Available);
        Assert.Contains("B案",wrong.UnavailableReason);
        Assert.False(Compare(s,"proj_urban_grid","proj_urban_grid",7).Available);
        Assert.False(Compare(s,"other-project","proj_urban_grid",7).Available);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>Compare(s,"proj_control_line","proj_urban_grid",120,cts.Token));
        Assert.Equal(before,Fingerprint(s));
    }

    [Fact]
    public void OldAndRecentLedgerSavedSourcesRemainIdenticalAfterBothBranchOrders()
    {
        var s=Source("proj_elec_rail");
        s.AdvanceGrandCampaignDays(Theater,4);
        var directory=Path.Combine(Path.GetTempPath(),"civil-competition-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach(bool old in new[]{true,false})
            {
                var snap=s.CaptureSessionSnapshot();
                if(old) snap=snap with { GrandCampaign=snap.GrandCampaign! with {RecentCivilLedger=null} };
                var toSave=CampaignSession.FromSessionSnapshot(Sc,snap,s.PackOrder);
                var path=Path.Combine(directory,old?"old.tide":"new.tide");
                SaveStore.Save(path,toSave,"civil competition test");
                var loaded=SaveStore.Load(path,Sc).Session;
                loaded.AttachWorldAtlas(Atlas);
                string before=Fingerprint(loaded);
                Assert.True(Compare(loaded,"proj_control_line","proj_urban_grid",7).Available);
                Assert.Equal(before,Fingerprint(loaded));
                if(old) Assert.Null(loaded.GrandCampaign!.RecentCivilLedger);
                else Assert.Equal(4,loaded.GrandCampaign!.RecentCivilLedger!.Length);
            }
        }
        finally {Directory.Delete(directory,true);}
    }

    [Fact]
    public void ActualCompetitionAuditChecksLastSlotAsymmetricCompletionAndSharedProposalCutoff()
    {
        var report=CivilInvestmentCompetitionAudit.Run(Sc,Theater,Atlas,"port-escort");
        Assert.True(report.Passed,report.Markdown);
        Assert.Contains("1936-06-28",report.Markdown);
        Assert.Contains("1936-07-28",report.Markdown);
    }
}
