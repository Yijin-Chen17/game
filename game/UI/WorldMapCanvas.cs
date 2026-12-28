using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

public enum WorldMapLens { Political, Diplomacy, Military, Oil }

public sealed partial class WorldMapCanvas : Control
{
    private readonly record struct MapVfx(
        string Kind,
        Vector2 NormPos,
        Vector2 NormFrom,
        string Text,
        Color Color,
        float Age,
        float Duration);

    private readonly WorldAtlas atlas;
    private readonly Font font;
    private WorldMapState? state;

    private string selectedRegionId = "CHN_EAST";
    private string? hoveredRegionId;
    private WorldMapLens lens = WorldMapLens.Political;
    private string[] blockedSeaZones = [];
    public bool AnimationsEnabled { get; set; } = true;

    private readonly bool preview;
    private Vector2 camCenter, targetCenter;
    private readonly Dictionary<string, Rect2> labels = new();
    private readonly Dictionary<string, Rect2> operationLabels = new();
    private readonly Dictionary<string, Rect2> unitLabels = new();
    private float camZoom = 1.0f;
    private float targetZoom = 1.0f;
    private bool dragging;
    private Vector2 dragStart;
    private Vector2 dragStartCenter;
    private bool movedDuringDrag;

    private float animTime;
    private readonly List<MapVfx> vfxs = [];

    public event Action<string>? RegionSelected;
    public event Action<string?, Vector2>? ContextMenuRequested;
    public event Action<TooltipContent?, Vector2>? HoverTooltipChanged;
    public event Action<WorldMapLens>? LensChanged;

    public WorldMapLens CurrentLens => lens;
    public string SelectedRegionId => selectedRegionId;
    public float ZoomLevel => targetZoom;

    public WorldMapCanvas(WorldAtlas atlas, Font font, Texture2D relief, bool preview = false)
    {
        this.atlas = atlas;
        this.font = font;
        this.preview = preview;
        Position = preview ? Vector2.Zero : new(100, 114);
        Size = preview ? new(1050, 570) : new(1130, 660);
        // Sample the same equirectangular relief in both the title chart and the live map.
        var print = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            uniform sampler2D relief : filter_linear_mipmap, repeat_disable;
            uniform vec2 origin;
            uniform vec2 span;
            varying vec2 paper;
            void vertex() { paper = VERTEX; }
            void fragment() {
                vec2 p = (paper - origin) / span;
                float shade = texture(relief, p).r - 0.808;
                float grain = fract(52.982 * fract(dot(floor(paper * 1.7),vec2(0.06711,0.00584))));
                float edge = smoothstep(0.26,0.72,length(p - 0.5));
                COLOR.rgb = COLOR.rgb * (1.06 - edge * 0.31 + clamp(shade * 1.65,-0.52,0.45))
                          + (grain - 0.5) * 0.029;
            }
            """ } };
        print.SetShaderParameter("relief", relief);
        Material = print;
        ResetCamera();
        MouseExited += () => { hoveredRegionId = null; HoverTooltipChanged?.Invoke(null, Vector2.Zero); QueueRedraw(); };
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        Visible = false;
    }

    public void BindState(WorldMapState worldState, string selectedRegion, WorldMapLens mapLens, string[]? blockedZones = null)
    {
        var nextBlocked = blockedZones ?? [];
        bool sameBlocked = blockedSeaZones.Length == nextBlocked.Length && blockedSeaZones.SequenceEqual(nextBlocked);
        if (ReferenceEquals(state, worldState) && selectedRegionId == selectedRegion && lens == mapLens && sameBlocked) return;
        state = worldState;
        selectedRegionId = selectedRegion;
        lens = mapLens;
        blockedSeaZones = nextBlocked;
        QueueRedraw();
    }

    public void SetLens(WorldMapLens nextLens)
    {
        if (lens == nextLens) return;
        lens = nextLens;
        LensChanged?.Invoke(nextLens);
        QueueRedraw();
    }

    public void AdjustZoom(float delta) => AdjustZoomAt(delta, Size * 0.5f);

    public void AdjustZoomAt(float delta, Vector2 screenAnchor)
    {
        float nextZoom = Math.Clamp(targetZoom + delta, 1.0f, 5.0f);
        if (MathF.Abs(nextZoom - targetZoom) < 0.0001f) return;
        Vector2 worldUnder = (screenAnchor - Size * 0.5f) / targetZoom + targetCenter;
        targetZoom = nextZoom;
        targetCenter = worldUnder - (screenAnchor - Size * 0.5f) / targetZoom;
        ClampCamera();
    }

    public void PanWorld(Vector2 deltaWorld)
    {
        targetCenter += deltaWorld / targetZoom;
        ClampCamera();
    }

    public void ResetCamera()
    {
        targetZoom = 1.0f;
        camZoom = 1;
        camCenter = targetCenter = Size * .5f;
        hoveredRegionId = null;
        dragging = false;
        QueueRedraw();
    }

    public void FocusRegion(string regionId)
    {
        var r = atlas.FindRegion(regionId);
        if (r == null) return;
        targetCenter = NormToWorld(r.CenterX, r.CenterY);
        if (targetZoom < 1.55f) targetZoom = 1.65f;
        ClampCamera();
    }

    // --- Real-time Warfare & Diplomatic Reaction VFX Triggers ---

    public void TriggerWarDeclaration(string nationCode)
    {
        var nat = atlas.FindNation(nationCode);
        if (nat == null) return;
        var pos = new Vector2((float)nat.CapitalX, (float)nat.CapitalY);
        vfxs.Add(new MapVfx("ring", pos, pos, "", ThemeTokens.Alert, 0f, 1.9f));
        vfxs.Add(new MapVfx("text", pos, pos, "正式宣战！", ThemeTokens.Alert, 0f, 2.2f));
        QueueRedraw();
    }

    public void TriggerOffensiveLaunch(string originRegionId, string targetRegionId)
    {
        var orig = atlas.FindRegion(originRegionId);
        var tgt = atlas.FindRegion(targetRegionId);
        if (orig == null || tgt == null) return;
        var pFrom = new Vector2((float)orig.CenterX, (float)orig.CenterY);
        var pTo = new Vector2((float)tgt.CenterX, (float)tgt.CenterY);
        vfxs.Add(new MapVfx("launch", pTo, pFrom, "发起进攻!", ThemeTokens.GoldBright, 0f, 1.7f));
        vfxs.Add(new MapVfx("ring", pTo, pTo, "", ThemeTokens.Gold, 0f, 1.4f));
        QueueRedraw();
    }

    public void TriggerBattleTick(string targetRegionId, int defLoss, int atkLoss)
    {
        var tgt = atlas.FindRegion(targetRegionId);
        if (tgt == null) return;
        var pos = new Vector2((float)tgt.CenterX, (float)tgt.CenterY);
        if (defLoss > 0)
            vfxs.Add(new MapVfx("text", pos + new Vector2(0, -0.015f), pos, $"敌军 -{defLoss}", ThemeTokens.Mint, 0f, 1.6f));
        if (atkLoss > 0)
            vfxs.Add(new MapVfx("text", pos + new Vector2(0.015f, 0.008f), pos, $"我方 -{atkLoss}", ThemeTokens.Amber, 0f, 1.6f));
        QueueRedraw();
    }

    public void TriggerCaptureBurst(string regionId, bool playerWon)
    {
        var reg = atlas.FindRegion(regionId);
        if (reg == null) return;
        var pos = new Vector2((float)reg.CenterX, (float)reg.CenterY);
        Color col = playerWon ? ThemeTokens.GoldBright : ThemeTokens.Alert;
        vfxs.Add(new MapVfx("ring", pos, pos, "", col, 0f, 2.2f));
        vfxs.Add(new MapVfx("text", pos, pos, playerWon ? "攻占成功！" : "战线失守！", col, 0f, 2.5f));
        QueueRedraw();
    }

    public void TriggerBuildCompleteBurst(string regionId)
    {
        var reg = atlas.FindRegion(regionId);
        if (reg == null) return;
        var pos = new Vector2((float)reg.CenterX, (float)reg.CenterY);
        vfxs.Add(new MapVfx("ring", pos, pos, "", ThemeTokens.Mint, 0f, 2.0f));
        vfxs.Add(new MapVfx("text", pos, pos, "建设竣工！", ThemeTokens.Mint, 0f, 2.2f));
        QueueRedraw();
    }

    public void TriggerForeignReaction(string nationCode, WorldReactionKind kind)
    {
        var nat = atlas.FindNation(nationCode);
        if (nat == null) return;
        var pos = new Vector2((float)nat.CapitalX, (float)nat.CapitalY);
        Color col = kind switch
        {
            WorldReactionKind.CoalitionWar or WorldReactionKind.CounterAttack => ThemeTokens.Alert,
            WorldReactionKind.JoinCoalition or WorldReactionKind.Embargo or WorldReactionKind.CancelTrade => ThemeTokens.Amber,
            WorldReactionKind.ApproveRestraint or WorldReactionKind.PeaceOverture => ThemeTokens.Mint,
            _ => ThemeTokens.Gold
        };
        vfxs.Add(new MapVfx("ring", pos, pos, "", col, 0f, 1.8f));
        vfxs.Add(new MapVfx("text", pos, pos, $"{WorldMapEngine.ReactionKindLabel(kind)}", col, 0f, 2.1f));
        QueueRedraw();
    }

    private void ClampCamera()
    {
        var half = Size * .5f / targetZoom;
        targetCenter = targetCenter.Clamp(half, Size - half);
    }

    private Vector2 NormToWorld(double nx, double ny) => new((float)nx * Size.X, (float)ny * Size.Y);
    private (double Nx, double Ny) WorldToNorm(Vector2 w) => (w.X / Size.X, w.Y / Size.Y);

    private Vector2 WorldToScreen(Vector2 world) =>
        (world - camCenter) * camZoom + Size * 0.5f;

    private Vector2 ScreenToWorld(Vector2 screen) =>
        (screen - Size * 0.5f) / camZoom + camCenter;

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        bool needRedraw = false;
        float dt = (float)delta;

        if (camCenter != targetCenter || camZoom != targetZoom)
        {
            float t = Math.Min(1, dt * 15);
            camCenter = camCenter.Lerp(targetCenter, t);
            camZoom = Mathf.Lerp(camZoom, targetZoom, t);
            if (camCenter.DistanceTo(targetCenter) < .05f) camCenter = targetCenter;
            if (Math.Abs(camZoom - targetZoom) < .001f) camZoom = targetZoom;
            needRedraw = true;
        }

        if (!preview && state != null)
        {
            bool hasWars = WorldMapEngine.GetAtWarNations(state).Length > 0;
            bool hasOps = WorldMapEngine.GetActiveOperations(state).Length > 0;
            bool hasTrades = WorldMapEngine.GetActiveTradeDeals(state).Length > 0;
            if (vfxs.Count > 0)
            {
                for (int i = vfxs.Count - 1; i >= 0; i--)
                {
                    var v = vfxs[i];
                    float age = v.Age + dt;
                    if (age >= v.Duration) vfxs.RemoveAt(i);
                    else vfxs[i] = v with { Age = age };
                }
                needRedraw = true;
            }
            if (hasWars || hasOps || (hasTrades && AnimationsEnabled))
            {
                animTime += dt;
                needRedraw = true;
            }
        }

        if (needRedraw) QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!Visible || state == null) return;

        if (@event is InputEventMagnifyGesture pinch)
        {
            AdjustZoomAt(targetZoom * (pinch.Factor - 1), pinch.Position);
            AcceptEvent();
        }
        else if (@event is InputEventPanGesture pan)
        {
            PanWorld(pan.Delta * 32);
            AcceptEvent();
        }
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                AdjustZoomAt(0.22f, mb.Position);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                AdjustZoomAt(-0.22f, mb.Position);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex is MouseButton.Left or MouseButton.Middle or MouseButton.Right)
            {
                if (mb.Pressed)
                {
                    if (mb.ButtonIndex == MouseButton.Left && mb.DoubleClick)
                    {
                        var hit = HitAtScreen(mb.Position);
                        if (hit != null)
                        {
                            selectedRegionId = hit.Id;
                            RegionSelected?.Invoke(hit.Id);
                            FocusRegion(hit.Id);
                        }
                        else
                        {
                            ResetCamera();
                        }
                        dragging = false;
                        AcceptEvent();
                        return;
                    }
                    dragging = true;
                    dragStart = mb.Position;
                    dragStartCenter = targetCenter;
                    movedDuringDrag = false;
                }
                else
                {
                    bool wasLeftClick = dragging && !movedDuringDrag && mb.ButtonIndex == MouseButton.Left;
                    bool wasRightClick = dragging && !movedDuringDrag && mb.ButtonIndex == MouseButton.Right && !preview;
                    dragging = false;
                    MouseDefaultCursorShape = hoveredRegionId != null ? CursorShape.PointingHand : CursorShape.Arrow;
                    if (wasLeftClick)
                    {
                        var hit = HitAtScreen(mb.Position);
                        if (hit != null)
                        {
                            selectedRegionId = hit.Id;
                            RegionSelected?.Invoke(hit.Id);
                            QueueRedraw();
                        }
                    }
                    else if (wasRightClick)
                    {
                        var hit = HitAtScreen(mb.Position);
                        if (hit != null)
                        {
                            selectedRegionId = hit.Id;
                            RegionSelected?.Invoke(hit.Id);
                            QueueRedraw();
                        }
                        ContextMenuRequested?.Invoke(hit?.Id, GetGlobalMousePosition());
                    }
                }
                AcceptEvent();
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            if (dragging)
            {
                var d = mm.Position - dragStart;
                if (d.Length() > 5f)
                {
                    movedDuringDrag = true;
                    MouseDefaultCursorShape = CursorShape.Drag;
                }
                targetCenter = dragStartCenter - d / camZoom;
                ClampCamera();
                AcceptEvent();
                return;
            }
            UpdateHover(mm.Position);
        }
    }

    private WorldRegionDef? HitAtScreen(Vector2 screenPos)
    {
        foreach (var (id, bounds) in operationLabels)
            if (bounds.HasPoint(screenPos)) return atlas.Region(id);
        foreach (var (id, bounds) in unitLabels)
            if (bounds.HasPoint(screenPos)) return atlas.Region(id);
        foreach (var (id, bounds) in labels)
            if (bounds.HasPoint(screenPos)) return atlas.Region(id);
        var w = ScreenToWorld(screenPos);
        var (nx, ny) = WorldToNorm(w);
        if (nx < 0 || nx > 1 || ny < 0 || ny > 1) return null;
        return WorldMapEngine.HitTestRegion(atlas, nx, ny);
    }

    private void UpdateHover(Vector2 screenPos)
    {
        var hit = HitAtScreen(screenPos);
        if (hoveredRegionId != hit?.Id) QueueRedraw();
        hoveredRegionId = hit?.Id;
        MouseDefaultCursorShape = hit != null ? CursorShape.PointingHand : CursorShape.Arrow;
        if (HoverTooltipChanged == null) return;
        if (hit == null || state == null)
        {
            HoverTooltipChanged?.Invoke(null, Vector2.Zero);
            return;
        }

        string ctrlCode = WorldMapEngine.GetRegionController(atlas, state, hit.Id);
        var owner = atlas.Nation(hit.OwnerCode);
        var ctrl = atlas.Nation(ctrlCode);
        var rel = state.NationRelations.GetValueOrDefault(ctrlCode, WorldDiplomaticStatus.Neutral);
        int opinion = state.NationOpinions.GetValueOrDefault(ctrlCode, 0);
        int threatVal = WorldMapEngine.GetNationThreat(state, ctrlCode);
        bool inCoalition = WorldMapEngine.IsInCoalition(state, ctrlCode);
        int str = state.NationStrength.GetValueOrDefault(ctrlCode, ctrl.MilitaryPower);
        int chnStr = state.NationStrength.GetValueOrDefault(WorldMapEngine.PlayerNationCode, 950);

        string relText = ctrlCode == WorldMapEngine.PlayerNationCode ? "本土核心领土" : StatusLabel(rel) + (inCoalition ? " · 联防" : "");
        Color relCol = rel switch
        {
            WorldDiplomaticStatus.AtWar => ThemeTokens.Alert,
            WorldDiplomaticStatus.TradePartner or WorldDiplomaticStatus.Allied => ThemeTokens.Mint,
            WorldDiplomaticStatus.Embargoed => ThemeTokens.Amber,
            _ => ThemeTokens.Gold
        };

        var rows = new List<TooltipLine>
        {
            new("所属 / 实控", ctrlCode == hit.OwnerCode ? owner.Name : $"{owner.Name}（{ctrl.Name} 占领）",
                ctrlCode == hit.OwnerCode ? ThemeTokens.PaperLight : ThemeTokens.Alert),
            new("文明时代", ctrl.EraLabel, ctrlCode == "CHN" ? ThemeTokens.GoldBright : ThemeTokens.Dim),
            new("军力对比", ctrlCode == "CHN" ? $"现代中国 {chnStr}" : $"我方 {chnStr} vs 对方 {str}",
                ctrlCode == "CHN" ? ThemeTokens.Mint : ThemeTokens.GoldBright),
            new("外交状态", ctrlCode == "CHN" ? relText : $"{relText}（好感 {opinion:+0;-0;0}）", relCol)
        };

        if (ctrlCode != WorldMapEngine.PlayerNationCode)
        {
            string? rxNote = WorldMapEngine.GetNationReactionNote(state, ctrlCode);
            rows.Add(new("威胁 / 态度", $"威胁 {threatVal} · {rxNote ?? "暂无特殊表态"}", threatVal >= 45 ? ThemeTokens.Amber : ThemeTokens.Dim));

            if (WorldMapEngine.FindTradeDeal(state, ctrlCode) is { } deal)
            {
                string dFlow = deal.DailyFuelIn > 0 ? $"油+{deal.DailyFuelIn}/日"
                    : deal.DailyGrainIn > 0 ? $"粮+{deal.DailyGrainIn}/日" : $"财政+{deal.DailyTreasuryIn}/日";
                rows.Add(new("商路约定", $"{WorldMapEngine.TradeDealKindLabel(deal.Kind)}（{dFlow}）", ThemeTokens.Mint));
            }
            int detUntil = WorldMapEngine.GetDeterredUntilDay(state, ctrlCode);
            if (detUntil > state.CurrentDay)
                rows.Add(new("海空威慑", $"联防受抑至第 {detUntil} 日", ThemeTokens.GoldBright));
            int intelUntil = WorldMapEngine.GetIntelUntilDay(state, ctrlCode);
            if (intelUntil > state.CurrentDay)
                rows.Add(new("情报破译", $"生效至第 {intelUntil} 日（攻+15% / 敌防-10%）", ThemeTokens.Mint));

            int readyDay = WorldMapEngine.GetWarReadyDay(state, ctrlCode);
            int truceDay = WorldMapEngine.GetTruceUntilDay(state, ctrlCode);
            if (rel == WorldDiplomaticStatus.AtWar && state.CurrentDay < readyDay)
                rows.Add(new("战备展开", $"还需 {readyDay - state.CurrentDay} 日（D{readyDay} 可进攻）", ThemeTokens.Amber));
            else if (state.CurrentDay < truceDay)
                rows.Add(new("停战休战", $"剩 {truceDay - state.CurrentDay} 日（至 D{truceDay}）", ThemeTokens.Mint));
        }
        else
        {
            var dev = RegionDevelopmentEngine.GetRegionDev(state, hit.Id);
            int fortPct = RegionDevelopmentEngine.GetRegionFortBonusPct(state, hit.Id);
            rows.Add(new("区域开发", $"已建 Lv.{dev.TotalLevels} · 要塞守备 +{fortPct}%", dev.TotalLevels > 0 ? ThemeTokens.Mint : ThemeTokens.Dim));
            if (hit.OwnerCode != WorldMapEngine.PlayerNationCode)
            {
                int comp = WorldMapEngine.GetRegionCompliance(atlas, state, hit.Id);
                rows.Add(new("占领顺从度", comp >= 80 ? $"{comp}%（高度顺从 · 产率+25%）" : $"{comp}%（驻军或安抚提升）",
                    comp >= 80 ? ThemeTokens.Mint : ThemeTokens.Amber));
            }
            if (RegionDevelopmentEngine.GetActiveBuilds(state).FirstOrDefault(b => b.RegionId == hit.Id) is { } ab)
                rows.Add(new("正在施工", $"{RegionDevelopmentEngine.Spec(ab.Kind).Name} Lv.{ab.TargetLevel} · {ab.ProgressPct}%（剩{ab.DaysRemaining}日）", ThemeTokens.GoldBright));
        }

        if (WorldMapEngine.FindActiveOperationForRegion(state, hit.Id) is { } activeOp)
        {
            rows.Add(new("激战阶段", $"{activeOp.CurrentPhaseLabel} · {activeOp.ProgressPct}%（剩 {activeOp.DaysRemaining} 日）",
                activeOp.IsPlayerAttack ? ThemeTokens.GoldBright : ThemeTokens.Alert));
        }

        var stationed = WorldMapEngine.GetFormations(state).Where(f => WorldMapEngine.IsStationed(state, f, hit.Id)).ToArray();
        if (stationed.Length > 0)
        {
            string fList = string.Join("、", stationed.Select(f =>
            {
                int rk = WorldMapEngine.VeterancyRank(f);
                return rk > 0 ? $"{f.Id}({f.Org}%·{WorldMapEngine.VeterancyLabel(rk)})" : $"{f.Id}({f.Org}%)";
            }));
            rows.Add(new("驻军 / 经验", fList, ThemeTokens.Mint));
        }

        int effOil = RegionDevelopmentEngine.GetEffectiveRegionOilYield(atlas, state, hit.Id);
        int effInd = RegionDevelopmentEngine.GetEffectiveRegionIndustryYield(atlas, state, hit.Id);
        rows.Add(new("战区产油 / 工业", $"石油 {effOil} · 工业 {effInd} · {(hit.IsCoastal ? "临海可两栖" : "内陆")}", ThemeTokens.Foreground));

        HoverTooltipChanged?.Invoke(new TooltipContent(
            $"{hit.Name} · {ctrl.Name}",
            $"1936 全球政区 · 战略价值 {hit.StrategicValue}/10",
            rows.ToArray(),
            ctrlCode == "CHN" ? "左键选中可打开「本土建设开发」与编队调防；右键快捷操作。" : "点击选中后，可在右侧栏下达商贸易货、外交斡旋、威慑通牒或作战指令。",
            IconKind.Globe), GetGlobalMousePosition());
    }

    public override void _Draw()
    {
        var frame = new Rect2(Vector2.Zero, Size);
        DrawRect(frame, new Color("12343e"));
        var origin = WorldToScreen(Vector2.Zero);
        var span = Size * camZoom;
        ((ShaderMaterial)Material).SetShaderParameter("origin", origin);
        ((ShaderMaterial)Material).SetShaderParameter("span", span);
        for (int i = 1; i < 24; i++)
        {
            var a = origin + new Vector2(span.X * i / 24, 0);
            DrawLine(a, a + new Vector2(0, span.Y), new Color("aed1c41a"));
        }
        for (int i = 1; i < 12; i++)
        {
            var a = origin + new Vector2(0, span.Y * i / 12);
            DrawLine(a, a + new Vector2(span.X, 0), i == 6 ? new Color("dcc59155") : new Color("aed1c41a"));
        }
        if (state == null) return;

        var activeOps = WorldMapEngine.GetActiveOperations(state);
        var activeTargetIds = activeOps.Select(o => o.TargetRegionId).ToHashSet(StringComparer.Ordinal);
        float pulse = 0.5f + 0.5f * MathF.Sin(animTime * 4.5f);

        var shapes = new List<(Vector2[] Ring, WorldRegionDef? Region)>();
        void AddRing(double[][] ring, WorldRegionDef? region)
        {
            var pts = new Vector2[ring.Length + 1];
            for (int j = 0; j < ring.Length; j++)
                pts[j] = WorldToScreen(NormToWorld(ring[j][0], ring[j][1]));
            pts[^1] = pts[0];
            shapes.Add((pts, region));
            DrawPolyline(pts, new Color("91c4af12"), 9);
            DrawPolyline(pts, new Color("a3d7bd20"), 4);
        }
        foreach (var ring in atlas.Background) AddRing(ring, null);
        foreach (var r in atlas.Regions)
            foreach (var ring in r.Outlines) AddRing(ring, r);

        foreach (var (pts, reg) in shapes.OrderBy(s => s.Region?.Id == selectedRegionId))
        {
            if (reg == null)
            {
                DrawColoredPolygon(pts[..^1], new Color("607679"));
                DrawPolyline(pts, new Color("233b3c"), 1, true);
                continue;
            }
            string ctrl = WorldMapEngine.GetRegionController(atlas, state, reg.Id);
            var status = state.NationRelations.GetValueOrDefault(ctrl);
            bool selected = reg.Id == selectedRegionId;
            bool hover = reg.Id == hoveredRegionId;
            bool war = status == WorldDiplomaticStatus.AtWar;
            bool underOp = activeTargetIds.Contains(reg.Id);
            var fill = ComputeRegionFill(reg, ctrl, status);
            if (lens == WorldMapLens.Political)
                fill = fill.Lerp(new Color(preview ? "d8be8c" : "d8cca9"), preview ? .55f : .26f);
            if (underOp) fill = fill.Lerp(new Color("e3563a"), 0.22f + 0.18f * pulse);
            if (hover || selected) fill = fill.Lightened(.21f);
            DrawColoredPolygon(pts[..^1], fill);
            if (ctrl != reg.OwnerCode) DrawOccupationStripes(pts, new Color("ffd483bf"));
            Color border = selected || hover ? ThemeTokens.GoldBright
                : underOp ? ThemeTokens.GoldBright.Lerp(ThemeTokens.Alert, pulse)
                : war ? ThemeTokens.Alert
                : ctrl == "CHN" ? ThemeTokens.Gold : new Color("162729db");
            float borderW = selected || hover ? 2.5f : underOp ? 2.4f + 0.8f * pulse : war ? 2f : 1f;
            DrawPolyline(pts, border, borderW, true);
        }

        if (camZoom < 1.08f) DrawCompass(new Vector2(Size.X * .103f, Size.Y * .676f));
        DrawOceanLabel("太  平  洋", .1, .55);
        DrawOceanLabel("大  西  洋", .424, .61);
        DrawOceanLabel("印  度  洋", .702, .634);
        DrawOceanLabel("西 太 平 洋", .926, .476);

        // Animated maritime oil lifeline & active trade shipping lanes (LOD-aware)
        if (!preview)
            DrawMaritimeLifelines(frame);

        // Diplomatic & war status badges at foreign capitals (coalition / embargo)
        if (!preview)
        {
            var coalitionSet = WorldMapEngine.GetCoalitionMembers(state).ToHashSet(StringComparer.Ordinal);
            foreach (var n in atlas.Nations)
            {
                if (n.Code == WorldMapEngine.PlayerNationCode) continue;
                var st = state.NationRelations.GetValueOrDefault(n.Code);
                bool inCoal = coalitionSet.Contains(n.Code);
                if (!inCoal && st != WorldDiplomaticStatus.Embargoed) continue;
                var cpt = WorldToScreen(NormToWorld(n.CapitalX, n.CapitalY));
                if (!frame.HasPoint(cpt)) continue;
                Color dotCol = inCoal ? ThemeTokens.Alert : ThemeTokens.Amber;
                DrawCircle(cpt + new Vector2(8, -8), 5.5f, new Color("0c2026ee"));
                DrawCircle(cpt + new Vector2(8, -8), 3.8f, dotCol);
            }
        }

        // Background tension arcs for nations at war without an active operation targeting them
        var hub = WorldToScreen(NormToWorld(atlas.Nation("CHN").CapitalX, atlas.Nation("CHN").CapitalY));

        // Active bilateral trade route arcs (golden for oil barter/concession, jade for industrial/grain)
        if (!preview)
        {
            foreach (var deal in WorldMapEngine.GetActiveTradeDeals(state))
            {
                var partnerNat = atlas.FindNation(deal.NationCode);
                if (partnerNat == null) continue;
                var toPt = WorldToScreen(NormToWorld(partnerNat.CapitalX, partnerNat.CapitalY));
                Color arcCol = deal.Kind is TradeDealKind.OilBarter or TradeDealKind.ForcedOilConcession
                    ? new Color("eab84ea6") : new Color("66d1b098");
                DrawTradeArc(hub, toPt, arcCol, AnimationsEnabled);
            }
        }
        var activeTargetNations = activeOps.Select(o => o.IsPlayerAttack ? o.DefenderCode : o.AttackerCode).ToHashSet(StringComparer.Ordinal);
        foreach (var code in WorldMapEngine.GetAtWarNations(state))
        {
            if (activeTargetNations.Contains(code)) continue;
            var warReg = WorldMapEngine.GetControlledRegions(atlas, state, code).FirstOrDefault();
            if (warReg == null) continue;
            var targetPt = WorldToScreen(NormToWorld(warReg.CenterX, warReg.CenterY));
            int readyDay = WorldMapEngine.GetWarReadyDay(state, code);
            bool prepping = state.CurrentDay < readyDay;
            DrawWarArc(hub, targetPt, prepping ? ThemeTokens.Amber : new Color("ff5c42b8"), prepping ? 2.0f : 2.2f, animated: !preview);
            if (!preview && prepping)
            {
                float r = 10f + 8f * pulse;
                DrawArc(targetPt, r, 0, Mathf.Tau, 24, new Color(ThemeTokens.Amber.R, ThemeTokens.Amber.G, ThemeTokens.Amber.B, 0.7f * (1f - pulse * 0.5f)), 2f, true);
                DrawPillLabel(targetPt + new Vector2(0, -47), $"备战·剩{readyDay - state.CurrentDay}日", ThemeTokens.Amber);
            }
        }

        // Active multi-phase operations: animated assault arcs, moving spearheads, radar rings & progress bars
        foreach (var op in activeOps)
        {
            var orig = atlas.FindRegion(op.OriginRegionId);
            var tgt = atlas.FindRegion(op.TargetRegionId);
            if (orig == null || tgt == null) continue;
            var fromPt = WorldToScreen(NormToWorld(orig.CenterX, orig.CenterY));
            var toPt = WorldToScreen(NormToWorld(tgt.CenterX, tgt.CenterY));
            Color arcCol = op.IsPlayerAttack ? new Color("f7b84be8") : new Color("ff4f3be8");
            DrawAssaultArc(fromPt, toPt, arcCol, op.IsPlayerAttack);

            if (!preview)
            {
                float radarR = 11f + 12f * ((animTime * 0.9f) % 1f);
                float radarA = 1f - ((animTime * 0.9f) % 1f);
                DrawArc(toPt, radarR, 0, Mathf.Tau, 28, new Color(arcCol.R, arcCol.G, arcCol.B, radarA * 0.85f), 2.2f, true);

            }
        }

        // Region & nation labels
        labels.Clear();
        foreach (var r in atlas.Regions.OrderByDescending(r => r.Id == selectedRegionId))
        {
            var nat = atlas.Nation(r.OwnerCode);
            bool selected = r.Id == selectedRegionId;
            bool home = r.Id == "CHN_EAST";
            var pt = WorldToScreen(NormToWorld(r.CenterX, r.CenterY));
            if (!frame.HasPoint(pt)) continue;
            string? name = r.Id switch
            {
                "CHN_EAST" => "现代中国", "SOV_SIB" => "苏 联", "USA_EAST" => "美国",
                "IND_RAJ" => "英属印度", "AFR_NORTH" => "北 非", "AFR_SOUTH" => "中南非洲",
                "SEA_IND" => "中南半岛", "DEI_OIL" => "荷属东印度",
                "JPN_KOR" or "USA_WEST" or "SOV_WEST" or "SOV_FE" or "CHN_NORTH" or "CHN_SOUTH" or "CHN_WEST" => null,
                _ => ShortNationName(nat.Code, nat.Name)
            };
            if (camZoom >= 2 || (selected && !home)) name = r.Name;
            if (state.RegionControllers[r.Id] != r.OwnerCode) name = $"{r.Name} · 占领";
            if (name == null) continue;
            if (lens == WorldMapLens.Oil) name += $" {r.OilYield}";
            var shift = r.Id switch
            {
                "JPN_HOME" => new Vector2(28, -6), "GBR_HOME" => new(-25, -9),
                "FRA_HOME" => new(-22, 3), "GER_HOME" => new(0, -9),
                "POL_HOME" => new(12, 0), "ITA_HOME" => new(0, 12),
                "ESP_HOME" => new(-18, 10), "CHN_EAST" => new(-31, 1),
                _ => Vector2.Zero
            };
            var anchor = pt + shift / camZoom;
            int fs = home || selected ? 17 : camZoom > 1.5f ? 16 : 14;
            float width = font.GetStringSize(name, fontSize: fs).X + 6;
            var bounds = new Rect2(anchor - new Vector2(width / 2, 10), new Vector2(width, 20));
            if (labels.Values.Any(b => b.Intersects(bounds))) continue;
            labels[r.Id] = bounds;
            if (shift.Length() > 10) DrawLine(pt, anchor, new Color("ead7af99"), 1, true);
            if (shift.Length() > 10)
            {
                DrawCircle(pt, 3, new Color("1b292b"));
                DrawCircle(pt, 2, ThemeTokens.Paper);
            }
            if (selected || home)
                DrawRect(bounds.Grow(2), new Color("122326b8"));
            DrawLabelWithShadow(anchor + new Vector2(0, 5), name, fs,
                selected || home ? ThemeTokens.GoldBright : ThemeTokens.PaperLight);
        }

        if (!preview) DrawOperationLabels(activeOps);
        if (!preview) DrawStationedFormations(frame);
        if (!preview) DrawActiveBuildBadges(frame);
        if (!preview && camZoom >= 1.45f) DrawZoomResourceChips(frame);

        // Transient impact VFX (expanding shockwave rings & floating battle/diplomacy callouts)
        if (!preview)
        {
            foreach (var v in vfxs)
            {
                float t = Math.Clamp(v.Age / Math.Max(0.01f, v.Duration), 0f, 1f);
                float alpha = 1f - t * t;
                var p = WorldToScreen(NormToWorld(v.NormPos.X, v.NormPos.Y));
                if (v.Kind == "ring")
                {
                    float radius = 12f + t * 52f;
                    DrawArc(p, radius, 0, Mathf.Tau, 32, new Color(v.Color.R, v.Color.G, v.Color.B, alpha * 0.9f), 2.8f * (1f - t * 0.5f), true);
                }
                else if (v.Kind == "launch")
                {
                    var from = WorldToScreen(NormToWorld(v.NormFrom.X, v.NormFrom.Y));
                    var mid = (from + p) * 0.5f + new Vector2(0, -MathF.Min(90f, from.DistanceTo(p) * 0.22f));
                    float u = 1f - t;
                    var head = u * u * from + 2 * u * t * mid + t * t * p;
                    DrawCircle(head, 6f, new Color(v.Color.R, v.Color.G, v.Color.B, alpha));
                    DrawPillLabel(p + new Vector2(0, -34 - t * 22f), v.Text, new Color(v.Color.R, v.Color.G, v.Color.B, alpha));
                }
                else
                {
                    DrawPillLabel(p + new Vector2(0, -28 - t * 22f), v.Text, new Color(v.Color.R, v.Color.G, v.Color.B, alpha));
                }
            }

            DrawTopStatusBar();

            var legend = activeOps.Length > 0 ? "点战役进度条查看前线 · 点我方地区调防 · 滚轮缩放，拖动平移" : lens switch
            {
                WorldMapLens.Diplomacy => "青色 商贸伙伴 · 琥珀 禁运 · 红色 交战 · 红点 联防阵线 · 灰绿 中立",
                WorldMapLens.Military => "金色 我方控制 · 红色 可直接进攻 · 脉动弧 激战推进 · 条纹 占领区",
                WorldMapLens.Oil => "各区石油产量 · 亮金 70 以上 · 暗金 30 至 69",
                _ => "点击国名或领土下令 · 灰色区域不参与剧本 · 滚轮缩放，拖动平移"
            };
            var line = new Rect2(0, Size.Y - 33, Size.X, 33);
            DrawRect(line, new Color("0c2026dc"));
            DrawString(font, line.Position + new Vector2(14, 22), legend, HorizontalAlignment.Left, 760, 13, ThemeTokens.Paper);
            string stats = $"实控 {WorldMapEngine.CountControlledRegions(atlas, state, "CHN")}/{atlas.Regions.Length} · 交战 {WorldMapEngine.GetAtWarNations(state).Length} · 联防 {WorldMapEngine.GetCoalitionMembers(state).Length}";
            DrawString(font, line.Position + new Vector2(Size.X - 280, 22), stats, HorizontalAlignment.Right, 264, 13, ThemeTokens.Gold);
        }
        DrawRect(frame, ThemeTokens.BrassLine, false, 2);
    }

    private void DrawTopStatusBar()
    {
        if (state == null) return;
        var bar = new Rect2(0, 0, Size.X, 30);
        DrawRect(bar, new Color("0a1d22e2"));
        DrawLine(new(0, 30), new(Size.X, 30), new Color("d7b06b55"), 1);

        int tension = state.WorldTension;
        Color tenCol = tension >= 70 ? ThemeTokens.Alert : tension >= 40 ? ThemeTokens.Amber : ThemeTokens.Mint;
        DrawString(font, new(14, 20), $"全球紧张度 {tension}/100", HorizontalAlignment.Left, 136, 12, tenCol);

        var track = new Rect2(146, 11, 110, 8);
        DrawRect(track, new Color("153238"));
        DrawRect(new(track.Position, new(track.Size.X * tension / 100f, track.Size.Y)), tenCol);
        DrawRect(track, new Color("d7b06b55"), false, 1);

        int playerOps = WorldMapEngine.GetPlayerActiveOperations(state).Length;
        int maxOps = WorldMapEngine.GetMaxConcurrentPlayerOps(state);
        int atWar = WorldMapEngine.GetAtWarNations(state).Length;
        int coalition = WorldMapEngine.GetCoalitionMembers(state).Length;
        int dealsCnt = WorldMapEngine.GetActiveTradeDeals(state).Length;
        int maxDeals = WorldMapEngine.GetMaxActiveTradeDeals(state);
        int buildsCnt = RegionDevelopmentEngine.GetActiveBuilds(state).Length;
        int maxBuilds = RegionDevelopmentEngine.GetMaxBuildSlots(state);
        var pol = NationalPolicyEngine.GetState(state);
        var (_, era, _) = NationalPolicyEngine.EvaluateEra(pol.EraScore);
        string metrics = $"战线 {playerOps}/{maxOps} · 交战 {atWar} · 联防 {coalition} · 商路 {dealsCnt}/{maxDeals} · 在建 {buildsCnt}/{maxBuilds} · {era.Name}({pol.EraScore})";
        DrawString(font, new(270, 20), metrics, HorizontalAlignment.Left, 530, 12, ThemeTokens.PaperLight);

        var recent = WorldMapEngine.GetRecentReactions(state);
        var latestRx = recent.LastOrDefault(r => r.IsSevere && r.Day == state.CurrentDay) ?? recent.LastOrDefault();
        if (latestRx != null)
        {
            Color rxCol = latestRx.IsSevere ? ThemeTokens.Alert : latestRx.Kind == WorldReactionKind.ApproveRestraint ? ThemeTokens.Mint : ThemeTokens.GoldBright;
            DrawString(font, new(Size.X - 336, 20), $"动态：{latestRx.Title}", HorizontalAlignment.Right, 320, 12, rxCol);
        }
        else if (pol.ActiveFocus is { } af)
        {
            var spec = NationalPolicyEngine.FindFocus(af.Id);
            DrawString(font, new(Size.X - 336, 20), $"国策：{spec?.Name} {af.ProgressPct}%（剩{af.DaysRemaining}日）", HorizontalAlignment.Right, 320, 12, ThemeTokens.GoldBright);
        }
    }

    private void DrawOperationLabels(ActiveWorldOperation[] operations)
    {
        operationLabels.Clear();
        if (operations.Length == 0) return;
        var reserved = labels.Values.Select(r => r.Grow(5)).ToList();
        var bounds = new Rect2(4, 34, Size.X - 8, Size.Y - 72);
        foreach (var op in operations.OrderByDescending(o => o.TargetRegionId == selectedRegionId))
        {
            var target = atlas.Region(op.TargetRegionId);
            var pt = WorldToScreen(NormToWorld(target.CenterX, target.CenterY));
            if (!bounds.HasPoint(pt)) continue;
            string status = op.SupplyDelayDays > 0 ? $"断供 {op.SupplyDelayDays} 日"
                : $"{(op.IsPlayerAttack ? "强攻" : "反扑")} {op.ProgressPct}% · {op.DaysRemaining}日";
            string text = $"{target.Name}  {status}";
            float w = font.GetStringSize(text, fontSize: 12).X + 18;
            for (int row = 0; row < 14; row++)
            {
                float y = (row % 2 == 0 ? -1 : 1) * (39 + row / 2 * 32);
                float x = Mathf.Clamp(pt.X - w / 2, bounds.Position.X, bounds.End.X - w);
                var rect = new Rect2(x, pt.Y + y - 14, w, 28);
                if (!bounds.Encloses(rect) || reserved.Any(r => r.Intersects(rect))) continue;
                var accent = op.IsPlayerAttack && op.SupplyDelayDays == 0 ? ThemeTokens.GoldBright : ThemeTokens.Alert;
                DrawLine(pt, new Vector2(pt.X, y < 0 ? rect.End.Y : rect.Position.Y), new Color(accent, .6f), 1, true);
                DrawOperationBar(rect, op, text, accent);
                operationLabels[target.Id] = rect;
                reserved.Add(rect.Grow(4));
                break;
            }
        }
    }

    private void DrawOperationBar(Rect2 rect, ActiveWorldOperation op, string txt, Color accent)
    {
        DrawRect(rect, new Color("0b2025ec"));
        DrawRect(rect, accent, false, 1.3f);

        DrawString(font, new(rect.Position.X + 4, rect.Position.Y + 16), txt, HorizontalAlignment.Center, rect.Size.X - 8, 12, accent);
        var fillBg = new Rect2(rect.Position.X + 5, rect.End.Y - 6, rect.Size.X - 10, 3);
        DrawRect(fillBg, new Color("1f3b40"));
        DrawRect(new(fillBg.Position, new(fillBg.Size.X * op.ProgressPct / 100f, fillBg.Size.Y)), accent);
    }

    private void DrawPillLabel(Vector2 center, string text, Color color)
    {
        float w = font.GetStringSize(text, fontSize: 10).X + 14f;
        var rect = new Rect2(center - new Vector2(w / 2, 9), new Vector2(w, 18));
        DrawRect(rect, new Color("0b2025eb"));
        DrawRect(rect, color, false, 1f);
        DrawString(font, new(rect.Position.X, rect.Position.Y + 13), text, HorizontalAlignment.Center, w, 10, color);
    }

    private Color ComputeRegionFill(WorldRegionDef reg, string ctrlCode, WorldDiplomaticStatus status)
    {
        return lens switch
        {
            WorldMapLens.Diplomacy => ctrlCode == "CHN"
                ? new Color("c94a38d8")
                : status switch
                {
                    WorldDiplomaticStatus.Allied => new Color("2e8f72d8"),
                    WorldDiplomaticStatus.TradePartner => new Color("2a7a88d8"),
                    WorldDiplomaticStatus.Embargoed => new Color("9e6b2bd8"),
                    WorldDiplomaticStatus.AtWar => new Color("a82e28e6"),
                    _ => new Color("5a6e68c8")
                },
            WorldMapLens.Military => ctrlCode == "CHN"
                ? new Color("d7a74ee0")
                : WorldMapEngine.CanStrikeRegion(atlas, state!, reg.Id) && status == WorldDiplomaticStatus.AtWar
                    ? new Color("c73d2be6")
                    : new Color(atlas.Nation(ctrlCode).ColorHex).Darkened(0.18f) with { A = 0.85f },
            WorldMapLens.Oil => reg.OilYield >= 70
                ? new Color("d99a32e6")
                : reg.OilYield >= 30
                    ? new Color("8c743ad8")
                    : new Color("2b484ec8"),
            _ => new Color(atlas.Nation(reg.OwnerCode).ColorHex) with { A = ctrlCode == "CHN" ? 0.90f : 0.82f }
        };
    }

    private void DrawOccupationStripes(Vector2[] poly, Color stripeCol)
    {
        float minY = poly.Min(p => p.Y), maxY = poly.Max(p => p.Y);
        var hits = new List<float>();
        for (float y = minY + 3; y < maxY; y += 5)
        {
            hits.Clear();
            for (int i = 1; i < poly.Length; i++)
            {
                var a = poly[i - 1]; var b = poly[i];
                if ((a.Y > y) != (b.Y > y)) hits.Add(a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y));
            }
            hits.Sort();
            for (int i = 1; i < hits.Count; i += 2) DrawLine(new(hits[i - 1], y), new(hits[i], y), stripeCol, 2);
        }
    }

    private void DrawTradeArc(Vector2 from, Vector2 to, Color col, bool animated)
    {
        var mid = (from + to) * 0.5f + new Vector2(0, -MathF.Min(75f, from.DistanceTo(to) * 0.18f));
        const int segs = 20;
        for (int i = 0; i < segs; i += 2)
        {
            float t0 = i / (float)segs;
            float t1 = Math.Min(1f, (i + 1.2f) / segs);
            Vector2 p0 = (1 - t0) * (1 - t0) * from + 2 * (1 - t0) * t0 * mid + t0 * t0 * to;
            Vector2 p1 = (1 - t1) * (1 - t1) * from + 2 * (1 - t1) * t1 * mid + t1 * t1 * to;
            DrawLine(p0, p1, col, 1.8f, true);
        }
        DrawCircle(to, 3.8f, col);
        if (animated)
        {
            float t = (animTime * 0.28f) % 1f;
            float u = 1f - t;
            var bead = u * u * from + 2 * u * t * mid + t * t * to;
            DrawCircle(bead, 3.0f, ThemeTokens.GoldBright);
        }
    }

    private void DrawActiveBuildBadges(Rect2 frame)
    {
        if (state == null) return;
        foreach (var b in RegionDevelopmentEngine.GetActiveBuilds(state))
        {
            var reg = atlas.FindRegion(b.RegionId);
            if (reg == null) continue;
            var pt = WorldToScreen(NormToWorld(reg.CenterX, reg.CenterY)) + new Vector2(0, -24);
            if (!frame.HasPoint(pt)) continue;
            var spec = RegionDevelopmentEngine.Spec(b.Kind);
            DrawPillLabel(pt, $"建·{spec.ShortTag} {b.ProgressPct}%", ThemeTokens.Mint);
        }
    }

    private void DrawWarArc(Vector2 from, Vector2 to, Color col, float width, bool animated)
    {
        var mid = (from + to) * 0.5f + new Vector2(0, -MathF.Min(90f, from.DistanceTo(to) * 0.22f));
        const int segs = 22;
        var pts = new Vector2[segs + 1];
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            float u = 1f - t;
            pts[i] = u * u * from + 2 * u * t * mid + t * t * to;
        }
        DrawPolyline(pts, col, width, true);
        DrawCircle(to, 4.5f, col);
        if (animated)
        {
            float t = (animTime * 0.45f) % 1f;
            float u = 1f - t;
            var p = u * u * from + 2 * u * t * mid + t * t * to;
            DrawCircle(p, 3.2f, ThemeTokens.PaperLight);
        }
    }

    private void DrawAssaultArc(Vector2 from, Vector2 to, Color col, bool playerAttack)
    {
        var mid = (from + to) * 0.5f + new Vector2(0, -MathF.Min(95f, from.DistanceTo(to) * 0.24f));
        const int segs = 24;
        var pts = new Vector2[segs + 1];
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            float u = 1f - t;
            pts[i] = u * u * from + 2 * u * t * mid + t * t * to;
        }
        // Soft outer glow + crisp core arc
        DrawPolyline(pts, new Color(col.R, col.G, col.B, 0.35f), 6.5f, true);
        DrawPolyline(pts, col, 2.5f, true);

        // 3 moving spearheads along the arc
        for (int k = 0; k < 3; k++)
        {
            float t = (animTime * 0.65f + k / 3f) % 1f;
            float u = 1f - t;
            var pos = u * u * from + 2 * u * t * mid + t * t * to;
            var tangent = (2 * u * (mid - from) + 2 * t * (to - mid)).Normalized();
            var side = new Vector2(-tangent.Y, tangent.X);
            var tip = pos + tangent * 6f;
            var backL = pos - tangent * 4f + side * 4.5f;
            var backR = pos - tangent * 4f - side * 4.5f;
            DrawColoredPolygon([tip, backL, backR], playerAttack ? ThemeTokens.PaperLight : ThemeTokens.Alert);
        }
        DrawCircle(to, 5.5f, col);
    }

    private void DrawMaritimeLifelines(Rect2 frame)
    {
        if (state == null) return;
        bool esBlocked = blockedSeaZones.Contains("ES", StringComparer.Ordinal);
        bool ssBlocked = blockedSeaZones.Contains("SS", StringComparer.Ordinal);

        var dei = atlas.FindRegion("DEI_OIL");
        var chnEast = atlas.FindRegion("CHN_EAST");
        var chnSouth = atlas.FindRegion("CHN_SOUTH");
        if (dei != null && chnEast != null && chnSouth != null)
        {
            var pDei = WorldToScreen(NormToWorld(dei.CenterX, dei.CenterY));
            var pEast = WorldToScreen(NormToWorld(chnEast.CenterX, chnEast.CenterY));
            var pSouth = WorldToScreen(NormToWorld(chnSouth.CenterX, chnSouth.CenterY));

            if (ssBlocked)
            {
                DrawSeaLane(pDei, pEast, new Color("e3563a88"), dashed: true, animated: false);
                var mid = (pDei + pEast) * 0.5f + new Vector2(18, 12);
                if (frame.HasPoint(mid)) DrawPillLabel(mid, "南海封锁·海运中断", ThemeTokens.Alert);
            }
            else if (esBlocked)
            {
                // Detour lane via South China Sea -> Pearl River Delta -> East China inland rail!
                DrawSeaLane(pDei, pSouth, new Color("efc883c4"), dashed: false, animated: AnimationsEnabled);
                DrawSeaLane(pSouth, pEast, new Color("8fd9bbc4"), dashed: false, animated: AnimationsEnabled);
                var mid = (pDei + pEast) * 0.5f + new Vector2(28, -4);
                if (frame.HasPoint(mid)) DrawPillLabel(mid, "东海封锁·华南绕行", ThemeTokens.Amber);
            }
            else
            {
                DrawSeaLane(pDei, pEast, new Color("8fd9bb88"), dashed: false, animated: AnimationsEnabled);
            }
        }

        // Trade partner shipping lanes from China East to overseas TradePartner capitals
        if (chnEast != null)
        {
            var pEast = WorldToScreen(NormToWorld(chnEast.CenterX, chnEast.CenterY));
            foreach (var kv in state.NationRelations)
            {
                if (kv.Key == WorldMapEngine.PlayerNationCode || kv.Value != WorldDiplomaticStatus.TradePartner) continue;
                var nat = atlas.FindNation(kv.Key);
                if (nat == null) continue;
                var pCap = WorldToScreen(NormToWorld(nat.CapitalX, nat.CapitalY));
                if (pEast.DistanceTo(pCap) < 420f * camZoom)
                    DrawSeaLane(pEast, pCap, new Color("66c7d478"), dashed: false, animated: AnimationsEnabled);
            }
        }
    }

    private void DrawSeaLane(Vector2 from, Vector2 to, Color col, bool dashed, bool animated)
    {
        var mid = (from + to) * 0.5f + new Vector2(16f, MathF.Min(45f, from.DistanceTo(to) * 0.14f));
        const int segs = 18;
        var pts = new Vector2[segs + 1];
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            float u = 1f - t;
            pts[i] = u * u * from + 2 * u * t * mid + t * t * to;
        }
        if (dashed)
        {
            for (int i = 0; i < segs; i += 2)
                DrawLine(pts[i], pts[i + 1], col, 1.8f, true);
        }
        else
        {
            DrawPolyline(pts, col, 1.6f, true);
        }
        if (animated)
        {
            for (int k = 0; k < 2; k++)
            {
                float t = (animTime * 0.22f + k * 0.5f) % 1f;
                float u = 1f - t;
                var p = u * u * from + 2 * u * t * mid + t * t * to;
                DrawCircle(p, 2.8f, ThemeTokens.GoldBright);
            }
        }
    }

    private bool LabelSpaceFree(Rect2 area) =>
        !labels.Values.Any(r => r.Intersects(area)) && !operationLabels.Values.Any(r => r.Intersects(area))
        && !unitLabels.Values.Any(r => r.Intersects(area));

    private void DrawStationedFormations(Rect2 frame)
    {
        unitLabels.Clear();
        if (state == null) return;
        // Map LOD: at macro zoom (< 1.35x) outside Military lens, only show actively deployed/combat formations
        // (avoid crowding the macro China label); zooming in or switching to Military lens reveals all 7 units!
        bool showAll = camZoom >= 1.35f || lens == WorldMapLens.Military;
        var visible = WorldMapEngine.GetFormations(state)
            .Where(f => f.Id != state.Fleet?.UnitId)
            .Where(f => showAll || !string.IsNullOrEmpty(f.AssignedOpId) || f.RegionId != "CHN_EAST" && !f.RegionId.StartsWith("CHN_", StringComparison.Ordinal))
            .GroupBy(f => f.RegionId, StringComparer.Ordinal);
        foreach (var grp in visible)
        {
            var reg = atlas.FindRegion(grp.Key);
            if (reg == null) continue;
            var center = WorldToScreen(NormToWorld(reg.CenterX, reg.CenterY));
            if (!frame.HasPoint(center)) continue;
            var list = grp.ToArray();
            float width = list.Length * 30f - 3f;
            float startX = Mathf.Clamp(center.X - width / 2f, 5, Size.X - width - 5);
            Rect2 strip = default;
            foreach (float dy in new float[] { 16, -36, 39, -59, 62 })
            {
                var candidate = new Rect2(startX, center.Y + dy, width, 19);
                if (candidate.Position.Y < 35 || candidate.End.Y > Size.Y - 35 || !LabelSpaceFree(candidate.Grow(3))) continue;
                strip = candidate;
                break;
            }
            if (strip.Size.X == 0) continue;
            unitLabels[reg.Id] = strip;
            float y = strip.Position.Y;
            if (Math.Abs(y - center.Y) > 37)
                DrawLine(center, new Vector2(center.X, y > center.Y ? y : strip.End.Y), new Color("ead7af99"), 1, true);
            for (int i = 0; i < list.Length; i++)
            {
                var f = list[i];
                bool busy = !string.IsNullOrEmpty(f.AssignedOpId) || WorldMapEngine.IsDefending(state, f);
                Color badgeCol = f.Domain switch
                {
                    MilitaryDomain.Ground => ThemeTokens.Gold,
                    MilitaryDomain.Air => new Color("74c7ec"),
                    _ => ThemeTokens.Mint
                };
                var box = new Rect2(startX + i * 30f, y, 27f, 19f);
                DrawRect(box, new Color("0a1e23ea"));
                DrawRect(box, busy ? ThemeTokens.Alert : badgeCol, false, busy ? 1.5f : 1f);
                DrawString(font, new(box.Position.X, box.Position.Y + 13f), f.Id, HorizontalAlignment.Center, 27f, 12, busy ? ThemeTokens.GoldBright : badgeCol);
                // Micro Org bar along bottom edge
                float orgW = Math.Clamp(f.Org / 100f, 0f, 1f) * 23f;
                DrawRect(new Rect2(box.Position.X + 2f, box.End.Y - 2.5f, orgW, 1.8f), f.Org >= 70 ? ThemeTokens.Mint : ThemeTokens.Amber);
            }
        }
    }

    private void DrawZoomResourceChips(Rect2 frame)
    {
        if (state == null) return;
        foreach (var r in atlas.Regions)
        {
            if (r.OilYield < 25 && r.IndustryYield < 60) continue;
            var pt = WorldToScreen(NormToWorld(r.CenterX, r.CenterY));
            if (!frame.HasPoint(pt)) continue;
            string chip = r.OilYield >= 25 && r.IndustryYield >= 60
                ? $"油{r.OilYield} 工{r.IndustryYield}"
                : r.OilYield >= 25 ? $"油 {r.OilYield}" : $"工 {r.IndustryYield}";
            var chipCenter = pt + new Vector2(0, 26f);
            if (!LabelSpaceFree(new Rect2(chipCenter - new Vector2(40, 11), new Vector2(80, 22)))) continue;
            DrawPillLabel(chipCenter, chip, r.OilYield >= 50 ? ThemeTokens.Gold : ThemeTokens.Dim);
        }
    }

    private void DrawCompass(Vector2 center)
    {
        var brass = new Color("e6c68aba");
        var rule = new Color("e6c68a72");
        foreach (var radius in new[] { 25, 32, 36 })
            DrawArc(center, radius, 0, Mathf.Tau, 90, rule, 1, true);
        for (int i = 0; i < 32; i++)
        {
            Vector2 d = Vector2.Up.Rotated(i * Mathf.Tau / 32);
            DrawLine(center + d * 32, center + d * (i % 2 == 0 ? 38 : 35), rule, 1, true);
            if (i % 4 != 0) continue;
            Vector2 tip = center + d * (i % 8 == 0 ? 46 : 23);
            DrawColoredPolygon([center, tip, center + d.Rotated(.7f) * 8], brass);
            DrawPolyline([center, tip, center + d.Rotated(-.7f) * 8, center], rule, 1, true);
        }
        DrawString(font, center + new Vector2(-10, -49), "N", HorizontalAlignment.Center, 20, 12, brass);
    }

    private void DrawOceanLabel(string text, double nx, double ny)
    {
        var pt = WorldToScreen(NormToWorld(nx, ny));
        DrawString(font, pt - new Vector2(46, 0), text, HorizontalAlignment.Center, 92, 13, new Color("b0d5ca95"));
    }

    private void DrawLabelWithShadow(Vector2 center, string text, int fontSize, Color col)
    {
        var pos = new Vector2(center.X - 64f, center.Y);
        DrawStringOutline(font, pos, text, HorizontalAlignment.Center, 128, fontSize, 4, new Color("102325d8"));
        DrawString(font, pos, text, HorizontalAlignment.Center, 128, fontSize, col);
    }

    public static string ShortNationName(string code, string fallback) => code switch
    {
        "CHN" => "现代中国",
        "JPN" => "日本",
        "SOV" => "苏联",
        "GBR" => "英国",
        "FRA" => "法国",
        "GER" => "德国",
        "ITA" => "意大利",
        "POL" => "波兰",
        "ESP" => "西班牙",
        "TUR" => "土耳其",
        "SCA" => "北欧",
        "IRN" => "波斯",
        "HOL" => "荷属东印度",
        "AUS" => "澳大利亚",
        "USA" => "美国",
        "CAN" => "加拿大",
        "MEX" => "墨西哥",
        "BRA" => "巴西",
        "ARG" => "阿根廷",
        _ => fallback
    };

    public static string StatusLabel(WorldDiplomaticStatus status) => status switch
    {
        WorldDiplomaticStatus.TradePartner => "商贸伙伴",
        WorldDiplomaticStatus.Allied => "战略同盟",
        WorldDiplomaticStatus.Embargoed => "禁运对峙",
        WorldDiplomaticStatus.AtWar => "正式交战中",
        _ => "外交中立"
    };
}
