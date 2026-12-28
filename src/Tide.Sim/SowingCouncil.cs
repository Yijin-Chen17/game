namespace Tide.Sim;

/// <summary>Show the same decision evidence as the telegram. Before D60, advance only a
/// disposable copy under the signed plan. After dispatch, report observed figures only.</summary>
internal static class SowingCouncil
{
    public static CabinetDeliberation Review(CampaignSession session, string id, RequestId request)
    {
        var r = session.Scenario.Rules;
        var w = session.World;
        bool grain = id == "prop_grain_first";
        string title = grain ? "春耕首日优先加运 1,000 份粮食" : $"春耕直达 · 申请锁定 {r.FarmDemand:N0} 份";
        bool active = ScenarioEvents.IsProposalActive(session, id);
        var command = CommandEnvelope.Sowing(request, r.FarmDemand, false, grain ? 1000 : 0, title);
        var blocks = new List<string>();
        if (!session.CanModify(CommandKind.SetSowing) || session.IsEventResolved(r.ReserveDay))
            blocks.Add($"第 {r.ReserveDay} 日春耕发车窗口已关闭");
        if (grain && session.Scenario.Capacity < 1000) blocks.Add("加运量超过仓储上限");
        if (blocks.Count != 0)
        {
            string evidence = w.Sowing is { } log
                ? $"实锁 {log.Reserved:N0} · 首日反向粮 {log.OpposingGrain:N0} · 按时入库 {log.ReadyBySowing:N0} · 晚卸 {log.Late:N0}"
                : "无可核验的春耕发运记录";
            string now = w.Day < r.SowDay ? "尚未播种" : $"实际播种 {w.Planted:N0} / {r.FarmDemand:N0}";
            return new(id, title, "麒麟 · " + blocks[0], $"本局实绩   {evidence} · {now}",
                [new(1, "精卫", "工业", VoteStance.Reserve, w.Sowing?.TrackSummary() ?? "未见发车记录", "发车日"),
                 new(2, "青鸟", "外交", VoteStance.Reserve, "仅列本局执行记录，不重排已发批次。", "窗口核对"),
                 new(3, "白虎", "统筹", VoteStance.Reserve, $"上海港当前实存燃油 {w.Stocks.Single(x => x.Id == "S").Fuel:N0}。", "港存"),
                 new(4, "应龙", "民生", VoteStance.Reserve, now, "农区"),
                 new(5, "白泽", "档案", VoteStance.HardBlock, blocks[0], "不可颁布")],
                0, 3, blocks.ToArray(), false, null, active, r.ReserveDay);
        }

        var atDecision = session;
        if (w.Day < r.ReserveDay - 1)
        {
            atDecision = session.CloneIsolated();
            atDecision.StepTo(r.ReserveDay - 1);
        }
        var plan = SowingReply.Evaluate(atDecision, command);
        int alternative = grain ? r.FarmDemand : r.FarmDemand / 2;
        var other = SowingReply.Evaluate(atDecision, CommandEnvelope.Sowing(request, alternative, false, 0));
        string name = grain ? "改走直达" : "减半预留";
        string headline = $"麒麟 · 预计 D{r.ReserveDay}–{r.SowDay}   {plan.Summary}";
        string split = $"{name}对照   播种 {plan.Planted:N0} → {other.Planted:N0} · 交通累计缺油 {plan.Gap:N0} → {other.Gap:N0} · 春耕扣分 {plan.Penalty:F2} → {other.Penalty:F2}";
        bool shortReserve = plan.Reserved < r.FarmDemand;
        if (shortReserve) blocks.Add($"发车日最多可锁 {plan.Reserved:N0} 份，无法足额预留 {r.FarmDemand:N0} 份。");
        bool gap = plan.Gap > 0;
        bool missed = plan.Planted < r.FarmDemand;
        var votes = new MinisterVote[]
        {
            new(1, "精卫", "工业", grain ? VoteStance.Oppose : VoteStance.Support,
                $"发车日反向运粮 {plan.OpposingGrain:N0} 份。沿用当前线路与排班，不提前释放预留。", "主干线双向载量"),
            new(2, "青鸟", "外交", grain ? VoteStance.Reserve : VoteStance.Support,
                grain ? "请先核对收货地的粮食需求，再挤占油车运力。" : "保住本地播种量，减轻后续采购压力。", "供给稳定"),
            new(3, "白虎", "统筹", grain ? VoteStance.Reserve : gap ? VoteStance.Oppose : VoteStance.Support,
                plan.FirstGap is int day ? $"预计 D{day} 首次出现交通缺油，至 D{r.SowDay} 累计缺 {plan.Gap:N0} 份。"
                    : $"预计发车至 D{r.SowDay} 交通均可足额供给。", "基础交通"),
            new(4, "应龙", "民生", grain ? VoteStance.Oppose : missed ? VoteStance.Reserve : VoteStance.Support,
                $"D{r.SowDay} 晨可播种 {plan.Planted:N0} 份。晚卸 {plan.LateByClose:N0} 份不计入播种。", $"春耕 {plan.Percent}%"),
            new(5, "白泽", "档案", shortReserve ? VoteStance.HardBlock : grain ? VoteStance.Oppose : gap || missed ? VoteStance.Reserve : VoteStance.Support,
                $"{name}预计播种 {other.Planted:N0} 份，交通累计缺油 {other.Gap:N0} 份。", "同局对照")
        };
        int count = votes.Count(v => v.Stance == VoteStance.Support);
        return new(id, title, headline, split, votes, count, 3, blocks.ToArray(), count >= 3 && blocks.Count == 0, command, active, r.ReserveDay);
    }
}
