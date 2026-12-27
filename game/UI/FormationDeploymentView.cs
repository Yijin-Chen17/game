using System;
using System.Linq;
using Godot;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Pauses the map and previews the same transfer that will be submitted to the session.</summary>
public sealed partial class FormationDeploymentView : ColorRect
{
    private readonly WorldAtlas atlas;
    private readonly Font font;
    private readonly Panel sheet;
    private readonly Label title, situation, comparison, costs;
    private readonly Button confirm;
    private readonly Control table;
    private readonly ScrollContainer scroll;
    private readonly Label[] headings;
    private WorldMapState snapshot = null!;
    private WorldRegionDef target = null!;
    private WorldFormation? selection;
    private Button? selectedRow;
    public event Action<string, string>? Confirmed;

    public FormationDeploymentView(Font font, WorldAtlas atlas)
    {
        this.font = font;
        this.atlas = atlas;
        Size = new(1600, 900);
        Visible = false;
        Color = new Color("020c11af");
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 67;
        sheet = new Panel { Position = new(371, 128), Size = new(858, 644) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0b2229"), ThemeTokens.Brass, 6, 1, 24));
        AddChild(sheet);
        ThemeTokens.MakeLabel(sheet, "国家协调委员会    /    前线调防", 28, 17, 540, 22, 13, ThemeTokens.Gold, font);
        title = ThemeTokens.MakeLabel(sheet, "", 28, 43, 520, 36, 25, ThemeTokens.PaperLight, font);
        situation = ThemeTokens.MakeLabel(sheet, "", 28, 84, 800, 24, 15, ThemeTokens.Mint, font);
        ThemeTokens.MakeButton(sheet, "×", 790, 22, 40, 36, 20, font, Close);
        headings = new[] { 42, 123, 333, 525, 677 }.Select(x =>
            ThemeTokens.MakeLabel(sheet, "", x, 118, 180, 24, 13, ThemeTokens.Dim, font)).ToArray();
        scroll = new ScrollContainer
        {
            Position = new(28, 147), Size = new(810, 346),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        sheet.AddChild(scroll);
        table = new Control { CustomMinimumSize = new(790, 346) };
        scroll.AddChild(table);
        comparison = ThemeTokens.MakeLabel(sheet, "", 28, 503, 805, 29, 16, ThemeTokens.GoldBright, font);
        costs = ThemeTokens.MakeLabel(sheet, "", 28, 536, 805, 25, 14, ThemeTokens.Paper, font);
        ThemeTokens.MakeButton(sheet, "取消    Esc", 501, 579, 125, 41, 15, font, Close);
        confirm = ThemeTokens.MakeButton(sheet, "确认调防", 638, 579, 192, 41, 16, font, Commit, primary: true);
        ThemeTokens.MakeLabel(sheet, "战备由组织度和装备状态决定。防守中的编队不能撤离。", 28, 578, 457, 42, 13, ThemeTokens.Dim, font);
    }

    private void ResetTable(WorldMapState state, string[] columns)
    {
        snapshot = state;
        selection = null;
        selectedRow = null;
        confirm.Disabled = true;
        confirm.Text = "确认调防";
        scroll.ScrollVertical = 0;
        for (int i = 0; i < columns.Length; i++) headings[i].Text = columns[i];
        foreach (var child in table.GetChildren())
        {
            table.RemoveChild(child);
            child.QueueFree();
        }
        table.CustomMinimumSize = new(790, 346);
        costs.Text = $"调防消耗 {WorldMapEngine.EffectiveRedeployOrgCost(state)} 组织度。抵达后立即参与防守，{WorldMapEngine.RedeployDays} 日内不能再次调动或出击。";
        Visible = true;
    }

    public void Open(WorldMapState state, string id)
    {
        ResetTable(state, ["兵种", "常备编队", "当前驻地", "战备", "调动状态"]);
        target = atlas.Region(id);
        title.Text = $"增援  ·  {target.Name}";
        var enemy = WorldMapEngine.FindActiveOperationForRegion(state, id);
        int defense = WorldMapEngine.GarrisonPower(atlas, state, id);
        situation.Text = enemy is { IsPlayerAttack: false }
            ? $"驻防 {defense}    /    {atlas.Nation(enemy.AttackerCode).Name}反攻 {state.NationStrength[enemy.AttackerCode]}    ·    距决战 {enemy.DaysRemaining} 日"
            : $"当前驻防 {defense}    ·    {(target.IsCoastal ? "沿海基地，可部署陆海空编队" : "内陆防区，可部署陆空编队")}";
        situation.AddThemeColorOverride("font_color", enemy == null ? ThemeTokens.Mint : ThemeTokens.Amber);
        int index = 0, available = 0;
        foreach (var f in WorldMapEngine.GetFormations(state).OrderBy(f => f.Domain).ThenBy(f => f.Id, StringComparer.Ordinal))
        {
            var block = WorldMapEngine.TransferBlock(state, f, target);
            var row = AddRow(index++, f, target);
            row.Disabled = block != null;
            if (!row.Disabled) available++;
            var (domain, tint) = f.Domain switch
            {
                MilitaryDomain.Ground => ("陆军", ThemeTokens.GoldBright),
                MilitaryDomain.Air => ("空军", new Color("8acaf0")),
                _ => ("海军", ThemeTokens.Mint)
            };
            var ink = row.Disabled ? ThemeTokens.Dim : ThemeTokens.PaperLight;
            ThemeTokens.MakeLabel(row, domain, 14, 0, 70, 44, 14, tint, font);
            int rank = WorldMapEngine.VeterancyRank(f);
            string rankTag = rank > 0 ? $" {WorldMapEngine.VeterancyLabel(rank)}" : "";
            ThemeTokens.MakeLabel(row, $"{f.Id}   {f.Name}{rankTag}", 95, 0, 206, 44, 14, ink, font);
            ThemeTokens.MakeLabel(row, atlas.Region(f.RegionId).Name, 305, 0, 184, 44, 14, ink, font);
            int readiness = WorldMapEngine.Readiness(f);
            ThemeTokens.MakeLabel(row, $"{readiness}%", 497, 0, 56, 44, 14, ink, font);
            row.AddChild(new ColorRect { Position = new(549, 19), Size = new(72, 6), Color = new Color("071c22"), MouseFilter = MouseFilterEnum.Ignore });
            row.AddChild(new ColorRect { Position = new(549, 19), Size = new(readiness * .72f, 6), Color = tint, MouseFilter = MouseFilterEnum.Ignore });
            ThemeTokens.MakeLabel(row, block ?? "可调防   →", 649, 0, 145, 44, 14, block == null ? ThemeTokens.Mint : ThemeTokens.Dim, font);
        }
        comparison.Text = available == 0 ? "当前没有能调入本区的编队" : $"选择一支编队，预览两地防守变化    ·    可调动 {available} 支";
    }

    public void OpenForUnit(WorldMapState state, string formationId)
    {
        var unit = WorldMapEngine.GetFormations(state).Single(f => f.Id == formationId);
        ResetTable(state, ["防区", "目的地", "驻防兵力", "增援后", "调动状态"]);
        title.Text = $"调动  ·  {unit.Id}  {unit.Name}";
        situation.Text = $"当前驻地   {atlas.Region(unit.RegionId).Name}      /      战备 {WorldMapEngine.Readiness(unit)}%      /      组织度 {unit.Org}";
        situation.AddThemeColorOverride("font_color", ThemeTokens.Mint);
        comparison.Text = "选择目的地，对比调动前后的防守兵力。遭遇反攻的地区排在前面。";
        int index = 0;
        foreach (var destination in WorldMapEngine.GetControlledRegions(atlas, state, WorldMapEngine.PlayerNationCode)
            .OrderByDescending(r => WorldMapEngine.FindActiveOperationForRegion(state, r.Id) != null))
        {
            var row = AddRow(index++, unit, destination);
            var preview = WorldMapEngine.RedeployFormation(atlas, state, unit.Id, destination.Id);
            row.Disabled = !preview.Success;
            var battle = WorldMapEngine.FindActiveOperationForRegion(state, destination.Id);
            var ink = row.Disabled ? ThemeTokens.Dim : ThemeTokens.PaperLight;
            string status = WorldMapEngine.TransferBlock(state, unit, destination) ?? (battle != null ? "反攻中 · 增援" : "可调防   →");
            ThemeTokens.MakeLabel(row, destination.IsCoastal ? "沿海" : "内陆", 14, 0, 70, 44, 14, ThemeTokens.GoldBright, font);
            ThemeTokens.MakeLabel(row, destination.Name, 95, 0, 206, 44, 15, ink, font);
            ThemeTokens.MakeLabel(row, $"{WorldMapEngine.GarrisonPower(atlas, state, destination.Id)}", 305, 0, 150, 44, 15, ink, font);
            ThemeTokens.MakeLabel(row, preview.Success ? $"{WorldMapEngine.GarrisonPower(atlas, preview.State, destination.Id)}" : "—",
                497, 0, 120, 44, 15, ink, font);
            ThemeTokens.MakeLabel(row, status, 649, 0, 140, 44, 14,
                row.Disabled ? ThemeTokens.Dim : battle == null ? ThemeTokens.Mint : ThemeTokens.Amber, font);
        }
        table.CustomMinimumSize = new(790, index * 50 - 6);
    }

    private Button AddRow(int index, WorldFormation unit, WorldRegionDef destination)
    {
        Button row = null!;
        row = ThemeTokens.MakeButton(table, "", 0, index * 50, 790, 44, 14, font, () =>
        {
            target = destination;
            Select(unit, row);
        });
        return row;
    }

    private void Select(WorldFormation unit, Button row)
    {
        var preview = WorldMapEngine.RedeployFormation(atlas, snapshot, unit.Id, target.Id);
        if (!preview.Success) return;
        if (selectedRow != null) ThemeTokens.StyleButton(selectedRow);
        selectedRow = row;
        selection = unit;
        var highlight = ThemeTokens.MakeButtonBox(new Color("1c4143"), ThemeTokens.Gold, 4, 2);
        row.AddThemeStyleboxOverride("normal", highlight);
        row.AddThemeStyleboxOverride("hover", highlight);
        string Change(string id) => $"{WorldMapEngine.GarrisonPower(atlas, snapshot, id)} → {WorldMapEngine.GarrisonPower(atlas, preview.State, id)}";
        comparison.Text = $"驻防兵力     {atlas.Region(unit.RegionId).Name}   {Change(unit.RegionId)}       /       {target.Name}   {Change(target.Id)}";
        int orgCost = WorldMapEngine.EffectiveRedeployOrgCost(snapshot);
        costs.Text = $"组织度 {unit.Org} → {unit.Org - orgCost}    ·    立即参与防守，第 {snapshot.CurrentDay + WorldMapEngine.RedeployDays} 日起可再次调动。";
        confirm.Text = $"确认调动 {unit.Id}";
        confirm.Disabled = false;
    }

    private void Commit()
    {
        if (selection == null || !Visible) return;
        Visible = false;
        Confirmed?.Invoke(selection.Id, target.Id);
    }

    public void Close() => Visible = false;

    public override void _GuiInput(InputEvent ev)
    {
        if (Visible && ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb
            && !sheet.GetRect().HasPoint(mb.Position))
        {
            Close();
            AcceptEvent();
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible) return;
        if (ev is InputEventKey { Pressed: true, Echo: false } key
            && key.Keycode is Key.Enter or Key.KpEnter && !confirm.Disabled)
        {
            Commit();
            GetViewport().SetInputAsHandled();
        }
    }
}
