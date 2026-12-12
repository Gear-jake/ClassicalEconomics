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
        /// 【2026-12-08 · 用户要求「所有设置都并进 NML 的模组设置」】高级分组 id。
        ///
        /// 它同时是 NML 配置窗口里的**分组标题本地化键**（已按 NeoModLoader.dll 1.2.1.1 逆向确认：
        /// ModConfigureWindow/ModConfigGrid.Setup 里做的是 title.text = LM.Get(groupId)），
        /// 所以 Locales 里必须有 "economy_advanced" 这一条，否则标题会显示成裸 id。
        ///
        /// 分组本身没有项数上限：OnNormalEnable 是 foreach 遍历 _config 的每个 group 建一格，
        /// Setup 里对 items 也是 foreach，中间没有任何计数/截断。
        /// </summary>
        private const string AdvancedGroupId = "economy_advanced";

        /// <summary>读取顺序：general（一级门面）先落地，advanced（平时不该碰的）后覆盖。</summary>
        private static readonly string[] GroupIds = { GroupId, AdvancedGroupId };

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
            // 【2026-10-16 用户要求】设置精简：设置界面只保留 10 项（原来 150 项挤在一个分组里）。
            // 其余约 140 个数值仍然是 UnrestConfig 的**内部调参**：默认值就是调好的推荐值，
            // 由两个预设（节奏/难度）成组下发；仍可从 config.json 手改（SyncFromModConfig 会读），
            // 只是不再出现在设置界面里。
            "econ_rework_enabled",      // 经济重构总开关（R0–R5 全套机制）
            "nation_play_enabled",      // 扮演国家（内阁 / 国库 / 政策 / 法令）
            "market_takeover",          // 市场接管（把原版市场交给模组）
            "pace_preset",              // 节奏预设 0=悠闲 / 1=标准 / 2=紧凑（阶段时长成组可调）
            "difficulty_preset",        // 难度预设 0=宽松 / 1=标准 / 2=严苛（民怨/税/债务/专营成组可调）
            "perf_preset",              // 性能预设 0=省 / 1=标准 / 2=高（帧预算与批量上限）
            "ui_scale",                 // 界面缩放
            "hoi4_label_scale",         // 国家/联盟名字号倍率
            "hoi4_label_city_scale",    // 城市名字号倍率
            "nation_claim_hotkey",      // 认领国家快捷键
            "pause_on_panel_open",      // 打开面板时自动暂停
            "log_worldlog",             // 世界日志（诊断）
            // ── 【2026-12-08 · 用户要求「经济的各种泡沫多少、时期多长等旧版设置也做进 NML 高级设置」】──
            // 以下全部属于 economy_advanced 分组（default_config.json）。纪律不变：
            // Id 一经发布不许改名（玩家 config.json 按 Id 存值），新增只能追加。
            "army_map_label",                   // 地图军队名牌（原 UiPrefs.army_map_label 镜像进来）
            "gdp_nameplate",                    // 地图铭牌 GDP 后缀
            "smooth_border_over_steelatlas",    // 钢铁图志在场时平滑边境优先
            "caravan_visible",                  // 商队路线/标记是否绘制
            "caravan_enabled",                  // 商队是否派发
            "caravan_per_kingdom",              // 每国每轮派出商队数
            "caravan_max_inflight",             // 全图同时在途商队上限
            "sea_trade_enabled",                // 海运贸易
            "boom_bubble_factor",               // 泡沫系数
            "bubble_threshold",                 // 泡沫破裂阈值
            "inflation_bubble_boost",           // 通胀加速泡沫
            "boom_years",                       // 繁荣最长年数
            "bust_years",                       // 衰退最长年数
            "cycle_enabled",                    // 经济周期总开关
            "price_level_enabled",              // 物价水平（价格革命）
            "estates_recompute_years",          // 阶层重算间隔（年）
            "market_recompute_years",           // 市场重算间隔（年）
            "royal_trust_enabled",              // 国王信任
            "royal_trust_difficulty",           // 国王信任难度 0/1/2
            "equip_premium",                    // 列装溢价倍率
            "mobilize_salary_mult",             // 动员期军饷倍率
            "log_verbosity",                    // runtime.log 分级阈值 0/1/2/3
            "play_scope",                       // 扮演范围 0=仅本国 / 1=整个帝国（帝盒在场才真的生效）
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
                // 分组名（两个分组各自一条：分组 id 即标题本地化键）
                LM.AddToCurrentLocale(GroupId, LocalizationService.Get(GroupId));
                LM.AddToCurrentLocale(AdvancedGroupId, LocalizationService.Get(AdvancedGroupId));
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
        // ═══════════════════════════════════════════════════════════════════
        // 【设置精简】两个预设：把"节奏"和"难度"各自的十几个数值收成一组
        // ═══════════════════════════════════════════════════════════════════

        /// <summary>节奏预设：阶段最短年限 / 同向基尼年数 / 各阶段上限 / 时代长度 / 泡沫阈值 / 事件与改革冷却 / 重算频率。
        /// 0=悠闲（阶段上限 70 年 / 下限 20）、1=标准（**上限 50 年 / 下限 10**）、2=紧凑（上限 15 / 下限 4）。</summary>
        public static void ApplyPacePreset(UnrestConfig u, int pPreset)
        {
            int p = pPreset < 0 ? 0 : (pPreset > 2 ? 2 : pPreset);
            u.PacePreset = p;
            switch (p)
            {
                case 0:   // 悠闲
                    u.CycleMinDuration = 20; u.CycleGiniPeriods = 25;
                    u.BoomMaxDuration = 70;  u.RecessionMaxDuration = 70;
                    u.DepressionMaxDuration = 70; u.RecoveryMaxDuration = 70;
                    u.EraDurationYears = 80; u.BubbleThreshold = 60000f;
                    u.EventCooldownYears = 5; u.PolicyCooldownYears = 12;
                    u.EstatesRecomputeYears = 3; u.MarketRecomputeYears = 3;
                    break;
                case 2:   // 紧凑
                    u.CycleMinDuration = 4;  u.CycleGiniPeriods = 6;
                    u.BoomMaxDuration = 15;  u.RecessionMaxDuration = 15;
                    u.DepressionMaxDuration = 15; u.RecoveryMaxDuration = 15;
                    u.EraDurationYears = 25; u.BubbleThreshold = 20000f;
                    u.EventCooldownYears = 3; u.PolicyCooldownYears = 8;
                    u.EstatesRecomputeYears = 2; u.MarketRecomputeYears = 2;
                    break;
                default:  // 标准
                    // 标准档：四阶段 10–51 年（上限 50；下限 10 = 只防抖动）
                    u.CycleMinDuration = 10; u.CycleGiniPeriods = 12;
                    u.BoomMaxDuration = 50;  u.RecessionMaxDuration = 50;
                    u.DepressionMaxDuration = 50; u.RecoveryMaxDuration = 50;
                    u.EraDurationYears = 60; u.BubbleThreshold = 40000f;
                    u.EventCooldownYears = 4; u.PolicyCooldownYears = 10;
                    u.EstatesRecomputeYears = 3; u.MarketRecomputeYears = 3;
                    break;
            }
        }

        /// <summary>难度预设：基尼门槛 / 开局宽限 / 财富税 / 国债利率与违约年数 / 专营抽成 / 民怨衰减 / 衰退萧条抽水 /
        /// 政策执行度下限 / 改革尝试概率 / 战争掠夺比例。0=宽松、1=标准、2=严苛。</summary>
        public static void ApplyDifficultyPreset(UnrestConfig u, int pPreset)
        {
            int p = pPreset < 0 ? 0 : (pPreset > 2 ? 2 : pPreset);
            u.DifficultyPreset = p;
            switch (p)
            {
                case 0:   // 宽松
                    u.GiniThreshold = 0.95f; u.MinUnrestStartYear = 12;
                    u.WealthTaxRatio = 0.20f;
                    u.MonopolyRate = 0.10f; u.PressureDecay = 4f;
                    u.EnforceMin = 0.45f; u.PolicyAttemptChance = 0.22f; u.WarPlunderRatio = 0.15f;
                    u.RecessionShrinkPerYear = 0.002f; u.DepressionShrinkPerYear = 0.010f;
                    break;
                case 2:   // 严苛
                    u.GiniThreshold = 0.85f; u.MinUnrestStartYear = 5;
                    u.WealthTaxRatio = 0.40f;
                    u.MonopolyRate = 0.20f; u.PressureDecay = 1f;
                    u.EnforceMin = 0.25f; u.PolicyAttemptChance = 0.10f; u.WarPlunderRatio = 0.30f;
                    u.RecessionShrinkPerYear = 0.010f; u.DepressionShrinkPerYear = 0.035f;
                    break;
                default:  // 标准
                    u.GiniThreshold = 0.90f; u.MinUnrestStartYear = 8;
                    u.WealthTaxRatio = 0.30f;
                    u.MonopolyRate = 0.15f; u.PressureDecay = 2f;
                    u.EnforceMin = 0.35f; u.PolicyAttemptChance = 0.15f; u.WarPlunderRatio = 0.20f;
                    u.RecessionShrinkPerYear = 0.005f; u.DepressionShrinkPerYear = 0.020f;
                    break;
            }
        }

        /// <summary>两个预设的回调（设置界面改预设时立刻生效）。</summary>
        public static void OnPacePresetChanged(string pValue)
        {
            var u = UnrestConfig.Instance;
            if (u == null) return;
            ApplyPacePreset(u, ParseInt(pValue, u.PacePreset, 0, 2));
        }

        public static void OnDifficultyPresetChanged(string pValue)
        {
            var u = UnrestConfig.Instance;
            if (u == null) return;
            ApplyDifficultyPreset(u, ParseInt(pValue, u.DifficultyPreset, 0, 2));
        }
        /// <summary>
        /// 【2026-10-18 真 bug 修复】侧栏设置窗口改过的配置键：本次会话内 `SyncFromModConfig()`
        /// **不再覆盖**它们。
        /// 原因：侧栏只改内存（`cfg.PerfDiagnosticsEnabled = !...`），而每次进世界都会
        /// `SyncFromModConfig()` 从 NML 的 ModConfig 重新拉一遍 ⇒ 侧栏所有开关都是"假开关"
        /// （看起来开了、运行时仍是旧值）。用户实测反馈即此。
        /// 彻底修法是写回 NML ModConfig（需要 NML 的写入 API），本集合先保证"会话内真的生效"。
        /// </summary>
        private static readonly System.Collections.Generic.HashSet<string> _sessionOverrides
            = new System.Collections.Generic.HashSet<string>();

        /// <summary>
        /// 【双向绑定】把侧栏改的值**写回 NML 的 ModConfig**（`item.SetValue(v, true)` + `config.Save()`），
        /// 这样"改一边另一边也改"：NML 设置界面重新打开时就是我们写进去的值，重启也不会丢。
        /// 写法照抄 AW3 的 `SyncConfigSelection()`（见其 HierarchicalVassalMapFontSettings.cs）。
        /// 写回失败（配置不可用）时不抛异常，仍靠会话覆盖保证本次运行生效。
        /// </summary>
        private static bool WriteBack(string pKey, object pValue)
        {
            try
            {
                var cfg = EconomyModMain.Instance?.GetConfig();
                if (cfg == null) return false;
                // 【2026-12-08】两个分组都要找：高级项（log_verbosity 等）只存在于 economy_advanced，
                // 只认 GroupId 会让自绘设置页对这些键的写回静默失败。
                object item = null;
                foreach (var gid in GroupIds)
                {
                    var g = cfg[gid];
                    if (g == null) continue;
                    if (g.TryGetValue(pKey, out var found) && found != null) { item = found; break; }
                }
                if (item == null) return false;
                ((NeoModLoader.api.ModConfigItem)item).SetValue(pValue, true);
                cfg.Save();
                return true;
            }
            catch (System.Exception e)
            {
                try { UnityEngine.Debug.LogWarning($"[ClassicalEconomics] 写回 ModConfig 失败({pKey}): {e.Message}"); } catch (System.Exception) { }
                return false;
            }
        }

        /// <summary>侧栏改开关：写回 NML 配置 + 登记会话覆盖（双保险）。</summary>
        public static void SetConfigBool(string pKey, bool pValue)
        {
            MarkSessionOverride(pKey);
            WriteBack(pKey, pValue);
        }

        /// <summary>侧栏改数值（整数）：写回 NML 配置 + 登记会话覆盖。</summary>
        public static void SetConfigInt(string pKey, int pValue)
        {
            MarkSessionOverride(pKey);
            WriteBack(pKey, pValue);
        }

        /// <summary>侧栏改数值（小数）：写回 NML 配置 + 登记会话覆盖。</summary>
        public static void SetConfigFloat(string pKey, float pValue)
        {
            MarkSessionOverride(pKey);
            WriteBack(pKey, pValue);
        }

        /// <summary>侧栏改过某个键后调用：本次会话内不再被 ModConfig 覆盖。</summary>
        public static void MarkSessionOverride(string pKey)
        {
            if (string.IsNullOrEmpty(pKey)) return;
            _sessionOverrides.Add(pKey);
        }

        /// <summary>该键本次会话是否被侧栏改过（供门禁/自检读取）。</summary>
        public static bool IsSessionOverridden(string pKey)
        {
            return !string.IsNullOrEmpty(pKey) && _sessionOverrides.Contains(pKey);
        }

        public static void SyncFromModConfig()
        {
            try
            {
                var cfg = EconomyModMain.Instance?.GetConfig();
                if (cfg == null) return;
                // 一级门面分组（economy_general）：下面手写的特殊键（热键 / 特产 / 贸易上限）只认它。
                var gen = cfg[GroupId];
                if (gen == null) return;

                var u = UnrestConfig.Instance;

                // 【设置精简】预设先落地：之后再逐项读（手工改过 config.json 的单项值优先于预设）。
                if (gen.TryGetValue("pace_preset", out var ppv))       ApplyPacePreset(u, ParseInt(ppv.TextVal, u.PacePreset, 0, 2));
                if (gen.TryGetValue("difficulty_preset", out var dpv)) ApplyDifficultyPreset(u, ParseInt(dpv.TextVal, u.DifficultyPreset, 0, 2));
                // 【2026-12-08】perf_preset 从「循环之后」提到这里：它会把 estates/market 重算间隔**成组改写**，
                // 而这两项现在是 economy_advanced 里的逐个可调项 —— 预设必须先落地、逐项读取后落地，
                // 否则玩家在高级设置里填的间隔会在同一轮同步里被预设覆盖（表现为「设置不生效」）。
                if (gen.TryGetValue("perf_preset", out var pp))
                {
                    u.PerfPreset = ParseInt(pp.TextVal, u.PerfPreset, 0, 2);
                    EconomyConfigCallbacks.ApplyPerfPreset(u, u.PerfPreset);
                }

                // ─────────────────────────────────────────────────────────────────────
                // 【W3.1 配置单一来源】本段**由生成脚本产出**：一个 switch 覆盖全部标量配置键。
                // 新增标量键只需在这一段加一行（原来是 json / UnrestConfig / ConfigCallbacks /
                // 6 语言 / 门禁表 五处同步）。RHS 由脚本按原语义重建：
                //   数值键 → ParseInt/ParseFloat(v.TextVal, u.Field, 原最小值, 原最大值)
                //   布尔键 → v.Bool / v.BoolVal（保持原写法）
                // 特殊逻辑（预设、字符串热键、多行分支）仍留在下面手写，不受本段影响。
                // ─────────────────────────────────────────────────────────────────────
                // 【2026-12-08 · 双分组】外层按分组走（economy_general → economy_advanced），内层按项走。
                // 写成两条连排 foreach（而不是一条遍历合并列表）是为了让**同一个 switch** 同时覆盖两个分组：
                // 键只存在于其中一个分组，所以不会重复命中；而 case 里的下限/上限钳制只有一份，不会两处分叉。
                foreach (var group in AllGroups(cfg))
                foreach (var kvp in group)
                {
                    var v = kvp.Value;
                    // 侧栏改过的键：本次会话内以侧栏为准（否则又被 ModConfig 覆盖回旧值）
                    if (_sessionOverrides.Contains(kvp.Key)) continue;
                    switch (kvp.Key)
                    {
                    case "unrest_enabled": u.Enabled = v.BoolVal; break;
                    case "log_worldlog": u.LogToWorldLog = v.BoolVal; break;
                    case "gini_threshold": u.GiniThreshold = ParseFloat(v.TextVal, u.GiniThreshold, 0.1f, 1.0f); break;
                    case "chart_show_global_wealth": u.ChartShowGlobalWealth = v.BoolVal; break;
                    case "unrest_grace_years": u.MinUnrestStartYear = ParseInt(v.TextVal, u.MinUnrestStartYear, 0, 50); break;
                    case "unrest_max_cities": u.MaxAffectedPerKingdom = ParseInt(v.TextVal, u.MaxAffectedPerKingdom, 1, 5); break;
                    case "policy_enabled": u.PolicyEnabled = v.BoolVal; break;
                    case "policy_gini_threshold": u.PolicyGiniThreshold = ParseFloat(v.TextVal, u.PolicyGiniThreshold, 0.5f, 0.95f); break;
                    case "policy_attempt_chance": u.PolicyAttemptChance = ParseFloat(v.TextVal, u.PolicyAttemptChance, 0f, 1f); break;
                    case "policy_cooldown_years": u.PolicyCooldownYears = ParseInt(v.TextVal, u.PolicyCooldownYears, 0, 50); break;
                    case "cycle_enabled": u.CycleEnabled = v.BoolVal; break;
                    case "cycle_gini_high": u.CycleGiniHigh = ParseFloat(v.TextVal, u.CycleGiniHigh, 0.3f, 0.9f); break;
                    case "cycle_gini_low": u.CycleGiniLow = ParseFloat(v.TextVal, u.CycleGiniLow, 0.2f, 0.7f); break;
                    case "cycle_gini_periods": u.CycleGiniPeriods = ParseInt(v.TextVal, u.CycleGiniPeriods, 1, 1000); break;
                    case "boom_stimulus_ratio": u.BoomStimulusRatio = ParseFloat(v.TextVal, u.BoomStimulusRatio, 0f, 0.1f); break;
                    case "boom_bubble_factor": u.BoomBubbleFactor = ParseFloat(v.TextVal, u.BoomBubbleFactor, 0.05f, 0.5f); break;
                    case "bubble_threshold": u.BubbleThreshold = ParseFloat(v.TextVal, u.BubbleThreshold, 1000f, 5000000f); break;
                    case "boom_max_duration": u.BoomMaxDuration = ParseInt(v.TextVal, u.BoomMaxDuration, 2, 5000); break;
                    case "recession_max_duration": u.RecessionMaxDuration = ParseInt(v.TextVal, u.RecessionMaxDuration, 1, 5000); break;
                    case "depression_max_duration": u.DepressionMaxDuration = ParseInt(v.TextVal, u.DepressionMaxDuration, 1, 5000); break;
                    case "recovery_max_duration": u.RecoveryMaxDuration = ParseInt(v.TextVal, u.RecoveryMaxDuration, 1, 5000); break;
                    case "survival_line": u.SurvivalLine = ParseFloat(v.TextVal, u.SurvivalLine, 0.5f, 10f); break;
                    case "war_plunder_ratio": u.WarPlunderRatio = ParseFloat(v.TextVal, u.WarPlunderRatio, 0f, 0.5f); break;
                    case "war_waste_ratio": u.WarWasteRatio = ParseFloat(v.TextVal, u.WarWasteRatio, 0f, 1f); break;
                    case "wealth_tax_enabled": u.WealthTaxEnabled = v.BoolVal; break;
                    case "wealth_tax_ratio": u.WealthTaxRatio = ParseFloat(v.TextVal, u.WealthTaxRatio, 0f, 0.5f); break;
                    case "wealth_tax_line": u.WealthTaxLineMult = ParseFloat(v.TextVal, u.WealthTaxLineMult, 1f, 3f); break;
                    case "population_enabled": u.PopulationEnabled = v.BoolVal; break;
                    case "population_overcrowd": u.OvercrowdRatio = ParseFloat(v.TextVal, u.OvercrowdRatio, 0.5f, 1.0f); break;
                    case "era_enabled": u.EraEnabled = v.BoolVal; break;
                    case "era_duration_years": u.EraDurationYears = ParseInt(v.TextVal, u.EraDurationYears, 1, 5000); break;
                    case "collapse_drop_ratio": u.CollapseDropRatio = ParseFloat(v.TextVal, u.CollapseDropRatio, 0.05f, 0.8f); break;
                    case "collapse_duration_years": u.CollapseDurationYears = ParseInt(v.TextVal, u.CollapseDurationYears, 1, 20); break;
                    case "flourish_military_ratio": u.FlourishMilitaryRatio = ParseFloat(v.TextVal, u.FlourishMilitaryRatio, 0.05f, 0.9f); break;
                    case "flourish_periods": u.FlourishPeriods = ParseInt(v.TextVal, u.FlourishPeriods, 1, 10); break;
                    case "labor_enabled": u.LaborEnabled = v.BoolVal; break;
                    case "labor_wage_base": u.LaborWageBase = ParseFloat(v.TextVal, u.LaborWageBase, 0f, 5f); break;
                    case "real_time_refresh": u.RealTimeRefresh = v.BoolVal; break;
                    case "real_time_interval": u.RealTimeInterval = ParseFloat(v.TextVal, u.RealTimeInterval, 1f, 60f); break;
                    case "real_time_refresh_threshold": u.RealTimeRefreshThreshold = ParseInt(v.TextVal, u.RealTimeRefreshThreshold, 100, 100000); break;
                    case "real_time_refresh_budget": u.RealTimeRefreshBudget = ParseInt(v.TextVal, u.RealTimeRefreshBudget, 100, 100000); break;
                    case "money_velocity": u.MoneyVelocity = ParseFloat(v.TextVal, u.MoneyVelocity, 0.1f, 2f); break;
                    case "inflation_bubble_boost": u.InflationBubbleBoost = ParseFloat(v.TextVal, u.InflationBubbleBoost, 0f, 0.5f); break;
                    case "disaster_enabled": u.DisasterEnabled = v.BoolVal; break;
                    case "disaster_wealth_loss": u.DisasterWealthLoss = ParseFloat(v.TextVal, u.DisasterWealthLoss, 0f, 0.8f); break;
                    case "disaster_mine_bonus": u.DisasterMineBonus = ParseFloat(v.TextVal, u.DisasterMineBonus, 0f, 1f); break;
                    case "banking_enabled": u.BankingEnabled = v.BoolVal; break;
                    case "credit_rate": u.CreditRate = ParseFloat(v.TextVal, u.CreditRate, 0.01f, 0.5f); break;
                    case "default_rate_depression": u.DefaultRateDepression = ParseFloat(v.TextVal, u.DefaultRateDepression, 0.1f, 0.8f); break;
                    case "crisis_contagion_threshold": u.CrisisContagionThreshold = ParseFloat(v.TextVal, u.CrisisContagionThreshold, 0.05f, 0.5f); break;
                    case "spending_cap_per_year": u.SpendingCapPerYear = ParseInt(v.TextVal, u.SpendingCapPerYear, 1, 100000); break;
                    case "banking_default_cap_per_year": u.BankingDefaultCapPerYear = ParseInt(v.TextVal, u.BankingDefaultCapPerYear, 1, 100000); break;
                    case "banking_contagion_cap_per_year": u.BankingContagionCapPerYear = ParseInt(v.TextVal, u.BankingContagionCapPerYear, 1, 100000); break;
                    case "inheritance_scan_per_frame": u.InheritanceScanPerFrame = ParseInt(v.TextVal, u.InheritanceScanPerFrame, 1, 100000); break;
                    case "frame_budget_ms": u.FrameBudgetMs = ParseInt(v.TextVal, u.FrameBudgetMs, 1, 100); break;
                    case "cycle_window_ms": u.CycleWindowMs = ParseInt(v.TextVal, u.CycleWindowMs, 100, 10000); break;
                    case "perf_diagnostics_enabled": u.PerfDiagnosticsEnabled = v.BoolVal; break;
                    case "cycle_alloc_budget": u.CycleAllocBudget = ParseInt(v.TextVal, u.CycleAllocBudget, 1, 1048576); break;
                    case "memory_cleanup_enabled": u.MemoryCleanupEnabled = v.BoolVal; break;
                    case "memory_cleanup_force_gc": u.MemoryCleanupForceGc = v.BoolVal; break;
                    case "memory_cleanup_interval_seconds": u.MemoryCleanupIntervalSeconds = ParseInt(v.TextVal, u.MemoryCleanupIntervalSeconds, 5, 300); break;
                    case "memory_cleanup_notify_enabled": u.MemoryCleanupNotifyEnabled = v.BoolVal; break;
                    case "nation_play_enabled": u.NationPlayEnabled = v.BoolVal; break;
                    case "treasury_income_ratio": u.TreasuryIncomeRatio = ParseInt(v.TextVal, u.TreasuryIncomeRatio, 1, 20); break;
                    case "policy_slots": u.PolicySlots = ParseInt(v.TextVal, u.PolicySlots, 1, 5); break;
                    case "ui_scale": u.UiScale = ParseFloat(v.TextVal, u.UiScale, 0.8f, 3.0f); break;
                    case "hoi4_label_scale": u.Hoi4LabelScale = ParseFloat(v.TextVal, u.Hoi4LabelScale, 0.5f, 8.0f); break;
                    case "hoi4_label_city_scale": u.Hoi4LabelCityScale = ParseFloat(v.TextVal, u.Hoi4LabelCityScale, 0.2f, 4.0f); break;
                    case "pause_on_panel_open": u.PauseOnPanelOpen = v.BoolVal; break;
                    case "event_chance_player": u.EventChancePlayer = ParseFloat(v.TextVal, u.EventChancePlayer, 0f, 1f); break;
                    case "event_chance_ai": u.EventChanceAi = ParseFloat(v.TextVal, u.EventChanceAi, 0f, 1f); break;
                    case "event_cooldown_years": u.EventCooldownYears = ParseInt(v.TextVal, u.EventCooldownYears, 1, 10); break;
                    case "bank_enabled": u.BankEnabled = v.BoolVal; break;
                    case "bank_money_supply_factor": u.BankMoneySupplyFactor = ParseFloat(v.TextVal, u.BankMoneySupplyFactor, 0f, 0.5f); break;
                    case "bank_max_loans_per_city": u.BankMaxLoansPerCity = ParseInt(v.TextVal, u.BankMaxLoansPerCity, 1, 100); break;
                    case "bank_deposit_ratio_default": u.BankDepositRatioDefault = ParseInt(v.TextVal, u.BankDepositRatioDefault, 0, 30); break;
                    case "ruler_personality_enabled": u.RulerPersonalityEnabled = v.BoolVal; break;
                    case "econ_rework_enabled": u.EconReworkEnabled = v.BoolVal; break;
                    case "treasury_enabled": u.TreasuryEnabled = v.BoolVal; break;
                    case "market_enabled": u.MarketEnabled = v.BoolVal; break;
                    case "specialty_enabled": u.SpecialtyEnabled = v.BoolVal; break;
                    case "control_enabled": u.ControlEnabled = v.BoolVal; break;
                    case "estates_enabled": u.EstatesEnabled = v.BoolVal; break;
                    case "leader_cut": u.LeaderCut = ParseFloat(v.TextVal, u.LeaderCut, 0f, 1f); break;
                    case "privy_purse_rate": u.PrivyPurseRate = ParseFloat(v.TextVal, u.PrivyPurseRate, 0f, 1f); break;
                    case "monopoly_enabled": u.MonopolyEnabled = v.BoolVal; break;
                    case "monopoly_rate": u.MonopolyRate = ParseFloat(v.TextVal, u.MonopolyRate, 0.0f, 0.5f); break;
                    case "monopoly_pressure": u.MonopolyPressure = ParseFloat(v.TextVal, u.MonopolyPressure, 0.0f, 20.0f); break;
                    case "policy_enforcement_enabled": u.PolicyEnforcementEnabled = v.BoolVal; break;
                    case "enforce_min": u.EnforceMin = ParseFloat(v.TextVal, u.EnforceMin, 0.0f, 1.0f); break;
                    case "enforce_control_w": u.EnforceControlW = ParseFloat(v.TextVal, u.EnforceControlW, 0.0f, 1.0f); break;
                    case "enforce_stability_w": u.EnforceStabilityW = ParseFloat(v.TextVal, u.EnforceStabilityW, 0.0f, 1.0f); break;
                    case "pressure_decay": u.PressureDecay = ParseFloat(v.TextVal, u.PressureDecay, 0.0f, 50.0f); break;
                    case "pressure_full": u.PressureFull = ParseFloat(v.TextVal, u.PressureFull, 1.0f, 1000.0f); break;
                    case "inherit_family_rate": u.InheritFamilyRate = ParseFloat(v.TextVal, u.InheritFamilyRate, 0f, 1f); break;
                    case "salary_village": u.SalaryVillage = ParseInt(v.TextVal, u.SalaryVillage, 0, 100000); break;
                    case "salary_town": u.SalaryTown = ParseInt(v.TextVal, u.SalaryTown, 0, 100000); break;
                    case "salary_city": u.SalaryCity = ParseInt(v.TextVal, u.SalaryCity, 0, 100000); break;
                    case "market_leak_rate": u.MarketLeakRate = ParseFloat(v.TextVal, u.MarketLeakRate, 0f, 1f); break;
                    case "estate_burgher_percentile": u.EstateBurgherPercentile = ParseFloat(v.TextVal, u.EstateBurgherPercentile, 0f, 1f); break;
                    case "estate_capacity_noble": u.EstateCapacityNoble = ParseInt(v.TextVal, u.EstateCapacityNoble, 0, 100000); break;
                    case "estate_capacity_soldier": u.EstateCapacitySoldier = ParseInt(v.TextVal, u.EstateCapacitySoldier, 0, 100000); break;
                    case "estate_capacity_burgher": u.EstateCapacityBurgher = ParseInt(v.TextVal, u.EstateCapacityBurgher, 0, 100000); break;
                    case "estate_capacity_commoner": u.EstateCapacityCommoner = ParseInt(v.TextVal, u.EstateCapacityCommoner, 0, 100000); break;
                    case "estate_rate_noble": u.EstateRateNoble = ParseFloat(v.TextVal, u.EstateRateNoble, 0f, 1f); break;
                    case "estate_rate_soldier": u.EstateRateSoldier = ParseFloat(v.TextVal, u.EstateRateSoldier, 0f, 1f); break;
                    case "estate_rate_burgher": u.EstateRateBurgher = ParseFloat(v.TextVal, u.EstateRateBurgher, 0f, 1f); break;
                    case "estate_rate_commoner": u.EstateRateCommoner = ParseFloat(v.TextVal, u.EstateRateCommoner, 0f, 1f); break;
                    case "estate_tolerance_noble": u.EstateToleranceNoble = ParseFloat(v.TextVal, u.EstateToleranceNoble, 0f, 1f); break;
                    case "estate_tolerance_soldier": u.EstateToleranceSoldier = ParseFloat(v.TextVal, u.EstateToleranceSoldier, 0f, 1f); break;
                    case "estate_tolerance_burgher": u.EstateToleranceBurgher = ParseFloat(v.TextVal, u.EstateToleranceBurgher, 0f, 1f); break;
                    case "estate_tolerance_commoner": u.EstateToleranceCommoner = ParseFloat(v.TextVal, u.EstateToleranceCommoner, 0f, 1f); break;
                    case "control_decay_per_tile": u.ControlDecayPerTile = ParseFloat(v.TextVal, u.ControlDecayPerTile, 0f, 10f); break;
                    case "control_base": u.ControlBase = ParseFloat(v.TextVal, u.ControlBase, 0f, 1f); break;
                    case "control_unrest_factor": u.ControlUnrestFactor = ParseFloat(v.TextVal, u.ControlUnrestFactor, 0f, 1f); break;
                    case "control_unrest_threshold": u.ControlUnrestThreshold = ParseFloat(v.TextVal, u.ControlUnrestThreshold, 0f, 1f); break;
                    case "market_elasticity": u.MarketElasticity = ParseFloat(v.TextVal, u.MarketElasticity, 0f, 3f); break;
                    case "market_price_min": u.MarketPriceMin = ParseFloat(v.TextVal, u.MarketPriceMin, 0.05f, 1f); break;
                    case "market_price_max": u.MarketPriceMax = ParseFloat(v.TextVal, u.MarketPriceMax, 1f, 10f); break;
                    case "market_smooth_old": u.MarketSmoothOld = ParseFloat(v.TextVal, u.MarketSmoothOld, 0f, 0.95f); break;
                    case "market_food_base_cost": u.MarketFoodBaseCost = ParseFloat(v.TextVal, u.MarketFoodBaseCost, 0.5f, 50f); break;
                    case "market_demand_food_base": u.MarketDemandFoodBase = ParseFloat(v.TextVal, u.MarketDemandFoodBase, 0f, 3f); break;
                    case "market_demand_noble": u.MarketDemandNoble = ParseFloat(v.TextVal, u.MarketDemandNoble, 0f, 3f); break;
                    case "market_demand_burgher": u.MarketDemandBurgher = ParseFloat(v.TextVal, u.MarketDemandBurgher, 0f, 3f); break;
                    case "market_demand_commoner": u.MarketDemandCommoner = ParseFloat(v.TextVal, u.MarketDemandCommoner, 0f, 3f); break;
                    case "market_demand_soldier": u.MarketDemandSoldier = ParseFloat(v.TextVal, u.MarketDemandSoldier, 0f, 3f); break;
                    case "market_takeover": u.MarketTakeover = v.BoolVal; break;

                    // ─────────────────────────────────────────────────────────────────
                    // 【2026-12-08 · economy_advanced：地图 / 商队 / 经济周期 / 信任 / 军事 / 调试】
                    // 这些键原先只是 UnrestConfig 的「内部调参」（默认值就是推荐值），
                    // 现在按用户要求全部并进 NML 模组设置的高级分组，逐项可调。
                    // 钳制区间与本类各 On*Changed 回调**同源**，改一处必须两处一起改。
                    // ─────────────────────────────────────────────────────────────────
                    // 地图
                    case "army_map_label": u.ArmyLabelEnabled = v.BoolVal; SyncArmyMapLabel(u.ArmyLabelEnabled); break;
                    case "gdp_nameplate": u.GdpNameplateEnabled = v.BoolVal; break;
                    case "smooth_border_over_steelatlas": u.SmoothBorderOverSteelAtlas = v.BoolVal; break;
                    // 商队
                    case "caravan_visible": u.CaravanVisible = v.BoolVal; break;
                    case "caravan_enabled": u.CaravanEnabled = v.BoolVal; break;
                    case "caravan_per_kingdom": u.CaravanPerKingdom = ParseInt(v.TextVal, u.CaravanPerKingdom, 0, 40); break;
                    case "caravan_max_inflight": u.CaravanGlobalMax = ParseInt(v.TextVal, u.CaravanGlobalMax, 0, 1000); break;
                    case "sea_trade_enabled": u.SeaTradeEnabled = v.BoolVal; break;
                    // 经济周期（泡沫多少 / 时期多长 —— 用户点名的「旧版设置」）
                    // 注意：boom_bubble_factor / bubble_threshold / inflation_bubble_boost / cycle_enabled
                    // 这 4 个键的 case 在**上面的生成段里早就有了**（W3.1 时期就写好了，只是当时没进 json），
                    // 所以这里绝不能再写一遍 —— 同一个 switch 里两个同名 case 直接编译报错。
                    // 它们现在落在 economy_advanced 分组，照样被同一个 switch 命中，钳制区间只有一份。
                    case "boom_years": u.BoomMaxDuration = ParseInt(v.TextVal, u.BoomMaxDuration, 2, 5000); break;
                    case "bust_years": u.RecessionMaxDuration = ParseInt(v.TextVal, u.RecessionMaxDuration, 1, 5000); break;
                    case "price_level_enabled": u.PriceLevelEnabled = v.BoolVal; break;
                    case "estates_recompute_years": u.EstatesRecomputeYears = ParseInt(v.TextVal, u.EstatesRecomputeYears, 1, 10); break;
                    case "market_recompute_years": u.MarketRecomputeYears = ParseInt(v.TextVal, u.MarketRecomputeYears, 1, 10); break;
                    // 国王信任
                    case "royal_trust_enabled": u.RoyalTrustEnabled = v.BoolVal; break;
                    case "royal_trust_difficulty": u.RoyalTrustDifficulty = ParseInt(v.TextVal, u.RoyalTrustDifficulty, 0, 2); break;
                    // 军事
                    case "equip_premium": u.EquipPremium = ParseFloat(v.TextVal, u.EquipPremium, 1f, 4f); break;
                    case "mobilize_salary_mult": u.MobilizeSalaryMultiplier = ParseFloat(v.TextVal, u.MobilizeSalaryMultiplier, 1f, 3f); break;
                    // 调试
                    case "log_verbosity": u.LogVerbosity = ParseInt(v.TextVal, u.LogVerbosity, 0, 3); break;
                    // 帝盒账本回灌（TEXT "1"/"0"，默认 "1"）：我们接管税收后把年度收支喂回它的分类账
                    case "feed_empirecraft_ledger": u.FeedEmpirecraftLedger = ParseInt(v.TextVal, u.FeedEmpirecraftLedger ? 1 : 0, 0, 1) != 0; break;
                    // 冲突裁决总开关（TEXT "1"/"0"，默认 "1"）：判据集中在 Core/Compat/ConflictRules.cs，
                    // 这里只落值。改完**立即生效**（各调用点每次读 ConflictRules.On，不缓存）。
                    case "conflict_yield": u.ConflictYield = ParseInt(v.TextVal, u.ConflictYield ? 1 : 0, 0, 1) != 0; break;
                    // 扮演范围（0=仅本国 / 1=整个帝国）。这里只落值，能不能真的生效由 EmpireScope 判
                    //（帝盒不在场 / 不是帝国成员 / 成员数 ≤1 时它一律按 0 处理）。
                    case "play_scope": u.PlayScope = ParseInt(v.TextVal, u.PlayScope, 0, 1); break;
                    }
                }

                if (gen.TryGetValue("specialty_output_base", out var vA))
                    u.SpecialtyOutputBase = ParseInt(vA.TextVal, u.SpecialtyOutputBase, 1, 200);
                if (gen.TryGetValue("specialty_scarcity_factor", out var vB))
                    u.SpecialtyScarcityFactor = ParseFloat(vB.TextVal, u.SpecialtyScarcityFactor, 0f, 5f);
                if (gen.TryGetValue("specialty_price_max", out var vC))
                    u.SpecialtyPriceMax = ParseFloat(vC.TextVal, u.SpecialtyPriceMax, 1f, 10f);
                if (gen.TryGetValue("national_trade_max_per_city", out var vD))
                    u.NationalTradeMaxPerCity = ParseInt(vD.TextVal, u.NationalTradeMaxPerCity, 1, 20);
                // 国家政策（降基尼）
                // M6：批量导入同样保持 high > low 不变量（与 OnGiniHigh/LowChanged 单个回调路径一致），
                // 防止配置异常值（含 NaN/Infinity 被拒绝后走 fallback）破坏周期状态机
                if (u.CycleGiniHigh <= u.CycleGiniLow)
                {
                    u.CycleGiniHigh = UnityEngine.Mathf.Clamp(u.CycleGiniLow + 0.05f, 0.3f, 0.9f);
                    if (u.CycleGiniHigh > 0.9f) u.CycleGiniLow = u.CycleGiniHigh - 0.05f;
                }
                // 街头起义（政权崩塌）
                // 年度累进税
                // 地理贸易网络（城市为节点 / 王国为聚合层）
                // 人口约束（马尔萨斯）
                // 王国时代事件（盛世/复兴/强盛期/经济崩溃）
                // 贸易军力（顺差/逆差 → 国民战斗加成）
                // 劳动分工
                // 实时数据刷新
                // 货币供给与价格指数（CPI）
                // 灾害经济冲击
                // 银行信贷与危机传染
                // 年度操作上限（性能保护）
                // 年度收尾分帧（计划任务 7）
                // 年度收尾性能诊断（计划任务 1）
                // 自动内存清理（MemoryCleanupEngine）
                // 中央银行家（NationEngine）
                if (gen.TryGetValue("nation_claim_hotkey", out var nch) && !string.IsNullOrWhiteSpace(nch.TextVal)) u.NationClaimHotkey = nch.TextVal.Trim().ToUpperInvariant();
                // UI 缩放（内阁字体/按钮）
                // 【W2.8】打开面板暂停游戏
                // 王国抉择事件（频率）
                // 银行与商业
                // 统治者性格
                // 经济重构（R0）：总开关 + 5 个分层开关
                // 经济重构（R1）：金库与流动的数值
                // 经济重构（R2）：阶层与控制力的数值
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning($"[ClassicalEconomics] 从 ModConfig 同步配置失败: {e.Message}");
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        // 【2026-12-08 · economy_advanced 高级分组】
        // 用户要求：「经济的各种泡沫多少、时期多长等等旧版本的设置内容也做进 NML 模组设置里的高级设置」。
        // 契约（与本类其余回调一致）：
        //   ① 一律 try/catch —— NML 在**设置窗口关闭时逐个回调**，抛出去会打断后面的项；
        //   ② 解析失败保留原值（ParseFloat/ParseInt 的 fallback 就是当前值，绝不写 0）；
        //   ③ 钳制区间必须与 SyncFromModConfig 同名 case **逐字一致**，否则「关窗生效 / 进世界失效」。
        // 复用已有回调（不要再造一份）：boom_bubble_factor→OnBubbleFactorChanged、
        // bubble_threshold→OnBubbleThresholdChanged、inflation_bubble_boost→OnInflationBubbleBoostChanged、
        // cycle_enabled→OnCycleEnabledChanged、boom_years→OnBoomMaxDurationChanged、
        // bust_years→OnRecessionMaxDurationChanged、estates_recompute_years→OnEstatesRecomputeChanged、
        // market_recompute_years→OnMarketRecomputeChanged。
        // ═══════════════════════════════════════════════════════════════════

        /// <summary>回调失败统一出口：只留一行 Warning，绝不把异常抛回 NML 的设置窗口。</summary>
        private static void LogCallbackFail(string pKey, System.Exception pError)
        {
            try
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 模组设置回调失败（" + pKey + "），已保留原值: " + (pError == null ? "?" : pError.Message));
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// army_map_label 的**第二落点**。
        /// 地图军队铭牌真正的开关是 ArmyRegistry.MapLabelEnabled（读 UiPrefs、setter 立即落盘 ui_prefs.json）；
        /// UnrestConfig.ArmyLabelEnabled 只是同语义的镜像位（PatchArmyLabel 的安装门槛读它）。
        /// 两处必须一起翻，否则会出现「NML 里关了、地图上军队铭牌还在画」。
        /// </summary>
        private static void SyncArmyMapLabel(bool pEnabled)
        {
            try { Core.Military.ArmyRegistry.MapLabelEnabled = pEnabled; }
            catch (System.Exception e) { LogCallbackFail("army_map_label(Mirror)", e); }
        }

        /// <summary>
        /// 【双分组取项】按 <see cref="GroupIds"/> 的顺序交出各分组的项字典。
        /// 老存档 / 玩家手删分组时 cfg[gid] 会抛 KeyNotFound，这里吃掉并跳过：
        /// 「少一个分组」绝不能变成「整份配置读不进来」。
        /// </summary>
        private static System.Collections.Generic.IEnumerable<System.Collections.Generic.Dictionary<string, NeoModLoader.api.ModConfigItem>> AllGroups(NeoModLoader.api.ModConfig pConfig)
        {
            foreach (var gid in GroupIds)
            {
                System.Collections.Generic.Dictionary<string, NeoModLoader.api.ModConfigItem> g = null;
                try { g = pConfig[gid]; }
                catch (System.Exception) { g = null; }
                if (g != null) yield return g;
            }
        }

        // ── 地图 ──

        public static void OnArmyMapLabelChanged(bool pValue)
        {
            try
            {
                UnrestConfig.Instance.ArmyLabelEnabled = pValue;
                SyncArmyMapLabel(pValue);
            }
            catch (System.Exception e) { LogCallbackFail("army_map_label", e); }
        }

        public static void OnGdpNameplateChanged(bool pValue)
        {
            try { UnrestConfig.Instance.GdpNameplateEnabled = pValue; }
            catch (System.Exception e) { LogCallbackFail("gdp_nameplate", e); }
        }

        public static void OnSmoothBorderOverSteelAtlasChanged(bool pValue)
        {
            try { UnrestConfig.Instance.SmoothBorderOverSteelAtlas = pValue; }
            catch (System.Exception e) { LogCallbackFail("smooth_border_over_steelatlas", e); }
        }

        // ── 商队 / 海贸 ──

        public static void OnCaravanVisibleChanged(bool pValue)
        {
            try { UnrestConfig.Instance.CaravanVisible = pValue; }
            catch (System.Exception e) { LogCallbackFail("caravan_visible", e); }
        }

        public static void OnCaravanEnabledChanged(bool pValue)
        {
            try { UnrestConfig.Instance.CaravanEnabled = pValue; }
            catch (System.Exception e) { LogCallbackFail("caravan_enabled", e); }
        }

        public static void OnCaravanPerKingdomChanged(string pValue)
        {
            try { UnrestConfig.Instance.CaravanPerKingdom = ParseInt(pValue, UnrestConfig.Instance.CaravanPerKingdom, 0, 40); }
            catch (System.Exception e) { LogCallbackFail("caravan_per_kingdom", e); }
        }

        public static void OnCaravanMaxInflightChanged(string pValue)
        {
            try { UnrestConfig.Instance.CaravanGlobalMax = ParseInt(pValue, UnrestConfig.Instance.CaravanGlobalMax, 0, 1000); }
            catch (System.Exception e) { LogCallbackFail("caravan_max_inflight", e); }
        }

        public static void OnSeaTradeEnabledChanged(bool pValue)
        {
            try { UnrestConfig.Instance.SeaTradeEnabled = pValue; }
            catch (System.Exception e) { LogCallbackFail("sea_trade_enabled", e); }
        }

        // ── 经济周期 ──

        public static void OnPriceLevelEnabledChanged(bool pValue)
        {
            try { UnrestConfig.Instance.PriceLevelEnabled = pValue; }
            catch (System.Exception e) { LogCallbackFail("price_level_enabled", e); }
        }

        // ── 国王信任 ──

        public static void OnRoyalTrustEnabledChanged(bool pValue)
        {
            try { UnrestConfig.Instance.RoyalTrustEnabled = pValue; }
            catch (System.Exception e) { LogCallbackFail("royal_trust_enabled", e); }
        }

        public static void OnRoyalTrustDifficultyChanged(string pValue)
        {
            try { UnrestConfig.Instance.RoyalTrustDifficulty = ParseInt(pValue, UnrestConfig.Instance.RoyalTrustDifficulty, 0, 2); }
            catch (System.Exception e) { LogCallbackFail("royal_trust_difficulty", e); }
        }

        // ── 军事 ──

        public static void OnEquipPremiumChanged(string pValue)
        {
            try { UnrestConfig.Instance.EquipPremium = ParseFloat(pValue, UnrestConfig.Instance.EquipPremium, 1f, 4f); }
            catch (System.Exception e) { LogCallbackFail("equip_premium", e); }
        }

        public static void OnMobilizeSalaryMultChanged(string pValue)
        {
            try { UnrestConfig.Instance.MobilizeSalaryMultiplier = ParseFloat(pValue, UnrestConfig.Instance.MobilizeSalaryMultiplier, 1f, 3f); }
            catch (System.Exception e) { LogCallbackFail("mobilize_salary_mult", e); }
        }

        // ── 调试 ──

        public static void OnLogVerbosityChanged(string pValue)
        {
            try { UnrestConfig.Instance.LogVerbosity = ParseInt(pValue, UnrestConfig.Instance.LogVerbosity, 0, 3); }
            catch (System.Exception e) { LogCallbackFail("log_verbosity", e); }
        }

        /// <summary>
        /// 【2026-12-10 · economy_advanced】帝盒账本回灌开关（TEXT "1"/"0"，默认 "1"）。
        /// 空串保留原值（与 ParseInt 的 fallback 同义，避免清空输入框就把开关关掉）；
        /// 真正的读取点在 Core/Compat/EmpirecraftLedgerFeed.FeedYear，每年一次，不在热路径。
        /// </summary>
        public static void OnFeedEmpirecraftLedgerChanged(string pValue)
        {
            try
            {
                var u = UnrestConfig.Instance;
                if (u == null) return;
                if (string.IsNullOrWhiteSpace(pValue)) return;
                u.FeedEmpirecraftLedger = ParseInt(pValue, u.FeedEmpirecraftLedger ? 1 : 0, 0, 1) != 0;
            }
            catch (System.Exception e) { LogCallbackFail("feed_empirecraft_ledger", e); }
        }

        /// <summary>
        /// 【2026-12-12 · economy_advanced】冲突裁决总开关（TEXT "1"/"0"，默认 "1"）。
        /// 空串保留原值（避免清空输入框就把十四项裁决一起关掉）；
        /// 真正的判据在 `Core/Compat/ConflictRules.cs` 的 `On`，各调用点每次现读，不缓存。
        /// </summary>
        public static void OnConflictYieldChanged(string pValue)
        {
            try
            {
                var u = UnrestConfig.Instance;
                if (u == null) return;
                if (string.IsNullOrWhiteSpace(pValue)) return;
                u.ConflictYield = ParseInt(pValue, u.ConflictYield ? 1 : 0, 0, 1) != 0;
            }
            catch (System.Exception e) { LogCallbackFail("conflict_yield", e); }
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
        /// 悬浮窗/内阁标题与静态文本 + 侧栏 + 控制力地图图例 + 重新注入按钮 tooltip（六语言）。
        ///
        /// 【2026-10-19 修】原来只刷 6 个窗口，**侧栏 / 设置窗 / 控制力地图图例**都漏了 ——
        /// 它们的文案只在"创建时"写过一次，语言一变就留在旧语言（实机复现：俄语会话下侧栏仍是中文，
        /// 而名牌 GDP 标签已经是 ВВП）。判定口径：凡**建好之后长期存在**的自建 UI 都必须在这里被点到名；
        /// 每次 Show 都整块重建的（事件抉择窗、选国家列表、图例本体）天然是新语言，无需点名。
        /// 门禁 `tools/Test-LocalizationCoverage.ps1` 逐个断言下面这些调用存在，少一个即 RED。</summary>
        public static void OnGameLanguageChanged()
        {
            try { RegisterConfigLocale(); } catch (System.Exception) { }
            try { EconomyHUD.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { EventWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { RichListWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            // 【2026-10-26】财政走势窗：宿主常驻，切语言只重写标题/首行/图例/脚注
            try { FlowTrendWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { CabinetWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { CitySidePanel.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            try { KingdomSidePanel.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            // 显式限定命名空间：NeoModLoader.General 里也有一个 SettingsWindow，简写会绑到 NML 那个（CS0117）
            try { EconomyMod.UI.SettingsWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
            // 【2026-10-19 架构改造】侧栏/窗口标题等**静态 key** 文案已改由原版 `LocalizedText` 组件拥有，
            // 不再逐个窗口手写刷新：这里只做**一处通用刷新**（重注入我们的键 + 让所有 LocalizedText 重读）。
            // 正常路径是 `LocalizedTextManager.setLanguage` 的 Postfix（同帧、无窗口期）；
            // 本函数是 0.5s 轮询兜底（Postfix 安装失败时仍能跟随，只是有短暂窗口期）。
            try { LocalizedTextBridge.RefreshAll(); } catch (System.Exception) { }
            // 控制力地图图例：文本在 Show() 里整块建，走"重建"路径而非组件（见 ControlMapLegend 注释）
            try { ControlMapLegend.Relocalize(); } catch (System.Exception) { }
            // 【2026-12-07 补】王国面板与信息栏此前没接刷新 ⇒ 切语言后这两块仍是旧语种（实机照片为证）。
            try { KingdomPanelWindow.RefreshAllTexts(); } catch (System.Exception) { }
            try { EconomyMod.UI.CabinetV6Window.RefreshAllTexts(); } catch (System.Exception) { }
            try { Core.RuntimeLog.Log("[语言] 检测到游戏语言变化 ⇒ 已刷新全部界面文案"); } catch (System.Exception) { }
            // 时代/法典/富国强兵特质的名称与描述是写进**游戏本地化表**的，必须按新语言重灌，
            // 否则切语言后特质提示框仍是旧语言（见 EconomyModMain.RefreshTraitLocale）。
            try { EconomyModMain.RefreshTraitLocale(); } catch (System.Exception) { }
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
            UnrestConfig.Instance.CycleGiniPeriods = ParseInt(pValue, UnrestConfig.Instance.CycleGiniPeriods, 1, 1000);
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
            UnrestConfig.Instance.BubbleThreshold = ParseFloat(pValue, UnrestConfig.Instance.BubbleThreshold, 1000f, 5000000f);
        }

        public static void OnBoomMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.BoomMaxDuration = ParseInt(pValue, UnrestConfig.Instance.BoomMaxDuration, 2, 5000);
        }

        public static void OnRecessionMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.RecessionMaxDuration = ParseInt(pValue, UnrestConfig.Instance.RecessionMaxDuration, 1, 5000);
        }

        public static void OnDepressionMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.DepressionMaxDuration = ParseInt(pValue, UnrestConfig.Instance.DepressionMaxDuration, 1, 5000);
        }

        public static void OnRecoveryMaxDurationChanged(string pValue)
        {
            UnrestConfig.Instance.RecoveryMaxDuration = ParseInt(pValue, UnrestConfig.Instance.RecoveryMaxDuration, 1, 5000);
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
            UnrestConfig.Instance.EraDurationYears = ParseInt(pValue, UnrestConfig.Instance.EraDurationYears, 1, 5000);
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

        /// <summary>
        /// 【2026-12-10 · 扮演范围】0 = 仅本国 / 1 = 整个帝国。
        /// 钳制区间与 SyncFromModConfig 的 "play_scope" case 逐字一致（0..1），否则「关窗生效 / 进世界失效」。
        /// </summary>
        public static void OnPlayScopeChanged(string pValue)
        {
            try
            {
                var u = UnrestConfig.Instance;
                if (u == null) return;
                u.PlayScope = ParseInt(pValue, u.PlayScope, 0, 1);
            }
            catch (System.Exception e) { LogCallbackFail("play_scope", e); }
        }

        public static void OnTreasuryIncomeRatioChanged(string pValue)
        {
            UnrestConfig.Instance.TreasuryIncomeRatio = ParseInt(pValue, UnrestConfig.Instance.TreasuryIncomeRatio, 1, 20);
        }

        public static void OnPolicySlotsChanged(string pValue)
        {
            UnrestConfig.Instance.PolicySlots = ParseInt(pValue, UnrestConfig.Instance.PolicySlots, 1, 5);
        }


        /// <summary>【1-C】快捷键默认值（必须与 default_config.json 的 TextVal 一致）。</summary>
        internal const string DefaultNationClaimHotkey = "K";

        /// <summary>
        /// 【1-C】本次启动是否发生过"旧配置 G → K"的迁移 —— 由 <see cref="EconomyModMain"/> 首帧读一次，
        /// 给玩家弹一次 toast（配置回调可能在主菜单就跑到，那时不该弹横幅）。
        /// </summary>
        internal static bool HotkeyMigratedFromLegacy { get; set; }

        /// <summary>
        /// 【1-C】认领/内阁快捷键：**校验** KeyCode 名 + **挡掉与原版 control_unit 冲突的 G** + 迁移旧默认值。
        ///
        /// 旧实现只做 Trim + ToUpperInvariant ⇒ 玩家填 `"Space"`（合法）之外的任何胡写
        /// （如 `"3D"`、`"123"`）都会被存进配置；随后 `Enum.TryParse` 失败 ⇒ 热键**静默消失**，
        /// 界面上没有任何"你填的键无效"的反馈。
        /// 现在：非法键名**保留旧值**并记日志；`G` 视为旧默认值，自动迁到 <see cref="DefaultNationClaimHotkey"/>。
        /// </summary>
        public static void OnNationClaimHotkeyChanged(string pValue)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null) return;

            var v = (pValue ?? "").Trim();

            // 空 = 玩家主动禁用（保留原语义）
            if (v.Length == 0) { cfg.NationClaimHotkey = ""; return; }

            // 单字母统一大写（配置回显稳定）；F1 / Space / KeypadPlus / Mouse3 之类保持原样
            string canon = v.Length == 1 ? v.ToUpperInvariant() : v;

            var key = UnityEngine.KeyCode.None;
            bool isNumeric = canon.Length > 0 && canon[0] >= '0' && canon[0] <= '9';
            // Enum.TryParse 会把 "123" 解析成数值形（未定义的 KeyCode）⇒ 必须再 IsDefined 一次
            bool ok = !isNumeric
                      && System.Enum.TryParse<UnityEngine.KeyCode>(canon, true, out key)
                      && System.Enum.IsDefined(typeof(UnityEngine.KeyCode), key)
                      && key != UnityEngine.KeyCode.None;

            if (!ok)
            {
                // 非法键名：**保留旧值**，不让玩家"一保存就把热键弄没"
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 快捷键 \"" + v +
                    "\" 不是合法的 Unity KeyCode 名，已保留原值 \"" + cfg.NationClaimHotkey + "\"");
                return;
            }

            // 【1-C】旧默认值 G 的迁移：719 原版 control_unit = G ⇒ 按 G 会顺带进"操控单位"
            if (key == UnityEngine.KeyCode.G)
            {
                HotkeyMigratedFromLegacy = true;
                cfg.NationClaimHotkey = DefaultNationClaimHotkey;
                UnityEngine.Debug.Log("[ClassicalEconomics] 快捷键由旧值 G 自动迁到 " + DefaultNationClaimHotkey +
                    "（G 与原版 control_unit 冲突）");
                return;
            }

            cfg.NationClaimHotkey = canon;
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
        public static void OnHoi4LabelScaleChanged(string pValue)
        {
            UnrestConfig.Instance.Hoi4LabelScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelScale, 0.5f, 8.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (System.Exception) { }
        }

        public static void OnHoi4LabelCityScaleChanged(string pValue)
        {
            UnrestConfig.Instance.Hoi4LabelCityScale = ParseFloat(pValue, UnrestConfig.Instance.Hoi4LabelCityScale, 0.2f, 4.0f);
            try { Core.Map.Hoi4Labels.ApplyScales(); } catch (System.Exception) { }
        }

        public static void OnUiScaleChanged(string pValue)
        {
            // 【W6】侧栏按新比例重建（EnsureBuilt 内部检测比例变化）
            try { EconomyMod.UI.SideBar.EnsureBuilt(); } catch (System.Exception) { }
            UnrestConfig.Instance.UiScale = ParseFloat(pValue, UnrestConfig.Instance.UiScale, 0.8f, 3.0f);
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
