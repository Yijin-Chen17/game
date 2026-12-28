using Tide.Sim;

namespace Tide.Tests;

public sealed class S7CGrandDecisionsTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static readonly TheaterTopology EastAsia = TheaterTopology.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName)));

    [Fact]
    public void Full1936To1949InteractiveDecisionChain_SteersResourcesBlockadesAndFinalWorldOrder()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(EastAsia, "test");

        var resolvedIds = new List<string>();
        int guard = 0;
        while (!session.GrandCampaign!.Reached1949End && guard++ < 30)
        {
            session.AdvanceGrandCampaignDays(EastAsia, 1000, stopOnEvent: true, "test");
            if (session.GrandCampaign.PendingDecision is { } prompt)
            {
                resolvedIds.Add(prompt.Id);
                string pick = prompt.Id switch
                {
                    "dec_1936_trade" => "export_finished",
                    "dec_1937_east_asia" => "hardline_block", // enables ES blockade!
                    "dec_1938_munich" => "reveal_archive",
                    "dec_1940_ai_turn" => prompt.Choices[0].Id, // adaptive hostile vs peaceful!
                    "dec_1941_pacific" => "neutral_corridor",  // clears blockade!
                    "dec_1945_charter" => "order_community",
                    _ => prompt.Choices[0].Id
                };

                var rc = session.ResolveGrandDecision(pick, "test");
                Assert.Equal(ReceiptStatus.Accepted, rc.Status);
                Assert.Null(session.GrandCampaign.PendingDecision);

                if (prompt.Id == "dec_1937_east_asia")
                    Assert.Contains("ES", session.TheaterDirective.BlockedZones!);
                if (prompt.Id == "dec_1941_pacific")
                    Assert.Empty(session.TheaterDirective.BlockedZones!);
            }
        }

        Assert.True(session.GrandCampaign.Reached1949End);
        Assert.Equal(12, resolvedIds.Count);
        Assert.Contains("dec_1939_euro_war", resolvedIds);
        Assert.Contains("dec_1944_grid_sat", resolvedIds);
        Assert.Contains("dec_1947_bretton_east", resolvedIds);
        Assert.Equal("人类工业与电网共同体", session.GrandCampaign.WorldOrderTitle);
        Assert.Contains(session.GrandCampaign.Chronicle, e => e.EraTag.Contains("国家拍板"));
    }

    [Fact]
    public void Adaptive1940AiInitiative_BranchesBetweenHostileBlockadeAndPeacefulStandardAlliance()
    {
        // Peaceful session -> 1940 AI proposes Industrial Standards Alliance!
        var sPeace = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        sPeace.StepTo(90);
        sPeace.EnterGrandCampaignMode(EastAsia, "test");
        GrandDecisionPrompt? p1940Peace = AdvanceToPrompt(sPeace, "dec_1940_ai_turn", new()
        {
            ["dec_1936_trade"] = "export_finished",
            ["dec_1937_east_asia"] = "deter_peace",
            ["dec_1938_munich"] = "reveal_archive"
        });
        Assert.NotNull(p1940Peace);
        Assert.Equal(GrandProposalKind.TechExportRequest, p1940Peace!.Kind);

        // Hostile / ES-blockaded session -> 1940 AI issues Joint Blockade & Embargo Warning!
        var sHostile = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        sHostile.StepTo(90);
        sHostile.EnterGrandCampaignMode(EastAsia, "test");
        GrandDecisionPrompt? p1940Hostile = AdvanceToPrompt(sHostile, "dec_1940_ai_turn", new()
        {
            ["dec_1936_trade"] = "decline_hold",
            ["dec_1937_east_asia"] = "hardline_block",
            ["dec_1938_munich"] = "keep_secret"
        });
        Assert.NotNull(p1940Hostile);
        Assert.Equal(GrandProposalKind.AiBlockadeWarning, p1940Hostile!.Kind);
    }

    [Fact]
    public void PendingDecision_PersistsAcrossSaveStore_AndRejectsInvalidChoice()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        session.StepTo(90);
        session.EnterGrandCampaignMode(EastAsia, "test");
        var prompt = AdvanceToPrompt(session, "dec_1936_trade", new());
        Assert.NotNull(prompt);

        var bad = session.ResolveGrandDecision("nonexistent_choice", "test");
        Assert.Equal(ReceiptStatus.Rejected, bad.Status);
        Assert.NotNull(session.GrandCampaign!.PendingDecision);

        string tmpSave = Path.Combine(Path.GetTempPath(), $"tide_s7c_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(tmpSave, session, "S7C待决提案存档");
            var loaded = SaveStore.Load(tmpSave, BaseScenario);
            Assert.Equal("dec_1936_trade", loaded.Session.GrandCampaign?.PendingDecision?.Id);

            int beforeFuel = loaded.Session.GrandCampaign!.Fuel;
            var ok = loaded.Session.ResolveGrandDecision("export_full", "test");
            Assert.Equal(ReceiptStatus.Accepted, ok.Status);
            Assert.Equal(beforeFuel + 3200, loaded.Session.GrandCampaign.Fuel);
        }
        finally
        {
            if (File.Exists(tmpSave)) File.Delete(tmpSave);
            if (File.Exists(tmpSave + ".bak")) File.Delete(tmpSave + ".bak");
        }
    }

    private static GrandDecisionPrompt? AdvanceToPrompt(
        CampaignSession session, string targetId, Dictionary<string, string> priorChoices)
    {
        for (int i = 0; i < 20 && !session.GrandCampaign!.Reached1949End; i++)
        {
            session.AdvanceGrandCampaignDays(EastAsia, 800, stopOnEvent: true, "test");
            if (session.GrandCampaign.PendingDecision is { } p)
            {
                if (p.Id == targetId) return p;
                string cid = priorChoices.TryGetValue(p.Id, out var c) ? c : p.Choices[0].Id;
                session.ResolveGrandDecision(cid, "test");
            }
        }
        return null;
    }
}
