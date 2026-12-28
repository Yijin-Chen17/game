namespace Tide.Sim;

/// <summary>Reapply only controls the player actually touched to a newer directive in the
/// same session. Never carry a draft into another campaign or overwrite hidden parameters.</summary>
public static class GovernanceDraft
{
    public static List<string> DescribeChanges(GovernanceDirective before, GovernanceDirective draft)
    {
        var edits = new List<string>();
        void Switch(string label, bool a, bool b)
        {
            if (a != b) edits.Add($"{label} {(b ? "开" : "关")}");
        }
        void Amount(string label, int a, int b)
        {
            if (a != b) edits.Add($"{label} {a:N0}→{b:N0}");
        }
        if (before.SupplyPresetId != draft.SupplyPresetId)
            edits.Add($"供应切换至{IndustrySocietyEngine.ResolveSupplyPreset(draft.SupplyPresetId).Name}");
        var x = before.EffectiveCity;
        var y = draft.EffectiveCity;
        Amount("停工日", x.ShockDay, y.ShockDay);
        Amount("通车日", x.RailDay, y.RailDay);
        Amount("配送上限", x.Capacity, y.Capacity);
        Amount("核销", before.BankWriteoff, draft.BankWriteoff);
        Amount("预算", x.Budget, y.Budget);
        Amount("短借", before.BankBridge, draft.BankBridge);
        Amount("出资", before.BankRecap, draft.BankRecap);
        Amount("豆田", before.BeanPlots, draft.BeanPlots);
        if (before.GrainFirst != draft.GrainFirst) edits.Add(draft.GrainFirst ? "主粮优先" : "大豆优先");
        Amount("压榨", before.PressCapacity, draft.PressCapacity);
        Switch("补差", x.PurchaseAid, y.PurchaseAid);
        Switch("转岗", x.JobRetraining, y.JobRetraining);
        Switch("电运", x.ElectricTransit, y.ElectricTransit);
        Switch("柜台", x.PaymentDesk, y.PaymentDesk);
        Switch("限价", x.PriceCap, y.PriceCap);
        Switch("节能", x.PowerSaving, y.PowerSaving);
        return edits;
    }

    // Present the accepted change against the live directive at signing, not a stale review baseline.
    public static string Feedback(GovernanceDirective before, GovernanceDirective applied, CommandReceipt receipt,
        bool continuation)
    {
        if (receipt.Status != ReceiptStatus.Accepted) return receipt.Message;
        var edits = DescribeChanges(before, applied);
        var id = receipt.RequestId;
        string summary = edits.Count == 0 ? "设置未变" : string.Join("、", edits.Take(2));
        if (edits.Count > 2) summary += $"等 {edits.Count} 项";
        string result = $"工民 #{id.Branch}·{id.Sequence} 已签发 · {summary}";
        if (receipt.Clearing is { } bank)
            result += $" · 试算到账 {bank.RecipientCredit}/{bank.Requested}，待付 {bank.Pending}";
        var oldPlan = CityPolicyComparison.DailyPlan(before.EffectiveCity);
        var newPlan = CityPolicyComparison.DailyPlan(applied.EffectiveCity);
        if (continuation && oldPlan != newPlan)
            result += $" · 补差与转岗日计划 {oldPlan.Aid + oldPlan.Training}→{newPlan.Aid + newPlan.Training}";
        return result;
    }

    public static GovernanceDirective Rebase(GovernanceDirective before, GovernanceDirective draft,
        GovernanceDirective live, bool sowingClosed)
    {
        static T Keep<T>(T oldValue, T requested, T current) =>
            EqualityComparer<T>.Default.Equals(oldValue, requested) ? current : requested;
        var a = before.EffectiveCity;
        var b = draft.EffectiveCity;
        var c = live.EffectiveCity;
        var city = c with
        {
            ElectricTransit = Keep(a.ElectricTransit, b.ElectricTransit, c.ElectricTransit),
            JobRetraining = Keep(a.JobRetraining, b.JobRetraining, c.JobRetraining),
            PaymentDesk = Keep(a.PaymentDesk, b.PaymentDesk, c.PaymentDesk),
            PurchaseAid = Keep(a.PurchaseAid, b.PurchaseAid, c.PurchaseAid),
            PriceCap = Keep(a.PriceCap, b.PriceCap, c.PriceCap),
            PowerSaving = Keep(a.PowerSaving, b.PowerSaving, c.PowerSaving),
            Budget = Keep(a.Budget, b.Budget, c.Budget)
        };
        return live with
        {
            SupplyPresetId = Keep(before.SupplyPresetId, draft.SupplyPresetId, live.SupplyPresetId),
            City = city == c ? live.City : city,
            BankBridge = Keep(before.BankBridge, draft.BankBridge, live.BankBridge),
            BankRecap = Keep(before.BankRecap, draft.BankRecap, live.BankRecap),
            BeanPlots = sowingClosed ? live.BeanPlots : Keep(before.BeanPlots, draft.BeanPlots, live.BeanPlots),
            GrainFirst = sowingClosed ? live.GrainFirst : Keep(before.GrainFirst, draft.GrainFirst, live.GrainFirst),
            PressCapacity = Keep(before.PressCapacity, draft.PressCapacity, live.PressCapacity)
        };
    }
}
