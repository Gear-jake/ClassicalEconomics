using UnityEngine;

namespace EconomyMod.Models
{
    /// <summary>
    /// 社会动荡+采集配置的运行时单例。
    /// 配置项由 NML 模组设置（default_config.json）管理：NML 在设置窗口关闭时调用
    /// <see cref="EconomyMod.Services.EconomyConfigCallbacks"/> 回调写入本单例；
    /// 模组加载时由 SyncFromModConfig() 拉取一次初始值。持久化由 NML 负责，本类不再写文件。
    /// </summary>
    public class UnrestConfig
    {
        /// <summary>是否启用自动动荡检测。</summary>
        public bool Enabled = true;

        /// <summary>是否将经济事件推送到游戏 WorldLog（默认关闭，可在模组设置开启）。</summary>
        public bool LogToWorldLog = false;

        /// <summary>基尼系数触发阈值（≥ 则判定高基尼动荡）。</summary>
        public float GiniThreshold = 0.90f;

        /// <summary>每次动荡每王国最多暴乱的城市数上限（实际数量随机，随贫富差距增大而增多）。</summary>
        public int MaxAffectedPerKingdom = 3;

        /// <summary>开局宽限期（年）：世界前 N 年不触发动荡，让经济先发展。</summary>
        public int MinUnrestStartYear = 8;

        /// <summary>是否启用国家政策（高基尼王国自动尝试贫富调节，失败则统治者退位/驾崩或陷入内战）。</summary>
        public bool PolicyEnabled = true;

        // ===== 【W1】政权更替 / 基尼崩溃 独立开关（2026-10-07 用户实测反馈）=====

        /// <summary>【W1】政权更替总开关（**默认关**）：政策失败是否允许导致统治者退位 / 驾崩 / 内战。
        /// 关闭时改革失败只降民众支持（通知），不改变政权。</summary>
        public bool RegimeChangeEnabled = false;

        /// <summary>【W1】基尼崩溃总开关（**默认关**）：基尼长期过高是否允许触发"街头起义"（政权崩塌）。
        /// 关闭时仍会有普通暴动（社会稳定受损），但不会推翻国王。</summary>
        public bool GiniCollapseEnabled = false;

        /// <summary>【W1】政策触发阈值：基尼 ≥ 该值才考虑改革（原硬编码 0.6，现默认 0.72）。</summary>
        public float PolicyGiniThreshold = 0.72f;

        /// <summary>【W1】每年尝试改革的概率（原硬编码 0.35，现默认 0.15）。</summary>
        public float PolicyAttemptChance = 0.15f;

        /// <summary>【W1】改革失败后的冷却年数（原硬编码 6，现默认 15）。</summary>
        public int PolicyCooldownYears = 10;

        // ===== 经济周期调制器（Phase 4）=====

        /// <summary>是否启用经济周期调制（四阶段状态机 + 泡沫 + 税率调制）。</summary>
        public bool CycleEnabled = true;

        /// <summary>贫富差距危险线：基尼 ≥ 该值视为经济失衡（繁荣转衰退、衰退转萧条的判据）。</summary>
        public float CycleGiniHigh = 0.60f;

        /// <summary>贫富差距健康线：基尼 ≤ 该值视为财富均等（萧条/复苏转繁荣的判据）。</summary>
        public float CycleGiniLow = 0.40f;

        /// <summary>基尼越线持续期数：连续 N 期满足条件才转移阶段（防抖，决定阶段过渡节奏）。</summary>
        public int CycleGiniPeriods = 12;

        /// <summary>
        /// 【2026-10-16 用户要求】经济周期**阶段最短年限**（硬下限）。
        /// 背景：原先切阶段只看"连续 N 年同向基尼"（CycleGiniPeriods 原值 2）或各阶段上限，
        /// 于是阶段可能只持续 2 年 —— 用户观察到的"不少阶段持续都不过 2 年"。
        /// 现在：阶段不足本年限时**任何条件都不切阶段**（泡沫破裂除外，那是危机不是周期切换）。
        /// 有效期：CycleMinDuration ≤ PhaseDuration 才允许切换。
        /// 【2026-10-16 二次调整】用户要求"四种阶段能持续将近 50 年"，但**下限不要太高**：
        /// 标准档下限 10 年、上限 50 年 ⇒ 阶段落在 10–51 年（连续 12 年同向基尼可在 ~12 年收段，
        /// 否则跑满上限；泡沫破裂这类危机不受下限限制，见 EconomyCycleModulator）。
        /// </summary>
        public int CycleMinDuration = 10;

        /// <summary>【设置精简】节奏预设：0=悠闲（阶段更长）/1=标准/2=紧凑。改这里会连带改一整套周期数值。</summary>
        public int PacePreset = 1;

        /// <summary>【设置精简】难度预设：0=宽松/1=标准/2=严苛。改这里会连带改民怨门槛、税率、债务利率、专营抽成等一整组数值。</summary>
        public int DifficultyPreset = 1;

        /// <summary>繁荣期每期注入硬币占 GDP 比例（信用扩张）。</summary>
        public float BoomStimulusRatio = 0.015f; // 繁荣刺激比例：v2.0.4 从 3% 下调到 1.5%（长局复利翻倍过快）

        /// <summary>繁荣期泡沫累积系数（注入量 × 系数计入泡沫值）。</summary>
        public float BoomBubbleFactor = 0.15f;

        /// <summary>泡沫破裂阈值：累积泡沫值超过该值自动破裂。</summary>
        public float BubbleThreshold = 40000f;

        /// <summary>繁荣期最大持续期数：超过自动转向衰退。</summary>
                // ═══════════════════════════════════════════════════════════════════
        // 【2026-10-16 用户反馈】"衰落怎么只有开始会暴跌，后面增长的那么快"
        // 病因：衰退/萧条/复苏三阶段原来只做"恢复默认税率"，没有任何持续压力；
        //       唯一减少财富的是**泡沫破裂**那一次性蒸发；而工资收入完全不看阶段
        //       ⇒ 曲线呈"暴跌 + 按原速重新吹大"，根本不像衰退。
        // 处方：① 各阶段给**收入乘数**（萧条期工资腰斩）；② 衰退/萧条期按年**通缩抽水**
        //       （对全体文明硬币按比例蒸发，与泡沫破裂同性质的"货币销毁"通道）。
        // ═══════════════════════════════════════════════════════════════════
        /// <summary>繁荣期收入乘数（>1：配合繁荣期注币，工资略高）。</summary>
        public float PhaseIncomeBoom = 1.10f;
        /// <summary>复苏期收入乘数（略低于常态）。</summary>
        public float PhaseIncomeRecovery = 0.90f;
        /// <summary>衰退期收入乘数（收入缩水两成）。</summary>
        public float PhaseIncomeRecession = 0.80f;
        /// <summary>萧条期收入乘数（腰斩：工资只有常态的 55%）。</summary>
        public float PhaseIncomeDepression = 0.55f;
        /// <summary>衰退期每年通缩抽水比例（对全体文明硬币按比例蒸发）。</summary>
        public float RecessionShrinkPerYear = 0.005f;
        /// <summary>萧条期每年通缩抽水比例（萧条持续 30 年 ⇒ 财富约剩 (1-0.02)^30 ≈ 55%）。</summary>
        public float DepressionShrinkPerYear = 0.02f;

        public int BoomMaxDuration = 50;

        /// <summary>衰退期最大持续期数：超过自动转向萧条。</summary>
        public int RecessionMaxDuration = 50;

        /// <summary>萧条期最大持续期数：超过自动转向复苏。</summary>
        public int DepressionMaxDuration = 50;

        /// <summary>复苏期最大持续期数：超过自动转向繁荣。</summary>
        public int RecoveryMaxDuration = 50;

        /// <summary>人均财富生存线：低于该值判定经济萧条。</summary>
        public float SurvivalLine = 3.0f;

        // ===== 社会危机引擎（Phase 5）=====

        /// <summary>战争掠夺比例：胜方掠夺败方王国硬币比例。</summary>
        public float WarPlunderRatio = 0.20f;

        /// <summary>战争损耗比例：掠夺额中直接"蒸发"（战乱破坏财富、不转移给胜方）的比例。
        /// 损耗从败方富人优先扣除且不进入任何人口袋 → 总财富减少、直接降低基尼系数。</summary>
        public float WarWasteRatio = 0.50f;

        /// <summary>叛乱持续满 N 年触发革命（王国被推翻）。</summary>
        /// <summary>【性能】阶层（贵族/士兵/市民/平民 + 市民财富线）重算间隔（年）。1 = 每年。</summary>
        /// <summary>【易用性】性能档位：0=自定义（不覆盖任何键）1=平衡（默认）2=省性能。
        /// 2 会一次性写好下方"性能相关键"（消费上限/重算间隔/帧预算/继承扫描/内存清理间隔），
        /// 与发行默认一致或更省；想单独精调就把档位设回 0。</summary>
        public int PerfPreset = 1;

        /// <summary>【UI】财富趋势图是否显示「全球财富」折线（默认显示；关掉只看前 N 名王国）。</summary>
        public bool ChartShowGlobalWealth = true;

        /// <summary>【R4 特产与国家市场】national_trade_max_per_city</summary>
        public int NationalTradeMaxPerCity = 1;

        /// <summary>【R4 特产与国家市场】specialty_price_max</summary>
        public float SpecialtyPriceMax = 3.0f;

        /// <summary>【R4 特产与国家市场】specialty_scarcity_factor</summary>
        public float SpecialtyScarcityFactor = 0.5f;

        /// <summary>【R4 特产与国家市场】specialty_output_base</summary>
        public int SpecialtyOutputBase = 12;
        public int EstatesRecomputeYears = 3;

        /// <summary>【性能】本地市价重算间隔（年）。市价已有 0.7/0.3 平滑，隔年近似等效。1 = 每年。</summary>
        public int MarketRecomputeYears = 3;

        public int RevolutionDelayYears = 3;

        /// <summary>革命时击杀王国人口比例。</summary>
        public float RevolutionKillRatio = 0.30f;

        // ===== 街头起义（政权彻底崩塌）=====

        /// <summary>街头起义触发阈值：叛乱后基尼仍 ≥ 该值持续满 UprisingDelayYears 年 → 街头起义。
        /// 起义 = 全城暴动 + 杀富济贫 + 推翻国王（比普通叛乱更彻底）。</summary>
        public float UprisingGiniThreshold = 0.85f;

        /// <summary>起义延迟（年）：叛乱后基尼持续超起义阈值满 N 年触发街头起义。</summary>
        public int UprisingDelayYears = 3;

        /// <summary>杀富比例：起义/革命时处决王国最富人口的 Top 比例（Top1% 表示 0.01）。</summary>
        public float KillRichRatio = 0.05f;

        /// <summary>杀富再分配比例：被处决富人的财富按该比例分给最穷公民（其余蒸发/掉落）。</summary>
        public float KillRichRedistRatio = 0.60f;

        // ===== 年度累进税（全员再分配，直接降低全球基尼）=====

        /// <summary>是否启用年度累进税（全球超税线公民纳税，补贴贫困公民）。</summary>
        public bool WealthTaxEnabled = true;

        /// <summary>税率：对"超出 全球人均×税线 部分"的征税比例（0~0.5）。</summary>
        public float WealthTaxRatio = 0.3f;

        /// <summary>税线倍数：财富超过全球人均×该值的公民需纳税（1.0~3.0）。</summary>
        public float WealthTaxLineMult = 1.5f;


        // ===== 人口约束（马尔萨斯，PopulationEngine）=====

        /// <summary>是否启用人口约束（超承载→饥饿/移民压力）。</summary>
        public bool PopulationEnabled = true;

        /// <summary>人口超载阈值：人口/承载 ≥ 该值判定超载（0.5~1.0）。</summary>
        public float OvercrowdRatio = 0.9f;

        // ===== 王国时代事件（EraEngine：盛世/复兴/强盛期/经济崩溃）=====

        /// <summary>是否启用时代事件（双通道：富豪花钱 + 周期自动）。</summary>
        public bool EraEnabled = true;

        /// <summary>正面时代（盛世/复兴/强盛期）持续年数。</summary>
        public int EraDurationYears = 60;

        /// <summary>经济崩溃触发阈值：萧条期人均财富同比下滑 ≥ 该比例。</summary>
        public float CollapseDropRatio = 0.2f;

        /// <summary>经济崩溃持续年数。</summary>
        public int CollapseDurationYears = 6;

        /// <summary>强盛期自动触发：战士占比阈值（战士数/人口）。</summary>
        public float FlourishMilitaryRatio = 0.3f;

        /// <summary>强盛期防抖：连续满足条件期数。</summary>
        public int FlourishPeriods = 2;


        // ===== 劳动分工（LaborEngine）=====

        /// <summary>是否启用劳动分工（职业人口按职业生产率创造工资）。</summary>
        public bool LaborEnabled = true;

        /// <summary>基础工资：职业年工资 = 基础工资 × 职业生产率倍率（0~5）。</summary>
        public float LaborWageBase = 1.0f;

        // ===== 实时数据刷新（HUD 实时感）=====

        /// <summary>是否启用实时轻量刷新（按秒重算统计并刷新 HUD，不影响年度周期）。</summary>
        public bool RealTimeRefresh = false;

        /// <summary>实时刷新间隔（秒）：两次轻量采集之间至少相隔的秒数。</summary>
        public float RealTimeInterval = 5f;

        /// <summary>实时刷新熔断阈值：存活单位数 ≥ 该值跳过重算（仅刷 UI），防止大地图实时刷新卡顿。</summary>
        public int RealTimeRefreshThreshold = 2000;

        /// <summary>实时刷新单次处理预算：单次轻量刷新最多采集的存活单位数（默认与阈值一致，保证阈值下全量同步）。</summary>
        public int RealTimeRefreshBudget = 2000;

        // ===== UI 缩放（内阁面板字体/按钮/行高，玩家可调）=====

        /// <summary>内阁 UI 整体缩放系数（0.8~1.6，默认 1.2）：字号、按钮宽高、行高统一乘此系数。</summary>
        public float UiScale = 1.2f;

        // ===== 王国抉择事件（DecisionEvents）=====

        /// <summary>玩家国每年触发抉择事件的概率（0~1，默认 0.35；0 = 关闭玩家事件）。</summary>
        public float EventChancePlayer = 0.35f;

        /// <summary>AI 国每年触发抉择事件的概率（0~1，默认 0.15；AI 按国性自动决策，结果进事件流）。</summary>
        public float EventChanceAi = 0.15f;

        /// <summary>全局冷却年数：两次王国事件之间至少相隔的年数（1~10，默认 3）。</summary>
        public int EventCooldownYears = 4;

        // ===== 银行与商业（BankEngine）=====

        /// <summary>是否启用银行与商业系统（城市账本/央行操作台/商业税）。</summary>
        public bool BankEnabled = true;

        /// <summary>货币供给联动系数：放贷净增量计入 MoneySupply 的比例（0~0.5，默认 0.15）。</summary>
        public float BankMoneySupplyFactor = 0.15f;

        /// <summary>每城在账贷款上限（1~100，默认 20；账本有界保证）。</summary>
        public int BankMaxLoansPerCity = 20;

        /// <summary>默认存款比例：居民财富每年转入城市银行储备的比例（0~30，默认 10）。</summary>
        public int BankDepositRatioDefault = 10;

        // ===== 统治者性格（RulerEngine，读原版性格机制）=====

        /// <summary>启用统治者性格（读原版国王性格特质与 personality_* 统计，影响列国决策）。</summary>
        public bool RulerPersonalityEnabled = true;

        // ===== 货币供给与价格指数（CPI）=====

        /// <summary>货币流通速度（默认0.5）：CPI = 货币供给 / (总产出 × 流通速度)。</summary>
        public float MoneyVelocity = 0.5f;

        /// <summary>通胀加速泡沫系数：繁荣期 CPI 高于 1 时，超出部分乘此系数加速泡沫累积。</summary>
        public float InflationBubbleBoost = 0.1f;

        // ===== 灾害经济冲击（DisasterEngine）=====

        /// <summary>是否启用灾害经济冲击（城市人口骤降>30%时触发财富蒸发）。</summary>
        public bool DisasterEnabled = true;

        /// <summary>灾害财富蒸发比例：受灾城市仓库金币按此比例蒸发（0~0.8）。</summary>
        public float DisasterWealthLoss = 0.5f;

        /// <summary>火山矿产刺激：繁荣期受灾区域获得额外金币 = 蒸发量 × 此系数（模拟火山矿产）。</summary>
        public float DisasterMineBonus = 0.3f;

        // ===== 银行信贷与危机传染（BankingEngine）=====

        /// <summary>是否启用银行信贷系统（富人放贷给穷人，萧条期违约传染）。</summary>
        public bool BankingEnabled = true;

        /// <summary>年利率：借款人每年偿还本金的此比例作为利息。</summary>
        public float CreditRate = 0.1f;

        /// <summary>萧条期违约率：萧条阶段借款人按此比例违约。</summary>
        public float DefaultRateDepression = 0.3f;

        /// <summary>银行危机传染阈值：违约率超过此值时，弱国（GDP 低于违约国）也受波及。</summary>
        public float CrisisContagionThreshold = 0.2f;

        // ===== 年度操作上限（性能保护：默认与现状同量级，可配置调低限流）=====

        /// <summary>年度消费操作上限：SpendingEngine 每年最多处理的富裕生物数。</summary>
        public int SpendingCapPerYear = 5000;

        /// <summary>银行违约处理年度上限：BankingEngine 每年最多处理信贷/违约的王国数。</summary>
        public int BankingDefaultCapPerYear = 500;

        /// <summary>银行危机传染评估年度上限：BankingEngine 每年最多评估的传染伙伴王国数。</summary>
        public int BankingContagionCapPerYear = 500;

        /// <summary>遗产扫描每帧上限：InheritanceEngine 3 秒扫描窗口内每帧最多扫描的存活单位数。</summary>
        public int InheritanceScanPerFrame = 2000;

        // ===== 年度收尾分帧（计划任务 7：帧预算状态机）=====

        /// <summary>年度收尾单帧预算（ms）：每帧最多推进的阶段执行时间（1~100，默认 4）。</summary>
        public int FrameBudgetMs = 4;

        /// <summary>年度收尾窗口（ms）：整个收尾允许的累计时间（100~10000，默认 2000）；超时先延窗再削减。</summary>
        public int CycleWindowMs = 2000;

        // ===== 年度收尾性能诊断（计划任务 1：PerfDiagnostics）=====

        /// <summary>是否启用年度收尾性能诊断（Stopwatch 耗时 + GC.GetTotalMemory(false) 托管内存增量；默认关闭，关闭时零开销）。</summary>
        public bool PerfDiagnosticsEnabled = false;

        /// <summary>年度收尾托管分配预算（KB）：整年分配增量超过该值在汇总中标注超预算（默认 4096KB = 4MB）。</summary>
        public int CycleAllocBudget = 4096;

        // ===== 自动内存清理（MemoryCleanupEngine）=====

        /// <summary>是否启用自动内存清理（空闲期对静态 scratch/缓存集合执行 TrimExcess，默认开启）。</summary>
        public bool MemoryCleanupEnabled = true;

        /// <summary>清理间隔到达时是否强制执行一次 System.GC.Collect（全项目唯一 GC 入口，默认关闭）。</summary>
        public bool MemoryCleanupForceGc = false;

        /// <summary>自动内存清理间隔（秒）：两次清理之间至少相隔的秒数（5~300，默认 30）。</summary>
        public int MemoryCleanupIntervalSeconds = 30;

        /// <summary>清理释放量有意义时是否弹顶部横幅提示（默认开启；HUD 状态行与日志不受此开关影响）。</summary>
        public bool MemoryCleanupNotifyEnabled = true;

        // ===== 中央银行家（NationEngine 玩家参与度）=====

        /// <summary>是否启用中央银行家玩法（国家认领/金库/政策，默认开启）。</summary>
        public bool NationPlayEnabled = true;

        /// <summary>王室财政每期税负比例（城市仓库金币的百分比，1~20，默认 5）。</summary>
        public int TreasuryIncomeRatio = 5;

        /// <summary>持续政策槽位上限（1~5，默认 3）。</summary>
        public int PolicySlots = 3;

        /// <summary>打开内阁面板的快捷键（KeyCode 名，如 G；留空或无效则禁用，默认 G）。</summary>
        public string NationClaimHotkey = "G";

        /// <summary>【W2.8】打开本模组面板时是否暂停游戏（**默认关**）。
        /// 由 UI/UIPauseCoordinator 统一协调：只在"当前未被暂停"时接管，关闭最后一个可见窗口时恢复；
        /// 玩家自己按的暂停不会被改动（本体依据见 UIPauseCoordinator 注释）。</summary>
        public bool PauseOnPanelOpen = false;

        // ===== 经济重构：总开关 + 5 个分层开关（R0 骨架与数据层）=====

        /// <summary>【R0】经济重构总开关（**默认开**）。关闭 = **纯原版（镜像）**：
        /// 年度钩子第一行返回、王国金库拒写、流动流水不记 —— 与不开本特性逐项一致。</summary>
        public bool EconReworkEnabled = true;

        /// <summary>【R0】金库层开关：城市 / 国家金库、税收改道、工资与内帑（R1 起生效）。</summary>
        public bool TreasuryEnabled = true;

        /// <summary>【R0】本地市场开关：城市供需定价（R3 起生效）。</summary>
        public bool MarketEnabled = true;

        /// <summary>【R0】特产与国家市场开关（R4 起生效）。</summary>
        public bool SpecialtyEnabled = true;

        /// <summary>【R0】城市控制力开关（R2 起生效）。</summary>
        public bool ControlEnabled = true;

        /// <summary>【R0】生物阶层开关（R2 起生效）。</summary>
        public bool EstatesEnabled = true;

        // ===== 经济重构：金库与流动的数值（R1）=====

        /// <summary>【R1】城主税收提成（合法火耗）：市民税里归城主的比例，其余入城市金库。默认 0.2。</summary>
        public float LeaderCut = 0.2f;

        /// <summary>【R1】国王内帑率：国库**本年流入**里归国王个人的比例。默认 0.10。</summary>
        public float PrivyPurseRate = 0.10f;

        // ===== 【R5 内阁经济线】国债 / 专营令 / 政策执行度 / 王室专营（2026-10-16） =====
        public bool NationDebtEnabled = true;
        public float NationDebtRate = 0.06f;
        public int NationDebtIssueMin = 50;
        public float NationDebtCityCap = 0.30f;
        public int NationDebtDefaultYears = 5;
        public float NationDebtHaircut = 0.5f;
        public bool MonopolyEnabled = true;
        public float MonopolyRate = 0.15f;
        public float MonopolyPressure = 1.5f;
        public bool PolicyEnforcementEnabled = true;
        public float EnforceMin = 0.35f;
        public float EnforceControlW = 0.65f;
        public float EnforceStabilityW = 0.35f;
        public bool RoyalVentureEnabled = true;
        public float RoyalVentureShare = 0.25f;
        public float RoyalVenturePressure = 2.0f;
        public float PressureDecay = 2f;
        public float PressureFull = 100f;


        /// <summary>【R1】自然死亡遗产的家人份额（其余入金库；无家人则全部入金库）。默认 0.7。</summary>
        public float InheritFamilyRate = 0.7f;

        /// <summary>【R1】城主工资·小村档（人口 &lt; 50 的定额年金）。默认 30。</summary>
        public int SalaryVillage = 30;

        /// <summary>【R1】城主工资·中城档（人口 50~200 的定额年金）。默认 100。</summary>
        public int SalaryTown = 100;

        /// <summary>【R1】城主工资·大城档（人口 &gt; 200 的定额年金）。默认 300。</summary>
        public int SalaryCity = 300;

        /// <summary>【R1】消费回补损耗率：买食物/修装备/打造/烟花款回流城市金库时真销毁的比例（平衡阀）。默认 0 = 全额回流。</summary>
        public float MarketLeakRate = 0f;

        // ===== 经济重构：阶层与控制力（R2）=====

        /// <summary>【R2】市民财富分位线：本城 Unit 中个人 money 达到该分位的算市民。默认 0.7 = P70。</summary>
        public float EstateBurgherPercentile = 0.7f;

        /// <summary>【R2】贵族人均应税能力。默认 240。</summary>
        public int EstateCapacityNoble = 240;

        /// <summary>【R2】士兵人均应税能力。默认 80。</summary>
        public int EstateCapacitySoldier = 80;

        /// <summary>【R2】市民人均应税能力。默认 120。</summary>
        public int EstateCapacityBurgher = 120;

        /// <summary>【R2】平民人均应税能力。默认 60。</summary>
        public int EstateCapacityCommoner = 60;

        /// <summary>【R2】贵族税率。默认 0.05。</summary>
        public float EstateRateNoble = 0.05f;

        /// <summary>【R2】士兵税率。默认 0.08。</summary>
        public float EstateRateSoldier = 0.08f;

        /// <summary>【R2】市民税率。默认 0.15。</summary>
        public float EstateRateBurgher = 0.15f;

        /// <summary>【R2】平民税率。默认 0.20。</summary>
        public float EstateRateCommoner = 0.20f;

        /// <summary>【R2】贵族容忍度。默认 0.05。</summary>
        public float EstateToleranceNoble = 0.05f;

        /// <summary>【R2】士兵容忍度。默认 0.12。</summary>
        public float EstateToleranceSoldier = 0.12f;

        /// <summary>【R2】市民容忍度。默认 0.10。</summary>
        public float EstateToleranceBurgher = 0.10f;

        /// <summary>【R2】平民容忍度。默认 0.15。</summary>
        public float EstateToleranceCommoner = 0.15f;

        /// <summary>【R2】控制力·到首都每格衰减的 proximity。默认 1.0 = 远离 100 格归零。</summary>
        public float ControlDecayPerTile = 1.0f;

        /// <summary>【R2】控制力基底（proximity 0 时的底值）。默认 0.20。</summary>
        public float ControlBase = 0.20f;

        /// <summary>【R2】控制力低于 <see cref="ControlUnrestThreshold"/> 时，动乱阈值的下移比例。默认 0.10。</summary>
        public float ControlUnrestFactor = 0.10f;

        /// <summary>【R2】触发「控制力压低动乱阈值」的控制力下限。默认 0.5。</summary>
        public float ControlUnrestThreshold = 0.5f;


        // ===== 经济重构：本地市场（R3）=====

        /// <summary>【R3】价格弹性：供需比对价格的影响强度。默认 1.0。</summary>
        public float MarketElasticity = 1.0f;

        /// <summary>【R3】价格下限倍数（相对基准价）。默认 0.30。</summary>
        public float MarketPriceMin = 0.3f;

        /// <summary>【R3】价格上限倍数（相对基准价）。默认 3.00。</summary>
        public float MarketPriceMax = 3.0f;

        /// <summary>【R3】价格平滑：上年价格权重。默认 0.70（新价占 0.30，防跳变）。</summary>
        public float MarketSmoothOld = 0.7f;

        /// <summary>【R3】食物基准价（R3 只给"食物"这一个商品定价，逐资源定价留 R4）。默认 2.00。</summary>
        public float MarketFoodBaseCost = 2.0f;

        /// <summary>【R3】每人基础食物需求系数。默认 1.0。</summary>
        public float MarketDemandFoodBase = 1.0f;

        /// <summary>【R3】贵族人均食物需求加权。默认 1.5。</summary>
        public float MarketDemandNoble = 1.5f;

        /// <summary>【R3】市民人均食物需求加权。默认 1.2。</summary>
        public float MarketDemandBurgher = 1.2f;

        /// <summary>【R3】平民人均食物需求加权。默认 1.0。</summary>
        public float MarketDemandCommoner = 1.0f;

        /// <summary>【R3】士兵人均食物需求加权。默认 1.0。</summary>
        public float MarketDemandSoldier = 1.0f;

        /// <summary>【R3】接管食物结算开关：打开后市民按本地市价买食物（关闭＝原版价，镜像承诺）。默认关。</summary>
        public bool MarketTakeover = false;

        private static UnrestConfig _instance;

        /// <summary>全局单例。</summary>
        public static UnrestConfig Instance
        {
            get
            {
                if (_instance == null) _instance = new UnrestConfig();
                return _instance;
            }
            private set { _instance = value; } // 全项目零外部赋值，收紧为私有 set
        }
    }
}
