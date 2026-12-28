using System.Text.Json;

namespace Tide.Sim;

/// <summary>Compare two actual first-season settlements. Never simulate an unfinished
/// parent or substitute another file with the same branch number.</summary>
public sealed record SeasonBranchReview(EpilogueReport? Parent, string Status)
{
    public static SeasonBranchReview Read(string directory, CampaignSession child)
    {
        if (!child.World.Complete || child.InContinuation) return new(null, "请在首季结算时比较。");
        if (child.ParentBranchId is not long branch || string.IsNullOrWhiteSpace(child.ParentSaveId))
            return new(null, "没有可核对的原局存档编号。");
        try
        {
            var matches = SaveStore.ListSaves(directory).Where(s => s.Header.SaveId == child.ParentSaveId).ToArray();
            if (matches.Length == 0) return new(null, "未找到分支时保存的原局。请检查档案库。");
            if (matches.Length != 1) return new(null, "找到多个相同编号的原局，无法唯一核对。");
            var loaded = SaveStore.Load(matches[0].Path, child.Scenario, allowMigration: false);
            var parent = loaded.Session;
            if (loaded.Header.SaveId != child.ParentSaveId || loaded.Header.BranchId != branch ||
                parent.BranchId != branch || parent.InitialPlan != child.InitialPlan ||
                loaded.Header.RulesVersion != SaveStore.CurrentRulesVersion || !parent.PackOrder.SequenceEqual(child.PackOrder))
                return new(null, "原局来源、起始方案或规则不同，无法比较。");
            if (!parent.World.Complete)
                return new(null, $"原局只结算到 D{parent.World.Day}，没有首季期末结果。");
            if (parent.InContinuation || parent.World.Day != child.World.Day ||
                parent.World.CurrentDate != child.World.CurrentDate || loaded.Header.Day != child.World.Day)
                return new(null, "两份档案的结算时点不同，无法比较。");
            return new(ScenarioEvents.BuildEpilogue(parent), $"原局 #{branch} → 分支 #{child.BranchId}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or
            ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return new(null, "原局无法读取或校验未通过。当前复盘仍可查看。");
        }
    }
}
