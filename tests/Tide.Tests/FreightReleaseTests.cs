using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public sealed class FreightReleaseTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Start()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(61);
        return s;
    }

    private static CommandReceipt Send(CampaignSession s, CommandEnvelope cmd)
    {
        var rc = s.Submit(cmd, s.CurrentRevision);
        Assert.Equal(ReceiptStatus.Accepted, rc.Status);
        return rc;
    }

    [Theory]
    [InlineData(500)]
    [InlineData(1000)]
    public void FreedSowingOrderCannotUseAnotherJobsFuel(int released)
    {
        var s = Start();
        var req = CommandEnvelope.Reserve(s.NextRequestId(), "S", -released);
        var rc = Send(s, req);
        Assert.Equal(ReceiptStatus.DuplicateAccepted, s.Submit(req, s.CurrentRevision).Status);
        Send(s, CommandEnvelope.Freight(s.NextRequestId(), "CIV", "S", "F", Cargo.Fuel, 300, priority: 3));
        var json = JsonSerializer.Serialize(s.CaptureSessionSnapshot(), Scenario.JsonOptions);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, JsonSerializer.Deserialize<SessionSnapshot>(json, Scenario.JsonOptions)!);
        var day = loaded.Step();
        Assert.Equal(-300, day.Entries.Where(x => x.Phase == Phase.Dispatch && x.Ref?.StartsWith("CIV/") == true).Sum(x => x.Change));
        Assert.Equal(2000 - released, loaded.StepTo(65)!.Planted);
        Assert.Contains("AG-01", rc.Message);
        Assert.Equal(61, s.World.Day);
    }

    [Fact]
    public void StandaloneHoldsAreFreedFirstAndCancelOnlyReturnsTheRemainder()
    {
        var s = Start();
        Send(s, CommandEnvelope.Freight(s.NextRequestId(), "CIV", "S", "F", Cargo.Fuel, 300, priority: 3));
        Send(s, CommandEnvelope.Reserve(s.NextRequestId(), "S", 200));
        Send(s, CommandEnvelope.Reserve(s.NextRequestId(), "S", -200));
        Assert.Equal(300, Assert.Single(s.PendingManualFreight).Left);
        var rc = Send(s, CommandEnvelope.Reserve(s.NextRequestId(), "S", -100));
        Assert.Contains("CIV", rc.Message);
        Assert.Equal(200, Assert.Single(s.PendingManualFreight).Left);
        Send(s, CommandEnvelope.CancelFreight(s.NextRequestId(), "CIV"));
        Assert.Equal(1000, s.World.Stocks.Single(x => x.Id == "S").Held);
        Assert.Equal(2000, s.StepTo(65)!.Planted);
    }

    [Fact]
    public void OldPooledSnapshotRespectsRecordedHoldsWithoutEditingSource()
    {
        var snapshot = Start().CaptureSessionSnapshot();
        var world = snapshot.World;
        var old = snapshot with { World = world with
        {
            Stocks = world.Stocks.Select(x => x.Id == "S" ? x with { Held = 500 } : x).ToArray()
        } };
        var s = CampaignSession.FromSessionSnapshot(Sc, old);
        Assert.Equal(1000, Assert.Single(old.World.Queue).Left);
        Assert.Equal(500, Assert.Single(s.World.PendingFreight).Left);
        Assert.Equal(500, s.World.Stocks.Single(x => x.Id == "S").Held);
        Send(s, CommandEnvelope.Freight(s.NextRequestId(), "CIV", "S", "F", Cargo.Fuel, 300, priority: 3));
        Assert.Equal(1500, s.StepTo(65)!.Planted);
        Assert.Equal(300, s.World.Stocks.Single(x => x.Id == "F").Fuel - old.World.Stocks.Single(x => x.Id == "F").Fuel);
    }

    [Fact]
    public void OverReleaseDoesNotChangeTheQueue()
    {
        var s = Start();
        var cmd = CommandEnvelope.Reserve(s.NextRequestId(), "S", -1001);
        Assert.Equal(ReceiptStatus.Rejected, s.Submit(cmd, s.CurrentRevision).Status);
        Assert.Equal(1000, Assert.Single(s.World.PendingFreight).Left);
        Assert.Equal(1000, s.World.Stocks.Single(x => x.Id == "S").Held);
    }
}
