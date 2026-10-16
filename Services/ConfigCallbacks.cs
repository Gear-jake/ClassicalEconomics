using EconomyMod.Models;
using EconomyMod.UI;
using NeoModLoader.General;

namespace EconomyMod.Services
{
    /// <summary>
    /// NML 模组设置（default_config.json）回调桥：
    /// NML 在设置窗口关闭时调用回调方法，此处将值写入 UnrestConfig 运行时单例。
    /// 类名必须与 default_config.json 中 "Callback" 的类名一致（NML 按简单类名跨程序集解析）。
    /// </summary>
    public static class EconomyConfigCallbacks
    {
        private const string GroupId = "economy_general";

        /// <summary>
        /// 将本模组 Locales/*.json 注册到 NML 多语言系统，
        /// 使模组设置窗口中的分组/配置项标签显示中文。
        /// zh/ch/cz 均注册中文（cz 为本机当前游戏语言码），en 注册英文。
        /// </summary>
        public static void RegisterLocales()
        {
            try
            {
                var main = EconomyModMain.Instance;
                if (main == null) return;
                var decl = main.GetDeclaration();
                if (decl == null) return;
                string dir = main.GetLocaleFilesDirectory(decl);
                string chPath = System.IO.Path.Combine(dir, "ch.json");
                string enPath = System.IO.Path.Combine(dir, "en.json");
                string zhTwPath = System.IO.Path.Combine(dir, "zh_tw.json");
                string ruPath = System.IO.Path.Combine(dir, "ru.json");
                if (System.IO.File.Exists(chPath))
                {
                    LM.LoadLocale("zh", chPath);
                    LM.LoadLocale("ch", chPath); // 繁体中文语言码
                    LM.LoadLocale("cz", chPath); // 简体中文语言码 → 同样汉化
                }
                if (System.IO.File.Exists(enPath))
                {
                    LM.LoadLocale("en", enPath);
                }
                if (System.IO.File.Exists(zhTwPath))
                {
                    LM.LoadLocale("zh_tw", zhTwPath); // 繁体独立文件
                }
                if (System.IO.File.Exists(ruPath))
                {
                    LM.LoadLocale("ru", ruPath); // 俄语
                }
                LM.ApplyLocale(false);
                RegisterConfigLocale();
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning($"[ClassicalEconomics] 注册本地化失败: {e.Message}");
            }
        }

        /// <summary>default_config.json 全部配置项 Id（用于注入设置窗口本地化）。</summary>
        private static readonly string[] AllConfigIds =
        {
            "unrest_enabled", "log_worldlog", "gini_threshold",
            "unrest_grace_years", "unrest_max_cities", "policy_enabled", "cycle_enabled",
            "regime_change_enabled", "gini_collapse_enabled",
            "policy_gini_threshold", "policy_attempt_chance", "policy_cooldown_years",
            "cycle_gini_high", "cycle_gini_low", "cycle_gini_periods", "boom_stimulus_ratio",
            "boom_bubble_factor", "bubble_threshold", "boom_max_duration", "recession_max_duration",
            "depression_max_duration", "recovery_max_duration", "survival_line", "war_plunder_ratio",
            "war_waste_ratio", "perf_preset", "chart_show_global_wealth", "specialty_output_base", "specialty_scarcity_factor", "specialty_price_max", "national_trade_max_per_city", "estates_recompute_years", "market_recompute_years", "revolution_delay_years", "revolution_kill_ratio",
            "uprising_gini_threshold", "uprising_delay_years", "kill_rich_ratio", "kill_rich_redist_ratio",
            "population_enabled", "population_overcrowd", "era_enabled",
            "era_duration_years", "collapse_drop_ratio", "collapse_duration_years",
            "flourish_military_ratio", "flourish_periods", "labor_enabled", "labor_wage_base",
            "wealth_tax_enabled", "wealth_tax_ratio", "wealth_tax_line",
            "real_time_refresh", "real_time_interval", "real_time_refresh_threshold", "real_time_refresh_budget", "money_velocity", "inflation_bubble_boost",
            "disaster_enabled", "disaster_wealth_loss", "disaster_mine_bonus", "banking_enabled",
            "credit_rate", "default_rate_depression", "crisis_contagion_threshold",
            "spending_cap_per_year", "banking_default_cap_per_year", "banking_contagion_cap_per_year",
            "frame_budget_ms", "cycle_window_ms",
            "inheritance_scan_per_frame",
            "perf_diagnostics_enabled", "cycle_alloc_budget",
            "memory_cleanup_enabled", "memory_cleanup_force_gc", "memory_cleanup_interval_seconds",
            "memory_cleanup_notify_enabled",
            "nation_play_enabled", "treasury_income_ratio", "policy_slots",
            "nation_claim_hotkey", "ui_scale", "pause_on_panel_open",
            "event_chance_player", "event_chance_ai", "event_cooldown_years",
            "bank_enabled", "bank_money_supply_factor", "bank_max_loans_per_city", "bank_deposit_ratio_default",
            "ruler_personality_enabled",
            "econ_rework_enabled", "treasury_enabled", "market_enabled",
            "specialty_enabled", "control_enabled", "estates_enabled",
            "nation_debt_enabled", "nation_debt_rate", "nation_debt_issue_min", "nation_debt_city_cap", "nation_debt_default_years", "nation_debt_haircut", "monopoly_enabled", "monopoly_rate", "monopoly_pressure", "policy_enforcement_enabled", "enforce_min", "enforce_control_w", "enforce_stability_w", "royal_venture_enabled", "royal_venture_share", "royal_venture_pressure", "pressure_decay", "pressure_full",
            "leader_cut", "privy_purse_rate", "inherit_family_rate",
            "salary_village", "salary_town", "salary_city", "market_leak_rate",
            // 经济重构（R2）：阶层与控制力
            "estate_burgher_percentile",
            "estate_capacity_noble", "estate_capacity_soldier", "estate_capacity_burgher", "estate_capacity_commoner",
            "estate_rate_noble", "estate_rate_soldier", "estate_rate_burgher", "estate_rate_commoner",
            "estate_tolerance_noble", "estate_tolerance_soldier", "estate_tolerance_burgher", "estate_tolerance_commoner",
            "control_decay_per_tile", "control_base", "control_unrest_factor", "control_unrest_threshold",
    "market_elasticity", "market_price_min", "market_price_max", "market_smooth_old", "market_food_base_cost", "market_demand_food_base", "market_demand_noble", "market_demand_burgher", "market_demand_commoner", "market_demand_soldier", "market_takeover",
        };

        /// <summary>
        /// 把所有配置项标签注入 NML 当前 locale 字典（设置窗口跟随游戏语言），
        /// 使设置窗口分组/配置项名称/描述显示对应语言（zh/zh_tw/en/ru）。
        /// AddToCurrentLocale 写入的是 NML 当前 locale，与游戏语言码无关，
        /// 因此无论游戏语言如何设置，设置窗口都跟随模组界面语言。
        /// 语言切换后需重新调用。
        /// </summary>
        public static void RegisterConfigLocale()
        {
            try
            {
                // 分组名
                LM.AddToCurrentLocale(GroupId, LocalizationService.Get(GroupId));
                // 全部配置项（Id + Description）
                foreach (var id in AllConfigIds)
                {
                    LM.AddToCurrentLocale(id, LocalizationService.Get(id));
                    LM.AddToCurrentLocale(id + " Description", LocalizationService.Get(id + " Description"));
                }
                LM.ApplyLocale(false);
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning($"[ClassicalEconomics] 注入配置项本地化失败: {e.Message}");
            }
        }

        /// <summary>
        /// 模组加载时从 NML ModConfig 拉取一次全部配置值，确保运行值与设置窗口一致
        /// （回调在窗口关闭时触发，加载期需主动同步一次）。
        /// 数值型配置项均为 TEXT（输入框），值以字符串存储，此处解析并限幅写入。
        /// </summary>
        public static void SyncFromModConfig()
        {
            try
            {
                var cfg = EconomyModMain.Instance?.GetConfig();
                if (cfg == null) return;
                var group = cfg[GroupId];
                if (group == null) return;

                var u = UnrestConfig.Instance;

                if (group.TryGetValue("unrest_enabled", out var on))   u.Enabled = on.BoolVal;
                if (group.TryGetValue("log_worldlog", out var log))    u.LogToWorldLog = log.BoolVal;
                if (group.TryGetValue("gini_threshold", out var g))    u.GiniThreshold = ParseFloat(g.TextVal, u.GiniThreshold, 0.1f, 1.0f);
                if (group.TryGetValue("specialty_output_base", out var vA))
                    u.SpecialtyOutputBase = ParseInt(vA.TextVal, u.SpecialtyOutputBase, 1, 200);
                if (group.TryGetValue("specialty_scarcity_factor", out var vB))
                    u.SpecialtyScarcityFactor = ParseFloat(vB.TextVal, u.SpecialtyScarcityFactor, 0f, 5f);
                if (group.TryGetValue("specialty_price_max", out var vC))
                    u.SpecialtyPriceMax = ParseFloat(vC.TextVal, u.SpecialtyPriceMax, 1f, 10f);
                if (group.TryGetValue("national_trade_max_per_city", out var vD))
                    u.NationalTradeMaxPerCity = ParseInt(vD.TextVal, u.NationalTradeMaxPerCity, 1, 20);
                if (group.TryGetValue("chart_show_global_wealth", out var cgw)) u.ChartShowGlobalWealth = cgw.BoolVal;
                if (group.TryGetValue("perf_preset", out var pp))
                {
                    u.PerfPreset = ParseInt(pp.TextVal, u.PerfPreset, 0, 2);
                    EconomyConfigCallbacks.ApplyPerfPreset(u, u.PerfPreset);
                }
                if (group.TryGetValue("estates_recompute_years", out var ery))
                    u.EstatesRecomputeYears = ParseInt(ery.TextVal, u.EstatesRecomputeYears, 1, 10);
                if (group.TryGetValue("market_recompute_years", out var mry))
                    u.MarketRecomputeYears = ParseInt(mry.TextVal, u.MarketRecomputeYears, 1, 10);
                if (group.TryGetValue("unrest_grace_years", out var gr)) u.MinUnrestStartYear = ParseInt(gr.TextVal, u.MinUnrestStartYear, 0, 50);
                if (group.TryGetValue("unrest_max_cities", out var mc))  u.MaxAffectedPerKingdom = ParseInt(mc.TextVal, u.MaxAffectedPerKingdom, 1, 5);
                // 国家政策（降基尼）
                if (group.TryGetValue("policy_enabled", out var pe2))     u.PolicyEnabled = pe2.BoolVal;
                if (group.TryGetValue("regime_change_enabled", out var rc)) u.RegimeChangeEnabled = rc.BoolVal;
                if (group.TryGetValue("gini_collapse_enabled", out var gc)) u.GiniCollapseEnabled = gc.BoolVal;
                if (group.TryGetValue("policy_gini_threshold", out var pgt)) u.PolicyGiniThreshold = ParseFloat(pgt.TextVal, u.PolicyGiniThreshold, 0.5f, 0.95f);
                if (group.TryGetValue("policy_attempt_chance", out var pac)) u.PolicyAttemptChance = ParseFloat(pac.TextVal, u.PolicyAttemptChance, 0f, 1f);
                if (group.TryGetValue("policy_cooldown_years", out var pcy)) u.PolicyCooldownYears = ParseInt(pcy.TextVal, u.PolicyCooldownYears, 0, 50);
                if (group.TryGetValue("cycle_enabled", out var cy))      u.CycleEnabled = cy.BoolVal;
                if (group.TryGetValue("cycle_gini_high", out var gh))    u.CycleGiniHigh = ParseFloat(gh.TextVal, u.CycleGiniHigh, 0.3f, 0.9f);
                if (group.TryGetValue("cycle_gini_low", out var gl))     u.CycleGiniLow = ParseFloat(gl.TextVal, u.CycleGiniLow, 0.2f, 0.7f);
                // M6：批量导入同样保持 high > low 不变量（与 OnGiniHigh/LowChanged 单个回调路径一致），
                // 防止配置异常值（含 NaN/Infinity 被拒绝后走 fallback）破坏周期状态机
                if (u.CycleGiniHigh <= u.CycleGiniLow)
                {
                    u.CycleGiniHigh = UnityEngine.Mathf.Clamp(u.CycleGiniLow + 0.05f, 0.3f, 0.9f);
                    if (u.CycleGiniHigh > 0.9f) u.CycleGiniLow = u.CycleGiniHigh - 0.05f;
                }
                if (group.TryGetValue("cycle_gini_periods", out var gp)) u.CycleGiniPeriods = ParseInt(gp.TextVal, u.CycleGiniPeriods, 1, 5);
                if (group.TryGetValue("boom_stimulus_ratio", out var bs)) u.BoomStimulusRatio = ParseFloat(bs.TextVal, u.BoomStimulusRatio, 0f, 0.1f);
                if (group.TryGetValue("boom_bubble_factor", out var bf)) u.BoomBubbleFactor = ParseFloat(bf.TextVal, u.BoomBubbleFactor, 0.05f, 0.5f);
                if (group.TryGetValue("bubble_threshold", out var bt))   u.BubbleThreshold = ParseFloat(bt.TextVal, u.BubbleThreshold, 1000f, 50000f);
                if (group.TryGetValue("boom_max_duration", out var bm))  u.BoomMaxDuration = ParseInt(bm.TextVal, u.BoomMaxDuration, 2, 20);
                if (group.TryGetValue("recession_max_duration", out var rem)) u.RecessionMaxDuration = ParseInt(rem.TextVal, u.RecessionMaxDuration, 1, 20);
                if (group.TryGetValue("depression_max_duration", out var dem)) u.DepressionMaxDuration = ParseInt(dem.TextVal, u.DepressionMaxDuration, 1, 20);
                if (group.TryGetValue("recovery_max_duration", out var rcm)) u.RecoveryMaxDuration = ParseInt(rcm.TextVal, u.RecoveryMaxDuration, 1, 20);
                if (group.TryGetValue("survival_line", out var sl))      u.SurvivalLine = ParseFloat(sl.TextVal, u.SurvivalLine, 0.5f, 10f);
                if (group.TryGetValue("war_plunder_ratio", out var wp))  u.WarPlunderRatio = ParseFloat(wp.TextVal, u.WarPlunderRatio, 0f, 0.5f);
                if (group.TryGetValue("war_waste_ratio", out var ww))    u.WarWasteRatio = ParseFloat(ww.TextVal, u.WarWasteRatio, 0f, 1f);
                if (group.TryGetValue("revolution_delay_years", out var rd)) u.RevolutionDelayYears = ParseInt(rd.TextVal, u.RevolutionDelayYears, 1, 10);
                if (group.TryGetValue("revolution_kill_ratio", out var rk)) u.RevolutionKillRatio = ParseFloat(rk.TextVal, u.RevolutionKillRatio, 0.1f, 0.8f);
                // 街头起义（政权崩塌）
                if (group.TryGetValue("uprising_gini_threshold", out var ug)) u.UprisingGiniThreshold = ParseFloat(ug.TextVal, u.UprisingGiniThreshold, 0.7f, 1f);
                if (group.TryGetValue("uprising_delay_years", out var uy))    u.UprisingDelayYears = ParseInt(uy.TextVal, u.UprisingDelayYears, 1, 10);
                if (group.TryGetValue("kill_rich_ratio", out var kr))         u.KillRichRatio = ParseFloat(kr.TextVal, u.KillRichRatio, 0.01f, 0.3f);
                if (group.TryGetValue("kill_rich_redist_ratio", out var krr)) u.KillRichRedistRatio = ParseFloat(krr.TextVal, u.KillRichRedistRatio, 0.1f, 1f);
                // 年度累进税
                if (group.TryGetValue("wealth_tax_enabled", out var wt))       u.WealthTaxEnabled = wt.BoolVal;
                if (group.TryGetValue("wealth_tax_ratio", out var wtr))        u.WealthTaxRatio = ParseFloat(wtr.TextVal, u.WealthTaxRatio, 0f, 0.5f);
                if (group.TryGetValue("wealth_tax_line", out var wtl))         u.WealthTaxLineMult = ParseFloat(wtl.TextVal, u.WealthTaxLineMult, 1f, 3f);
                // 地理贸易网络（城市为节点 / 王国为聚合层）
                // 人口约束（马尔萨斯）
                if (group.TryGetValue("population_enabled", out var pe))   u.PopulationEnabled = pe.BoolVal;
                if (group.TryGetValue("population_overcrowd", out var po)) u.OvercrowdRatio = ParseFloat(po.TextVal, u.OvercrowdRatio, 0.5f, 1.0f);
                // 王国时代事件（盛世/复兴/强盛期/经济崩溃）
                if (group.TryGetValue("era_enabled", out var ee))              u.EraEnabled = ee.BoolVal;
                if (group.TryGetValue("era_duration_years", out var ed))       u.EraDurationYears = ParseInt(ed.TextVal, u.EraDurationYears, 1, 50);
                if (group.TryGetValue("collapse_drop_ratio", out var cdr))     u.CollapseDropRatio = ParseFloat(cdr.TextVal, u.CollapseDropRatio, 0.05f, 0.8f);
                if (group.TryGetValue("collapse_duration_years", out var cdy)) u.CollapseDurationYears = ParseInt(cdy.TextVal, u.CollapseDurationYears, 1, 20);
                if (group.TryGetValue("flourish_military_ratio", out var fmr)) u.FlourishMilitaryRatio = ParseFloat(fmr.TextVal, u.FlourishMilitaryRatio, 0.05f, 0.9f);
                if (group.TryGetValue("flourish_periods", out var fp))        u.FlourishPeriods = ParseInt(fp.TextVal, u.FlourishPeriods, 1, 10);
                // 贸易军力（顺差/逆差 → 国民战斗加成）
                // 劳动分工
                if (group.TryGetValue("labor_enabled", out var le))       u.LaborEnabled = le.BoolVal;
                if (group.TryGetValue("labor_wage_base", out var lwb))    u.LaborWageBase = ParseFloat(lwb.TextVal, u.LaborWageBase, 0f, 5f);
                // 实时数据刷新
                if (group.TryGetValue("real_time_refresh", out var rtr))    u.RealTimeRefresh = rtr.BoolVal;
                if (group.TryGetValue("real_time_interval", out var rti))   u.RealTimeInterval = ParseFloat(rti.TextVal, u.RealTimeInterval, 1f, 60f);
                if (group.TryGetValue("real_time_refresh_threshold", out var rtt)) u.RealTimeRefreshThreshold = ParseInt(rtt.TextVal, u.RealTimeRefreshThreshold, 100, 100000);
                if (group.TryGetValue("real_time_refresh_budget", out var rtb))    u.RealTimeRefreshBudget = ParseInt(rtb.TextVal, u.RealTimeRefreshBudget, 100, 100000);
                // 货币供给与价格指数（CPI）
                if (group.TryGetValue("money_velocity", out var mv))         u.MoneyVelocity = ParseFloat(mv.TextVal, u.MoneyVelocity, 0.1f, 2f);
                if (group.TryGetValue("inflation_bubble_boost", out var ibb)) u.InflationBubbleBoost = ParseFloat(ibb.TextVal, u.InflationBubbleBoost, 0f, 0.5f);
                // 灾害经济冲击
                if (group.TryGetValue("disaster_enabled", out var den))        u.DisasterEnabled = den.BoolVal;
                if (group.TryGetValue("disaster_wealth_loss", out var dwl))     u.DisasterWealthLoss = ParseFloat(dwl.TextVal, u.DisasterWealthLoss, 0f, 0.8f);
                if (group.TryGetValue("disaster_mine_bonus", out var dmb))      u.DisasterMineBonus = ParseFloat(dmb.TextVal, u.DisasterMineBonus, 0f, 1f);
                // 银行信贷与危机传染
                if (group.TryGetValue("banking_enabled", out var ben))          u.BankingEnabled = ben.BoolVal;
                if (group.TryGetValue("credit_rate", out var cr))                 u.CreditRate = ParseFloat(cr.TextVal, u.CreditRate, 0.01f, 0.5f);
                if (group.TryGetValue("default_rate_depression", out var drd)) u.DefaultRateDepression = ParseFloat(drd.TextVal, u.DefaultRateDepression, 0.1f, 0.8f);
                if (group.TryGetValue("crisis_contagion_threshold", out var cct)) u.CrisisContagionThreshold = ParseFloat(cct.TextVal, u.CrisisContagionThreshold, 0.05f, 0.5f);
                // 年度操作上限（性能保护）
                if (group.TryGetValue("spending_cap_per_year", out var scp))          u.SpendingCapPerYear = ParseInt(scp.TextVal, u.SpendingCapPerYear, 1, 100000);
                if (group.TryGetValue("banking_default_cap_per_year", out var bdc))   u.BankingDefaultCapPerYear = ParseInt(bdc.TextVal, u.BankingDefaultCapPerYear, 1, 100000);
                if (group.TryGetValue("banking_contagion_cap_per_year", out var bcc)) u.BankingContagionCapPerYear = ParseInt(bcc.TextVal, u.BankingContagionCapPerYear, 1, 100000);
                if (group.TryGetValue("inheritance_scan_per_frame", out var ispf)) u.InheritanceScanPerFrame = ParseInt(ispf.TextVal, u.InheritanceScanPerFrame, 1, 100000);
                // 年度收尾分帧（计划任务 7）
                if (group.TryGetValue("frame_budget_ms", out var fbm)) u.FrameBudgetMs = ParseInt(fbm.TextVal, u.FrameBudgetMs, 1, 100);
                if (group.TryGetValue("cycle_window_ms", out var cwm)) u.CycleWindowMs = ParseInt(cwm.TextVal, u.CycleWindowMs, 100, 10000);
                // 年度收尾性能诊断（计划任务 1）
                if (group.TryGetValue("perf_diagnostics_enabled", out var pde)) u.PerfDiagnosticsEnabled = pde.BoolVal;
                if (group.TryGetValue("cycle_alloc_budget", out var cab)) u.CycleAllocBudget = ParseInt(cab.TextVal, u.CycleAllocBudget, 1, 1048576);
                // 自动内存清理（MemoryCleanupEngine）
                if (group.TryGetValue("memory_cleanup_enabled", out var mce)) u.MemoryCleanupEnabled = mce.BoolVal;
                if (group.TryGetValue("memory_cleanup_force_gc", out var mcfg)) u.MemoryCleanupForceGc = mcfg.BoolVal;
                if (group.TryGetValue("memory_cleanup_interval_seconds", out var mci)) u.MemoryCleanupIntervalSeconds = ParseInt(mci.TextVal, u.MemoryCleanupIntervalSeconds, 5, 300);
                if (group.TryGetValue("memory_cleanup_notify_enabled", out var mcn)) u.MemoryCleanupNotifyEnabled = mcn.BoolVal;
                // 中央银行家（NationEngine）
                if (group.TryGetValue("nation_play_enabled", out var npe)) u.NationPlayEnabled = npe.BoolVal;
                if (group.TryGetValue("treasury_income_ratio", out var tir)) u.TreasuryIncomeRatio = ParseInt(tir.TextVal, u.TreasuryIncomeRatio, 1, 20);
                if (group.TryGetValue("policy_slots", out var psl)) u.PolicySlots = ParseInt(psl.TextVal, u.PolicySlots, 1, 5);
                if (group.TryGetValue("nation_claim_hotkey", out var nch) && !string.IsNullOrWhiteSpace(nch.TextVal)) u.NationClaimHotkey = nch.TextVal.Trim().ToUpperInvariant();
                // UI 缩放（内阁字体/按钮）
                if (group.TryGetValue("ui_scale", out var us)) u.UiScale = ParseFloat(us.TextVal, u.UiScale, 0.8f, 1.6f);
                // 【W2.8】打开面板暂停游戏
                if (group.TryGetValue("pause_on_panel_open", out var ppo)) u.PauseOnPanelOpen = ppo.BoolVal;
                // 王国抉择事件（频率）
                if (group.TryGetValue("event_chance_player", out var ecp)) u.EventChancePlayer = ParseFloat(ecp.TextVal, u.EventChancePlayer, 0f, 1f);
                if (group.TryGetValue("event_chance_ai", out var eca)) u.EventChanceAi = ParseFloat(eca.TextVal, u.EventChanceAi, 0f, 1f);
                if (group.TryGetValue("event_cooldown_years", out var ecx)) u.EventCooldownYears = ParseInt(ecx.TextVal, u.EventCooldownYears, 1, 10);
                // 银行与商业
                if (group.TryGetValue("bank_enabled", out var bn)) u.BankEnabled = bn.BoolVal;
                if (group.TryGetValue("bank_money_supply_factor", out var bmf)) u.BankMoneySupplyFactor = ParseFloat(bmf.TextVal, u.BankMoneySupplyFactor, 0f, 0.5f);
                if (group.TryGetValue("bank_max_loans_per_city", out var bml)) u.BankMaxLoansPerCity = ParseInt(bml.TextVal, u.BankMaxLoansPerCity, 1, 100);
                if (group.TryGetValue("bank_deposit_ratio_default", out var bdr)) u.BankDepositRatioDefault = ParseInt(bdr.TextVal, u.BankDepositRatioDefault, 0, 30);
                // 统治者性格
                if (group.TryGetValue("ruler_personality_enabled", out var rpe)) u.RulerPersonalityEnabled = rpe.BoolVal;
                // 经济重构（R0）：总开关 + 5 个分层开关
                if (group.TryGetValue("econ_rework_enabled", out var ere)) u.EconReworkEnabled = ere.BoolVal;
                if (group.TryGetValue("treasury_enabled", out var tse)) u.TreasuryEnabled = tse.BoolVal;
                if (group.TryGetValue("market_enabled", out var mke)) u.MarketEnabled = mke.BoolVal;
                if (group.TryGetValue("specialty_enabled", out var spe)) u.SpecialtyEnabled = spe.BoolVal;
                if (group.TryGetValue("control_enabled", out var cte)) u.ControlEnabled = cte.BoolVal;
                if (group.TryGetValue("estates_enabled", out var ese)) u.EstatesEnabled = ese.BoolVal;
                // 经济重构（R1）：金库与流动的数值
                if (group.TryGetValue("leader_cut", out var lc)) u.LeaderCut = ParseFloat(lc.TextVal, u.LeaderCut, 0f, 1f);
                if (group.TryGetValue("privy_purse_rate", out var ppr)) u.PrivyPurseRate = ParseFloat(ppr.TextVal, u.PrivyPurseRate, 0f, 1f);
            if (group.TryGetValue("nation_debt_enabled", out var vR50)) u.NationDebtEnabled = vR50.BoolVal;
            if (group.TryGetValue("nation_debt_rate", out var vR51)) u.NationDebtRate = ParseFloat(vR51.TextVal, u.NationDebtRate, 0.0f, 0.5f);
            if (group.TryGetValue("nation_debt_issue_min", out var vR52)) u.NationDebtIssueMin = ParseInt(vR52.TextVal, u.NationDebtIssueMin, 0, 100000);
            if (group.TryGetValue("nation_debt_city_cap", out var vR53)) u.NationDebtCityCap = ParseFloat(vR53.TextVal, u.NationDebtCityCap, 0.0f, 1.0f);
            if (group.TryGetValue("nation_debt_default_years", out var vR54)) u.NationDebtDefaultYears = ParseInt(vR54.TextVal, u.NationDebtDefaultYears, 1, 20);
            if (group.TryGetValue("nation_debt_haircut", out var vR55)) u.NationDebtHaircut = ParseFloat(vR55.TextVal, u.NationDebtHaircut, 0.0f, 1.0f);
            if (group.TryGetValue("monopoly_enabled", out var vR56)) u.MonopolyEnabled = vR56.BoolVal;
            if (group.TryGetValue("monopoly_rate", out var vR57)) u.MonopolyRate = ParseFloat(vR57.TextVal, u.MonopolyRate, 0.0f, 0.5f);
            if (group.TryGetValue("monopoly_pressure", out var vR58)) u.MonopolyPressure = ParseFloat(vR58.TextVal, u.MonopolyPressure, 0.0f, 20.0f);
            if (group.TryGetValue("policy_enforcement_enabled", out var vR59)) u.PolicyEnforcementEnabled = vR59.BoolVal;
            if (group.TryGetValue("enforce_min", out var vR510)) u.EnforceMin = ParseFloat(vR510.TextVal, u.EnforceMin, 0.0f, 1.0f);
            if (group.TryGetValue("enforce_control_w", out var vR511)) u.EnforceControlW = ParseFloat(vR511.TextVal, u.EnforceControlW, 0.0f, 1.0f);
            if (group.TryGetValue("enforce_stability_w", out var vR512)) u.EnforceStabilityW = ParseFloat(vR512.TextVal, u.EnforceStabilityW, 0.0f, 1.0f);
            if (group.TryGetValue("royal_venture_enabled", out var vR513)) u.RoyalVentureEnabled = vR513.BoolVal;
            if (group.TryGetValue("royal_venture_share", out var vR514)) u.RoyalVentureShare = ParseFloat(vR514.TextVal, u.RoyalVentureShare, 0.0f, 0.5f);
            if (group.TryGetValue("royal_venture_pressure", out var vR515)) u.RoyalVenturePressure = ParseFloat(vR515.TextVal, u.RoyalVenturePressure, 0.0f, 20.0f);
            if (group.TryGetValue("pressure_decay", out var vR516)) u.PressureDecay = ParseFloat(vR516.TextVal, u.PressureDecay, 0.0f, 50.0f);
            if (group.TryGetValue("pressure_full", out var vR517)) u.PressureFull = ParseFloat(vR517.TextVal, u.PressureFull, 1.0f, 1000.0f);
                if (group.TryGetValue("inherit_family_rate", out var ifr)) u.InheritFamilyRate = ParseFloat(ifr.TextVal, u.InheritFamilyRate, 0f, 1f);
                if (group.TryGetValue("salary_village", out var sv)) u.SalaryVillage = ParseInt(sv.TextVal, u.SalaryVillage, 0, 100000);
                if (group.TryGetValue("salary_town", out var st)) u.SalaryTown = ParseInt(st.TextVal, u.SalaryTown, 0, 100000);
                if (group.TryGetValue("salary_city", out var sc)) u.SalaryCity = ParseInt(sc.TextVal, u.SalaryCity, 0, 100000);
                if (group.TryGetValue("market_leak_rate", out var mlr)) u.MarketLeakRate = ParseFloat(mlr.TextVal, u.MarketLeakRate, 0f, 1f);
                // 经济重构（R2）：阶层与控制力的数值
                if (group.TryGetValue("estate_burgher_percentile", out var ebp)) u.EstateBurgherPercentile = ParseFloat(ebp.TextVal, u.EstateBurgherPercentile, 0f, 1f);
                if (group.TryGetValue("estate_capacity_noble", out var ecn)) u.EstateCapacityNoble = ParseInt(ecn.TextVal, u.EstateCapacityNoble, 0, 100000);
                if (group.TryGetValue("estate_capacity_soldier", out var ecs)) u.EstateCapacitySoldier = ParseInt(ecs.TextVal, u.EstateCapacitySoldier, 0, 100000);
                if (group.TryGetValue("estate_capacity_burgher", out var ecb)) u.EstateCapacityBurgher = ParseInt(ecb.TextVal, u.EstateCapacityBurgher, 0, 100000);
                if (group.TryGetValue("estate_capacity_commoner", out var ecc)) u.EstateCapacityCommoner = ParseInt(ecc.TextVal, u.EstateCapacityCommoner, 0, 100000);
                if (group.TryGetValue("estate_rate_noble", out var ern)) u.EstateRateNoble = ParseFloat(ern.TextVal, u.EstateRateNoble, 0f, 1f);
                if (group.TryGetValue("estate_rate_soldier", out var ers)) u.EstateRateSoldier = ParseFloat(ers.TextVal, u.EstateRateSoldier, 0f, 1f);
                if (group.TryGetValue("estate_rate_burgher", out var erb)) u.EstateRateBurgher = ParseFloat(erb.TextVal, u.EstateRateBurgher, 0f, 1f);
                if (group.TryGetValue("estate_rate_commoner", out var erc)) u.EstateRateCommoner = ParseFloat(erc.TextVal, u.EstateRateCommoner, 0f, 1f);
                if (group.TryGetValue("estate_tolerance_noble", out var etn)) u.EstateToleranceNoble = ParseFloat(etn.TextVal, u.EstateToleranceNoble, 0f, 1f);
                if (group.TryGetValue("estate_tolerance_soldier", out var ets)) u.EstateToleranceSoldier = ParseFloat(ets.TextVal, u.EstateToleranceSoldier, 0f, 1f);
                if (group.TryGetValue("estate_tolerance_burgher", out var etb)) u.EstateToleranceBurgher = ParseFloat(etb.TextVal, u.EstateToleranceBurgher, 0f, 1f);
                if (group.TryGetValue("estate_tolerance_commoner", out var etc)) u.EstateToleranceCommoner = ParseFloat(etc.TextVal, u.EstateToleranceCommoner, 0f, 1f);
                if (group.TryGetValue("control_decay_per_tile", out var cdpt)) u.ControlDecayPerTile = ParseFloat(cdpt.TextVal, u.ControlDecayPerTile, 0f, 10f);
                if (group.TryGetValue("control_base", out var cb)) u.ControlBase = ParseFloat(cb.TextVal, u.ControlBase, 0f, 1f);
                if (group.TryGetValue("control_unrest_factor", out var cuf)) u.ControlUnrestFactor = ParseFloat(cuf.TextVal, u.ControlUnrestFactor, 0f, 1f);
                if (group.TryGetValue("control_unrest_threshold", out var cut)) u.ControlUnrestThreshold = ParseFloat(cut.TextVal, u.ControlUnrestThreshold, 0f, 1f);
            if (group.TryGetValue("market_elasticity", out var marketElasticity)) u.MarketElasticity = ParseFloat(marketElasticity.TextVal, u.MarketElasticity, 0f, 3f);
            if (group.TryGetValue("market_price_min", out var marketPriceMin)) u.MarketPriceMin = ParseFloat(marketPriceMin.TextVal, u.MarketPriceMin, 0.05f, 1f);
            if (group.TryGetValue("market_price_max", out var marketPriceMax)) u.MarketPriceMax = ParseFloat(marketPriceMax.TextVal, u.MarketPriceMax, 1f, 10f);
            if (group.TryGetValue("market_smooth_old", out var marketSmoothOld)) u.MarketSmoothOld = ParseFloat(marketSmoothOld.TextVal, u.MarketSmoothOld, 0f, 0.95f);
            if (group.TryGetValue("market_food_base_cost", out var marketFoodBaseCost)) u.MarketFoodBaseCost = ParseFloat(marketFoodBaseCost.TextVal, u.MarketFoodBaseCost, 0.5f, 50f);
            if (group.TryGetValue("market_demand_food_base", out var marketDemandFoodBase)) u.MarketDemandFoodBase = ParseFloat(marketDemandFoodBase.TextVal, u.MarketDemandFoodBase, 0f, 3f);
            if (group.TryGetValue("market_demand_noble", out var marketDemandNoble)) u.MarketDemandNoble = ParseFloat(marketDemandNoble.TextVal, u.MarketDemandNoble, 0f, 3f);
            if (group.TryGetValue("market_demand_burgher", out var marketDemandBurgher)) u.MarketDemandBurgher = ParseFloat(marketDemandBurgher.TextVal, u.MarketDemandBurgher, 0f, 3f);
            if (group.TryGetValue("market_demand_commoner", out var marketDemandCommoner)) u.MarketDemandCommoner = ParseFloat(marketDemandCommoner.TextVal, u.MarketDemandCommoner, 0f, 3f);
            if (group.TryGetValue("market_demand_soldier", out var marketDemandSoldier)) u.MarketDemandSoldier = ParseFloat(marketDemandSoldier.TextVal, u.MarketDemandSoldier, 0f, 3f);
            if (group.TryGetValue("market_takeover", out var marketTakeover)) u.MarketTakeover = marketTakeover.BoolVal;
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning($"[ClassicalEconomics] 从 ModConfig 同步配置失败: {e.Message}");
            }
        }

        // ===== 解析辅助（TEXT 输入框存字符串，解析失败保留原值）=====

        private static float ParseFloat(string text, float fallback, float min, float max)
        {
            float v;
            // M6：float.TryParse 对 "NaN"/"Infinity" 会成功，且 Mathf.Clamp(NaN,...) 原样返回 NaN，
            // 会污染所有下游数值计算；此处显式拒绝 NaN/Infinity，回退 fallback。
            if (float.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v)
                && !float.IsNaN(v) && !float.IsInfinity(v))
                return UnityEngine.Mathf.Clamp(v, min, max);
            return fallback;
        }

        private static int ParseInt(string text, int fallback, int min, int max)
        {
            int v;
            if (int.TryParse(text, out v))
                return UnityEngine.Mathf.Clamp(v, min, max);
            return fallback;
        }

        // ===== NML 设置回调（TEXT 输入框的回调参数为 string，需解析后写入）=====

        /// <summary>游戏本体语言变化后（模组界面永远跟随游戏语言）：刷新设置窗口标签 +
        /// 悬浮窗/内阁标题与静态文本 + 重新注入按钮 tooltip（4 语言）。</summary>
        public static void OnGameLanguageChanged()
        {
            try { RegisterConfigLocale(); } catch (System.Exception) { }
            try { EconomyHUD.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { EventWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { RichListWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { CabinetWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { CitySidePanel.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { KingdomSidePanel.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { EconomyUI.ReapplyTooltips(); } catch (System.Exception) { }
        }

        public static void OnEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.Enabled = pValue;
        }

        public static void OnSpecialtyOutputBaseChanged(string pValue)
        {
            UnrestConfig.Instance.SpecialtyOutputBase = ParseInt(pValue, UnrestConfig.Instance.SpecialtyOutputBase, 1, 200);
        }

        public static void OnSpecialtyScarcityFactorChanged(string pValue)
        {
            UnrestConfig.Instance.SpecialtyScarcityFactor = ParseFloat(pValue, UnrestConfig.Instance.SpecialtyScarcityFactor, 0f, 5f);
        }

        public static void OnSpecialtyPriceMaxChanged(string pValue)
        {
            UnrestConfig.Instance.SpecialtyPriceMax = ParseFloat(pValue, UnrestConfig.Instance.SpecialtyPriceMax, 1f, 10f);
        }

        public static void OnNationalTradeMaxPerCityChanged(string pValue)
        {
            UnrestConfig.Instance.NationalTradeMaxPerCity = ParseInt(pValue, UnrestConfig.Instance.NationalTradeMaxPerCity, 1, 20);
        }

        /// <summary>SWITCH 型配置：回调必须收 bool（performance_audit 契约）。</summary>
        public static void OnChartShowGlobalWealthChanged(bool pValue)
        {
            UnrestConfig.Instance.ChartShowGlobalWealth = pValue;
            try { EconomyHUD.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
        }

        public static void OnPerfPresetChanged(string pValue)
        {
            var u = UnrestConfig.Instance;
            u.PerfPreset = ParseInt(pValue, u.PerfPreset, 0, 2);
            ApplyPerfPreset(u, u.PerfPreset);
        }

        /// <summary>【易用性】按档位一次性写好性能相关键；0 = 自定义，不覆盖任何键。</summary>
        /// <summary>原始增量 GC 分片（纳秒）。首次调用时记录，用于档位回退时恢复。</summary>

        public static void ApplyPerfPreset(UnrestConfig u, int level)
        {
        if (u == null || level <= 0) return;      // 0 = 自定义：其余键一个字都不改
            if (level >= 2)                            // 2 = 省性能
            {
                u.SpendingCapPerYear = 600;
                u.EstatesRecomputeYears = 3;
                u.MarketRecomputeYears = 3;
                u.InheritanceScanPerFrame = 800;
                u.FrameBudgetMs = 2;
                u.MemoryCleanupIntervalSeconds = 60;
                return;
            }
            // 1 = 平衡（= 发行默认）
            u.SpendingCapPerYear = 2000;
            u.EstatesRecomputeYears = 2;
            u.MarketRecomputeYears = 2;
            u.InheritanceScanPerFrame = 2000;
            u.FrameBudgetMs = 4;
            u.MemoryCleanupIntervalSeconds = 30;
        }
        public static void OnEstatesRecomputeChanged(string pValue)
        {
            UnrestConfig.Instance.EstatesRecomputeYears = ParseInt(pValue, UnrestConfig.Instance.EstatesRecomputeYears, 1, 10);
        }

        public static void OnMarketRecomputeChanged(string pValue)
        {
            UnrestConfig.Instance.MarketRecomputeYears = ParseInt(pValue, UnrestConfig.Instance.MarketRecomputeYears, 1, 10);
        }

        public static void OnLogChanged(bool pValue)
        {
            UnrestConfig.Instance.LogToWorldLog = pValue;
        }

        public static void OnGiniChanged(string pValue)
        {
            UnrestConfig.Instance.GiniThreshold = ParseFloat(pValue, UnrestConfig.Instance.GiniThreshold, 0.1f, 1.0f);
        }

        public static void OnGraceChanged(string pValue)
        {
            UnrestConfig.Instance.MinUnrestStartYear = ParseInt(pValue, UnrestConfig.Instance.MinUnrestStartYear, 0, 50);
        }

        public static void OnMaxAffectedChanged(string pValue)
        {
            UnrestConfig.Instance.MaxAffectedPerKingdom = ParseInt(pValue, UnrestConfig.Instance.MaxAffectedPerKingdom, 1, 5);
        }

        public static void OnPolicyEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.PolicyEnabled = pValue;
        }

        // ===== 【W1】政权更替 / 基尼崩溃 开关回调 =====

        public static void OnRegimeChangeChanged(bool pValue)
        {
            UnrestConfig.Instance.RegimeChangeEnabled = pValue;
        }

        public static void OnGiniCollapseChanged(bool pValue)
        {
            UnrestConfig.Instance.GiniCollapseEnabled = pValue;
        }

        public static void OnPolicyGiniThresholdChanged(string pValue)
        {
            UnrestConfig.Instance.PolicyGiniThreshold = ParseFloat(pValue, UnrestConfig.Instance.PolicyGiniThreshold, 0.5f, 0.95f);
        }

        public static void OnPolicyAttemptChanged(string pValue)
        {
            UnrestConfig.Instance.PolicyAttemptChance = ParseFloat(pValue, UnrestConfig.Instance.PolicyAttemptChance, 0f, 1f);
        }

        public static void OnPolicyCooldownChanged(string pValue)
        {
            UnrestConfig.Instance.PolicyCooldownYears = ParseInt(pValue, UnrestConfig.Instance.PolicyCooldownYears, 0, 50);
        }

        // ===== 经济周期调制器（Phase 4）回调 =====

        public static void OnCycleEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.CycleEnabled = pValue;
        }

        public static void OnGiniHighChanged(string pValue)
        {
            var u = UnrestConfig.Instance;
            float v = ParseFloat(pValue, u.CycleGiniHigh, 0.3f, 0.9f);
            if (v <= u.CycleGiniLow) v = u.CycleGiniLow + 0.05f; // 不变量：high > low
            u.CycleGiniHigh = v;
        }

        public static void OnGiniLowChanged(string pValue)
        {
            var u = UnrestConfig.Instance;
            float v = ParseFloat(pValue, u.CycleGiniLow, 0.2f, 0.7f);
            if (v >= u.CycleGiniHigh) v = u.CycleGiniHigh - 0.05f; // 不变量：low < high
            u.CycleGiniLow = v;
        }

        public static void OnGiniPeriodsChanged(string pValue)
        {
            UnrestConfig.Instance.CycleGiniPeriods = ParseInt(pValue, UnrestConfig.Instance.CycleGiniPeriods, 1, 5);
        }

        public static void OnBoomStimulusChanged(string pValue)
        {
            UnrestConfig.Instance.BoomStimulusRatio = ParseFloat(pValue, UnrestConfig.Instance.BoomStimulusRatio, 0f, 0.1f);
        }

        public static void OnBubbleFactorChanged(string pValue)
        {
            UnrestConfig.Instance.BoomBubbleFactor = ParseFloat(pValue, UnrestConfig.Instance.BoomBubbleFactor, 0.05f, 0.5f);
        }

        public static void OnBubbleThresholdChanged(string pValue)
        {
            UnrestConfig.Instance.BubbleThreshold = ParseFloat(pValue, UnrestConfig.Instance.BubbleThreshold, 1000f, 50000f);
        }

        public static void OnBoomMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.BoomMaxDuration = ParseInt(pValue, UnrestConfig.Instance.BoomMaxDuration, 2, 20);
        }

        public static void OnRecessionMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.RecessionMaxDuration = ParseInt(pValue, UnrestConfig.Instance.RecessionMaxDuration, 1, 20);
        }

        public static void OnDepressionMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.DepressionMaxDuration = ParseInt(pValue, UnrestConfig.Instance.DepressionMaxDuration, 1, 20);
        }

        public static void OnRecoveryMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.RecoveryMaxDuration = ParseInt(pValue, UnrestConfig.Instance.RecoveryMaxDuration, 1, 20);
        }

        public static void OnSurvivalLineChanged(string pValue)
        {
            UnrestConfig.Instance.SurvivalLine = ParseFloat(pValue, UnrestConfig.Instance.SurvivalLine, 0.5f, 10f);
        }

        // ===== 社会危机引擎（Phase 5）回调 =====

        public static void OnWarPlunderRatioChanged(string pValue)
        {
            UnrestConfig.Instance.WarPlunderRatio = ParseFloat(pValue, UnrestConfig.Instance.WarPlunderRatio, 0f, 0.5f);
        }

        public static void OnWarWasteRatioChanged(string pValue)
        {
            UnrestConfig.Instance.WarWasteRatio = ParseFloat(pValue, UnrestConfig.Instance.WarWasteRatio, 0f, 1f);
        }

        public static void OnRevolutionDelayChanged(string pValue)
        {
            UnrestConfig.Instance.RevolutionDelayYears = ParseInt(pValue, UnrestConfig.Instance.RevolutionDelayYears, 1, 10);
        }

        public static void OnRevolutionKillRatioChanged(string pValue)
        {
            UnrestConfig.Instance.RevolutionKillRatio = ParseFloat(pValue, UnrestConfig.Instance.RevolutionKillRatio, 0.1f, 0.8f);
        }

        public static void OnUprisingGiniThresholdChanged(string pValue)
        {
            UnrestConfig.Instance.UprisingGiniThreshold = ParseFloat(pValue, UnrestConfig.Instance.UprisingGiniThreshold, 0.7f, 1f);
        }

        public static void OnUprisingDelayYearsChanged(string pValue)
        {
            UnrestConfig.Instance.UprisingDelayYears = ParseInt(pValue, UnrestConfig.Instance.UprisingDelayYears, 1, 10);
        }

        public static void OnKillRichRatioChanged(string pValue)
        {
            UnrestConfig.Instance.KillRichRatio = ParseFloat(pValue, UnrestConfig.Instance.KillRichRatio, 0.01f, 0.3f);
        }

        public static void OnKillRichRedistRatioChanged(string pValue)
        {
            UnrestConfig.Instance.KillRichRedistRatio = ParseFloat(pValue, UnrestConfig.Instance.KillRichRedistRatio, 0.1f, 1f);
        }

        // ===== 年度累进税回调 =====

        public static void OnWealthTaxEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.WealthTaxEnabled = pValue;
        }

        public static void OnWealthTaxRatioChanged(string pValue)
        {
            UnrestConfig.Instance.WealthTaxRatio = ParseFloat(pValue, UnrestConfig.Instance.WealthTaxRatio, 0f, 0.5f);
        }

        public static void OnWealthTaxLineChanged(string pValue)
        {
            UnrestConfig.Instance.WealthTaxLineMult = ParseFloat(pValue, UnrestConfig.Instance.WealthTaxLineMult, 1f, 3f);
        }

        // ===== 地理贸易网络回调 =====











        // ===== 人口约束（马尔萨斯）回调 =====

        public static void OnPopulationEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.PopulationEnabled = pValue;
        }

        public static void OnOvercrowdChanged(string pValue)
        {
            UnrestConfig.Instance.OvercrowdRatio = ParseFloat(pValue, UnrestConfig.Instance.OvercrowdRatio, 0.5f, 1.0f);
        }

        // ===== 王国时代事件（EraEngine）回调 =====

        public static void OnEraEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.EraEnabled = pValue;
        }

        public static void OnEraDurationYearsChanged(string pValue)
        {
            UnrestConfig.Instance.EraDurationYears = ParseInt(pValue, UnrestConfig.Instance.EraDurationYears, 1, 50);
        }

        public static void OnCollapseDropRatioChanged(string pValue)
        {
            UnrestConfig.Instance.CollapseDropRatio = ParseFloat(pValue, UnrestConfig.Instance.CollapseDropRatio, 0.05f, 0.8f);
        }

        public static void OnCollapseDurationYearsChanged(string pValue)
        {
            UnrestConfig.Instance.CollapseDurationYears = ParseInt(pValue, UnrestConfig.Instance.CollapseDurationYears, 1, 20);
        }

        public static void OnFlourishMilitaryRatioChanged(string pValue)
        {
            UnrestConfig.Instance.FlourishMilitaryRatio = ParseFloat(pValue, UnrestConfig.Instance.FlourishMilitaryRatio, 0.05f, 0.9f);
        }

        public static void OnFlourishPeriodsChanged(string pValue)
        {
            UnrestConfig.Instance.FlourishPeriods = ParseInt(pValue, UnrestConfig.Instance.FlourishPeriods, 1, 10);
        }

        // ===== 贸易军力回调 =====




        // ===== 劳动分工回调 =====

        public static void OnLaborEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.LaborEnabled = pValue;
        }

        public static void OnWageBaseChanged(string pValue)
        {
            UnrestConfig.Instance.LaborWageBase = ParseFloat(pValue, UnrestConfig.Instance.LaborWageBase, 0f, 5f);
        }

        // ===== 实时数据刷新回调 =====

        public static void OnRealTimeRefreshChanged(bool pValue)
        {
            UnrestConfig.Instance.RealTimeRefresh = pValue;
        }

        public static void OnRealTimeIntervalChanged(string pValue)
        {
            UnrestConfig.Instance.RealTimeInterval = ParseFloat(pValue, UnrestConfig.Instance.RealTimeInterval, 1f, 60f);
        }

        public static void OnRealTimeThresholdChanged(string pValue)
        {
            UnrestConfig.Instance.RealTimeRefreshThreshold = ParseInt(pValue, UnrestConfig.Instance.RealTimeRefreshThreshold, 100, 100000);
        }

        public static void OnRealTimeBudgetChanged(string pValue)
        {
            UnrestConfig.Instance.RealTimeRefreshBudget = ParseInt(pValue, UnrestConfig.Instance.RealTimeRefreshBudget, 100, 100000);
        }

        // ===== 货币供给与价格指数（CPI）回调 =====

        public static void OnMoneyVelocityChanged(string pValue)
        {
            UnrestConfig.Instance.MoneyVelocity = ParseFloat(pValue, UnrestConfig.Instance.MoneyVelocity, 0.1f, 2f);
        }

        public static void OnInflationBubbleBoostChanged(string pValue)
        {
            UnrestConfig.Instance.InflationBubbleBoost = ParseFloat(pValue, UnrestConfig.Instance.InflationBubbleBoost, 0f, 0.5f);
        }

        // ===== 灾害经济冲击（DisasterEngine）回调 =====

        public static void OnDisasterEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.DisasterEnabled = pValue;
        }

        public static void OnDisasterWealthLossChanged(string pValue)
        {
            UnrestConfig.Instance.DisasterWealthLoss = ParseFloat(pValue, UnrestConfig.Instance.DisasterWealthLoss, 0f, 0.8f);
        }

        public static void OnDisasterMineBonusChanged(string pValue)
        {
            UnrestConfig.Instance.DisasterMineBonus = ParseFloat(pValue, UnrestConfig.Instance.DisasterMineBonus, 0f, 1f);
        }

        // ===== 银行信贷与危机传染（BankingEngine）回调 =====

        public static void OnBankingEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.BankingEnabled = pValue;
        }

        public static void OnCreditRateChanged(string pValue)
        {
            UnrestConfig.Instance.CreditRate = ParseFloat(pValue, UnrestConfig.Instance.CreditRate, 0.01f, 0.5f);
        }

        public static void OnDefaultRateDepressionChanged(string pValue)
        {
            UnrestConfig.Instance.DefaultRateDepression = ParseFloat(pValue, UnrestConfig.Instance.DefaultRateDepression, 0.1f, 0.8f);
        }

        public static void OnCrisisContagionThresholdChanged(string pValue)
        {
            UnrestConfig.Instance.CrisisContagionThreshold = ParseFloat(pValue, UnrestConfig.Instance.CrisisContagionThreshold, 0.05f, 0.5f);
        }

        // ===== 年度操作上限（性能保护）回调 =====

        public static void OnSpendingCapPerYearChanged(string pValue)
        {
            UnrestConfig.Instance.SpendingCapPerYear = ParseInt(pValue, UnrestConfig.Instance.SpendingCapPerYear, 1, 100000);
        }

        public static void OnBankingDefaultCapPerYearChanged(string pValue)
        {
            UnrestConfig.Instance.BankingDefaultCapPerYear = ParseInt(pValue, UnrestConfig.Instance.BankingDefaultCapPerYear, 1, 100000);
        }

        public static void OnBankingContagionCapPerYearChanged(string pValue)
        {
            UnrestConfig.Instance.BankingContagionCapPerYear = ParseInt(pValue, UnrestConfig.Instance.BankingContagionCapPerYear, 1, 100000);
        }

        public static void OnInheritanceScanPerFrameChanged(string pValue)
        {
            UnrestConfig.Instance.InheritanceScanPerFrame = ParseInt(pValue, UnrestConfig.Instance.InheritanceScanPerFrame, 1, 100000);
        }

        // ===== 年度收尾分帧（计划任务 7）回调 =====

        public static void OnFrameBudgetChanged(string pValue)
        {
            UnrestConfig.Instance.FrameBudgetMs = ParseInt(pValue, UnrestConfig.Instance.FrameBudgetMs, 1, 100);
        }

        public static void OnCycleWindowChanged(string pValue)
        {
            UnrestConfig.Instance.CycleWindowMs = ParseInt(pValue, UnrestConfig.Instance.CycleWindowMs, 100, 10000);
        }

        // ===== 年度收尾性能诊断（计划任务 1）回调 =====

        public static void OnPerfDiagnosticsEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.PerfDiagnosticsEnabled = pValue;
        }

        public static void OnCycleAllocBudgetChanged(string pValue)
        {
            UnrestConfig.Instance.CycleAllocBudget = ParseInt(pValue, UnrestConfig.Instance.CycleAllocBudget, 1, 1048576);
        }

        // ===== 自动内存清理（MemoryCleanupEngine）回调 =====

        public static void OnMemoryCleanupEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.MemoryCleanupEnabled = pValue;
        }

        public static void OnMemoryCleanupForceGcChanged(bool pValue)
        {
            UnrestConfig.Instance.MemoryCleanupForceGc = pValue;
        }

        public static void OnMemoryCleanupIntervalChanged(string pValue)
        {
            UnrestConfig.Instance.MemoryCleanupIntervalSeconds = ParseInt(pValue, UnrestConfig.Instance.MemoryCleanupIntervalSeconds, 5, 300);
        }

        public static void OnMemoryCleanupNotifyEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.MemoryCleanupNotifyEnabled = pValue;
        }

        // ===== 中央银行家（NationEngine）回调 =====

        public static void OnNationPlayEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.NationPlayEnabled = pValue;
        }

        public static void OnTreasuryIncomeRatioChanged(string pValue)
        {
            UnrestConfig.Instance.TreasuryIncomeRatio = ParseInt(pValue, UnrestConfig.Instance.TreasuryIncomeRatio, 1, 20);
        }

        public static void OnPolicySlotsChanged(string pValue)
        {
            UnrestConfig.Instance.PolicySlots = ParseInt(pValue, UnrestConfig.Instance.PolicySlots, 1, 5);
        }


        public static void OnNationClaimHotkeyChanged(string pValue)
        {
            var v = (pValue ?? "").Trim();
            UnrestConfig.Instance.NationClaimHotkey = string.IsNullOrEmpty(v) ? "" : v.ToUpperInvariant();
        }

        public static void OnEventChancePlayerChanged(string pValue)
        {
            UnrestConfig.Instance.EventChancePlayer = ParseFloat(pValue, UnrestConfig.Instance.EventChancePlayer, 0f, 1f);
        }

        public static void OnEventChanceAiChanged(string pValue)
        {
            UnrestConfig.Instance.EventChanceAi = ParseFloat(pValue, UnrestConfig.Instance.EventChanceAi, 0f, 1f);
        }

        public static void OnEventCooldownYearsChanged(string pValue)
        {
            UnrestConfig.Instance.EventCooldownYears = ParseInt(pValue, UnrestConfig.Instance.EventCooldownYears, 1, 10);
        }

        public static void OnBankEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.BankEnabled = pValue;
        }

        public static void OnBankMoneySupplyFactorChanged(string pValue)
        {
            UnrestConfig.Instance.BankMoneySupplyFactor = ParseFloat(pValue, UnrestConfig.Instance.BankMoneySupplyFactor, 0f, 0.5f);
        }

        public static void OnBankMaxLoansPerCityChanged(string pValue)
        {
            UnrestConfig.Instance.BankMaxLoansPerCity = ParseInt(pValue, UnrestConfig.Instance.BankMaxLoansPerCity, 1, 100);
        }

        public static void OnBankDepositRatioDefaultChanged(string pValue)
        {
            UnrestConfig.Instance.BankDepositRatioDefault = ParseInt(pValue, UnrestConfig.Instance.BankDepositRatioDefault, 0, 30);
        }

        public static void OnRulerPersonalityEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.RulerPersonalityEnabled = pValue;
        }

        // ===== 经济重构（R0）：总开关 + 5 个分层开关回调 =====

        public static void OnEconReworkEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.EconReworkEnabled = pValue;
        }

        public static void OnTreasuryEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.TreasuryEnabled = pValue;
        }

        public static void OnMarketEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.MarketEnabled = pValue;
        }

        public static void OnSpecialtyEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.SpecialtyEnabled = pValue;
        }

        public static void OnControlEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.ControlEnabled = pValue;
        }

        public static void OnEstatesEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.EstatesEnabled = pValue;
        }

        // ===== 经济重构（R1）：金库与流动的数值回调 =====

        public static void OnLeaderCutChanged(string pValue)
        {
            UnrestConfig.Instance.LeaderCut = ParseFloat(pValue, UnrestConfig.Instance.LeaderCut, 0f, 1f);
        }

        public static void OnPrivyPurseRateChanged(string pValue)
        {
            UnrestConfig.Instance.PrivyPurseRate = ParseFloat(pValue, UnrestConfig.Instance.PrivyPurseRate, 0f, 1f);
        }

        public static void OnInheritFamilyRateChanged(string pValue)
        {
            UnrestConfig.Instance.InheritFamilyRate = ParseFloat(pValue, UnrestConfig.Instance.InheritFamilyRate, 0f, 1f);
        }

        public static void OnSalaryVillageChanged(string pValue)
        {
            UnrestConfig.Instance.SalaryVillage = ParseInt(pValue, UnrestConfig.Instance.SalaryVillage, 0, 100000);
        }

        public static void OnSalaryTownChanged(string pValue)
        {
            UnrestConfig.Instance.SalaryTown = ParseInt(pValue, UnrestConfig.Instance.SalaryTown, 0, 100000);
        }

        public static void OnSalaryCityChanged(string pValue)
        {
            UnrestConfig.Instance.SalaryCity = ParseInt(pValue, UnrestConfig.Instance.SalaryCity, 0, 100000);
        }

        public static void OnMarketLeakRateChanged(string pValue)
        {
            UnrestConfig.Instance.MarketLeakRate = ParseFloat(pValue, UnrestConfig.Instance.MarketLeakRate, 0f, 1f);
        }

        public static void OnEstateBurgherPercentileChanged(string pValue)
        {
            UnrestConfig.Instance.EstateBurgherPercentile = ParseFloat(pValue, UnrestConfig.Instance.EstateBurgherPercentile, 0f, 1f);
        }

        public static void OnEstateCapacityNobleChanged(string pValue)
        {
            UnrestConfig.Instance.EstateCapacityNoble = ParseInt(pValue, UnrestConfig.Instance.EstateCapacityNoble, 0, 100000);
        }

        public static void OnEstateCapacitySoldierChanged(string pValue)
        {
            UnrestConfig.Instance.EstateCapacitySoldier = ParseInt(pValue, UnrestConfig.Instance.EstateCapacitySoldier, 0, 100000);
        }

        public static void OnEstateCapacityBurgherChanged(string pValue)
        {
            UnrestConfig.Instance.EstateCapacityBurgher = ParseInt(pValue, UnrestConfig.Instance.EstateCapacityBurgher, 0, 100000);
        }

        public static void OnEstateCapacityCommonerChanged(string pValue)
        {
            UnrestConfig.Instance.EstateCapacityCommoner = ParseInt(pValue, UnrestConfig.Instance.EstateCapacityCommoner, 0, 100000);
        }

        public static void OnEstateRateNobleChanged(string pValue)
        {
            UnrestConfig.Instance.EstateRateNoble = ParseFloat(pValue, UnrestConfig.Instance.EstateRateNoble, 0f, 1f);
        }

        public static void OnEstateRateSoldierChanged(string pValue)
        {
            UnrestConfig.Instance.EstateRateSoldier = ParseFloat(pValue, UnrestConfig.Instance.EstateRateSoldier, 0f, 1f);
        }

        public static void OnEstateRateBurgherChanged(string pValue)
        {
            UnrestConfig.Instance.EstateRateBurgher = ParseFloat(pValue, UnrestConfig.Instance.EstateRateBurgher, 0f, 1f);
        }

        public static void OnEstateRateCommonerChanged(string pValue)
        {
            UnrestConfig.Instance.EstateRateCommoner = ParseFloat(pValue, UnrestConfig.Instance.EstateRateCommoner, 0f, 1f);
        }

        public static void OnEstateToleranceNobleChanged(string pValue)
        {
            UnrestConfig.Instance.EstateToleranceNoble = ParseFloat(pValue, UnrestConfig.Instance.EstateToleranceNoble, 0f, 1f);
        }

        public static void OnEstateToleranceSoldierChanged(string pValue)
        {
            UnrestConfig.Instance.EstateToleranceSoldier = ParseFloat(pValue, UnrestConfig.Instance.EstateToleranceSoldier, 0f, 1f);
        }

        public static void OnEstateToleranceBurgherChanged(string pValue)
        {
            UnrestConfig.Instance.EstateToleranceBurgher = ParseFloat(pValue, UnrestConfig.Instance.EstateToleranceBurgher, 0f, 1f);
        }

        public static void OnEstateToleranceCommonerChanged(string pValue)
        {
            UnrestConfig.Instance.EstateToleranceCommoner = ParseFloat(pValue, UnrestConfig.Instance.EstateToleranceCommoner, 0f, 1f);
        }

        public static void OnControlDecayPerTileChanged(string pValue)
        {
            UnrestConfig.Instance.ControlDecayPerTile = ParseFloat(pValue, UnrestConfig.Instance.ControlDecayPerTile, 0f, 10f);
        }

        public static void OnControlBaseChanged(string pValue)
        {
            UnrestConfig.Instance.ControlBase = ParseFloat(pValue, UnrestConfig.Instance.ControlBase, 0f, 1f);
        }

        public static void OnControlUnrestFactorChanged(string pValue)
        {
            UnrestConfig.Instance.ControlUnrestFactor = ParseFloat(pValue, UnrestConfig.Instance.ControlUnrestFactor, 0f, 1f);
        }

        public static void OnControlUnrestThresholdChanged(string pValue)
        {
            UnrestConfig.Instance.ControlUnrestThreshold = ParseFloat(pValue, UnrestConfig.Instance.ControlUnrestThreshold, 0f, 1f);
        }

        /// <summary>UI 缩放：改后即时重建可见的内阁面板与原版窗口法典摘要卡。</summary>
        public static void OnUiScaleChanged(string pValue)
        {
            UnrestConfig.Instance.UiScale = ParseFloat(pValue, UnrestConfig.Instance.UiScale, 0.8f, 1.6f);
            try
            {
                var cab = CabinetWindow.Instance;
                if (cab != null && cab.IsVisible) cab.RebuildPanelFromScale();
            }
            catch (System.Exception) { }
            try { EconomyMod.Core.KingdomWindowIntegration.RefreshSummaryScale(); }
            catch (System.Exception) { }
        }

        /// <summary>【W2.8】打开面板暂停游戏：改设置即时生效 ——
        /// 打开开关时若已有面板可见，立即接管暂停；关闭开关时若暂停由我们持有，立即恢复。</summary>
                /// <summary>【R3】market_elasticity 回调。</summary>
        public static void OnMarketElasticityChanged(string pValue)
        {
            UnrestConfig.Instance.MarketElasticity = ParseFloat(pValue, UnrestConfig.Instance.MarketElasticity, 0f, 3f);
        }

        /// <summary>【R3】market_price_min 回调。</summary>
        public static void OnMarketPriceMinChanged(string pValue)
        {
            UnrestConfig.Instance.MarketPriceMin = ParseFloat(pValue, UnrestConfig.Instance.MarketPriceMin, 0.05f, 1f);
        }

        /// <summary>【R3】market_price_max 回调。</summary>
        public static void OnMarketPriceMaxChanged(string pValue)
        {
            UnrestConfig.Instance.MarketPriceMax = ParseFloat(pValue, UnrestConfig.Instance.MarketPriceMax, 1f, 10f);
        }

        /// <summary>【R3】market_smooth_old 回调。</summary>
        // ===== 【2026-10-13】NML 会先按 (float) 探测 TEXT 型配置的回调，探测失败会打"Could not find method ... parameters (float)"警告；
        // 这里为数值型 TEXT 键补 float 重载（内部转交字符串版，零重复实现），两种探测都能命中。 =====
        public static void OnMarketSmoothOldChanged(float pValue) { OnMarketSmoothOldChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void OnMarketFoodBaseCostChanged(float pValue) { OnMarketFoodBaseCostChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void OnMarketDemandFoodBaseChanged(float pValue) { OnMarketDemandFoodBaseChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void OnMarketDemandNobleChanged(float pValue) { OnMarketDemandNobleChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void OnMarketDemandBurgherChanged(float pValue) { OnMarketDemandBurgherChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void OnMarketDemandCommonerChanged(float pValue) { OnMarketDemandCommonerChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void OnMarketDemandSoldierChanged(float pValue) { OnMarketDemandSoldierChanged(pValue.ToString(System.Globalization.CultureInfo.InvariantCulture)); }

        public static void OnMarketSmoothOldChanged(string pValue)
        {
            UnrestConfig.Instance.MarketSmoothOld = ParseFloat(pValue, UnrestConfig.Instance.MarketSmoothOld, 0f, 0.95f);
        }

        /// <summary>【R3】market_food_base_cost 回调。</summary>
        public static void OnMarketFoodBaseCostChanged(string pValue)
        {
            UnrestConfig.Instance.MarketFoodBaseCost = ParseFloat(pValue, UnrestConfig.Instance.MarketFoodBaseCost, 0.5f, 50f);
        }

        /// <summary>【R3】market_demand_food_base 回调。</summary>
        public static void OnMarketDemandFoodBaseChanged(string pValue)
        {
            UnrestConfig.Instance.MarketDemandFoodBase = ParseFloat(pValue, UnrestConfig.Instance.MarketDemandFoodBase, 0f, 3f);
        }

        /// <summary>【R3】market_demand_noble 回调。</summary>
        public static void OnMarketDemandNobleChanged(string pValue)
        {
            UnrestConfig.Instance.MarketDemandNoble = ParseFloat(pValue, UnrestConfig.Instance.MarketDemandNoble, 0f, 3f);
        }

        /// <summary>【R3】market_demand_burgher 回调。</summary>
        public static void OnMarketDemandBurgherChanged(string pValue)
        {
            UnrestConfig.Instance.MarketDemandBurgher = ParseFloat(pValue, UnrestConfig.Instance.MarketDemandBurgher, 0f, 3f);
        }

        /// <summary>【R3】market_demand_commoner 回调。</summary>
        public static void OnMarketDemandCommonerChanged(string pValue)
        {
            UnrestConfig.Instance.MarketDemandCommoner = ParseFloat(pValue, UnrestConfig.Instance.MarketDemandCommoner, 0f, 3f);
        }

        /// <summary>【R3】market_demand_soldier 回调。</summary>
        public static void OnMarketDemandSoldierChanged(string pValue)
        {
            UnrestConfig.Instance.MarketDemandSoldier = ParseFloat(pValue, UnrestConfig.Instance.MarketDemandSoldier, 0f, 3f);
        }

        /// <summary>【R3】market_takeover 回调。</summary>
        public static void OnMarketTakeoverChanged(bool pValue)
        {
            UnrestConfig.Instance.MarketTakeover = pValue;
        }

public static void OnPauseOnPanelOpenChanged(bool pValue)
        {
            UnrestConfig.Instance.PauseOnPanelOpen = pValue;
            UI.UIPauseCoordinator.OnSwitchChanged(pValue);
        }

        // ===== 【R5 内阁经济线】回调（设置页改键立即生效） =====
        public static void OnNationDebtEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.NationDebtEnabled = pValue;
        }

        public static void OnNationDebtRateChanged(string pValue)
        {
            UnrestConfig.Instance.NationDebtRate = ParseFloat(pValue, UnrestConfig.Instance.NationDebtRate, 0.0f, 0.5f);
        }

        public static void OnNationDebtIssueMinChanged(string pValue)
        {
            UnrestConfig.Instance.NationDebtIssueMin = ParseInt(pValue, UnrestConfig.Instance.NationDebtIssueMin, 0, 100000);
        }

        public static void OnNationDebtCityCapChanged(string pValue)
        {
            UnrestConfig.Instance.NationDebtCityCap = ParseFloat(pValue, UnrestConfig.Instance.NationDebtCityCap, 0.0f, 1.0f);
        }

        public static void OnNationDebtDefaultYearsChanged(string pValue)
        {
            UnrestConfig.Instance.NationDebtDefaultYears = ParseInt(pValue, UnrestConfig.Instance.NationDebtDefaultYears, 1, 20);
        }

        public static void OnNationDebtHaircutChanged(string pValue)
        {
            UnrestConfig.Instance.NationDebtHaircut = ParseFloat(pValue, UnrestConfig.Instance.NationDebtHaircut, 0.0f, 1.0f);
        }

        public static void OnMonopolyEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.MonopolyEnabled = pValue;
        }

        public static void OnMonopolyRateChanged(string pValue)
        {
            UnrestConfig.Instance.MonopolyRate = ParseFloat(pValue, UnrestConfig.Instance.MonopolyRate, 0.0f, 0.5f);
        }

        public static void OnMonopolyPressureChanged(string pValue)
        {
            UnrestConfig.Instance.MonopolyPressure = ParseFloat(pValue, UnrestConfig.Instance.MonopolyPressure, 0.0f, 20.0f);
        }

        public static void OnPolicyEnforcementEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.PolicyEnforcementEnabled = pValue;
        }

        public static void OnEnforceMinChanged(string pValue)
        {
            UnrestConfig.Instance.EnforceMin = ParseFloat(pValue, UnrestConfig.Instance.EnforceMin, 0.0f, 1.0f);
        }

        public static void OnEnforceControlWChanged(string pValue)
        {
            UnrestConfig.Instance.EnforceControlW = ParseFloat(pValue, UnrestConfig.Instance.EnforceControlW, 0.0f, 1.0f);
        }

        public static void OnEnforceStabilityWChanged(string pValue)
        {
            UnrestConfig.Instance.EnforceStabilityW = ParseFloat(pValue, UnrestConfig.Instance.EnforceStabilityW, 0.0f, 1.0f);
        }

        public static void OnRoyalVentureEnabledChanged(bool pValue)
        {
            UnrestConfig.Instance.RoyalVentureEnabled = pValue;
        }

        public static void OnRoyalVentureShareChanged(string pValue)
        {
            UnrestConfig.Instance.RoyalVentureShare = ParseFloat(pValue, UnrestConfig.Instance.RoyalVentureShare, 0.0f, 0.5f);
        }

        public static void OnRoyalVenturePressureChanged(string pValue)
        {
            UnrestConfig.Instance.RoyalVenturePressure = ParseFloat(pValue, UnrestConfig.Instance.RoyalVenturePressure, 0.0f, 20.0f);
        }

        public static void OnPressureDecayChanged(string pValue)
        {
            UnrestConfig.Instance.PressureDecay = ParseFloat(pValue, UnrestConfig.Instance.PressureDecay, 0.0f, 50.0f);
        }

        public static void OnPressureFullChanged(string pValue)
        {
            UnrestConfig.Instance.PressureFull = ParseFloat(pValue, UnrestConfig.Instance.PressureFull, 1.0f, 1000.0f);
        }

    }
}
