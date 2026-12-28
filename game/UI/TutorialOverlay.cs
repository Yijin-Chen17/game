using Godot;
using System;
using System.Linq;
using Tide.Sim;

namespace Tide.Client.UI;

/// <summary>Practice on an isolated map. No references to the player's live session or saves.</summary>
public sealed partial class TutorialOverlay : Control
{
    private readonly WorldAtlas atlas;
    private readonly WorldMapCanvas map;
    private readonly WorldOrders orders;
    private readonly FormationDeploymentView deployment;
    private readonly TradeDesk tradeDesk;
    private readonly Button skipDays;
    public bool CloseDeployment()
    {
        if (tradeDesk.Visible) { tradeDesk.Close(); return true; }
        if (!deployment.Visible) return false;
        deployment.Close();
        return true;
    }
    private readonly Label stepLabel, heading, instruction, report, country, goal;
    private readonly Button exit, finish, advance;
    private readonly Control contracts;
    private WorldMapState state = null!;
    private Scenario scenario = null!;
    private string selected = "CHN_EAST";
    private int step;
    private CampaignSession practice = null!;
    private bool waiting;
    private int tutDay => practice.StrategicDay;
    public event Action? Completed;
    private static readonly (string Title, string Body, string Order)[] Lessons =
    [
        ("选一个外国目标", "点击地图上的日本，或任选一个临海地区。小岛不好点时，可以直接点国名。", "select"),
        ("先建立贸易关系", "点「商贸外事」→「工业互惠」，看主粮和好感变化后确认签约。正式局还可以按 R 比较各国易货条件。", "trade"),
        ("试一次宣战", "签约后再宣战会撕毁协定，额外增加紧张度。先看哪些国家会反对，再确认宣战。", "declare_war"),
        ("下达进攻命令", "点「进攻」，比较前线兵力和补给。燃油、工业品与国内共用，连续断供 3 日会撤退。", "strike_region"),
        ("增援新占领区", "点「调防增援」，选一支空闲编队。先看原驻地会少多少守军，再确认调动。正式战局也能按 G 选择部队和目的地。", "deploy"),
        ("谈判停战条件", "点「停战谈判」。停战会设立 15 日休战期，可选保留或撤军换好感与降低紧张度。", "peace"),
        ("为春耕买油", "正式战局里点「燃油合同」或按 C。这里先试一组方案，比较到货与护航对交通和春耕的影响。", "fuel")
    ];

    public TutorialOverlay(Font font, WorldAtlas atlas, Texture2D relief)
    {
        this.atlas = atlas;
        Size = new(1600, 900);
        ZIndex = 80;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Size = Size, Color = ThemeTokens.DeepVoid });
        ThemeTokens.MakeLabel(this, "新手演练    /    1936", 48, 32, 360, 42, 26, ThemeTokens.Gold, font);
        ThemeTokens.MakeLabel(this, "演练独立于正式战局，所有选择都可以放心尝试。", 48, 77, 780, 30, 16, ThemeTokens.Dim, font);
        exit = ThemeTokens.MakeButton(this, "", 1364, 46, 186, 42, 16, font, Close);
        map = new WorldMapCanvas(atlas, font, relief) { Position = new(48, 130), Visible = true };
        map.RegionSelected += SelectTarget;
        AddChild(map);
        ThemeTokens.MakeButton(this, "全球全景", 48, 811, 130, 40, 15, font, map.ResetCamera);
        ThemeTokens.MakeLabel(this, "滚轮缩放    /    拖动平移    /    灰色区域不参与本剧本", 202, 810, 630, 42, 15, ThemeTokens.Dim, font);
        ThemeTokens.MakeButton(this, "重新演练", 1008, 811, 170, 40, 15, font, Reset);

        var panel = new Panel { Position = new(1202, 130), Size = new(348, 660) };
        panel.AddThemeStyleboxOverride("panel", ThemeTokens.MakeFlat(ThemeTokens.Ink, ThemeTokens.BrassLine, 2));
        AddChild(panel);
        stepLabel = ThemeTokens.MakeLabel(panel, "", 22, 17, 305, 28, 15, ThemeTokens.Gold, font);
        heading = ThemeTokens.MakeLabel(panel, "", 22, 51, 305, 42, 25, ThemeTokens.PaperLight, font);
        instruction = ThemeTokens.MakeLabel(panel, "", 22, 104, 300, 118, 17, ThemeTokens.Paper, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        country = ThemeTokens.MakeLabel(panel, "", 22, 226, 308, 36, 16, ThemeTokens.GoldBright, font);
        orders = new WorldOrders(font, atlas) { Position = new(21, 270) };
        orders.Confirmed += Act;
        panel.AddChild(orders);
        report = ThemeTokens.MakeLabel(panel, "", 22, 504, 300, 137, 14, ThemeTokens.Mint, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        contracts = new Control { Position = new(20, 232), Size = new(308, 230) };
        panel.AddChild(contracts);
        foreach (var (idx, title) in new[] { (0, "油港扩建  +  护航"), (2, "铁路改造  +  护航"), (3, "铁路改造  +  留港") })
            ThemeTokens.MakeButton(contracts, title, 0, idx == 0 ? 0 : (idx - 1) * 54, 308, 45, 16, font, () => Compare(idx));
        goal = ThemeTokens.MakeLabel(contracts, "", 0, 166, 308, 64, 14, ThemeTokens.GoldBright, font,
            HorizontalAlignment.Left, VerticalAlignment.Top, wrap: true);
        advance = ThemeTokens.MakeButton(panel, "", 22, 447, 302, 44, 16, font, AdvancePractice, primary: true);
        skipDays = ThemeTokens.MakeButton(panel, "推进至决战", 178, 447, 146, 44, 15, font, () =>
        {
            for (int i = 0; i < 20 && waiting; i++) AdvancePractice();
        });
        tradeDesk = new TradeDesk(font, atlas);
        AddChild(tradeDesk);
        orders.TradeRequested += code => tradeDesk.Open(practice, code, practice: true);
        tradeDesk.Confirmed += (kind, code) => Act(kind, code, selected);
        deployment = new FormationDeploymentView(font, atlas);
        AddChild(deployment);
        orders.DeploymentRequested += id => deployment.Open(state, id);
        deployment.Confirmed += (unit, id) =>
        {
            int before = WorldMapEngine.GarrisonPower(atlas, state, id);
            var receipt = practice.RedeployFormation(atlas, unit, id);
            if (receipt.Status == ReceiptStatus.Rejected) { report.Text = receipt.Message; return; }
            state = practice.WorldMap!;
            report.Text = $"{unit} 已抵达，驻防兵力从 {before} 增至 {WorldMapEngine.GarrisonPower(atlas, state, id)}。若谈判时选择撤军，驻军会一同撤回。";
            step++;
            Refresh();
        };
        finish = ThemeTokens.MakeButton(this, "", 1202, 810, 348, 46, 17, font, Close, primary: true);
    }

    public void Start(Scenario current, string destination)
    {
        scenario = current;
        exit.Text = $"跳过 · {destination}";
        finish.Text = $"结束演练 · {destination}";
        Visible = true;
        Reset();
    }

    private void Reset()
    {
        deployment.Close();
        tradeDesk.Close();
        step = 0;
        waiting = false;
        practice = new CampaignSession(scenario, scenario.Plans[0]);
        state = practice.EnsureWorldMap(atlas);
        selected = "CHN_EAST";
        report.Text = "你指挥现代中国。正式开局有 90 天保障交通供油，并在第 65 天前把 2,000 份春耕燃油送到农区。";
        finish.Visible = false;
        map.ResetCamera();
        Refresh();
    }

    internal void SelectTarget(string id)
    {
        if (step != 0)
        {
            if (Lessons[step].Order != "fuel" && id != selected) report.Text = "本轮请继续对同一地区下令。想换目标时，点地图下方的「重新演练」。";
            map.BindState(state, selected, WorldMapLens.Political);
            return;
        }
        var r = atlas.Region(id);
        if (r.OwnerCode == "CHN" || !WorldMapEngine.CanStrikeRegion(atlas, state, id))
        {
            report.Text = "请选一个可登陆的外国地区，例如日本本土或澳大利亚。";
            map.BindState(state, selected, WorldMapLens.Political);
            return;
        }
        selected = id;
        step++;
        report.Text = $"目标为{r.Name}。工业互惠每天入粮。石油易货每天入油，另签燃油合同则可一次运回大批燃油。";
        Refresh();
    }

    internal void Act(string kind, string code, string region)
    {
        if (waiting || region != selected || code != atlas.Region(selected).OwnerCode ||
            (kind != Lessons[step].Order && !(Lessons[step].Order == "peace" && kind == "peace_withdraw"))) return;
        var result = practice.ApplyWorldMapAction(atlas, kind, code, region).Result;
        report.Text = result.Message;
        if (!result.Success) return;
        state = result.State;

        if (kind == "declare_war") map.TriggerWarDeclaration(code);
        if (result.StartedOperation is { } op) map.TriggerOffensiveLaunch(op.OriginRegionId, region);
        waiting = kind is "declare_war" or "strike_region";
        if (!waiting) step++;
        Refresh();
    }

    private void AdvancePractice()
    {
        if (!waiting) return;
        practice.Step();
        state = practice.WorldMap!;
        var battle = practice.LastWorldDayResult?.CompletedBattles.FirstOrDefault(b => b.TargetRegionId == selected);
        if (battle != null)
        {
            report.Text = $"{battle.Headline}。我方损失 {battle.AttackerLoss}，对方损失 {battle.DefenderLoss}。停战前，敌人仍可能反攻。";
            waiting = false;
            step += battle.AttackerWon ? 1 : 2;
        }
        else if (step == 2 && tutDay >= WorldMapEngine.GetWarReadyDay(state, atlas.Region(selected).OwnerCode))
        {
            report.Text = "展开完成。正式战局也可以用顶部「+1日」逐日推进，或按空格连续运行。";
            waiting = false;
            step++;
        }
        else if (WorldMapEngine.FindActiveOperationForRegion(state, selected) is { } op)
            report.Text = op.PhaseLog.Last();
        Refresh();
    }

    private void Compare(int index)
    {
        var trial = new CampaignSession(scenario, scenario.Plans[index]);
        trial.StepTo(scenario.Duration);
        var w = trial.World;
        goal.Text = $"第 {w.Day} 日    缺油 {w.TotalFuelGap:N0}    春耕 {w.Planted:N0} / {scenario.Rules.FarmDemand:N0}";
        report.Text = (index switch
        {
            0 => "扩港后，护航换来更多到油，但舰队会错过救援。",
            2 => "铁路方案四月才到油，先付护航费会挤占交通用油。试试留港。",
            _ => "留港省下护航费，铁路降低日耗，能撑到下一季。"
        }) + "正式开局先点「处理来电」，再到调度台选方案、看预测并确认。";
        finish.Visible = true;
    }

    private void Refresh()
    {
        var l = Lessons[step];
        stepLabel.Text = $"第 {step + 1} / {Lessons.Length} 步 · D{tutDay}";
        heading.Text = l.Title;
        instruction.Text = l.Body;
        map.BindState(state, selected, WorldMapLens.Political);
        contracts.Visible = l.Order == "fuel";
        goal.Text = "";
        country.Visible = orders.Visible = !contracts.Visible;
        country.Text = step == 0 ? "等待选择目标" : $"{atlas.Region(selected).Name}  ·  好感 {state.NationOpinions[atlas.Region(selected).OwnerCode]} · 紧张 {state.WorldTension}";
        advance.Visible = waiting;
        skipDays.Visible = waiting && l.Order == "strike_region";
        advance.Size = new(skipDays.Visible ? 148 : 302, 44);
        orders.Bind(state, selected, waiting ? "advance" : l.Order, practice.AvailableWorldSupply);
        if (waiting)
        {
            var op = WorldMapEngine.FindActiveOperationForRegion(state, selected);
            heading.Text = op == null ? "等待部队展开" : "跟进战况";
            instruction.Text = op == null
                ? "点下方「+1日」完成动员。宣战后要等 2 天才能进攻，5 天后才可再次宣战。"
                : $"{op.CurrentPhaseLabel}，进度 {op.ProgressPct}%。逐日推进至决战，观察补给和战损。";
            advance.Text = op == null ? $"+1日    ·    还需 {WorldMapEngine.WarPrepDays - tutDay} 日" : $"+1日  ·  剩{op.DaysRemaining}日";
        }
    }

    public void Close()
    {
        Visible = false;
        Completed?.Invoke();
    }
}
