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
    ///   · 界面缩放（ui_scale，0.8–1.6，步进 0.1）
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

        private const float PanelWidth = 460f;
        private const float PanelHeight = 380f;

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
            }, 190f);

            AddDivider(UIStyles.Divider);
            AddLine(UIHelpers.L("settings_hint_game"), Muted, 11f);
            AddLine(UIHelpers.L("settings_hint_keys"), Muted, 11f);
        }

        private static void ChangeScale(float pDelta)
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null) return;
            cfg.UiScale = Mathf.Clamp(cfg.UiScale + pDelta, 0.8f, 1.6f);
            try
            {
                SideBar.EnsureBuilt();                        // 侧栏按新比例重建
                EconomyHUD.Instance?.RefreshAllTexts();
            }
            catch (System.Exception) { }
        }

        // ───────────────────────── 行/按钮小工具（本窗口自足，不改基类） ─────────────────────────

        private RectTransform NewRow()
        {
            var go = new GameObject("SettingRow", typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_content.transform, false);
            rt.sizeDelta = new Vector2(0f, Fs(30f));
            _lines.Add(go);
            return rt;
        }

        private void AddRowButton(RectTransform pRow, string pLabel, Action pOnClick, float pWidth)
        {
            var btn = UIHelpers.CreateButton(pLabel, pRow, pWidth, Fs(26f), _gameFont, BtnColor, Fs(12f));
            var rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            // 逐个右移，形成一行里的横排按钮
            float x = 0f;
            for (int i = 0; i < pRow.childCount - 1; i++)
            {
                var c = pRow.GetChild(i) as RectTransform;
                if (c != null) x += c.sizeDelta.x + 6f;
            }
            rt.anchoredPosition = new Vector2(x, 0f);
            btn.onClick.AddListener(() =>
            {
                try { pOnClick(); } catch (System.Exception) { }
                RefreshNow();
            });
        }
    }
}
