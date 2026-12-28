using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tide.Sim;

Console.OutputEncoding = Encoding.UTF8;
try
{
    bool packCheckMode = args.Length > 0 && string.Equals(args[0], "packcheck", StringComparison.OrdinalIgnoreCase);
    bool benchMode = args.Length > 0 && string.Equals(args[0], "bench", StringComparison.OrdinalIgnoreCase);
    bool balanceMode = args.Length > 0 && string.Equals(args[0], "balance", StringComparison.OrdinalIgnoreCase);
    var civilCommand = CivilAuditCommand.Find(args.FirstOrDefault());
    int startIdx = civilCommand != null || packCheckMode || benchMode || balanceMode ? 1 : 0;

    string path = Path.Combine(AppContext.BaseDirectory, "content", "base", Scenario.FileName);
    string theaterPath = Path.Combine(AppContext.BaseDirectory, "content", "scenarios", TheaterTopology.FileName);
    string? planId = null, output = null, ordersPath = null, savePath = null, loadPath = null, comparePath = null, traceTarget = null;
    string benchCase = "ALL";
    int? days = null, forecastDays = null;
    int benchSeed = 1936, benchRuns = 5;
    double benchScale = 1.0;
    bool allowRelief = false, jsonOutput = false;
    var modDirs = new List<string>();

    for (int i = startIdx; i < args.Length; i++)
    {
        string Value() => ++i < args.Length ? args[i] : throw new ArgumentException("缺少参数值");
        switch (args[i])
        {
            case "--plan": planId = Value(); break;
            case "--days": days = int.Parse(Value()); break;
            case "--content": path = Value(); break;
            case "--out": output = Value(); break;
            case "--orders": ordersPath = Value(); break;
            case "--save": savePath = Value(); break;
            case "--load": loadPath = Value(); break;
            case "--compare": comparePath = Value(); break;
            case "--forecast": forecastDays = int.Parse(Value()); break;
            case "--case": benchCase = Value().ToUpperInvariant(); break;
            case "--seed": benchSeed = int.Parse(Value()); break;
            case "--runs": benchRuns = int.Parse(Value()); break;
            case "--scale": benchScale = double.Parse(Value(), System.Globalization.CultureInfo.InvariantCulture); break;
            case "--mods":
                foreach (var entry in Value().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    modDirs.Add(entry);
                break;
            case "--allow-relief": allowRelief = true; break;
            case "--trace": traceTarget = Value(); break;
            case "--json": jsonOutput = true; break;
            case "--help":
                Console.WriteLine("Tide.Headless [--content FILE] [--mods DIR1,DIR2] [--allow-relief] [--plan ID] [--days N] [--out DIR] [--orders FILE] [--load SAVE] [--save SAVE] [--compare JSONL] [--forecast DAYS]");
                Console.WriteLine("Tide.Headless packcheck [--content FILE] --mods DIR1,DIR2 [--trace TARGET_ID] [--json]");
                Console.WriteLine("Tide.Headless bench [--case P0|W1|W2|W3|ALL] [--seed 1936] [--runs 5] [--scale 1.0] [--out FILE]");
                Console.WriteLine("Tide.Headless balance [--out FILE]");
                CivilAuditCommand.PrintHelp();
                return 0;
            default: throw new ArgumentException($"未知参数 {args[i]}");
        }
    }

    var baseScenario = Scenario.Load(File.ReadAllText(path));

    if (benchMode)
    {
        var map = TheaterTopology.Load(File.ReadAllText(theaterPath));
        string md;
        bool passed;
        switch (benchCase)
        {
            case "P0":
                var p0 = BenchmarkEngine.RunP0(baseScenario, benchRuns);
                passed = p0.PassedDayBudget && p0.PassedForecastBudget;
                md = $"P0 Day p95={p0.DayStep.P95Ms:F3}ms (budget {BenchmarkEngine.P0DayBudgetP95Ms}ms) | Forecast p95={p0.Forecast90Day.P95Ms:F2}ms | {(passed ? "PASS" : "FAIL")}";
                break;
            case "W1":
                var w1 = BenchmarkEngine.RunW1(benchSeed, 30, benchScale);
                passed = w1.Passed;
                md = $"W1 p50={w1.DayStats.P50Ms:F2}ms p95={w1.DayStats.P95Ms:F2}ms max={w1.DayStats.MaxMs:F2}ms ({w1.DayStats.DaysPerSec:F1} d/s) heap={w1.ManagedHeapMiB:F1}MiB | {(passed ? "PASS" : "FAIL")}";
                break;
            case "W2":
                var w2 = BenchmarkEngine.RunW2(benchSeed, 20, benchScale);
                passed = w2.Passed;
                md = $"W2 p50={w2.DayStats.P50Ms:F2}ms p95={w2.DayStats.P95Ms:F2}ms max={w2.DayStats.MaxMs:F2}ms rerouted={w2.ReroutedBatchesPerDay}/d heap={w2.ManagedHeapMiB:F1}MiB | {(passed ? "PASS" : "FAIL")}";
                break;
            case "W3":
                var w3 = BenchmarkEngine.RunW3(baseScenario, map, 5);
                passed = w3.Passed;
                md = $"W3 {w3.TotalDays}d ({w3.StartDate:yyyy}-{w3.EndDate:yyyy}) p95={w3.DayStats.P95Ms:F4}ms crises={w3.CrisesResolved} dups={w3.DuplicateEvents} saveGrowth={w3.AnnualSaveGrowthKiB:F2}KiB/yr | {(passed ? "PASS" : "FAIL")}";
                break;
            default:
                var report = BenchmarkEngine.RunAll(baseScenario, map, benchSeed, benchRuns, benchScale);
                passed = report.AllPassed;
                md = BenchmarkEngine.FormatMarkdown(report);
                break;
        }
        Console.WriteLine(md);
        if (output != null)
        {
            var dir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(output, md, Encoding.UTF8);
        }
        return passed ? 0 : 2;
    }

    if (civilCommand != null)
        return civilCommand.Run(new CivilAuditArgs(baseScenario, theaterPath, planId ?? "port-escort", days, output));

    if (balanceMode)
    {
        var map = TheaterTopology.Load(File.ReadAllText(theaterPath));
        var report = BalanceAuditor.RunAudit(baseScenario, map);
        string md = BalanceAuditor.FormatMarkdown(report);
        Console.WriteLine(md);
        if (output != null)
        {
            var dir = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(output, md, Encoding.UTF8);
        }
        return report.Passed ? 0 : 2;
    }
    var compiled = modDirs.Count > 0
        ? PackCompiler.Compile(baseScenario, modDirs)
        : PackCompiler.BaseOnly(baseScenario);

    if (packCheckMode)
    {
        if (jsonOutput)
        {
            var report = new
            {
                success = compiled.Success,
                packOrder = compiled.PackOrder,
                catalogFingerprint = compiled.CatalogFingerprint,
                loadedPacks = compiled.LoadedPacks.Select(p => new { p.Id, p.Name, p.Version, p.Api, p.Fingerprint }),
                diagnostics = compiled.Diagnostics,
                provenance = traceTarget == null ? compiled.Provenance : compiled.TraceTarget(traceTarget)
            };
            Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions(Scenario.JsonOptions) { WriteIndented = true }));
            return compiled.Success ? 0 : 2;
        }

        Console.WriteLine($"PackCheck 结果：{(compiled.Success ? "通过" : "存在错误")}");
        Console.WriteLine($"加载顺序：{string.Join(" -> ", compiled.PackOrder)}");
        Console.WriteLine($"目录指纹：{compiled.CatalogFingerprint[..16]}");
        if (compiled.LoadedPacks.Length > 0)
        {
            Console.WriteLine("已验证扩展包：");
            foreach (var p in compiled.LoadedPacks)
                Console.WriteLine($"  - {p.Id}@{p.Version} ({p.Name}) [API {p.Api}] #{p.Fingerprint[..10]}");
        }
        if (compiled.Diagnostics.Length > 0)
        {
            Console.WriteLine("诊断报告：");
            foreach (var d in compiled.Diagnostics)
            {
                Console.WriteLine($"  [{d.Severity}/{d.Code}] {d.PackId} {d.File} {d.FieldPath} ({d.TargetId})");
                Console.WriteLine($"    原因：{d.Message}");
                Console.WriteLine($"    建议：{d.FixHint}");
            }
        }
        if (traceTarget != null)
        {
            var entries = compiled.TraceTarget(traceTarget);
            Console.WriteLine($"来源追踪 ({traceTarget})：{entries.Length} 条");
            foreach (var e in entries)
                Console.WriteLine($"  - [{e.Operation}] {e.SourcePackId}/{e.SourceFile} ({e.Field}): {e.Summary}");
        }
        return compiled.Success ? 0 : 2;
    }

    if (!compiled.Success)
    {
        Console.Error.WriteLine("扩展包校验失败，已阻止开局：");
        foreach (var d in compiled.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
            Console.Error.WriteLine($"  [{d.Code}] {d.PackId} ({d.File} {d.FieldPath}): {d.Message} | 建议：{d.FixHint}");
        return 2;
    }

    var scenario = compiled.Scenario;
    int count = days ?? scenario.Duration;
    if (count < 0 || count > scenario.Duration) throw new ArgumentException("日期越界");
    var opts = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };

    ScheduledCommand[] orders = ordersPath == null
        ? []
        : JsonSerializer.Deserialize<ScheduledCommand[]>(File.ReadAllText(ordersPath), Scenario.JsonOptions)
            ?? throw new InvalidDataException("命令脚本为空");

    // M2/M5 session mode when using --load, --save, --orders, --compare, or --forecast
    if (loadPath != null || savePath != null || ordersPath != null || comparePath != null || forecastDays != null)
    {
        CampaignSession session;
        if (loadPath != null)
        {
            var loaded = SaveStore.Load(loadPath, compiled);
            session = loaded.Session;
            Console.WriteLine($"已读档 {loaded.Header.Label}  第 {session.World.Day} 日  分支 #{session.BranchId}（{session.BranchLabel}）");
            if (loaded.Warning != null) Console.WriteLine($"提示：{loaded.Warning}");
        }
        else
        {
            var basePlan = scenario.Select(planId ?? scenario.Plans[0].Id);
            if (allowRelief) basePlan = basePlan with { AllowRelief = true };
            session = new CampaignSession(scenario, basePlan, packOrder: compiled.PackOrder);
        }

        if (forecastDays is int horizon)
        {
            var draftEnvelopes = orders
                .Where(o => o.Day <= session.World.Day)
                .Select(o => o.Envelope)
                .ToArray();
            var cmp = ForecastEngine.Compare(session, new ForecastRequest(1, horizon, draftEnvelopes, "命令行草案"));
            Console.WriteLine($"预测对比（自第 {cmp.BaseRevision.Day} 日起 {cmp.HorizonDays} 天 → 第 {cmp.Draft.EndDay} 日）");
            Console.WriteLine($"基线  港存 {cmp.Baseline.PortFuel}  缺油 {cmp.Baseline.TotalFuelGap}  春耕 {cmp.Baseline.SowingPercent}%  满意度 {cmp.Baseline.Satisfaction:F2}");
            Console.WriteLine($"草案  港存 {cmp.Draft.PortFuel}  缺油 {cmp.Draft.TotalFuelGap}  春耕 {cmp.Draft.SowingPercent}%  满意度 {cmp.Draft.Satisfaction:F2}");
            Console.WriteLine(cmp.FirstDifference is { } fd
                ? $"首处差异  第 {fd.Day} 日 [{fd.Category}] {fd.BaselineValue} → {fd.DraftValue}"
                : "首处差异  无差异");
            return 0;
        }

        var byDay = orders.GroupBy(c => c.Day).ToDictionary(g => g.Key, g => g.ToList());
        var history = new List<DayReport>();
        while (session.World.Day < count && !session.World.Complete)
        {
            if (byDay.TryGetValue(session.World.Day, out var dayCmds))
            {
                foreach (var cmd in dayCmds)
                {
                    var rc = session.Submit(cmd.Envelope, session.CurrentRevision);
                    Console.WriteLine($"[命令 D{cmd.Day}] {cmd.Envelope.Kind} -> {rc.Status} ({rc.Message})");
                    if (rc.Status == ReceiptStatus.Rejected) return 2;
                }
            }
            history.Add(session.Step());
        }

        // Also apply commands scheduled on the stopping day before saving.
        if (byDay.TryGetValue(session.World.Day, out var stopCmds) && !session.World.Complete)
        {
            foreach (var cmd in stopCmds)
            {
                var rc = session.Submit(cmd.Envelope, session.CurrentRevision);
                Console.WriteLine($"[命令 D{cmd.Day}] {cmd.Envelope.Kind} -> {rc.Status} ({rc.Message})");
                if (rc.Status == ReceiptStatus.Rejected) return 2;
            }
        }

        if (savePath != null)
        {
            var header = SaveStore.Save(savePath, session, $"命令行存档 D{session.World.Day}");
            Console.WriteLine($"已保存 {savePath}（SaveId={header.SaveId}，第 {header.Day} 日，序号 #{header.Sequence}）");
        }

        if (history.Count > 0)
        {
            var d = history[^1];
            string status = !session.World.Complete ? "进行中" : session.World.Won ? "通过" : "未达标";
            Console.WriteLine($"{session.World.Plan.Id,-14} 第 {d.Day} 日  港存 {d.At("S").Fuel}  燃油缺口 {d.TotalFuelGap}  春耕 {d.Planted}  满意度 {d.Satisfaction:F2}  {status}");
            if (output != null)
            {
                Directory.CreateDirectory(output);
                File.WriteAllLines(Path.Combine(output, session.World.Plan.Id + ".jsonl"),
                    history.Select(h => JsonSerializer.Serialize(h, opts)));
            }
        }

        if (comparePath != null)
        {
            var expected = File.ReadAllLines(comparePath)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => JsonSerializer.Deserialize<DayReport>(l, opts)
                    ?? throw new InvalidDataException("基线账本包含空行"))
                .ToList();
            if (loadPath != null && history.Count > 0)
            {
                int firstDay = history[0].Day;
                expected = expected.Where(r => r.Day >= firstDay && r.Day <= history[^1].Day).ToList();
            }
            var diffResult = ReplayVerifier.CompareReports(expected, history, orders);
            if (diffResult.Identical)
            {
                Console.WriteLine($"REPLAY_IDENTICAL ({diffResult.DaysVerified} 天完全一致)");
                return 0;
            }
            var fd = diffResult.FirstDifference!;
            Console.Error.WriteLine($"REPLAY_DIFF 第 {fd.Day} 日 [{fd.Phase}/{fd.System}/{fd.Target}] 预期={fd.Expected} 实际={fd.Actual} 上游={fd.UpstreamCommand ?? "无"}");
            return 2;
        }
        return 0;
    }

    // Classic M1/M5 multi-plan golden batch mode
    if (count < 1) throw new ArgumentException("日期越界");
    string modSuffix = compiled.LoadedPacks.Length > 0
        ? $"  [MOD: {string.Join(", ", compiled.LoadedPacks.Select(p => $"{p.Id}@{p.Version}"))}{(allowRelief ? " + 备用线分流" : "")}]"
        : "";
    Console.WriteLine($"潮汐 1936  /  {scenario.Name} · {count} 天{modSuffix}");
    foreach (var rawPlan in planId == null ? scenario.Plans : [scenario.Select(planId)])
    {
        var plan = allowRelief ? rawPlan with { AllowRelief = true } : rawPlan;
        var game = new Campaign(scenario, plan);
        List<DayReport> history = [];
        for (int i = 0; i < count; i++) history.Add(game.Step());
        var d = history[^1];
        var s = string.Join(" / ", history.Where(h => h.Day is 31 or 60 or 61 || h.Day == count).Select(h => h.At("S").Fuel));
        string status = !game.Complete ? "进行中" : game.Won ? "通过" : "未达标";
        Console.WriteLine($"{plan.Id,-14} {plan.Name}  港存 {s}  燃油缺口 {d.TotalFuelGap}  春耕 {d.Planted}  满意度 {d.Satisfaction:F2}  {status}");
        if (output != null)
        {
            Directory.CreateDirectory(output);
            File.WriteAllLines(Path.Combine(output, plan.Id + ".jsonl"), history.Select(h => JsonSerializer.Serialize(h, opts)));
        }
    }
    return 0;
}
catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or FormatException or OverflowException or JsonException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
