using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 06 (S6-B) Modern One-vs-Many Military Operations, 7-Formation Roster,
/// Multi-Theater Schedule Gantt Chart, and 10-Day Coalition Front Wargame (GDD 02).
/// </summary>
public sealed partial class MilitaryView : Panel
{
    private readonly Font font;
    private CampaignSession? session;

    private ForceEra draftEra = ForceEra.LateWar;
    private bool draftRotateDay7 = true;
    private bool draftStagger = true;
    private bool draftSyncDip = true;
    private string? draftManualAbsent;

    private readonly Label headerMeta;
    private readonly FormationRosterWidget rosterWidget;
    private readonly ScheduleGanttWidget ganttWidget;
    private readonly Label baihuNote;
    private readonly TheaterReportWidget reportWidget;
    private readonly Label verdictLabel;
    private readonly Label statusLabel;

    private readonly Button btnEraPre, btnEraLate;
    private readonly Button btnRotOff, btnRotOn;
    private readonly Button btnStagOff, btnStagOn;
    private readonly Button btnDipSync, btnAll7, btnHoldGer;
    private readonly Button btnCommit;

    public event Action<MilitaryDirective>? DirectiveCommitted;
    public event Action<string, string>? FormationRedeployRequested;
    public event Action? CloseRequested;

    public MilitaryView(Font font, Texture2D baihuPortrait)
    {
        this.font = font;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        // Top header
        ThemeTokens.MakeLabel(this, "防线推演与排班    /    进攻请在世界地图下令", 22, 12, 320, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "三军编队调度与多战区推演", 22, 30, 340, 30, 22, ThemeTokens.PaperLight, font);
        headerMeta = ThemeTokens.MakeLabel(this, "", 360, 36, 708, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // Left Top (574x272): 7 Standing Modern Formations
        var rosterBox = new Panel { Position = new(22, 68), Size = new(574, 272) };
        rosterBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(rosterBox);
        var rosterTip = ThemeTokens.MakeLabel(rosterBox, "现役七支现代编队（点击空闲编队可快速轮换驻防前沿战区 · 显示实时组织度/完好度）", 14, 8, 546, 20, 11, ThemeTokens.Gold, font);
        rosterTip.MouseFilter = MouseFilterEnum.Stop;
        rosterTip.TooltipText = "编队四维指标：感(侦察预警) · 协(指挥协同) · 效(打击效能) · 防(生存防护)\n组织度耗尽需后方轮换休整；完好度低于阈值需进坞大修并消耗精密控制件。";
        rosterWidget = new FormationRosterWidget(font) { Position = new(10, 32), Size = new(554, 232) };
        rosterWidget.FormationClicked += OnFormationClicked;
        rosterBox.AddChild(rosterWidget);

        // Left Mid (574x218): 7-Nation Multi-Theater Schedule Gantt
        var ganttBox = new Panel { Position = new(22, 348), Size = new(574, 218) };
        ganttBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(ganttBox);
        ThemeTokens.MakeLabel(ganttBox, "七国多线任务档期图（每项 4 日履约 + 1 日转场整备）", 14, 8, 546, 20, 11, ThemeTokens.Gold, font);
        ganttWidget = new ScheduleGanttWidget(font) { Position = new(10, 30), Size = new(554, 182) };
        ganttBox.AddChild(ganttWidget);

        // Left Bottom (574x64): Baihu briefing
        var bBox = new Panel { Position = new(22, 574), Size = new(574, 64) };
        bBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBox);
        var bFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        bFace.SetTexture(baihuPortrait);
        bBox.AddChild(bFace);
        ThemeTokens.MakeLabel(bBox, "白虎 · 国防事务主管", 68, 6, 200, 18, 11, ThemeTokens.Gold, font);
        baihuNote = ThemeTokens.MakeLabel(bBox, "", 68, 24, 494, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        // Right Column (500x570): One-vs-Many Wargame Controls + Archival Battle Report
        var rightPanel = new Panel { Position = new(608, 68), Size = new(500, 570) };
        rightPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(rightPanel);

        ThemeTokens.MakeLabel(rightPanel, "一对多联合战区推演设置", 14, 10, 260, 20, 12, ThemeTokens.Gold, font);

        ThemeTokens.MakeLabel(rightPanel, "对手装备", 14, 38, 66, 24, 11, ThemeTokens.Dim, font);
        btnEraPre = ThemeTokens.MakeButton(rightPanel, "战前装备 (1936)", 86, 38, 194, 24, 11, font, () => { draftEra = ForceEra.PreWar; RefreshView(); });
        btnEraLate = ThemeTokens.MakeButton(rightPanel, "二战后期装备 (1944)", 288, 38, 198, 24, 11, font, () => { draftEra = ForceEra.LateWar; RefreshView(); });

        ThemeTokens.MakeLabel(rightPanel, "陆军换防", 14, 70, 66, 24, 11, ThemeTokens.Dim, font);
        btnRotOff = ThemeTokens.MakeButton(rightPanel, "一线持续硬顶", 86, 70, 194, 24, 11, font, () => { draftRotateDay7 = false; RefreshView(); });
        btnRotOn = ThemeTokens.MakeButton(rightPanel, "第 7 日轮换接防", 288, 70, 198, 24, 11, font, () => { draftRotateDay7 = true; RefreshView(); });

        ThemeTokens.MakeLabel(rightPanel, "多线排班", 14, 102, 66, 24, 11, ThemeTokens.Dim, font);
        btnStagOff = ThemeTokens.MakeButton(rightPanel, "七国同步施压 (5/7)", 86, 102, 194, 24, 11, font, () => { draftStagger = false; RefreshView(); });
        btnStagOn = ThemeTokens.MakeButton(rightPanel, "外交错峰美意 (7/7)", 288, 102, 198, 24, 11, font, () => { draftStagger = true; RefreshView(); });

        ThemeTokens.MakeLabel(rightPanel, "外交联动", 14, 134, 66, 24, 11, ThemeTokens.Dim, font);
        btnDipSync = ThemeTokens.MakeButton(rightPanel, "联动当前外交", 86, 134, 128, 24, 11, font, () => { draftSyncDip = true; draftManualAbsent = null; RefreshView(); });
        btnAll7 = ThemeTokens.MakeButton(rightPanel, "全七国参战", 220, 134, 128, 24, 11, font, () => { draftSyncDip = false; draftManualAbsent = null; RefreshView(); });
        btnHoldGer = ThemeTokens.MakeButton(rightPanel, "外交稳住德国", 354, 134, 132, 24, 11, font, () => { draftSyncDip = false; draftManualAbsent = "德"; RefreshView(); });

        // Warm archival parchment war report sheet
        var sheet = new Panel { Position = new(14, 170), Size = new(472, 326) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        rightPanel.AddChild(sheet);

        ThemeTokens.MakeLabel(sheet, "十日三战区推演战报（25 支敌编队 · 11 波次）与代差速览", 14, 10, 444, 20, 12, ThemeTokens.PaperInk, font);
        sheet.AddChild(new ColorRect { Position = new(14, 34), Size = new(444, 1), Color = ThemeTokens.PaperRule });

        reportWidget = new TheaterReportWidget(font) { Position = new(14, 40), Size = new(444, 234) };
        sheet.AddChild(reportWidget);

        var vBox = new Panel { Position = new(14, 278), Size = new(444, 38) };
        vBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("e7dcc0"), ThemeTokens.PaperRule, 4, 1));
        sheet.AddChild(vBox);
        verdictLabel = ThemeTokens.MakeLabel(vBox, "", 10, 3, 424, 32, 11, ThemeTokens.PaperInk, font,
            HorizontalAlignment.Left, VerticalAlignment.Center, wrap: true);

        btnCommit = ThemeTokens.MakeButton(rightPanel, "签发军务战备预案", 14, 506, 472, 34, 14, font, CommitDirective, primary: true);
        statusLabel = ThemeTokens.MakeLabel(rightPanel, "", 14, 544, 472, 20, 11, ThemeTokens.Mint, font);
    }

    public void Bind(CampaignSession session)
    {
        this.session = session;
        var d = session.MilitaryDirective;
        draftEra = d.WargameEra;
        draftRotateDay7 = d.RotateLandDay7;
        draftStagger = d.StaggerSchedule;
        draftSyncDip = d.SyncDiplomacyAbsences;
        draftManualAbsent = d.ManualAbsentPower;
        RefreshView();
    }

    public void SetPreviewScenario(ForceEra era, bool rotateDay7, bool stagger, bool syncDip, string? manualAbsent = null)
    {
        draftEra = era;
        draftRotateDay7 = rotateDay7;
        draftStagger = stagger;
        draftSyncDip = syncDip;
        draftManualAbsent = manualAbsent;
        RefreshView();
    }

    private MilitaryDirective BuildDraft() =>
        new(draftEra, draftRotateDay7, draftStagger, draftSyncDip, draftManualAbsent);

    private void CommitDirective()
    {
        if (session == null || (session.World.Complete && session.GrandCampaign is not { Active: true })) return;
        DirectiveCommitted?.Invoke(BuildDraft());
    }

    private void OnFormationClicked(string formationId)
    {
        if (session == null) return;
        var atlas = WorldAtlas.Default;
        var wm = session.EnsureWorldMap(atlas);
        var f = WorldMapEngine.GetFormations(wm).FirstOrDefault(x => x.Id == formationId);
        if (f == null || !string.IsNullOrEmpty(f.AssignedOpId)) return;
        var owned = WorldMapEngine.GetControlledRegions(atlas, wm, WorldMapEngine.PlayerNationCode)
            .Where(r => f.Domain != MilitaryDomain.Sea || r.IsCoastal)
            .OrderBy(r => r.Id, StringComparer.Ordinal)
            .ToArray();
        if (owned.Length <= 1) return;
        int curIdx = Array.FindIndex(owned, r => r.Id == f.RegionId);
        var nextReg = owned[(curIdx + 1) % owned.Length];
        FormationRedeployRequested?.Invoke(formationId, nextReg.Id);
    }

    private void RefreshView()
    {
        if (session == null) return;
        var draft = BuildDraft();
        var snap = MilitaryEngine.EvaluateSession(session, draft);

        bool allGood = snap.TenDayWargame.HeldCount == 3 && snap.Schedule.CompletedCount == snap.Schedule.TotalJobs;
        headerMeta.Text = $"十日防线 {snap.TenDayWargame.HeldCount}/3  ·  多线排班 {snap.Schedule.CompletedCount}/{snap.Schedule.TotalJobs}  ·  推演耗油 {snap.TenDayWargame.TotalFuelUsed:N0} / 工业品 {snap.TenDayWargame.TotalGoodsUsed:N0}";
        headerMeta.AddThemeColorOverride("font_color", allGood ? ThemeTokens.Mint : ThemeTokens.Amber);

        rosterWidget.SetData(snap.Formations, snap.Schedule.UnitAssignments);
        ganttWidget.SetData(MilitaryEngine.BuildStaggeredJobs(draftStagger), snap.Schedule);
        baihuNote.Text = snap.BaihuBriefing;

        ThemeTokens.StyleButton(btnEraPre, draftEra == ForceEra.PreWar);
        ThemeTokens.StyleButton(btnEraLate, draftEra == ForceEra.LateWar);
        ThemeTokens.StyleButton(btnRotOff, !draftRotateDay7);
        ThemeTokens.StyleButton(btnRotOn, draftRotateDay7);
        ThemeTokens.StyleButton(btnStagOff, !draftStagger);
        ThemeTokens.StyleButton(btnStagOn, draftStagger);
        ThemeTokens.StyleButton(btnDipSync, draftSyncDip && draftManualAbsent == null);
        ThemeTokens.StyleButton(btnAll7, !draftSyncDip && draftManualAbsent == null);
        ThemeTokens.StyleButton(btnHoldGer, !draftSyncDip && draftManualAbsent == "德");

        reportWidget.SetResult(snap.TenDayWargame, snap.Schedule);
        verdictLabel.Text = snap.TenDayWargame.Summary;
        verdictLabel.AddThemeColorOverride("font_color", snap.TenDayWargame.HeldCount == 3 ? new Color("1f6b56") : ThemeTokens.Vermilion);

        bool changed = draft != session.MilitaryDirective;
        bool locked = session.World.Complete && session.GrandCampaign is not { Active: true };
        btnCommit.Disabled = locked;
        btnCommit.Text = changed ? "签发军务战备预案（更新正式指令）" : "与当前生效战备预案一致";
        statusLabel.Text = session.MilitaryDirective.RotateLandDay7
            ? $"当前生效预案：第 7 日陆军换防 · {(session.MilitaryDirective.StaggerSchedule ? "外交错峰排班" : "同步七线排班")}"
            : $"当前生效预案：陆军持续驻守 · {(session.MilitaryDirective.StaggerSchedule ? "外交错峰排班" : "同步七线排班")}";
    }
}

internal sealed partial class FormationRosterWidget(Font font) : Control
{
    private StandingFormation[] formations = [];
    private Dictionary<string, string[]> assignments = new();
    private int hoveredIndex = -1;
    public event Action<string>? FormationClicked;

    public void SetData(StandingFormation[] items, Dictionary<string, string[]> unitAssignments)
    {
        formations = items;
        assignments = unitAssignments;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseMotion mm)
        {
            int idx = (int)(mm.Position.Y / 32f);
            if (idx < 0 || idx >= formations.Length) idx = -1;
            if (hoveredIndex != idx) { hoveredIndex = idx; QueueRedraw(); }
        }
        else if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            int idx = (int)(mb.Position.Y / 32f);
            if (idx >= 0 && idx < formations.Length && !formations[idx].BusyInCampaign)
                FormationClicked?.Invoke(formations[idx].Id);
        }
    }

    public override void _Draw()
    {
        float rowH = 32f;
        for (int i = 0; i < formations.Length; i++)
        {
            var f = formations[i];
            var card = MilitaryEngine.Cards[f.CardCode];
            float y = i * rowH;
            var rect = new Rect2(0, y, Size.X, rowH - 3f);
            bool hover = i == hoveredIndex && !f.BusyInCampaign;
            Color bg = f.BusyInCampaign ? new Color("352416") : hover ? new Color("194148") : new Color("112f35");
            Color bd = f.BusyInCampaign ? ThemeTokens.Amber : hover ? ThemeTokens.GoldBright : new Color("d7b06b30");
            DrawRect(rect, bg);
            DrawRect(rect, bd, false, 1f);

            Color domCol = f.Domain switch
            {
                MilitaryDomain.Ground => ThemeTokens.Mint,
                MilitaryDomain.Air => ThemeTokens.Gold,
                _ => new Color("86c5da")
            };
            var tag = new Rect2(6, y + 5, 36, 19);
            DrawRect(tag, new Color(domCol.R, domCol.G, domCol.B, 0.22f));
            DrawRect(tag, domCol, false, 1f);
            DrawString(font, tag.Position + new Vector2(0, 14), f.Id, HorizontalAlignment.Center, 36, 11, domCol);

            DrawString(font, new Vector2(48, y + 19), f.Name, HorizontalAlignment.Left, 116, 12, ThemeTokens.PaperLight);

            // Live Org & Condition mini bars
            DrawString(font, new Vector2(166, y + 13), $"组{f.Org}", HorizontalAlignment.Left, 34, 9, f.Org >= 70 ? ThemeTokens.Mint : ThemeTokens.Amber);
            DrawRect(new Rect2(200, y + 7, 46, 5), new Color("091b1f"));
            DrawRect(new Rect2(200, y + 7, 46f * Math.Clamp(f.Org / 100f, 0f, 1f), 5), f.Org >= 70 ? ThemeTokens.Mint : ThemeTokens.Amber);
            DrawString(font, new Vector2(166, y + 25), $"完{f.Condition}", HorizontalAlignment.Left, 34, 9, ThemeTokens.Gold);
            DrawRect(new Rect2(200, y + 19, 46, 5), new Color("091b1f"));
            DrawRect(new Rect2(200, y + 19, 46f * Math.Clamp(f.Condition / 100f, 0f, 1f), 5), ThemeTokens.Gold);

            DrawString(font, new Vector2(256, y + 19), f.LiveStatus, HorizontalAlignment.Left, 198, 10,
                f.BusyInCampaign ? ThemeTokens.Amber : ThemeTokens.Mint);

            string jobsTxt = !f.BusyInCampaign && hover ? "点击调防→"
                : assignments.TryGetValue(f.Id, out var j) && j.Length > 0 ? "排班:" + string.Join("", j) : "机动";
            DrawString(font, new Vector2(458, y + 19), jobsTxt, HorizontalAlignment.Right, 90, 10,
                hover ? ThemeTokens.GoldBright : assignments.TryGetValue(f.Id, out var j2) && j2.Length > 0 ? ThemeTokens.GoldBright : ThemeTokens.Dim);
        }
    }
}

internal sealed partial class ScheduleGanttWidget(Font font) : Control
{
    private TheaterJob[] jobs = [];
    private ScheduleSolution? sol;

    public void SetData(TheaterJob[] items, ScheduleSolution solution)
    {
        jobs = items;
        sol = solution;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (jobs.Length == 0 || sol == null) return;
        float labelW = 148f;
        float chartW = Size.X - labelW - 10f;
        int totalDays = 13;
        float dayW = chartW / totalDays;

        // Day column headers (D1..D13)
        for (int d = 1; d <= totalDays; d++)
        {
            float x = labelW + (d - 1) * dayW;
            DrawLine(new(x, 16), new(x, Size.Y - 4), new Color("d7b06b1c"), 1f);
            DrawString(font, new Vector2(x, 12), $"D{d}", HorizontalAlignment.Center, dayW, 10, ThemeTokens.Dim);
        }

        var okSet = sol.CompletedTags.ToHashSet(StringComparer.Ordinal);
        float rowH = 22.5f;
        for (int i = 0; i < jobs.Length; i++)
        {
            var j = jobs[i];
            bool ok = okSet.Contains(j.PowerTag);
            float y = 20f + i * rowH;

            DrawString(font, new Vector2(4, y + 14), $"{j.PowerTag} · {j.Title}", HorizontalAlignment.Left, 108, 11,
                ok ? ThemeTokens.Foreground : ThemeTokens.Alert);
            DrawString(font, new Vector2(114, y + 14), j.RequiredDomains, HorizontalAlignment.Center, 28, 10, ThemeTokens.Gold);

            float bx = labelW + (j.StartDay - 1) * dayW;
            float bw4 = 4 * dayW;
            float bw1 = dayW;
            Color fill = ok ? new Color("1d594c") : new Color("5a2219");
            Color bd = ok ? ThemeTokens.Mint : ThemeTokens.Alert;
            DrawRect(new Rect2(bx, y + 2, bw4, rowH - 5f), fill);
            DrawRect(new Rect2(bx, y + 2, bw4, rowH - 5f), bd, false, 1f);
            // Day 5 turnaround block
            DrawRect(new Rect2(bx + bw4, y + 2, bw1, rowH - 5f), new Color(bd.R, bd.G, bd.B, 0.20f));
            DrawRect(new Rect2(bx + bw4, y + 2, bw1, rowH - 5f), new Color(bd.R, bd.G, bd.B, 0.55f), false, 1f);

            string barTxt = ok ? $"D{j.StartDay}–D{j.StartDay + 3} 履约" : "档期冲突";
            DrawString(font, new Vector2(bx, y + 14), barTxt, HorizontalAlignment.Center, bw4, 10, ThemeTokens.PaperLight);
            DrawString(font, new Vector2(bx + bw4, y + 14), "整", HorizontalAlignment.Center, bw1, 9, bd);
        }
    }
}

internal sealed partial class TheaterReportWidget : Control
{
    private readonly Font font;
    private TenDayCampaignResult? res;
    private ScheduleSolution? sched;
    private readonly string[] techLines;

    public TheaterReportWidget(Font font)
    {
        this.font = font;
        // Precompute exact GDD 02 reference duels from MilitaryEngine (single source of truth).
        var stdG = MilitaryEngine.SimulateDuel(new("MG"), new("EG"));
        var stdA = MilitaryEngine.SimulateDuel(new("MA"), new("EA"));
        var stdS = MilitaryEngine.SimulateDuel(new("MS"), new("ES"));
        var dense = MilitaryEngine.SimulateDuel(new("MG", Obstruction: 40), new("LG", Count: 3, Prepared: true));
        var denseSup = MilitaryEngine.SimulateDuel(new("MG", Obstruction: 40, Support: 20), new("LG", Count: 3, Prepared: true));
        var waves3 = MilitaryEngine.SimulateRotations("LG", 3, 3);

        techLines =
        [
            $"1v1 代差对照：陆 {stdG.Days[0].LeftPower}:{stdG.Days[0].RightPower} · 空 {stdA.Days[0].LeftPower}:{stdA.Days[0].RightPower} · 海 {stdS.Days[0].LeftPower}:{stdS.Days[0].RightPower}（均 1 日压倒）",
            $"1v3 密集防区：无支援 {dense.Days.Length} 日双方耗尽 → 获联合作战支援 {denseSup.Days.Length} 日大胜（余组织 {denseSup.FinalLeftOrg}）",
            $"1v9 连续三波：无换防连退前 2 波，第 3 波第 {waves3[^1].DaysFought} 日组织降至 {waves3[^1].ModernOrg}（需第 7 日轮换）"
        ];
    }

    public void SetResult(TenDayCampaignResult result, ScheduleSolution schedule)
    {
        res = result;
        sched = schedule;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (res == null || sched == null) return;

        float rowH = 44f;
        for (int i = 0; i < res.Theaters.Length; i++)
        {
            var t = res.Theaters[i];
            float y = i * rowH;
            var box = new Rect2(0, y, Size.X, rowH - 5f);
            DrawRect(box, t.Held ? new Color("dfece3") : new Color("f4dfd6"));
            DrawRect(box, t.Held ? new Color("257a62") : ThemeTokens.Vermilion, false, 1f);

            DrawString(font, new Vector2(10, y + 17), t.TheaterName, HorizontalAlignment.Left, 210, 12, ThemeTokens.PaperInk);
            DrawString(font, new Vector2(10, y + 33), $"击退波次 {t.WavesCleared}/{t.TotalWaves}  ·  耗油 {t.FuelUsed}  ·  工业品 {t.GoodsUsed}",
                HorizontalAlignment.Left, 240, 10, ThemeTokens.PaperMuted);

            // Org & Condition bars
            DrawString(font, new Vector2(258, y + 15), $"组织 {t.FinalOrg}", HorizontalAlignment.Left, 56, 10, ThemeTokens.PaperInk);
            DrawRect(new Rect2(314, y + 7, 56, 7), new Color("d6c8a8"));
            DrawRect(new Rect2(314, y + 7, 56 * t.FinalOrg / 100f, 7), t.FinalOrg >= 30 ? new Color("257a62") : ThemeTokens.Vermilion);

            DrawString(font, new Vector2(258, y + 31), $"完好 {t.FinalCondition}", HorizontalAlignment.Left, 56, 10, ThemeTokens.PaperInk);
            DrawRect(new Rect2(314, y + 23, 56, 7), new Color("d6c8a8"));
            DrawRect(new Rect2(314, y + 23, 56 * t.FinalCondition / 100f, 7), new Color("c18c3c"));

            // Seal
            var seal = new Rect2(380, y + 9, 54, 21);
            DrawRect(seal, t.Held ? new Color("257a62") : ThemeTokens.Vermilion);
            DrawString(font, seal.Position + new Vector2(0, 15), t.Held ? "守住" : "失守", HorizontalAlignment.Center, 54, 11, ThemeTokens.PaperLight);
        }

        // Divider + Tech-gap telemetry block
        float ty = 138f;
        DrawLine(new(0, ty), new(Size.X, ty), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, ty + 16), $"多线排期：{sched.CompletedCount}/{sched.TotalJobs} 项履约（油 {sched.FuelCost:N0} / 工业品 {sched.GoodsCost:N0}）",
            HorizontalAlignment.Left, Size.X, 11, sched.CompletedCount == sched.TotalJobs ? new Color("1f6b56") : ThemeTokens.Vermilion);

        for (int i = 0; i < techLines.Length; i++)
            DrawString(font, new Vector2(0, ty + 36 + i * 20), "• " + techLines[i], HorizontalAlignment.Left, Size.X, 10, ThemeTokens.PaperInk);
    }
}
