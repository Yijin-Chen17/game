using System.Text;
using Tide.Sim;

// Keep help, argument recognition and execution together so adding a mode cannot
// accidentally route an older one into the default campaign runner.
internal sealed record CivilAuditCommand(string Name, string Options, Func<CivilAuditArgs, int> Run)
{
    private const string Plan = "[--plan ID] [--out FILE]";
    private const string Window = "[--plan ID] [--days 1..730] [--out FILE]";

    private static readonly CivilAuditCommand[] All =
    [
        new("civil-audit", Plan, a =>
        {
            var r = CivilInvestmentAuditor.RunAudit(a.Scenario, a.Map, a.Route);
            return a.Report((r.Passed, CivilInvestmentAuditor.FormatMarkdown(r)));
        }),
        new("civil-sequence-audit", Window, a =>
        {
            var r = CivilPortfolioAuditor.RunAudit(a.Scenario, a.Map, a.Route,
                a.Days ?? CivilPortfolioAuditor.DefaultHorizon);
            return a.Report((r.Passed, CivilPortfolioAuditor.FormatMarkdown(r)));
        }),
        new("civil-renewal-audit", Window, a =>
        {
            var r = CivilRenewalSensitivityAuditor.RunAudit(a.Scenario, a.Map, a.Route,
                a.Days ?? CivilRenewalSensitivityAuditor.DefaultHorizon);
            return a.Report((r.Passed, CivilRenewalSensitivityAuditor.FormatMarkdown(r)));
        }),
        new("civil-facility-pilot", "[--days 1..180] [--out FILE]", a =>
        {
            var r = CivilFacilityRenewalPilot.Run(a.Days ?? CivilFacilityRenewalPilot.DefaultDays);
            return a.Report((r.Passed, CivilFacilityRenewalPilot.FormatMarkdown(r)));
        }),
        new("civil-economy-audit", Plan, a =>
        {
            var r = CivilEconomyAudit.Run(a.Scenario, a.Map, WorldAtlas.Default, a.Route);
            return a.Report((r.Passed, CivilEconomyAudit.FormatMarkdown(r)));
        }),
        new("civil-investment-planning-audit", Plan, a =>
            a.Report(CivilInvestmentPlanningAudit.Run(a.Scenario, a.Map, WorldAtlas.Default, a.Route))),
        new("civil-recent-ledger-audit", Plan, a =>
            a.Report(CivilRecentLedgerAudit.Run(a.Scenario, a.Map, a.Route))),
        new("civil-opportunity-audit", Plan, a =>
            a.Report(CivilInvestmentOpportunityAudit.Run(a.Scenario, a.Map, WorldAtlas.Default, a.Route))),
        new("civil-competition-audit", Plan, a =>
            a.Report(CivilInvestmentCompetitionAudit.Run(a.Scenario, a.Map, WorldAtlas.Default, a.Route))),
        new("city-policy-audit", Plan, a =>
            a.Report(CityPolicyAudit.Run(a.Scenario, a.Map, WorldAtlas.Default, a.Route))),
        new("city-receipts-audit", "--out FILE.csv", a =>
        {
            if (string.IsNullOrEmpty(a.Output)) throw new ArgumentException("请以 --out 指定试算 CSV 路径。");
            using var file = a.OpenOutput();
            int cases = CityReceiptAudit.Write(file);
            Console.WriteLine($"百户逐笔对账通过 {cases} 组，{cases * 90} 个日结，{cases * 9000} 笔采购尝试。");
            return cases == 1152 ? 0 : 2;
        }),
        new("governance-forecast-audit", Plan, a =>
            a.Report(CityPolicyAudit.Forecast(a.Scenario, a.Map, WorldAtlas.Default, a.Route)))
    ];

    public static CivilAuditCommand? Find(string? command) =>
        All.FirstOrDefault(c => c.Name.Equals(command, StringComparison.OrdinalIgnoreCase));

    public static void PrintHelp()
    {
        foreach (var command in All) Console.WriteLine($"Tide.Headless {command.Name} {command.Options}");
    }
}

internal sealed record CivilAuditArgs(Scenario Scenario, string TheaterPath, string Route, int? Days, string? Output)
{
    // The standalone fixtures need neither a world map nor a theater file.
    public TheaterTopology Map => TheaterTopology.Load(File.ReadAllText(TheaterPath));

    public StreamWriter OpenOutput()
    {
        var directory = Path.GetDirectoryName(Output);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        return new StreamWriter(Output!, false, Encoding.UTF8);
    }

    public int Report((bool Passed, string Markdown) result)
    {
        Console.WriteLine(result.Markdown);
        if (Output != null)
        {
            using var writer = OpenOutput();
            writer.Write(result.Markdown);
        }
        return result.Passed ? 0 : 2;
    }
}
