namespace Tide.Sim;

/// <summary>Publish the independent parent first. If the child cannot be committed,
/// the caller retains its current session and the parent remains recoverable.</summary>
public static class BranchArchive
{
    public static SaveHeader SaveCopy(string directory, CampaignSession source, string label, UiBookmark ui,
        Action<string>? beforeCommit = null)
    {
        var name = $"b{source.BranchId}_d{source.StrategicDay:00}_{Guid.NewGuid():N}{SaveStore.Extension}";
        return SaveStore.Save(Path.Combine(directory, name), source, label, ui,
            beforeCommitHook: beforeCommit, createOnly: true);
    }

    public static CampaignSession Create(string directory, CampaignSession source, long minimumId,
        UiBookmark ui, int? checkpointDay = null, Action<string>? beforeChildCommit = null)
    {
        var checkpoint = checkpointDay is int day
            ? source.Checkpoints.SingleOrDefault(c => c.Day == day)
                ?? throw new ArgumentException($"不存在第 {day} 日的节点快照", nameof(checkpointDay))
            : null;
        long latest = SaveStore.ListSaves(directory).Select(s => s.Header.BranchId)
            .Append(source.BranchId).Max();
        long id = Math.Max(minimumId, checked(latest + 1));
        var origin = SaveCopy(directory, source, $"分支前 · #{source.BranchId} · D{source.StrategicDay}", ui);
        var label = checkpoint == null ? $"分支 #{id}（D{source.StrategicDay}）"
            : $"分支 #{id}（自{checkpoint.Label}）";
        var child = source.ForkBranch(id, label, checkpointDay, origin.SaveId);
        SaveCopy(directory, child, label, ui, beforeChildCommit);
        return child;
    }
}
