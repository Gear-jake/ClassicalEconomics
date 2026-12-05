using System;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【W6.2 · 2026-10-18】「模组设置」窗口。
    ///
    /// 用户 2026-10-18 对 tab 的裁定（原话）：「tab只留权能和模组设置，其他都放入侧栏」——
    /// 所以需要一个真正的设置窗口：原 tab 上的 9 个按钮搬进侧栏后，**设置**留在 tab 上（也从侧栏可进）。
    ///
    /// 内容只放**界面外观**类（玩法开关仍在游戏「模组设置」里，那 10 个是用户 2026-10-17 定的口径）：
    ///   · 界面缩放（ui_scale，0.8–3.0，步进 0.1；上限 2026-10-19 由 1.6 提到 3.0）
    ///   · 侧栏默认收起（手机档）
    ///   · 侧栏动画开关
    ///   · 重置 HUD 布局（原 tab 功能）
    ///   · 性能诊断开关（perf_diagnostics_enabled，诊断卡顿时用）
    ///
    /// 全部只读+本地写入，不碰游戏状态；异常静默（设置窗口不许把游戏搞崩）。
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
        }

        private void BuildContent()
        {
            var cfg = UnrestConfig.Instance;

            // ① 界面缩放
            float scale = cfg != null ? cfg.UiScale : 1.2f;
            AddLine(UIHelpers.Lf("settings_scale", scale.ToString("F1")), UIStyles.TextPrimary, 12f);
            var rowScale = NewRow();
            AddRowButton(rowScale, "−", () => ChangeScale(-0.1f), 60f);
            AddRowButton(rowScale, "+", () => ChangeScale(+0.1f), 60f);
            AddDivider(UIStyles.Divider);

            // ② 侧栏默认收起（手机档）
            AddLine(UIHelpers.Lf("settings_collapse_phone",
                UIHelpers.L(UiPrefs.SideBarCollapsedOnPhone ? "cab_econ_on" : "cab_econ_off")), UIStyles.TextPrimary, 12f);
            var rowCol = NewRow();
            AddRowButton(rowCol, UIHelpers.L("settings_toggle"), () =>
            {
                UiPrefs.SideBarCollapsedOnPhone = !UiPrefs.SideBarCollapsedOnPhone;
                UiPrefs.Save();
            }, 120f);
            AddRowButton(rowCol, UIHelpers.L("settings_collapse_now"), () => SideBar.ToggleCollapsed(), 150f);
            AddDivider(UIStyles.Divider);

            // ③ 动画
            AddLine(UIHelpers.Lf("settings_anim", UIHelpers.L(UiPrefs.Animations ? "cab_econ_on" : "cab_econ_off")),
                UIStyles.TextPrimary, 12f);
            var rowAnim = NewRow();
            AddRowButton(rowAnim, UIHelpers.L("settings_toggle"), () =>
            {
                UiPrefs.Animations = !UiPrefs.Animations;
                UIFx.AnimationsEnabled = UiPrefs.Animations;
                UiPrefs.Save();
            }, 120f);
            AddDivider(UIStyles.Divider);

            // ④ 重置 HUD 布局 + 性能诊断
            AddLine(UIHelpers.L("settings_misc_title"), UIStyles.Gold, 12f);
            var rowMisc = NewRow();
            AddRowButton(rowMisc, UIHelpers.L("sidebar_reset"), () => EconomyHUD.Instance?.ResetLayout(), 130f);
            bool perf = cfg != null && cfg.PerfDiagnosticsEnabled;
            AddRowButton(rowMisc, UIHelpers.Lf("settings_perf", UIHelpers.L(perf ? "cab_econ_on" : "cab_econ_off")), () =>
            {
                if (cfg == null) return;
                cfg.PerfDiagnosticsEnabled = !cfg.PerfDiagnosticsEnabled;
                Services.EconomyConfigCallbacks.SetConfigBool("perf_diagnostics_enabled", cfg.PerfDiagnosticsEnabled);
            }, 190f);

            AddDivider(UIStyles.Divider);

            // ⑤ 【2026-10-20 用户要求「军队名称和数字显示改为可选，默认开启」】
            //   地图军队名牌 = `长安军`↵`24`。关掉 ⇒ 恢复原版形态（只显示数字，
            //   且数字重新受原版开发者模式门槛限制）。
            //   持久化走 ui_prefs.json（UiPrefs），**不占 config.json 那 10 项名额**；
            //   内阁"经济线"页有同一个开关，两处共用 ArmyRegistry.MapLabelEnabled 属性 ⇒ 自动同步。
            AddLine(UIHelpers.Lf("settings_armylabel",
                    UIHelpers.L(Core.Military.ArmyRegistry.MapLabelEnabled ? "cab_econ_on" : "cab_econ_off")),
                UIStyles.TextPrimary, 12f);
            var rowArmy = NewRow();
            AddRowButton(rowArmy, UIHelpers.L("settings_toggle"), () =>
            {
                Core.Military.ArmyRegistry.MapLabelEnabled = !Core.Military.ArmyRegistry.MapLabelEnabled;
                RefreshNow();   // 立刻重绘本窗口（开关状态即时可见）
                // 内阁"经济线"页那张卡片在**打开时**重建，且读的是同一个属性 ⇒ 不需要在这里主动刷新它。
            }, 120f);

            // v5 王国主面板：第三方模块入口统一由注册表提供；显示开关属于 UI 偏好而非世界存档。
            Services.UiPrefs.Load();
            AddDivider(UIStyles.Divider);
            AddLine(UIHelpers.Lf("settings_kingdom_links",
                    UIHelpers.L(Services.UiPrefs.KingdomPanelLinksEnabled ? "cab_econ_on" : "cab_econ_off")),
                UIStyles.TextPrimary, 12f);
            AddLine(UIHelpers.L("settings_kingdom_links_hint"), UIStyles.TextMuted, 11f);
            var rowKingdomLinks = NewRow();
            AddRowButton(rowKingdomLinks, UIHelpers.L("settings_toggle"), () =>
            {
                Services.UiPrefs.KingdomPanelLinksEnabled = !Services.UiPrefs.KingdomPanelLinksEnabled;
                Services.UiPrefs.Save();
                RefreshNow();
            }, 120f);

            // ⑥ 【兼容模式 · 2026-10-22】与「帝盒 / 外交大修 / 近代战争」共存时的模式位。
            //   三态循环：自动 → 强制开 → 强制关 → 自动（自动 = 检测到任一方就进入）。
            //   持久化走 ui_prefs.json（UiPrefs.CompatMode），**仍然不占 config.json 那 10 项名额**。
            //   ⚠️ 点击只写模式位并重探一次，不改任何引擎 —— P0 阶段此值只影响日志与这一行显示。
            Core.Compat.CompatMode.Probe(true);      // 打开设置窗口时重探一次（用户可能刚启停过模组）
            try { Core.Compat.CompatMode.WriteProbe(); } catch (System.Exception) { }   // 顺手刷新探针：此刻反射结果才可信
            // 【2026-10-24】帝盒版本未经验证时给一行黄字提醒（用户升级帝盒后一眼可见，不用等数字出错才发现）
            try
            {
                if (Core.Compat.CompatMode.EcDetected && !Core.Compat.CompatMode.EcVersionVerified)
                    AddLine(UIHelpers.Lf("settings_compat_ecver", Core.Compat.CompatMode.EcVersion ?? "?"), UIStyles.Warning, 11f);
            }
            catch (System.Exception) { }
            AddLine(UIHelpers.Lf("settings_compat", UIHelpers.L(Core.Compat.CompatMode.StateKey())),
                Core.Compat.CompatMode.Active ? UIStyles.Positive : UIStyles.TextPrimary, 12f);
            // 【诊断·2026-10-22】把"检测依据 + 反射解析结果"都摆出来：用户只要截这一行，
            //   就能分辨是①没检测到 ②检测到了但反射没命中 ③都正常只是数字口径还没换。
            // 【2026-10-24 用户要求「没有帝国盒子就不要检测和显示帝盒相关的东西」】
            //   反射解析是**帝盒专属**的，没装帝盒时 Describe() 返回空串 ⇒ 这里只显示检测依据。
            try
            {
                // 【2026-12-05 用户要求「兼容不需要第二个」】旧 CompatMode.Evidence（三家文件判据）不再上屏，
                //   只显示现役这一套：七家在场表 + 我们对每家做了什么。帝盒专属的反射解析仍只在装了帝盒时附加。
                string diag = "当前接入：" + Core.Compat.ModFlags.Adapted();
                string absent = Core.Compat.ModFlags.Absent();
                if (!string.IsNullOrEmpty(absent)) diag += "｜未在场：" + absent;
                string refl = Core.Compat.CompatMetrics.Describe();
                if (!string.IsNullOrEmpty(refl)) diag += "｜" + refl;
                AddLine(UIHelpers.L(diag), UIStyles.TextMuted, 11f);
            }
            catch (System.Exception) { }
            var rowCompat = NewRow();
            AddRowButton(rowCompat, UIHelpers.L("settings_toggle"), () =>
            {
                Core.Compat.CompatMode.Cycle();
                RefreshNow();   // 立刻重绘：模式与依据都要当场可见
            }, 120f);

            // ⑥-b 【2026-10-25】外交大修模式位：自动 / 强制开 / 强制关。
            //   用户口径「帝盒和外交大修冲突，只考虑有外交大修的情况」；这一行是**唯一退路**：
            //   强制关 ⇒ 税链城主分支收回来（不平白让位），法典页回到我们自己的 27 条。
            //   ⚠️ 与上面帝盒那一行互不影响（两个模式位分开）；没装外交大修且没被强制时整块不出现。
            try
            {
                bool dujVisible = Core.Compat.CompatMode.DujDetected
                    || Core.Compat.CompatMode.DujState != Core.Compat.CompatMode.State.Auto;
                if (dujVisible)
                {
                    AddDivider(UIStyles.Divider);
                    AddLine(UIHelpers.Lf("settings_duj", UIHelpers.L(Core.Compat.CompatMode.DujStateKey())),
                        Core.Compat.CompatMode.DujActive ? UIStyles.Positive : UIStyles.TextPrimary, 12f);
                    AddLine(UIHelpers.L("settings_duj_hint"), UIStyles.TextMuted, 11f);
                    var rowDuj = NewRow();
                    AddRowButton(rowDuj, UIHelpers.L("settings_toggle"), () =>
                    {
                        Core.Compat.CompatMode.CycleDuj();
                        RefreshNow();
                    }, 120f);
                }
            }
            catch (System.Exception) { }

            // ⑦ 【2026-10-23】排行榜口径：王国榜 / 帝国榜（帝国榜用帝盒 Empire.CurrentMoney）
            //   【2026-10-24】必须是**装了帝盒**才显示：只有外交大修在场时帝国榜没有数据源。
            if (Core.Compat.CompatMode.EcDetected)
            {
                AddDivider(UIStyles.Divider);
                Services.UiPrefs.Load();
                bool empireRank = Services.UiPrefs.RankMode == 1;
                AddLine(UIHelpers.Lf("settings_rankmode",
                        UIHelpers.L(empireRank ? "overview_empires" : "overview_kingdoms")), UIStyles.TextPrimary, 12f);
                var rowRank = NewRow();
                AddRowButton(rowRank, UIHelpers.L("settings_toggle"), () =>
                {
                    Services.UiPrefs.Load();
                    Services.UiPrefs.RankMode = Services.UiPrefs.RankMode == 1 ? 0 : 1;
                    Services.UiPrefs.Save();
                    RefreshNow();
                    EconomyHUD.Instance?.RefreshAllTexts();
                }, 120f);
            }
            AddDivider(UIStyles.Divider);
            AddLine(UIHelpers.L("settings_hint_game"), Muted, 11f);
            AddLine(UIHelpers.L("settings_hint_keys"), Muted, 11f);
        }

        private static void ChangeScale(float pDelta)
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
            btn.onClick.AddListener(() =>
            {
                try { pOnClick(); } catch (System.Exception) { }
                RefreshNow();
            });
        }
    }
}
