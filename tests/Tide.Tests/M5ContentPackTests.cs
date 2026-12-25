using System.Text;
using Tide.Sim;

namespace Tide.Tests;

public sealed class M5ContentPackTests
{
    private static readonly Scenario BaseScenario = Scenario.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName)));

    private static string ReliefModDir =>
        Path.Combine(AppContext.BaseDirectory, "content", "mods", "relief");

    private static string CreateTempPack(string root, string folder, string manifestJson, params (string FileName, string Content)[] files)
    {
        string dir = Path.Combine(root, folder);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "manifest.json"), manifestJson, Encoding.UTF8);
        foreach (var (name, content) in files)
        {
            string full = Path.Combine(dir, name);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content, Encoding.UTF8);
        }
        return dir;
    }

    [Fact]
    public void ReliefMod_DisabledByDefault_PreservesAllSixBaseGoldenRoutesBitIdentically()
    {
        var compiled = PackCompiler.Compile(BaseScenario, [ReliefModDir]);
        Assert.True(compiled.Success);
        Assert.True(compiled.Scenario.HasReliefRoutes);
        Assert.Single(compiled.LoadedPacks);
        Assert.Equal("example.relief", compiled.LoadedPacks[0].Id);

        foreach (var plan in BaseScenario.Plans)
        {
            var baseGame = new Campaign(BaseScenario, plan);
            var modGame = new Campaign(compiled.Scenario, plan);
            for (int d = 1; d <= 90; d++)
            {
                var rBase = baseGame.Step();
                var rMod = modGame.Step();
                Assert.Equal(rBase.At("S").Fuel, rMod.At("S").Fuel);
                Assert.Equal(rBase.At("A").Fuel, rMod.At("A").Fuel);
                Assert.Equal(rBase.TotalFuelGap, rMod.TotalFuelGap);
                Assert.Equal(rBase.Planted, rMod.Planted);
                Assert.Equal(rBase.Satisfaction, rMod.Satisfaction);
            }
            Assert.Equal(baseGame.Won, modGame.Won);
        }
    }

    [Fact]
    public void ReliefMod_AllowReliefOnGrainFirst_MatchesSeventhGoldenLedger()
    {
        var compiled = PackCompiler.Compile(BaseScenario, [ReliefModDir]);
        Assert.True(compiled.Success);

        var plan = compiled.Scenario.Select("grain-first") with { AllowRelief = true };
        var game = new Campaign(compiled.Scenario, plan);
        var reports = new List<DayReport>();
        for (int d = 1; d <= 90; d++) reports.Add(game.Step());

        Assert.Equal([6000, 6000, 5400, 1000], new[]
        {
            reports[30].At("S").Fuel,
            reports[59].At("S").Fuel,
            reports[60].At("S").Fuel,
            reports[89].At("S").Fuel
        });
        Assert.Equal(0, reports[^1].TotalFuelGap);
        Assert.Equal(2000, reports[^1].Planted);
        Assert.True(game.Won);

        // Verify forecast workbench sees the exact same improvement when toggling AllowRelief on Day 60.
        var sess = new CampaignSession(compiled.Scenario, compiled.Scenario.Select("grain-first"), packOrder: compiled.PackOrder);
        sess.StepTo(60);
        var cmp = ForecastEngine.Compare(sess, new ForecastRequest(
            1, 30,
            [CommandEnvelope.Sowing(new(1, "test", 1), null, false, 1000, allowRelief: true)],
            "启用备用线分流"));
        Assert.Equal(50, cmp.Baseline.SowingPercent);
        Assert.Equal(100, cmp.Draft.SowingPercent);
        Assert.Equal(61, cmp.FirstDifference?.Day);
    }

    [Fact]
    public void Compiler_TopologicalSort_ResolvesDependenciesDeterministically()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"tide_m5_topo_{Guid.NewGuid():N}");
        try
        {
            string packA = CreateTempPack(tmp, "a",
                """{"id":"test.base_line","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", """[{"op":"add","type":"route","id":"test.base_line:branch_oil","value":{"from":"base:shanghai","to":"base:farm","cargo":"base:fuel","capacity":400,"days":2}}]"""));
            string packB = CreateTempPack(tmp, "b",
                """{"id":"test.rename_line","version":"1.0.0","api":1,"requires":{"base":"1.0.0","test.base_line":"1.0.0"},"content":["p.json"]}""",
                ("p.json", """[{"op":"patch","type":"route","id":"test.base_line:branch_oil","changes":{"name":"沪皖备用油线"}}]"""));

            // Pass dependent B BEFORE provider A; topological sort must still load A then B.
            var compiled = PackCompiler.Compile(BaseScenario, [packB, packA]);
            Assert.True(compiled.Success);
            Assert.Equal(["test.base_line", "test.rename_line"], compiled.LoadedPacks.Select(p => p.Id).ToArray());
            var route = compiled.Scenario.RouteById("test.base_line:branch_oil");
            Assert.Equal("沪皖备用油线", route.Name);

            var trace = compiled.TraceTarget("test.base_line:branch_oil");
            Assert.Equal(2, trace.Length);
            Assert.Equal("add", trace[0].Operation);
            Assert.Equal("patch", trace[1].Operation);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void Compiler_DetectsMissingDependency_VersionMismatch_ApiMismatch_AndDeclaredConflict()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"tide_m5_rel_{Guid.NewGuid():N}");
        try
        {
            string badApi = CreateTempPack(tmp, "bad_api",
                """{"id":"test.bad_api","version":"1.0.0","api":2,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", "[]"));
            var resApi = PackCompiler.Compile(BaseScenario, [badApi]);
            Assert.False(resApi.Success);
            Assert.Contains(resApi.Diagnostics, d => d.Code == "UnsupportedApiVersion");

            string missingDep = CreateTempPack(tmp, "miss",
                """{"id":"test.needs_other","version":"1.0.0","api":1,"requires":{"base":"1.0.0","test.ghost":"1.0.0"},"content":["r.json"]}""",
                ("r.json", "[]"));
            var resMiss = PackCompiler.Compile(BaseScenario, [missingDep]);
            Assert.False(resMiss.Success);
            Assert.Contains(resMiss.Diagnostics, d => d.Code == "MissingDependency");

            string providerV2 = CreateTempPack(tmp, "prov2",
                """{"id":"test.ghost","version":"2.0.0","api":1,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", "[]"));
            var resVer = PackCompiler.Compile(BaseScenario, [missingDep, providerV2]);
            Assert.False(resVer.Success);
            Assert.Contains(resVer.Diagnostics, d => d.Code == "DependencyVersionMismatch");

            string conflictA = CreateTempPack(tmp, "ca",
                """{"id":"test.conf_a","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"conflicts":["test.conf_b"],"content":["r.json"]}""",
                ("r.json", "[]"));
            string conflictB = CreateTempPack(tmp, "cb",
                """{"id":"test.conf_b","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", "[]"));
            var resConf = PackCompiler.Compile(BaseScenario, [conflictA, conflictB]);
            Assert.False(resConf.Success);
            Assert.Contains(resConf.Diagnostics, d => d.Code == "DeclaredPackConflict");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void Compiler_DetectsDependencyCycle_WithFullChain()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"tide_m5_cycle_{Guid.NewGuid():N}");
        try
        {
            string a = CreateTempPack(tmp, "a",
                """{"id":"test.alpha","version":"1.0.0","api":1,"requires":{"base":"1.0.0","test.beta":"1.0.0"},"content":["r.json"]}""",
                ("r.json", "[]"));
            string b = CreateTempPack(tmp, "b",
                """{"id":"test.beta","version":"1.0.0","api":1,"requires":{"base":"1.0.0","test.alpha":"1.0.0"},"content":["r.json"]}""",
                ("r.json", "[]"));

            var res = PackCompiler.Compile(BaseScenario, [a, b]);
            Assert.False(res.Success);
            var cyc = Assert.Single(res.Diagnostics, d => d.Code == "DependencyCycle");
            Assert.Contains("test.alpha", cyc.Message);
            Assert.Contains("test.beta", cyc.Message);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void Compiler_DisjointFieldPatches_MergeCleanly_WhileSameFieldConflict_IsBlocked()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"tide_m5_patch_{Guid.NewGuid():N}");
        try
        {
            string capPack = CreateTempPack(tmp, "cap",
                """{"id":"test.cap_boost","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["p.json"]}""",
                ("p.json", """[{"op":"patch","type":"route","id":"base:SA","changes":{"capacity":1200}}]"""));
            string daysPack = CreateTempPack(tmp, "days",
                """{"id":"test.fast_rail","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["p.json"]}""",
                ("p.json", """[{"op":"patch","type":"route","id":"base:SA","changes":{"days":1}}]"""));

            // Disjoint fields (capacity vs days) on SA merge cleanly!
            var merged = PackCompiler.Compile(BaseScenario, [capPack, daysPack]);
            Assert.True(merged.Success);
            var sa = merged.Scenario.RouteById("SA");
            Assert.Equal(1200, sa.Capacity);
            Assert.Equal(1, sa.Days);

            // Same-field patch from an unrelated pack must fail with FieldConflict (no silent last-write-wins).
            string conflictingCap = CreateTempPack(tmp, "cap2",
                """{"id":"test.cap_nerf","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["p.json"]}""",
                ("p.json", """[{"op":"patch","type":"route","id":"base:SA","changes":{"capacity":800}}]"""));
            var conflictRes = PackCompiler.Compile(BaseScenario, [capPack, conflictingCap]);
            Assert.False(conflictRes.Success);
            var diag = Assert.Single(conflictRes.Diagnostics, d => d.Code == "FieldConflict");
            Assert.Contains("test.cap_boost", diag.Message);
            Assert.Contains("test.cap_nerf", diag.Message);

            // Explicit compatibility patch declaring requires + expectedOld succeeds!
            string compatPatch = CreateTempPack(tmp, "compat",
                """{"id":"test.cap_compat","version":"1.0.0","api":1,"requires":{"base":"1.0.0","test.cap_boost":"1.0.0"},"content":["p.json"]}""",
                ("p.json", """[{"op":"patch","type":"route","id":"base:SA","expectedOld":{"capacity":1200},"changes":{"capacity":1150}}]"""));
            var compatRes = PackCompiler.Compile(BaseScenario, [capPack, compatPatch]);
            Assert.True(compatRes.Success);
            Assert.Equal(1150, compatRes.Scenario.RouteById("SA").Capacity);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void Compiler_SecurityAndIntegrity_RejectsTraversal_UnknownFields_Duplicates_AndCoreDisable()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"tide_m5_sec_{Guid.NewGuid():N}");
        try
        {
            string traversal = CreateTempPack(tmp, "trav",
                """{"id":"test.traversal","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["../escape.json"]}""");
            Assert.Contains(PackCompiler.Compile(BaseScenario, [traversal]).Diagnostics, d => d.Code == "UnsafeContentPath");

            string scriptField = CreateTempPack(tmp, "script",
                """{"id":"test.script_field","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", """[{"op":"add","type":"route","id":"test.script_field:x","value":{"from":"base:shanghai","to":"base:farm","cargo":"base:fuel","capacity":500,"days":2,"script":"evil()"}}]"""));
            Assert.Contains(PackCompiler.Compile(BaseScenario, [scriptField]).Diagnostics, d => d.Code == "UnknownRouteField");

            string dupId = CreateTempPack(tmp, "dup",
                """{"id":"test.dup_id","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", """[{"op":"add","type":"route","id":"test.dup_id:line","value":{"from":"base:shanghai","to":"base:farm","cargo":"base:fuel","capacity":500,"days":2}},{"op":"add","type":"route","id":"test.dup_id:line","value":{"from":"base:shanghai","to":"base:farm","cargo":"base:fuel","capacity":300,"days":2}}]"""));
            Assert.Contains(PackCompiler.Compile(BaseScenario, [dupId]).Diagnostics, d => d.Code == "DuplicateRouteId");

            string coreDisable = CreateTempPack(tmp, "disable_core",
                """{"id":"test.disable_core","version":"1.0.0","api":1,"requires":{"base":"1.0.0"},"content":["r.json"]}""",
                ("r.json", """[{"op":"disable","type":"route","id":"base:SA"}]"""));
            Assert.Contains(PackCompiler.Compile(BaseScenario, [coreDisable]).Diagnostics, d => d.Code == "CoreReferenceBlocked");
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void SaveStore_ContentLock_ProtectsModSaves_AndAllowsReloadWithMatchingPack()
    {
        var compiled = PackCompiler.Compile(BaseScenario, [ReliefModDir]);
        Assert.True(compiled.Success);

        string savePath = Path.Combine(Path.GetTempPath(), $"tide_m5_save_{Guid.NewGuid():N}{SaveStore.Extension}");
        try
        {
            var plan = compiled.Scenario.Select("grain-first") with { AllowRelief = true };
            var session = new CampaignSession(compiled.Scenario, plan, packOrder: compiled.PackOrder);
            session.StepTo(60);

            SaveStore.Save(savePath, session, "备用线测试档");

            // Loading with base-only scenario must be rejected with clear locked pack order message.
            var baseCheck = SaveStore.Preflight(savePath, BaseScenario);
            Assert.Equal(PreflightStatus.IncompatibleContent, baseCheck.Status);
            Assert.Contains("example.relief@1.0.0", baseCheck.Message);

            // Loading with the matching compiled MOD catalog succeeds and reaches 2,000 planted!
            var modCheck = SaveStore.Preflight(savePath, compiled);
            Assert.Equal(PreflightStatus.Valid, modCheck.Status);

            var loaded = SaveStore.Load(savePath, compiled);
            var end = loaded.Session.StepTo(90)!;
            Assert.Equal(2000, end.Planted);
            Assert.Equal(0, end.TotalFuelGap);
            Assert.True(loaded.Session.World.Won);
        }
        finally
        {
            if (File.Exists(savePath)) File.Delete(savePath);
            if (File.Exists(savePath + ".bak")) File.Delete(savePath + ".bak");
        }
    }
}
