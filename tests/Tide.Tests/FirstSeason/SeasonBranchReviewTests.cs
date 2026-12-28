using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class SeasonBranchReviewTests : IDisposable
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private readonly string directory = Directory.CreateTempSubdirectory("tide-season-review-").FullName;
    public void Dispose() => Directory.Delete(directory, recursive: true);

    private CampaignSession Fork(int stop = 90)
    {
        var source = new CampaignSession(Sc, Sc.Select("port-escort"));
        source.StepTo(60);
        Assert.Equal(ReceiptStatus.Accepted, source.Submit(CommandEnvelope.Sowing(source.NextRequestId(), null, false, 1000),
            source.CurrentRevision).Status);
        source.StepTo(stop);
        var child = BranchArchive.Create(directory, source, 2, new UiBookmark(), 60);
        child.StepTo(90);
        return child;
    }

    [Fact]
    public void ReloadedBranchReadsItsExactParentAndLeavesBothArchivesIntact()
    {
        var child = Fork();
        var decoy = new CampaignSession(Sc, Sc.Select("port-escort"));
        decoy.StepTo(90);
        BranchArchive.SaveCopy(directory, decoy, "同号新档", new UiBookmark());
        var saved = BranchArchive.SaveCopy(directory, child, "复盘", new UiBookmark());
        var files = Directory.GetFiles(directory).ToDictionary(p => p, File.ReadAllBytes);
        var loaded = SaveStore.Load(SaveStore.ListSaves(directory).Single(e => e.Header.SaveId == saved.SaveId).Path, Sc).Session;
        string State() => JsonSerializer.Serialize(loaded.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var before = State();
        var report = SeasonBranchReview.Read(directory, loaded);
        var parent = Assert.IsType<EpilogueReport>(report.Parent);
        Assert.Equal((1000, 50, 75.50m), (parent.PlantedFuel, parent.SowingPercent, parent.FinalSatisfaction));
        Assert.Equal((2000, 79.50m), (loaded.World.Planted, loaded.World.Satisfaction));
        Assert.Equal(before, State());
        Assert.Equal(files.Count, Directory.GetFiles(directory).Length);
        foreach (var item in files) Assert.Equal(item.Value, File.ReadAllBytes(item.Key));
    }

    [Fact]
    public void UnfinishedParentIsNeverAdvancedForComparison()
    {
        var review = SeasonBranchReview.Read(directory, Fork(61));
        Assert.Null(review.Parent);
        Assert.Contains("D61", review.Status);
    }

    [Fact]
    public void MissingOrDuplicateParentDoesNotFallBackToBranchNumber()
    {
        var child = Fork();
        var source = SaveStore.ListSaves(directory).Single(e => e.Header.SaveId == child.ParentSaveId);
        Assert.Null(SeasonBranchReview.Read(Path.Combine(directory, "missing"), child).Parent);
        File.Copy(source.Path, Path.Combine(directory, "copy" + SaveStore.Extension));
        var review = SeasonBranchReview.Read(directory, child);
        Assert.Null(review.Parent);
        Assert.Contains("多个", review.Status);
    }

    [Fact]
    public void ContentLockMismatchAndDamagedFileCannotSupplyResults()
    {
        var child = Fork();
        var other = CampaignSession.FromSessionSnapshot(Sc, child.CaptureSessionSnapshot(), ["other"]);
        Assert.Null(SeasonBranchReview.Read(directory, other).Parent);
        var source = SaveStore.ListSaves(directory).Single(e => e.Header.SaveId == child.ParentSaveId);
        File.WriteAllText(source.Path, "partial");
        Assert.Null(SeasonBranchReview.Read(directory, child).Parent);
    }
}
