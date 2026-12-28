using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// HoI4-inspired State Construction Queue + Civilization-inspired Regional Resource Prospecting
/// and Development Workbench. Lets players actively construct oil/shale prospecting, industrial parks,
/// power grids, granaries, arsenals, and fortifications in any player-controlled region from Day 0 onward.
/// </summary>
public sealed partial class RegionBuildModal : ColorRect
{
    private readonly WorldAtlas atlas;
    private readonly Font font;
    private readonly Panel sheet;
    private readonly Label titleLabel, supplyLabel, nationalBonusLabel, regionSpecialtyLabel, queueTitleLabel;
    private readonly VBoxContainer regionListBox;
    private readonly Control queueContainer, cardsContainer;

    private WorldMapState? state;
    private WorldSupplyCost availableSupply;
    private string selectedRegionId = "CHN_EAST";

    public event Action<string, RegionBuildingKind>? BuildRequested;
    public event Action<string>? CancelBuildRequested;
    public event Action<string>? RegionSwitched;

    public RegionBuildModal(Font font, WorldAtlas atlas)
    {
        this.font = font;
        this.atlas = atlas;

        Size = new(1600, 900);
        Visible = false;
        Color = new Color("020c11b4");
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 66;

        sheet = new Panel { Position = new(210, 92), Size = new(1180, 716) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2026"), ThemeTokens.Brass, 8, 2, 24));
        AddChild(sheet);

        ThemeTokens.MakeLabel(sheet, "国家建设总署    /    本土资源勘探与区域基建队列", 26, 16, 520, 20, 12, ThemeTokens.Gold, font);
        titleLabel = ThemeTokens.MakeLabel(sheet, "区域建设与资源开发", 26, 38, 480, 34, 24, ThemeTokens.PaperLight, font);
        supplyLabel = ThemeTokens.MakeLabel(sheet, "", 510, 44, 594, 24, 13, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(sheet, "×", 1122, 18, 36, 36, 19, font, Close);

        // --- LEFT COLUMN: National Development Summary + Controlled Regions Selector ---
        var summaryCard = new Panel { Position = new(24, 86), Size = new(322, 128) };
        summaryCard.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b31"), ThemeTokens.BrassLine, 6, 1));
        sheet.AddChild(summaryCard);
        ThemeTokens.MakeLabel(summaryCard, "全国已建成区域开发总增益", 12, 8, 298, 18, 12, ThemeTokens.GoldBright, font);
        nationalBonusLabel = ThemeTokens.MakeLabel(summaryCard, "", 12, 30, 298, 92, 12, ThemeTokens.Foreground, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

        var regListPanel = new Panel { Position = new(24, 224), Size = new(322, 468) };
        regListPanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0c2329"), ThemeTokens.BrassLine, 6, 1));
        sheet.AddChild(regListPanel);
        ThemeTokens.MakeLabel(regListPanel, "我方实控政区（点击切换建设目标）", 12, 8, 298, 20, 12, ThemeTokens.Gold, font);
        var regScroll = new ScrollContainer
        {
            Position = new(10, 34),
            Size = new(302, 424),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        regListPanel.AddChild(regScroll);
        regionListBox = new VBoxContainer { CustomMinimumSize = new(290, 0), Size = new(290, 0) };
        regionListBox.AddThemeConstantOverride("separation", 6);
        regScroll.AddChild(regionListBox);

        // --- RIGHT TOP: Region Specialty + Active Construction Queue ---
        var queuePanel = new Panel { Position = new(360, 86), Size = new(796, 152) };
        queuePanel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0f2b31"), ThemeTokens.BrassLine, 6, 1));
        sheet.AddChild(queuePanel);

        regionSpecialtyLabel = ThemeTokens.MakeLabel(queuePanel, "", 14, 10, 768, 22, 13, ThemeTokens.GoldBright, font);
        queueTitleLabel = ThemeTokens.MakeLabel(queuePanel, "全国施工队列", 14, 36, 768, 20, 12, ThemeTokens.Dim, font);
        queueContainer = new Control { Position = new(14, 60), Size = new(768, 84) };
        queuePanel.AddChild(queueContainer);

        // --- RIGHT BOTTOM: 6 Buildable Regional Facilities (2x3 Grid) ---
        cardsContainer = new Control { Position = new(360, 248), Size = new(796, 444) };
        sheet.AddChild(cardsContainer);
    }

    private bool inContinuation;

    public void Open(WorldMapState mapState, string regionId, WorldSupplyCost supply, bool continuation = false)
    {
        inContinuation = continuation;
        state = mapState;
        availableSupply = supply;
        if (WorldMapEngine.GetRegionController(atlas, mapState, regionId) == WorldMapEngine.PlayerNationCode)
            selectedRegionId = regionId;
        else
            selectedRegionId = WorldMapEngine.GetControlledRegions(atlas, mapState, WorldMapEngine.PlayerNationCode)
                .FirstOrDefault()?.Id ?? "CHN_EAST";
        Visible = true;
        Render();
    }

    public void RefreshState(WorldMapState mapState, WorldSupplyCost supply, bool continuation = false)
    {
        if (!Visible) return;
        inContinuation = continuation;
        state = mapState;
        availableSupply = supply;
        if (WorldMapEngine.GetRegionController(atlas, mapState, selectedRegionId) != WorldMapEngine.PlayerNationCode)
            selectedRegionId = WorldMapEngine.GetControlledRegions(atlas, mapState, WorldMapEngine.PlayerNationCode)
                .FirstOrDefault()?.Id ?? "CHN_EAST";
        Render();
    }

    public void Close() => Visible = false;

    private void Render()
    {
        if (state == null) return;
        var reg = atlas.Region(selectedRegionId);
        var dev = RegionDevelopmentEngine.GetRegionDev(state, selectedRegionId);
        var natBonus = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, state);
        var activeBuilds = RegionDevelopmentEngine.GetActiveBuilds(state);

        titleLabel.Text = $"{reg.Name}  ·  区域建设与开发";
        supplyLabel.Text = $"可用工业品 {availableSupply.Goods:N0} 件   ·   自由燃油 {availableSupply.Fuel:N0} 份   ·   建设速度 {natBonus.BuildSpeedBonusPct:+0;-0;0}%";

        nationalBonusLabel.Text = natBonus.HasAny
            ? $"每日产油 +{natBonus.DailyFuel} 份   ·   工业品 +{natBonus.DailyGoods} 件\n每日主粮 +{natBonus.DailyGrain} 份   ·   电网 +{natBonus.PowerMwBonus} MW\n军力上限 +{natBonus.MilitaryCapBonus}   ·   续局财政 +{natBonus.DailyTreasury}/日\n已建成设施 {natBonus.TotalCompletedLevels} 级 · 并发槽位 {natBonus.MaxBuildSlots} 席"
            : "尚未建成任何区域开发设施。\n缺油时优先勘探西北与青藏。想提高建造速度，可先在华东长三角建设工业园。";

        int effOil = RegionDevelopmentEngine.GetEffectiveRegionOilYield(atlas, state, selectedRegionId);
        int effInd = RegionDevelopmentEngine.GetEffectiveRegionIndustryYield(atlas, state, selectedRegionId);
        int fortPct = RegionDevelopmentEngine.GetRegionFortBonusPct(state, selectedRegionId);
        string prosp = dev.Prospected ? "已探明油气脉 ✓" : "待勘探";
        regionSpecialtyLabel.Text = $"地质禀赋：{RegionDevelopmentEngine.RegionSpecialtyLabel(reg)}   |   当前产油 {effOil} · 工业 {effInd} · 守备+{fortPct}% · {prosp}";
        queueTitleLabel.Text = $"全国施工队列  {activeBuilds.Length} / {natBonus.MaxBuildSlots}     ·     工业园累计 2 级增加一席，完成「跨区工业大动脉」再增加一席";

        RenderRegionList(activeBuilds);
        RenderQueue(activeBuilds, natBonus.MaxBuildSlots);
        RenderBuildingCards(reg, dev, activeBuilds, natBonus.MaxBuildSlots);
    }

    private void RenderRegionList(ActiveRegionBuild[] activeBuilds)
    {
        ClearChildren(regionListBox);
        if (state == null) return;
        var controlled = WorldMapEngine.GetControlledRegions(atlas, state, WorldMapEngine.PlayerNationCode)
            .OrderByDescending(r => r.OwnerCode == WorldMapEngine.PlayerNationCode)
            .ThenByDescending(r => r.StrategicValue)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .ToArray();

        foreach (var r in controlled)
        {
            var rDev = RegionDevelopmentEngine.GetRegionDev(state, r.Id);
            int buildingCount = activeBuilds.Count(b => b.RegionId == r.Id);
            bool isSelected = r.Id == selectedRegionId;

            var btn = new Button
            {
                CustomMinimumSize = new(288, 54),
                Text = "",
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            ThemeTokens.StyleButton(btn, active: isSelected, primary: false);
            string captureId = r.Id;
            btn.Pressed += () =>
            {
                selectedRegionId = captureId;
                RegionSwitched?.Invoke(captureId);
                Render();
            };

            string tag = r.OwnerCode == WorldMapEngine.PlayerNationCode ? "本土" : "占领";
            string rightTag = buildingCount > 0 ? $"施工中 {buildingCount}" : $"已建 Lv.{rDev.TotalLevels}";
            Color titleCol = isSelected ? ThemeTokens.Ink : ThemeTokens.PaperLight;
            Color subCol = isSelected ? new Color("183234") : ThemeTokens.Dim;
            Color badgeCol = isSelected ? ThemeTokens.Ink : (buildingCount > 0 ? ThemeTokens.GoldBright : ThemeTokens.Mint);

            ThemeTokens.MakeLabel(btn, $"{r.Name}（{tag}）", 10, 6, 178, 22, 13, titleCol, font);
            ThemeTokens.MakeLabel(btn, rightTag, 188, 6, 92, 22, 11, badgeCol, font, HorizontalAlignment.Right);
            ThemeTokens.MakeLabel(btn, RegionDevelopmentEngine.RegionSpecialtyLabel(r), 10, 29, 270, 18, 10, subCol, font);
            regionListBox.AddChild(btn);
        }
    }

    private void RenderQueue(ActiveRegionBuild[] activeBuilds, int maxSlots)
    {
        ClearChildren(queueContainer);
        if (activeBuilds.Length == 0)
        {
            var empty = new Panel { Position = Vector2.Zero, Size = new(768, 78) };
            empty.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0b2025"), new Color("d7b06b30"), 5, 1));
            queueContainer.AddChild(empty);
            ThemeTokens.MakeLabel(empty, "当前全国施工队列空闲（0/" + maxSlots + "）—— 选择下方设施预览成本和收益，确认开工后按日推进。",
                16, 24, 736, 28, 13, ThemeTokens.Dim, font, HorizontalAlignment.Center);
            return;
        }

        int slotW = (768 - (activeBuilds.Length - 1) * 8) / activeBuilds.Length;
        for (int i = 0; i < activeBuilds.Length; i++)
        {
            var b = activeBuilds[i];
            var spec = RegionDevelopmentEngine.Spec(b.Kind);
            string regName = atlas.FindRegion(b.RegionId)?.Name ?? b.RegionId;
            var card = new Panel { Position = new(i * (slotW + 8), 0), Size = new(slotW, 80) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("123239"), ThemeTokens.Gold, 5, 1));
            queueContainer.AddChild(card);

            string label = slotW < 280 ? $"{regName} · {spec.ShortTag}" : $"{regName} · {spec.Name} {b.TargetLevel} 级";
            ThemeTokens.MakeLabel(card, label, 8, 6, slotW - 64, 20, 12, ThemeTokens.GoldBright, font);
            string buildId = b.Id;
            ThemeTokens.MakeButton(card, "中止", slotW - 50, 6, 44, 24, 11, font,
                () => CancelBuildRequested?.Invoke(buildId), danger: true);

            // Progress bar
            float barW = slotW - 20;
            card.AddChild(new ColorRect { Position = new(10, 34), Size = new(barW, 10), Color = new Color("08191e"), MouseFilter = MouseFilterEnum.Ignore });
            card.AddChild(new ColorRect { Position = new(10, 34), Size = new(barW * b.ProgressPct / 100f, 10), Color = ThemeTokens.Mint, MouseFilter = MouseFilterEnum.Ignore });
            ThemeTokens.MakeLabel(card, $"{b.ProgressPct}%   ·   剩余 {b.DaysRemaining} 日",
                10, 50, slotW - 20, 22, 11, ThemeTokens.Foreground, font);
        }
    }

    private void RenderBuildingCards(WorldRegionDef reg, RegionDevelopmentState dev, ActiveRegionBuild[] activeBuilds, int maxSlots)
    {
        ClearChildren(cardsContainer);
        if (state == null) return;

        for (int i = 0; i < RegionDevelopmentEngine.Catalog.Length; i++)
        {
            var spec = RegionDevelopmentEngine.Catalog[i];
            int col = i % 2;
            int row = i / 2;
            var card = new Panel { Position = new(col * 402, row * 148), Size = new(394, 140) };

            int curLv = dev.LevelOf(spec.Kind);
            var inQueue = activeBuilds.FirstOrDefault(b => b.RegionId == reg.Id && b.Kind == spec.Kind);
            bool maxed = curLv >= RegionDevelopmentEngine.MaxBuildingLevel;
            var cost = RegionDevelopmentEngine.ComputeCost(state, spec.Kind, Math.Min(RegionDevelopmentEngine.MaxBuildingLevel, curLv + 1));
            bool queueFull = activeBuilds.Length >= maxSlots;
            bool canAfford = availableSupply.Goods >= cost.Goods && availableSupply.Fuel >= cost.Fuel;
            bool canStart = !maxed && inQueue == null && !queueFull && canAfford;

            Color border = inQueue != null ? ThemeTokens.GoldBright : curLv > 0 ? ThemeTokens.Mint : ThemeTokens.BrassLine;
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d252b"), border, 6, 1));
            cardsContainer.AddChild(card);

            ThemeTokens.MakeLabel(card, $"[{spec.Category}] {spec.Name}", 12, 8, 266, 22, 14, ThemeTokens.PaperLight, font);
            string pips = new string('■', curLv) + new string('□', RegionDevelopmentEngine.MaxBuildingLevel - curLv);
            ThemeTokens.MakeLabel(card, $"{pips}  Lv.{curLv}/{RegionDevelopmentEngine.MaxBuildingLevel}", 278, 8, 104, 22, 12,
                maxed ? ThemeTokens.GoldBright : curLv > 0 ? ThemeTokens.Mint : ThemeTokens.Dim, font, HorizontalAlignment.Right);

            string yieldText = maxed ? spec.EffectSummary : FormatYieldLine(atlas, state, reg, spec.Kind, inContinuation);
            ThemeTokens.MakeLabel(card, yieldText, 12, 34, 370, 38, 13, ThemeTokens.Mint, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);

            string costText = maxed
                ? "本区该类设施已达最高等级"
                : $"造价：工业品 {cost.Goods} 件{(cost.Fuel > 0 ? $" · 燃油 {cost.Fuel} 份" : "")}   ·   工期 {cost.Days} 日";
            ThemeTokens.MakeLabel(card, costText, 12, 76, 370, 20, 11,
                canAfford || maxed ? ThemeTokens.Foreground : ThemeTokens.Alert, font);

            string btnText = maxed ? "已达满级 ✓"
                : inQueue != null ? $"施工中 · {inQueue.ProgressPct}%（剩 {inQueue.DaysRemaining} 日）"
                : queueFull ? $"施工队列已满 ({activeBuilds.Length}/{maxSlots})"
                : !canAfford ? "库存资源不足"
                : $"预览建设  ·  {curLv + 1} 级  →";
            var captureKind = spec.Kind;
            var buildBtn = ThemeTokens.MakeButton(card, btnText, 12, 100, 370, 30, 12, font,
                () => BuildRequested?.Invoke(reg.Id, captureKind), primary: canStart);
            buildBtn.Disabled = !canStart;
        }
    }

    internal static string FormatYieldLine(WorldAtlas atlas, WorldMapState state, WorldRegionDef reg, RegionBuildingKind kind, bool continuation = false)
    {
        if (CivilInvestmentPlanningReader.IsCivilKind(kind))
            return $"竣工规则输入：{CivilInvestmentPlanningReader.FormatPhaseRuleInput(atlas, state, reg.Id, kind, continuation)}";
        var prior = RegionDevelopmentEngine.EvaluateNationalBonus(atlas, state);
        var next = RegionDevelopmentEngine.PreviewCompletedLevel(atlas, state, reg.Id, kind);
        int oil = next.DailyFuel - prior.DailyFuel;
        return kind switch
        {
            RegionBuildingKind.OilProspecting =>
                $"每日燃油 +{oil}" + (RegionDevelopmentEngine.GetRegionDev(state, reg.Id).Prospected ? "" : "  ·  已含首次勘探增产"),
            RegionBuildingKind.IndustrialPark =>
                $"每日工业品 +{next.DailyGoods - prior.DailyGoods}  ·  建设速度 +{next.BuildSpeedBonusPct - prior.BuildSpeedBonusPct}%  ·  续局财政 +{next.DailyTreasury - prior.DailyTreasury}/日" +
                (next.MaxBuildSlots > prior.MaxBuildSlots ? "  ·  施工位 +1" : ""),
            RegionBuildingKind.PowerGrid =>
                $"电网 +{next.PowerMwBonus - prior.PowerMwBonus} MW  ·  每日节油 {oil}  ·  续局财政 +{next.DailyTreasury - prior.DailyTreasury}/日",
            RegionBuildingKind.GranaryFarm =>
                $"每日主粮 +{next.DailyGrain - prior.DailyGrain}  ·  满意度 +0.02/日",
            RegionBuildingKind.ArsenalDock =>
                "军力上限 +18  ·  加快驻区部队的组织度与装备恢复",
            RegionBuildingKind.Fortification =>
                "当地驻防战力 +18%  ·  满级累计 +54%",
            _ => ""
        };
    }

    private static void ClearChildren(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (Visible && ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb
            && !sheet.GetRect().HasPoint(mb.Position))
        {
            Close();
            AcceptEvent();
        }
    }
}
