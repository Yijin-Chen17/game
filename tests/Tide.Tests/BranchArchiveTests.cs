using Tide.Sim;

namespace Tide.Tests;

public sealed class BranchArchiveTests : IDisposable
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));
    private readonly string directory = Directory.CreateTempSubdirectory("tide_branch_tests_").FullName;
    private readonly CampaignSession parent = new(Sc, Sc.Select("rail-escort"));
    private readonly UiBookmark ui = new("S", 4);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void RestartKeepsTheOldBranchAndLinksTheExactParent()
    {
        parent.StepTo(61);
        var first = BranchArchive.Create(directory, parent, 2, ui, 60);
        var again = BranchArchive.Create(directory, parent, 2, ui, 60);
        Assert.Equal(2, first.BranchId);
        Assert.Equal(3, again.BranchId);
        var files = SaveStore.ListSaves(directory);
        Assert.Equal(4, files.Length);
        Assert.NotEqual(first.ParentSaveId, again.ParentSaveId);
        foreach (var branch in new[] { first, again })
        {
            var child = SaveStore.Load(files.Single(f => f.Header.BranchId == branch.BranchId).Path, Sc);
            Assert.Equal(branch.ParentSaveId, child.Session.ParentSaveId);
            var origin = SaveStore.Load(files.Single(f => f.Header.SaveId == child.Session.ParentSaveId).Path, Sc);
            Assert.Equal(61, origin.Session.World.Day);
            Assert.Equal(60, child.Session.World.Day);
            Assert.Equal(ui, origin.Ui);
            Assert.Equal(ui, child.Ui);
        }
    }

    [Fact]
    public void InterruptedChildLeavesRecoverableOriginal()
    {
        parent.StepTo(65);
        var revision = parent.CurrentRevision;
        Assert.Throws<IOException>(() => BranchArchive.Create(directory, parent, 2, ui, 60,
            _ => throw new IOException("disk full")));
        Assert.Equal(revision, parent.CurrentRevision);
        var only = Assert.Single(Directory.GetFiles(directory));
        Assert.Equal(revision, SaveStore.Load(only, Sc).Session.CurrentRevision);
    }

    [Fact]
    public void CollisionDuringAtomicPromotionCannotReplaceAnotherFile()
    {
        string path = Path.Combine(directory, "occupied" + SaveStore.Extension);
        Assert.Throws<IOException>(() => SaveStore.Save(path, parent, "重复",
            beforeCommitHook: _ => File.WriteAllText(path, "保留"), createOnly: true));
        Assert.Equal("保留", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(directory));
    }

    [Fact]
    public void TwoQuickSavesAndCorruptedLegacyFileRemainSeparate()
    {
        string legacy = Path.Combine(directory, "b2_fork_d00" + SaveStore.Extension);
        File.WriteAllText(legacy, "无法迁移");
        BranchArchive.SaveCopy(directory, parent, "同名", ui);
        BranchArchive.SaveCopy(directory, parent, "同名", ui);
        var branch = BranchArchive.Create(directory, parent, 2, ui);
        Assert.Equal(parent.World.Day, branch.World.Day);
        Assert.Equal(4, SaveStore.ListSaves(directory).Length);
        Assert.Equal("无法迁移", File.ReadAllText(legacy));
        Assert.Equal(5, Directory.GetFiles(directory).Length);
    }

    [Fact]
    public void ContinuationCopiesUseTheStrategicDateAndKeepSeasonCheckpoints()
    {
        var map = TheaterTopology.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "content", "scenarios", TheaterTopology.FileName)));
        parent.EnsureWorldMap(WorldAtlas.Default);
        parent.StepTo(90);
        parent.EnterGrandCampaignMode(map);
        parent.AdvanceGrandCampaignDays(map, 17);
        Assert.Equal((90, 107), (parent.World.Day, parent.StrategicDay));
        var child = BranchArchive.Create(directory, parent, 2, ui);
        Assert.Equal(107, child.ForkDay);
        Assert.Contains("D107", child.BranchLabel);
        var file = SaveStore.ListSaves(directory).Single(e => e.Header.BranchId == child.BranchId);
        var loaded = SaveStore.Load(file.Path, Sc);
        Assert.Equal(107, file.Header.ForkDay);
        Assert.Equal(parent.GrandCampaign!.Date, file.Header.Date);
        Assert.Equal(107, loaded.Session.ForkDay);
        Assert.Equal(107, loaded.Session.StrategicDay);
        var next = loaded.Session.ForkBranch(3, "");
        Assert.Contains("第 107 日", next.BranchLabel);
        Assert.Equal(107, next.ForkDay);
        var unnamed = SaveStore.Save(Path.Combine(directory, "blank" + SaveStore.Extension), next, "");
        Assert.Equal("第 107 日存档", unnamed.Label);
        var rewind = loaded.Session.ForkBranch(4, "春耕", 60);
        Assert.Equal(60, rewind.ForkDay);
        Assert.Equal(60, rewind.StrategicDay);
        Assert.False(rewind.InContinuation);
    }

    [Fact]
    public void SelectionSurvivesSortingButNotReplacementAtTheSamePath()
    {
        var compiled = PackCompiler.BaseOnly(Sc);
        parent.StepTo(60);
        BranchArchive.SaveCopy(directory, parent, "同名", ui);
        var selected = SaveStore.ListSaves(directory).Single();
        parent.StepTo(61);
        BranchArchive.SaveCopy(directory, parent, "同名", ui);
        Assert.Equal(60, SaveStore.LoadSelected(selected, compiled).Session.StrategicDay);
        var replacement = SaveStore.Save(selected.Path, parent, "同名", ui);
        Assert.Throws<InvalidOperationException>(() => SaveStore.LoadSelected(selected, compiled));
        var updated = SaveStore.ListSaves(directory).Single(e => e.Header.SaveId == replacement.SaveId);
        Assert.Equal(61, SaveStore.LoadSelected(updated, compiled).Session.StrategicDay);
        var incompatible = compiled with { PackOrder = ["other"] };
        var failure = Assert.Throws<SaveStoreException>(() => SaveStore.LoadSelected(updated, incompatible));
        Assert.Equal(PreflightStatus.IncompatibleContent, failure.Status);
    }

    [Fact]
    public void NonexistentNodeDoesNotWriteAnything()
    {
        Assert.Throws<ArgumentException>(() => BranchArchive.Create(directory, parent, 2, ui, 100));
        Assert.Empty(Directory.GetFiles(directory));
    }
}
