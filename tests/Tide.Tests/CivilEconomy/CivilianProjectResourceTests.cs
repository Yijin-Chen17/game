using Tide.Sim;

namespace Tide.Tests;

public sealed class CivilianProjectResourceTests
{
    private static readonly Scenario Scenario = Tide.Sim.Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Tide.Sim.Scenario.FileName)));
    private static readonly TheaterTopology Map = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    private static CampaignSession StartSession()
    {
        var session = new CampaignSession(Scenario, Scenario.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(Map, "test");
        return session;
    }

    private static GrandCampaignState Start() => StartSession().GrandCampaign!;

    [Theory]
    [InlineData("proj_control_line", 18)]
    [InlineData("proj_elec_rail", 24)]
    [InlineData("proj_urban_grid", 18)]
    public void CivilianProjectCostPreviewAndAtomicDebitAgree(string id, int expected)
    {
        var def = NationalProjectCatalog.Find(id)!;
        Assert.Equal(expected, def.ControlCost);
        var enough = Start() with { Goods = def.GoodsCost, Treasury = def.TreasuryCost, ControlUnits = expected };
        Assert.Null(NationalProjectCatalog.MissingResources(enough, def));
        Assert.Contains($"控制件 {expected}", NationalProjectCatalog.CostSummary(def));
        var (ok, next, _) = GrandCampaignEngine.StartNationalProject(enough, id);
        Assert.True(ok);
        Assert.Equal(0, next.ControlUnits);
        Assert.Equal(0, next.Goods);
        Assert.Equal(0, next.Treasury);
        Assert.Contains(next.Chronicle, e => e.Cause.Contains($"控制件 {expected}"));
        var (dup, same, _) = GrandCampaignEngine.StartNationalProject(next, id);
        Assert.False(dup); Assert.Same(next, same);

        var shortage = enough with { ControlUnits = expected - 1 };
        Assert.Contains("控制件缺 1", NationalProjectCatalog.MissingResources(shortage, def)!);
        var (allowed, unchanged, reason) = GrandCampaignEngine.StartNationalProject(shortage, id);
        Assert.False(allowed); Assert.Same(shortage, unchanged); Assert.Contains("控制件缺 1", reason);
    }

    [Fact]
    public void TwoProjectsCompeteForSameResourceWithoutDoubleSpending()
    {
        var state = Start() with { ControlUnits = 30, Goods = 10000, Treasury = 100000 };
        var first = GrandCampaignEngine.StartNationalProject(state, "proj_urban_grid");
        Assert.True(first.Ok);
        Assert.Equal(12, first.NextState.ControlUnits);
        var second = GrandCampaignEngine.StartNationalProject(first.NextState, "proj_control_line");
        Assert.False(second.Ok);
        Assert.Same(first.NextState, second.NextState);
        Assert.Contains("控制件缺 6", second.Message);
    }

    [Theory]
    [InlineData("proj_control_line")]
    [InlineData("proj_elec_rail")]
    [InlineData("proj_urban_grid")]
    public void PreviewIsPureAndMatchesDebitAndCompletionDate(string id)
    {
        var session = StartSession();
        var state = session.GrandCampaign!;
        var revision = session.CurrentRevision;
        var def = NationalProjectCatalog.Find(id)!;
        var preview = GrandCampaignEngine.PreviewNationalProject(state, id, allowAfter1949: false);
        Assert.True(preview.CanStart);
        Assert.Equal(NationalProjectBalances.From(state), preview.Before);
        Assert.Equal(new NationalProjectBalances(state.Goods - def.GoodsCost,
            state.Treasury - def.TreasuryCost, state.ControlUnits - def.ControlCost), preview.After);
        Assert.Equal(state.Date.AddDays(def.DurationDays), preview.ExpectedCompletionDate);
        Assert.Same(state, session.GrandCampaign);
        Assert.Equal(revision, session.CurrentRevision);

        var rc = session.Submit(CommandEnvelope.StartProject(session.NextRequestId("test"), id), revision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        Assert.Equal(preview.After, NationalProjectBalances.From(session.GrandCampaign!));
        session.AdvanceGrandCampaignDays(Map, def.DurationDays - 1, stopOnEvent: false, issuer: "test");
        Assert.False(session.GrandCampaign!.HasProject(id));
        session.AdvanceGrandCampaignDays(Map, 1, stopOnEvent: false, issuer: "test");
        Assert.True(session.GrandCampaign!.HasProject(id));
        Assert.Equal(preview.ExpectedCompletionDate, session.GrandCampaign.Date);
    }

    [Fact]
    public void UnavailablePreviewSharesEngineReasonAndNeverQuotesNegativeBalances()
    {
        const string id = "proj_control_line";
        var def = NationalProjectCatalog.Find(id)!;
        var initial = Start();
        var enough = initial with { Goods = def.GoodsCost, Treasury = def.TreasuryCost, ControlUnits = def.ControlCost };
        var first = GrandCampaignEngine.StartNationalProject(enough, id).NextState;
        var full = enough with
        {
            ActiveProjects = [
                new("proj_elec_rail", "rail", enough.Day, 120, 0),
                new("proj_urban_grid", "grid", enough.Day, 90, 0)]
        };
        foreach (var denied in new[]
        {
            initial with { Active = false },
            enough with { Goods = def.GoodsCost - 1, Treasury = def.TreasuryCost - 1, ControlUnits = def.ControlCost - 1 },
            first, full, enough with { CompletedProjectIds = [id] },
            enough with { Date = GrandCampaignEngine.GrandEndDate }
        })
        {
            var preview = GrandCampaignEngine.PreviewNationalProject(denied, id, allowAfter1949: false);
            var result = GrandCampaignEngine.StartNationalProject(denied, id, allowAfter1949: false);
            Assert.False(preview.CanStart);
            Assert.Null(preview.After);
            Assert.Null(preview.ExpectedCompletionDate);
            Assert.Equal(NationalProjectBalances.From(denied), preview.Before);
            Assert.False(result.Ok);
            Assert.Same(denied, result.NextState);
            Assert.Equal(result.Message, preview.RejectionReason);
        }
        var shortage = GrandCampaignEngine.PreviewNationalProject(
            enough with { Goods = def.GoodsCost - 1, Treasury = def.TreasuryCost - 1, ControlUnits = def.ControlCost - 1 }, id);
        Assert.Contains("工业品缺 1", shortage.RejectionReason!);
        Assert.Contains("财政缺 1", shortage.RejectionReason!);
        Assert.Contains("控制件缺 1", shortage.RejectionReason!);
    }

    [Fact]
    public void PreviewWarnsWhenLateProjectNeedsSandbox()
    {
        var state = Start() with { Date = GrandCampaignEngine.GrandEndDate.AddDays(-20) };
        var preview = GrandCampaignEngine.PreviewNationalProject(state, "proj_elec_rail", allowAfter1949: false);
        Assert.True(preview.CanStart);
        Assert.True(preview.CompletionRequiresSandbox);
        Assert.True(preview.ExpectedCompletionDate > GrandCampaignEngine.GrandEndDate);
        Assert.False(GrandCampaignEngine.PreviewNationalProject(state, "proj_elec_rail", allowAfter1949: true).CompletionRequiresSandbox);
    }

    [Fact]
    public void StaleCivilianQuoteRejectsWithoutDebitAndFreshQuoteSurvivesSaveLoad()
    {
        var session = StartSession();
        var quotedRevision = session.CurrentRevision;
        var initialQuote = GrandCampaignEngine.PreviewNationalProject(session.GrandCampaign!, "proj_control_line");
        Assert.True(initialQuote.CanStart);
        Assert.Equal(ReceiptStatus.Accepted, session.StartNationalProject("proj_urban_grid", "test").Status);
        var changed = session.GrandCampaign;
        var stale = session.Submit(CommandEnvelope.StartProject(session.NextRequestId("test"), "proj_control_line"), quotedRevision);
        Assert.Equal(ReceiptStatus.Rejected, stale.Status);
        Assert.Equal(RejectReason.StaleRevision, stale.Reason);
        Assert.Same(changed, session.GrandCampaign);

        var quote = GrandCampaignEngine.PreviewNationalProject(session.GrandCampaign!, "proj_control_line");
        Assert.True(quote.CanStart);
        Assert.Equal(ReceiptStatus.Accepted, session.StartNationalProject("proj_control_line", "test").Status);
        Assert.Equal(quote.After, NationalProjectBalances.From(session.GrandCampaign!));
        string path = Path.Combine(Path.GetTempPath(), $"tide_civil_preview_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(path, session, "民用工程立项测试");
            var loaded = SaveStore.Load(path, Scenario);
            Assert.Equal(quote.After, NationalProjectBalances.From(loaded.Session.GrandCampaign!));
            Assert.True(loaded.Session.GrandCampaign!.IsProjectActive("proj_control_line"));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
