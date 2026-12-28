using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;

namespace Tide.Sim;

/// <summary>National rates and plans at actual settlement. Weekly job changes occur after taxation.</summary>
public sealed record CivilJobSettlement(int Coverage, int TaxableEmployment, int ClosingEmployment,
    int EmploymentRevenue, int PlannedAid, int PlannedTraining)
{
    internal bool Valid => Coverage is >= 0 and <= 100 && TaxableEmployment is >= 0 and <= 100 &&
        ClosingEmployment is >= 0 and <= 100 && PlannedAid >= 0 && PlannedTraining >= 0;
}

/// <summary>One actual completed long-campaign day, before a later player command changes stock.
/// Stable compact array wire layout keeps the optional rolling save field small.</summary>
[JsonConverter(typeof(GrandCivilDailyLedgerPointConverter))]
public sealed record GrandCivilDailyLedgerPoint(
    int Day,
    DateOnly Date,
    int Fuel,
    int Goods,
    int Grain,
    int Control,
    int Treasury,
    int SatisfactionPermille,
    int PlannedFuel,
    int StoredFuel,
    int PlannedGoods,
    int StoredGoods,
    int PlannedGrain,
    int StoredGrain,
    int PlannedControl,
    int StoredControl,
    int PlannedTreasury,
    int StoredTreasury,
    int LocalControlOutput,
    int ControlImports,
    int CombinedControlDemand,
    CivilJobSettlement? Jobs = null)
{
    // Exact from that day's captured closing stock and storage movement; do not subtract the
    // prior day's closing balance (there may have been intervening approved commands).
    [JsonIgnore] public int OpeningControl => Control - StoredControl;
    [JsonIgnore] public bool ControlPlanReconciles => LocalControlOutput + ControlImports - CombinedControlDemand == PlannedControl;
}

/// <summary>Wire format v1: day, ISO date, five closing stocks, M, five planned/actual
/// pairs (fuel, goods, grain, control, treasury), and local/import/demand control components.
/// A final nested tuple, when present, records national job settlement. Keep the
/// original array byte-for-byte when reading and writing a day without this observation.</summary>
public sealed class GrandCivilDailyLedgerPointConverter : JsonConverter<GrandCivilDailyLedgerPoint>
{
    public override GrandCivilDailyLedgerPoint Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("近期民用日账须为固定字段数组。");
        int day = NextInt(ref reader);
        if (!reader.Read() || reader.TokenType != JsonTokenType.String ||
            !DateOnly.TryParseExact(reader.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new JsonException("近期民用日账日期无效。");
        var p = new GrandCivilDailyLedgerPoint(day, date,
            NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader),
            NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader),
            NextInt(ref reader), NextInt(ref reader), NextInt(ref reader), NextInt(ref reader),
            NextInt(ref reader), NextInt(ref reader), NextInt(ref reader));
        if (!reader.Read()) throw new JsonException("近期民用日账不完整。");
        if (reader.TokenType == JsonTokenType.EndArray) return p;
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("民生计税记录格式无效。");
        var jobs = new CivilJobSettlement(NextInt(ref reader), NextInt(ref reader), NextInt(ref reader),
            NextInt(ref reader), NextInt(ref reader), NextInt(ref reader));
        if (!jobs.Valid || !reader.Read() || reader.TokenType != JsonTokenType.EndArray ||
            !reader.Read() || reader.TokenType != JsonTokenType.EndArray) throw new JsonException("民生计税记录无效。");
        return p with { Jobs = jobs };
    }

    private static int NextInt(ref Utf8JsonReader reader)
    {
        if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out int value))
            throw new JsonException("近期民用日账整数无效。");
        return value;
    }

    public override void Write(Utf8JsonWriter writer, GrandCivilDailyLedgerPoint p, JsonSerializerOptions options)
    {
        // All values are controlled integers/date. Keep internal layout compact even when the
        // rest of a save is indented; Utf8JsonWriter validates the raw JSON by default.
        string extra = p.Jobs is { } j
            ? FormattableString.Invariant($",[{j.Coverage},{j.TaxableEmployment},{j.ClosingEmployment},{j.EmploymentRevenue},{j.PlannedAid},{j.PlannedTraining}]")
            : "";
        string json = FormattableString.Invariant($"[{p.Day},\"{p.Date:yyyy-MM-dd}\",{p.Fuel},{p.Goods},{p.Grain},{p.Control},{p.Treasury},{p.SatisfactionPermille},{p.PlannedFuel},{p.StoredFuel},{p.PlannedGoods},{p.StoredGoods},{p.PlannedGrain},{p.StoredGrain},{p.PlannedControl},{p.StoredControl},{p.PlannedTreasury},{p.StoredTreasury},{p.LocalControlOutput},{p.ControlImports},{p.CombinedControlDemand}{extra}]");
        writer.WriteRawValue(json, skipInputValidation: false);
    }
}

public sealed record CivilLedgerResourceSummary(string Name, int FullClosingDays, int OverflowDays, int OverflowUnits,
    int UnmetDays, int UnmetUnits);

public sealed record CivilRecentLedgerWindow(int TargetDays, int RecordedDays, DateOnly? FirstDate, DateOnly? LastDate,
    bool Complete, GrandCivilDailyLedgerPoint[] Samples, CivilLedgerResourceSummary[] Resources);

public sealed record CivilLedgerLine(string Resource, int Closing, int Plan, int Stored, int? PriorClose)
{
    public int Opening => Closing - Stored;
    public int Overflow => GrandStorageMovement.Overflow(Plan, Stored);
    public int Unmet => GrandStorageMovement.Unmet(Plan, Stored);
    public int? BetweenDays => Opening - PriorClose;
}

public sealed record CivilLedgerDay(GrandCivilDailyLedgerPoint Point, CivilLedgerLine[] Lines, CivilJobSettlement? PriorJobs = null)
{
    internal static CivilLedgerDay Read(GrandCivilDailyLedgerPoint p, GrandCivilDailyLedgerPoint? prev = null) =>
        new(p, [
            new("燃油", p.Fuel, p.PlannedFuel, p.StoredFuel, prev?.Fuel),
            new("工业品", p.Goods, p.PlannedGoods, p.StoredGoods, prev?.Goods),
            new("主粮", p.Grain, p.PlannedGrain, p.StoredGrain, prev?.Grain),
            new("控制件", p.Control, p.PlannedControl, p.StoredControl, prev?.Control),
            new("财政", p.Treasury, p.PlannedTreasury, p.StoredTreasury, prev?.Treasury)
        ], prev?.Jobs);

    // Same-day changes need no prior record. Never infer a delta across a gap.
    public bool HasJobChange => Point.Jobs is { } now && (now.TaxableEmployment != now.ClosingEmployment ||
        PriorJobs is { } before && (before.ClosingEmployment != now.TaxableEmployment ||
            before.Coverage != now.Coverage || before.EmploymentRevenue != now.EmploymentRevenue ||
            before.PlannedAid != now.PlannedAid || before.PlannedTraining != now.PlannedTraining));
    public bool HasOverflow => Lines.Any(l => l.Overflow > 0);
    public bool HasUnmet => Lines.Any(l => l.Unmet > 0);
    public bool HasInterveningChange => Lines.Any(l => l.BetweenDays is < 0 or > 0);
}

/// <summary>Bounded history; neither initialization nor legacy load synthesizes any observation.</summary>
public static class GrandCivilDailyLedger
{
    public const int MaxRetainedDays = 90;

    private static GrandCivilDailyLedgerPoint[] Window(IEnumerable<GrandCivilDailyLedgerPoint> retained,
        int currentDay, int targetDays)
    {
        if (targetDays is < 1 or > MaxRetainedDays)
            throw new ArgumentOutOfRangeException(nameof(targetDays));

        int firstDay = currentDay - targetDays + 1;
        var points = retained.Where(p => p.Day >= firstDay && p.Day <= currentDay)
            .OrderBy(p => p.Day).ToArray();
        if (points.Select(p => p.Day).Distinct().Count() != points.Length ||
            points.Zip(points.Skip(1), (a,b) => b.Date.DayNumber - a.Date.DayNumber == b.Day - a.Day).Any(ok => !ok))
            throw new InvalidOperationException("近期账点重复或日期与日序不符。");

        return points;
    }

    public static CivilLedgerDay[] Inspect(IEnumerable<GrandCivilDailyLedgerPoint> retained, int currentDay, int targetDays)
    {
        // A previous close outside the selected window still provides useful evidence if it
        // exists. Missing dates must never create a multi-day "overnight" difference.
        if (targetDays is < 1 or > MaxRetainedDays)
            throw new ArgumentOutOfRangeException(nameof(targetDays));
        var all = Window(retained, currentDay, Math.Min(MaxRetainedDays, targetDays + 1));
        var days = new List<CivilLedgerDay>();
        for (int i = 0; i < all.Length; i++)
        {
            var p = all[i];
            if (p.Day <= currentDay - targetDays) continue;
            var prev = i > 0 && all[i - 1].Day == p.Day - 1 ? all[i - 1] : null;
            days.Add(CivilLedgerDay.Read(p, prev));
        }
        return days.ToArray();
    }

    public static CivilRecentLedgerWindow Summarize(IEnumerable<GrandCivilDailyLedgerPoint> retained, int currentDay, int targetDays)
    {
        var points = Window(retained, currentDay, targetDays);
        CivilLedgerResourceSummary Resource(string name, int cap,
            Func<GrandCivilDailyLedgerPoint,int> stock, Func<GrandCivilDailyLedgerPoint,int> plan,
            Func<GrandCivilDailyLedgerPoint,int> stored)
        {
            int[] over = points.Select(p => GrandStorageMovement.Overflow(plan(p), stored(p))).ToArray();
            int[] unmet = points.Select(p => GrandStorageMovement.Unmet(plan(p), stored(p))).ToArray();
            return new(name, points.Count(p => stock(p) >= cap), over.Count(v => v > 0), over.Sum(),
                unmet.Count(v => v > 0), unmet.Sum());
        }
        CivilLedgerResourceSummary[] resources =
        [
            Resource("燃油", GrandStockLimits.Fuel, p=>p.Fuel, p=>p.PlannedFuel, p=>p.StoredFuel),
            Resource("工业品", GrandStockLimits.Goods, p=>p.Goods, p=>p.PlannedGoods, p=>p.StoredGoods),
            Resource("主粮", GrandStockLimits.Grain, p=>p.Grain, p=>p.PlannedGrain, p=>p.StoredGrain),
            Resource("控制件", GrandStockLimits.Control, p=>p.Control, p=>p.PlannedControl, p=>p.StoredControl),
            Resource("财政", GrandStockLimits.Treasury, p=>p.Treasury, p=>p.PlannedTreasury, p=>p.StoredTreasury)
        ];
        // Select spread-out real records, not interpolated day stamps or inferred balances.
        int shown = Math.Min(5, points.Length);
        var samples = shown <= 1 ? points : Enumerable.Range(0, shown)
            .Select(i => points[i * (points.Length - 1) / (shown - 1)]).ToArray();
        return new(targetDays, points.Length, points.FirstOrDefault()?.Date, points.LastOrDefault()?.Date,
            points.Length == targetDays, samples, resources);
    }
}

public static class CivilRecentLedgerAudit
{
    public const int MaxAdditionalSaveBytes = 20 * 1024;

    public static (bool Passed, string Markdown) Run(Scenario scenario, TheaterTopology theater, string planId)
    {
        var session = new CampaignSession(scenario, scenario.Select(planId));
        session.StepTo(scenario.Duration);
        session.EnterGrandCampaignMode(theater, "civil-recent-audit");
        var errors = new List<string>();
        var b = new System.Text.StringBuilder();
        b.AppendLine("# 长局近期真实民用结算账审计");
        if (session.GrandCampaign!.RecentCivilLedger != null)
            errors.Add("续局初始化不能生成日结历史。");
        int openingDay = session.GrandCampaign.Day;
        session.AdvanceGrandCampaignDays(theater, 35, false, "civil-recent-audit", false);
        var partial = GrandCivilDailyLedger.Summarize(session.GrandCampaign!.RecentCivilLedger ?? [], session.GrandCampaign.Day, 90);
        if (partial.RecordedDays != 35 || partial.Complete)
            errors.Add("部分窗口的实际覆盖不符。");
        b.AppendLine($"\n续局D{openingDay}初始无记录；35个真实日结后，90日窗口实际 {partial.RecordedDays}/90，未覆盖部分不补。");
        session.AdvanceGrandCampaignDays(theater, 695, false, "civil-recent-audit", false);
        var gc = session.GrandCampaign!;
        var ledger = gc.RecentCivilLedger ?? [];
        if (ledger.Length != GrandCivilDailyLedger.MaxRetainedDays || ledger[^1].Day != gc.Day ||
            ledger[0].Day != gc.Day - ledger.Length + 1 ||
            !ledger.All(p => p.ControlPlanReconciles) ||
            ledger.Zip(ledger.Skip(1), (a,z) => z.Day == a.Day + 1 && z.Date == a.Date.AddDays(1)).Any(ok => !ok))
            errors.Add("滚动窗口日序、长度或真实控制件流水不符。");

        if (ledger.Length > 0 && (ledger[^1].Control != gc.ControlUnits ||
            ledger[^1].StoredControl != gc.LastFlow.Storage?.Control || ledger[^1].PlannedControl != gc.LastFlow.ControlDelta ||
            ledger[^1].Goods != gc.Goods || ledger[^1].StoredGoods != gc.LastFlow.Storage?.Goods ||
            ledger[^1].Fuel != gc.Fuel || ledger[^1].Treasury != gc.Treasury || ledger[^1].Grain != gc.Grain))
            errors.Add("最后记录点与实际日结值不符。");

        b.AppendLine("\n|请求窗口|实际覆盖|开始/结束|控件满仓日|控件超仓件/日|控件未满足净额|");
        b.AppendLine("|---|---|---|---:|---|---:|");
        foreach (int windowDays in new[] { 7, 30, 90 })
        {
            var w = GrandCivilDailyLedger.Summarize(ledger, gc.Day, windowDays);
            var control = w.Resources[3];
            b.AppendLine($"|{windowDays}|{w.RecordedDays}/{windowDays}|{w.FirstDate:yyyy-MM-dd} / {w.LastDate:yyyy-MM-dd}|{control.FullClosingDays}|{control.OverflowUnits}/{control.OverflowDays}|{control.UnmetUnits}|");
        }
        b.AppendLine("\n以下是实际记录分布抽样，不是插值。日结之后的立项、事件支付不改写此表。");
        b.AppendLine("|日/日期|燃油|工业品|主粮|控件|财政|控件晨/自产/补入/需求/计划/实变|");
        b.AppendLine("|---|---:|---:|---:|---:|---:|---|");
        foreach (var p in GrandCivilDailyLedger.Summarize(ledger, gc.Day, 90).Samples)
            b.AppendLine($"|D{p.Day} {p.Date:yyyy-MM-dd}|{p.Fuel}|{p.Goods}|{p.Grain}|{p.Control}|{p.Treasury}|{p.OpeningControl}/{p.LocalControlOutput}/{p.ControlImports}/{p.CombinedControlDemand}/{p.PlannedControl}/{p.StoredControl}|");

        // Same actual save payload, once with the new optional field and once in old shape.
        string dir = Path.Combine(Path.GetTempPath(), $"tide_civil_recent_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(dir);
            string newPath = Path.Combine(dir, "new" + SaveStore.Extension);
            string oldPath = Path.Combine(dir, "legacy" + SaveStore.Extension);
            var oldShape = CampaignSession.FromSessionSnapshot(scenario,
                session.CaptureSessionSnapshot() with { GrandCampaign = gc with { RecentCivilLedger = null } });
            SaveStore.Save(newPath, session, "实际日结测试");
            SaveStore.Save(oldPath, oldShape, "实际日结测试");
            long added = new FileInfo(newPath).Length - new FileInfo(oldPath).Length;
            b.AppendLine($"\n实际保存新/无近期字段文件为 {new FileInfo(newPath).Length} / {new FileInfo(oldPath).Length} 字节，90点净增加约 {added} 字节（上限 {MaxAdditionalSaveBytes}）。");
            if (added < 0 || added > MaxAdditionalSaveBytes)
                errors.Add("近期账字段使单次保存增量超预算。");

            var loaded = SaveStore.Load(newPath, scenario).Session;
            var legacy = SaveStore.Load(oldPath, scenario).Session;
            if (!ledger.SequenceEqual(loaded.GrandCampaign!.RecentCivilLedger ?? []) ||
                legacy.GrandCampaign!.RecentCivilLedger != null ||
                File.ReadAllText(oldPath).Contains("recentCivilLedger", StringComparison.Ordinal))
                errors.Add("新旧存档字段兼容/完整性不符。");
            int legacyDay = legacy.GrandCampaign!.Day;
            legacy.AdvanceGrandCampaignDays(theater, 2, false, "civil-recent-audit", false);
            if (!(legacy.GrandCampaign!.RecentCivilLedger ?? []).Select(p => p.Day).SequenceEqual(new[] {legacyDay+1, legacyDay+2}))
                errors.Add("旧档加载后补造了未观测历史。");

            var latest = loaded.GrandCampaign.RecentCivilLedger![^1];
            var receipt = loaded.StartNationalProject("proj_urban_grid", "civil-recent-audit");
            if (receipt.Status != ReceiptStatus.Accepted || loaded.GrandCampaign!.RecentCivilLedger![^1] != latest)
                errors.Add("同日正式命令改写历史日结。");
            int postCommandControl = loaded.GrandCampaign!.ControlUnits;
            loaded.AdvanceGrandCampaignDays(theater, 1, false, "civil-recent-audit", false);
            var nextLedger = loaded.GrandCampaign!.RecentCivilLedger!;
            if (nextLedger.Length != 90 || nextLedger[0].Day != ledger[0].Day + 1 ||
                nextLedger[^1].OpeningControl != postCommandControl || nextLedger[^1].Day != latest.Day + 1)
                errors.Add("实际滚动或后续命令后的真正晨余额不符。");
            var days = GrandCivilDailyLedger.Inspect(nextLedger, nextLedger[^1].Day, 7);
            var last = days[^1];
            if (!last.HasInterveningChange || last.Lines[3].BetweenDays != -18 ||
                last.Lines[1].BetweenDays != -800 || last.Lines[4].BetweenDays != -5000 ||
                days.Length != 7 || days.Count(d => d.HasOverflow) < 6)
                errors.Add("实际立项跨日变化或超仓记录未能还原。");
            b.AppendLine($"\nD{last.Point.Day} 单日明细。跨日只表示晨余额与昨收的差额，未按命令归因。");
            b.AppendLine("|资源|跨日|晨余额|计划|实变|收盘|超仓|未满足|");
            b.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var line in last.Lines)
                b.AppendLine($"|{line.Resource}|{line.BetweenDays}|{line.Opening}|{line.Plan}|{line.Stored}|{line.Closing}|{line.Overflow}|{line.Unmet}|");
            b.AppendLine($"旧形存档无记录，重载后真实推进2日才出现2点。新档重载后同日立项，原结算控件{latest.Control}，当前命令余额{postCommandControl}，次日真实晨余额{nextLedger[^1].OpeningControl}。");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        foreach (var e in errors) b.AppendLine($"- {e}");
        b.AppendLine($"\n门禁：**{(errors.Count == 0 ? "PASS" : "FAIL")}**");
        return (errors.Count == 0, b.ToString());
    }
}
