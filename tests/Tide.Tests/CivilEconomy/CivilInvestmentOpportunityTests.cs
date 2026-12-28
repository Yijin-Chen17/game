using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilInvestmentOpportunityTests
{
    private static readonly Scenario Sc = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"content","base",Scenario.FileName)));
    private static readonly TheaterTopology Theater = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"content","scenarios",TheaterTopology.FileName)));
    private static readonly WorldAtlas Atlas = WorldAtlas.Default;

    private static CampaignSession Start()
    {
        var s = new CampaignSession(Sc,Sc.Select("port-escort"));
        s.EnsureWorldMap(Atlas);
        s.StepTo(Sc.Duration);
        Assert.Equal(ReceiptStatus.Accepted,s.EnterGrandCampaignMode(Theater).Status);
        return s;
    }

    private static CivilInvestmentOpportunityResult Compare(CampaignSession s, string id, int days, CancellationToken ct = default) =>
        CivilInvestmentOpportunity.Compare(s.Scenario,s.CaptureSessionSnapshot(),s.PackOrder,Theater,Atlas,id,days,ct);

    [Fact]
    public void SameOpeningSevenDayForecastEqualsAuthoritativeIndependentDailyCommandsWithoutLiveChanges()
    {
        var original=Start();
        var baseCopy=Start();
        var draftCopy=Start();
        string before=JsonSerializer.Serialize(original.CaptureSessionSnapshot(),Scenario.JsonOptions);
        var r=Compare(original,"proj_urban_grid",7);
        Assert.True(r.Available);
        Assert.Equal(7,r.ComparedDays);
        Assert.Equal(original.CurrentRevision,r.BaseRevision);
        Assert.Null(r.DraftCompletion);
        Assert.Equal(r.Quote!.Before,NationalProjectBalances.From(original.GrandCampaign!));
        Assert.Equal(ReceiptStatus.Accepted,draftCopy.StartNationalProject("proj_urban_grid").Status);
        Assert.Equal(r.Quote.After,NationalProjectBalances.From(draftCopy.GrandCampaign!));
        for(int i=0;i<7;i++)
        {
            Assert.Equal(ReceiptStatus.Accepted,baseCopy.AdvanceGrandCampaignDays(Theater,1,pauseForDecision:true).Status);
            Assert.Equal(ReceiptStatus.Accepted,draftCopy.AdvanceGrandCampaignDays(Theater,1,pauseForDecision:true).Status);
        }
        Assert.Equal(CivilInvestmentEndpoint.From(baseCopy.GrandCampaign!),r.Baseline);
        Assert.Equal(CivilInvestmentEndpoint.From(draftCopy.GrandCampaign!),r.Draft);
        Assert.Equal(before,JsonSerializer.Serialize(original.CaptureSessionSnapshot(),Scenario.JsonOptions));
        Assert.Null(original.GrandCampaign!.RecentCivilLedger);
    }

    [Fact]
    public void ExistingRailConsumesOneSlotAndUrbanDraftDefersControlLineExactlyUntilCompletion()
    {
        var s=Start();
        Assert.Equal(ReceiptStatus.Accepted,s.StartNationalProject("proj_elec_rail").Status);
        var shortResult=Compare(s,"proj_urban_grid",30);
        var blocked=shortResult.Alternatives.Single(a=>a.ProjectId=="proj_control_line");
        Assert.Equal(shortResult.BaseDate,blocked.BaselineFirstEligible);
        Assert.Null(blocked.DraftFirstEligible);
        Assert.Contains("上限",blocked.DraftEndStatus);
        Assert.Equal(0,shortResult.Draft!.FreeSlots);
        var longResult=Compare(s,"proj_urban_grid",90);
        var freed=longResult.Alternatives.Single(a=>a.ProjectId=="proj_control_line");
        Assert.Equal(longResult.BaseDate.AddDays(90),longResult.DraftCompletion);
        Assert.Equal(longResult.DraftCompletion,freed.DraftFirstEligible);
        Assert.Equal(1,longResult.Draft!.FreeSlots);
        Assert.True(longResult.Draft.HouseholdCoveragePct>=longResult.Baseline!.HouseholdCoveragePct);
        Assert.False(s.GrandCampaign!.IsProjectActive("proj_urban_grid"));
    }

    [Fact]
    public void ForecastEndsOnSharedActualPendingDecisionDateAndDoesNotAnswerIt()
    {
        var s=Start();
        var previous=new DateOnly(1936,9,14);
        s.AdvanceGrandCampaignDays(Theater,previous.DayNumber-s.GrandCampaign!.Date.DayNumber,pauseForDecision:true);
        Assert.Equal(previous,s.GrandCampaign!.Date);
        Assert.Null(s.GrandCampaign.PendingDecision);
        var result=Compare(s,"proj_urban_grid",30);
        Assert.True(result.Available);
        Assert.Equal(1,result.ComparedDays);
        Assert.Contains("待批复",result.StopReason);
        Assert.Equal(previous.AddDays(1),result.Baseline!.Date);
        Assert.Equal(result.Baseline.Date,result.Draft!.Date);
        Assert.Null(s.GrandCampaign.PendingDecision);
        s.AdvanceGrandCampaignDays(Theater,1,pauseForDecision:true);
        Assert.NotNull(s.GrandCampaign!.PendingDecision);
        var pending=Compare(s,"proj_urban_grid",30);
        Assert.False(pending.Available);
        Assert.Equal(0,pending.ComparedDays);
        Assert.Contains("待批复",pending.UnavailableReason);
    }

    [Fact]
    public void FirstSeasonBlockedAndStaleResourceOrConstructionConditionsCannotProduceFakeBranch()
    {
        var first=new CampaignSession(Sc,Sc.Select("port-escort"));
        Assert.False(Compare(first,"proj_urban_grid",7).Available);
        var s=Start();
        Assert.False(Compare(s,"not-an-investment",7).Available);
        Assert.Equal(ReceiptStatus.Accepted,s.StartNationalProject("proj_urban_grid").Status);
        var already=Compare(s,"proj_urban_grid",7);
        Assert.False(already.Available);
        Assert.Contains("施工队列",already.UnavailableReason);
        Assert.Null(already.Baseline);
        Assert.Empty(already.Alternatives);
        Assert.Equal(ReceiptStatus.Accepted,s.StartNationalProject("proj_elec_rail").Status);
        var full=Compare(s,"proj_control_line",7);
        Assert.False(full.Available);
        Assert.Contains("上限",full.UnavailableReason);
        var opening=Start();
        var scarce=CampaignSession.FromSessionSnapshot(Sc,opening.CaptureSessionSnapshot() with
        {
            GrandCampaign=opening.GrandCampaign! with { ControlUnits=0 }
        },opening.PackOrder);
        var shortage=Compare(scarce,"proj_urban_grid",7);
        Assert.False(shortage.Available);
        Assert.Contains("控制件缺",shortage.UnavailableReason);
        Assert.Null(shortage.Draft);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>Compare(s,"proj_control_line",120,cts.Token));
        Assert.Throws<ArgumentOutOfRangeException>(()=>Compare(s,"proj_control_line",1));
    }

    [Fact]
    public void OldShapeAndActualRecentLedgerSaveRoundTripDoNotAcquireAnyHypotheticalHistory()
    {
        var s=Start();
        s.AdvanceGrandCampaignDays(Theater,4);
        var root=Path.Combine(Path.GetTempPath(),"civil-opportunity-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach(bool old in new[]{false,true})
            {
                var snap=s.CaptureSessionSnapshot();
                if(old) snap=snap with { GrandCampaign=snap.GrandCampaign! with { RecentCivilLedger=null } };
                var toSave=CampaignSession.FromSessionSnapshot(Sc,snap,s.PackOrder);
                string path=Path.Combine(root,old?"old.tide":"new.tide");
                SaveStore.Save(path,toSave,"civil forecast test");
                var load=SaveStore.Load(path,Sc).Session;
                load.AttachWorldAtlas(Atlas);
                string before=JsonSerializer.Serialize(load.CaptureSessionSnapshot(),Scenario.JsonOptions);
                var result=Compare(load,"proj_urban_grid",7);
                Assert.True(result.Available);
                Assert.Equal(before,JsonSerializer.Serialize(load.CaptureSessionSnapshot(),Scenario.JsonOptions));
                if(old) Assert.Null(load.GrandCampaign!.RecentCivilLedger);
                else Assert.Equal(4,load.GrandCampaign!.RecentCivilLedger!.Length);
            }
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void ActualCliAuditPassesAndIncludesObservedNinetyDayOpportunityDelay()
    {
        var report=CivilInvestmentOpportunityAudit.Run(Sc,Theater,Atlas,"port-escort");
        Assert.True(report.Passed,report.Markdown);
        Assert.Contains("1936-06-28",report.Markdown);
    }
}
