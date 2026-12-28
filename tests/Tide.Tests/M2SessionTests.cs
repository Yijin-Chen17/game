using System.Text.Json;
using System.Text.Json.Nodes;
using Tide.Sim;

namespace Tide.Tests;

public class M2SessionTests
{
    private static Scenario Load() => Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static string TempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"tide_m2_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void DuplicateRequestIdReturnsOriginalReceiptWithoutDoubleExecution()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        var reqId = session.NextRequestId("player");
        var env = CommandEnvelope.Freight(reqId, "MAN-1", "S", "A", Cargo.Fuel, 500, priority: 2);
        var rev = session.CurrentRevision;

        var first = session.Submit(env, rev);
        var second = session.Submit(env, rev);
        var thirdWithNewRev = session.Submit(env, session.CurrentRevision);

        Assert.Equal(ReceiptStatus.Accepted, first.Status);
        Assert.Equal(ReceiptStatus.DuplicateAccepted, second.Status);
        Assert.Equal(ReceiptStatus.DuplicateAccepted, thirdWithNewRev.Status);
        Assert.Equal(first.ResultingRevision, second.ResultingRevision);
        Assert.Equal(500, session.World.Stocks.Single(x => x.Id == "S").Held);
        Assert.Single(session.World.PendingFreight);
        Assert.Single(session.CommandLog);
    }

    [Fact]
    public void ReusedRequestIdWithDifferentPayloadIsRejected()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        var reqId = session.NextRequestId("player");
        var first = session.Submit(CommandEnvelope.Contract(reqId, "rail"), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, first.Status);

        var conflict = session.Submit(CommandEnvelope.Contract(reqId, "small"), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Rejected, conflict.Status);
        Assert.Equal(RejectReason.RequestIdConflict, conflict.Reason);
        Assert.Equal("rail", session.World.Plan.Contract);
    }

    [Fact]
    public void StaleRevisionIsRejectedWithoutSideEffects()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        var oldRev = session.CurrentRevision;

        session.Step();
        var rc = session.Submit(CommandEnvelope.Contract(session.NextRequestId(), "rail"), oldRev);

        Assert.Equal(ReceiptStatus.Rejected, rc.Status);
        Assert.Equal(RejectReason.StaleRevision, rc.Reason);
        Assert.Equal("port", session.World.Plan.Contract);
        Assert.Empty(session.CommandLog);
    }

    [Fact]
    public void DecisionWindowClosedRejectsLateModifications()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));

        session.StepTo(30);
        var rcContract = session.Submit(CommandEnvelope.Contract(session.NextRequestId(), "rail"), session.CurrentRevision);
        Assert.Equal(RejectReason.WindowClosed, rcContract.Reason);

        session.StepTo(32);
        var rcEscort = session.Submit(CommandEnvelope.Escort(session.NextRequestId(), false), session.CurrentRevision);
        Assert.Equal(RejectReason.WindowClosed, rcEscort.Reason);

        session.StepTo(61);
        var rcSowing = session.Submit(CommandEnvelope.Sowing(session.NextRequestId(), 1000, false, 0), session.CurrentRevision);
        Assert.Equal(RejectReason.WindowClosed, rcSowing.Reason);
    }

    [Fact]
    public void WithdrawManualFreightReleasesOnlyUnexecutedRemainder()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        session.StepTo(10);

        // Schedule 1,500 fuel from S -> A. One day dispatches 1,000 (TrainSize), leaving 500 pending.
        var sched = session.Submit(
            CommandEnvelope.Freight(session.NextRequestId(), "MAN-1", "S", "A", Cargo.Fuel, 1500, priority: 2),
            session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, sched.Status);
        Assert.Equal(1500, session.World.Stocks.Single(x => x.Id == "S").Held);

        var d11 = session.Step();
        Assert.Equal(1000, d11.DomesticTransit(Cargo.Fuel));
        Assert.Equal(500, d11.At("S").Held);
        Assert.Equal(500, Assert.Single(session.World.PendingFreight).Left);

        // Withdraw remaining 500; in-transit 1,000 must still arrive on Day 13 night.
        var cancel = session.Submit(CommandEnvelope.CancelFreight(session.NextRequestId(), "MAN-1"), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, cancel.Status);
        Assert.Equal(0, session.World.Stocks.Single(x => x.Id == "S").Held);
        Assert.Empty(session.World.PendingFreight);

        var cancelAgain = session.Submit(CommandEnvelope.CancelFreight(session.NextRequestId(), "MAN-1"), session.CurrentRevision);
        Assert.Equal(ReceiptStatus.Rejected, cancelAgain.Status);
        Assert.Equal(RejectReason.NotFound, cancelAgain.Reason);

        var d13 = session.StepTo(13)!;
        Assert.Equal(1000, d13.At("A").Fuel);
    }

    [Fact]
    public async Task ForecastIsIsolatedCancellableAndDetectsStaleRevision()
    {
        var s = Load();
        var session = new CampaignSession(s, s.Select("port-escort"));
        session.StepTo(60);
        var revBefore = session.CurrentRevision;
        var snapBefore = JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions);

        var req = new ForecastRequest(42, 30,
            [CommandEnvelope.Sowing(new(1, "draft", 1), null, false, 1000)], "加运粮预览");
        var cmp = await ForecastEngine.CompareAsync(session, req);

        Assert.True(cmp.MatchesCurrent(session));
        Assert.True(cmp.AllDraftCommandsAccepted);
        Assert.Equal(100, cmp.Baseline.SowingPercent);
        Assert.Equal(50, cmp.Draft.SowingPercent);
        Assert.Equal(61, cmp.FirstDifference?.Day);
        Assert.Equal(revBefore, session.CurrentRevision);
        Assert.Equal(snapBefore, JsonSerializer.Serialize(session.CaptureSessionSnapshot(), Scenario.JsonOptions));

        // Canceled token exits cleanly without mutating session.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ForecastEngine.CompareAsync(session, req, cts.Token));
        Assert.Equal(revBefore, session.CurrentRevision);

        // Advancing session invalidates stale forecast.
        session.Step();
        Assert.False(cmp.MatchesCurrent(session));
    }

    [Theory]
    [InlineData("port-escort", 0)]
    [InlineData("port-escort", 29)]
    [InlineData("port-escort", 60)]
    [InlineData("rail-escort", 61)]
    [InlineData("grain-first", 60)]
    public void SaveAndLoadMidCampaignProducesBitIdenticalDailyLedger(string planId, int saveDay)
    {
        var s = Load();
        string dir = TempDir();
        try
        {
            var direct = new CampaignSession(s, s.Select(planId));
            var directReports = new List<DayReport>();
            for (int d = 0; d < s.Duration; d++) directReports.Add(direct.Step());

            var split = new CampaignSession(s, s.Select(planId));
            split.StepTo(saveDay);

            string file = Path.Combine(dir, $"{planId}_d{saveDay}{SaveStore.Extension}");
            SaveStore.Save(file, split, $"测试档 D{saveDay}", new UiBookmark("A", 4));

            var loaded = SaveStore.Load(file, s);
            Assert.False(loaded.WasMigrated);
            Assert.Equal("A", loaded.Ui.SelectedSite);
            Assert.Equal(4, loaded.Ui.Speed);

            var resumedReports = new List<DayReport>();
            while (!loaded.Session.World.Complete) resumedReports.Add(loaded.Session.Step());

            var expectedSlice = directReports.Where(r => r.Day > saveDay).ToList();
            var diff = ReplayVerifier.CompareReports(expectedSlice, resumedReports);
            Assert.True(diff.Identical, diff.FirstDifference?.ToString());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void AtomicWriteFailurePreservesPreviousSaveAndBackupRecoversCorruption()
    {
        var s = Load();
        string dir = TempDir();
        try
        {
            string file = Path.Combine(dir, $"slot1{SaveStore.Extension}");
            var session = new CampaignSession(s, s.Select("port-escort"));
            session.StepTo(30);
            var h30 = SaveStore.Save(file, session, "第30日正常档");

            // Simulate crash/disk-full right before atomic promotion at Day 60.
            session.StepTo(60);
            Assert.Throws<IOException>(() =>
                SaveStore.Save(file, session, "第60日失败档", beforeCommitHook: _ => throw new IOException("模拟磁盘空间不足")));

            // Original Day 30 save remains intact, no stray .tmp files left behind.
            Assert.Empty(Directory.GetFiles(dir, "*.tmp.*"));
            var intact = SaveStore.Load(file, s);
            Assert.Equal(30, intact.Session.World.Day);
            Assert.Equal(h30.SaveId, intact.Header.SaveId);

            // Drop an orphan temp file and verify ListSaves ignores it.
            File.WriteAllText(file + ".tmp.orphan", "{ broken json");
            Assert.Single(SaveStore.ListSaves(dir));

            // Normal overwrite at Day 60 creates .bak pointing to Day 30.
            SaveStore.Save(file, session, "第60日正常档");
            Assert.True(File.Exists(file + ".bak"));

            // Corrupt main file and verify Preflight catches it and backup recovers Day 30.
            File.WriteAllText(file, "{ truncated");
            var check = SaveStore.Preflight(file, s);
            Assert.Equal(PreflightStatus.Corrupted, check.Status);
            Assert.True(check.HasBackup);

            var recovered = SaveStore.TryLoadBackup(file, s);
            Assert.NotNull(recovered);
            Assert.Equal(30, recovered!.Session.World.Day);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void V1SaveMigratesOnCopyAndUnsupportedFutureVersionIsRejectedWithoutOverwriting()
    {
        var s = Load();
        string dir = TempDir();
        try
        {
            var world = new Campaign(s, s.Select("port-stay"));
            for (int i = 0; i < 45; i++) world.Step();

            var v1Payload = new
            {
                header = new
                {
                    formatVersion = 1,
                    saveId = "legacy000001",
                    label = "旧版第45日",
                    scenarioId = s.Id,
                    createdUtc = DateTimeOffset.UtcNow
                },
                scenarioFingerprint = s.Fingerprint(),
                world = world.CaptureSnapshot()
            };
            string v1File = Path.Combine(dir, $"legacy{SaveStore.Extension}");
            string v1Json = JsonSerializer.Serialize(v1Payload, Scenario.JsonOptions);
            File.WriteAllText(v1File, v1Json);

            var pre = SaveStore.Preflight(v1File, s);
            Assert.Equal(PreflightStatus.NeedsMigration, pre.Status);

            var selected = SaveStore.ListSaves(dir).Single(e => e.Path == v1File);
            Assert.Equal(45, selected.Header.Day);
            Assert.Equal(world.CurrentDate, selected.Header.Date);
            var fromList = SaveStore.LoadSelected(selected, PackCompiler.BaseOnly(s));
            Assert.True(fromList.WasMigrated);
            Assert.Equal(45, fromList.Session.StrategicDay);
            var loaded = SaveStore.Load(v1File, s);
            Assert.True(loaded.WasMigrated);
            Assert.Equal(45, loaded.Session.World.Day);
            Assert.Equal(v1Json, File.ReadAllText(v1File)); // Original v1 untouched!

            // Migrating to same path is forbidden; migrating to copy produces valid v2.
            Assert.Throws<ArgumentException>(() => SaveStore.MigrateToCopy(v1File, v1File, s));
            string v2Copy = Path.Combine(dir, $"migrated{SaveStore.Extension}");
            SaveStore.MigrateToCopy(v1File, v2Copy, s);
            Assert.Equal(PreflightStatus.Valid, SaveStore.Preflight(v2Copy, s).Status);
            Assert.Equal(v1Json, File.ReadAllText(v1File));

            // Future unsupported format version is rejected without modifying file.
            string v99File = Path.Combine(dir, $"future{SaveStore.Extension}");
            string v99Json = """{"header":{"formatVersion":99,"scenarioId":"base:first_telegram"}}""";
            File.WriteAllText(v99File, v99Json);
            Assert.Equal(PreflightStatus.UnsupportedVersion, SaveStore.Preflight(v99File, s).Status);
            var ex = Assert.Throws<SaveStoreException>(() => SaveStore.Load(v99File, s));
            Assert.Equal(PreflightStatus.UnsupportedVersion, ex.Status);
            Assert.Equal(v99Json, File.ReadAllText(v99File));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CorruptedUiBlockFallsBackGracefullyAndContentFingerprintMismatchRejected()
    {
        var s = Load();
        string dir = TempDir();
        try
        {
            var session = new CampaignSession(s, s.Select("port-escort"));
            session.StepTo(20);
            string file = Path.Combine(dir, $"ui_test{SaveStore.Extension}");
            SaveStore.Save(file, session, "界面块测试", new UiBookmark("F", 2));

            // Tamper ONLY with non-authoritative uiState block.
            var node = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            node["uiState"] = "not-a-valid-ui-object";
            File.WriteAllText(file, node.ToJsonString());

            var loaded = SaveStore.Load(file, s);
            Assert.Equal(20, loaded.Session.World.Day);
            Assert.Equal("S", loaded.Ui.SelectedSite);
            Assert.Equal(3, loaded.Ui.Speed);
            Assert.NotNull(loaded.Warning);

            // Different scenario rules fingerprint must be rejected.
            var altered = s with { Rules = s.Rules with { RoadBudget = 3100 } };
            Assert.Equal(PreflightStatus.IncompatibleContent, SaveStore.Preflight(file, altered).Status);
            Assert.Throws<SaveStoreException>(() => SaveStore.Load(file, altered));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void WorldlineBranchingFromCheckpointCreatesIndependentTimeline()
    {
        var s = Load();
        var main = new CampaignSession(s, s.Select("port-escort"));
        main.StepTo(60);

        // On main timeline, commit grain-first (causes 50% sowing failure).
        var rc = main.Submit(CommandEnvelope.Sowing(main.NextRequestId(), null, false, 1000), main.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        var mainEnd = main.StepTo(90)!;
        Assert.Equal(1000, mainEnd.Planted);
        Assert.False(main.World.Won);

        // Fork from Day 60 pre-decision checkpoint and keep direct fuel priority.
        var branch = main.ForkBranch(2, "保春耕分支", fromCheckpointDay: 60);
        Assert.Equal(60, branch.World.Day);
        Assert.Equal(1, branch.ParentBranchId);
        Assert.Equal(60, branch.ForkDay);
        Assert.Equal(0, branch.World.Plan.ExtraGrain);

        var branchEnd = branch.StepTo(90)!;
        Assert.Equal(2000, branchEnd.Planted);
        Assert.True(branch.World.Won);
        // Main timeline untouched.
        Assert.Equal(90, main.World.Day);
        Assert.Equal(1000, main.World.Planted);
    }

    [Fact]
    public void ReplayVerifierMatchesIdenticalCommandsAndPinpointsFirstDifference()
    {
        var s = Load();
        var basePlan = s.Select("port-escort");
        var baseline = ReplayVerifier.Replay(s, basePlan, []);

        var identical = ReplayVerifier.VerifyAgainstBaseline(s, basePlan, [], baseline);
        Assert.True(identical.Identical);
        Assert.Equal(90, identical.DaysVerified);

        var divergeCmd = new ScheduledCommand(60, CommandEnvelope.Sowing(new(1, "cli", 1), null, false, 1000));
        var diverged = ReplayVerifier.VerifyAgainstBaseline(s, basePlan, [divergeCmd], baseline);
        Assert.False(diverged.Identical);
        Assert.NotNull(diverged.FirstDifference);
        Assert.Equal(61, diverged.FirstDifference!.Day);
        Assert.Contains("SetSowing", diverged.FirstDifference.UpstreamCommand);
    }
}
