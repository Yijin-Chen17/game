using Tide.Sim;

namespace Tide.Tests;

public sealed class ManualFreightTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Start()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(61);
        return s;
    }

    [Fact]
    public void CancelCannotReleaseTheScheduledSecondSowingTrain()
    {
        var s = Start();
        Assert.Equal("AG-01", Assert.Single(s.World.PendingFreight).Order);
        var rev = s.CurrentRevision;
        var cancel = s.Submit(CommandEnvelope.CancelFreight(s.NextRequestId(), "AG-01"), rev);
        Assert.Equal(ReceiptStatus.Rejected, cancel.Status);
        Assert.Equal(rev, s.CurrentRevision);
        Assert.Equal(1000, s.World.Stocks.Single(x => x.Id == "S").Held);
        Assert.Equal(2000, s.StepTo(65)!.Planted);
    }

    [Fact]
    public void SavedMixedQueueKeepsOnlyPlayerJobCancelableAndAllocatesDistinctCodes()
    {
        var s = Start();
        var cmd = CommandEnvelope.Freight(s.NextRequestId(), "MAN-1", "S", "A", Cargo.Fuel, 500, priority: 2);
        Assert.Equal(ReceiptStatus.Accepted, s.Submit(cmd, s.CurrentRevision).Status);
        var path = Path.Combine(Path.GetTempPath(), $"tide_freight_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(path, s, "混合运单");
            var loaded = SaveStore.Load(path, Sc).Session;
            Assert.Equal("MAN-2", loaded.NextManualFreightCode());
            Assert.Equal("MAN-1", Assert.Single(loaded.PendingManualFreight).Order);
            var fork = loaded.ForkBranch(2, "手动撤回");
            var cancel = CommandEnvelope.CancelFreight(fork.NextRequestId(), "MAN-1");
            Assert.Equal(ReceiptStatus.Accepted, fork.Submit(cancel, fork.CurrentRevision).Status);
            Assert.Equal(ReceiptStatus.DuplicateAccepted, fork.Submit(cancel, fork.CurrentRevision).Status);
            Assert.Empty(fork.PendingManualFreight);
            Assert.Equal("AG-01", Assert.Single(fork.World.PendingFreight).Order);
            Assert.Equal(1000, fork.World.Stocks.Single(x => x.Id == "S").Held);
            Assert.Equal(1500, loaded.World.Stocks.Single(x => x.Id == "S").Held);
            Assert.Equal(2000, fork.StepTo(65)!.Planted);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void ADispatchedOrderKeepsItsIdentityAtTheTransferStation()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(10);
        CommandReceipt Issue(CommandEnvelope cmd) => s.Submit(cmd, s.CurrentRevision);
        var policy = new DayPolicy(Closed: ["SA"]);
        Issue(CommandEnvelope.Policy(s.NextRequestId(), policy));
        var cmd = CommandEnvelope.Freight(s.NextRequestId(), "VIA", "S", "A", Cargo.Fuel, 500);
        Assert.Equal(ReceiptStatus.Accepted, Issue(cmd).Status);
        s.Step();
        Assert.Equal(ReceiptStatus.Rejected, Issue(cmd with { RequestId = s.NextRequestId() }).Status);
        s.Step();
        Assert.Contains(s.World.PendingFreight, f => f.Order == "VIA" && f.Origin == "F");
        Assert.Empty(s.PendingManualFreight);
        Assert.Equal(ReceiptStatus.Rejected, Issue(CommandEnvelope.CancelFreight(s.NextRequestId(), "VIA")).Status);
    }

    [Theory]
    [InlineData("AG-01")]
    [InlineData("EXTRA")]
    [InlineData("G-S-61")]
    [InlineData("G-F-61")]
    public void ManualOrderCannotImpersonateScheduledTraffic(string code)
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(60);
        var cmd = CommandEnvelope.Freight(s.NextRequestId(), code, "S", "A", Cargo.Fuel, 500);
        Assert.Equal(RejectReason.InvalidParameter, s.Submit(cmd, s.CurrentRevision).Reason);
        Assert.Empty(s.World.PendingFreight);
        Assert.Equal(0, s.World.Stocks.Single(x => x.Id == "S").Held);
    }
}
