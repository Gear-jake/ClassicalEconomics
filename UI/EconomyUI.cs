using NeoModLoader.General;
using NeoModLoader.General.UI.Tab;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>
    /// 经济 Mod UI 入口：在底部工具栏创建 Tab + 切换按钮，
    /// 点击按钮切换悬浮 HUD 面板的显示/隐藏（不暂停游戏）。
    /// </summary>
    public static class EconomyUI
    {
private static PowersTab _tab;
        private static bool _initialized;
        // 结算期按钮引用与状态（年度收尾在途时禁用，完成后恢复；由 EconomyTickRunner.Update 每帧驱动）
        private static bool _settling;

        /// <summary>
        /// 判断当前界面语言是否为中文系（简/繁）。
        /// 跟随模组设置"界面语言"(ui_language) 与游戏语言解耦。
        /// </summary>
        private static bool IsChinese()
        {
            return Services.LocalizationService.IsChinese;
        }

        /// <summary>已注册的按钮 tooltip（标题/描述取自 Locales/*.json 的 id 与 id+"_description" 键，语言切换后重新注入）。</summary>
        private class TooltipInfo
        {
            public PowerButton Btn;
            public string Id;
        }

        private static readonly System.Collections.Generic.List<TooltipInfo> _tooltips =
            new System.Collections.Generic.List<TooltipInfo>();

        /// <summary>
        /// 注册并注入按钮 tooltip；文案来源为 Locales/*.json（键 id 与 id_description），
        /// 供 <see cref="ReapplyTooltips"/> 在语言切换后重新注入。
        /// </summary>
        private static void RegisterTooltip(PowerButton btn, string id)
        {
            if (btn == null) return;
            _tooltips.Add(new TooltipInfo { Btn = btn, Id = id });
            SetTooltip(btn, id);
        }

        /// <summary>
        /// 按当前设置语言重新注入全部按钮 tooltip 与 Tab 名称（设置"使用中文界面"切换时调用）。
        /// LM.AddToCurrentLocale 覆盖同名 key，重复注入即可切换语言。
        /// </summary>
        public static void ReapplyTooltips()
        {
            RegisterTabLocale();
            EventWindow.Instance?.InvalidateContent();
            foreach (var t in _tooltips)
            {
                if (t.Btn == null) continue;
                SetTooltip(t.Btn, t.Id);
            }
        }

        // ===== Tab 名称/描述本地化 =====
        // 工具栏 Tab 的名称/描述是 vanilla LocalizedTextManager 按 key 直接查找的
        // （getText → _localized_text.ContainsKey），缺失时打印 "missing text" 日志，
        // 并可能在工具提示路径引发空键异常。故必须在运行时用 LM.AddToCurrentLocale 注入。
        private const string TabNameKey = "Classical Economics";
        private const string TabDescKey = "Classical Economics Tab";
        // Tab 名称/描述在 Locales/*.json 中的键（LM 查找键与其分离，避免键名带空格进 json）
        private const string TabNameLocaleKey = "tab_economy_name";
        private const string TabDescLocaleKey = "tab_economy_desc";

        private static void RegisterTabLocale()
        {
            LM.AddToCurrentLocale(TabNameKey, Services.LocalizationService.Get(TabNameLocaleKey));
            LM.AddToCurrentLocale(TabDescKey, Services.LocalizationService.Get(TabDescLocaleKey));
            LM.ApplyLocale(false);
        }

        /// <summary>
        /// 设置 PowerButton 的提示信息。
        /// 双保险：
        /// 1) 通过 LM.AddToCurrentLocale 直接注入本地化文本，确保 key 一定存在
        ///    （不依赖 locale 文件语言代码是否匹配，如 zh.json vs ch.json）；
        /// 2) 设置 TipButton.textOnClick/textOnClickDescription，
        ///    CreateSimpleButton 创建的 Library 类型按钮 godPower 为 null，
        ///    反射修改 GodPower.name 无效，必须走 TipButton。
        /// 文案来源：Locales/*.json 的 id 与 id_description 键（Test-LocalizationCoverage 门禁校验）。
        /// </summary>
        private static void SetTooltip(PowerButton btn, string id)
        {
            if (btn == null) return;
            string title = Services.LocalizationService.Get(id);
            string desc = Services.LocalizationService.Get(id + "_description");
            // 直接写入当前语言的本地化字典（同时注册到 locales[language]，
            // 语言切换后 NML 的 ApplyLocale 会重新应用，保持持久）
            LM.AddToCurrentLocale(id, title);
            LM.AddToCurrentLocale(id + "_description", desc);
            // 设置 TipButton（若 prefab 未自带则运行时添加）
            var tip = btn.GetComponent<TipButton>();
            if (tip == null)
            {
                tip = btn.gameObject.AddComponent<TipButton>();
            }
            tip.textOnClick = id;
            tip.textOnClickDescription = id + "_description";
            tip.text_description_2 = "";
        }

        public static void Initialize()
        {
            // 【2026-10-15 UI_OFF_DIAG】第1刀诊断：整套自建 UI 不创建（HUD/内阁/图表/事件窗）。
            // 目的：判定「国家面板城市列表点不动」是否由我们的界面层造成（用户要求先修复）。
            // 【2026-10-18 清告警】原 UI_OFF_DIAG 诊断常量已删（UiEnabled 恒为 true ⇒ 那个 if 是死代码）；
            // 诊断结论：整套自建 UI 与"国家面板城市列表点不动"无关，问题出在给原版窗口打补丁本身。
            if (_initialized) return;
            _initialized = true;
            // 【W6.2】界面偏好（侧栏收起/动画）从 ui_prefs.json 载入；动画总开关同步到 UIFx
            Services.UiPrefs.Load();
            UIFx.AnimationsEnabled = Services.UiPrefs.Animations;
            _tooltips.Clear();
            StateButton.Clear();   // 状态按钮登记随 Tab 重建（避免持有已销毁的按钮对象）
            // 创建悬浮 HUD（Canvas 上的非模态面板）
            EconomyHUD.Create();
            // 【§6.6】创建即打日志（位置/尺寸/可见），给出"看不到 HUD"时的第一个证据点。
            EconomyHUD.Instance?.LogLayout("HUD 已创建");
            // 创建富豪榜"工具框"（点击皇冠按钮弹出的轻量弹窗）
            RichListWindow.Create();
            // 【2026-10-26】财政走势浮窗（四条线，跟随当前选中的国家；数据来自 FlowTrendService 的年度采样）
            FlowTrendWindow.Create();

            // 【§6.4 改版 2026-10-16】创建两个只读侧面板：
            //   城市面板 —— 打开**原版城市窗口**时自动出现；
            //   王国面板 —— 打开**原版国家面板**时自动出现。
            // 判定都走 ScrollWindow.isCurrentWindow（原版自带的查询口），零 Harmony、零原版窗口接触。
            CitySidePanel.Create();
            KingdomSidePanel.Create();

            // 创建事件流悬浮窗（独立于经济窗口，点击铃铛按钮切换显隐）
            EventWindow.Create();
            // 创建内阁面板（中央银行家：国家认领/金库/政策/法令/记录）
            CabinetWindow.Create();
            // 创建「选择扮演国家」选择器（Tab 国家按钮打开：列表点选即认领，见 NationPickWindow）
            NationPickWindow.Create();
            // 【W6.2】模组设置窗口（tab 只留它和权能）
            SettingsWindow.Create();
            // 创建抉择事件小窗（非模态，快照尾按需弹出；S4-1：不在 RefreshOverview 里刷新）
            EventChoiceWindow.Create();

            // 【W6 · 2026-10-18】屏幕右侧竖列按钮条：把 HUD / 内阁 / 富豪榜 / 事件流 / 国家选择器
            // 收敛成一条互斥的侧栏（点开、再点收回、点别的直接切换；高亮=当前面板）。
            SideBar.EnsureBuilt();
            // 【控制力地图】不在这里恢复：此刻 World.world 还是 null（层建不出来）；
            // 恢复挂在世界就绪锚点（Core/NationSave.LoadWorldReady），那里地图尺寸/城市都就绪。


            // 创建底部工具栏 Tab（带金币图标）；
            // 先注入 Tab 名称/描述本地化键（vanilla LTM 按 key 查找，缺失会打印 missing text 日志）
            RegisterTabLocale();
            _tab = TabManager.CreateTab("economy", TabNameKey, TabDescKey,
                IconLoader.Get("coin"), "");

            // 【W6.2 · 2026-10-18 用户裁定】tab 只留「权能 + 模组设置」，其余 9 个按钮全部搬进右侧侧栏。
            //   · 权能：镇压（economy_suppress）—— 需要「选中后点地图」，属于地图权能，留在 tab；
            //   · 设置：打开 SettingsWindow（界面缩放 / 侧栏收起 / 动画 / 重置布局 / 性能诊断）。
            // 其余入口全在 SideBar 的条目表里：面板(4) / 国家(3) / 系统(5)。
            // 【W1.5】权能资产**必须先注册**再建按钮：Register() 把 GodPower 加进原版权能库，
            // 缺了它按钮还在、点了却没有任何效果（2026-10-18 实机复现：用户报"镇压没了"）。
            // 教训：整段替换 tab 代码时漏掉了这一行调用 —— 门禁已补断言（Test-SideBar）。
            KingdomPowers.Register();
            // 【2026-10-18 用户决策】煽动回来了，但语义收窄：**只加动荡、不直接叛乱**
            //   （用户原话「恢复成只加动荡、不直接叛乱」）。2026-10-16 的红线仍然有效：
            //   全项目只有一处能引发叛乱（基尼过高满 10 年 → UnrestEngine.TriggerUnrest）。
            var btnAgitate = PowerButtonCreator.CreateGodPowerButton(
                KingdomPowers.AgitateId, IconLoader.Get("flame"));
            RegisterTooltip(btnAgitate, KingdomPowers.AgitateId);
            PowerButtonCreator.AddButtonToTab(btnAgitate, _tab, null);

            // 镇压：平息动荡的治理手段（与煽动成对，一升一降）。
            var btnSuppress = PowerButtonCreator.CreateGodPowerButton(
                KingdomPowers.SuppressId, IconLoader.Get("shield"));
            RegisterTooltip(btnSuppress, KingdomPowers.SuppressId);
            PowerButtonCreator.AddButtonToTab(btnSuppress, _tab, null);

            var btnSettings = PowerButtonCreator.CreateSimpleButton(
                "economy_settings",
                () =>
                {
                    SideBar.TogglePanel(SideBarPanel.Settings);
                    StateButton.Refresh();
                },
                IconLoader.Get("settings"),
                _tab.transform, Vector2.zero);
            RegisterTooltip(btnSettings, "economy_settings");
            PowerButtonCreator.AddButtonToTab(btnSettings, _tab, null);
            StateButton.Mark(btnSettings, () => SideBar.IsOpen(SideBarPanel.Settings));

            Debug.Log("[ClassicalEconomics] EconomyUI 初始化完成（tab = 煽动 + 镇压 + 模组设置；其余入口收进右侧侧栏 W6）");
        }

        /// <summary>
        /// 结算期 UI 状态：年度收尾在途时禁用"立即采集/手动切阶段"按钮并刷新面板标记，
        /// 完成后恢复。由 EconomyTickRunner.Update 每帧驱动（既有逐帧路径）。
        /// </summary>
        public static void ApplySettlingState(bool settling)
        {
            if (_settling == settling) return;
            _settling = settling;
            SideBar.SetSettling(settling);   // 【W6.2】结算在途禁用侧栏的「立即采集/切换阶段」
            if (EconomyHUD.Instance != null && EconomyHUD.Instance.IsVisible)
            {
                EconomyHUD.Instance.RefreshCurrentSection();
            }
        }


        /// <summary>
        /// 刷新概览数据（采集周期或手动采集后调用）。
        /// 富豪榜悬浮窗若处于打开状态，同步刷新其数据。
        /// refreshCabinet=true 时内阁面板也整页重建：年度快照/手动采集/语言切换等低频路径使用；
        /// 每秒实时刷新传 false，避免整页重建（含 GDP 图）造成 GC 抖动。
        /// </summary>
        public static void RefreshOverview(bool refreshCabinet = false)
        {
            // 【W6】侧栏自愈：世界重载后 Clear() 会销毁它，这里幂等重建（仅在丢失或 ui_scale 变化时真正重建）。
            SideBar.EnsureBuilt();
            if (EconomyHUD.Instance != null && EconomyHUD.Instance.IsVisible)
            {
                EconomyHUD.Instance.RefreshCurrentSection();
            }
            if (RichListWindow.Instance != null && RichListWindow.Instance.IsVisible)
            {
                RichListWindow.Instance.RefreshNow();
            }
            // 国家选择器：只在可见时重建（隐藏零调用），列表随王国兴亡变化
            if (NationPickWindow.Instance != null && NationPickWindow.Instance.IsVisible)
            {
                NationPickWindow.Instance.RefreshNow();
            }
            // 事件窗不在此刷新（S4-1）：隐藏零调用；打开时由打开动作渲染一次，
            // 之后仅每个游戏年（WriteCycleSnapshot→OnYearBoundary）或用户操作重建。
            if (refreshCabinet && CabinetWindow.Instance != null && CabinetWindow.Instance.IsVisible)
            {
                CabinetWindow.Instance.RefreshNow();
            }
        }

        /// <summary>返回主菜单时释放所有窗口动态内容及其中的按钮委托。</summary>
        public static void OnWorldUnavailable()
        {
            EconomyHUD.Instance?.OnWorldUnavailable();
            RichListWindow.Instance?.OnWorldUnavailable();
            FlowTrendWindow.Instance?.OnWorldUnavailable();
            EventWindow.Instance?.OnWorldUnavailable();
            SideBar.Clear();
            ControlMapMode.Clear();   // 【控制力地图】世界卸载：整层销毁，不留旧世界引用
            EventChoiceWindow.Instance?.OnWorldUnavailable();
            CabinetWindow.Instance?.OnWorldUnavailable();
            NationPickWindow.Instance?.OnWorldUnavailable();
            CitySidePanel.Instance?.OnWorldUnavailable();
            KingdomSidePanel.Instance?.OnWorldUnavailable();
        }
    }
}
