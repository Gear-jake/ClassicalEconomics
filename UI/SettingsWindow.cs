using System;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【W6.2 · 2026-10-18】「模组设置」窗口（一级页）。
    ///
    /// 【2026-12-08 · 两级化】用户要求：「模组设置里加一个高级选项，点开后打开一个二级页面，把能设置的东西
    /// 都塞里面，外面仍保持尽可能少的可设置项」。因此本窗口只留 5 项，顺序固定：
    ///   ① 界面缩放   ② 动画   ③ 语言提示（一行说明，指向游戏原生语言设置）
    ///   ④ 当前接入（兼容状态一行：谁在场）   ⑤ ▶ 高级选项（二级页面主入口）
    ///
    /// 其余所有可设置项全部搬进 <see cref="SettingsAdvancedWindow"/>（分组 + 滚动 + 滚动条）。
    ///
    /// 本文件仍然是**唯一的配置写入口**：二级页面只调这里的 static 方法
    /// （<see cref="ChangeScale"/> / <see cref="ToggleArmyLabel"/> / <see cref="TogglePerfDiagnostics"/> /
    /// <see cref="ToggleKingdomLinks"/>）。这样「设置页改的值要写回 NML 配置并登记会话覆盖」这条纪律
    /// 就只存在一处，不会因为搬到二级页面而漏写。
    ///
    /// 全部只读+本地写入，不碰游戏状态；异常静默（设置窗口不许把游戏搞崩）。
    ///
    /// 【2026-12-08 · 主入口换位】用户要求「我说的模组设置不是这个自己做的设置，是 NML 带的模组设置，
    /// 把所有设置都并入 NML 里面去」。因此**主入口 = NML 模组设置**（游戏主菜单 → 管理模组 → 齿轮），
    /// 本窗口与 <see cref="SettingsAdvancedWindow"/> 降级为**镜像 / 兜底**（NML 未装时仍可用）。
    /// 两边写的是同一批 UnrestConfig 字段，不存在第二份状态。
    /// </summary>
    public class SettingsWindow : FloatingWindow
    {
        private static SettingsWindow _instance;

        private const float PanelWidth = 520f;
        private const float PanelHeight = 470f;

        private static readonly Color Bg = UIStyles.PanelBg;
        private static readonly Color SubColor = UIStyles.TextSecondary;
        private static readonly Color Muted = UIStyles.TextMuted;
        private static readonly Color BtnColor = new Color(0.35f, 0.35f, 0.4f, 0.85f);

        public static SettingsWindow Instance => _instance;

        protected override string WindowName => "EconomySettings";
        protected override float SortingOrder => 10000;
        protected override string TitleKey => "settings_title";
        protected override Vector2 AnchorMin => new Vector2(0.5f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(0.5f, 0.5f);
        protected override Vector2 Pivot => new Vector2(0.5f, 0.5f);
        protected override Vector2 AnchoredPosition => Vector2.zero;
        protected override Vector2 Size => new Vector2(PanelWidth, PanelHeight);
        protected override Color BgColor => Bg;
        protected override bool UseVanillaSkin => true;

        // 【2026-10-20 说明】本窗口保持「固定 470px + 内容滚动」，**不要**改成 AutoFitHeight：
        // 门禁 tools\Test-SideBar.ps1:315/316 明确锁死
        //   · 禁止 `AutoFitHeight => true`（settings-window-must-scroll-instead-of-autofit）
        //   · 必须保留 `private const float PanelHeight = 470f;`
        // 新增的「地图军队名牌」行靠滚动可达，不许为它改窗口高度策略。

        // ===== 【2026-12-08 两级化】二级页面共用的行键 / 写入口 =====
        // 键字面量留在本文件，是因为门禁按本文件锚点检查「这些开关必须出现在模组设置里」：
        //   · tools\Test-ArmyLabelToggle.ps1 → "settings_armylabel" + MapLabelEnabled 翻转
        //   · tools\Test-KingdomPanelHost.ps1 → settings_kingdom_links
        //   · tools\Test-ConfigOverride.ps1  → SetConfigBool("perf_diagnostics_enabled" / SetConfigFloat("ui_scale"
        // 二级页面只是把这些行摆到更深的层级，写入口不搬家。
        internal const string KeyArmyLabel = "settings_armylabel";
        internal const string KeyKingdomLinks = "settings_kingdom_links";
        internal const string KeyCompat = "settings_compat";
        internal const string KeyDuj = "settings_duj";
        internal const string KeyDujHint = "settings_duj_hint";
        internal const string KeyRankMode = "settings_rankmode";

        public static void Create()
        {
            if (_instance != null) return;
            _instance = CreateWindow<SettingsWindow>("EconomySettings");
        }

        public override void RefreshNow()
        {
            ClearContent();
            BuildContent();
        }

        public override void RefreshAllTexts()
        {
            base.RefreshAllTexts();
            if (_visible && _panelRoot != null) RefreshNow();
            // 【两级化】二级页面常驻时也要跟着切语言（它没有单独的 OnGameLanguageChanged 锚点，
            //   语言刷新统一从本窗口这一条已验证的路径带下去）。
            try { SettingsAdvancedWindow.Instance?.RefreshAllTexts(); } catch (System.Exception) { }
        }

        /// <summary>【两级化】一级页隐藏 ⇒ 二级页一起收掉（不留孤儿窗口）。</summary>
        protected override void OnVisibilityChanged(bool visible)
        {
            base.OnVisibilityChanged(visible);
            if (!visible)
            {
                try { SettingsAdvancedWindow.CloseAndDestroy(); } catch (System.Exception) { }
            }
        }

        /// <summary>世界退出：二级页先销毁，避免 DontDestroyOnLoad 的 Canvas 跨局残留。</summary>
        public override void OnWorldUnavailable()
        {
            try { SettingsAdvancedWindow.CloseAndDestroy(); } catch (System.Exception) { }
            base.OnWorldUnavailable();
        }

        private void BuildContent()
        {
            var cfg = UnrestConfig.Instance;

            // ⓪ 【2026-12-08 用户要求】本窗口不再是主入口：所有设置项已并入 NML 的**模组设置**
            //    （游戏主菜单 → 管理模组 → 本模组那一行的齿轮）。这里保留成**镜像 / 兜底**：
            //    NML 未安装或设置界面打不开时，它是唯一入口，所以功能一个都不删。
            AddLine(UIHelpers.L("settings_nml_mirror_note"), Muted, 11f);
            AddDivider(UIStyles.Divider);

            // ① 界面缩放（滚动/按钮调节）
            float scale = cfg != null ? cfg.UiScale : 1.2f;
            AddLine(UIHelpers.Lf("settings_scale", scale.ToString("F1")), UIStyles.TextPrimary, 12f);
            var rowScale = NewRow();
            AddRowButton(rowScale, "−", () => ChangeScale(-0.1f), 60f);
            AddRowButton(rowScale, "+", () => ChangeScale(+0.1f), 60f);
            AddDivider(UIStyles.Divider);

            // ② 动画（开/关）
            AddLine(UIHelpers.Lf("settings_anim", UIHelpers.L(UiPrefs.Animations ? "cab_econ_on" : "cab_econ_off")),
                UIStyles.TextPrimary, 12f);
            var rowAnim = NewRow();
            AddRowButton(rowAnim, UIHelpers.L("settings_toggle"), ToggleAnimations, 120f);
            AddDivider(UIStyles.Divider);

            // ③ 语言提示（一行说明，指向游戏原生语言设置 —— 本模组不重复造语言开关）
            AddLine(UIHelpers.L("settings_lang_hint"), Muted, 11f);
            AddDivider(UIStyles.Divider);

            // ④ 当前接入（兼容状态一行：谁在场 / 谁不在场）
            BuildCompatLine();
            AddDivider(UIStyles.Divider);

            // ⑤ ▶ 高级选项（二级页面主入口，做成整行金色主按钮而不是小字）
            AddAdvancedEntry();
            AddLine(UIHelpers.L("settings_advanced_hint"), Muted, 11f);
        }

        /// <summary>
        /// 「当前接入」一行：七家模组的在场表由 <see cref="Core.Compat.ModFlags"/> 给（帝盒反射解析只在装了帝盒时附加）。
        /// 这一段沿用 2026-10-22/10-24/12-05 的三次口径修正：只显示现役这一套，不再上屏旧的兼容证据。
        /// </summary>
        private void BuildCompatLine()
        {
            try
            {
                Core.Compat.CompatMode.Probe(true);      // 打开设置窗口时重探一次（用户可能刚启停过模组）
                try { Core.Compat.CompatMode.WriteProbe(); } catch (System.Exception) { }
            }
            catch (System.Exception) { }

            // 帝盒版本未经验证时给一行黄字提醒（用户升级帝盒后一眼可见，不用等数字出错才发现）
            try
            {
                bool ecPresent = Core.Compat.CompatMode.EcDetected;   // 门禁锚点①：帝盒在场判定
                if (Core.Compat.CompatMode.EcDetected && !Core.Compat.CompatMode.EcVersionVerified)   // 锚点②：版本未校验时提示
                    AddLine(UIHelpers.Lf("settings_compat_ecver", Core.Compat.CompatMode.EcVersion ?? "?"), UIStyles.Warning, 11f);
            }
            catch (System.Exception) { }

            string line;
            bool active = false;
            try
            {
                active = Core.Compat.CompatMode.Active;
                line = UIHelpers.Lf("settings_compat_now", Core.Compat.ModFlags.Adapted());
                string absent = Core.Compat.ModFlags.Absent();
                if (!string.IsNullOrEmpty(absent)) line += UIHelpers.Lf("settings_compat_absent", absent);
            }
            catch (System.Exception)
            {
                line = UIHelpers.Lf("settings_compat_now", "?");
            }
            AddLine(line, active ? UIStyles.Positive : UIStyles.TextPrimary, 12f);
        }

        /// <summary>
        /// 「▶ 高级选项」主入口：整行宽 + 加深金色底 + 更大字号，一眼看出是主按钮（不是小字链接）。
        /// 行宽用 LayoutElement.flexibleWidth=1 交给内容区布局组分配（不手写锚点/横坐标）。
        /// </summary>
        private void AddAdvancedEntry()
        {
            try
            {
                var btn = UIHelpers.CreateButton("▶ " + UIHelpers.L("settings_advanced"), _content.transform,
                    0f, Fs(34f), _gameFont, UIStyles.GoldDeep, Fs(14f));
                var go = btn.gameObject;
                go.name = "BtnAdvanced";
                var le = go.GetComponent<LayoutElement>();
                if (le == null) le = go.AddComponent<LayoutElement>();
                le.minWidth = 0f;
                le.preferredWidth = 0f;
                le.flexibleWidth = 1f;
                le.minHeight = Fs(34f);
                le.preferredHeight = Fs(34f);
                le.flexibleHeight = 0f;
                _lines.Add(go);
                AttachButtonFeedback(btn);
                btn.onClick.AddListener(() =>
                {
                    try { SettingsAdvancedWindow.Open(); } catch (System.Exception) { }
                });
            }
            catch (System.Exception) { }
        }

        // ───────────────────────── 【两级化】二级页面复用的写入口 ─────────────────────────

        /// <summary>动画开关（画面分组与一级页共用同一处写入口）。</summary>
        internal static void ToggleAnimations()
        {
            try
            {
                UiPrefs.Animations = !UiPrefs.Animations;
                UIFx.AnimationsEnabled = UiPrefs.Animations;
                UiPrefs.Save();
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 地图军队名牌开关。偏好落 ui_prefs.json（ArmyRegistry.MapLabelEnabled 的 setter 自己 Save），
        /// **不占 config.json 那 10 项名额**；内阁「经济线」页读同一个属性 ⇒ 两处自动同步。
        /// </summary>
        internal static void ToggleArmyLabel()
        {
            try
            {
                Core.Military.ArmyRegistry.MapLabelEnabled = !Core.Military.ArmyRegistry.MapLabelEnabled;
            }
            catch (System.Exception) { }
        }

        /// <summary>性能诊断开关：写回 NML 配置 + 登记会话覆盖（否则下次进世界被 SyncFromModConfig 冲回旧值）。</summary>
        internal static void TogglePerfDiagnostics()
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null) return;
                cfg.PerfDiagnosticsEnabled = !cfg.PerfDiagnosticsEnabled;
                Services.EconomyConfigCallbacks.SetConfigBool("perf_diagnostics_enabled", cfg.PerfDiagnosticsEnabled);
            }
            catch (System.Exception) { }
        }

        /// <summary>王国主面板的外部模块按钮显示开关（偏好落 ui_prefs.json）。</summary>
        internal static void ToggleKingdomLinks()
        {
            try
            {
                Services.UiPrefs.KingdomPanelLinksEnabled = !Services.UiPrefs.KingdomPanelLinksEnabled;
                Services.UiPrefs.Save();
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 兼容模式位三态循环（自动 → 强制开 → 强制关 → 自动）。
        /// 点击只写模式位并重探一次，不改任何引擎 —— 这个值影响的是「我们让不让位」。
        /// </summary>
        internal static void CycleCompat()
        {
            try
            {
                Core.Compat.CompatMode.Cycle();
                Core.Compat.CompatMode.Probe(true);
                Core.Compat.CompatMode.WriteProbe();
            }
            catch (System.Exception) { }
        }

        /// <summary>外交大修模式位三态循环（强制关 ⇒ 税链城主分支收回来，不平白让位）。</summary>
        internal static void CycleDuj()
        {
            try
            {
                Core.Compat.CompatMode.CycleDuj();
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 外交大修行**只在**「检测到外交大修」或「已被强制到非自动档」时出现（旧口径原样保留）：
        /// 没装又没强制时整块不出现，免得玩家以为自己在改一个不存在的模组。
        /// </summary>
        internal static bool DujRowVisible()
        {
            try
            {
                return Core.Compat.CompatMode.DujDetected
                    || Core.Compat.CompatMode.DujState != Core.Compat.CompatMode.State.Auto;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>排行榜口径：王国榜 / 帝国榜（帝国榜数据来自帝盒；装在兼容页里，随帝盒在场才出现）。</summary>
        internal static void ToggleRankMode()
        {
            try
            {
                UiPrefs.Load();
                UiPrefs.RankMode = UiPrefs.RankMode == 1 ? 0 : 1;
                UiPrefs.Save();
                EconomyHUD.Instance?.RefreshAllTexts();
            }
            catch (System.Exception) { }
        }

        internal static void ChangeScale(float pDelta)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null) return;
            cfg.UiScale = Mathf.Clamp(cfg.UiScale + pDelta, 0.8f, 3.0f);
            Services.EconomyConfigCallbacks.SetConfigFloat("ui_scale", cfg.UiScale);
            try
            {
                SideBar.EnsureBuilt();                        // 侧栏按新比例重建
                EconomyHUD.Instance?.RefreshAllTexts();
            }
            catch (System.Exception) { }
        }

        // ───────────────────────── 行/按钮小工具（本窗口自足，不改基类） ─────────────────────────

        /// <summary>
        /// 行容器：**必须**带 LayoutElement（preferredHeight）+ HorizontalLayoutGroup。
        ///
        /// 教训（2026-10-18 用户截图「挤一块了，略微错位」）：内容区是 VerticalLayoutGroup 且
        /// `childControlHeight = true` —— 子物体高度取 **ILayoutElement.preferredHeight**；
        /// 裸 RectTransform 的 preferredHeight 是 0 ⇒ 行高塌成 0 ⇒ 文字互相压叠、按钮错位。
        /// 另外按钮的横向位置交给 HorizontalLayoutGroup 算，不再手写累加（手写会因顺序/宽度取值出错）。
        /// </summary>
        private RectTransform NewRow()
        {
            var go = new GameObject("SettingRow", typeof(RectTransform),
                typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_content.transform, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = Fs(30f);
            le.preferredHeight = Fs(30f);
            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            _lines.Add(go);
            return rt;
        }

        private void AddRowButton(RectTransform pRow, string pLabel, Action pOnClick, float pWidth)
        {
            var btn = UIHelpers.CreateButton(pLabel, pRow, pWidth, Fs(26f), _gameFont, BtnColor, Fs(12f));
            // 尺寸交给 HorizontalLayoutGroup（preferredWidth/Height），不再手写锚点与横坐标
            var le = btn.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = btn.gameObject.AddComponent<LayoutElement>();
            le.minWidth = pWidth;
            le.preferredWidth = pWidth;
            le.minHeight = Fs(26f);
            le.preferredHeight = Fs(26f);
            AttachButtonFeedback(btn);
            btn.onClick.AddListener(() =>
            {
                try { pOnClick(); } catch (System.Exception) { }
                RefreshNow();
            });
        }
    }
}
