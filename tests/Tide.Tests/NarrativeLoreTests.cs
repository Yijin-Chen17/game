using Tide.Sim;

namespace Tide.Tests;

public sealed class NarrativeLoreTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    [Fact]
    public void PrologueAndCodex_AreCompleteAndNonEmpty()
    {
        Assert.Equal(3, NarrativeLore.PrologueSlides.Length);
        Assert.All(NarrativeLore.PrologueSlides, slide =>
        {
            Assert.False(string.IsNullOrWhiteSpace(slide.Title));
            Assert.False(string.IsNullOrWhiteSpace(slide.Body));
        });

        Assert.True(NarrativeLore.WorldCodexEntries.Length >= 12);
        Assert.Contains(NarrativeLore.WorldCodexEntries, e => e.Category == "穿越边界");
        Assert.Contains(NarrativeLore.WorldCodexEntries, e => e.Category == "神兽内阁");
        Assert.Contains(NarrativeLore.WorldCodexEntries, e => e.Category == "代差图鉴");
        Assert.Contains(NarrativeLore.WorldCodexEntries, e => e.Category == "列强棋局");
    }

    [Fact]
    public void CabinetDebate_AdaptsToScenarioStageAndLiveData()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        var opening = NarrativeLore.BuildCabinetDebate(session);
        Assert.Equal("debate_opening", opening.Id);
        Assert.True(opening.Lines.Length >= 4);

        session.StepTo(60);
        var sowing = NarrativeLore.BuildCabinetDebate(session);
        Assert.Equal("debate_sowing", sowing.Id);
        Assert.Contains(sowing.Lines, l => l.Line.Contains("2,000") || (l.DataTag?.Contains("2,000") ?? false));

        session.StepTo(90);
        var epilogue = NarrativeLore.BuildCabinetDebate(session);
        Assert.Equal("debate_epilogue", epilogue.Id);
    }

    [Fact]
    public void NewsFeed_IncludesOverseasPerspectivesAfterDayTwo()
    {
        var session = new CampaignSession(BaseScenario, BaseScenario.Select("port-escort"));
        Assert.Empty(ScenarioEvents.BuildNewsFeed(session));

        session.StepTo(12);
        var news = ScenarioEvents.BuildNewsFeed(session);
        Assert.Contains(news, n => n.PaperName.Contains("海外"));
    }
}
