using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Content pack & MOD manager implementing GDD 10 §9.5-9.6:
/// pack discovery, enable/disable toggles, live PackCheck dependency/conflict report,
/// provenance inspection, base-only reset, and safe reload into a new session.
/// </summary>
public sealed partial class ModManagerView : Panel
{
    private readonly Font font;
    private readonly Scenario baseScenario;

    private readonly Label activeSummary;
    private readonly Label statusLabel;
    private readonly Label reportTitle;
    private readonly Label reportMeta;
    private readonly VBoxContainer packListBox;
    private readonly VBoxContainer reportListBox;
    private readonly Button btnApply;

    private readonly List<DiscoveredPack> discovered = [];
    private readonly HashSet<string> enabledDirs = new(StringComparer.Ordinal);
    private string[] activeDirs = [];
    private CompiledContent previewCompiled;
    private string? customStatus;
    private bool customAlert;

    public event Action<CompiledContent, string[]>? ApplyRequested;
    public event Action? CloseRequested;

    public ModManagerView(Font font, Scenario baseScenario)
    {
        this.font = font;
        this.baseScenario = baseScenario;
        previewCompiled = PackCompiler.BaseOnly(baseScenario);

        Position = new(100, 118);
        Size = new(676, 656);
        Visible = false;
        ZIndex = 34;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("0a2024f8"), ThemeTokens.Brass, 8, 2, 18, new(0, 6)));

        ThemeTokens.MakeLabel(this, "内容扩展与规则包  /  PACKCHECK", 22, 14, 340, 20, 12, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "扩展包管理器", 22, 34, 240, 30, 22, ThemeTokens.PaperLight, font);
        activeSummary = ThemeTokens.MakeLabel(this, "", 252, 40, 360, 22, 11, ThemeTokens.Mint, font, HorizontalAlignment.Right);
        ThemeTokens.MakeButton(this, "×", 624, 18, 32, 32, 18, font, () => CloseRequested?.Invoke());

        // Action bar (GDD 10 §9.5 four core launcher actions)
        ThemeTokens.MakeButton(this, "仅基础内容", 22, 74, 112, 32, 12, font, SelectBaseOnly);
        ThemeTokens.MakeButton(this, "检查依赖与冲突", 142, 74, 134, 32, 12, font, RunValidation);
        ThemeTokens.MakeButton(this, "复制当前组合", 284, 74, 120, 32, 12, font, CopyActiveCombo);
        btnApply = ThemeTokens.MakeButton(this, "应用并重载新局", 412, 74, 242, 32, 13, font, ApplySelection, primary: true);

        // Left column: discovered MOD packs
        ThemeTokens.MakeLabel(this, "已发现扩展包（勾选后校验生效）", 22, 118, 286, 20, 12, ThemeTokens.Gold, font);
        var leftFrame = new Panel { Position = new(22, 142), Size = new(296, 466) };
        leftFrame.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("0d262b"), ThemeTokens.BrassLine, 6, 1));
        AddChild(leftFrame);

        var leftScroll = new ScrollContainer
        {
            Position = new(8, 8),
            Size = new(280, 450),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftFrame.AddChild(leftScroll);
        packListBox = new VBoxContainer { CustomMinimumSize = new(272, 0), Size = new(272, 0) };
        packListBox.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(packListBox);

        // Right column: archival parchment PackCheck diagnostic & provenance sheet
        var sheet = new Panel { Position = new(332, 118), Size = new(322, 490) };
        sheet.AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(ThemeTokens.Paper, ThemeTokens.PaperBorder, 6, 2, 10));
        AddChild(sheet);

        reportTitle = ThemeTokens.MakeLabel(sheet, "PackCheck 校验通过", 16, 12, 290, 24, 16, new Color("1f6b56"), font);
        reportMeta = ThemeTokens.MakeLabel(sheet, "", 16, 36, 290, 44, 11, ThemeTokens.PaperMuted, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        sheet.AddChild(new ColorRect { Position = new(16, 86), Size = new(290, 1), Color = ThemeTokens.PaperRule });

        var rightScroll = new ScrollContainer
        {
            Position = new(14, 94),
            Size = new(294, 384),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        sheet.AddChild(rightScroll);
        reportListBox = new VBoxContainer { CustomMinimumSize = new(284, 0), Size = new(284, 0) };
        reportListBox.AddThemeConstantOverride("separation", 8);
        rightScroll.AddChild(reportListBox);

        // Footer status bar
        statusLabel = ThemeTokens.MakeLabel(this, "", 22, 618, 632, 24, 11, ThemeTokens.Dim, font);
    }

    public void Bind(IEnumerable<string> modRoots, CompiledContent activeCompiled, IEnumerable<string> currentActiveDirs)
    {
        discovered.Clear();
        var seenDirs = new HashSet<string>(StringComparer.Ordinal);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string root in modRoots.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            foreach (var p in PackCompiler.Discover(root))
            {
                if (!seenDirs.Add(p.Directory)) continue;
                if (p.Manifest != null && !seenIds.Add(p.Manifest.Id)) continue;
                discovered.Add(p);
            }
        }

        activeDirs = currentActiveDirs.Select(Path.GetFullPath).ToArray();
        enabledDirs.Clear();
        foreach (string d in activeDirs) enabledDirs.Add(d);

        activeSummary.Text = activeCompiled.LoadedPacks.Length == 0
            ? $"当前运行：仅基础剧本 · 指纹 {activeCompiled.CatalogFingerprint[..10]}"
            : $"当前运行：基础 + {activeCompiled.LoadedPacks.Length} 个扩展 · 指纹 {activeCompiled.CatalogFingerprint[..10]}";

        customStatus = null;
        customAlert = false;
        RunValidation();
    }

    private void SelectBaseOnly()
    {
        enabledDirs.Clear();
        customStatus = "已切换预览为「仅基础内容」（点击「应用并重载新局」生效）。";
        customAlert = false;
        RunValidation();
    }

    private void CopyActiveCombo()
    {
        string combo = string.Join(", ", previewCompiled.PackOrder);
        DisplayServer.ClipboardSet(combo);
        customStatus = $"已复制内容包组合清单：{combo}";
        customAlert = false;
        RenderReport();
    }

    private void ApplySelection()
    {
        RunValidation();
        if (!previewCompiled.Success)
        {
            customStatus = "存在依赖或冲突错误，已阻止应用。请先根据右侧报告修复。";
            customAlert = true;
            RenderReport();
            return;
        }
        var selectedDirs = discovered
            .Where(d => enabledDirs.Contains(d.Directory))
            .Select(d => d.Directory)
            .ToArray();
        ApplyRequested?.Invoke(previewCompiled, selectedDirs);
    }

    private void RunValidation()
    {
        var selectedDirs = discovered
            .Where(d => enabledDirs.Contains(d.Directory))
            .Select(d => d.Directory)
            .ToArray();
        previewCompiled = selectedDirs.Length == 0
            ? PackCompiler.BaseOnly(baseScenario)
            : PackCompiler.Compile(baseScenario, selectedDirs);

        RenderPackList();
        RenderReport();
    }

    private void RenderPackList()
    {
        foreach (var child in packListBox.GetChildren()) child.QueueFree();

        if (discovered.Count == 0)
        {
            var empty = new Label
            {
                Text = "未在内容目录发现扩展包。\n可将自制 MOD 目录放入 user://mods/ 后重新打开本界面。",
                CustomMinimumSize = new(266, 70),
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            empty.AddThemeFontOverride("font", font);
            empty.AddThemeFontSizeOverride("font_size", 12);
            empty.AddThemeColorOverride("font_color", ThemeTokens.Dim);
            packListBox.AddChild(empty);
            return;
        }

        foreach (var pack in discovered)
        {
            bool isChecked = enabledDirs.Contains(pack.Directory);
            bool isActive = activeDirs.Contains(pack.Directory, StringComparer.Ordinal);
            var card = new Panel { CustomMinimumSize = new(268, 126), Size = new(268, 126), ClipContents = true };
            card.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                isChecked ? new Color("153b40") : new Color("102c32"),
                !pack.Valid ? ThemeTokens.Alert : isChecked ? ThemeTokens.Gold : ThemeTokens.BrassLine, 6, isChecked ? 2 : 1));
            packListBox.AddChild(card);

            string title = pack.Manifest?.Name ?? pack.Manifest?.Id ?? pack.FolderName;
            string idVer = pack.Manifest != null ? $"{pack.Manifest.Id}  v{pack.Manifest.Version}  API {pack.Manifest.Api}" : $"目录：{pack.FolderName}（清单异常）";
            string desc = pack.Manifest?.Description ?? (pack.Diagnostics.FirstOrDefault()?.Message ?? "声明式 JSON 规则扩展包");

            var toggleBtn = ThemeTokens.MakeButton(card, isChecked ? "✓" : " ", 10, 12, 26, 26, 14, font, () =>
            {
                if (enabledDirs.Contains(pack.Directory)) enabledDirs.Remove(pack.Directory);
                else enabledDirs.Add(pack.Directory);
                customStatus = null;
                RunValidation();
            }, primary: isChecked);
            toggleBtn.TooltipText = isChecked ? "点击取消勾选此扩展包" : "点击启用此扩展包";

            ThemeTokens.MakeLabel(card, title, 44, 10, 148, 22, 14, ThemeTokens.PaperLight, font);
            string badge = !pack.Valid ? "清单错误" : isActive && isChecked ? "运行中" : isChecked ? "待应用" : "未启用";
            Color badgeCol = !pack.Valid ? ThemeTokens.Alert : isActive && isChecked ? ThemeTokens.Mint : isChecked ? ThemeTokens.GoldBright : ThemeTokens.Dim;
            ThemeTokens.MakeLabel(card, badge, 194, 12, 64, 20, 11, badgeCol, font, HorizontalAlignment.Right);

            ThemeTokens.MakeLabel(card, idVer, 44, 34, 214, 18, 10, ThemeTokens.Gold, font);
            var descLbl = ThemeTokens.MakeLabel(card, desc, 12, 56, 244, 62, 11, ThemeTokens.Dim, font,
                HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            descLbl.CustomMinimumSize = new(244, 62);
        }
    }

    private void RenderReport()
    {
        foreach (var child in reportListBox.GetChildren()) child.QueueFree();

        bool ok = previewCompiled.Success;
        reportTitle.Text = ok
            ? (previewCompiled.LoadedPacks.Length > 0 ? $"PackCheck 校验通过（+{previewCompiled.LoadedPacks.Length} 扩展）" : "PackCheck 校验通过（仅基础内容）")
            : $"PackCheck 发现 {previewCompiled.Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error)} 项错误";
        reportTitle.AddThemeColorOverride("font_color", ok ? new Color("1f6b56") : ThemeTokens.Vermilion);

        string orderText = string.Join(" → ", previewCompiled.PackOrder);
        reportMeta.Text = $"拓扑顺序：{orderText}\n目录指纹：{previewCompiled.CatalogFingerprint[..16]}";

        bool selectionMatchesActive = enabledDirs.SetEquals(activeDirs);
        btnApply.Disabled = !ok;
        btnApply.Text = !ok
            ? "存在错误，无法应用"
            : selectionMatchesActive
                ? "以当前组合重开新局"
                : "应用扩展组合并重载新局";

        if (!ok)
        {
            foreach (var d in previewCompiled.Diagnostics)
            {
                var box = new Panel { CustomMinimumSize = new(278, 86) };
                box.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(new Color("f4dfd6"), ThemeTokens.Vermilion, 4, 1));
                reportListBox.AddChild(box);
                ThemeTokens.MakeLabel(box, $"[{d.Code}] {d.PackId} · {d.File}", 10, 6, 258, 18, 11, ThemeTokens.Vermilion, font);
                ThemeTokens.MakeLabel(box, $"{d.Message}\n建议：{d.FixHint}", 10, 26, 258, 56, 11, ThemeTokens.PaperInk, font,
                    HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
            }
        }
        else
        {
            // Provenance entries: highlight MOD entries first, then base routes.
            var orderedProv = previewCompiled.Provenance
                .OrderBy(p => p.SourcePackId == PackCompiler.BasePackId ? 1 : 0)
                .ToArray();

            var hdr = new Label { Text = $"来源反查表（共 {orderedProv.Length} 条线路定义）", CustomMinimumSize = new(278, 20) };
            hdr.AddThemeFontOverride("font", font);
            hdr.AddThemeFontSizeOverride("font_size", 12);
            hdr.AddThemeColorOverride("font_color", ThemeTokens.PaperInk);
            reportListBox.AddChild(hdr);

            foreach (var entry in orderedProv)
            {
                bool isMod = entry.SourcePackId != PackCompiler.BasePackId;
                int rowH = isMod ? 76 : 48;
                var row = new Panel { CustomMinimumSize = new(278, rowH), Size = new(278, rowH), ClipContents = true };
                row.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(
                    isMod ? new Color("dfece3") : new Color("ebe0c6"),
                    isMod ? new Color("257a62") : ThemeTokens.PaperRule, 4, 1));
                reportListBox.AddChild(row);

                string tag = isMod ? $"[{entry.Operation}] {entry.SourcePackId}" : "[base] 基础剧本";
                ThemeTokens.MakeLabel(row, $"{tag}  ·  {entry.TargetId}", 10, 5, 258, 18, 10,
                    isMod ? new Color("1f6b56") : ThemeTokens.PaperMuted, font);
                var sumLbl = ThemeTokens.MakeLabel(row, entry.Summary, 10, 24, 258, rowH - 28, 11, ThemeTokens.PaperInk, font,
                    HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
                sumLbl.CustomMinimumSize = new(258, rowH - 28);
            }

            var lockNote = new Label
            {
                Text = previewCompiled.Scenario.HasReliefRoutes
                    ? "提示：启用备用线 MOD 后不会改变原 6 条基准路线；须在「调度工作台」中开启「备用线分流」才会启用该线。新局存档会自动锁定本次内容包指纹。"
                    : "提示：当前仅启用基础剧本。勾选「备用燃油专线」并重载后，可在春耕调度中体验备用线分流。",
                CustomMinimumSize = new(278, 64),
                AutowrapMode = TextServer.AutowrapMode.Arbitrary
            };
            lockNote.AddThemeFontOverride("font", font);
            lockNote.AddThemeFontSizeOverride("font_size", 11);
            lockNote.AddThemeColorOverride("font_color", ThemeTokens.PaperMuted);
            reportListBox.AddChild(lockNote);
        }

        statusLabel.Text = customStatus ?? "内容包严格采用声明式 JSON 校验，不运行外部脚本；变更扩展组合将在开新局时锁定生效。";
        statusLabel.AddThemeColorOverride("font_color", customAlert ? ThemeTokens.Alert : ThemeTokens.Dim);
    }
}
