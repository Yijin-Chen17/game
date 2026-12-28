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
        HashSet<string> triggeredIds,
        int capturedForeignRegions = 0,
        bool controlsOverseasOil = false,
        int worldCoalitionCount = 0)
    {
        // Dynamic Reactive Crises (only fire when player actively reshapes the world map!)
        if (controlsOverseasOil && !triggeredIds.Contains("dec_overseas_oil_charter"))
        {
            return new GrandDecisionPrompt(
                "dec_overseas_oil_charter", day, date, "HOL", "南洋与海湾油田管委会", GrandProposalKind.CrisisDecision,
                "《海外产油区接管与原油外运体制》",
                "我军已实际控制海外关键油田，但当地炼化设备仍属 1936 年旧式规格，且油轮装运需与当地劳工及远洋护航统筹协调。",
                1,
                "精卫与应龙建议：投入现代钻采设备改建油港，可显著提升海外日产原油并缓和当地抵触。",
                [
                    new("oil_modernize", "派工程队升级油田与装卸泊位", "工业品-1000 · 财政-2000 · 油+4500 · 信任+6 · 满意度+1.5",
                        FuelDelta: 4500, GoodsDelta: -1000, TreasuryDelta: -2000, TrustDelta: 6, SatisfactionDelta: 150),
                    new("oil_extract_max", "军管优先强采，油轮满载直运上海", "油+6000 · 危机+10 · 信任-8",
                        FuelDelta: 6000, TrustDelta: -8, CrisisDelta: 10),
                    new("oil_joint_venture", "与当地设立合资石油公司分成", "油+2500 · 财政+3000 · 信任+10 · 危机-8",
                        FuelDelta: 2500, TreasuryDelta: 3000, TrustDelta: 10, CrisisDelta: -8)
                ]);
        }

        if (worldCoalitionCount >= 3 && !triggeredIds.Contains("dec_world_coalition_ultimatum"))
        {
            return new GrandDecisionPrompt(
                "dec_world_coalition_ultimatum", day, date, "GBR", "多国联防联合照会团", GrandProposalKind.AiBlockadeWarning,
                "《多国联防最后通牒：限制战线扩张与航道核查》",
                $"全球已有 {worldCoalitionCount} 个主要国家结成对华联防阵线，联名要求立即冻结海外军事扩张并接受港口通航监督。",
                2,
                "青鸟警示：若此时硬顶联防，海上补给将面临多国联合封锁；宣布有限安全边界可分化英美中间派。",
                [
                    new("coalition_deescalate", "发表《亚太航道安全白皮书》主动降温", "财政-2000 · 信任+14 · 危机-18 · 联署-2",
                        TreasuryDelta: -2000, TrustDelta: 14, CrisisDelta: -18, CoalitionDelta: -2),
                    new("coalition_divide", "以现代机床配额拉拢中立大国分化联防", "工业品-1500 · 信任+8 · 危机-10 · 联署-1",
                        GoodsDelta: -1500, TrustDelta: 8, CrisisDelta: -10, CoalitionDelta: -1),
                    new("coalition_defy", "严词驳回通牒，宣布全域战备总动员", "油-1200 · 危机+16 · 联署+1 · 满意度+1.0",
                        FuelDelta: -1200, CrisisDelta: 16, CoalitionDelta: 1, SatisfactionDelta: 100)
                ]);
        }

        if (capturedForeignRegions >= 4 && date >= new DateOnly(1937, 1, 1) && !triggeredIds.Contains("dec_occupied_governance"))
        {
            return new GrandDecisionPrompt(
                "dec_occupied_governance", day, date, "CHN", "海外战区军政协调署", GrandProposalKind.CrisisDecision,
                "《海外实控区治理体制：现代电网与民生接入方案》",
                $"我方已实控 {capturedForeignRegions} 处海外战略区，当地旧式基础设施破败，驻军补给与治安压力持续上升。",
                4,
                "应龙建议：输出民用电力与粮食稳价体系虽耗时耗财，却能把占领区转化为稳定的工业腹地。",
                [
                    new("gov_modern_integrate", "导入现代电力、医疗与粮食稳价网", "财政-3500 · 工业品-1200 · 信任+10 · 危机-10 · 满意度+2.5",
                        GoodsDelta: -1200, TreasuryDelta: -3500, TrustDelta: 10, CrisisDelta: -10, SatisfactionDelta: 250),
                    new("gov_autonomy_pact", "扶植地方自治政府并保留军事基地", "财政-1000 · 信任+6 · 危机-6",
                        TreasuryDelta: -1000, TrustDelta: 6, CrisisDelta: -6),
                    new("gov_military_rule", "维持战时军管，压缩行政开支", "财政+2000 · 危机+8 · 信任-6",
                        TreasuryDelta: 2000, TrustDelta: -6, CrisisDelta: 8)
                ]);
        }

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

        // 1b. 1936-11-20: Soviet Far East Border Rail & Oil-for-Grain Inquiry
        if (date >= new DateOnly(1936, 11, 20) && !triggeredIds.Contains("dec_1936_far_east_rail"))
        {
            return new GrandDecisionPrompt(
                "dec_1936_far_east_rail", day, date, "SOV", "苏联远东贸易代表团", GrandProposalKind.AiTradeOffer,
                "《远东跨境铁道与煤油换粮照会》",
                "海参崴代表团通过滨绥线发来照会，希望恢复跨境货运列车并愿以西伯利亚煤油与矿产交换现代医疗器械与余粮。",
                2,
                "青鸟建议：打通东北—远东陆路油源，可在东海局势波动时多出一条不受海封锁制约的能源通道。",
                [
                    new("open_far_east_line", "开通滨绥陆路油气易货专线", "油+2000 · 财政+1800 · 工业品-800 · 信任+8 · 危机-4",
                        FuelDelta: 2000, GoodsDelta: -800, TreasuryDelta: 1800, TrustDelta: 8, CrisisDelta: -4),
                    new("medical_exchange", "以现代医疗物资小额试水", "油+900 · 工业品-300 · 信任+5 · 满意度+1.0",
                        FuelDelta: 900, GoodsDelta: -300, TrustDelta: 5, SatisfactionDelta: 100),
                    new("keep_border_closed", "维持东北边境严控，暂缓互通", "危机+4 · 备件+25",
                        ControlDelta: 25, CrisisDelta: 4)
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

        // 3b. 1939-09-03: European War Commodity Tide & Freight Shock
        if (date >= new DateOnly(1939, 9, 3) && !triggeredIds.Contains("dec_1939_euro_war"))
        {
            return new GrandDecisionPrompt(
                "dec_1939_euro_war", day, date, "GBR", "伦敦国际大宗商贸电讯", GrandProposalKind.CrisisDecision,
                "《1939 欧战潮汐：全球橡胶、铜与原油运费骤升》",
                "欧洲战火点燃（或全面重整军备），南洋航运保费与工业原料价格剧烈震荡。国内库存与财政如何应对这场跨洋风暴？",
                1,
                "精卫建议：此刻趁低点抢购并扩充战备原油与精密备件最为稳妥；亦可维持中立航运赚取稀缺贸易收益。",
                [
                    new("stockpile_surge", "紧急动用财政抢储南洋原油与备件", "财政-2800 · 油+2800 · 备件+70 · 满意度+1.0",
                        FuelDelta: 2800, ControlDelta: 70, TreasuryDelta: -2800, SatisfactionDelta: 100),
                    new("neutral_freight", "组建中立商船队承接国际货运", "财政+4800 · 工业品-900 · 信任+6",
                        GoodsDelta: -900, TreasuryDelta: 4800, TrustDelta: 6),
                    new("domestic_shield", "加码内循环配给，隔绝外价冲击", "备件+35 · 满意度+1.5 · 信任-3",
                        ControlDelta: 35, TrustDelta: -3, SatisfactionDelta: 150)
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

        // 5b. 1942-06-18: Global Medical & Antibiotic Relief Proposal
        if (date >= new DateOnly(1942, 6, 18) && !triggeredIds.Contains("dec_1942_medical_aid"))
        {
            return new GrandDecisionPrompt(
                "dec_1942_medical_aid", day, date, "USA", "国际红十字远东协调处", GrandProposalKind.AiPeaceMediation,
                "《1942 跨国抗生素与移动医院援建提案》",
                "多地战火与疫病蔓延，国际医疗机构致电恳求现代中国支援抗生素、手术车与净水设备，愿以长期民间声望与贵金属回馈。",
                4,
                "应龙建议：现代医疗体系在 1940 年代拥有不可思议的救人力量，适度援外能极大化解周边敌意并提振国内自豪感。",
                [
                    new("full_medical", "派遣移动医院与大宗抗生素无偿援建", "财政-2000 · 工业品-900 · 信任+14 · 危机-10 · 联署-1 · 满意度+2.5",
                        GoodsDelta: -900, TreasuryDelta: -2000, TrustDelta: 14, CrisisDelta: -10, CoalitionDelta: -1, SatisfactionDelta: 250),
                    new("paid_pharma", "以平价医药合同换取稀有矿产", "财政+3200 · 工业品-600 · 信任+6 · 危机-4",
                        GoodsDelta: -600, TreasuryDelta: 3200, TrustDelta: 6, CrisisDelta: -4),
                    new("domestic_first_med", "严控产能，优先保障国内公共卫生", "满意度+1.8 · 信任-2",
                        TrustDelta: -2, SatisfactionDelta: 180)
                ]);
        }

        // 5c. 1943-11-28: Secret Tripartite Eurasian Mediation
        if (date >= new DateOnly(1943, 11, 28) && !triggeredIds.Contains("dec_1943_eurasia_secret"))
        {
            return new GrandDecisionPrompt(
                "dec_1943_eurasia_secret", day, date, "SOV", "欧亚多边密使联络处", GrandProposalKind.AiPeaceMediation,
                "《1943 欧亚和平框架密谈》",
                "三大阵营代表秘密抵达上海，探询现代中国是否愿意以技术信贷与航路担保为筹码，推动提前停战与战后安全框架谈判。",
                2,
                "青鸟与麒麟判断：若此时出面担保，将使中国自然站上战后新秩序的中心席位；若保持抽离则可独善其身。",
                [
                    new("host_mediation", "由上海主持停战框架并提供重建贷款", "财政-2200 · 信任+15 · 危机-14 · 联署-1 · 满意度+2.0",
                        TreasuryDelta: -2200, TrustDelta: 15, CrisisDelta: -14, CoalitionDelta: -1, SatisfactionDelta: 200),
                    new("tech_guarantee", "以工业标准互认换取中立安全保证", "工业品-1000 · 财政+2800 · 信任+9 · 危机-8",
                        GoodsDelta: -1000, TreasuryDelta: 2800, TrustDelta: 9, CrisisDelta: -8),
                    new("stay_detached", "婉拒深度卷入，静观欧亚局势自然收尾", "备件+40 · 信任-3",
                        ControlDelta: 40, TrustDelta: -3)
                ]);
        }

        // 5d. 1944-08-01: Domestic Satellite Replacement & UHV National Grid Milestone
        if (date >= new DateOnly(1944, 8, 1) && !triggeredIds.Contains("dec_1944_grid_sat"))
        {
            return new GrandDecisionPrompt(
                "dec_1944_grid_sat", day, date, "CHN", "航天与国家电网联合指挥部", GrandProposalKind.TechExportRequest,
                "《1944 本土替补导航星与跨区特高压并网》",
                "白泽与精卫联名呈报：首颗 1936 年后本土制造的替补通信导航星整备完毕，西北至华东特高压主干网同步进入全功率验收。",
                5,
                "白泽感叹：这标志着我们不仅带回了 2025 年的存量，更在这个时代真正长出了持续进化的现代工业脊梁。",
                [
                    new("launch_civil_const", "全网开放民用导航与低价工业用电", "财政-1800 · 备件+90 · 满意度+3.5 · 信任+6",
                        ControlDelta: 90, TreasuryDelta: -1800, TrustDelta: 6, SatisfactionDelta: 350),
                    new("defense_constellation", "优先强化海空预警网与国防数据链", "油-900 · 备件+60 · 危机-8 · 满意度+1.5",
                        FuelDelta: -900, ControlDelta: 60, CrisisDelta: -8, SatisfactionDelta: 150),
                    new("export_grid_tech", "向邻国开放电力机车与变电设备授权", "财政+5200 · 工业品-1100 · 信任+10",
                        GoodsDelta: -1100, TreasuryDelta: 5200, TrustDelta: 10)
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

        // 7. 1947-05-15: Post-War Global Currency & Industrial Clearing System
        if (date >= new DateOnly(1947, 5, 15) && !triggeredIds.Contains("dec_1947_bretton_east"))
        {
            return new GrandDecisionPrompt(
                "dec_1947_bretton_east", day, date, "USA", "国际金融与重建委员会", GrandProposalKind.AiTradeOffer,
                "《1947 全球货币清算与工业标准峰会》",
                "战争阴影退散，各国迫切需要一套稳定透明的跨国贸易清算规则。上海工业中心能否取代旧金本位体系，成为新世代的锚点？",
                0,
                "麒麟主持：这项金融与贸易安排将在 1949 年底结算前定型未来半个世纪的全球分工格局。",
                [
                    new("shanghai_clearing", "建立以现代工业品为锚的多边清算中心", "财政+7500 · 工业品-1200 · 信任+10 · 满意度+2.0",
                        GoodsDelta: -1200, TreasuryDelta: 7500, TrustDelta: 10, SatisfactionDelta: 200),
                    new("energy_basket", "推行能源、粮食与贵金属联合储备篮子", "油+2200 · 备件+60 · 信任+8 · 危机-6",
                        FuelDelta: 2200, ControlDelta: 60, TrustDelta: 8, CrisisDelta: -6),
                    new("inclusive_credit", "向发展中地区发放低息基建复兴信贷", "财政-2500 · 信任+16 · 危机-8 · 满意度+2.8",
                        TreasuryDelta: -2500, TrustDelta: 16, CrisisDelta: -8, SatisfactionDelta: 280)
                ]);
        }

        return null;
    }
}
