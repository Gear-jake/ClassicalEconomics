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
        /// 【2026-10-17 更正】用户澄清："不是时间 300 年，是**显示的记录** 300 年" ——
        /// 300 年指的是**图表/历史窗口**（见 HistoryService.Capacity），不是阶段时长；
        /// 阶段时长已改回本档：下限 10 年、上限 50 年、同向基尼 12 年（阶段落在 10–51 年）。
        /// </summary>
        public int CycleMinDuration = 10;

        /// <summary>【设置精简】节奏预设：0=悠闲（阶段更长）/1=标准/2=紧凑。改这里会连带改一整套周期数值。</summary>
        public int PacePreset = 1;

        /// <summary>【设置精简】难度预设：0=宽松/1=标准/2=严苛。改这里会连带改民怨门槛、税率、债务利率、专营抽成等一整组数值。</summary>
        public int DifficultyPreset = 1;

        // 【2026-11-30 用户要求】宰相的"国王信任度"开关 + 难易度。
        // 0=宽松（涨得快跌得慢、王命宽松）1=标准 2=严厉（跌得快、王命苛刻、低信任惩罚更重）
        // 关掉时整套信任/王命/罢相都不参与运行（等同旧行为）。
        public bool RoyalTrustEnabled = true;
        public int RoyalTrustDifficulty = 1;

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



        // ===== 街头起义（政权彻底崩塌）=====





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

        /// <summary>UI 整体缩放系数（0.8~3.0，默认 1.2；上限 2026-10-19 由 1.6 提到 3.0）：
        /// 字号、按钮宽高、行高统一乘此系数。放大后侧栏条目超出视口可滚动，不会点不到。</summary>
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

        /// <summary>
        /// 【2026-12-10 · 扮演范围】0 = 仅本国（默认），1 = 整个帝国。
        ///
        /// 认领主体仍是**单个 Kingdom**（NationEngine 的锚点不动），本项只切「统计与操作范围」：
        /// 帝国模式下显示改成对成员王国求和/聚合，改状态的操作逐国执行（见 Core/Compat/EmpireScope.cs）。
        /// 帝盒不在场、或该国不是帝国成员 / 帝国成员数 ≤ 1 时**强制按 0 处理**，
        /// 所以非帝盒玩家的行为与改造前逐位相同。
        /// </summary>
        public int PlayScope = 0;

        /// <summary>王室财政每期税负比例（城市仓库金币的百分比，1~20，默认 5）。</summary>
        public int TreasuryIncomeRatio = 5;

        /// <summary>持续政策槽位上限（1~5，默认 3）。</summary>
        public int PolicySlots = 3;

        /// <summary>
        /// 打开内阁面板的快捷键（KeyCode 名，如 K；留空或无效则禁用）。
        ///
        /// 【1-C 默认值 G→K】719 原版把 <c>G</c> 绑给了 <c>control_unit</c>（进入"操控单位"）
        /// ⇒ 按 G 会**同时**触发原版动作，玩家体感"快捷键失灵/行为诡异"。
        /// 719 的原版空闲字母只有 B/I/J/K/L，其中 B 被 Supower、L 被 avbsConfigurations 占用 ⇒ 选 K。
        /// 旧配置里存着 "G" 的，会被 <see cref="EconomyMod.Services.EconomyConfigCallbacks"/> 自动迁到 K 并提示一次。
        /// </summary>
        public string NationClaimHotkey = "K";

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
        public bool MonopolyEnabled = true;
        public float MonopolyRate = 0.15f;
        public float MonopolyPressure = 1.5f;
        public bool PolicyEnforcementEnabled = true;
        public float EnforceMin = 0.35f;
        public float EnforceControlW = 0.65f;
        public float EnforceStabilityW = 0.35f;
        public float PressureDecay = 2f;
        public float PressureFull = 100f;

        // ===== 【Wave5 · 接缝冻结】五条线的新系统参数（2026-11-14，照 HANDOFF-接缝冻结 §3⑨）=====
        // 这些是**内部调参**，刻意不进设置界面（Test-ConfigDocs 的「设置面 ≤ 10 项」契约）：
        // 不要加 locale 键、不要动 default_config.json。空壳阶段打开这些开关也零行为变化。

        // ===== AI 税率 =====
        /// <summary>AI 国家是否自动调逐城税率（线 P0）。</summary>
        public bool TaxAiEnabled = true;

        /// <summary>税 AI 调整强度系数（线 P0）。</summary>
        public float TaxAiStrength = 1.0f;

        /// <summary>玩家手动改过该城税率后，AI 几年内不再碰它（线 P0）。</summary>
        public int TaxAiHoldYears = 3;

        // ===== 贡率 =====
        /// <summary>城→国基准贡率（对齐原版 base_tax_rate_tribute）。</summary>
        public float TributeRateBase = 0.5f;

        /// <summary>true = 回退原版 getTaxRateTribute()，不用我们的贡率。</summary>
        public bool TributeUseVanilla = false;

        // ===== 贪污 =====
        /// <summary>贪污模块开关（线 P2a）。</summary>
        public bool CorruptionEnabled = true;

        /// <summary>市长每年从城账划走的私比例（线 P2a，默认 5%）。</summary>
        public float CorruptionMayorRate = 0.05f;

        /// <summary>国王每年从国库划走的私比例（线 P2a，默认 10%）。</summary>
        public float CorruptionKingRate = 0.10f;

        // ===== 稳定度 =====
        /// <summary>稳定度模块开关（线 P2b）。</summary>
        public bool StabilityEnabled = true;

        /// <summary>稳定度对动荡阈值的影响权重（线 P2b）。</summary>
        public float StabilityUnrestWeight = 1.0f;

        // ===== 贸易政策 / 贸易战 =====
        /// <summary>贸易政策开关（线 P3，关税/禁运）。</summary>
        public bool TradePolicyEnabled = true;

        /// <summary>贸易战开关（线 P3，敌意累积/宣战理由）。</summary>
        public bool TradeWarEnabled = true;

        // ===== 商队 =====
        /// <summary>商队开关（线 P4，往返制）。</summary>
        public bool CaravanEnabled = true;

        /// <summary>
        /// 【2026-12-08 · 用户问「为什么商队无法隐藏」】地图上**商队路线与标记**的显示开关。
        ///
        /// 与 <see cref="CaravanEnabled"/> 是两件事，不要合并：
        ///   · <c>CaravanEnabled</c> 管**生成/派发** —— 关掉只是不再派出新商队，已在途的那批照旧画完；
        ///   · <c>CaravanVisible</c> 管**画面** —— 关掉立刻把已画出来的路线与标记全部藏起来，派发照旧，
        ///     再打开时按当前在途商队完整重画（关一次再开必须能恢复，见 <see cref="UI.CaravanRouteOverlay"/>）。
        ///
        /// 读取点：UI/CaravanRouteOverlay.LateUpdate（每帧首判）；写入口：二级设置页「商队 → 商队显示」。
        /// 持久化走 config.json 的 <c>caravan_visible</c> 键（EconomyConfigCallbacks.SetConfigBool）。
        /// </summary>
        public bool CaravanVisible = true;

        // ===== 【M2 航海贸易】内部调参（不进 default_config.json）=====
        /// <summary>海运贸易模块总开关。</summary>
        public bool SeaTradeEnabled = true;

        /// <summary>物价水平（价格革命）开关：影响特产结算价，默认开。</summary>
        public bool PriceLevelEnabled = true;
        /// <summary>每条航线年收益基数（金币）。</summary>
        public int SeaTradeRouteIncome = 40;
        /// <summary>每国最大航线数（受港口数量限制）。</summary>
        public int SeaTradeMaxRoutes = 3;
        /// <summary>每船遇险概率（千分比），遇险损失一半收益。</summary>
        public int SeaTradeRiskPermille = 120;

        // ===== 【B4】海贸风险：风暴 / 海盗（千分比，逐年按航线判定）=====
        /// <summary>风暴概率（‰）：损货，当条收益减半。</summary>
        public int SeaTradeStormPermille = 60;
        /// <summary>海盗概率（‰）：当条收益归零，并向日志记一笔。</summary>
        public int SeaTradePiratePermille = 40;

        /// <summary>宗教改革：改奉多数派信仰时一次性增加的民怨压力。</summary>
        public int ReligionReformPressure = 15;

        /// <summary>【平滑边境】渲染层开关（默认关：它是本包唯一会碰地图重绘的改动）。</summary>
        public bool SmoothBorderEnabled = true;

        /// <summary>【A1/内部调参】整图画布渲染开关（帝盒式）。默认 false：先用现有像素路径，B1 上线后再开。</summary>
        public bool BorderCanvasEnabled = false;   // 【2026-11-19 回退】画布路径导致画面变成方块边界（写到 _canvas 后再 Publish 没生效），先关掉恢复原平滑路径，等定位后再开

        /// <summary>【HOI4 风格地图名】王国/城市世界空间大字（默认开）。</summary>
        public bool Hoi4LabelsEnabled = true;

        /// <summary>
        /// 【钢铁图志在场时是否仍用我们的平滑边境】默认 true = 平滑边界优先（用户 2026-12-08 明确要平滑国界）。
        /// 关掉 ⇒ 地图整体让位给 Steel Atlas（它的政治色块 + 细国界）。
        /// 注意：两者都接管 ZoneCalculator/QuantumSpriteLibrary 的同一接缝，**只能二选一**，无法叠加。
        /// </summary>
        public bool SmoothBorderOverSteelAtlas = true;

        // ===== 【2026-11-18 用户决定】装备与书籍两条线从计划中删除：
        // 实机里看不到任何影响（装备进不了手持渲染、书的四维加成也不明显），先关掉，不再产出。
        /// <summary>自定义装备（6 火器 + 7 护甲）是否注册。默认关。</summary>
        public bool TechArmoryEnabled = false;   // 【2026-12-03】随科技线下线一并关闭（默认关）：注册始终进行（TechEnabled 开时），此项只管把枪发到士兵手上
        /// <summary>自定义书籍类型是否注册。默认关。</summary>
        public bool ClassicalBooksEnabled = false;

        /// <summary>【HOI4 名牌字体】0=游戏当前字体 1=微软雅黑 2=黑体 3=楷体 4=宋体 5=Arial。</summary>
        public int Hoi4LabelFontIndex = 0;

        /// <summary>【名牌字号倍率】玩家可在文化页 +/- 调整；0.5~3.0，默认 1.0。</summary>
        public float Hoi4LabelScale = 1f;

        /// <summary>【城市名字号倍率】默认 0.42（城名比国名小一号）；模组设置里可调。</summary>
        public float Hoi4LabelCityScale = 0.42f;   // 默认开：v1 只接管城市着色且异常自动回退；要恢复原版把它改 false

        // ===== 【M3 宗教】内部调参（不进 default_config.json）=====
        /// <summary>宗教模块总开关。</summary>
        public bool ReligionEnabled = true;
        /// <summary>每座神殿提供的凝聚力。</summary>
        public float ReligionCohesionPerTemple = 8f;

        // ===== 【日志】默认只留年度摘要；逐人/逐城明细需手动打开 =====
        /// <summary>明细日志开关（逐市民消费、逐城市价/进贡、金库结算、锻造失败、死亡遗产）。默认 false。</summary>
        public bool LogVerbose = false;

        /// <summary>
        /// 【2026-12-08 用户要求】runtime.log 的**分级阈值**（0–3）：
        /// 0=关闭（一行都不写）/ 1=仅错误 / 2=重要（Error+Warn+Info，**默认**）/ 3=全部（含 Debug 高频诊断）。
        /// 过滤在 RuntimeLog 写盘前判定：低于阈值的一律不落盘；带 Func&lt;string&gt; 的惰性重载连字符串都不拼。
        /// 界面键名 settings_log_verbosity（UI 由 settings-advanced 接线）。
        /// </summary>
        public int LogVerbosity = 2;

        /// <summary>【排障开关】军队名牌/兵力数字接管（PatchArmyLabel）。默认 false：一旦它和原版列表窗口打架，关掉即可排除。</summary>
        public bool ArmyLabelEnabled = true;   // 【2026-11-20】恢复默认开启（之前默认 false 导致「地图军队名牌」设置看起来失效）

        /// <summary>
        /// 【2026-12-08 · 并回 NML 模组设置】地图铭牌上的 GDP 后缀开关。
        ///
        /// 原先只有 Core.NameplateGdp.Enabled 一个 public static 字段（自绘设置页直接翻它）。
        /// 现在 NML 设置面（economy_advanced 组的 gdp_nameplate 键）只认本字段：
        /// NameplateGdp.Enabled 已改成**委托本字段**的读写属性（名牌每帧读它），
        /// 所以这里才是唯一真源，两边不会各存一份状态。
        /// </summary>
        public bool GdpNameplateEnabled = true;

        /// <summary>
        /// 【2026-12-10 · 帝盒账本回灌】把本模组年度国库收支按**语义**喂回帝国盒子的月度账本
        /// （<c>TreasurySystem.Record(Kingdom, long, TreasuryCategory)</c>）。
        ///
        /// 为什么需要：征税由本模组接管后，帝盒的 <c>TreasuryData.periods</c> 再不被
        /// <c>KingdomExtension.AddMoney/SubMoney</c> 喂账 ⇒ <c>TreasuryRules.Report</c> 在
        /// <c>data.started &lt; 0</c> 处合法早退 ⇒ 它给出的 income / months 恒 0。
        /// 回灌只写它的**分类账**，不改它的结算逻辑、不动它的钱。
        ///
        /// 默认开；关掉即回到「帝盒账本为空、两本账各算各的」旧行为。
        /// NML 键：economy_advanced / feed_empirecraft_ledger（TEXT "1"/"0"）。
        /// </summary>
        public bool FeedEmpirecraftLedger = true;

        /// <summary>
        /// 【2026-12-12 · 冲突裁决总开关】外部四大模组与本模组"两套数打架"时的统一处置开关。
        ///
        /// true（默认）= 按 lead 拍板的裁决执行：同一笔经济效果只有一方生效（让位）、
        ///   采纳上游口径（贡金 25 金上限 / 税率 ×0.6 / 资源上限 99999）、发枪必须带弹、
        ///   钢铁图志人口只加标注 —— 判据全在 `Core/Compat/ConflictRules.cs`，这里是它的唯一真源。
        /// false = 十四项**逐项恢复我们自己的老行为**（让位项照常扣钱、贡金照旧无上限、税率不打折），
        ///   用于排障与 A/B 对照。默认取 true 是**保守值**：让位不改变玩家现有体验的另一侧。
        /// NML 键：economy_advanced / conflict_yield（TEXT "1"/"0"）。
        /// </summary>
        public bool ConflictYield = true;

        /// <summary>
        /// 【2026-12-08 · 并回 NML 模组设置】列装溢价：军械单价 = max(MinUnitPrice, ⌈原料金币价 × 本值⌉)。
        /// 原先是 EquipProcurement.EquipPremium 的 private const 1.5f，现在由 equip_premium 键驱动；
        /// 读取点仍只有 EquipProcurement 一处（每件装备报价算一次，不在热路径）。
        /// </summary>
        public float EquipPremium = 1.5f;

        /// <summary>
        /// 【2026-12-08 · 并回 NML 模组设置】动员期军饷倍率：动员中的军队军饷 × 本值（未动员恒 1.0）。
        /// 原先是 ArmyMobilization.UpliftRate = 0.30f（上浮 30%，等价 1.3 倍）；这里按**倍率**存，
        /// 因为设置界面写「1.3 倍」比「上浮 30%」更不容易被误读成绝对值。
        /// </summary>
        public float MobilizeSalaryMultiplier = 1.3f;

        // ===== 【战乱 · 控制力】每一场进行中的战争给非首都城市控制力的惩罚 =====
        /// <summary>每多一场进行中的战争，非首都城市控制力 ×(1 − 该值)。</summary>
        public float WarControlPenaltyPerWar = 0.06f;
        /// <summary>战乱惩罚总上限（0.30 ⇒ 最多打到 70%）。</summary>
        public float WarControlPenaltyMax = 0.30f;

        /// <summary>
        /// 【2026-12-02】每国每半年度最多派出的商队数（线 P4）。
        /// 2 → 3：与 CaravanEngine.MinPerKingdom 同步（下限本来就是 3，默认 2 等于被下限覆盖，配置看不出差别）。
        /// </summary>
        public int CaravanPerKingdom = 9;   // 【2026-12-02】3 → 9：用户要求「在场商队多翻几倍」

        /// <summary>
        /// 【2026-12-02 · B 取消硬上限】全图同时在途的商队上限（线 P4）。
        /// 12 → 48：旧值是「防原版单位爆掉」的年代留下的（那时每支商队都是真单位）；
        /// 现在商队只是数据（无单位、无渲染对象），硬上限没有性能理由，48 只是防极端配置失控。
        /// **引擎语义**：&lt;= 0 ⇒ 不限；1..11 ⇒ 抬到 12（CaravanEngine.MinGlobal 下限不破）。
        /// 注意：这是「同时在途」的上限，不是「每轮派发总量」。
        /// </summary>
        public int CaravanGlobalMax = 200;  // 【2026-12-02】48 → 200：同上，全场同时上限也放大

        /// <summary>
        /// 【2026-12-02】陆商速度（格 / **世界秒**）。单趟耗时 = 路线格数 ÷ 该速度，
        /// 世界秒随游戏倍速缩放 ⇒ 5 速下同一趟在屏幕上快 5 倍。
        /// 参考：1 个游戏年 ≈ 20 世界秒，所以 40 格 ÷ 2.0 = 20 世界秒 ≈ 1 个游戏年。
        /// &lt;=0 回落引擎默认 2.0。
        /// </summary>
        public float CaravanSpeed = 2.0f;

        /// <summary>【2026-12-02】海商速度（格 / 世界秒），默认 3.0（帆船略快于陆路）。&lt;=0 回落 3.0。</summary>
        public float SeaCaravanSpeed = 3.0f;

        // ===== 科技线路（Wave6 · 三序列科技树：实业 / 财计 / 军备）=====
        // 用户口径（2026-11-14）：① 科技线是研发出来的，不看人口；② 学帝盒与近代战争的科技线。
        //   帝盒 = 数据驱动节点树（Technology/*.json + TechGraphView 节点图）；
        //   近代战争 = 序列 × 阶位（config/sequences/*.json，每阶绑一个可观测状态）；
        //   本模组取交集：三条序列 × 四阶 的节点树（结构在 Core\Tech\TechStage.cs）+ 研发投入换点数 + 点数买节点。
        // 内部调参：不进 default_config.json（设置面 ≤ 10 项契约），不开 locale 键。

        /// <summary>科技线路总开关。</summary>
        // 【2026-12-03 用户拍板】科技线整体下线，交给其他模组做。
        //   关掉这一项即等价于：不注册火器/护甲、不建装备分组、不发研究点、
        //   Factory/TechPolicy/PatchTechKingdomWindow 全部短路、科技页不出现。
        // 【2026-12-09 核实更正】不只是「开关关掉」——`Core/Tech/` 整个目录已删除，全仓再无
        //   TechLine / TechStage 的实现或调用（grep 只剩本段注释）。本字段保留为历史标记，恒 false，
        //   不要据此以为科技线还能一键恢复；要重做请从零建。
        public bool TechEnabled = false;

        /// <summary>节点基础花费（研究点，第 1 阶）。</summary>
        public int TechNodeBaseCost = 20;

        /// <summary>同一序列每上一阶的花费倍增（千分比，默认 2200 = ×2.2）。</summary>
        public int TechNodeCostGrowthPermille = 2200;

        /// <summary>实业序列每阶的税基加成（0.03 = +3%/阶）。</summary>
        public float TechIndustryBonusPerTier = 0.03f;

        /// <summary>财计序列每阶的贸易加成。</summary>
        public float TechFinanceBonusPerTier = 0.04f;

        /// <summary>军备序列每阶的军饷效率加成（省钱幅度）。</summary>
        public float TechMilitaryBonusPerTier = 0.05f;

        /// <summary>任一序列达到该阶即进入「文艺复兴」。</summary>
        public int TechRenaissanceTier = 2;

        /// <summary>进入「文艺复兴」还需要的已解锁节点数下限。</summary>
        public int TechRenaissanceMinNodes = 2;

        /// <summary>任一序列达到该阶即进入「资本主义萌芽」。</summary>
        public int TechCapitalismTier = 4;

        /// <summary>进入「资本主义萌芽」还需要的已解锁节点数下限。</summary>
        public int TechCapitalismMinNodes = 6;

        /// <summary>每年研发预算 = 国库余额 × 本千分比（默认 100‰ = 10%）。</summary>
        public int TechInvestPermille = 100;

        /// <summary>每年研发预算上限（枚金币），防一次性掏空国库。</summary>
        public int TechInvestCapPerYear = 200;

        /// <summary>多少枚金币折 1 点研究点（默认 10）。</summary>
        public int TechCoinsPerPoint = 10;

        /// <summary>研发执行度下限（0~1；其余部分由控制力补足，控制力低的边地钱花不到位）。</summary>
        public float TechExecutionFloor = 0.5f;

        /// <summary>时代晋级的民怨缓解量（走 CabinetPressure.Add，负数）。</summary>
        public int TechPromoteRelief = 20;

        /// <summary>每档时代带来的效率加成（1.0 + 档位 × 本值）。</summary>
        public float TechEfficiencyPerStage = 0.05f;

        /// <summary>每年每城最多给多少名士兵换装（0 = 关闭换装）。</summary>
        public int TechModernizePerCity = 8;

        /// <summary>是否在原版王国窗口里加「时代」行 + 科技页签（**默认关**）。
        /// 打开 = 采用帝盒 KingdomWindowPatch 的接管式做法；代价是与帝盒类模组抢同一个方法，
        /// 且本项目 2026-10-15 掩码实证过"给原版窗口行方法打补丁会让国家面板城市列表点不动"。</summary>
        public bool TechKingdomWindowEnabled = true;

        /// <summary>城市自身产研：每城每年产出的研究点（帝盒 base_per_city 口径）。</summary>
        public int TechResearchPerCity = 1;

        /// <summary>每 100 人口每年额外产出的研究点。</summary>
        public int TechResearchPer100Pop = 1;

        /// <summary>战争对产研的打折（0.25 = 战中产出 ×0.75）。</summary>
        public float TechWarPenalty = 0.25f;

        /// <summary>技术扩散：已掌握该节点的其它王国，每国让费用降多少（0.10 = -10%）。</summary>
        public float TechDiffusionPerKingdom = 0.10f;

        /// <summary>技术扩散折扣上限（0.50 = 最多打五折）。</summary>
        public float TechDiffusionMax = 0.50f;

        /// <summary>超时代惩罚：节点档次高于本国时代 1 档以上时的费用倍率（10 = ×10）。</summary>
        public float TechBeyondEraCostMultiplier = 10f;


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
        /// <summary>【2026-11-13 用户实测反馈】控制力地图"衰减有点弱、颜色不明显"。
        /// λ 的算法是「先按本国跨度解出让最远城市 ≈ TargetFarthest(0.50)，再 ÷ 本值」，
        /// 所以本值是唯一能"整体加强衰减"的旋钮（TargetFarthest 被 Test-ControlEngine 钉死不许改）。
        /// 1.0 → 2.0 的效果（base=0.20，dist=本国最远城市）：
        ///   最远城市 0.50 → 0.29；中段 0.68 → 0.44 ⇒ 整张图的梯度从"一片偏绿"变成
        ///   "首都深绿 → 中段黄 → 边疆红"，色阶才看得出来。
        /// </summary>
        public float ControlDecayPerTile = 2.0f;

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
