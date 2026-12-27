using Godot;
using System;
using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>
/// Unified Strategic Bureaus navigation bar rendered directly above any open S6/S7 bureau view.
/// Unifies 6 scattered panels (外交/军务/工民/东亚15区/未来档案/14年续局) into one seamless tab group.
/// </summary>
public sealed partial class BureauNavBar : Panel
{
    private readonly Font font;
    private readonly Dictionary<string, (Button Btn, Label Badge)> tabs = new(StringComparer.Ordinal);

    public event Action<string>? BureauSelected;
    public event Action? CloseAllRequested;

    public BureauNavBar(Font font)
    {
        this.font = font;
        Position = new(245, 74);
        Size = new(1130, 38);
        Visible = false;
        ZIndex = 40;
        AddThemeStyleboxOverride("panel", ThemeTokens.MakePanel(new Color("091e22fa"), ThemeTokens.Brass, 7, 1, 14, new(0, 3)));

        ThemeTokens.MakeLabel(this, "战略司局", 14, 9, 64, 20, 11, ThemeTokens.Gold, font);
        AddChild(new ColorRect { Position = new(82, 8), Size = new(1, 22), Color = ThemeTokens.BrassLine, MouseFilter = MouseFilterEnum.Ignore });

        (string Key, string Label)[] defs =
        [
            ("diplomacy", "外事 · V"),
            ("military", "军务 · G"),
            ("governance", "工民 · N"),
            ("theater", "东亚15区 · T"),
            ("vision", "档案愿景 · H"),
            ("grand", "14年续局 · Y")
        ];

        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            int x = 94 + i * 158;
            var btn = ThemeTokens.MakeButton(this, d.Label, x, 5, 148, 28, 11, font, () => BureauSelected?.Invoke(d.Key));
            var badge = ThemeTokens.MakeLabel(btn, "", 116, 1, 28, 26, 9, ThemeTokens.Alert, font, HorizontalAlignment.Right, VerticalAlignment.Center);
            badge.MouseFilter = MouseFilterEnum.Ignore;
            tabs[d.Key] = (btn, badge);
        }

        ThemeTokens.MakeButton(this, "返回地图  Esc", 1046, 5, 76, 28, 10, font, () => CloseAllRequested?.Invoke());
    }

    public void Bind(string activeKey, CampaignSession session)
    {
        foreach (var (key, pair) in tabs)
        {
            bool active = key == activeKey;
            ThemeTokens.StyleButton(pair.Btn, active: active, primary: active);
            string b = "";
            Color bCol = ThemeTokens.Alert;
            if (key == "theater")
            {
                int blk = session.TheaterDirective.BlockedZones?.Length ?? 0;
                if (blk > 0) { b = $"封{blk}"; bCol = active ? ThemeTokens.Ink : ThemeTokens.Alert; }
            }
            else if (key == "grand")
            {
                if (session.GrandCampaign?.PendingDecision != null) { b = "●"; bCol = active ? ThemeTokens.Ink : ThemeTokens.Alert; }
                else if (session.World.Complete) { b = "新"; bCol = active ? ThemeTokens.Ink : ThemeTokens.Mint; }
            }
            else if (key == "diplomacy")
            {
                var dip = DiplomacyEngine.EvaluateSession(session);
                if (dip.Coalition.Stage >= CoalitionStage.CommonNote) { b = $"阶{(int)dip.Coalition.Stage}"; bCol = active ? ThemeTokens.Ink : ThemeTokens.Amber; }
            }
            else if (key == "vision" && session.StrategyDirective.Mode == VictoryMode.Sandbox)
            {
                b = "沙";
                bCol = active ? ThemeTokens.Ink : ThemeTokens.Mint;
            }
            pair.Badge.Text = b;
            pair.Badge.AddThemeColorOverride("font_color", bCol);
        }
    }
}
