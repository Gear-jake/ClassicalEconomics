using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using EconomyMod.Services;
using EconomyMod.UI;
using NeoModLoader.api;
using NeoModLoader.api.attributes;
using UnityEngine;

namespace EconomyMod
{
    public class EconomyModMain : BasicMod<EconomyModMain>, IReloadable
    {
        protected override void OnModLoad()
        {
            var startup = new StartupSteps("OnModLoad");
            startup.Step("RuntimeLog", Core.RuntimeLog.Init);
            if (Core.PerfSwitches.On("baseline", false))
            {
                startup.Step("FrameDiagnostics", Core.FrameStallProbe.InstallNativeProbe);
                startup.Skip("GameplayAndUI");
                startup.Report();
                return;
            }
            startup.Step("Compatibility", () => Core.Compat.CompatMode.LogOnce());
            startup.Step("ConfigLocales", Services.EconomyConfigCallbacks.RegisterLocales);
            startup.Step("ConfigSync", Services.EconomyConfigCallbacks.SyncFromModConfig);
            startup.Step("EraTraits", RegisterEraTraits);
            // 【2026-11-26 用户决定】宗教 / 书籍 / 科技军械 三块整块移除（与其他模组冲突），不再初始化。
            startup.Step("DecisionEvents", () => DecisionEvents.Load());
            startup.Step("TickRunner", () =>
            {
                if (gameObject.GetComponent<EconomyTickRunner>() == null)
                    gameObject.AddComponent<EconomyTickRunner>();
            });
            startup.Step("History", HistoryService.ClearHistory);
            startup.Step("UI", EconomyUI.Initialize);
            startup.Report();
        }

        /// <summary>
        /// NML 热重载：模组列表点击重载按钮后调用（需 NML editor 模式）。
        /// 函数热更新已完成，此处重置经济状态 + 重新同步配置，使修改立即生效。
        /// </summary>
        [Hotfixable]
        public void Reload()
        {
            if (gameObject.GetComponent<EconomyTickRunner>() == null) return; // 启动基线须重启切换。
            Debug.Log("[ClassicalEconomics] === 开始热重载 ===");
            // 重置全部经济引擎状态（新代码从干净状态运行）
            ResetAllEngines();
            // 重新同步配置（可能修改了默认值）
            Services.EconomyConfigCallbacks.SyncFromModConfig();
            // 刷新 UI
            EconomyUI.RefreshOverview(refreshCabinet: true);
            Debug.Log("[ClassicalEconomics] === 热重载完成 ===");
        }

        /// <summary>重置全部经济引擎状态（热重载 / 新地图共用序列）。
        /// internal：由 NationSave.LoadWorldReady（新世界锚点）调用。</summary>
        internal static void ResetAllEngines()
        {
            Core.Telemetry.EconomyObservation.Reset();
            TradeSimulationWorker.Reset();
            EconomyEngine.ResetCycle();
            EconomyCycleModulator.Reset();
            SocialCrisisEngine.Reset();
            EraEngine.Reset();
            UnrestEngine.Reset();   // M7：清空震荡状态与收复战争跟踪
            PolicyEngine.Reset();   // M7：清空改革冷却
            KingdomMonitorEngine.Reset();
            InheritanceEngine.Reset();
            DisasterEngine.Reset();
            PopulationEngine.Reset();
            SpendingEngine.Reset();
            NationEngine.Reset(); // 中央银行家：清空国家绑定/金库/政策（新地图从零开始）
            RulerEngine.Reset(); // 统治者性格：清画像缓存（原版数据自持久化）
            NationPowerEngine.Reset(); // 富国强兵：清空档位与国民特质
            Core.Trust.TrustEngine.Reset(); // 信任度：清信任/王命/年度观察窗口（否则换图后王命与连续盈余会残留）
            HistoryService.ClearHistory();
            EventStreamService.Clear();
            DecisionEvents.Reset(); // 抉择事件：清空挂起/冷却（事件定义保留）
            Core.Treasury.AnnualEconomy.Reset(); // 【R0】经济重构年度状态：金库流水缓存 + 每城扩展表（新地图从零开始）
            Core.NewSystems.AnnualDispatcher.Reset(); // 【Wave5 接缝】新系统调度器 + 六个模块空壳的年度状态（新地图从零开始）
            // 【P7】新地图/读档：丢掉未执行的年度快照 UI 待办，并把 HUD 内容版本判脏（换世界后版本号可能撞值）
            _pendingSnapshotUiStep = SnapshotUiStepIdle;
            EconomyUI.InvalidateHudContent();
        }

        /// <summary>
        /// 年度收尾完成钩子（AnnualPipeline 最后一个阶段调用）：
        /// 全部经济阶段完成后才执行周期日志 + 写快照（快照时机不变量）。UI 重建不在本帧做，
        /// 排到下一帧的 <see cref="FlushSnapshotUi"/>（数据先落、UI 后建，两段由一个显式待办标志串接）。
        /// </summary>
        public static void WriteCycleSnapshot(int year)
        {
            // 周期/王国检测日志：默认关闭，需在配置页开启 LogToWorldLog
            bool logOut = UnrestConfig.Instance.LogToWorldLog;
            if (logOut)
            {
                Debug.Log($"[ClassicalEconomics] 周期#{EconomyEngine.CycleIndex} " +
                          $"财富={EconomyEngine.GlobalGDP:F0} " +
                          $"人均={EconomyEngine.AvgWealth:F2} " +
                          $"Actor={EconomyEngine.AliveActorCount} " +
                          $"贫富差距={EconomyEngine.GiniCoefficient:F2}");

                var topKingdoms = EconomyEngine.TopKingdoms(3);
                foreach (var k in topKingdoms)
                {
                    Debug.Log($"[ClassicalEconomics]   王国<{k.KingdomName}> 财富={k.GDP} 人均={k.AvgWealth:F2} 贫富差距={k.GiniCoefficient:F2}");
                }
            }

            var snapshot = new EconomySnapshot
            {
                CycleIndex = EconomyEngine.CycleIndex,
                GameYear = year,
                GlobalGDP = (long)EconomyEngine.GlobalGDP,
                AvgWealth = EconomyEngine.AvgWealth,
                AliveActorCount = EconomyEngine.AliveActorCount,
                GiniCoefficient = EconomyEngine.GiniCoefficient,
                Phase = (int)EconomyCycleModulator.CurrentPhase,
                TotalProduction = EconomyEngine.TotalProduction,
                PriceIndex = EconomyCycleModulator.CurrentCPI
            };
            snapshot.Kingdoms = new List<KingdomStats>(EconomyEngine.KingdomStats.Values);
            HistoryService.AppendSnapshot(snapshot);
            // 【2026-10-26 · 财政走势】年度采样：把外交大修的十类钱流折叠成四条净值存进我们自己的历史。
            // 幂等键是年份（服务层内部早退），所以这里重复进入也不会一年采两次；无外交大修时整段是 no-op。
            try { FlowTrendService.SampleYear(year); } catch (System.Exception) { }
            Core.Telemetry.EconomyObservation.OnSnapshot(year);
            // 【W4·instrumentation】UI 年度重建的计时（阶段名 UI.Snapshot）随重建一起搬到了 FlushSnapshotUi：
            //   名字不变（SubStagesMs 仍按同一个名字看到这块耗时），只是落到数据帧的下一帧。
            // 【P7 · 2026-12-02】**两段式第一段：本帧只做数据快照**。下面的 UI 重建（HUD 整包 + 抉择弹窗 +
            //   事件窗/抉择窗的年度重建）整段搬到下一帧的 FlushSnapshotUi()，逐帧推进。
            //   串接靠一个显式待办标志：它只在"数据已提交"（AppendSnapshot / SampleYear / OnSnapshot 之后）
            //   才置位 ⇒ 不可能早于数据；Snapshot 阶段每年只跑到一次、只在这里置位 ⇒ 不丢；
            //   FlushSnapshotUi 先取步再清零 ⇒ 不重。
            _pendingSnapshotUiStep = SnapshotUiStepHud;
        }

        // ===== 【P7 · 2026-12-02】年度快照 / UI 重建两段式 =====
        // 第一段（Snapshot 阶段，本帧）：只落数据（Stats 列表 / SampleYear / proj / HistoryService）。
        // 第二段（后续帧，FlushSnapshotUi）：整包 UI 重建，每帧只做一格。
        private const int SnapshotUiStepIdle = 0;
        private const int SnapshotUiStepHud  = 1;   // 下一帧：HUD 整包重建 + 抉择弹窗
        private const int SnapshotUiStepRest = 2;   // 再下一帧：事件窗 / 抉择窗的年度重建
        private static int _pendingSnapshotUiStep = SnapshotUiStepIdle;

        /// <summary>
        /// 年度快照的第二段：数据已在 Snapshot 阶段提交，这里逐帧推进 UI 重建（每帧一格）。
        /// 无待办时只把"内容版本变了"的 HUD 追平 —— 版本没变就是零重建
        /// （大地图熔断分支每秒调用这条路径时，不再无数据也全量重造整包内容）。
        /// </summary>
        internal static void FlushSnapshotUi()
        {
            int step = _pendingSnapshotUiStep;
            if (step == SnapshotUiStepIdle)
            {
                EconomyUI.RefreshOverviewIfStale();
                return;
            }
            // 先取步再清零：执行中途异常也只会少做一格，不会重复做（"不重"）。
            _pendingSnapshotUiStep = SnapshotUiStepIdle;
            long subUi = PerfCounters.BeginSub();
            try
            {
                if (step == SnapshotUiStepHud)
                {
                    EconomyUI.RefreshOverview(refreshCabinet: true);
                    // 抉择事件：Events 阶段排队的弹窗延后到快照尾（管线中途不造 UI）
                    if (DecisionEvents.PopupQueued)
                    {
                        DecisionEvents.ClearPopupQueued();
                        UI.EventChoiceWindow.Instance?.ShowPending();
                    }
                    // 事件窗/抉择窗的年度重建留给下一帧：不把这一整包重新并回同一帧
                    _pendingSnapshotUiStep = SnapshotUiStepRest;
                }
                else
                {
                    // 事件窗年度重建：常开窗口每个游戏年最多重建一次（打开时与用户操作另有触发）
                    UI.EventWindow.Instance?.OnYearBoundary();
                    // 抉择小窗年度倒计时刷新：挂起事件"剩余 X 年"逐年递减（可见且有待决才重建）
                    UI.EventChoiceWindow.Instance?.OnYearBoundary();
                }
            }
            finally
            {
                PerfCounters.EndSub("UI.Snapshot", subUi);
            }
        }

        // ===== 时代事件国民特质注册（EraEngine 国民加成用，替换原 cultural_awakening）=====
        // 注册方式参照社区标准模组（如 avbsMedalTraits）：
        // 1) 先注册特质分组 trait_group；2) 每个特质配独立图标（GameResources/ui/Icons/*.png，
        //    path_icon 指向真实存在的资源）；3) base_stats 用 new BaseStats() + 索引器（等价 set()）；
        // 4) 只 AssetManager.traits.add，不调用 unlock()（避免进度系统副作用）。

        private static void RegisterEraTraits()
        {
            try
            {
                AssetManager.trait_groups.add(new ActorTraitGroupAsset
                {
                    id = "ClassicalEra",
                    name = "trait_group_classical_era",
                    color = "#D4AF37"
                });
                // 分组名/特质名/描述都要注册进游戏本地化表（LocalizedTextManager），
                // 否则游戏按 id 显示占位符。add 写入当前语言表，随游戏语言注册对应文本。
                // 注意：LocalizedTextManager.instance 可能尚未初始化（模组加载早期），
                // 必须判空 + 整体 try-catch，否则 NRE 会直接炸掉 OnModLoad 导致游戏崩溃。
                if (LocalizedTextManager.instance != null)
                {
                    LocalizedTextManager.add("trait_group_classical_era",
                        Services.LocalizationService.Get("era_name"), true, "ClassicalEconomics", false);
                }

                // 【2026-10-19 六语本地化】原来这里是 `if (IsChinese) {…中文…} else {…英文…}`
                // 两条硬编码分支 —— 于是繁中/日/俄/德四种语言的玩家看到的都是**英文**特质名
                // （而 mod 的 locale 里其实都有对应翻译）。现在改成**传 locale 键**，
                // 由 RegisterTrait 按当前语言取词，六语统一走语言包。
                // 键名 = 特质 id / id + "_info"，与下面写进游戏本地化表的键**同键**，
                // 便于切语言时按 id 直接重灌（见 RefreshTraitLocale）。
                RegisterTrait(Core.EraEngine.ActorTraitGolden,   "ui/Icons/iconResGold",    30f, 0f, 0f, 10, "trait_golden_age", "trait_golden_age_info");
                RegisterTrait(Core.EraEngine.ActorTraitRevival,  "ui/Icons/iconKnowledge",   35f, 10f, 0f, 10, "trait_revival", "trait_revival_info");
                RegisterTrait(Core.EraEngine.ActorTraitFlourish, "ui/Icons/iconResPie",  20f, 5f, 5f, 0, "trait_flourishing", "trait_flourishing_info");
                RegisterTrait(Core.EraEngine.ActorTraitCollapse, "ui/Icons/iconSkulls",  -15f, 30f, 20f, 0, "trait_collapse", "trait_collapse_info");
                // 【W3-A 2026-11-12】四条法典国民特质（LawTraitEdu/Welfare/Mil/Austerity）随法典系统删除。
                RegisterTrait(Core.NationPowerEngine.TraitTier1, "ui/Icons/iconHumans", 0f, 25f, 15f, 0, "nat_power_1", "nat_power_1_info");
                RegisterTrait(Core.NationPowerEngine.TraitTier2, "ui/Icons/iconLeaders", 0f, 50f, 30f, 0, "nat_power_2", "nat_power_2_info");
                RegisterTrait(Core.NationPowerEngine.TraitTier3, "ui/Icons/iconKingdom",   0f, 90f, 55f, 0, "nat_power_3", "nat_power_3_info");
                // 【2026-11-26】科技兵种特质已移除（科技树整块删除）。
            }
            catch (System.Exception e)
            {
                // 注册失败仅记录日志，绝不让模组加载崩溃
                Debug.LogWarning("[ClassicalEconomics] 时代特质注册异常: " + e);
            }
        }

        /// <summary>
        /// 【2026-10-19】切语言后按**当前语言**重灌"时代 / 法典 / 富国强兵"特质的名称与描述。
        /// 特质名/描述是写进**游戏本地化表**（`LocalizedTextManager.add`）的，而游戏切语言时
        /// 只会重读它自己那份表 ⇒ 不重灌的话玩家换了语言、特质提示框还是旧语言。
        /// 按 `group_id == "ClassicalEra"` 遍历（不重复维护一张表），键就是 `special_locale_id`
        /// 与 `special_locale_description`，与语言包同键。
        /// </summary>
        internal static void RefreshTraitLocale()
        {
            try
            {
                var list = AssetManager.traits != null ? AssetManager.traits.list : null;
                if (list == null || LocalizedTextManager.instance == null) return;
                int n = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    if (t == null || t.group_id != "ClassicalEra") continue;
                    if (!string.IsNullOrEmpty(t.special_locale_id))
                    {
                        LocalizedTextManager.add(t.special_locale_id,
                            Services.LocalizationService.Get(t.special_locale_id), true, "ClassicalEconomics", false);
                        n++;
                    }
                    if (!string.IsNullOrEmpty(t.special_locale_description))
                    {
                        LocalizedTextManager.add(t.special_locale_description,
                            Services.LocalizationService.Get(t.special_locale_description), true, "ClassicalEconomics", false);
                    }
                }
                if (n > 0)
                {
                    LocalizedTextManager.add("trait_group_classical_era",
                        Services.LocalizationService.Get("era_name"), true, "ClassicalEconomics", false);
                    try { NeoModLoader.General.LM.ApplyLocale(false); } catch (System.Exception) { }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 特质本地化重灌失败（不影响功能）: " + e.Message);
            }
        }

        /// <summary>是否中文游戏语言（WorldBox 语言 id 含 zh/cn）。</summary>
        private static bool IsChinese
        {
            get
            {
                try
                {
                    var lang = LocalizedTextManager.current_language;
                    if (lang != null && !string.IsNullOrEmpty(lang.id))
                    {
                        string id = lang.id.ToLowerInvariant();
                        return id.Contains("zh") || id.Contains("cn");
                    }
                }
                catch (System.Exception) { }
                return true; // 取不到时默认中文
            }
        }

        private static void RegisterTrait(string id, string iconPath,
            float happiness, float damage, float armor, int rateBirth,
            string displayName, string description)
        {
            try
            {
                var t = new ActorTrait
                {
                    id = id,
                    group_id = "ClassicalEra",
                    // 图标路径指向模组 GameResources/ui/Icons/ 下的真实 PNG。
                    // 必须有效：Actor 说话/展示特质时调用 trait.getSprite() →
                    // SpriteTextureLoader.getSprite(path_icon)，path_icon 为 null 会触发
                    // Dictionary 空键 ArgumentNullException，每次社交行为反复崩溃。
                    path_icon = iconPath,
                    rate_birth = rateBirth,
                    rate_inherit = 0,
                    needs_to_be_explored = false,
                    unlocked_with_achievement = false,
                    // 名称/描述走游戏本地化表：has_localized_id=true 后 getLocaleID()
                    // 返回 special_locale_id；has_description_1=true 后 getDescriptionID()
                    // 返回 special_locale_description。文本由下方 add() 注册。
                    has_localized_id = true,
                    special_locale_id = id,
                    has_description_1 = true,
                    special_locale_description = id + "_info"
                };
                if (t.base_stats == null) t.base_stats = new BaseStats();
                if (happiness != 0f) t.base_stats["happiness"] = happiness;
                if (damage != 0f) t.base_stats["damage"] = damage;
                if (armor != 0f) t.base_stats["armor"] = armor;
                // 注册名称与描述文本（replace=true 覆盖旧值；key 无空格，Underscore 不影响）
                // 【2026-10-19】两个入参现在是**locale 键**（见调用点），按当前语言取词 —— 六语统一。
                LocalizedTextManager.add(id, Services.LocalizationService.Get(displayName), true, "ClassicalEconomics", false);
                LocalizedTextManager.add(id + "_info", Services.LocalizationService.Get(description), true, "ClassicalEconomics", false);
                AssetManager.traits.add(t);
                Debug.Log("[ClassicalEconomics] 时代特质已注册: " + id);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[ClassicalEconomics] 时代特质注册失败 (" + id + "): " + ex.Message);
            }
        }

        // ===== 反射访问游戏真实年份 =====
        private static System.Reflection.FieldInfo _mapStatsField;
        private static System.Reflection.MethodInfo _getYearMethod;
        private static bool _reflectionReady;
        // 【2026-12-05 审查】Civ 数据桥的补探窗口（前 60 秒每 2 秒一次）
        private static float _civProbeDeadline = -1f;
        private static float _civProbeNextAt;

        /// <summary>
        /// 通过反射读取 MapBox.map_stats.get_year() 获取真实游戏年份（Int32）。
        /// map_stats 为 internal 字段，编译期不可见，故用反射。
        /// </summary>
        public static int GetCurrentGameYear()
        {
            if (!_reflectionReady)
            {
                try
                {
                    _mapStatsField = typeof(MapBox).GetField("map_stats",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (_mapStatsField != null)
                    {
                        _getYearMethod = _mapStatsField.FieldType.GetMethod("get_year",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
                    }
                    _reflectionReady = true;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[ClassicalEconomics] 年份反射初始化失败: {e.Message}");
                    _reflectionReady = true;
                }
            }

            try
            {
                if (_mapStatsField != null && _getYearMethod != null)
                {
                    var ms = _mapStatsField.GetValue(MapBox.instance);
                    if (ms != null)
                    {
                        return (int)_getYearMethod.Invoke(ms, null);
                    }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[ClassicalEconomics] 获取年份失败: {e.Message}");
            }
            return 0;
        }

        /// <summary>
        /// 手动采集（工具按钮触发）：同步计算并立即刷新，不等后台线程。
        /// </summary>
        public static void ManualCollect()
        {
            try
            {
                // 在途周期/分帧收尾存在时跳过同步计算（否则 _generation++ 会作废在途年度周期，S2 防护）
                if (!TradeSimulationWorker.IsBusy() && !AnnualPipeline.IsSettling)
                {
                    DataCollector.Collect(postCycle: false);              // 采集纯数据（含年度副作用，不投后台）
                    TradeSimulationWorker.ComputeAndConsumeSync();        // 同步计算并发布（推进周期号）
                    DataCollector.ApplyWealthTax();
                }
                EconomyUI.RefreshOverview(refreshCabinet: true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 手动采集失败: " + e.Message);
            }
        }

        /// <summary>
        /// 实时轻量刷新（配置开启时按秒调用）：
        /// 跳过工资/富豪税等年度副作用（applySideEffects=false），也不推进周期号（advanceCycle=false），
        /// 只重算统计并刷新 HUD，让经济面板数据"活"起来，不影响年度周期节奏。
        /// </summary>
        /// <summary>
        /// 实时轻量刷新（配置开启时按秒调用）——【W4.4 异步化】
        ///
        /// 原实现：主线程同步做完整统计计算（含 O(N log N) 基尼排序），每 5 秒卡一次。
        /// 现实现：主线程只采集（读 Unity 对象 → 纯数据），统计交后台线程；
        /// 返回 true 表示已异步提交，由 EconomyTickRunner 在后续帧 TryConsume 后**只刷 UI**。
        ///
        /// 与年度路径严格解耦：不推进周期号、不触发 FinishCycle/AnnualPipeline。
        /// </summary>
        /// <returns>是否已提交后台计算（false = 熔断 / 在途 / 未提交）。</returns>
        public static bool RealTimeRefresh()
        {
            // 熔断：较大地图时跳过实时全量重算（采集本身仍是 O(N)）。
            // 阈值默认 2000（实测 5000 人口已出现可感卡顿，2000 更稳），并纳入配置 real_time_refresh_threshold。
            var cfg = UnrestConfig.Instance;
            var aliveList = World.world != null && World.world.units != null
                ? World.world.units.units_only_alive : null;
            if (aliveList != null && aliveList.Count >= cfg.RealTimeRefreshThreshold)
            {
                EconomyUI.RefreshOverviewIfStale(); // 仅刷新UI，不重算（内阁不参与每秒重建）；内容没变则零重建
                return false;
            }
            // 在途周期/分帧收尾存在时跳过（避免与年度周期抢同一个 worker 槽位；S2 防护）
            if (TradeSimulationWorker.IsBusy() || AnnualPipeline.IsSettling) return false;
            // 主线程只采集；单次处理上限由 real_time_refresh_budget 预算约束
            DataCollector.Collect(applySideEffects: false, postCycle: false, maxUnits: cfg.RealTimeRefreshBudget);
            // 异步提交且**不推进周期号**：计算在后台线程完成，主线程不再阻塞。
            // 【名牌 GDP】实时刷新可能是**预算截断的部分采集**，把"完整性"随周期带过去 ——
            // 截断周期算出的城市 GDP 是残缺的，发布侧会整批拒绝（见 NameplateGdp.CityGdpLedger）。
            return TradeSimulationWorker.PostCycle(advanceCycle: false, complete: DataCollector.LastCollectComplete);
        }

        /// <summary>
        /// 基于游戏年份的采集周期驱动器。
        /// 年份（map_stats.get_year()）变更时触发一次采集（主线程仅采集纯数据，
        /// 统计在后台线程计算），结果就绪后消费并执行周期收尾。
        /// </summary>

        /// <summary>
        /// 读档恢复完成事件：NationSave.LoadPostfix 在恢复历史/事件流/法典后触发；
        /// 年份驱动器订阅它把年份基线对齐，防止 Tick 把"读档年份小于上一局年份"
        /// 误判为新地图而 ResetAllEngines 清掉刚恢复的状态。
        /// </summary>
        public static System.Action OnSaveLoaded;

        private class EconomyTickRunner : MonoBehaviour
        {
            private int _lastCollectedYear = -1;
            private int _lastQuarterYear = -1; // 最近已触发季度检测的年份（跨年重置季度序号）
            private float _yearCheckTimer;   // 反射读取年份的节流计时（年份粒度为年，无需每帧）

            /// <summary>读档恢复后对齐年份基线（订阅 OnSaveLoaded；读档年份可能首帧仍为 0/1）。
            /// 仅年份已就绪（&gt;1）时覆盖：未就绪的 0/1 不覆盖，让年份回退分支的世界 ID
            /// 判定兜住，避免把读档误判成"新地图"而清掉刚恢复的历史。</summary>
            private void AlignYearAfterLoad()
            {
                try
                {
                    int y = EconomyModMain.GetCurrentGameYear();
                    if (y > 1) _lastCollectedYear = y;
                }
                catch (System.Exception) { }
            }
            private float _realtimeTimer;    // 实时刷新节流计时（配置开启时按秒轻量刷新 HUD 数据）

            /// <summary>【性能】实时刷新间隔的下限（秒）：防止配置过小把主线程打满。</summary>
            private const float MinRealTimeInterval = 1f;

            /// <summary>【性能】每多少单位让实时刷新间隔 +1 秒（全量扫描随规模线性变贵）。</summary>
            private const float SecondsPerRefreshUnit = 0.0025f;
            private bool _cyclePending;      // 后台统计进行中/待消费（年度周期）
            private bool _rtCyclePending;    // 【W4.4】实时刷新周期在途（与年度解耦，只刷 UI 不跑收尾）
            private int _pendingYear = -1;   // 提交周期对应的游戏年份，避免后台耗时跨年后错标快照
            private bool _optimeGuardChecked; // 首帧执行一次 Optime 兼容兜底安装
            private bool _worldReferencesCleared;
            private bool _hudDefaultShown;   // 【§6.6】进入世界后默认展开 HUD（只做一次）
            // 快捷键解析缓存：配置字符串每帧不变，避免每帧 Enum.TryParse 字符串解析
            private static string _cachedHotkeyName;
            private static UnityEngine.KeyCode _cachedHotkey;
            private static bool _cachedHotkeyValid;
            /// <summary>【1-C】G→K 迁移提示只弹一次。</summary>
            private static bool _hotkeyMigrationNotified;

            private void OnApplicationQuit() => Core.Telemetry.EconomyObservation.Reset();

            private void Update()
            {
                long stamp = Core.FrameStallProbe.Begin();
                try { RunFrame(); }
                finally { Core.FrameStallProbe.End(stamp, 0); }
            }

            private void RunFrame()
            {
                PerfCounters.SampleFrame(Time.deltaTime);
                // 【P7】年度快照的 UI 重建在"数据帧的下一帧"这里执行（放在管线推进之前，
                //   保证同一帧内不会被提前消费 —— 这是"不早于数据"的帧序保证）。
                try { FlushSnapshotUi(); } catch (System.Exception) { }
                Core.Telemetry.EconomyObservation.Tick();
                long labelStamp = Core.FrameStallProbe.Begin();
                try { Core.Map.Hoi4Labels.Poll(); }
                finally { Core.FrameStallProbe.End(labelStamp, 2); }
            // 【W4.8】把年度消费批次按每帧小预算续做（消掉"单年 Spending.Apply 1005ms"的卡顿）
            try { Core.SpendingEngine.TickFrame(); } catch (System.Exception) { }
            // 【W4②(b)】阶层分类批次跨帧续做（年度入口只启动，约 900 单位/帧）。
            //   Update 里不许抛 ⇒ 必须 try/catch；未启动批次时方法内部第一行就返回。
            if (Core.PerfSwitches.On("estates")) { try { Core.Estates.EstateClassifier.TickFrame(); } catch (System.Exception) { } }
            // 【道路连接 · 兜底建路】照抄 Frontiers 的 tick 驱动：内部自带节流（PlanEvery/Relay/每次≤6格），
            //   绝大多数帧在第一步时间戳比较处早退；检测到 Frontiers 时整套不跑（RoadBuilder.Tick 第一行）。
            if (Core.PerfSwitches.On("road")) { try { Core.Control.RoadBuilder.Tick(); } catch (System.Exception) { } }
                // 【性能诊断】测量模组自身一帧的主线程耗时 —— 直接回答"卡顿是不是模组造成的"。
                // 诊断关闭时只多一次布尔判断；开启时开销仅两次 Stopwatch 读数。
                if (!PerfCounters.IsEnabled)
                {
                    UpdateCore();
                    return;
                }
                long modFrameStart = System.Diagnostics.Stopwatch.GetTimestamp();
                try { UpdateCore(); }
                finally { PerfCounters.SampleModFrame(PerfCounters.ElapsedMsPrecise(modFrameStart)); }
            }

            // 【2026-11-20 诊断】把我们自己的每帧开销量出来：卡顿到底是不是模组造成的。
            private static double _coreMsSum;
            private static int _coreFrames;
            private static float _coreLogAt;

            private void UpdateCore()
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                // 【2026-11-20 修死锁】A/B 驱动放这里（UpdateCoreInner 之外）：
                // 否则 updatecore=0 阶段会把它一起关掉，永远停在「全关」。
                try { Core.PerfAutoProbe.Drive(); } catch (System.Exception) { }
                // 【2026-11-20 性能】每帧主逻辑按 cadence 降频（perf.txt: corecadence=2 表示每 2 帧跑一次）。
                // 面板打开或刚进世界时强制每帧跑，避免交互迟钝。
                int cadence = Core.PerfSwitches.Int("corecadence", 2);
                if (cadence > 1 && (Time.frameCount % cadence) != 0)
                {
                    return;
                }
                if (!Core.PerfSwitches.On("fpslog", false))
                {
                    _coreMsSum = 0; _coreFrames = 0;
                    UpdateCoreInner();
                    return;
                }
                try { UpdateCoreInner(); }
                finally
                {
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    _coreMsSum += ms;
                    _coreFrames++;
                    if (UnityEngine.Time.unscaledTime >= _coreLogAt)
                    {
                        _coreLogAt = UnityEngine.Time.unscaledTime + 5f;
                        try
                        {
                            double avg = _coreFrames > 0 ? _coreMsSum / _coreFrames : 0;
                            float fps = 1f / Mathf.Max(0.0001f, UnityEngine.Time.unscaledDeltaTime);
                            Core.RuntimeLog.Log("性能：FPS≈" + fps.ToString("F0") + " 模组每帧≈" + avg.ToString("F2") + "ms（" + _coreFrames + " 帧样本）");
                        }
                        catch (System.Exception) { }
                        _coreMsSum = 0; _coreFrames = 0;
                    }
                }
            }

            private void UpdateCoreInner()
            {
                if (!Core.PerfSwitches.On("updatecore")) return;   // perf.txt: updatecore=0 → 整个每帧逻辑跳过
                // Optime 兼容兜底：首帧安装（此时所有模组已加载，能可靠检测到 Optime）
                if (!_optimeGuardChecked)
                {
                    _optimeGuardChecked = true;
                    OnSaveLoaded += AlignYearAfterLoad; // 读档恢复后对齐年份基线（防误判新地图清历史）
                    // 【W3】4 处补丁统一由 PatchInstaller 安装（一处登记/安装/报告，清单见 docs/patches.md）
                    PatchInstaller.InstallAll();
        // 【2026-11-29】商队独立生物：注册资产 + 无头补丁（帧里没有 *_head.png）
        try { Core.Trade.CaravanCreature.Init(); } catch (System.Exception) { }
        // 【B1 · 2026-12-02】科技军械复活：注册 7 种火器（表驱动）+ 7 件护甲。
        //   注册与发放分开：TechEnabled 开就注册（默认开），真正配发另看 TechArmoryEnabled（2026-12-02 起默认开）。
        // 科技线已下线（TechEnabled=false）：火器/护甲不注册，枪口火光也不会挂
        // 【2026-11-30 架构①】外部模组 adapter 注册 + 探测（能力查询唯一边界）
        try
        {
            Core.Compat.ExternalMods.Register(new Core.Compat.DibaAdapter());
            Core.Compat.ExternalMods.Register(new Core.Compat.DiploOverhaulAdapter());
            Core.Compat.ExternalMods.ProbeAll();
            Core.RuntimeLog.Log("[兼容] 外部模组：" + Core.Compat.ExternalMods.HealthLine());
            // 【2026-12-05 审查·H-1】把「外部模组在场」的唯一口径注入审计，避免两套探测器结论不一致。
            try
            {
                Core.Treasury.AnnualAudit.ExternalProbe = () =>
                    Core.Compat.ModFlags.CombatGods || Core.Compat.ModFlags.ModernWar
                    || Core.Compat.ModFlags.Civilizations || Core.Compat.ModFlags.Empirecraft
                    || Core.Compat.ModFlags.Diplomacy || Core.Compat.ModFlags.Aw3;
            }
            catch (System.Exception) { }
            // 【2026-12-12 · 冲突裁决】外交双国库：审计只加一行标注，**不合并结算**（理由见 docs/兼容/外交国库口径.md）。
            try { Core.Treasury.AnnualAudit.DiplomacyProbe = () => Core.Compat.ModFlags.Diplomacy; }
            catch (System.Exception) { }
            Core.RuntimeLog.Log("[兼容] 在场判定：" + Core.Compat.ModFlags.Line());
            Core.RuntimeLog.Log("[兼容] 在场证据：" + Core.Compat.ModFlags.Evidence());
            if (Core.Compat.ModFlags.Worldfall) { try { Core.Compat.WfHud.Ensure(); } catch (System.Exception) { } }
            // 【2026-12-05 代码审查·High】Civ 数据桥原来只在启动探一次：源码模组加载早，但
            //   Civ 若晚于我们加载，那一次就会永久判成「未接入」（与 ModFlags 修过的漏检同类）。
            //   这里在前 60 秒内每 2 秒补探一次，之后彻底停手（正常情况首轮就命中，后续只是空转）。
            try
            {
                float nowSec = UnityEngine.Time.unscaledTime;
                if (_civProbeDeadline < 0f) _civProbeDeadline = nowSec + 60f;
                if (nowSec < _civProbeDeadline && nowSec >= _civProbeNextAt)
                {
                    _civProbeNextAt = nowSec + 2f;
                    Core.Compat.CivMetrics.ProbeNow();
                    // 【2026-12-07】原版军队窗口「列装」注入：NML 不保证触发 RuntimeInitializeOnLoadMethod，启动显式装一次。
                    Core.ArmyWindowIntegration.TryInstall();
                }
            }
            catch (System.Exception) { }
        }
        catch (System.Exception) { }

        // 【2026-11-30 架构②】补丁全部登记进注册表，统一安装并输出健康表
        // 补丁统一由 Core.PatchInstaller 安装（一张表、一份健康报告）；
        // 这里只把它的最终健康表打出来，供排查"某条补丁没装上"。
        try { Core.RuntimeLog.Log("[补丁] " + Core.Patches.PatchRegistry.HealthLine()); } catch (System.Exception) { }
        // 【2026-11-30 规范审查】新加的静态状态必须进重置序列，否则换世界残留
        try { Core.Nation.LawEngine.Reset(); } catch (System.Exception) { }
        // 【架构④】行渲染提供者登记（城市名册已从面板搬出）
        try { UI.RowsProviders.Register(new UI.CitiesRowsProvider()); } catch (System.Exception) { }
        // 【架构④】外框皮肤登记（默认=现有铜带，行为不变）
        try { UI.FrameSkins.Register(UI.BronzeFrameSkin.Instance, true); } catch (System.Exception) { }
        // 【架构④】国土渲染器登记（面板只依赖 ITerritoryRenderer）
        try { UI.TerritoryRenderers.Register(new UI.HostedTerritoryRenderer(), true); } catch (System.Exception) { }
        // 【架构⑤】存档节登记（envelope 统一版本与迁移）
        try { Core.Save.SaveEnvelope.Register(new Core.Nation.LawEngine.SaveSection()); } catch (System.Exception) { }
        // 【架构⑤】经济增长序列也进 envelope（读档不再丢折线）
        try { Core.Save.SaveEnvelope.Register(new Core.Nation.EconHistory.SaveSection()); } catch (System.Exception) { }
        // 【架构⑤ · 信任度】宰相信任 + 王命也进 envelope（键 rb_trust，节版本 1；不注册等于读档必回 50）
        try { Core.Save.SaveEnvelope.Register(new Core.Trust.TrustEngine.SaveSection()); } catch (System.Exception) { }
        try { Core.Military.BoatLootSweep.Reset(); } catch (System.Exception) { }
        try { Core.Nation.EconHistory.Reset(); } catch (System.Exception) { }
                    Core.FrameStallProbe.InstallNativeProbe();

                    // 【2026-10-25 实机修】启动那行探针写得太早 —— 我们的 `OnModLoad` 早于外交大修
                    //   的程序集加载，于是 `DujMetrics` 首次解析全军覆没，探针/日志里永远停在
                    //   「反射：政策=缺 入法=缺 …」这个**假**状态（实测已踩到，而同一帧稍后
                    //   `PatchArmyLabel` 却能找到 `DiplomacyOverhaul.Visuals`，证明只是时机）。
                    //   这里在**所有模组加载完毕的首帧**强制重探一次，覆盖探针文件并补一行日志。
                    try
                    {
                        Core.Compat.CompatMode.Probe(true);
                        Core.Integration.Integration.Refresh();   // 【兼容架构】按在场模组装配端口并打一行诊断
                        Core.Compat.CompatMode.WriteProbe();
                        Debug.Log("[ClassicalEconomics] " + Core.Compat.CompatMode.BuildLine());
                        // 【2026-10-26】财政走势跟随外交大修的国库窗口：此刻所有模组已加载，挂一次即可
                        try { Core.Compat.DujTreasuryHook.TryBind(); } catch (System.Exception) { }
                    }
                    catch (System.Exception) { }
                }

                // 【§6.6】进入世界后默认展开一次 HUD（此前建好即 SetActive(false) ⇒ 玩家"看不见左侧 HUD"）。
                // 放在这里而不是 OnModLoad：主菜单阶段不该压一层我们自己的面板。
                if (!_hudDefaultShown && World.world != null)
                {
                    _hudDefaultShown = true;
                    try { EconomyHUD.Instance?.ShowDefaultExpanded(); } catch (System.Exception) { }
                }

                // 大地图快捷键（默认 K，可配置）：鼠标悬停国家 → 认领/打开内阁
                // 【1-C 两条修正】
                //   ① 原先是 `if (hotkeyCfg == null) return;` —— 这个 return 在**每帧主流程**里，
                //      一旦配置未就绪就跳出整个 Update，把后面的放置模式 / 继承 / 后台结果消费 /
                //      结算推进 / 内存清理 / 实时刷新**全部跳过**。现在只在块内跳过。
                //   ② 默认值 G→K：719 原版把 G 绑给 control_unit（进"操控单位"）。配置回调没跑到的
                //      旧档在这里做第二道迁移（NML 只在设置窗关闭时回调，不能指望它一定跑过）。
                try
                {
                    var hotkeyCfg = UnrestConfig.Instance;
                    if (hotkeyCfg != null)
                    {
                        string keyName = hotkeyCfg.NationClaimHotkey;
                        if (!string.IsNullOrWhiteSpace(keyName))
                        {
                            // 仅在配置值变化时重新解析，热路径只做一次 ordinal 字符串比较
                            if (!string.Equals(keyName, _cachedHotkeyName, System.StringComparison.Ordinal))
                            {
                                _cachedHotkeyName = keyName;
                                _cachedHotkeyValid = System.Enum.TryParse(keyName, true, out _cachedHotkey)
                                                     && System.Enum.IsDefined(typeof(UnityEngine.KeyCode), _cachedHotkey)
                                                     && _cachedHotkey != UnityEngine.KeyCode.None;

                                // 【1-C】第二道迁移：旧配置里的 G（= 原版 control_unit）就地换成默认 K
                                if (_cachedHotkeyValid && _cachedHotkey == UnityEngine.KeyCode.G)
                                {
                                    _cachedHotkeyName = EconomyConfigCallbacks.DefaultNationClaimHotkey;
                                    _cachedHotkey = UnityEngine.KeyCode.K;
                                    hotkeyCfg.NationClaimHotkey = EconomyConfigCallbacks.DefaultNationClaimHotkey;
                                    EconomyConfigCallbacks.HotkeyMigratedFromLegacy = true;
                                    Debug.Log("[ClassicalEconomics] 快捷键 G 与原版 control_unit 冲突，运行时已迁到 " +
                                              EconomyConfigCallbacks.DefaultNationClaimHotkey);
                                }
                            }

                            // 迁移提示：只在"确实发生过迁移 + 已经进世界"时弹一次
                            if (!_hotkeyMigrationNotified && EconomyConfigCallbacks.HotkeyMigratedFromLegacy
                                && World.world != null)
                            {
                                _hotkeyMigrationNotified = true;
                                try { GameHelpers.NotifyLocalized("toast_hotkey_migrated"); } catch (System.Exception) { }
                            }

                            if (_cachedHotkeyValid && UnityEngine.Input.GetKeyDown(_cachedHotkey))
                                KingdomWindowIntegration.TryHotkeyOpen();
                        }
                    }
                }
                catch (System.Exception) { }

                // 原版建筑放置模式（RulerBox 式）：左键放置/右键取消
                long _s1 = Core.PerfSections.Begin();
            try { NationEngine.TickNativePlacement(); } catch (System.Exception) { }
            Core.PerfSections.End("NationPlacement", _s1);

                long inheritanceStart = Core.PerfSections.Begin();
                InheritanceEngine.Tick(Time.deltaTime);
                Core.PerfSections.End("Inheritance", inheritanceStart);
                // 每帧维持收复战争（内部 1 秒节流）：和谈后立即重新宣战，直到收回叛乱城市
                long _s2 = Core.PerfSections.Begin();
                UnrestEngine.SustainRebelWars();
                Core.PerfSections.End("RebelWars", _s2);

                // 后台统计完成 → 消费并执行周期收尾（评估/效果/快照/UI）
                if (_cyclePending && TradeSimulationWorker.TryConsume())
                {
                    _cyclePending = false;
                    FinishCycle();
                }
                // 【W4.4】实时刷新周期消费：只发布统计结果 + 刷 UI，
                // **绝不**触发 FinishCycle / AnnualPipeline（年度收尾与实时刷新严格解耦）。
                else if (!_cyclePending && _rtCyclePending && TradeSimulationWorker.TryConsume())
                {
                    _rtCyclePending = false;
                    long _s3 = Core.PerfSections.Begin();
                    EconomyUI.RefreshOverview();
                    Core.PerfSections.End("RefreshOverview", _s3);
                }
                // 自愈：后台结果已就绪但两个标志都未置位（历史遗留/工具按钮路径遗漏的 PostCycle），
                // 兜底置位走年度消费分支，避免 _posting 永久滞留导致年度周期停摆（S2）。
                else if (!_cyclePending && !_rtCyclePending && TradeSimulationWorker.HasPendingResult())
                {
                    _cyclePending = true;
                }

                // 分帧收尾推进：管线在途时每帧推进，直到全部阶段完成（快照/UI 最后才写）
                if (AnnualPipeline.IsSettling)
                {
                    long annualStamp = Core.PerfSections.Begin();
                    try { if (Core.PerfSwitches.On("pipeline")) AnnualPipeline.Tick(); }
                    finally { Core.PerfSections.End("AnnualPipeline", annualStamp); }
                }
                // 自动内存清理（空闲期缩容静态 scratch/缓存；内部按配置间隔节流）
                MemoryCleanupEngine.Tick(Time.deltaTime);
                // 【2026-12-02 · 半年商运】商队派发从"每年一次"改为"每半年一次"（内部 0.5 秒节流 + 半年度闸门）
                try { Core.Trade.CaravanEngine.TickDispatch(); } catch (System.Exception) { }
                // 结算期 UI 状态：面板"结算中…"标记 + 禁用 立即采集/手动切阶段（完成后恢复）
                EconomyUI.ApplySettlingState(AnnualPipeline.IsSettling);

                // 实时数据感：配置开启且无年度周期在途时，按秒做轻量采集+同步计算+刷 HUD
                // （跳过工资/税收等年度副作用，也不推进周期号），让经济面板"活"起来
                var cfg = UnrestConfig.Instance;
                // 认领国家后自动实时刷新（中央治国的"时间实时进行"体验），开关仍可强关
                bool realtime = cfg.RealTimeRefresh || NationEngine.NationKingdomId != 0;
                // 【性能·2026-10-17】两条节流：
                //   ① **暂停时不采集** —— 世界停着数据不会变，实时刷新纯属空转
                //      （实测：暂停读面板时仍每秒一次 O(N) 全量采集 + 一次后台统计）；
                //   ② 间隔设**下限 1 秒**，防止配置被写成 0.1 秒把主线程打满。
                if (realtime && !_cyclePending && !_rtCyclePending && !AnnualPipeline.IsSettling
                    && World.world != null && !Config.paused)
                {
                    _realtimeTimer += Time.deltaTime;
                    // 【性能·自适应】实时采集是**全量 O(N)** 扫描：单位越多单次越贵，而"面板活起来"
                    // 的收益与规模无关。所以间隔随规模抬升（每 400 单位 +1 秒）：
                    //   1232 单位 → 3.1 s（≈ 原来的 2 s 的 1.5 倍间隔）
                    //   4000 单位 → 10 s（比固定 2 s 少 5 倍扫描）
                    // 只影响**显示刷新节奏**，年度采集/结算完全不受影响。
                    float rtInterval = cfg.RealTimeInterval;
                    int unitsNow = World.world.units != null && World.world.units.units_only_alive != null
                        ? World.world.units.units_only_alive.Count : 0;
                    float scaleFloor = unitsNow * SecondsPerRefreshUnit;
                    if (rtInterval < scaleFloor) rtInterval = scaleFloor;
                    if (rtInterval < MinRealTimeInterval) rtInterval = MinRealTimeInterval;
                    if (_realtimeTimer >= rtInterval)
                    {
                        _realtimeTimer = 0f;
                        if (Core.PerfSwitches.On("refresh"))
                        {
                            long collectStart = Core.PerfSections.Begin();
                            try { if (RealTimeRefresh()) _rtCyclePending = true; }
                            catch (System.Exception e) { Debug.LogWarning("[ClassicalEconomics] 实时刷新失败: " + e.Message); }
                            finally { Core.PerfSections.End("RealtimeCollect", collectStart); }
                        }
                    }
                }

                // 年份反射调用节流：每 0.5 秒最多检查一次，避免每帧 Invoke 开销
                _yearCheckTimer += Time.deltaTime;
                if (_yearCheckTimer < 0.5f) return;
                _yearCheckTimer = 0f;

                // 世界就绪后的恢复/清空已由 NationSave.LoadWorldReady 统一处理：
                // 挂载 MapBox.finishingUpLoading postfix（SmoothLoader 最后一帧，读档与新世界
                // 两条路径都会走到，此时世界数据完整）——读档按世界 ID 开库恢复，新世界从零
                // 记录。这里不再需要旁挂状态机与世界就绪分支（旧实现多触发点互相打架）。

                // 季度触发点（v2.0.8）：一年 2/5/8/11 月各一次事件抽签——
                // 玩家国一年之内可以遇到多个待决事件（2→5→8→11 各一次）；
                // 11 月为最后触发点，12 月+次年 1 月留足操作时间（比 3/6/9/12 更居中）。
                // 月份经原版 Date.getCurrentMonth()（1~12，public static）；
                // EvaluateQuarter 自带同季度幂等，这里只负责跨年时让季度序号复位。
                try
                {
                    if (World.world != null && !AnnualPipeline.IsSettling)
                    {
                        int month = 1;
                        try { month = Date.getCurrentMonth(); } catch (System.Exception) { }
                        int q = month >= 11 ? 4 : month >= 8 ? 3 : month >= 5 ? 2 : month >= 2 ? 1 : 0;
                        if (q > 0)
                        {
                            int year = GetCurrentGameYear();
                            if (year != _lastQuarterYear)
                            {
                                _lastQuarterYear = year;
                                DecisionEvents.ResetQuarter();
                            }
                            DecisionEvents.EvaluateQuarter(year, q);
                        }
                    }
                }
                catch (System.Exception) { }

                // auto 语言模式：游戏本体语言变化 → 全 UI 刷新（0.5s 轮询，开销可忽略）
                try
                {
                    if (Services.LocalizationService.CheckGameLanguageChanged())
                        Services.EconomyConfigCallbacks.OnGameLanguageChanged();
                }
                catch (System.Exception) { }

                // 无世界（主菜单/加载中）：不检测年份也不重置状态，
                // 保证"回主菜单再读档"时历史与周期状态不被误清
if (World.world == null)
                {
                    _cyclePending = false;
                    _rtCyclePending = false;
                    _pendingYear = -1;
                    AnnualPipeline.Abort(); // 在途分帧收尾随世界失效立即终止（避免污染下一局）
                    if (!_worldReferencesCleared)
                    {
                        _worldReferencesCleared = true;
                        DataCollector.ClearWorldReferences();
                        TradeSimulationWorker.ClearWorldReferences();
                        GameHelpers.ClearWorldReferences();
                        InheritanceEngine.ClearWorldReferences();
                        SpendingEngine.Reset();
                        EraEngine.ClearWorldReferences();
                        SocialCrisisEngine.ClearWorldReferences();
                        UnrestEngine.ClearWorldReferences();
                        PopulationEngine.ClearWorldReferences();
                        NationPowerEngine.ClearWorldReferences();
                        Core.Market.NationalMarket.ClearWorldReferences();
                        Core.Market.MarketBoard.ClearWorldReferences(); // 【§6.1】面板行情池化缓冲
                        FlowTrendService.ClearWorldReferences();        // 【财政走势】四条线的年度采样缓存
                        RulerEngine.Reset();
                        Core.Treasury.AnnualEconomy.Reset(); // 【R0】解除金库流水缓存与每城扩展表对旧世界对象的引用
                        EventStreamService.Clear();
                        EconomyUI.OnWorldUnavailable();
                    }
                    return;
                }
                _worldReferencesCleared = false;

                int currentYear = GetCurrentGameYear();
                // 年份回退：可能是新地图/新游戏（年份归零），也可能是读档（存档年份 < 上次运行年份）。
                // 历史/事件流的清空与恢复已由 NationSave.LoadWorldReady（MapBox.finishingUpLoading
                // postfix，世界就绪锚点）统一完成；这里只保留引擎生命周期管理，不再动历史数据。
                if (currentYear < _lastCollectedYear)
                {
                    _lastCollectedYear = currentYear;
                    _cyclePending = false;
                    _rtCyclePending = false;
                    AnnualPipeline.Abort(); // 世界数据已失效，终止在途分帧收尾
                    TradeSimulationWorker.Reset(); // 在途后台周期无条件丢弃（世界数据已失效）
                    if (currentYear <= 1 && Core.WorldIdentity.PeekWorldId() == null)
                    {
                        // 新地图/新游戏兜底：世界就绪锚点未及处理时引擎状态从零；
                        // 有世界 ID 键 = 读档（年份≤1 的存档），保留刚恢复的历史不清。
                        Core.WorldIdentity.ResetSession();
                        ResetAllEngines();
                        Debug.Log("[ClassicalEconomics] 检测到新地图/新游戏（兜底），历史已清空，周期从 #1 重新开始");
                    }
                    else if (currentYear > 1)
                    {
                        // 读档兜底：保留历史快照/周期/时代/动荡状态，仅重建失效引用并继续运行
                        InheritanceEngine.Reset();
                        Debug.Log($"[ClassicalEconomics] 检测到读档（年份 {currentYear}），保留历史与周期状态，继续运行");
                    }
                }
                if (currentYear != _lastCollectedYear)
                {
                    long submitStamp = Core.PerfSections.Begin();
                    try { if (RunOneCycle(currentYear)) _lastCollectedYear = currentYear; }
                    finally { Core.PerfSections.End("AnnualCollectSubmit", submitStamp); }
                }

                // 【接缝】新系统每帧轮询（目前只有商队用；Poll 内部自带早退，常态开销为一次布尔判断）。
                try { Core.NewSystems.AnnualDispatcher.Poll(); } catch (System.Exception) { }
                try { Core.Patches.PatchTaxFlow.Heartbeat(UnityEngine.Time.deltaTime); } catch (System.Exception) { }
                try { Core.Compat.WfHud.Tick(); } catch (System.Exception) { }
                try { Core.Map.CityBorderMap.Heartbeat(UnityEngine.Time.deltaTime); } catch (System.Exception) { }
                try { Core.Patches.PatchAnnualEconomy.Heartbeat(UnityEngine.Time.deltaTime); } catch (System.Exception) { }   // 年度经济被压掉断言
                try { Core.Compat.DujLedgerBridge.Tick(UnityEngine.Time.deltaTime); } catch (System.Exception) { }   // 外交账本对照（自带 2 秒重探）   // 平滑边境被压掉断言   // 3D HUD 惰性创建 + 诊断   // 税链静默死亡断言

            // 【2026-11-26】科技军械轮询已移除。

            }

private bool RunOneCycle(int year)
            {
                if (_cyclePending) return false; // 防御：上一周期尚未消费完成
                if (AnnualPipeline.IsSettling) return false; // 防御：上一周期仍在分帧收尾（避免新结果发布打断在途收尾）
                // Collect 内部完成采集 + 提交后台统计（主线程零计算），返回提交是否成功。
                // 提交失败（在途周期残留等）则下个检查点重试，避免 _cyclePending 被置位后
                // 永远等不到结果（周期永久卡死）。
                // 【W4·instrumentation】主线程全量采集单独计时（6569 单位 × 每人 try/catch 读取）。
                //   它跑在 `RunOneCycle` 里、不在年度管线的任何子阶段内，原先在报表里是隐形的。
                long subCollect = PerfCounters.BeginSub();
                _cyclePending = DataCollector.Collect();
                PerfCounters.EndSub("Collect", subCollect);
                if (_cyclePending) _pendingYear = year;
                if (!_cyclePending)
                {
                    Debug.LogWarning("[ClassicalEconomics] 周期提交失败，将在下次年份检查时重试");
                }
                return _cyclePending;
            }

            private void FinishCycle()
            {
                PerfCounters.MarkFinishCycle();
int year = _pendingYear >= 0 ? _pendingYear : GetCurrentGameYear();
                _pendingYear = -1;
                // 启动分帧收尾管线：全部经济阶段按帧预算推进（超预算兜底削减顺序见下），
                // 全部阶段完成后才写快照/刷新 UI（快照时机不变量，S4）。
                // 超预算兜底削减顺序（年度操作上限生效点）：consumption(spending) -> other。
                // 【W3-A 2026-11-12】原第二步 banking 随银行系统整体删除。
                // over-budget fallback reduction order: spending caps -> other stages
                // remain unchanged; the wealth-tax/redistribution path is never reduced (tax conservation).
                AnnualPipeline.Start(year);
            }

}
    }
}
