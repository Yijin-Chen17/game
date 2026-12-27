using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tide.Sim;

public sealed record SaveHeader(
    int FormatVersion,
    string RulesVersion,
    string SaveId,
    string Label,
    long BranchId,
    long? ParentBranchId,
    string? ParentSaveId,
    int? ForkDay,
    string BranchLabel,
    DateTimeOffset CreatedUtc,
    string ScenarioId,
    int Day,
    DateOnly Date,
    Phase Phase,
    long Sequence,
    string Mode);

public sealed record ContentLock(
    string ScenarioId,
    string ScenarioFingerprint,
    string[] PackOrder);

public sealed record UiBookmark(string SelectedSite = "S", int Speed = 3);

public sealed record SaveDocument(
    SaveHeader Header,
    ContentLock ContentLock,
    SessionSnapshot Session,
    JsonElement? UiState,
    string IntegrityHash);

public enum PreflightStatus
{
    Valid,
    NeedsMigration,
    IncompatibleContent,
    UnsupportedVersion,
    Corrupted,
    Missing
}

public sealed record SavePreflight(
    string Path,
    PreflightStatus Status,
    SaveHeader? Header,
    string Message,
    bool HasBackup);

public sealed record LoadedSave(
    CampaignSession Session,
    SaveHeader Header,
    UiBookmark Ui,
    bool WasMigrated,
    string? Warning);

public sealed record SaveEntry(
    string Path,
    SaveHeader Header,
    bool HasBackup);

public sealed class SaveStoreException(PreflightStatus status, string message, Exception? inner = null)
    : IOException(message, inner)
{
    public PreflightStatus Status { get; } = status;
}

/// <summary>
/// Crash-safe atomic persistence with SHA-256 integrity verification, backup generation,
/// read-only preflight checks, and copy-based schema migration.
/// </summary>
public static class SaveStore
{
    public const int CurrentFormatVersion = 2;
    public const string CurrentRulesVersion = "0.2.0-m2";
    public const string Extension = ".tidesave.json";

    private static readonly JsonSerializerOptions WriteOptions = new(Scenario.JsonOptions)
    {
        WriteIndented = true
    };

    public static string ComputeIntegrityHash(SaveHeader header, ContentLock contentLock, SessionSnapshot session)
    {
        var canonical = JsonSerializer.Serialize(new { header, contentLock, session }, Scenario.JsonOptions);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static SaveHeader Save(
        string path,
        CampaignSession session,
        string label,
        UiBookmark? ui = null,
        string mode = "campaign",
        Action<string>? beforeCommitHook = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("存档路径不能为空", nameof(path));

        string fullPath = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("存档目录无效", nameof(path));
        Directory.CreateDirectory(dir);

        var snap = session.CaptureSessionSnapshot();
        var rev = session.CurrentRevision;
        var header = new SaveHeader(
            CurrentFormatVersion,
            CurrentRulesVersion,
            Guid.NewGuid().ToString("N")[..12],
            string.IsNullOrWhiteSpace(label) ? $"第 {rev.Day} 日存档" : label.Trim(),
            session.BranchId,
            session.ParentBranchId,
            session.ParentSaveId,
            session.ForkDay,
            session.BranchLabel,
            DateTimeOffset.UtcNow,
            session.Scenario.Id,
            session.StrategicDay,
            session.GrandCampaign?.Date ?? session.World.CurrentDate,
            rev.Phase,
            rev.Sequence,
            mode);

        var contentLock = new ContentLock(
            session.Scenario.Id,
            session.Scenario.Fingerprint(),
            [.. session.PackOrder]);

        JsonElement? uiElement = ui == null
            ? null
            : JsonSerializer.SerializeToElement(ui, Scenario.JsonOptions);

        string hash = ComputeIntegrityHash(header, contentLock, snap);
        var doc = new SaveDocument(header, contentLock, snap, uiElement, hash);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(doc, WriteOptions);

        string tempPath = $"{fullPath}.tmp.{Guid.NewGuid():N}";
        string backupPath = $"{fullPath}.bak";
        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                fs.Write(payload, 0, payload.Length);
                fs.Flush(flushToDisk: true);
            }

            // Verify written file before promoting.
            var check = Preflight(tempPath, session.Scenario);
            if (check.Status != PreflightStatus.Valid)
                throw new SaveStoreException(check.Status, $"写入校验失败：{check.Message}");

            // Also verify simulation state can be cleanly constructed from the temp file.
            var verifyDoc = JsonSerializer.Deserialize<SaveDocument>(File.ReadAllBytes(tempPath), Scenario.JsonOptions)
                ?? throw new SaveStoreException(PreflightStatus.Corrupted, "校验反序列化为空");
            _ = CampaignSession.FromSessionSnapshot(session.Scenario, verifyDoc.Session);

            // Optional test hook to simulate crash/IO failure before atomic promotion.
            beforeCommitHook?.Invoke(tempPath);

            if (File.Exists(fullPath))
            {
                var existing = Preflight(fullPath, session.Scenario);
                if (existing.Status is PreflightStatus.Valid or PreflightStatus.NeedsMigration)
                    File.Copy(fullPath, backupPath, overwrite: true);
            }

            File.Move(tempPath, fullPath, overwrite: true);
            return header;
        }
        catch
        {
            TryDeleteQuietly(tempPath);
            throw;
        }
    }

    public static SavePreflight Preflight(string path, Scenario scenario)
    {
        bool hasBackup = File.Exists($"{path}.bak");
        if (!File.Exists(path))
            return new(path, PreflightStatus.Missing, null, "存档文件不存在。", hasBackup);

        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var root = JsonNode.Parse(json)?.AsObject();
            if (root == null)
                return new(path, PreflightStatus.Corrupted, null, "存档 JSON 根节点损坏。", hasBackup);

            var headerNode = root["header"]?.AsObject();
            if (headerNode == null)
                return new(path, PreflightStatus.Corrupted, null, "缺少存档头信息。", hasBackup);

            int version = headerNode["formatVersion"]?.GetValue<int>() ?? 0;
            if (version <= 0)
                return new(path, PreflightStatus.Corrupted, null, "存档版本号无效。", hasBackup);

            if (version > CurrentFormatVersion)
                return new(path, PreflightStatus.UnsupportedVersion, null,
                    $"存档格式版本 v{version} 高于当前支持版本 v{CurrentFormatVersion}，无法加载。", hasBackup);

            if (version == 1)
            {
                return PreflightV1(path, root, scenario, hasBackup);
            }

            var doc = JsonSerializer.Deserialize<SaveDocument>(json, Scenario.JsonOptions);
            if (doc?.Header == null || doc.ContentLock == null || doc.Session == null)
                return new(path, PreflightStatus.Corrupted, null, "存档关键数据块缺失。", hasBackup);

            string expectedHash = ComputeIntegrityHash(doc.Header, doc.ContentLock, doc.Session);
            // Older v2 saves predate optional campaign, formation and command fields.
            // Verify the actual on-disk representation before default values were filled in.
            if (!string.Equals(expectedHash, doc.IntegrityHash, StringComparison.OrdinalIgnoreCase))
            {
                var original = JsonSerializer.Serialize(new
                {
                    header = root["header"], contentLock = root["contentLock"], session = root["session"]
                }, Scenario.JsonOptions);
                expectedHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(original)));
            }
            if (!string.Equals(expectedHash, doc.IntegrityHash, StringComparison.OrdinalIgnoreCase))
                return new(path, PreflightStatus.Corrupted, doc.Header, "存档完整性校验失败（文件可能损坏或被篡改）。", hasBackup);

            if (doc.ContentLock.ScenarioId != scenario.Id)
                return new(path, PreflightStatus.IncompatibleContent, doc.Header,
                    $"剧本不匹配：存档为 {doc.ContentLock.ScenarioId}，当前为 {scenario.Id}。", hasBackup);

            if (!string.Equals(doc.ContentLock.ScenarioFingerprint, scenario.Fingerprint(), StringComparison.OrdinalIgnoreCase))
            {
                string locked = doc.ContentLock.PackOrder is { Length: > 0 }
                    ? string.Join(", ", doc.ContentLock.PackOrder)
                    : doc.ContentLock.ScenarioId;
                return new(path, PreflightStatus.IncompatibleContent, doc.Header,
                    $"基础剧本或内容包指纹已变化（存档锁定组合：{locked}），请恢复对应内容包组合后再读档。", hasBackup);
            }

            return new(path, PreflightStatus.Valid, doc.Header, "存档校验通过。", hasBackup);
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException)
        {
            return new(path, PreflightStatus.Corrupted, null, $"读取存档失败：{ex.Message}", hasBackup);
        }
    }

    public static LoadedSave Load(string path, Scenario scenario, bool allowMigration = true)
    {
        var check = Preflight(path, scenario);
        if (check.Status == PreflightStatus.Missing)
            throw new SaveStoreException(check.Status, check.Message);
        if (check.Status is PreflightStatus.Corrupted or PreflightStatus.IncompatibleContent or PreflightStatus.UnsupportedVersion)
            throw new SaveStoreException(check.Status, check.Message);

        string json = File.ReadAllText(path, Encoding.UTF8);

        if (check.Status == PreflightStatus.NeedsMigration)
        {
            if (!allowMigration)
                throw new SaveStoreException(PreflightStatus.NeedsMigration, "该存档属于旧版本格式，需启用迁移后加载。");

            return LoadAndMigrateV1(json, scenario);
        }

        var doc = JsonSerializer.Deserialize<SaveDocument>(json, Scenario.JsonOptions)
            ?? throw new SaveStoreException(PreflightStatus.Corrupted, "存档解析为空。");

        var session = CampaignSession.FromSessionSnapshot(scenario, doc.Session, doc.ContentLock.PackOrder);
        var (ui, warning) = ParseUiSafely(doc.UiState, scenario);
        return new LoadedSave(session, doc.Header, ui, WasMigrated: false, warning);
    }

    public static SavePreflight Preflight(string path, CompiledContent compiled)
    {
        var check = Preflight(path, compiled.Scenario);
        if (check.Status != PreflightStatus.Valid) return check;

        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var doc = JsonSerializer.Deserialize<SaveDocument>(json, Scenario.JsonOptions);
            if (doc?.ContentLock.PackOrder is { } savedOrder && !savedOrder.SequenceEqual(compiled.PackOrder, StringComparer.Ordinal))
            {
                return new(path, PreflightStatus.IncompatibleContent, doc.Header,
                    $"内容包加载顺序不一致（存档：{string.Join(", ", savedOrder)}；当前：{string.Join(", ", compiled.PackOrder)}）。",
                    check.HasBackup);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new(path, PreflightStatus.Corrupted, check.Header, $"读取存档内容锁失败：{ex.Message}", check.HasBackup);
        }
        return check;
    }

    public static LoadedSave Load(string path, CompiledContent compiled, bool allowMigration = true)
    {
        var check = Preflight(path, compiled);
        if (check.Status is PreflightStatus.Missing or PreflightStatus.Corrupted or PreflightStatus.IncompatibleContent or PreflightStatus.UnsupportedVersion)
            throw new SaveStoreException(check.Status, check.Message);
        return Load(path, compiled.Scenario, allowMigration);
    }

    public static SaveHeader MigrateToCopy(string sourcePath, string targetPath, Scenario scenario)
    {
        if (Path.GetFullPath(sourcePath) == Path.GetFullPath(targetPath))
            throw new ArgumentException("迁移副本不得覆盖原始旧存档。");

        var loaded = Load(sourcePath, scenario, allowMigration: true);
        return Save(targetPath, loaded.Session, $"{loaded.Header.Label}（已迁移）", loaded.Ui, loaded.Header.Mode);
    }

    public static LoadedSave? TryLoadBackup(string primaryPath, Scenario scenario)
    {
        string backupPath = $"{primaryPath}.bak";
        if (!File.Exists(backupPath)) return null;
        return Load(backupPath, scenario, allowMigration: true);
    }

    public static SaveEntry[] ListSaves(string directory)
    {
        if (!Directory.Exists(directory)) return [];
        var entries = new List<SaveEntry>();
        foreach (string file in Directory.EnumerateFiles(directory, "*" + Extension))
        {
            string name = Path.GetFileName(file);
            if (name.Contains(".tmp.", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                string json = File.ReadAllText(file, Encoding.UTF8);
                var root = JsonNode.Parse(json)?.AsObject();
                var headerNode = root?["header"];
                if (headerNode == null) continue;
                var header = headerNode.Deserialize<SaveHeader>(Scenario.JsonOptions);
                if (header != null)
                    entries.Add(new SaveEntry(file, header, File.Exists($"{file}.bak")));
            }
            catch
            {
                // Skip unreadable/partial files without crashing directory enumeration.
            }
        }
        return entries
            .OrderByDescending(e => e.Header.CreatedUtc)
            .ThenBy(e => e.Header.SaveId, StringComparer.Ordinal)
            .ToArray();
    }

    private static SavePreflight PreflightV1(string path, JsonObject root, Scenario scenario, bool hasBackup)
    {
        try
        {
            var headerNode = root["header"]!.AsObject();
            string scenarioId = headerNode["scenarioId"]?.GetValue<string>() ?? "";
            if (scenarioId != scenario.Id)
                return new(path, PreflightStatus.IncompatibleContent, null,
                    $"v1 存档剧本不匹配：{scenarioId}", hasBackup);

            if (root["world"] == null)
                return new(path, PreflightStatus.Corrupted, null, "v1 存档缺少世界快照。", hasBackup);

            string fingerprint = root["scenarioFingerprint"]?.GetValue<string>() ?? "";
            if (!string.IsNullOrEmpty(fingerprint)
                && !string.Equals(fingerprint, scenario.Fingerprint(), StringComparison.OrdinalIgnoreCase))
                return new(path, PreflightStatus.IncompatibleContent, null, "v1 存档内容指纹不匹配。", hasBackup);

            return new(path, PreflightStatus.NeedsMigration, null,
                "检测到 v1 旧版存档，可在副本上自动迁移至 v2（保留原档不变）。", hasBackup);
        }
        catch (Exception ex)
        {
            return new(path, PreflightStatus.Corrupted, null, $"v1 存档结构无效：{ex.Message}", hasBackup);
        }
    }

    private static LoadedSave LoadAndMigrateV1(string json, Scenario scenario)
    {
        var root = JsonNode.Parse(json)?.AsObject()
            ?? throw new SaveStoreException(PreflightStatus.Corrupted, "v1 存档解析失败。");
        var h = root["header"]!.AsObject();
        var worldSnap = root["world"].Deserialize<CampaignSnapshot>(Scenario.JsonOptions)
            ?? throw new SaveStoreException(PreflightStatus.Corrupted, "v1 世界快照损坏。");

        string label = h["label"]?.GetValue<string>() ?? "旧版迁移存档";
        string saveId = h["saveId"]?.GetValue<string>() ?? Guid.NewGuid().ToString("N")[..12];
        DateTimeOffset created = h["createdUtc"]?.GetValue<DateTimeOffset>() ?? DateTimeOffset.UtcNow;

        var sessionSnap = new SessionSnapshot(
            BranchId: 1,
            ParentBranchId: null,
            ParentSaveId: saveId,
            ForkDay: null,
            BranchLabel: "主时间线（v1迁移）",
            InitialPlan: worldSnap.Plan,
            Sequence: 0,
            NextRequestSequence: 0,
            ActivePolicy: new DayPolicy(),
            World: worldSnap,
            CommandLog: [],
            Receipts: [],
            Checkpoints: []);

        var session = CampaignSession.FromSessionSnapshot(scenario, sessionSnap);
        var migratedHeader = new SaveHeader(
            CurrentFormatVersion,
            CurrentRulesVersion,
            saveId,
            label,
            1,
            null,
            saveId,
            null,
            session.BranchLabel,
            created,
            scenario.Id,
            session.World.Day,
            session.World.CurrentDate,
            session.CurrentRevision.Phase,
            0,
            "campaign");

        return new LoadedSave(
            session,
            migratedHeader,
            new UiBookmark(),
            WasMigrated: true,
            Warning: "已从 v1 存档在内存副本完成迁移，原始 v1 文件未被修改。");
    }

    private static (UiBookmark Ui, string? Warning) ParseUiSafely(JsonElement? uiState, Scenario scenario)
    {
        if (uiState is null) return (new UiBookmark(), null);
        try
        {
            var ui = uiState.Value.Deserialize<UiBookmark>(Scenario.JsonOptions);
            if (ui == null) return (new UiBookmark(), "界面可选块为空，已恢复默认视角。");
            string site = scenario.Nodes.Any(n => n.Id == ui.SelectedSite) ? ui.SelectedSite : "S";
            int speed = Math.Clamp(ui.Speed, 0, 4);
            return (new UiBookmark(site, speed), null);
        }
        catch
        {
            return (new UiBookmark(), "界面可选块已损坏，已自动恢复默认视角（模拟数据完全不受影响）。");
        }
    }

    public static bool DeleteSave(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full = Path.GetFullPath(path);
        bool existed = File.Exists(full);
        TryDeleteQuietly(full);
        TryDeleteQuietly(full + ".bak");
        return existed;
    }

    private static void TryDeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }
}
