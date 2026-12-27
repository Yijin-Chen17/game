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

    public void Open(WorldMapState mapState, string regionId, WorldSupplyCost supply)
    {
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

    public void RefreshState(WorldMapState mapState, WorldSupplyCost supply)
    {
        if (!Visible) return;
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

        titleLabel.Text = $"{reg.Name}  ·  区域建设与资源挖掘";
        supplyLabel.Text = $"可用工业品 {availableSupply.Goods:N0} 件   ·   自由燃油 {availableSupply.Fuel:N0} 份   ·   建造提速 +{natBonus.BuildSpeedBonusPct}%";

        nationalBonusLabel.Text = natBonus.HasAny
            ? $"每日产油 +{natBonus.DailyFuel} 份   ·   工业品 +{natBonus.DailyGoods} 件\n每日主粮 +{natBonus.DailyGrain} 份   ·   电网 +{natBonus.PowerMwBonus} MW\n军力上限 +{natBonus.MilitaryCapBonus}   ·   续局财政 +{natBonus.DailyTreasury}/日\n已建成设施 {natBonus.TotalCompletedLevels} 级 · 并发槽位 {natBonus.MaxBuildSlots} 席"
            : "尚未建成任何区域开发设施。\n建议优先在「中西部腹地 / 华北东北」开展能源勘探缓解油荒，或在「华东长三角」扩建现代工业园区加快全国建造！";

        int effOil = RegionDevelopmentEngine.GetEffectiveRegionOilYield(atlas, state, selectedRegionId);
        int effInd = RegionDevelopmentEngine.GetEffectiveRegionIndustryYield(atlas, state, selectedRegionId);
        int fortPct = RegionDevelopmentEngine.GetRegionFortBonusPct(state, selectedRegionId);
        string prosp = dev.Prospected ? "已探明油气脉 ✓" : "待勘探";
        regionSpecialtyLabel.Text = $"地质禀赋：{RegionDevelopmentEngine.RegionSpecialtyLabel(reg)}   |   当前产油 {effOil} · 工业 {effInd} · 守备+{fortPct}% · {prosp}";
        queueTitleLabel.Text = $"全国施工队列 ({activeBuilds.Length}/{natBonus.MaxBuildSlots})   ·   建设工业园区达 2 级即可解锁第 3 施工槽位";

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
            ThemeTokens.MakeLabel(empty, "当前全国施工队列空闲（0/" + maxSlots + "）—— 点击下方任意设施卡片即可立即开工，逐日推进自动竣工投产。",
                16, 24, 736, 28, 13, ThemeTokens.Dim, font, HorizontalAlignment.Center);
            return;
        }

        int slotW = activeBuilds.Length <= 2 ? 378 : 250;
        for (int i = 0; i < activeBuilds.Length; i++)
        {
            var b = activeBuilds[i];
            var spec = RegionDevelopmentEngine.Spec(b.Kind);
            string regName = atlas.FindRegion(b.RegionId)?.Name ?? b.RegionId;
            var card = new Panel { Position = new(i * (slotW + 10), 0), Size = new(slotW, 80) };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("123239"), ThemeTokens.Gold, 5, 1));
            queueContainer.AddChild(card);

            ThemeTokens.MakeLabel(card, $"{regName} · {spec.Name} Lv.{b.TargetLevel}", 10, 6, slotW - 84, 20, 12, ThemeTokens.GoldBright, font);
            string buildId = b.Id;
            ThemeTokens.MakeButton(card, "中止", slotW - 68, 6, 58, 24, 11, font,
                () => CancelBuildRequested?.Invoke(buildId), danger: true);

            // Progress bar
            float barW = slotW - 20;
            card.AddChild(new ColorRect { Position = new(10, 34), Size = new(barW, 10), Color = new Color("08191e"), MouseFilter = MouseFilterEnum.Ignore });
            card.AddChild(new ColorRect { Position = new(10, 34), Size = new(barW * b.ProgressPct / 100f, 10), Color = ThemeTokens.Mint, MouseFilter = MouseFilterEnum.Ignore });
            ThemeTokens.MakeLabel(card, $"进度 {b.ProgressPct}%  ·  剩余 {b.DaysRemaining} 日（中止退还 50% 工业品）",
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

            string yieldText = FormatYieldLine(reg, spec.Kind);
            ThemeTokens.MakeLabel(card, yieldText, 12, 34, 370, 38, 12, ThemeTokens.Mint, font,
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
                : $"开工建设 Lv.{curLv + 1}  →";
            var captureKind = spec.Kind;
            var buildBtn = ThemeTokens.MakeButton(card, btnText, 12, 100, 370, 30, 12, font,
                () => BuildRequested?.Invoke(reg.Id, captureKind), primary: canStart);
            buildBtn.Disabled = !canStart;
        }
    }

    private static string FormatYieldLine(WorldRegionDef reg, RegionBuildingKind kind)
    {
        var (fuel, goods, grain, powerMw, fortPct) = RegionDevelopmentEngine.ComputeSingleLevelDelta(reg, kind);
        return kind switch
        {
            RegionBuildingKind.OilProspecting =>
                $"本区每级：自主产油 +{fuel} 份/日" + (RegionDevelopmentEngine.GetOilAffinityPct(reg) > 120 ? "（★ 富矿勘探加成！）" : "（首级触发地质勘探 +4/日）"),
            RegionBuildingKind.IndustrialPark =>
                $"本区每级：工业品 +{goods} 件/日 · 财政 +12/日 · 全国建造提速 +10%" + (RegionDevelopmentEngine.GetIndustryAffinityPct(reg) > 115 ? " ★" : ""),
            RegionBuildingKind.PowerGrid =>
                $"本区每级：全国供电 +{powerMw} MW · 电气替代节油 +{fuel} 份/日",
            RegionBuildingKind.GranaryFarm =>
                $"本区每级：主粮 +{grain} 份/日 · 民生满意度缓冲 +0.02/日",
            RegionBuildingKind.ArsenalDock =>
                "本区每级：国家军力上限 +18 · 驻区编队每日组织度/完好恢复大幅提速",
            RegionBuildingKind.Fortification =>
                $"本区每级：区域驻防战力永久 +{fortPct}%（满级 +54%），强力克制敌军反攻",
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
