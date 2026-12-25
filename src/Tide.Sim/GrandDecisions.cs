namespace Tide.Sim;

public enum GrandProposalKind
{
    CrisisDecision,
    AiTradeOffer,
    AiBlockadeWarning,
    AiPeaceMediation,
    TechExportRequest
}

public sealed record GrandChoice(
    string Id,
    string Title,
    string Consequence,
    int FuelDelta = 0,
    int GoodsDelta = 0,
    int ControlDelta = 0,
    int TreasuryDelta = 0,
    int TrustDelta = 0,
    int CrisisDelta = 0,
    int CoalitionDelta = 0,
    int SatisfactionDelta = 0,
    bool EnableEastSeaBlockade = false,
    bool ClearSeaBlockades = false,
    string? WorldOrderOverride = null);

public sealed record GrandDecisionPrompt(
    string Id,
    int TriggerDay,
    DateOnly TriggerDate,
    string InitiatorCode,
    string InitiatorName,
    GrandProposalKind Kind,
    string Title,
    string Briefing,
    int AdvisorIndex,
    string AdvisorAdvice,
    GrandChoice[] Choices);

/// <summary>
/// Stage 07 (S7-C) Condition-gated 1936–1949 interactive historical crises and
/// autonomous 7-nation AI diplomatic/trade/blockade proposals.
/// </summary>
public static class GrandDecisionCatalog
{
    public static GrandDecisionPrompt? TryGeneratePrompt(
        DateOnly date,
        int day,
        int coalIdx,
        int crisis,
        bool esBlocked,
        bool subDone,
        int tradePartners,
        HashSet<string> triggeredIds)
    {
        // 1. 1936-09-15: Autonomous 7-Nation AI Industrial Trade Offer (Germany / Britain)
        if (date >= new DateOnly(1936, 9, 15) && !triggeredIds.Contains("dec_1936_trade"))
        {
            bool gerLead = coalIdx <= (int)CoalitionStage.JointProposal;
            string code = gerLead ? "GER" : "GBR";
            string name = gerLead ? "德国工商业代表团" : "英国远东商贸署";
            return new GrandDecisionPrompt(
                "dec_1936_trade", day, date, code, name, GrandProposalKind.AiTradeOffer,
                "《列强主动求购现代机车与精密机床成套设备》",
                $"{name}发来正式照会：愿以大宗原油与硬通货信贷换购现代工业设备，并请求派员观摩国产产线。",
                1,
                "精卫建议：若国产替代进度良好，仅出口成品即可既赚油款又守住核心图纸；全套出口收益更高但会消耗备件。",
                [
                    new("export_full", "成套出口＋技术培训", "油+3200 · 财政+4500 · 工业品-1800 · 备件-60 · 信任+12 · 危机-6",
                        FuelDelta: 3200, GoodsDelta: -1800, ControlDelta: -60, TreasuryDelta: 4500, TrustDelta: 12, CrisisDelta: -6),
                    new("export_finished", "仅出口成品、封锁核心图纸", "油+1800 · 财政+2800 · 工业品-1200 · 信任+6",
                        FuelDelta: 1800, GoodsDelta: -1200, TreasuryDelta: 2800, TrustDelta: 6),
                    new("decline_hold", "暂缓大宗出口，优先充实国内备件", "备件+40 · 信任-4",
                        ControlDelta: 40, TrustDelta: -4)
                ]);
        }

        // 2. 1937-07-07: East Asia New Order Crisis (replaces vanished Lugouqiao premise!)
        if (date >= new DateOnly(1937, 7, 7) && !triggeredIds.Contains("dec_1937_east_asia"))
        {
            return new GrandDecisionPrompt(
                "dec_1937_east_asia", day, date, "JPN", "日本外务省与海军省", GrandProposalKind.CrisisDecision,
                "《1937 东亚安全照会：旧战局消解后的战略抉择》",
                "原历史华北驻军条件已不存在，日本内阁在忌惮现代海空实力与国内强硬派压力之间动摇，正式致电要求明确东海与华北安全边界。",
                3,
                "白虎建议：海空联合威慑配以开放商贸最能以实力止战；强硬封锁东海将迫使南洋油轮改道华南。",
                [
                    new("deter_peace", "海空联合威慑＋开放通商（以实力止战）", "油-1500 · 工业品-600 · 危机-14 · 联署-1 · 满意度+2.5",
                        FuelDelta: -1500, GoodsDelta: -600, CrisisDelta: -14, CoalitionDelta: -1, SatisfactionDelta: 250,
                        ClearSeaBlockades: true),
                    new("econ_bind", "签署东亚工业互惠协定（经贸绑定）", "工业品-1400 · 财政+2000 · 信任+14 · 危机-10 · 联署-1",
                        GoodsDelta: -1400, TreasuryDelta: 2000, TrustDelta: 14, CrisisDelta: -10, CoalitionDelta: -1),
                    new("hardline_block", "强硬拒谈并划设东海禁航戒备区", "危机+18 · 联署+1 · 触发东海封锁绕行",
                        CrisisDelta: 18, CoalitionDelta: 1, EnableEastSeaBlockade: true)
                ]);
        }

        // 3. 1938-09-20: Europe Munich Eve — Future Historical Archive Intervention
        if (date >= new DateOnly(1938, 9, 20) && !triggeredIds.Contains("dec_1938_munich"))
        {
            return new GrandDecisionPrompt(
                "dec_1938_munich", day, date, "GBR", "英法联合外事密使", GrandProposalKind.AiPeaceMediation,
                "《慕尼黑前夜：是否披露未来历史档案干预欧洲？》",
                "中欧捷克危机一触即发，英法驻华使节密电探询中国是否掌握欧陆局势的精确预测与调停意愿。",
                5,
                "白泽提醒：披露《1939 欧战预警》会剧烈改变欧洲历史轨，使原有未来档案大面积失效，但有机会避免世界大战。",
                [
                    new("reveal_archive", "向英法苏定向披露《1939 欧战预警档案》", "信任+10 · 危机-12 · 联署-1 · 满意度+1.5",
                        TrustDelta: 10, CrisisDelta: -12, CoalitionDelta: -1, SatisfactionDelta: 150),
                    new("neutral_mediate", "发起中立国多边裁军斡旋会议", "财政-1500 · 信任+8 · 危机-6",
                        TreasuryDelta: -1500, TrustDelta: 8, CrisisDelta: -6),
                    new("keep_secret", "严格封存未来档案，专注国内现代化", "备件+30 · 信任-2",
                        ControlDelta: 30, TrustDelta: -2)
                ]);
        }

        // 4. 1940-05-10: Adaptive AI Initiative — Joint Blockade Warning OR Industrial Standards Alliance
        if (date >= new DateOnly(1940, 5, 10) && !triggeredIds.Contains("dec_1940_ai_turn"))
        {
            bool hostile = coalIdx >= (int)CoalitionStage.CommonNote || crisis >= 45 || esBlocked;
            if (hostile)
            {
                return new GrandDecisionPrompt(
                    "dec_1940_ai_turn", day, date, "GBR", "多国联合限制委员会", GrandProposalKind.AiBlockadeWarning,
                    "《列强 AI 自主提案：联合海运检查与技术禁运照会》",
                    "受前期高警戒与联署态势推动，多国正式提出限制对华原油转运并要求核查港口吞吐。",
                    2,
                    "青鸟建议：开放民用港口核验可立即分化联署；若军力与备件充足，也可由现代舰队强行破封。",
                    [
                        new("break_blockade", "现代舰队远洋护航破封", "油-2200 · 工业品-800 · 解除海区封锁 · 满意度+2.0 · 危机+6",
                            FuelDelta: -2200, GoodsDelta: -800, CrisisDelta: 6, SatisfactionDelta: 200, ClearSeaBlockades: true),
                        new("reciprocal_verify", "开放民用港口核验换取撤销限制", "联署-1 · 危机-12 · 信任+10",
                            TrustDelta: 10, CrisisDelta: -12, CoalitionDelta: -1),
                        new("full_autarky", "全面转入内循环＋西北能源紧急扩产", "财政-3000 · 油+2500 · 备件+80",
                            FuelDelta: 2500, ControlDelta: 80, TreasuryDelta: -3000)
                    ]);
            }

            return new GrandDecisionPrompt(
                "dec_1940_ai_turn", day, date, "USA", "亚太工业合作倡议国", GrandProposalKind.TechExportRequest,
                "《列强 AI 自主提案：共建现代电网与铁路标准同盟》",
                $"已有 {tradePartners} 国在华采购见效，美英德商界联合提议引入中国现代轨距、高压电网与通信标准。",
                0,
                "麒麟建议：主导国际工业标准将奠定长期经济与技术影响力，且几乎不触发军事反弹。",
                [
                    new("lead_standard", "主导建立《现代电网与铁路标准同盟》", "工业品-2000 · 财政+6000 · 信任+15 · 满意度+3.0",
                        GoodsDelta: -2000, TreasuryDelta: 6000, TrustDelta: 15, SatisfactionDelta: 300),
                    new("bilateral_trade", "维持双边优惠贸易与装备输出", "财政+3500 · 信任+6",
                        TreasuryDelta: 3500, TrustDelta: 6),
                    new("guard_gap", "保留核心工业代差，仅出口民用消费品", "工业品-800 · 财政+1800 · 备件+40",
                        GoodsDelta: -800, ControlDelta: 40, TreasuryDelta: 1800)
                ]);
        }

        // 5. 1941-12-07: Pacific Energy Lifeline Crisis
        if (date >= new DateOnly(1941, 12, 7) && !triggeredIds.Contains("dec_1941_pacific"))
        {
            return new GrandDecisionPrompt(
                "dec_1941_pacific", day, date, "USA", "太平洋航运协调署", GrandProposalKind.CrisisDecision,
                "《1941 西太平洋能源航线危机》",
                "南洋与西太平洋军舰云集，美日围绕油轮护航与马六甲通行权陷入高度紧张。",
                3,
                "白虎与青鸟联合建议：宣布西太中立护航走廊可确保油路不断；以工业品配额促和则能彻底化解冲突。",
                [
                    new("neutral_corridor", "宣布西太中立护航走廊（现代舰队维稳）", "油-1800 · 解除海区封锁 · 信任+8 · 危机-8 · 满意度+2.0",
                        FuelDelta: -1800, TrustDelta: 8, CrisisDelta: -8, SatisfactionDelta: 200, ClearSeaBlockades: true),
                    new("overland_backup", "全面启用西北能源＋华南陆海备份线", "财政-2500 · 油+2000 · 工业品-600",
                        FuelDelta: 2000, GoodsDelta: -600, TreasuryDelta: -2500),
                    new("mediate_pacific", "以现代工业品配额促成美日东亚停火", "工业品-1600 · 信任+14 · 危机-16 · 联署-1",
                        GoodsDelta: -1600, TrustDelta: 14, CrisisDelta: -16, CoalitionDelta: -1)
                ]);
        }

        // 6. 1945-08-15: Post-War Global New Order Charter (defines 1949 era conclusion!)
        if (date >= new DateOnly(1945, 8, 15) && !triggeredIds.Contains("dec_1945_charter"))
        {
            return new GrandDecisionPrompt(
                "dec_1945_charter", day, date, "USA", "上海国际秩序大会", GrandProposalKind.AiPeaceMediation,
                "《1945 上海宪章：重新定义人类下半叶的世界秩序》",
                "穿越满十年，全球主要国家齐聚上海。各国期待现代中国表态：未来世界将走向普惠共兴、工业主导还是多极均势？",
                0,
                "麒麟主持：这项决定将直接写入 1949 时代终章，并决定此后 1950 年代的世界格局。",
                [
                    new("order_community", "倡议「人类工业与电网共同体」（普惠发展）", "工业品-2500 · 财政-2000 · 信任+18 · 危机-15 · 联署-2 · 满意度+3.5",
                        GoodsDelta: -2500, TreasuryDelta: -2000, TrustDelta: 18, CrisisDelta: -15, CoalitionDelta: -2, SatisfactionDelta: 350,
                        WorldOrderOverride: "人类工业与电网共同体"),
                    new("order_hegemony", "确立现代中国工业标准与金融结算主导权", "财政+9000 · 工业品-1500 · 信任+8 · 满意度+2.5",
                        GoodsDelta: -1500, TreasuryDelta: 9000, TrustDelta: 8, SatisfactionDelta: 250,
                        WorldOrderOverride: "现代中国工业主导秩序"),
                    new("order_multipolar", "推动多极均势与地区永久和平条约", "信任+12 · 危机-12 · 联署-1 · 满意度+2.0",
                        TrustDelta: 12, CrisisDelta: -12, CoalitionDelta: -1, SatisfactionDelta: 200,
                        WorldOrderOverride: "多极和平与技术共生秩序")
                ]);
        }

        return null;
    }
}
