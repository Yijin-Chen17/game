using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

public enum MapLens { Overview, Fuel, Grain, Risk, Diplomacy, Military }

public sealed record DraftMapPreview(bool Active, bool ViaFactory, int ExtraGrain, string ContractId, bool Escort, bool AllowRelief = false);

/// <summary>
/// Living cartographic strategy map with pan/zoom camera, map lenses, diegetic hub medallions,
/// animated Bezier logistics flows, and live draft-route previewing (Fagerholt & Lorentzon / Shneiderman).
/// </summary>
public sealed partial class MapCanvas : Control
{
    private Scenario scenario;
    private readonly Texture2D terrain;
    private readonly Font font;

    private CampaignSession? session;
    private MapLens lens = MapLens.Overview;
    private string selectedSite = "S";
    private string? selectedRoute;
    private string? hoveredSite;
    private string? hoveredRoute;
    private DraftMapPreview draftPreview = new(false, false, 0, "port", true);
    private bool isPlaying;

    // Camera state (world coordinates 0..1600 x 0..900)
    private Vector2 camCenter = new(800, 450);
    private Vector2 targetCenter = new(800, 450);
    private float camZoom = 1.0f;
    private float targetZoom = 1.0f;
    private bool dragging;
    private MouseButton dragButton = MouseButton.None;
    private Vector2 dragStart;
    private Vector2 dragStartCenter;
    private bool movedDuringDrag;

    private float animTime;
    private float redrawAccum;

    public event Action<string>? NodeSelected;
    public event Action<string>? RouteSelected;
    public event Action<string?, string?, Vector2>? ContextMenuRequested;
    public event Action<TooltipContent?, Vector2>? HoverTooltipChanged;

    public MapLens CurrentLens => lens;
    public float ZoomLevel => targetZoom;
    public bool AnimationsEnabled { get; set; } = true;

    public MapCanvas(Scenario scenario, Texture2D terrain, Font font)
    {
        this.scenario = scenario;
        this.terrain = terrain;
        this.font = font;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
    }

    public void UpdateScenario(Scenario nextScenario)
    {
        scenario = nextScenario;
        if (selectedRoute != null && !scenario.Routes.Any(r => r.Id == selectedRoute))
            selectedRoute = null;
        QueueRedraw();
    }

    public void BindState(CampaignSession session, string selectedSite, string? selectedRoute, MapLens lens,
        DraftMapPreview preview, bool isPlaying)
    {
        this.session = session;
        this.selectedSite = selectedSite;
        this.selectedRoute = selectedRoute;
        this.lens = lens;
        this.draftPreview = preview;
        this.isPlaying = isPlaying;
        QueueRedraw();
    }

    public void AdjustZoom(float delta) => AdjustZoomAt(delta, Size * 0.5f);

    public void AdjustZoomAt(float delta, Vector2 screenAnchor)
    {
        float nextZoom = Math.Clamp(targetZoom + delta, 1.0f, 1.85f);
        if (MathF.Abs(nextZoom - targetZoom) < 0.0001f) return;
        // Keep the geographic point under the cursor anchored during zoom (GDD 09 §5.1).
        Vector2 worldUnderCursor = (screenAnchor - Size * 0.5f) / targetZoom + targetCenter;
        targetZoom = nextZoom;
        targetCenter = worldUnderCursor - (screenAnchor - Size * 0.5f) / targetZoom;
        ClampTargetCenter();
    }

    public void PanWorld(Vector2 deltaWorld)
    {
        targetCenter += deltaWorld / targetZoom;
        ClampTargetCenter();
    }

    public void FocusRoute(string routeId)
    {
        var edge = scenario.Routes.Single(r => r.Id == routeId);
        var mid = SamplePolyline(RouteCurve(edge, 16), 0.5f);
        targetCenter = mid;
        if (targetZoom < 1.25f) targetZoom = 1.28f;
        ClampTargetCenter();
    }

    public void ResetCamera()
    {
        targetZoom = 1.0f;
        targetCenter = new Vector2(800, 450);
    }

    public void FocusSite(string siteId)
    {
        var site = scenario.Site(siteId);
        targetCenter = new Vector2((float)site.X * 1600, (float)site.Y * 900);
        if (targetZoom < 1.25f) targetZoom = 1.28f;
        ClampTargetCenter();
    }

    private void ClampTargetCenter()
    {
        float halfW = 800f / targetZoom;
        float halfH = 450f / targetZoom;
        targetCenter.X = Math.Clamp(targetCenter.X, halfW, 1600f - halfW);
        targetCenter.Y = Math.Clamp(targetCenter.Y, halfH, 900f - halfH);
    }

    private Vector2 WorldToScreen(Vector2 world) =>
        (world - camCenter) * camZoom + Size * 0.5f;

    private Vector2 ScreenToWorld(Vector2 screen) =>
        (screen - Size * 0.5f) / camZoom + camCenter;

    private static Vector2 SiteWorld(Site s) => new((float)s.X * 1600f, (float)s.Y * 900f);

    private Vector2[] RouteCurve(Route edge, int segments = 24)
    {
        var a = SiteWorld(scenario.Site(edge.From));
        var b = SiteWorld(scenario.Site(edge.To));
        Vector2 ctrl;
        if (edge.Relief)
        {
            if ((edge.From == "S" && edge.To == "A") || (edge.From == "A" && edge.To == "S"))
                ctrl = (a + b) * 0.5f + new Vector2(118, -196);
            else
            {
                var d = (b - a).Normalized();
                var perp = new Vector2(-d.Y, d.X);
                ctrl = (a + b) * 0.5f + perp * 86f;
            }
        }
        else
        {
            ctrl = edge.Id switch
            {
                "SA" => (a + b) * 0.5f + new Vector2(68, -112),
                "AF" => (a + b) * 0.5f + new Vector2(-36, 28),
                "FS" => (a + b) * 0.5f + new Vector2(-24, 34),
                "OS" => (a + b) * 0.5f + new Vector2(46, -18),
                _ => (a + b) * 0.5f
            };
        }
        var pts = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float inv = 1f - t;
            pts[i] = inv * inv * a + 2f * inv * t * ctrl + t * t * b;
        }
        return pts;
    }

    private Vector2[] ScreenCurve(Route edge, int segments = 24) =>
        RouteCurve(edge, segments).Select(WorldToScreen).ToArray();

    private static Vector2 SamplePolyline(Vector2[] pts, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float scaled = t * (pts.Length - 1);
        int idx = Math.Min((int)scaled, pts.Length - 2);
        return pts[idx].Lerp(pts[idx + 1], scaled - idx);
    }

    private static Vector2 SampleTangent(Vector2[] pts, float t)
    {
        float dt = 0.02f;
        var p0 = SamplePolyline(pts, MathF.Max(0, t - dt));
        var p1 = SamplePolyline(pts, MathF.Min(1, t + dt));
        var d = p1 - p0;
        return d.LengthSquared() > 0.0001f ? d.Normalized() : Vector2.Right;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (AnimationsEnabled)
            animTime += dt * (isPlaying ? 1.8f : 0.75f);
        float lerpAmt = 1f - MathF.Exp(-dt * 9.5f);
        bool moving = MathF.Abs(camZoom - targetZoom) > 0.0005f || camCenter.DistanceSquaredTo(targetCenter) > 0.25f;
        camZoom = Mathf.Lerp(camZoom, targetZoom, lerpAmt);
        camCenter = camCenter.Lerp(targetCenter, lerpAmt);

        // Throttle ambient redraws when paused and stationary (~15 FPS) to cut idle CPU usage
        if (moving || (AnimationsEnabled && (isPlaying || draftPreview.Active || hoveredSite != null || hoveredRoute != null)))
        {
            redrawAccum = 0f;
            QueueRedraw();
        }
        else if (AnimationsEnabled)
        {
            redrawAccum += dt;
            if (redrawAccum >= 0.065f)
            {
                redrawAccum = 0f;
                QueueRedraw();
            }
        }
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                AdjustZoomAt(0.14f, mb.Position);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                AdjustZoomAt(-0.14f, mb.Position);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    if (mb.DoubleClick)
                    {
                        var hitNode = HitTestNode(mb.Position);
                        var hitRoute = hitNode == null ? HitTestRoute(mb.Position) : null;
                        if (hitNode != null)
                        {
                            selectedSite = hitNode;
                            selectedRoute = null;
                            NodeSelected?.Invoke(hitNode);
                            FocusSite(hitNode);
                        }
                        else if (hitRoute != null)
                        {
                            selectedRoute = hitRoute;
                            RouteSelected?.Invoke(hitRoute);
                            FocusRoute(hitRoute);
                        }
                        else ResetCamera();
                        AcceptEvent();
                        return;
                    }
                    dragging = true;
                    dragButton = MouseButton.Left;
                    movedDuringDrag = false;
                    dragStart = mb.Position;
                    dragStartCenter = targetCenter;
                }
                else
                {
                    if (dragging && dragButton == MouseButton.Left && !movedDuringDrag)
                    {
                        var hitNode = HitTestNode(mb.Position);
                        var hitRoute = hitNode == null ? HitTestRoute(mb.Position) : null;
                        if (hitNode != null)
                        {
                            selectedSite = hitNode;
                            selectedRoute = null;
                            NodeSelected?.Invoke(hitNode);
                        }
                        else if (hitRoute != null)
                        {
                            selectedRoute = hitRoute;
                            RouteSelected?.Invoke(hitRoute);
                        }
                    }
                    dragging = false;
                    dragButton = MouseButton.None;
                }
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Right)
            {
                if (mb.Pressed)
                {
                    dragging = true;
                    dragButton = MouseButton.Right;
                    movedDuringDrag = false;
                    dragStart = mb.Position;
                    dragStartCenter = targetCenter;
                }
                else
                {
                    if (dragging && dragButton == MouseButton.Right && !movedDuringDrag)
                    {
                        var hitNode = HitTestNode(mb.Position);
                        var hitRoute = hitNode == null ? HitTestRoute(mb.Position) : null;
                        ContextMenuRequested?.Invoke(hitNode, hitRoute, mb.GlobalPosition);
                    }
                    dragging = false;
                    dragButton = MouseButton.None;
                }
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Middle)
            {
                dragging = mb.Pressed;
                dragButton = mb.Pressed ? MouseButton.Middle : MouseButton.None;
                movedDuringDrag = true;
                dragStart = mb.Position;
                dragStartCenter = targetCenter;
                AcceptEvent();
                return;
            }
        }
        else if (ev is InputEventMouseMotion mm)
        {
            if (dragging)
            {
                Vector2 diff = mm.Position - dragStart;
                if (diff.Length() > 5f)
                {
                    movedDuringDrag = true;
                    MouseDefaultCursorShape = CursorShape.Drag;
                }
                targetCenter = dragStartCenter - diff / camZoom;
                ClampTargetCenter();
                AcceptEvent();
                return;
            }

            string? node = HitTestNode(mm.Position);
            string? route = node == null ? HitTestRoute(mm.Position) : null;
            hoveredSite = node;
            hoveredRoute = route;
            MouseDefaultCursorShape = node != null || route != null ? CursorShape.PointingHand : CursorShape.Arrow;

            if (node != null)
                HoverTooltipChanged?.Invoke(BuildNodeTooltip(node), mm.GlobalPosition);
            else if (route != null)
                HoverTooltipChanged?.Invoke(BuildRouteTooltip(route), mm.GlobalPosition);
            else
                HoverTooltipChanged?.Invoke(null, mm.GlobalPosition);
        }
    }

    private string? HitTestNode(Vector2 screenPos)
    {
        float hitRadius = 38f * MathF.Sqrt(camZoom);
        string? best = null;
        float bestDist = hitRadius;
        foreach (var site in scenario.Nodes)
        {
            Vector2 sp = WorldToScreen(SiteWorld(site));
            float d = sp.DistanceTo(screenPos);
            if (d < bestDist)
            {
                bestDist = d;
                best = site.Id;
            }
        }
        return best;
    }

    private string? HitTestRoute(Vector2 screenPos)
    {
        string? best = null;
        float bestDist = 14f;
        foreach (var edge in scenario.Routes)
        {
            var pts = ScreenCurve(edge, 18);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var closest = Geometry2D.GetClosestPointToSegment(screenPos, pts[i], pts[i + 1]);
                float d = closest.DistanceTo(screenPos);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = edge.Id;
                }
            }
        }
        return best;
    }

    private TooltipContent BuildNodeTooltip(string id)
    {
        var site = scenario.Site(id);
        if (id == "O")
        {
            var eta = session?.World.ExpectedArrival is DateOnly d ? $"{d:MM月dd日}" : "尚未签约";
            return new TooltipContent(site.Name, "O · 境外合同供应港",
            [
                new("合同到港日", eta, ThemeTokens.Gold),
                new("卸货限额", $"{scenario.Edge("O", "S").Capacity:N0} 份/日"),
                new("资产归属", "卸货入库后计入国内", ThemeTokens.Dim)
            ], "双击可将镜头居中于该港口", IconKind.Ship);
        }

        var stock = session?.World.Stocks.SingleOrDefault(s => s.Id == id)
            ?? new Stock(id, site.Grain, site.Fuel, site.Goods, 0);
        int freeFuel = stock.Fuel - stock.Held;
        var lines = new List<TooltipLine>
        {
            new("仓内粮食", $"{stock.Grain:N0} 份", ThemeTokens.Mint),
            new("燃油实存", $"{stock.Fuel:N0} 份", ThemeTokens.Gold),
            new("其中硬预留", $"{stock.Held:N0} 份", stock.Held > 0 ? ThemeTokens.Amber : ThemeTokens.Dim),
            new("可调拨燃油", $"{freeFuel:N0} 份", freeFuel < 500 ? ThemeTokens.Alert : ThemeTokens.Mint),
            new("工业品存量", $"{stock.Goods:N0} 件")
        };
        if (id == "S")
            lines.Add(new("日基础交通", $"-{session?.World.Latest?.FuelDemand ?? (scenario.Rules.Refining + 100)} 份", ThemeTokens.Alert));
        if (id == "A")
            lines.Add(new("春耕目标", $"{scenario.Rules.FarmDemand:N0} 份 (D{scenario.Rules.SowDay}晨)", ThemeTokens.Amber));

        IconKind icon = id switch { "S" => IconKind.Anchor, "F" => IconKind.Factory, "A" => IconKind.Grain, _ => IconKind.Ship };
        return new TooltipContent(site.Name, $"{id} · 点击检视档案 / 双击聚焦", lines,
            id == "S" ? "主干铁路与港口库存直接影响春耕与全国交通。" : null, icon);
    }

    private TooltipContent BuildRouteTooltip(string routeId)
    {
        var edge = scenario.Routes.Single(r => r.Id == routeId);
        int inTransit = session?.World.InTransit.Where(b => (b.RouteId ?? scenario.Edge(b.From, b.To).Id) == routeId).Sum(b => b.Amount) ?? 0;
        bool isClosed = session?.ActivePolicy.Closed?.Contains(routeId) ?? false;
        string arrow = edge.Sea || edge.OneWay ? "→" : "↔";
        string kindLabel = edge.Relief ? $"扩展备用线 ({edge.SourcePack ?? "MOD"})" : edge.Sea ? "海运航线" : "铁路干线";
        var lines = new List<TooltipLine>
        {
            new("单向耗时", edge.Sea ? "按合同航期" : $"{edge.Days} 天", ThemeTokens.Gold),
            new(edge.Relief ? "备用日载量" : "共享日载量", $"{edge.Capacity:N0} 份/日", ThemeTokens.Mint),
            new("当前在途", $"{inTransit:N0} 份", inTransit > 0 ? ThemeTokens.Amber : ThemeTokens.Dim),
            new("通行状态", isClosed ? "已封闭" : edge.Relief && session?.World.Plan.AllowRelief != true ? "待启用分流" : "畅通",
                isClosed ? ThemeTokens.Alert : edge.Relief && session?.World.Plan.AllowRelief != true ? ThemeTokens.Amber : ThemeTokens.Mint)
        };
        if (edge.CargoFilter is Cargo cf)
            lines.Add(new("限定货种", cf == Cargo.Fuel ? "燃油专用" : cf == Cargo.Grain ? "粮食专用" : "工业品专用", ThemeTokens.Gold));
        string footer = edge.Relief
            ? "需在「调度工作台」启用「备用线分流」，方可在主线满载时分流油车。"
            : edge.Sea ? "海外物资完成卸货后方计入国内可用库存。" : "双向列车共用同一条物理载量池。";
        return new TooltipContent(edge.Name, $"{edge.From} {arrow} {edge.To} · {kindLabel}", lines, footer, edge.Sea ? IconKind.Ship : IconKind.Rail);
    }

    public override void _Draw()
    {
        // 1. Base geographic relief texture with camera transform
        Vector2 tl = WorldToScreen(Vector2.Zero);
        Vector2 br = WorldToScreen(new Vector2(1600, 900));
        DrawTextureRect(terrain, new Rect2(tl, br - tl), false);

        // 2. Atmospheric lens color grading (subtle cartographic tint)
        Color lensTint = lens switch
        {
            MapLens.Fuel => new Color("0b232a5c"),
            MapLens.Grain => new Color("15281e52"),
            MapLens.Risk => new Color("29181748"),
            MapLens.Diplomacy => new Color("111d2e58"),
            MapLens.Military => new Color("1e1a1252"),
            _ => new Color("071f2730")
        };
        DrawRect(new Rect2(Vector2.Zero, Size), lensTint);

        // 3. Subtle nautical graticule grid (diegetic chart authenticity)
        Color gridCol = new(0.84f, 0.78f, 0.62f, 0.08f);
        for (int gx = 160; gx < 1600; gx += 160)
        {
            var a = WorldToScreen(new(gx, 0));
            var b = WorldToScreen(new(gx, 900));
            DrawLine(a, b, gridCol, 1f);
        }
        for (int gy = 150; gy < 900; gy += 150)
        {
            var a = WorldToScreen(new(0, gy));
            var b = WorldToScreen(new(1600, gy));
            DrawLine(a, b, gridCol, 1f);
        }

        // 4. Subtle edge vignette to anchor the command table
        DrawRect(new Rect2(0, 0, Size.X, 110), new Color(0.02f, 0.08f, 0.09f, 0.42f));
        DrawRect(new Rect2(0, Size.Y - 120, Size.X, 120), new Color(0.02f, 0.08f, 0.09f, 0.50f));

        // 5. Ambient cartographic labels & subtle nautical wave lines
        DrawAmbientCurrents();
        DrawMapLabel("黄  海", new(970, 290), 22, new(0.76f, 0.90f, 0.89f, 0.36f));
        DrawMapLabel("东  海", new(1020, 520), 24, new(0.76f, 0.90f, 0.89f, 0.38f));
        DrawMapLabel("华 中", new(470, 480), 26, new(0.11f, 0.19f, 0.18f, 0.38f));
        DrawCompassRose(new Vector2(1174, 718));
        DrawLensLegendBadge();

        // 6. Routes (casing + track + animated flows)
        foreach (var edge in scenario.Routes)
        {
            DrawRoute(edge);
        }

        // 7. Draft preview ghost routes when editing in Dispatch Workbench
        if (draftPreview.Active)
        {
            DrawDraftPreviewOverlays();
        }

        // 8. Animated live shipments along curves
        DrawLiveShipments();

        // 9. Diegetic Brass Hub Medallions
        foreach (var site in scenario.Nodes)
        {
            DrawHubMedallion(site);
        }

        // 10. Stage 06 Diplomacy Map Lens: 7 Major Power reaction badges along East Asia chart perimeter
        if (lens == MapLens.Diplomacy && session != null)
        {
            DrawDiplomacyOverlay();
        }
        else if (lens == MapLens.Military && session != null)
        {
            DrawMilitaryOverlay();
        }
    }

    private void DrawMilitaryOverlay()
    {
        var mil = MilitaryEngine.EvaluateSession(session!);
        (string Id, Vector2 WorldPos)[] positions =
        [
            ("G1", new(690, 420)),
            ("G2", new(580, 210)),
            ("G3", new(460, 480)),
            ("A1", new(845, 360)),
            ("A2", new(545, 620)),
            ("S1", new(975, 480)),
            ("S2", new(940, 620))
        ];

        foreach (var (id, wPos) in positions)
        {
            var f = mil.Formations.Single(x => x.Id == id);
            var sp = WorldToScreen(wPos);
            Color col = f.BusyInCampaign ? ThemeTokens.Amber
                : f.Domain == MilitaryDomain.Ground ? ThemeTokens.Mint
                : f.Domain == MilitaryDomain.Air ? ThemeTokens.Gold
                : new Color("86c5da");
            var box = new Rect2(sp - new Vector2(64, 18), new Vector2(128, 36));
            DrawRect(new Rect2(box.Position + new Vector2(0, 3), box.Size), new Color(0, 0, 0, 0.45f));
            DrawRect(box, new Color("0a2024eb"));
            DrawRect(box, col, false, f.BusyInCampaign ? 1.8f : 1.2f);
            DrawString(font, box.Position + new Vector2(8, 15), $"{f.Id} · {f.Name}", HorizontalAlignment.Left, 112, 11, col);
            DrawString(font, box.Position + new Vector2(8, 30), f.BusyInCampaign ? "远洋护航占用" : $"组织{f.Org} 完好{f.Condition}", HorizontalAlignment.Left, 112, 10, ThemeTokens.Foreground);
        }
    }

    private void DrawDiplomacyOverlay()
    {
        var dip = DiplomacyEngine.EvaluateSession(session!);
        (string Code, Vector2 WorldPos)[] anchors =
        [
            ("SOV", new(580, 145)),
            ("JPN", new(1120, 320)),
            ("GBR", new(1090, 560)),
            ("USA", new(1150, 440)),
            ("FRA", new(450, 690)),
            ("GER", new(330, 230)),
            ("ITA", new(330, 355))
        ];

        foreach (var (code, wPos) in anchors)
        {
            var p = dip.Powers.Single(x => x.Code == code);
            var sp = WorldToScreen(wPos);
            Color accent = p.CoalitionEligible ? ThemeTokens.Alert
                : p.ActionLabel == "商谈合作" ? ThemeTokens.Mint
                : p.ActionLabel == "要求保证" ? ThemeTokens.Amber
                : ThemeTokens.Gold;
            var box = new Rect2(sp - new Vector2(68, 22), new Vector2(136, 44));
            DrawRect(new Rect2(box.Position + new Vector2(0, 3), box.Size), new Color(0, 0, 0, 0.48f));
            DrawRect(box, new Color("0a2024eb"));
            DrawRect(box, accent, false, p.CoalitionEligible ? 1.8f : 1.2f);
            DrawString(font, box.Position + new Vector2(8, 17), $"{p.Name} · {p.ActionLabel}", HorizontalAlignment.Left, 120, 12, accent);
            DrawString(font, box.Position + new Vector2(8, 35), $"A{p.Exposure.A} E{p.Exposure.E} M{p.Exposure.M} 票{p.Vote}", HorizontalAlignment.Left, 120, 10, ThemeTokens.Foreground);
        }
    }

    private void DrawMapLabel(string text, Vector2 worldPos, int size, Color color)
    {
        var sp = WorldToScreen(worldPos);
        DrawString(font, sp, text, HorizontalAlignment.Center, -1, (int)(size * MathF.Sqrt(camZoom)), color);
    }

    private void DrawRoute(Route edge)
    {
        var pts = ScreenCurve(edge);
        bool isDirectlySelected = selectedRoute == edge.Id;
        bool connectedToSite = selectedRoute == null && (edge.From == selectedSite || edge.To == selectedSite);
        bool selectedEdge = isDirectlySelected || connectedToSite;
        bool isHovered = hoveredRoute == edge.Id;
        bool closed = session?.ActivePolicy.Closed?.Contains(edge.Id) ?? false;
        int activeAmount = session?.World.InTransit.Where(b => (b.RouteId ?? scenario.Edge(b.From, b.To).Id) == edge.Id).Sum(b => b.Amount) ?? 0;
        bool reliefActive = edge.Relief && ((session?.World.Plan.AllowRelief ?? false) || (draftPreview.Active && draftPreview.AllowRelief));

        Color lineColor = closed
            ? ThemeTokens.Alert
            : edge.Relief
                ? (isDirectlySelected ? ThemeTokens.GoldBright : reliefActive ? ThemeTokens.Mint : new Color("8adab9aa"))
                : lens switch
                {
                    MapLens.Fuel => edge.Id is "SA" or "OS" ? ThemeTokens.Gold : new Color(0.65f, 0.72f, 0.68f, 0.45f),
                    MapLens.Grain => edge.Id is "AF" or "FS" or "SA" ? ThemeTokens.Mint : new Color(0.65f, 0.72f, 0.68f, 0.35f),
                    MapLens.Risk => edge.Id == "SA" || closed ? ThemeTokens.Alert : edge.Id == "OS" ? ThemeTokens.Amber : ThemeTokens.Dim,
                    _ => isDirectlySelected ? ThemeTokens.GoldBright : selectedEdge || isHovered ? ThemeTokens.Gold : edge.Sea ? ThemeTokens.Mint : new Color(0.84f, 0.87f, 0.80f, 0.82f)
                };

        // GDD 09 §4.3: Selected line outer warm halo 10-14px, inner core 4-6px
        float width = (isDirectlySelected ? 5.2f : selectedEdge || isHovered ? 4.0f : edge.Relief ? 3.2f : 2.6f) * MathF.Sqrt(camZoom);
        if (isDirectlySelected)
            DrawPolyline(pts, new Color(ThemeTokens.GoldBright.R, ThemeTokens.GoldBright.G, ThemeTokens.GoldBright.B, 0.36f), width + 9.0f, true);
        DrawPolyline(pts, new Color(0.04f, 0.12f, 0.14f, 0.88f), width + 4.8f, true);

        if (edge.Sea || edge.Relief)
        {
            float dashOffset = (animTime * (edge.Relief ? 16f : 22f)) % 24f;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                float segLen = a.DistanceTo(b);
                if (segLen < 0.01f) continue;
                Vector2 dir = (b - a) / segLen;
                float d = (i * 11f - dashOffset) % 24f;
                if (d < 0) d += 24f;
                if (d < 15f)
                    DrawLine(a, a + dir * MathF.Min(segLen, 15f - d * 0.15f), lineColor, width, true);
            }
        }
        else
        {
            if (selectedEdge || isHovered || activeAmount > 0)
                DrawPolyline(pts, new Color(1.0f, 0.94f, 0.76f, 0.28f), width + 2.4f, true);
            DrawPolyline(pts, lineColor, width, true);

            for (float t = 0.24f; t <= 0.78f; t += 0.18f)
            {
                var p = SamplePolyline(pts, t);
                var dir = SampleTangent(pts, t);
                var nrm = new Vector2(-dir.Y, dir.X);
                DrawLine(p - nrm * 4f, p + nrm * 4f, closed ? ThemeTokens.Alert : new Color(0.08f, 0.18f, 0.19f, 0.75f), closed ? 2.2f : 1.5f, true);
            }
        }

        // Compact floating route pill at midpoint (click-to-pick affordance)
        if (selectedEdge || isHovered || lens != MapLens.Overview || edge.Id is "SA" or "OS" || edge.Relief || closed)
        {
            var mid = SamplePolyline(pts, 0.5f);
            string tag = closed
                ? $"{edge.Name} · 已封闭"
                : edge.Relief
                    ? $"备用 · {edge.Capacity:N0}/日 · {edge.Days}天"
                    : edge.Id == "OS"
                        ? (session?.World.ExpectedArrival is DateOnly eta ? $"海路 · {eta:MM/dd}到" : "合同海路")
                        : $"{edge.Capacity:N0}/日 · {edge.Days}天";
            float pw = closed || edge.Relief ? 124f : 98f;
            float ph = 22f;
            var box = new Rect2(mid - new Vector2(pw * 0.5f, ph * 0.5f), new Vector2(pw, ph));
            DrawRect(box, closed ? new Color(0.42f, 0.12f, 0.10f, 0.94f) : isDirectlySelected ? ThemeTokens.Gold : edge.Relief ? new Color("103835ee") : new Color(0.06f, 0.17f, 0.19f, 0.92f));
            DrawRect(box, closed ? ThemeTokens.Alert : isDirectlySelected ? ThemeTokens.PaperLight : edge.Relief ? ThemeTokens.Mint : isHovered ? ThemeTokens.Gold : new Color(lineColor.R, lineColor.G, lineColor.B, 0.6f), false, isDirectlySelected ? 1.6f : 1f);
            DrawString(font, box.Position + new Vector2(0, 15), tag, HorizontalAlignment.Center, pw, 11,
                isDirectlySelected && !closed ? ThemeTokens.Ink : edge.Relief ? ThemeTokens.Mint : isHovered ? ThemeTokens.GoldBright : ThemeTokens.Foreground);
        }
    }

    private void DrawDraftPreviewOverlays()
    {
        float pulse = 0.55f + 0.45f * MathF.Sin(animTime * 4.5f);
        if (draftPreview.ViaFactory)
        {
            foreach (var id in new[] { "FS", "AF" })
            {
                var pts = ScreenCurve(scenario.Routes.Single(r => r.Id == id));
                DrawPolyline(pts, new Color(ThemeTokens.Amber.R, ThemeTokens.Amber.G, ThemeTokens.Amber.B, 0.75f * pulse), 6.5f, true);
            }
        }
        if (draftPreview.AllowRelief && scenario.HasReliefRoutes)
        {
            foreach (var relief in scenario.Routes.Where(r => r.Relief))
            {
                var rPts = ScreenCurve(relief);
                DrawPolyline(rPts, new Color(ThemeTokens.Mint.R, ThemeTokens.Mint.G, ThemeTokens.Mint.B, 0.62f * pulse), 7.0f, true);
            }
        }
        if (draftPreview.ExtraGrain > 0)
        {
            var pts = ScreenCurve(scenario.Routes.Single(r => r.Id == "SA"));
            bool relieved = draftPreview.AllowRelief && scenario.HasReliefRoutes;
            DrawPolyline(pts, new Color((relieved ? ThemeTokens.Mint : ThemeTokens.Alert).R, (relieved ? ThemeTokens.Mint : ThemeTokens.Alert).G, (relieved ? ThemeTokens.Mint : ThemeTokens.Alert).B, 0.65f * pulse), 7.5f, true);
            var anchor = SamplePolyline(pts, 0.24f) + new Vector2(88, -14);
            var warnBox = new Rect2(anchor - new Vector2(78, 12), new Vector2(156, 24));
            DrawRect(new Rect2(warnBox.Position + new Vector2(0, 2), warnBox.Size), new Color(0, 0, 0, 0.45f));
            DrawRect(warnBox, relieved ? new Color("12463cf0") : new Color(0.45f, 0.14f, 0.10f, 0.95f));
            DrawRect(warnBox, relieved ? ThemeTokens.Mint : ThemeTokens.Alert, false, 1.3f);
            DrawString(font, warnBox.Position + new Vector2(0, 16), relieved ? "备用线分流：可保春耕" : "草案预警：挤占油车载量", HorizontalAlignment.Center, 156, 11, ThemeTokens.PaperLight);
        }
    }

    private void DrawAmbientCurrents()
    {
        Color waveCol = new(0.74f, 0.90f, 0.89f, 0.12f);
        for (int i = 0; i < 4; i++)
        {
            float baseX = 950 + i * 72 + MathF.Sin(animTime * 0.6f + i) * 6f;
            float baseY = 340 + i * 86;
            var p0 = WorldToScreen(new(baseX, baseY));
            var p1 = WorldToScreen(new(baseX + 46, baseY + 6));
            DrawLine(p0, p1, waveCol, 1.2f, true);
        }
    }

    private void DrawCompassRose(Vector2 screenCenter)
    {
        float r = 34f;
        Color goldSoft = new(ThemeTokens.Brass.R, ThemeTokens.Brass.G, ThemeTokens.Brass.B, 0.38f);
        Color goldHi = new(ThemeTokens.GoldBright.R, ThemeTokens.GoldBright.G, ThemeTokens.GoldBright.B, 0.52f);
        DrawCircle(screenCenter, r + 4f, new Color(0.03f, 0.10f, 0.12f, 0.42f));
        DrawArc(screenCenter, r, 0, MathF.Tau, 32, goldSoft, 1.2f, true);
        DrawArc(screenCenter, r - 6f, 0, MathF.Tau, 24, new Color(goldSoft.R, goldSoft.G, goldSoft.B, 0.22f), 0.9f, true);
        float spin = MathF.Sin(animTime * 0.25f) * 0.03f;
        for (int i = 0; i < 4; i++)
        {
            float ang = i * MathF.PI * 0.5f - MathF.PI * 0.5f + spin;
            var dir = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
            var nrm = new Vector2(-dir.Y, dir.X);
            DrawColoredPolygon([screenCenter + dir * (r - 2f), screenCenter + nrm * 4.5f, screenCenter], i == 0 ? goldHi : goldSoft);
            DrawColoredPolygon([screenCenter + dir * (r - 2f), screenCenter - nrm * 4.5f, screenCenter], new Color(goldSoft.R, goldSoft.G, goldSoft.B, 0.20f));
        }
        DrawString(font, screenCenter + new Vector2(-10, -r - 6), "N", HorizontalAlignment.Center, 20, 11, goldHi);
    }

    private void DrawLensLegendBadge()
    {
        (string Title, Color Dot, string Detail) = lens switch
        {
            MapLens.Fuel => ("燃油图例", ThemeTokens.Gold, "金环：可调拨油 · 琥珀：硬预留"),
            MapLens.Grain => ("粮食图例", ThemeTokens.Mint, "青环：储粮占比 · 支线：口粮调运"),
            MapLens.Risk => ("风险图例", ThemeTokens.Alert, "红脉：高拥堵/封锁 · 琥珀：海运敞口"),
            MapLens.Diplomacy => ("外交图层", new Color("86c5da"), "七国徽章：A/E/M暴露与联署投票"),
            MapLens.Military => ("军务图层", ThemeTokens.Mint, "现役七支编队组织度与护航占用"),
            _ => ("综合海陆图", ThemeTokens.Brass, "点击节点检视 · 点击线路看时刻表")
        };
        var box = new Rect2(new Vector2(412, 756), new Vector2(262, 28));
        DrawRect(box, new Color(0.03f, 0.11f, 0.13f, 0.84f));
        DrawRect(box, new Color(ThemeTokens.Brass.R, ThemeTokens.Brass.G, ThemeTokens.Brass.B, 0.45f), false, 1f);
        DrawCircle(box.Position + new Vector2(12, 14), 4.5f, Dot);
        DrawString(font, box.Position + new Vector2(22, 18), $"{Title}  ·  {Detail}", HorizontalAlignment.Left, 232, 10, ThemeTokens.Foreground);
    }

    private void DrawLiveShipments()
    {
        if (session?.World.Latest is not { } report) return;
        foreach (var batch in report.Transit)
        {
            var edge = batch.RouteId != null ? scenario.RouteById(batch.RouteId) : scenario.Edge(batch.From, batch.To);
            var pts = ScreenCurve(edge);
            float baseT = (report.Day + 0.5f - batch.Departed) / MathF.Max(1f, batch.Due - batch.Departed);
            // Smooth sinusoidal breathing glide (eliminates sawtooth snapback!)
            float glide = (isPlaying ? 0.055f : 0.022f) * MathF.Sin(animTime * (isPlaying ? 1.8f : 1.2f) + batch.Id * 1.3f);
            float t = Math.Clamp(baseT + glide, 0.10f, 0.90f);
            if (edge.From != batch.From) t = 1f - t;

            var basePos = SamplePolyline(pts, t);
            var tangent = SampleTangent(pts, t);
            bool forward = edge.From == batch.From;
            var dir = tangent * (forward ? 1f : -1f);
            // GDD 09 §4.3: separate opposing directions on shared physical track so trains never overlap
            var normal = new Vector2(-tangent.Y, tangent.X);
            var pos = edge.Sea ? basePos : basePos + normal * (forward ? 8f : -8f);
            Color c = batch.Cargo switch { Cargo.Fuel => ThemeTokens.Gold, Cargo.Grain => ThemeTokens.Mint, _ => ThemeTokens.Amber };

            // Halo + medallion
            DrawCircle(pos, 15, new Color(c.R, c.G, c.B, 0.22f));
            DrawCircle(pos, 11, ThemeTokens.Ink);
            DrawArc(pos, 11, 0, MathF.Tau, 18, c, 2f, true);
            ThemeTokens.DrawIcon(this, batch.Imported ? IconKind.Ship : batch.Cargo == Cargo.Fuel ? IconKind.Fuel : IconKind.Grain,
                pos, 13, c, 1.6f);

            // Directional chevron tip
            var tip = pos + dir * 16f;
            var nrm = new Vector2(-dir.Y, dir.X);
            DrawColoredPolygon([tip, tip - dir * 6f + nrm * 4f, tip - dir * 6f - nrm * 4f], c);
        }
    }

    private void DrawHubMedallion(Site site)
    {
        var pos = WorldToScreen(SiteWorld(site));
        bool isSelected = selectedRoute == null && site.Id == selectedSite;
        bool isHovered = site.Id == hoveredSite;
        bool isPort = site.Id == "S";
        float baseR = isPort ? 27f : 23f;
        float r = baseR * (isHovered ? 1.09f : isSelected ? 1.05f : 1.0f);

        var stock = session?.World.Stocks.SingleOrDefault(s => s.Id == site.Id);
        int fuel = stock?.Fuel ?? site.Fuel;
        int held = stock?.Held ?? 0;
        int grain = stock?.Grain ?? site.Grain;
        bool hasShortage = site.Id == "S" && (session?.World.Latest?.FuelGap ?? 0) > 0;

        // Soft drop shadow
        DrawCircle(pos + new Vector2(0, 4), r + 3, new Color(0, 0, 0, 0.45f));

        // Animated selection/alert concentric halo
        if (isSelected || hasShortage)
        {
            float pulse = 0.55f + 0.45f * MathF.Sin(animTime * 3.8f);
            Color haloCol = hasShortage ? ThemeTokens.Alert : ThemeTokens.Gold;
            DrawArc(pos, r + 9f + pulse * 2.5f, 0, MathF.Tau, 32, new Color(haloCol.R, haloCol.G, haloCol.B, 0.55f * pulse), 1.8f, true);
        }

        // Outer enamel ring background
        DrawCircle(pos, r + 3f, ThemeTokens.DeepVoid);
        DrawCircle(pos, r, isSelected ? ThemeTokens.Gold : isPort ? new Color("1c494d") : ThemeTokens.InkCard);

        // Diegetic concentric stock ring directly on the map!
        if (site.Id != "O")
        {
            float cap = MathF.Max(1f, site.Id == "A" ? 3000f : 10000f);
            float fillRatio = Math.Clamp((lens == MapLens.Grain ? grain : fuel) / cap, 0f, 1f);
            float heldRatio = lens == MapLens.Grain ? 0f : Math.Clamp(held / cap, 0f, fillRatio);
            float arcR = r + 3.5f;
            float startAng = -MathF.PI * 0.5f;
            DrawArc(pos, arcR, 0, MathF.Tau, 32, new Color(1, 1, 1, 0.14f), 3.0f, true);
            if (fillRatio > 0.01f)
            {
                Color arcCol = lens == MapLens.Grain ? ThemeTokens.Mint : hasShortage ? ThemeTokens.Alert : ThemeTokens.Mint;
                DrawArc(pos, arcR, startAng, startAng + MathF.Tau * fillRatio, 32, arcCol, 3.0f, true);
            }
            if (heldRatio > 0.01f)
                DrawArc(pos, arcR, startAng, startAng + MathF.Tau * heldRatio, 24, ThemeTokens.Amber, 3.4f, true);
        }
        else
        {
            DrawArc(pos, r + 2.5f, 0, MathF.Tau, 28, ThemeTokens.Mint * new Color(1, 1, 1, 0.55f), 1.8f, true);
        }

        // Brass rim
        DrawArc(pos, r, 0, MathF.Tau, 32, isSelected ? ThemeTokens.PaperLight : ThemeTokens.Brass, 2.0f, true);

        // Crisp hub vector icon
        IconKind icon = site.Id switch
        {
            "S" => IconKind.Anchor,
            "F" => IconKind.Factory,
            "A" => IconKind.Grain,
            _ => IconKind.Ship
        };
        ThemeTokens.DrawIcon(this, icon, pos, r * 1.15f, isSelected ? ThemeTokens.Ink : ThemeTokens.GoldBright, 2.1f);

        // Crisp anchored nameplate pill (offset cleanly to avoid route lines)
        string metricSuffix = lens switch
        {
            MapLens.Fuel when site.Id != "O" => $" · {fuel:N0}",
            MapLens.Grain when site.Id != "O" => $" · {grain:N0}",
            _ => ""
        };
        string labelText = site.Name + metricSuffix;
        float lw = MathF.Max(88f, labelText.Length * 13.5f + 22f);
        float lh = 26f;
        Vector2 plateOffset = site.Id switch
        {
            "S" => new Vector2(r + 12f, -lh * 0.5f),
            "F" => new Vector2(-lw - r - 10f, -lh * 0.5f),
            "A" => new Vector2(-lw * 0.5f, -r - lh - 12f),
            _ => new Vector2(-lw * 0.5f, r + 12f)
        };
        var plate = new Rect2(pos + plateOffset, new Vector2(lw, lh));
        DrawRect(new Rect2(plate.Position + new Vector2(0, 3), plate.Size), new Color(0, 0, 0, 0.45f));
        DrawRect(plate, isSelected ? ThemeTokens.Gold : new Color(0.05f, 0.16f, 0.18f, 0.94f));
        DrawRect(plate, isSelected ? ThemeTokens.PaperLight : ThemeTokens.Brass, false, isSelected ? 1.8f : 1.1f);
        DrawString(font, plate.Position + new Vector2(0, 18), labelText, HorizontalAlignment.Center, lw, 14,
            isSelected ? ThemeTokens.Ink : ThemeTokens.Foreground);
    }
}
