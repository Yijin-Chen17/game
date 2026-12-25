using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tide.Sim;

public enum DiagnosticSeverity
{
    Info,
    Warning,
    Error
}

public sealed record PackDiagnostic(
    DiagnosticSeverity Severity,
    string Code,
    string PackId,
    string File,
    string FieldPath,
    string TargetId,
    string Message,
    string FixHint);

public sealed record PackManifest(
    string Id,
    string Version,
    int Api,
    Dictionary<string, string> Requires,
    string[] Content,
    string? Name = null,
    string? Description = null,
    Dictionary<string, string>? OptionalRequires = null,
    string[]? Conflicts = null);

public sealed record PackInfo(
    string Id,
    string Name,
    string Description,
    string Version,
    int Api,
    string Directory,
    string Fingerprint,
    PackManifest Manifest);

public sealed record ProvenanceEntry(
    string TargetId,
    string Field,
    string SourcePackId,
    string SourceFile,
    string Operation,
    string Summary);

public sealed record DiscoveredPack(
    string Directory,
    string FolderName,
    PackManifest? Manifest,
    PackDiagnostic[] Diagnostics)
{
    public bool Valid => Manifest != null && !Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
}

public sealed record CompiledContent(
    Scenario Scenario,
    PackInfo[] LoadedPacks,
    string[] PackOrder,
    string CatalogFingerprint,
    ProvenanceEntry[] Provenance,
    PackDiagnostic[] Diagnostics)
{
    public bool Success => !Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    public ProvenanceEntry[] TraceTarget(string targetId)
    {
        string normalized = PackCompiler.NormalizeRouteId(targetId);
        return Provenance
            .Where(p => string.Equals(p.TargetId, targetId, StringComparison.Ordinal)
                || string.Equals(p.TargetId, normalized, StringComparison.Ordinal))
            .ToArray();
    }
}

/// <summary>
/// Declarative content pack discovery, dependency resolution, conflict validation,
/// field-level merging, provenance tracking, and deterministic content locking (GDD 10 §9.2-9.6).
/// </summary>
public static partial class PackCompiler
{
    public const int SupportedApiVersion = 1;
    public const string BasePackId = "base";
    public const string BasePackVersion = "1.0.0";
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxFilesPerPack = 64;
    public const int MaxOpsPerFile = 512;

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$")]
    private static partial Regex PackIdRegex();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex SemVerRegex();

    [GeneratedRegex(@"^[a-z][a-z0-9_]*$")]
    private static partial Regex LocalIdRegex();

    private static readonly HashSet<string> AllowedManifestFields = new(StringComparer.Ordinal)
    {
        "id", "version", "api", "requires", "content", "name", "description", "optionalRequires", "conflicts"
    };

    private static readonly HashSet<string> AllowedAddRouteFields = new(StringComparer.Ordinal)
    {
        "from", "to", "cargo", "capacity", "days", "name", "oneWay"
    };

    private static readonly HashSet<string> AllowedPatchRouteFields = new(StringComparer.Ordinal)
    {
        "name", "capacity", "days"
    };

    private static readonly Dictionary<string, string> BaseSiteMap = new(StringComparer.Ordinal)
    {
        ["base:shanghai"] = "S",
        ["base:farm"] = "A",
        ["base:factory"] = "F",
        ["base:overseas"] = "O"
    };

    private static readonly Dictionary<string, Cargo> BaseCargoMap = new(StringComparer.Ordinal)
    {
        ["base:fuel"] = Cargo.Fuel,
        ["base:grain"] = Cargo.Grain,
        ["base:goods"] = Cargo.Goods
    };

    private static readonly Dictionary<string, string> BaseRouteMap = new(StringComparer.Ordinal)
    {
        ["base:SA"] = "SA",
        ["base:AF"] = "AF",
        ["base:FS"] = "FS",
        ["base:OS"] = "OS"
    };

    public static string NormalizeRouteId(string id) =>
        BaseRouteMap.TryGetValue(id, out var mapped) ? mapped : id;

    public static CompiledContent BaseOnly(Scenario baseScenario)
    {
        var provenance = baseScenario.Routes
            .Select(r => new ProvenanceEntry(
                r.Id,
                "*",
                BasePackId,
                Scenario.FileName,
                "base",
                $"{r.Name}（{r.From}→{r.To}，日载 {r.Capacity}，{r.Days} 天）"))
            .ToArray();
        string[] order = [$"{baseScenario.Id}@{SaveStore.CurrentRulesVersion}"];
        return new CompiledContent(
            baseScenario,
            [],
            order,
            baseScenario.Fingerprint(),
            provenance,
            []);
    }

    public static DiscoveredPack[] Discover(string modsRoot)
    {
        if (string.IsNullOrWhiteSpace(modsRoot) || !Directory.Exists(modsRoot))
            return [];

        var results = new List<DiscoveredPack>();
        foreach (string dir in Directory.EnumerateDirectories(modsRoot).OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal))
        {
            string folder = Path.GetFileName(dir);
            var diags = new List<PackDiagnostic>();
            var loaded = ReadPackCandidate(dir, 0, diags);
            results.Add(new DiscoveredPack(Path.GetFullPath(dir), folder, loaded?.Manifest, diags.ToArray()));
        }
        return results.ToArray();
    }

    public static CompiledContent Compile(Scenario baseScenario, IEnumerable<string> packDirectories)
    {
        var dirs = packDirectories?
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(Path.GetFullPath)
            .ToArray() ?? [];

        if (dirs.Length == 0)
            return BaseOnly(baseScenario);

        var diagnostics = new List<PackDiagnostic>();
        var candidates = new List<PackCandidate>();
        var seenIds = new Dictionary<string, string>(StringComparer.Ordinal);

        // Step 1: Discover, security-check, and parse manifests + content files.
        for (int i = 0; i < dirs.Length; i++)
        {
            var candidate = ReadPackCandidate(dirs[i], i, diagnostics);
            if (candidate == null) continue;

            if (seenIds.TryGetValue(candidate.Manifest.Id, out var firstDir))
            {
                diagnostics.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error,
                    "DuplicatePackId",
                    candidate.Manifest.Id,
                    "manifest.json",
                    "id",
                    candidate.Manifest.Id,
                    $"扩展包 ID 重复：{candidate.Manifest.Id} 同时出现在 {firstDir} 与 {candidate.Directory}。",
                    "每个扩展包 ID 只能启用一个版本，请取消勾选重复目录。"));
                continue;
            }

            seenIds[candidate.Manifest.Id] = candidate.Directory;
            candidates.Add(candidate);
        }

        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            return Failed(baseScenario, diagnostics);

        // Step 2: Validate dependencies, versions, conflicts, and detect cycles.
        var byId = candidates.ToDictionary(c => c.Manifest.Id, StringComparer.Ordinal);
        ValidateRelations(candidates, byId, diagnostics);

        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            return Failed(baseScenario, diagnostics);

        // Step 3: Deterministic topological sort (dependency order -> player order -> pack ID).
        var ordered = TopologicalSort(candidates, byId, diagnostics);
        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            return Failed(baseScenario, diagnostics);

        // Step 4 & 5: Register base catalog and apply add / patch / disable operations.
        var routes = baseScenario.Routes.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var disabledRoutes = new HashSet<string>(StringComparer.Ordinal);
        var routeOwners = baseScenario.Routes.ToDictionary(r => r.Id, _ => BasePackId, StringComparer.Ordinal);
        var fieldWriters = new Dictionary<(string TargetId, string Field), (string PackId, string ValueText)>();
        var provenance = new List<ProvenanceEntry>();

        foreach (var r in baseScenario.Routes)
        {
            provenance.Add(new ProvenanceEntry(
                r.Id,
                "*",
                BasePackId,
                Scenario.FileName,
                "base",
                $"{r.Name}（{r.From}→{r.To}，日载 {r.Capacity}，{r.Days} 天）"));
        }

        var loadedInfos = new List<PackInfo>();
        foreach (var pack in ordered)
        {
            ApplyPack(pack, baseScenario, routes, disabledRoutes, routeOwners, fieldWriters, provenance, diagnostics);
            loadedInfos.Add(new PackInfo(
                pack.Manifest.Id,
                string.IsNullOrWhiteSpace(pack.Manifest.Name) ? pack.Manifest.Id : pack.Manifest.Name!,
                pack.Manifest.Description ?? "",
                pack.Manifest.Version,
                pack.Manifest.Api,
                pack.Directory,
                pack.Fingerprint,
                pack.Manifest));
        }

        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            return Failed(baseScenario, diagnostics);

        // Step 6: Re-validate merged scenario invariants.
        var mergedRoutes = routes.Values
            .OrderBy(r => r.Relief ? 1 : 0)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .ToArray();
        var mergedScenario = baseScenario with { Routes = mergedRoutes };

        try
        {
            mergedScenario.Validate();
        }
        catch (InvalidDataException ex)
        {
            diagnostics.Add(new PackDiagnostic(
                DiagnosticSeverity.Error,
                "ScenarioValidationFailed",
                ordered[^1].Manifest.Id,
                "merged",
                "routes",
                baseScenario.Id,
                $"合并后剧本校验失败：{ex.Message}",
                "检查新增或修改的线路参数是否满足基础剧本约束。"));
            return Failed(baseScenario, diagnostics);
        }

        // Step 7: Freeze pack order and deterministic catalog fingerprint.
        string[] packOrder =
        [
            $"{baseScenario.Id}@{SaveStore.CurrentRulesVersion}",
            .. loadedInfos.Select(p => $"{p.Id}@{p.Version}")
        ];
        string catalogSeed = mergedScenario.Fingerprint() + "|"
            + string.Join("|", loadedInfos.Select(p => $"{p.Id}@{p.Version}:{p.Fingerprint}"));
        string catalogFingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(catalogSeed)));

        return new CompiledContent(
            mergedScenario,
            loadedInfos.ToArray(),
            packOrder,
            catalogFingerprint,
            provenance.ToArray(),
            diagnostics.ToArray());
    }

    private sealed record PackCandidate(
        string Directory,
        int PlayerOrder,
        PackManifest Manifest,
        Dictionary<string, string> FileContents,
        string Fingerprint);

    private static CompiledContent Failed(Scenario baseScenario, List<PackDiagnostic> diagnostics)
    {
        var baseCompiled = BaseOnly(baseScenario);
        return baseCompiled with { Diagnostics = diagnostics.ToArray() };
    }

    private static PackCandidate? ReadPackCandidate(string dir, int playerOrder, List<PackDiagnostic> diags)
    {
        string packLabel = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!Directory.Exists(dir))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "PackDirMissing", packLabel, "", "", packLabel,
                $"扩展包目录不存在：{dir}", "检查 --mods 参数路径或重新选择扩展包目录。"));
            return null;
        }

        string rootFull = ResolveCanonicalPath(dir);
        string manifestPath = Path.Combine(rootFull, "manifest.json");
        if (!ValidateFileSecurity(rootFull, manifestPath, packLabel, "manifest.json", diags))
            return null;

        JsonObject? root;
        string manifestRaw;
        try
        {
            manifestRaw = File.ReadAllText(manifestPath, Encoding.UTF8);
            root = JsonNode.Parse(manifestRaw)?.AsObject();
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "ManifestParseError", packLabel, "manifest.json", "$", packLabel,
                $"manifest.json 解析失败：{ex.Message}", "请确认 manifest.json 为合法的 UTF-8 JSON 对象。"));
            return null;
        }

        if (root == null)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "ManifestInvalidRoot", packLabel, "manifest.json", "$", packLabel,
                "manifest.json 根节点必须为 JSON 对象。", "请使用 {...} 对象格式编写清单。"));
            return null;
        }

        bool hasErr = false;
        foreach (var kv in root)
        {
            if (!AllowedManifestFields.Contains(kv.Key))
            {
                hasErr = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "UnknownManifestField", packLabel, "manifest.json", kv.Key, packLabel,
                    $"manifest.json 包含未受支持的字段：{kv.Key}", "仅允许使用 id/version/api/requires/content/name/description/optionalRequires/conflicts。"));
            }
        }

        string id = ReadRequiredString(root, "id", packLabel, "manifest.json", diags, ref hasErr);
        string diagPackId = string.IsNullOrWhiteSpace(id) ? packLabel : id;
        if (!string.IsNullOrWhiteSpace(id) && !PackIdRegex().IsMatch(id))
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidPackId", diagPackId, "manifest.json", "id", id,
                $"扩展包 ID 格式不合法：{id}（需至少两段小写命名空间，如 example.relief）。",
                "请改为形如 author.pack_name 的小写字母、数字和下划线命名。"));
        }

        string version = ReadRequiredString(root, "version", diagPackId, "manifest.json", diags, ref hasErr);
        if (!string.IsNullOrWhiteSpace(version) && !SemVerRegex().IsMatch(version))
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidSemVer", diagPackId, "manifest.json", "version", id,
                $"版本号不符合 SemVer 格式：{version}。", "请使用主.次.修三段数字，如 1.0.0。"));
        }

        int api = 0;
        if (!TryReadStrictInt(root["api"], out api))
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidApiField", diagPackId, "manifest.json", "api", id,
                "缺少或无效的 api 整数字段。", $"请设置 \"api\": {SupportedApiVersion}。"));
        }
        else if (api != SupportedApiVersion)
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UnsupportedApiVersion", diagPackId, "manifest.json", "api", id,
                $"扩展包 API 版本 {api} 与当前游戏支持版本 {SupportedApiVersion} 不兼容。",
                $"请升级或适配该扩展包至 API {SupportedApiVersion}。"));
        }

        var requires = ReadDepMap(root["requires"], required: true, "requires", diagPackId, diags, ref hasErr);
        var optionalRequires = root.ContainsKey("optionalRequires")
            ? ReadDepMap(root["optionalRequires"], required: false, "optionalRequires", diagPackId, diags, ref hasErr)
            : null;

        string[]? conflicts = null;
        if (root.TryGetPropertyValue("conflicts", out var conflictsNode) && conflictsNode != null)
        {
            if (conflictsNode is not JsonArray arr)
            {
                hasErr = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "InvalidConflictsField", diagPackId, "manifest.json", "conflicts", id,
                    "conflicts 必须为字符串数组。", "请使用 [\"other.pack\"] 格式声明冲突包。"));
            }
            else
            {
                var list = new List<string>();
                for (int idx = 0; idx < arr.Count; idx++)
                {
                    if (arr[idx] is JsonValue jv && jv.TryGetValue<string>(out var cid) && PackIdRegex().IsMatch(cid))
                        list.Add(cid);
                    else
                    {
                        hasErr = true;
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "InvalidConflictId", diagPackId, "manifest.json", $"conflicts[{idx}]", id,
                            "conflicts 中包含非法扩展包 ID。", "请填写合法的命名空间包 ID。"));
                    }
                }
                conflicts = list.ToArray();
            }
        }

        string? displayName = ReadOptionalString(root, "name", diagPackId, diags, ref hasErr);
        string? description = ReadOptionalString(root, "description", diagPackId, diags, ref hasErr);

        var contentList = new List<string>();
        if (root["content"] is not JsonArray contentArr || contentArr.Count == 0)
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidContentList", diagPackId, "manifest.json", "content", id,
                "content 必须为至少包含一个 JSON 文件路径的数组。", "请添加例如 [\"routes.json\"]。"));
        }
        else if (contentArr.Count > MaxFilesPerPack)
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "TooManyContentFiles", diagPackId, "manifest.json", "content", id,
                $"content 文件数量 {contentArr.Count} 超过上限 {MaxFilesPerPack}。", "请合并数据表以减少文件数量。"));
        }
        else
        {
            var seenCaseInsensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int idx = 0; idx < contentArr.Count; idx++)
            {
                if (contentArr[idx] is not JsonValue jv || !jv.TryGetValue<string>(out var rel) || string.IsNullOrWhiteSpace(rel))
                {
                    hasErr = true;
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "InvalidContentPath", diagPackId, "manifest.json", $"content[{idx}]", id,
                        "content 条目必须为非空相对路径字符串。", "请使用如 \"routes.json\" 的相对路径。"));
                    continue;
                }

                if (!IsSafeRelativeJsonPath(rel))
                {
                    hasErr = true;
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "UnsafeContentPath", diagPackId, "manifest.json", $"content[{idx}]", rel,
                        $"拒绝不安全的文件路径：{rel}（仅允许包内相对 .json 路径，禁止绝对路径、.. 与反斜杠）。",
                        "请将数据文件放在扩展包目录内并使用正斜杠相对路径。"));
                    continue;
                }

                if (!seenCaseInsensitive.Add(rel))
                {
                    hasErr = true;
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "DuplicateContentPath", diagPackId, "manifest.json", $"content[{idx}]", rel,
                        $"content 中存在重复或仅大小写不同的文件：{rel}。", "请删除重复项并确保文件名大小写唯一。"));
                    continue;
                }

                contentList.Add(rel);
            }
        }

        if (hasErr) return null;

        // Validate base requirement version right away.
        if (requires.TryGetValue(BasePackId, out var baseVer) && baseVer != BasePackVersion)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "BaseVersionMismatch", diagPackId, "manifest.json", "requires.base", BasePackId,
                $"扩展包要求基础剧本版本 {baseVer}，当前基础版本为 {BasePackVersion}。",
                $"请将 requires.base 调整为 \"{BasePackVersion}\" 或使用对应版本游戏。"));
            return null;
        }

        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hasher.AppendData(Encoding.UTF8.GetBytes("manifest.json\0" + manifestRaw + "\0"));

        foreach (string rel in contentList)
        {
            string full = Path.Combine(rootFull, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!ValidateFileSecurity(rootFull, full, diagPackId, rel, diags))
            {
                hasErr = true;
                continue;
            }

            string text = File.ReadAllText(full, Encoding.UTF8);
            files[rel] = text;
            hasher.AppendData(Encoding.UTF8.GetBytes(rel + "\0" + text + "\0"));
        }

        if (hasErr) return null;

        string fingerprint = Convert.ToHexStringLower(hasher.GetHashAndReset());
        var manifest = new PackManifest(
            id, version, api, requires, contentList.ToArray(),
            displayName, description, optionalRequires, conflicts);
        return new PackCandidate(rootFull, playerOrder, manifest, files, fingerprint);
    }

    private static bool ValidateFileSecurity(string packRootCanonical, string targetPath, string packId, string relPath, List<PackDiagnostic> diags)
    {
        if (!File.Exists(targetPath))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "MissingContentFile", packId, relPath, "content", relPath,
                $"找不到声明的文件：{relPath}", "请确认文件存在且与 manifest.json 中的大小写完全一致。"));
            return false;
        }

        string resolvedTarget = ResolveCanonicalPath(targetPath);
        string rootPrefix = packRootCanonical.EndsWith(Path.DirectorySeparatorChar)
            ? packRootCanonical
            : packRootCanonical + Path.DirectorySeparatorChar;
        if (!resolvedTarget.StartsWith(rootPrefix, StringComparison.Ordinal))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "SymlinkEscapeBlocked", packId, relPath, "content", relPath,
                $"安全策略已拦截越界路径或符号链接：{relPath}", "所有内容文件必须位于扩展包目录内部，禁止链接至外部目录。"));
            return false;
        }

        var info = new FileInfo(resolvedTarget);
        if (info.Length > MaxFileBytes)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "FileSizeExceeded", packId, relPath, "content", relPath,
                $"文件 {relPath} 大小 {info.Length} 字节超过上限 {MaxFileBytes} 字节。",
                "请拆分或精简数据文件。"));
            return false;
        }

        return true;
    }

    private static string ResolveCanonicalPath(string path)
    {
        string full = Path.GetFullPath(path);
        try
        {
            FileSystemInfo fsi = Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full);
            var resolved = fsi.ResolveLinkTarget(returnFinalTarget: true);
            if (resolved != null) return Path.GetFullPath(resolved.FullName);
        }
        catch
        {
            // Fall through to full path if target link resolution is unsupported.
        }
        return full;
    }

    private static bool IsSafeRelativeJsonPath(string rel)
    {
        if (Path.IsPathRooted(rel) || rel.StartsWith('/') || rel.StartsWith('\\') || rel.Contains('\\') || rel.Contains(':'))
            return false;
        if (!rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return false;
        var segments = rel.Split('/');
        return segments.All(s => !string.IsNullOrEmpty(s) && s != "." && s != "..");
    }

    private static void ValidateRelations(
        List<PackCandidate> candidates,
        Dictionary<string, PackCandidate> byId,
        List<PackDiagnostic> diags)
    {
        foreach (var pack in candidates)
        {
            var m = pack.Manifest;
            foreach (var (depId, reqVer) in m.Requires)
            {
                if (depId == BasePackId) continue;
                if (depId == m.Id)
                {
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "SelfDependency", m.Id, "manifest.json", $"requires.{depId}", depId,
                        $"扩展包 {m.Id} 不能依赖自身。", "请从 requires 中移除自身 ID。"));
                    continue;
                }
                if (!byId.TryGetValue(depId, out var dep))
                {
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "MissingDependency", m.Id, "manifest.json", $"requires.{depId}", depId,
                        $"扩展包 {m.Id} 缺少必需依赖：{depId}@{reqVer}。",
                        $"请启用扩展包 {depId}（版本 {reqVer}），或关闭 {m.Id}。"));
                    continue;
                }
                if (dep.Manifest.Version != reqVer)
                {
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "DependencyVersionMismatch", m.Id, "manifest.json", $"requires.{depId}", depId,
                        $"扩展包 {m.Id} 需要 {depId}@{reqVer}，但当前启用的是 {dep.Manifest.Version}。",
                        $"请安装 {depId} 版本 {reqVer} 或更新 {m.Id}。"));
                }
            }

            if (m.OptionalRequires != null)
            {
                foreach (var (depId, reqVer) in m.OptionalRequires)
                {
                    if (depId == BasePackId || !byId.TryGetValue(depId, out var dep)) continue;
                    if (dep.Manifest.Version != reqVer)
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "OptionalDependencyVersionMismatch", m.Id, "manifest.json", $"optionalRequires.{depId}", depId,
                            $"扩展包 {m.Id} 与已启用的可选依赖 {depId}@{dep.Manifest.Version} 版本不兼容（要求 {reqVer}）。",
                            $"请将 {depId} 切换至 {reqVer} 或禁用其中一个扩展包。"));
                    }
                }
            }

            if (m.Conflicts != null)
            {
                foreach (string conflictId in m.Conflicts)
                {
                    if (byId.ContainsKey(conflictId))
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "DeclaredPackConflict", m.Id, "manifest.json", "conflicts", conflictId,
                            $"扩展包 {m.Id} 声明与 {conflictId} 互斥，不能同时启用。",
                            $"请在 MOD 管理器中禁用 {m.Id} 或 {conflictId}。"));
                    }
                }
            }
        }
    }

    private static List<PackCandidate> TopologicalSort(
        List<PackCandidate> candidates,
        Dictionary<string, PackCandidate> byId,
        List<PackDiagnostic> diags)
    {
        var indegree = candidates.ToDictionary(c => c.Manifest.Id, _ => 0, StringComparer.Ordinal);
        var dependents = candidates.ToDictionary(c => c.Manifest.Id, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var pack in candidates)
        {
            var depIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string depId in pack.Manifest.Requires.Keys)
                if (depId != BasePackId && byId.ContainsKey(depId)) depIds.Add(depId);
            if (pack.Manifest.OptionalRequires != null)
                foreach (string depId in pack.Manifest.OptionalRequires.Keys)
                    if (depId != BasePackId && byId.ContainsKey(depId)) depIds.Add(depId);

            foreach (string depId in depIds)
            {
                dependents[depId].Add(pack.Manifest.Id);
                indegree[pack.Manifest.Id]++;
            }
        }

        var ready = new List<PackCandidate>(candidates.Where(c => indegree[c.Manifest.Id] == 0));
        var sorted = new List<PackCandidate>(candidates.Count);

        while (ready.Count > 0)
        {
            ready.Sort((a, b) =>
            {
                int cmp = a.PlayerOrder.CompareTo(b.PlayerOrder);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Manifest.Id, b.Manifest.Id);
            });
            var current = ready[0];
            ready.RemoveAt(0);
            sorted.Add(current);

            foreach (string nextId in dependents[current.Manifest.Id])
            {
                indegree[nextId]--;
                if (indegree[nextId] == 0)
                    ready.Add(byId[nextId]);
            }
        }

        if (sorted.Count < candidates.Count)
        {
            var remaining = candidates.Where(c => indegree[c.Manifest.Id] > 0).Select(c => c.Manifest.Id).ToHashSet(StringComparer.Ordinal);
            string chain = FindCycleChain(remaining, byId);
            string first = remaining.Order(StringComparer.Ordinal).First();
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "DependencyCycle", first, "manifest.json", "requires", first,
                $"检测到循环依赖：{chain}。",
                "请拆解依赖环路，确保内容包之间构成有向无环依赖关系。"));
        }

        return sorted;
    }

    private static string FindCycleChain(HashSet<string> nodes, Dictionary<string, PackCandidate> byId)
    {
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 0=unvisited, 1=visiting, 2=done
        var stack = new List<string>();

        string? Dfs(string id)
        {
            state[id] = 1;
            stack.Add(id);
            var m = byId[id].Manifest;
            var edges = m.Requires.Keys
                .Concat(m.OptionalRequires?.Keys ?? Enumerable.Empty<string>())
                .Where(nodes.Contains)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);
            foreach (string next in edges)
            {
                int st = state.GetValueOrDefault(next);
                if (st == 1)
                {
                    int startIdx = stack.IndexOf(next);
                    return string.Join(" -> ", stack.Skip(startIdx).Append(next));
                }
                if (st == 0)
                {
                    string? found = Dfs(next);
                    if (found != null) return found;
                }
            }
            stack.RemoveAt(stack.Count - 1);
            state[id] = 2;
            return null;
        }

        foreach (string id in nodes.Order(StringComparer.Ordinal))
        {
            if (state.GetValueOrDefault(id) == 0)
            {
                string? found = Dfs(id);
                if (found != null) return found;
            }
        }
        return string.Join(" -> ", nodes.Order(StringComparer.Ordinal));
    }

    private static void ApplyPack(
        PackCandidate pack,
        Scenario baseScenario,
        Dictionary<string, Route> routes,
        HashSet<string> disabledRoutes,
        Dictionary<string, string> routeOwners,
        Dictionary<(string TargetId, string Field), (string PackId, string ValueText)> fieldWriters,
        List<ProvenanceEntry> provenance,
        List<PackDiagnostic> diags)
    {
        string packId = pack.Manifest.Id;
        var declaredDeps = new HashSet<string>(pack.Manifest.Requires.Keys, StringComparer.Ordinal);
        if (pack.Manifest.OptionalRequires != null)
            foreach (var k in pack.Manifest.OptionalRequires.Keys) declaredDeps.Add(k);

        foreach (string rel in pack.Manifest.Content)
        {
            JsonArray? ops;
            try
            {
                ops = JsonNode.Parse(pack.FileContents[rel])?.AsArray();
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "ContentParseError", packId, rel, "$", packId,
                    $"内容文件 {rel} 必须为合法 JSON 数组：{ex.Message}",
                    "请检查 JSON 语法并确保根节点为 [...] 数组。"));
                continue;
            }

            if (ops == null)
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "ContentInvalidRoot", packId, rel, "$", packId,
                    $"内容文件 {rel} 根节点必须为 JSON 数组。", "请使用 [...] 数组格式。"));
                continue;
            }

            if (ops.Count > MaxOpsPerFile)
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "TooManyOperations", packId, rel, "$", packId,
                    $"文件 {rel} 条目数 {ops.Count} 超过上限 {MaxOpsPerFile}。", "请拆分内容文件。"));
                continue;
            }

            for (int idx = 0; idx < ops.Count; idx++)
            {
                if (ops[idx] is not JsonObject row)
                {
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "InvalidOperationNode", packId, rel, $"[{idx}]", "",
                        "每条变更必须为 JSON 对象。", "请使用 {\"op\":\"...\",\"type\":\"route\",\"id\":\"...\"} 格式。"));
                    continue;
                }

                string pathPrefix = $"[{idx}]";
                bool rowErr = false;
                string op = ReadRequiredString(row, "op", packId, rel, diags, ref rowErr, pathPrefix);
                string type = ReadRequiredString(row, "type", packId, rel, diags, ref rowErr, pathPrefix);
                string id = ReadRequiredString(row, "id", packId, rel, diags, ref rowErr, pathPrefix);
                if (rowErr) continue;

                if (type != "route")
                {
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "UnsupportedRecordType", packId, rel, $"{pathPrefix}.type", id,
                        $"首版内容编译器仅支持 type=\"route\"，收到 \"{type}\"。",
                        "请将记录类型设为 \"route\"。"));
                    continue;
                }

                switch (op)
                {
                    case "add":
                        ApplyAddRoute(packId, rel, pathPrefix, row, id, baseScenario, routes, disabledRoutes, routeOwners, provenance, diags);
                        break;
                    case "patch":
                        ApplyPatchRoute(packId, declaredDeps, rel, pathPrefix, row, id, routes, disabledRoutes, routeOwners, fieldWriters, provenance, diags);
                        break;
                    case "disable":
                        ApplyDisableRoute(packId, declaredDeps, rel, pathPrefix, row, id, routes, disabledRoutes, routeOwners, provenance, diags);
                        break;
                    default:
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "UnsupportedOperation", packId, rel, $"{pathPrefix}.op", id,
                            $"不支持的操作类型：{op}（允许 add / patch / disable）。",
                            "请使用 add、patch 或 disable。"));
                        break;
                }
            }
        }
    }

    private static void ApplyAddRoute(
        string packId,
        string rel,
        string pathPrefix,
        JsonObject row,
        string id,
        Scenario baseScenario,
        Dictionary<string, Route> routes,
        HashSet<string> disabledRoutes,
        Dictionary<string, string> routeOwners,
        List<ProvenanceEntry> provenance,
        List<PackDiagnostic> diags)
    {
        foreach (var kv in row)
        {
            if (kv.Key is not ("op" or "type" or "id" or "value"))
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "UnknownOperationField", packId, rel, $"{pathPrefix}.{kv.Key}", id,
                    $"add 操作包含未知字段：{kv.Key}。", "仅允许 op/type/id/value。"));
                return;
            }
        }

        string expectedPrefix = packId + ":";
        if (!id.StartsWith(expectedPrefix, StringComparison.Ordinal) || !LocalIdRegex().IsMatch(id[expectedPrefix.Length..]))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidNamespacedId", packId, rel, $"{pathPrefix}.id", id,
                $"add 记录 ID 必须位于本包命名空间下（如 {expectedPrefix}reserve_train），当前为 {id}。",
                $"请改为 {expectedPrefix}<小写字母下划线标识>。"));
            return;
        }

        if (routes.ContainsKey(id) || disabledRoutes.Contains(id))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "DuplicateRouteId", packId, rel, $"{pathPrefix}.id", id,
                $"线路 ID 重复：{id}（禁止无声覆盖已有定义）。",
                "请更换唯一 ID，或使用 patch 操作修改已有线路。"));
            return;
        }

        if (row["value"] is not JsonObject val)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "MissingValueObject", packId, rel, $"{pathPrefix}.value", id,
                "add 操作缺少 value 对象。", "请提供包含 from/to/cargo/capacity/days 的 value 对象。"));
            return;
        }

        bool err = false;
        foreach (var kv in val)
        {
            if (!AllowedAddRouteFields.Contains(kv.Key))
            {
                err = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "UnknownRouteField", packId, rel, $"{pathPrefix}.value.{kv.Key}", id,
                    $"线路定义包含未受支持字段：{kv.Key}。",
                    "仅允许 from/to/cargo/capacity/days/name/oneWay（禁止脚本或自定义执行字段）。"));
            }
        }

        string fromRaw = ReadRequiredString(val, "from", packId, rel, diags, ref err, $"{pathPrefix}.value");
        string toRaw = ReadRequiredString(val, "to", packId, rel, diags, ref err, $"{pathPrefix}.value");
        string cargoRaw = ReadRequiredString(val, "cargo", packId, rel, diags, ref err, $"{pathPrefix}.value");

        if (!TryReadStrictInt(val["capacity"], out int capacity) || capacity is < 1 or > 100000)
        {
            err = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidCapacity", packId, rel, $"{pathPrefix}.value.capacity", id,
                "线路日载量 capacity 必须为 1 至 100,000 之间的整数。", "请填写合理的正整数日载量。"));
        }

        if (!TryReadStrictInt(val["days"], out int days) || days is < 1 or > 365)
        {
            err = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidDays", packId, rel, $"{pathPrefix}.value.days", id,
                "线路在途日数 days 必须为 1 至 365 之间的整数。", "请填写合理的正整数运输天数。"));
        }

        string? customName = ReadOptionalString(val, "name", packId, diags, ref err, rel, $"{pathPrefix}.value");
        if (customName != null && (customName.Length == 0 || customName.Length > 40))
        {
            err = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidRouteName", packId, rel, $"{pathPrefix}.value.name", id,
                "线路显示名长度须在 1 至 40 字符之间。", "请缩短或修正 name 字段。"));
        }

        bool oneWay = true;
        if (val.TryGetPropertyValue("oneWay", out var owNode) && owNode != null)
        {
            if (owNode is JsonValue jv && jv.TryGetValue<bool>(out var ow))
                oneWay = ow;
            else
            {
                err = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "InvalidOneWay", packId, rel, $"{pathPrefix}.value.oneWay", id,
                    "oneWay 必须为布尔值。", "请设置为 true 或 false。"));
            }
        }

        if (!BaseSiteMap.TryGetValue(fromRaw, out var fromSite))
        {
            err = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UnknownSiteReference", packId, rel, $"{pathPrefix}.value.from", id,
                $"未知的起点引用：{fromRaw}。", "请使用 base:shanghai / base:farm / base:factory。"));
        }
        if (!BaseSiteMap.TryGetValue(toRaw, out var toSite))
        {
            err = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UnknownSiteReference", packId, rel, $"{pathPrefix}.value.to", id,
                $"未知的终点引用：{toRaw}。", "请使用 base:shanghai / base:farm / base:factory。"));
        }
        if (!BaseCargoMap.TryGetValue(cargoRaw, out var cargo))
        {
            err = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UnknownCargoReference", packId, rel, $"{pathPrefix}.value.cargo", id,
                $"未知的货种引用：{cargoRaw}。", "请使用 base:fuel / base:grain / base:goods。"));
        }

        if (err) return;

        if (fromSite == "O" || toSite == "O" || fromSite == toSite)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidRouteEndpoints", packId, rel, $"{pathPrefix}.value", id,
                $"扩展线路端点无效：{fromRaw} → {toRaw}（须连接两个不同国内节点）。",
                "请连接上海港、内陆农区与华中工厂中的两个不同节点。"));
            return;
        }

        string displayName = string.IsNullOrWhiteSpace(customName)
            ? $"{baseScenario.Site(fromSite!).Name}—{baseScenario.Site(toSite!).Name}备用线"
            : customName;

        var route = new Route(id, fromSite!, toSite!, displayName, days, capacity, Sea: false,
            CargoFilter: cargo, OneWay: oneWay, Relief: true, SourcePack: packId);
        routes[id] = route;
        routeOwners[id] = packId;
        provenance.Add(new ProvenanceEntry(
            id, "*", packId, rel, "add",
            $"新增 {displayName}（{fromSite}→{toSite}，限运 {cargo}，日载 {capacity}，{days} 天）"));
    }

    private static void ApplyPatchRoute(
        string packId,
        HashSet<string> declaredDeps,
        string rel,
        string pathPrefix,
        JsonObject row,
        string rawId,
        Dictionary<string, Route> routes,
        HashSet<string> disabledRoutes,
        Dictionary<string, string> routeOwners,
        Dictionary<(string TargetId, string Field), (string PackId, string ValueText)> fieldWriters,
        List<ProvenanceEntry> provenance,
        List<PackDiagnostic> diags)
    {
        foreach (var kv in row)
        {
            if (kv.Key is not ("op" or "type" or "id" or "changes" or "value" or "expectedOld"))
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "UnknownOperationField", packId, rel, $"{pathPrefix}.{kv.Key}", rawId,
                    $"patch 操作包含未知字段：{kv.Key}。", "仅允许 op/type/id/changes(或value)/expectedOld。"));
                return;
            }
        }

        string targetId = NormalizeRouteId(rawId);
        if (disabledRoutes.Contains(targetId))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "PatchDisabledTarget", packId, rel, $"{pathPrefix}.id", rawId,
                $"目标线路 {rawId} 已被其他扩展包停用，无法补丁修改。",
                "请调整扩展包组合或移除对该线路的停用操作。"));
            return;
        }

        if (!routes.TryGetValue(targetId, out var current))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UnknownPatchTarget", packId, rel, $"{pathPrefix}.id", rawId,
                $"找不到待修改的线路：{rawId}。",
                "基础线路请使用 base:SA / base:AF / base:FS / base:OS；修改其他包新增线路须在 requires 中声明依赖。"));
            return;
        }

        string owner = routeOwners[targetId];
        if (owner != BasePackId && owner != packId && !declaredDeps.Contains(owner))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UndeclaredTargetDependency", packId, rel, $"{pathPrefix}.id", rawId,
                $"扩展包 {packId} 试图修改由 {owner} 定义的线路 {targetId}，但未在 requires 中声明对 {owner} 的依赖。",
                $"请在 manifest.json 的 requires 中加入 \"{owner}\"。"));
            return;
        }

        var changesNode = row["changes"] ?? row["value"];
        if (changesNode is not JsonObject changes || changes.Count == 0)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "EmptyPatchChanges", packId, rel, $"{pathPrefix}.changes", rawId,
                "patch 操作必须提供非空的 changes（或 value）对象。", "请列出要修改的字段（name / capacity / days）。"));
            return;
        }

        JsonObject? expectedOld = null;
        if (row.TryGetPropertyValue("expectedOld", out var expNode) && expNode != null)
        {
            if (expNode is not JsonObject expObj)
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "InvalidExpectedOld", packId, rel, $"{pathPrefix}.expectedOld", rawId,
                    "expectedOld 必须为 JSON 对象。", "请按字段名给出预期旧值。"));
                return;
            }
            expectedOld = expObj;
        }

        Route updated = current;
        foreach (var kv in changes)
        {
            string field = kv.Key;
            if (!AllowedPatchRouteFields.Contains(field))
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "UnpatchableField", packId, rel, $"{pathPrefix}.changes.{field}", rawId,
                    $"字段 {field} 不允许通过 patch 修改。", "线路 patch 仅开放 name / capacity / days 三个字段。"));
                return;
            }

            string currentValText = field switch
            {
                "name" => updated.Name,
                "capacity" => updated.Capacity.ToString(),
                "days" => updated.Days.ToString(),
                _ => ""
            };

            // Verify expectedOld when provided.
            bool matchedExpectedOld = false;
            if (expectedOld != null && expectedOld.TryGetPropertyValue(field, out var expFieldNode))
            {
                string? expText = expFieldNode?.ToString();
                if (!string.Equals(expText, currentValText, StringComparison.Ordinal))
                {
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "ExpectedOldMismatch", packId, rel, $"{pathPrefix}.expectedOld.{field}", rawId,
                        $"线路 {rawId} 字段 {field} 预期旧值为 {expText}，但实际当前值为 {currentValText}。",
                        "上游包可能已改变该字段，请更新补丁的 expectedOld 或调整加载组合。"));
                    return;
                }
                matchedExpectedOld = true;
            }

            // Hard conflict check: two packs modifying the same (targetId, field) without explicit dependency + expectedOld.
            if (fieldWriters.TryGetValue((targetId, field), out var prior) && prior.PackId != packId)
            {
                bool explicitCompatPatch = declaredDeps.Contains(prior.PackId) && matchedExpectedOld;
                if (!explicitCompatPatch)
                {
                    string newText = kv.Value?.ToString() ?? "null";
                    diags.Add(new PackDiagnostic(
                        DiagnosticSeverity.Error, "FieldConflict", packId, rel, $"{pathPrefix}.changes.{field}", rawId,
                        $"字段冲突：线路 {rawId} 的 {field} 同时被 {prior.PackId}（改为 {prior.ValueText}）与 {packId}（改为 {newText}）修改，禁止隐式后写覆盖。",
                        $"请禁用 {prior.PackId} 或 {packId} 之一，或由兼容补丁在 requires 中声明依赖并填写 expectedOld。"));
                    return;
                }
            }

            string appliedText;
            switch (field)
            {
                case "name":
                    if (kv.Value is not JsonValue nv || !nv.TryGetValue<string>(out var newName) || string.IsNullOrWhiteSpace(newName) || newName.Length > 40)
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "InvalidRouteName", packId, rel, $"{pathPrefix}.changes.name", rawId,
                            "patch 的 name 必须为 1 至 40 字符的非空字符串。", "请修正 name 字段。"));
                        return;
                    }
                    updated = updated with { Name = newName };
                    appliedText = newName;
                    break;
                case "capacity":
                    if (!TryReadStrictInt(kv.Value, out int newCap) || newCap is < 1 or > 100000)
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "InvalidCapacity", packId, rel, $"{pathPrefix}.changes.capacity", rawId,
                            "patch 的 capacity 必须为 1 至 100,000 之间的整数。", "请填写合法正整数。"));
                        return;
                    }
                    updated = updated with { Capacity = newCap };
                    appliedText = newCap.ToString();
                    break;
                case "days":
                    if (!TryReadStrictInt(kv.Value, out int newDays))
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "InvalidDays", packId, rel, $"{pathPrefix}.changes.days", rawId,
                            "patch 的 days 必须为整数。", "请填写合法整数。"));
                        return;
                    }
                    if (updated.Sea && newDays != 0)
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "SeaRouteDaysFixed", packId, rel, $"{pathPrefix}.changes.days", rawId,
                            "海外航线 OS 的到港日由合同决定，days 必须保持为 0。", "请移除对海运线 days 的修改。"));
                        return;
                    }
                    if (!updated.Sea && newDays is < 1 or > 365)
                    {
                        diags.Add(new PackDiagnostic(
                            DiagnosticSeverity.Error, "InvalidDays", packId, rel, $"{pathPrefix}.changes.days", rawId,
                            "国内线路 days 必须为 1 至 365 之间的整数。", "请填写合法天数。"));
                        return;
                    }
                    updated = updated with { Days = newDays };
                    appliedText = newDays.ToString();
                    break;
                default:
                    return;
            }

            fieldWriters[(targetId, field)] = (packId, appliedText);
            provenance.Add(new ProvenanceEntry(
                targetId, field, packId, rel, "patch",
                $"{field}: {currentValText} → {appliedText}"));
        }

        routes[targetId] = updated;
    }

    private static void ApplyDisableRoute(
        string packId,
        HashSet<string> declaredDeps,
        string rel,
        string pathPrefix,
        JsonObject row,
        string rawId,
        Dictionary<string, Route> routes,
        HashSet<string> disabledRoutes,
        Dictionary<string, string> routeOwners,
        List<ProvenanceEntry> provenance,
        List<PackDiagnostic> diags)
    {
        foreach (var kv in row)
        {
            if (kv.Key is not ("op" or "type" or "id" or "reason"))
            {
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "UnknownOperationField", packId, rel, $"{pathPrefix}.{kv.Key}", rawId,
                    $"disable 操作包含未知字段：{kv.Key}。", "仅允许 op/type/id/reason。"));
                return;
            }
        }

        string targetId = NormalizeRouteId(rawId);
        if (!routes.TryGetValue(targetId, out var target))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UnknownDisableTarget", packId, rel, $"{pathPrefix}.id", rawId,
                $"无法停用不存在的线路：{rawId}。", "请检查目标线路 ID 是否正确。"));
            return;
        }

        if (!target.Relief || routeOwners[targetId] == BasePackId)
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "CoreReferenceBlocked", packId, rel, $"{pathPrefix}.id", rawId,
                $"禁止停用基础线路 {rawId}（{target.Name}）：该线路仍被首季剧本每日配给、合同卸货与主干线运单规则引用。",
                "如需调整基础线路能力，请改用 patch 修改 capacity 或 days，而非 disable。"));
            return;
        }

        string owner = routeOwners[targetId];
        if (owner != packId && !declaredDeps.Contains(owner))
        {
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "UndeclaredTargetDependency", packId, rel, $"{pathPrefix}.id", rawId,
                $"扩展包 {packId} 试图停用由 {owner} 定义的线路 {targetId}，但未在 requires 中声明依赖。",
                $"请在 manifest.json 的 requires 中声明 \"{owner}\"。"));
            return;
        }

        routes.Remove(targetId);
        disabledRoutes.Add(targetId);
        provenance.Add(new ProvenanceEntry(
            targetId, "*", packId, rel, "disable",
            $"停用线路 {target.Name}（原属 {owner}）"));
    }

    private static string ReadRequiredString(
        JsonObject obj, string key, string packId, string file,
        List<PackDiagnostic> diags, ref bool hasErr, string prefix = "")
    {
        string path = string.IsNullOrEmpty(prefix) ? key : $"{prefix}.{key}";
        if (obj[key] is JsonValue jv && jv.TryGetValue<string>(out var val) && !string.IsNullOrWhiteSpace(val))
            return val;
        hasErr = true;
        diags.Add(new PackDiagnostic(
            DiagnosticSeverity.Error, "MissingRequiredField", packId, file, path, "",
            $"缺少必填字符串字段：{path}。", $"请在 {file} 中补充非空字符串字段 {key}。"));
        return "";
    }

    private static string? ReadOptionalString(
        JsonObject obj, string key, string packId,
        List<PackDiagnostic> diags, ref bool hasErr, string file = "manifest.json", string prefix = "")
    {
        if (!obj.TryGetPropertyValue(key, out var node) || node == null) return null;
        string path = string.IsNullOrEmpty(prefix) ? key : $"{prefix}.{key}";
        if (node is JsonValue jv && jv.TryGetValue<string>(out var val))
            return val;
        hasErr = true;
        diags.Add(new PackDiagnostic(
            DiagnosticSeverity.Error, "InvalidStringField", packId, file, path, "",
            $"字段 {path} 必须为字符串。", $"请将 {key} 修正为字符串或移除该字段。"));
        return null;
    }

    private static Dictionary<string, string> ReadDepMap(
        JsonNode? node, bool required, string fieldName, string packId,
        List<PackDiagnostic> diags, ref bool hasErr)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (node == null)
        {
            if (required)
            {
                hasErr = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "MissingRequiredField", packId, "manifest.json", fieldName, packId,
                    $"缺少必填对象字段：{fieldName}。", "请声明例如 \"requires\": {\"base\": \"1.0.0\"}。"));
            }
            return map;
        }
        if (node is not JsonObject obj)
        {
            hasErr = true;
            diags.Add(new PackDiagnostic(
                DiagnosticSeverity.Error, "InvalidDepMap", packId, "manifest.json", fieldName, packId,
                $"字段 {fieldName} 必须为键值对象。", "请使用 {\"base\": \"1.0.0\"} 格式。"));
            return map;
        }

        foreach (var kv in obj)
        {
            bool validKey = kv.Key == BasePackId || PackIdRegex().IsMatch(kv.Key);
            if (!validKey)
            {
                hasErr = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "InvalidDepKey", packId, "manifest.json", $"{fieldName}.{kv.Key}", kv.Key,
                    $"依赖包 ID 格式不合法：{kv.Key}。", "请使用 base 或合法命名空间包 ID。"));
                continue;
            }
            if (kv.Value is not JsonValue jv || !jv.TryGetValue<string>(out var ver) || !SemVerRegex().IsMatch(ver))
            {
                hasErr = true;
                diags.Add(new PackDiagnostic(
                    DiagnosticSeverity.Error, "InvalidDepVersion", packId, "manifest.json", $"{fieldName}.{kv.Key}", kv.Key,
                    $"依赖 {kv.Key} 的版本格式无效（要求精确 SemVer，如 1.0.0）。", "请填写三段版本号。"));
                continue;
            }
            map[kv.Key] = ver;
        }
        return map;
    }

    private static bool TryReadStrictInt(JsonNode? node, out int value)
    {
        value = 0;
        if (node is not JsonValue jv) return false;
        if (jv.TryGetValue<int>(out int iv))
        {
            value = iv;
            return true;
        }
        return false;
    }
}
