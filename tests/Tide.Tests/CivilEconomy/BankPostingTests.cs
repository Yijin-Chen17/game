using System.Text.Json;
using Tide.Sim;

namespace Tide.Tests;

public class BankPostingTests
{
    private static readonly Scenario Sc = Scenario.Load(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static CampaignSession Begin()
    {
        var s = new CampaignSession(Sc, Sc.Select("port-escort"));
        s.StepTo(59);
        return s;
    }

    [Fact]
    public void DelayedOnlineReplyAndRepeatedDeskInquirySurviveActualSave()
    {
        var s = Begin();
        var version = s.CurrentRevision;
        var order = CommandEnvelope.GovernanceOrder(s.NextRequestId("governance"), new(BankBridge: 0));
        var original = s.Submit(order, version);
        Assert.Equal(new BankPosting(59, 35, 20, 15, 110, 90, 20, 0, 0), original.Clearing);
        var path = Path.Combine(Path.GetTempPath(), $"tide_posting_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            SaveStore.Save(path, s, "未收回执");
            var loaded = SaveStore.Load(path, Sc).Session;
            string State() => JsonSerializer.Serialize(loaded.CaptureSessionSnapshot(), Scenario.JsonOptions);
            var before = State();
            Assert.Equal(order.RequestId, loaded.LatestBankOrder);
            Assert.Equal(original.Clearing, loaded.LookupBankReceipt(order.RequestId));
            Assert.Equal(original.Clearing, loaded.LookupBankReceipt(order.RequestId));
            var delayed = loaded.Submit(order, version);
            Assert.Equal(ReceiptStatus.DuplicateAccepted, delayed.Status);
            Assert.Equal(original.Clearing, delayed.Clearing);
            Assert.Equal(before, State());
            Assert.Single(loaded.CommandLog);
            Assert.Equal(new[] { order.RequestId }, loaded.BankOrderHistory());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void LaterPolicyDoesNotReplaceOldOrderOrCreateASecondPaymentForUnrelatedChanges()
    {
        var s = Begin();
        CommandReceipt Sign(GovernanceDirective d) => s.Submit(CommandEnvelope.GovernanceOrder(
            s.NextRequestId("governance"), d), s.CurrentRevision);
        var first = Sign(new(BankBridge: 0));
        s.Step();
        var unrelated = Sign(s.GovernanceDirective with { BeanPlots = 20 });
        Assert.Null(unrelated.Clearing);
        Assert.Equal(first.RequestId, s.LatestBankOrder);
        var second = Sign(s.GovernanceDirective with { BankBridge = 15 });
        Assert.Equal(35, second.Clearing!.Paid);
        Assert.Equal(20, s.LookupBankReceipt(first.RequestId)!.Paid);
        Assert.Equal(second.RequestId, s.LatestBankOrder);
        var child = s.ForkBranch(2, "早先的窗口", 60);
        Assert.Equal(new[] { first.RequestId, second.RequestId }, s.BankOrderHistory());
        Assert.Equal(new[] { first.RequestId }, child.BankOrderHistory());
        Assert.Equal(first.RequestId, child.LatestBankOrder);
        Assert.Null(child.LookupBankReceipt(second.RequestId));
        Assert.Null(s.ForkBranch(3, "最初", 0).LatestBankOrder);
    }

    [Fact]
    public void SameDayReceiptsKeepSubmissionOrderAcrossReloadAndIndependentOfIssuer()
    {
        var s = Begin();
        CommandReceipt Post(string issuer, int bridge) => s.Submit(CommandEnvelope.GovernanceOrder(
            s.NextRequestId(issuer), new(BankBridge: bridge)), s.CurrentRevision);
        var a = Post("window-z", 0);
        var b = Post("window-a", 15);
        Assert.Null(Post("window-c", 15).Clearing);
        var original = s.CaptureSessionSnapshot();
        var restored = CampaignSession.FromSessionSnapshot(Sc, original with { Receipts = original.Receipts.Reverse().ToArray() });
        var before = JsonSerializer.Serialize(restored.CaptureSessionSnapshot(), Scenario.JsonOptions);
        Assert.Equal(new[] { a.RequestId, b.RequestId }, restored.BankOrderHistory());
        Assert.Equal(b.RequestId, restored.LatestBankOrder);
        Assert.Equal(new[] { 20, 35 }, restored.BankOrderHistory().Select(id => restored.LookupBankReceipt(id)!.Paid));
        Assert.Equal(before, JsonSerializer.Serialize(restored.CaptureSessionSnapshot(), Scenario.JsonOptions));
    }

    [Fact]
    public void MissingOrConflictingReceiptCannotBeRebuiltFromANewerPolicy()
    {
        var s = Begin();
        var first = s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId(), new(BankBridge: 0)), s.CurrentRevision);
        var next = s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId(), new(BankBridge: 15)), s.CurrentRevision);
        var snapshot = s.CaptureSessionSnapshot();
        foreach (var receipts in new CommandReceipt[][] { [first], [first, next with { Clearing = first.Clearing }] })
        {
            var restored = CampaignSession.FromSessionSnapshot(Sc, snapshot with { Receipts = receipts });
            Assert.Equal(new[] { first.RequestId }, restored.BankOrderHistory());
            Assert.Equal(first.RequestId, restored.LatestBankOrder);
        }
    }

    [Fact]
    public void FeedbackUsesStoredPostingAndSeparatesNationalDailyPlanFromTrialPayment()
    {
        var s = Begin();
        var original = s.GovernanceDirective;
        var signed = original with { BankBridge = 0, City = original.EffectiveCity with { JobRetraining = false } };
        var cmd = CommandEnvelope.GovernanceOrder(s.NextRequestId("governance"), signed);
        var receipt = s.Submit(cmd, s.CurrentRevision);
        string Show(CommandReceipt r, bool continuation = true) => GovernanceDraft.Feedback(original, signed, r, continuation);
        var result = Show(receipt);
        Assert.Contains($"#{cmd.RequestId.Branch}·{cmd.RequestId.Sequence}", result);
        Assert.Contains("短借 15→0、转岗 关", result);
        Assert.Contains("试算到账 20/35，待付 15", result);
        Assert.Contains("日计划 48→34", result);
        Assert.DoesNotContain("日计划", Show(receipt, false));
        var duplicate = s.Submit(cmd, s.CurrentRevision);
        Assert.Equal(duplicate.Message, Show(duplicate));
        var invalid = s.Submit(CommandEnvelope.GovernanceOrder(s.NextRequestId(), new(BankBridge: -1)), s.CurrentRevision);
        Assert.Equal(invalid.Message, Show(invalid));
        Assert.DoesNotContain("试算到账", Show(receipt with { Clearing = null }));
    }

    [Fact]
    public void RejectedAndLegacyOrdersCannotProduceNewPostings()
    {
        var s = Begin();
        var rejected = CommandEnvelope.GovernanceOrder(s.NextRequestId(), new(BankBridge: -1));
        Assert.Equal(ReceiptStatus.Rejected, s.Submit(rejected, s.CurrentRevision).Status);
        Assert.Null(s.LookupBankReceipt(rejected.RequestId));
        var order = CommandEnvelope.GovernanceOrder(s.NextRequestId(), new(BankBridge: 0));
        var receipt = s.Submit(order, s.CurrentRevision);
        var snapshot = s.CaptureSessionSnapshot();
        var old = snapshot with
        {
            Receipts = [receipt with { Clearing = null }],
            CommandLog = [snapshot.CommandLog.Single() with { Receipt = receipt with { Clearing = null } }]
        };
        var json = JsonSerializer.Serialize(old, Scenario.JsonOptions);
        Assert.DoesNotContain("\"clearing\"", json);
        var loaded = CampaignSession.FromSessionSnapshot(Sc, old);
        Assert.Empty(loaded.BankOrderHistory());
        Assert.Null(loaded.LatestBankOrder);
        Assert.Null(loaded.LookupBankReceipt(order.RequestId));
        Assert.Null(loaded.Submit(order, loaded.CurrentRevision).Clearing);
    }
}
