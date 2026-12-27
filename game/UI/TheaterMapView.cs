using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Stage 07 (S7-A) P1 East Asia 12-Land + 3-Sea Interactive Strategic Map,
/// Multi-Hop Earliest-Arrival Pathfinding, Regional Power Grids, and Port Contention Console.
/// </summary>
public sealed partial class TheaterMapView : Panel
{
    private readonly Font font;
    private readonly TheaterTopology topology;
    private CampaignSession? session;

    private string draftFrom = "IND";
    private string draftTo = "EC";
    private readonly HashSet<string> draftBlocked = new(StringComparer.Ordinal);
    private readonly HashSet<string> draftClosed = new(StringComparer.Ordinal);
    private Dictionary<string, string> draftDeployments = TheaterDirective.DefaultDeployments();
    private string selectedZoneId = "EC";

    private readonly Label headerMeta;
    private readonly TheaterCanvasWidget canvas;
    private readonly TheaterSheetWidget sheetWidget;
    private readonly Label briefingLabel;
    private readonly Label statusLabel;

    private readonly Button btnBlkYS, btnBlkES, btnBlkSS;
    private readonly Button btnS1YS, btnS1ES, btnG3NE;
    private readonly Button btnCommit;

    public event Action<TheaterDirective>? TheaterCommitted;
    public event Action? CloseRequested;

    public TheaterMapView(Font font, TheaterTopology topology, Texture2D terrain, Texture2D baihuPortrait, Texture2D jingweiPortrait)
    {
        this.font = font;
        this.topology = topology;

        Position = new(245, 118);
        Size = new(1130, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        ThemeTokens.MakeLabel(this, "战略地理总图  /  12 陆区 · 3 海区 · 27 廊道", 22, 12, 340, 18, 11, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "东亚十五区战略地图与多跳寻路", 22, 30, 360, 30, 22, ThemeTokens.PaperLight, font);
        headerMeta = ThemeTokens.MakeLabel(this, "", 380, 36, 688, 22, 12, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 1080, 16, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // Left interactive 15-zone strategic canvas
        var mapFrame = new Panel { Position = new(22, 68), Size = new(636, 496) };
        mapFrame.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("081b1f"), ThemeTokens.Brass, 6, 1));
        AddChild(mapFrame);

        canvas = new TheaterCanvasWidget(font, topology, terrain) { Position = new(2, 2), Size = new(632, 492) };
        canvas.ZoneClicked += OnZoneClicked;
        canvas.ZoneRightClicked += OnZoneRightClicked;
        mapFrame.AddChild(canvas);

        // Right controls + archival sheet
        var right = new Panel { Position = new(670, 68), Size = new(438, 496) };
        right.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b30"), ThemeTokens.BrassLine, 6, 1));
        AddChild(right);

        ThemeTokens.MakeLabel(right, "典型多跳情景快选（也可左键点图设终点 / 右键封锁海区）", 12, 8, 414, 18, 10, ThemeTokens.Gold, font);
        ThemeTokens.MakeButton(right, "南洋直航", 12, 30, 98, 24, 11, font, () => { draftFrom = "IND"; draftTo = "EC"; draftBlocked.Clear(); draftClosed.Clear(); RefreshView(); });
        ThemeTokens.MakeButton(right, "东海封锁绕行", 116, 30, 102, 24, 11, font, () => { draftFrom = "IND"; draftTo = "EC"; draftBlocked.Clear(); draftBlocked.Add("ES"); RefreshView(); });
        ThemeTokens.MakeButton(right, "西北能源东调", 224, 30, 100, 24, 11, font, () => { draftFrom = "NW"; draftTo = "EC"; draftBlocked.Clear(); RefreshView(); });
        ThemeTokens.MakeButton(right, "东北陆路协防", 330, 30, 96, 24, 11, font, () => { draftFrom = "NE"; draftTo = "CC"; draftBlocked.Clear(); RefreshView(); });

        ThemeTokens.MakeLabel(right, "海区封锁演练", 12, 62, 82, 24, 11, ThemeTokens.Dim, font);
        btnBlkYS = ThemeTokens.MakeButton(right, "封锁黄海", 98, 62, 104, 24, 11, font, () => ToggleBlock("YS"));
        btnBlkES = ThemeTokens.MakeButton(right, "封锁东海", 208, 62, 104, 24, 11, font, () => ToggleBlock("ES"));
        btnBlkSS = ThemeTokens.MakeButton(right, "封锁南海", 318, 62, 108, 24, 11, font, () => ToggleBlock("SS"));

        ThemeTokens.MakeLabel(right, "编队跨区调防", 12, 94, 82, 24, 11, ThemeTokens.Dim, font);
        btnS1YS = ThemeTokens.MakeButton(right, "S1进驻黄海", 98, 94, 104, 24, 10, font, () => { draftDeployments["S1"] = "YS"; RefreshView(); });
        btnS1ES = ThemeTokens.MakeButton(right, "S1扼守东海", 208, 94, 104, 24, 10, font, () => { draftDeployments["S1"] = "ES"; RefreshView(); });
        btnG3NE = ThemeTokens.MakeButton(right, "G3北援东北", 318, 94, 108, 24, 10, font, () => { draftDeployments["G3"] = draftDeployments["G3"] == "NE" ? "CC" : "NE"; RefreshView(); });

        var sheet = new Panel { Position = new(12, 128), Size = new(414, 356) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 8));
        right.AddChild(sheet);
        sheetWidget = new TheaterSheetWidget(font) { Position = new(12, 8), Size = new(390, 340) };
        sheet.AddChild(sheetWidget);

        // Bottom row
        var bBox = new Panel { Position = new(22, 574), Size = new(744, 64) };
        bBox.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("113137"), ThemeTokens.BrassLine, 6, 1));
        AddChild(bBox);
        var bFace = new CirclePortrait { Position = new(10, 8), Size = new(48, 48), RimColor = ThemeTokens.Gold, RimWidth = 1.8f };
        bFace.SetTexture(baihuPortrait);
        bBox.AddChild(bFace);
        var jFace = new CirclePortrait { Position = new(64, 8), Size = new(48, 48), RimColor = ThemeTokens.Mint, RimWidth = 1.8f };
        jFace.SetTexture(jingweiPortrait);
        bBox.AddChild(jFace);
        ThemeTokens.MakeLabel(bBox, "白虎（战区）· 精卫（电网与物流）联合研判", 122, 6, 300, 18, 11, ThemeTokens.Gold, font);
        briefingLabel = ThemeTokens.MakeLabel(bBox, "", 122, 24, 610, 36, 11, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        btnCommit = ThemeTokens.MakeButton(this, "签发东亚战区部署方案", 778, 574, 330, 38, 14, font, CommitOrder, primary: true);
        statusLabel = ThemeTokens.MakeLabel(this, "", 778, 616, 330, 20, 11, ThemeTokens.Mint, font, HorizontalAlignment.Center);
    }

    public void Bind(CampaignSession session)
    {
        this.session = session;
        var d = session.TheaterDirective;
        draftFrom = d.QueryFrom;
        draftTo = d.QueryTo;
        draftBlocked.Clear();
        if (d.BlockedZones != null) foreach (var z in d.BlockedZones) draftBlocked.Add(z);
        draftClosed.Clear();
        if (d.ClosedCorridors != null) foreach (var c in d.ClosedCorridors) draftClosed.Add(c);
        draftDeployments = new Dictionary<string, string>(d.EffectiveDeployments, StringComparer.Ordinal);
        RefreshView();
    }

    public void SetDemoScenario(string from, string to, params string[] blockedZones)
    {
        draftFrom = from;
        draftTo = to;
        draftBlocked.Clear();
        foreach (var b in blockedZones) draftBlocked.Add(b);
        RefreshView();
    }

    private void ToggleBlock(string seaId)
    {
        if (!draftBlocked.Add(seaId)) draftBlocked.Remove(seaId);
        RefreshView();
    }

    private void OnZoneClicked(string zoneId)
    {
        selectedZoneId = zoneId;
        var z = topology.Zone(zoneId);
        if (z.Sea)
            ToggleBlock(zoneId);
        else if (zoneId != draftFrom)
        {
            draftTo = zoneId;
            RefreshView();
        }
    }

    private void OnZoneRightClicked(string zoneId)
    {
        var z = topology.Zone(zoneId);
        if (z.Sea) ToggleBlock(zoneId);
        else if (zoneId != draftTo)
        {
            draftFrom = zoneId;
            RefreshView();
        }
    }

    private TheaterDirective BuildDraft() => new(
        draftFrom,
        draftTo,
        draftBlocked.Order(StringComparer.Ordinal).ToArray(),
        draftClosed.Order(StringComparer.Ordinal).ToArray(),
        new Dictionary<string, string>(draftDeployments, StringComparer.Ordinal));

    private void CommitOrder()
    {
        if (session == null || (session.World.Complete && session.GrandCampaign is not { Active: true })) return;
        TheaterCommitted?.Invoke(BuildDraft());
    }

    private void RefreshView()
    {
        if (session == null) return;
        var draft = BuildDraft();
        var snap = TheaterMapEngine.EvaluateSession(session, topology, draft);

        int maxFlow = snap.NetworkFlow?.TotalMaxCapacity ?? snap.ActiveRoute.BottleneckCapacity;
        headerMeta.Text = snap.ActiveRoute.Reachable
            ? $"主通道 {draftFrom}→{draftTo}：{snap.ActiveRoute.TotalDays}天 · 单线 {snap.ActiveRoute.BottleneckCapacity:N0} · 多路总运力 {maxFlow:N0}/日 · 封锁 {draftBlocked.Count} 海区"
            : $"主通道 {draftFrom}→{draftTo}：当前已被完全切断（封锁 {draftBlocked.Count} 海区）";
        headerMeta.AddThemeColorOverride("font_color",
            !snap.ActiveRoute.Reachable ? ThemeTokens.Alert : snap.ActiveRoute.TotalDays > snap.UnblockedBaselineRoute.TotalDays ? ThemeTokens.Amber : ThemeTokens.Mint);

        ThemeTokens.StyleButton(btnBlkYS, draftBlocked.Contains("YS"), danger: draftBlocked.Contains("YS"));
        ThemeTokens.StyleButton(btnBlkES, draftBlocked.Contains("ES"), danger: draftBlocked.Contains("ES"));
        ThemeTokens.StyleButton(btnBlkSS, draftBlocked.Contains("SS"), danger: draftBlocked.Contains("SS"));
        ThemeTokens.StyleButton(btnS1YS, draftDeployments.GetValueOrDefault("S1") == "YS");
        ThemeTokens.StyleButton(btnS1ES, draftDeployments.GetValueOrDefault("S1") == "ES");
        ThemeTokens.StyleButton(btnG3NE, draftDeployments.GetValueOrDefault("G3") == "NE");

        canvas.SetSnapshot(snap, selectedZoneId);
        sheetWidget.SetSnapshot(snap);
        briefingLabel.Text = snap.StrategicBriefing;

        bool locked = session.World.Complete && session.GrandCampaign is not { Active: true };
        btnCommit.Disabled = locked;
        statusLabel.Text = $"当前生效：{session.TheaterDirective.QueryFrom} → {session.TheaterDirective.QueryTo} · 封锁 {(session.TheaterDirective.BlockedZones?.Length ?? 0)} 海区";
    }
}

internal sealed partial class TheaterCanvasWidget : Control
{
    private readonly Font font;
    private readonly TheaterTopology map;
    private readonly Texture2D terrain;
    private TheaterSnapshot? snap;
    private string selectedId = "EC";
    private float flowPhase;

    public event Action<string>? ZoneClicked;
    public event Action<string>? ZoneRightClicked;
    public event Action<string>? ZoneHovered;

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || snap?.ActiveRoute.Reachable != true) return;
        flowPhase += (float)delta * 0.72f;
        QueueRedraw();
    }

    public TheaterCanvasWidget(Font font, TheaterTopology map, Texture2D terrain)
    {
        this.font = font;
        this.map = map;
        this.terrain = terrain;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public void SetSnapshot(TheaterSnapshot snapshot, string selectedZone)
    {
        snap = snapshot;
        selectedId = selectedZone;
        QueueRedraw();
    }

    private Vector2 Pos(TheaterZone z) => new((float)z.X * Size.X, (float)z.Y * Size.Y);

    private static string ShortZoneLabel(string id, string fullName) => id switch
    {
        "SEA" => "南洋",
        "IND" => "荷油",
        "FE" => "远东",
        "KOR" => "朝鲜",
        "JP" => "日本",
        "YS" => "黄海",
        "ES" => "东海",
        "SS" => "南海",
        "NE" => "东北",
        "NC" => "华北",
        "NW" => "西北",
        "EC" => "华东",
        "CC" => "华中",
        "SW" => "西南",
        "SC" => "华南",
        _ => fullName.Length >= 2 ? fullName[..2] : fullName
    };

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { Pressed: true } mb)
        {
            string? hit = null;
            float best = 30f;
            foreach (var z in map.Zones)
            {
                float d = Pos(z).DistanceTo(mb.Position);
                if (d < best) { best = d; hit = z.Id; }
            }
            if (hit != null)
            {
                if (mb.ButtonIndex == MouseButton.Left) ZoneClicked?.Invoke(hit);
                else if (mb.ButtonIndex == MouseButton.Right) ZoneRightClicked?.Invoke(hit);
                AcceptEvent();
            }
        }
        else if (ev is InputEventMouseMotion mm)
        {
            string? hit = null;
            float best = 28f;
            foreach (var z in map.Zones)
            {
                float d = Pos(z).DistanceTo(mm.Position);
                if (d < best) { best = d; hit = z.Id; }
            }
            if (hit != null)
            {
                var z = map.Zone(hit);
                string kind = z.Sea ? "战略海区" : z.Owner == "CHN" ? "中国战区" : $"海外 ({z.Owner})";
                TooltipText = $"{z.Name} [{z.Id}] · {kind}\n枢纽：{z.Hub}\n电网：{z.GridSupply} / 需求 {z.GridDemand} · 港容：{z.PortCapacity:N0}\n左键设为终点 · 右键切换封锁";
                ZoneHovered?.Invoke(hit);
            }
            else
            {
                TooltipText = "";
            }
        }
    }

    public override void _Draw()
    {
        // Aspect-preserving cover crop for 16:9 terrain.png inside 632x492 canvas (no horizontal squashing!)
        float texAspect = terrain.GetWidth() / (float)Math.Max(1, terrain.GetHeight());
        float viewAspect = Size.X / MathF.Max(1f, Size.Y);
        Rect2 srcRect;
        if (texAspect > viewAspect)
        {
            float cropW = terrain.GetHeight() * viewAspect;
            srcRect = new Rect2((terrain.GetWidth() - cropW) * 0.5f, 0, cropW, terrain.GetHeight());
        }
        else
        {
            float cropH = terrain.GetWidth() / viewAspect;
            srcRect = new Rect2(0, (terrain.GetHeight() - cropH) * 0.5f, terrain.GetWidth(), cropH);
        }
        DrawTextureRectRegion(terrain, new Rect2(Vector2.Zero, Size), srcRect);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("071f2782"));

        var blocked = new HashSet<string>(snap?.Directive.BlockedZones ?? [], StringComparer.Ordinal);
        var closed = new HashSet<string>(snap?.Directive.ClosedCorridors ?? [], StringComparer.Ordinal);
        var activeHopIds = new HashSet<string>(snap?.ActiveRoute.Hops.Select(h => h.CorridorId) ?? [], StringComparer.Ordinal);

        // 1. Draw all 27 corridors
        foreach (var c in map.Corridors)
        {
            var a = Pos(map.Zone(c.From));
            var b = Pos(map.Zone(c.To));
            bool isBlocked = closed.Contains(c.Id) || blocked.Contains(c.From) || blocked.Contains(c.To);
            bool onPath = activeHopIds.Contains(c.Id);

            Color col = isBlocked ? new Color("ef7e6288")
                : onPath ? ThemeTokens.GoldBright
                : c.Sea ? new Color("86c5da66")
                : new Color("e2dec888");
            float w = onPath ? 4.2f : c.Sea ? 1.8f : 2.2f;

            if (onPath)
                DrawLine(a, b, new Color(ThemeTokens.Gold.R, ThemeTokens.Gold.G, ThemeTokens.Gold.B, 0.35f), 9.5f, true);

            if (c.Sea || isBlocked)
            {
                int steps = 12;
                for (int i = 0; i < steps; i += 2)
                {
                    var p0 = a.Lerp(b, i / (float)steps);
                    var p1 = a.Lerp(b, MathF.Min(1f, (i + 1.15f) / steps));
                    DrawLine(p0, p1, col, w, true);
                }
            }
            else
            {
                DrawLine(a, b, new Color("061518cc"), w + 2.2f, true);
                DrawLine(a, b, col, w, true);
            }
        }

        // 2. Directional chevrons & animated logistics pulses along active multi-hop route
        if (snap?.ActiveRoute.Reachable == true)
        {
            foreach (var hop in snap.ActiveRoute.Hops)
            {
                var a = Pos(map.Zone(hop.FromId));
                var b = Pos(map.Zone(hop.ToId));
                var mid = a.Lerp(b, 0.54f);
                var dir = (b - a).Normalized();
                var nrm = new Vector2(-dir.Y, dir.X);
                DrawColoredPolygon([mid + dir * 7f, mid - dir * 5f + nrm * 5f, mid - dir * 5f - nrm * 5f], ThemeTokens.GoldBright);

                float tPulse = flowPhase % 1f;
                var dotPos = a.Lerp(b, tPulse);
                DrawCircle(dotPos, 5.2f, new Color(ThemeTokens.GoldBright.R, ThemeTokens.GoldBright.G, ThemeTokens.GoldBright.B, 0.35f));
                DrawCircle(dotPos, 2.8f, ThemeTokens.PaperLight);
            }
        }

        // 3. Draw all 15 zones (12 Land + 3 Sea) with stationed modern units
        var deployByZone = (snap?.Deployments ?? TheaterDirective.DefaultDeployments())
            .GroupBy(kv => kv.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);

        foreach (var z in map.Zones)
        {
            var p = Pos(z);
            bool isFrom = snap?.Directive.QueryFrom == z.Id;
            bool isTo = snap?.Directive.QueryTo == z.Id;
            bool isBlk = blocked.Contains(z.Id);
            bool isSel = selectedId == z.Id;

            if (z.Sea)
            {
                float r = 20f;
                Color fill = isBlk ? new Color("5a1f18eb") : new Color("0f3b49e0");
                Color rim = isBlk ? ThemeTokens.Alert : ThemeTokens.Mint;
                DrawCircle(p, r, fill);
                DrawArc(p, r, 0, MathF.Tau, 8, rim, isBlk ? 2.4f : 1.5f, true);
                DrawString(font, p + new Vector2(-22, 4), z.Id, HorizontalAlignment.Center, 44, 11, rim);
                string sub = isBlk ? "封锁" : ShortZoneLabel(z.Id, z.Name);
                var tag = new Rect2(p + new Vector2(-24, r + 3), new Vector2(48, 16));
                DrawRect(tag, isBlk ? new Color("5a1f18ee") : new Color("0a2024e0"));
                DrawString(font, tag.Position + new Vector2(0, 12), sub, HorizontalAlignment.Center, 48, 10, isBlk ? ThemeTokens.Alert : ThemeTokens.Foreground);
            }
            else
            {
                bool isChn = z.Owner == "CHN";
                float r = isFrom || isTo ? 17f : isChn ? 15f : 13f;
                Color fill = isFrom ? ThemeTokens.Gold : isTo ? ThemeTokens.Mint : isChn ? new Color("154942") : new Color("2d2b38");
                Color rim = isFrom || isTo || isSel ? ThemeTokens.PaperLight : isChn ? ThemeTokens.Gold : ThemeTokens.Amber;
                if (isFrom || isTo)
                    DrawArc(p, r + 5f, 0, MathF.Tau, 24, isFrom ? ThemeTokens.GoldBright : ThemeTokens.Mint, 1.8f, true);
                DrawCircle(p, r, fill);
                DrawArc(p, r, 0, MathF.Tau, 24, rim, 1.6f, true);
                DrawString(font, p + new Vector2(-18, 4), z.Id, HorizontalAlignment.Center, 36, 10,
                    isFrom || isTo ? ThemeTokens.Ink : ThemeTokens.PaperLight);

                string shortNm = ShortZoneLabel(z.Id, z.Name);
                string label = isChn ? shortNm : $"{shortNm}({z.Owner})";
                float lw = isChn ? 46f : 72f;
                var plate = new Rect2(p + new Vector2(-lw * 0.5f, r + 3), new Vector2(lw, 17));
                DrawRect(plate, new Color("081b1fea"));
                DrawRect(plate, new Color(rim.R, rim.G, rim.B, 0.55f), false, 1f);
                DrawString(font, plate.Position + new Vector2(0, 12), label, HorizontalAlignment.Center, lw, 10, ThemeTokens.Foreground);
            }

            // Stationed modern formations pill above the zone!
            if (deployByZone.TryGetValue(z.Id, out var units) && units.Length > 0)
            {
                string uText = string.Join("·", units);
                float uw = MathF.Max(34f, uText.Length * 8f + 12f);
                var uBox = new Rect2(p + new Vector2(-uw * 0.5f, -33), new Vector2(uw, 16));
                DrawRect(uBox, new Color("1a4c44f2"));
                DrawRect(uBox, ThemeTokens.Gold, false, 1f);
                DrawString(font, uBox.Position + new Vector2(0, 12), uText, HorizontalAlignment.Center, uw, 9, ThemeTokens.GoldBright);
            }
        }

        // Legend pill at top-left
        var leg = new Rect2(10, 10, 274, 24);
        DrawRect(leg, new Color("07171ae8"));
        DrawRect(leg, ThemeTokens.BrassLine, false, 1f);
        DrawString(font, new Vector2(18, 26), "金线=最早到达路径  ·  青标=驻防编队  ·  红虚线=封锁", HorizontalAlignment.Left, 260, 10, ThemeTokens.Foreground);
    }
}

internal sealed partial class TheaterSheetWidget(Font font) : Control
{
    private TheaterSnapshot? snap;
    public void SetSnapshot(TheaterSnapshot s) { snap = s; QueueRedraw(); }

    public override void _Draw()
    {
        if (snap == null) return;
        var r = snap.ActiveRoute;

        // Section 1: Multi-hop pathfinding readout
        DrawString(font, new Vector2(0, 14), $"最早到达路径：{snap.Topology.Zone(r.FromId).Name} → {snap.Topology.Zone(r.ToId).Name}",
            HorizontalAlignment.Left, Size.X, 12, ThemeTokens.PaperInk);
        DrawLine(new(0, 21), new(Size.X, 21), ThemeTokens.PaperRule, 1f);

        if (!r.Reachable)
        {
            DrawRect(new Rect2(0, 28, Size.X, 52), new Color("f4dfd6"));
            DrawRect(new Rect2(0, 28, Size.X, 52), ThemeTokens.Vermilion, false, 1f);
            DrawString(font, new Vector2(10, 52), "当前封锁导致无可达路径！请解除海区封锁或改选陆路起点。", HorizontalAlignment.Left, Size.X - 20, 11, ThemeTokens.Vermilion);
        }
        else
        {
            int delta = r.TotalDays - snap.UnblockedBaselineRoute.TotalDays;
            string flowTxt = snap.NetworkFlow is { Reachable: true } nf
                ? $" · 并行 {nf.TotalMaxCapacity:N0}/日({nf.ActiveCorridorCount}廊)"
                : "";
            DrawString(font, new Vector2(0, 38),
                delta > 0
                    ? $"改道 {r.TotalDays}天(+{delta}) · 单线 {r.BottleneckCapacity:N0}{flowTxt}"
                    : $"最优 {r.TotalDays}天 · 单线 {r.BottleneckCapacity:N0}{flowTxt}",
                HorizontalAlignment.Left, Size.X, 11, delta > 0 ? ThemeTokens.Vermilion : new Color("1f6b56"));

            for (int i = 0; i < Math.Min(r.Hops.Length, 5); i++)
            {
                var h = r.Hops[i];
                float y = 48f + i * 17f;
                DrawString(font, new Vector2(4, y + 12), $"{i + 1}. {h.FromId}→{h.ToId}  {h.CorridorName}", HorizontalAlignment.Left, 240, 10, ThemeTokens.PaperInk);
                DrawString(font, new Vector2(246, y + 12), $"{(h.Sea ? "海" : "铁")} {h.Days}天 · {h.Capacity:N0}/日",
                    HorizontalAlignment.Right, Size.X - 250, 10, h.Sea ? new Color("1f6b56") : ThemeTokens.PaperMuted);
            }
        }

        // Section 2: 7 China Regional Power Grids
        float gy = 144f;
        DrawLine(new(0, gy), new(Size.X, gy), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, gy + 16), "全国 7 大区域电网（含西电东送跨区调剂）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        for (int i = 0; i < snap.ChinaGrids.Length; i++)
        {
            var g = snap.ChinaGrids[i];
            int col = i % 2;
            int row = i / 2;
            float gx = col * 198f;
            float y = gy + 24f + row * 21f;
            string tr = g.NetTransfer == 0 ? "" : g.NetTransfer > 0 ? $" +{g.NetTransfer}" : $" {g.NetTransfer}";
            DrawString(font, new Vector2(gx, y + 13), $"{g.ZoneName[..2]} 余{g.EffectiveMargin:+0;-0;0}{tr}",
                HorizontalAlignment.Left, 120, 10, ThemeTokens.PaperInk);
            DrawString(font, new Vector2(gx + 122, y + 13), g.StatusLabel, HorizontalAlignment.Left, 50, 10,
                g.StatusLabel == "偏紧" ? ThemeTokens.Vermilion : new Color("1f6b56"));
        }

        // Section 3: 4 Major Chinese Ports Berth Contention
        float py = 256f;
        DrawLine(new(0, py), new(Size.X, py), ThemeTokens.PaperRule, 1f);
        DrawString(font, new Vector2(0, py + 16), "四大核心港口泊位争用（军舰靠泊 + 燃油商船）", HorizontalAlignment.Left, Size.X, 11, ThemeTokens.PaperInk);
        for (int i = 0; i < snap.MajorPorts.Length; i++)
        {
            var p = snap.MajorPorts[i];
            float y = py + 24f + i * 16f;
            DrawString(font, new Vector2(0, y + 11), $"{p.PortName}", HorizontalAlignment.Left, 92, 10, ThemeTokens.PaperInk);
            DrawRect(new Rect2(96, y + 3, 152, 8), new Color("dfd3b5"));
            DrawRect(new Rect2(96, y + 3, 152 * Math.Clamp(p.UtilizationPercent / 100f, 0f, 1f), 8),
                p.Congested ? ThemeTokens.Vermilion : new Color("257a62"));
            DrawString(font, new Vector2(254, y + 11), $"{p.UtilizationPercent}% (军{p.NavalBerthUsed}/货{p.CargoDemand})",
                HorizontalAlignment.Left, 136, 10, p.Congested ? ThemeTokens.Vermilion : ThemeTokens.PaperMuted);
        }
    }
}
