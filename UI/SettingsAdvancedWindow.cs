using System;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-12-08 · 模组设置二级页面】用户要求：「模组设置里加一个高级选项，点开后打开一个二级页面，
    /// 把能设置的东西都塞里面，外面仍保持尽可能少的可设置项」。
    ///
    /// ## 结构
    ///   外层 <see cref="SettingsWindow"/> 只剩 5 项；本页按 7 组排列（画面 / 地图 / 商队 / 经济 / 军事 /
    ///   兼容 / 调试），每组一个 Section 标题。
    ///
    /// ## 滚动
    ///   内容区照 <c>CabinetPaperWindow.MakeScrollList</c> 的口径：
    ///   ScrollRect + RectMask2D + VerticalLayoutGroup + ContentSizeFitter(vertical=PreferredSize)，
    ///   另外补一条**恒可见的滚动条**（宽 ≥ 6px）—— 条目多到放不下时必须看得出「下面还有」。
    ///
    /// ## 行
    ///   行内三段固定宽：标签吃剩余宽（flexibleWidth=1，超宽自动缩字号，绝不被按钮压住）｜当前值（固定宽）
    ///   ｜按钮（各固定 56，ui_scale 下等比缩放）。
    ///
    /// ## 写入口
    ///   配置写回一律走 <see cref="SettingsWindow"/> 的 static 方法或本页的 ToggleCfg/StepCfg；
    ///   【2026-12-08 已作废的旧纪律】本页原先遵守「NML 设置面 ≤ 10 项」⇒ 不新增 config.json 键位。
    ///   用户现在明确要求**所有设置都进 NML**，所以 NML 侧已有 economy_general（10 项）+ economy_advanced（24 项）
    ///   两个分组；本页改成同一批键的**镜像 / 兜底**入口（NML 未装时它是唯一入口，功能一个都不删）。
    ///
    /// ## 生命周期
    ///   <see cref="Open"/> 建窗、<see cref="CloseAndDestroy"/> 关窗即销毁；
    ///   外层窗口一隐藏就把本页收掉，不留孤儿 GameObject。
    /// </summary>
    internal sealed class SettingsAdvancedWindow : FloatingWindow
    {
        private static SettingsAdvancedWindow _instance;

        internal static SettingsAdvancedWindow Instance => _instance;

        private const float PanelWidth = 660f;
        private const float PanelHeight = 560f;

        // ── 行内三段固定宽 ──
        private const float BtnW = 56f;        // 行内按钮固定宽（乘 ui_scale）
        private const float ValW = 104f;       // 当前值固定宽（乘 ui_scale）
        private const float RowH = 28f;        // 行高
        private const float SectionH = 26f;    // 分组标题高
        private const float BtnH = 24f;        // 行内按钮高
        private const float NoteH = 34f;       // 说明行高（可容两行）
        private const float ScrollBarW = 7f;   // 滚动条宽（必须 ≥ 6px）

        private static readonly Color BtnColor = new Color(0.35f, 0.35f, 0.4f, 0.85f);
        private static readonly Color SectionColor = UIStyles.Gold;
        private static readonly Color ValueOn = UIStyles.Positive;
        private static readonly Color ValueOff = UIStyles.TextMuted;

        private GameObject _scrollRoot;

        // ── 配置取值小工具（配置单例可能为空：窗口可以在进世界前被打开）──
        private static UnrestConfig Cfg
        {
            get { try { return UnrestConfig.Instance; } catch (Exception) { return null; } }
        }

        // ===== 开 / 关 =====

        /// <summary>打开二级页（已存在就前置，不叠第二个）。</summary>
        internal static void Open()
        {
            try
            {
                if (_instance != null) { _instance.Show(); return; }
                var w = CreateWindow<SettingsAdvancedWindow>("EconomySettingsAdvanced");
                _instance = w;
                w.Show();
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 关窗即销毁（不留孤儿 GameObject）。
        /// **不播滑出动画、也不改暂停/可见性标志**：这两个标志归外层设置窗口管；
        /// 二级页单独把它们翻成 false，会出现「外面还开着窗、游戏却不再暂停」。
        /// </summary>
        internal static void CloseAndDestroy()
        {
            var w = _instance;
            _instance = null;
            if (w == null) return;
            try { w.SilentTeardown(); } catch (Exception) { }
        }

        /// <summary>基类 X / 世界退出等所有关窗路径统一走销毁（不留 DontDestroyOnLoad 残留）。</summary>
        public override void Hide()
        {
            CloseAndDestroy();
        }

        /// <summary>只拆自己：停数值滚动 → 清子物体 → 销毁本体（异常全吞，拆窗不许把游戏搞崩）。</summary>
        private void SilentTeardown()
        {
            try { StopNumberAnimations(true); } catch (Exception) { }
            try
            {
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    var ch = transform.GetChild(i);
                    if (ch != null) Destroy(ch.gameObject);
                }
            }
            catch (Exception) { }
            try { Destroy(gameObject); } catch (Exception) { }
        }

        // ===== 基类契约 =====

        protected override string WindowName => "EconomySettingsAdvanced";
        protected override float SortingOrder => 10100;          // 压在一级设置窗口之上
        protected override string TitleKey => "settings_advanced_title";
        protected override Vector2 AnchorMin => new Vector2(0.5f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(0.5f, 0.5f);
        protected override Vector2 Pivot => new Vector2(0.5f, 0.5f);
        protected override Vector2 AnchoredPosition => new Vector2(64f, -16f);
        protected override Vector2 Size => new Vector2(PanelWidth, PanelHeight);
        protected override Color BgColor => UIStyles.PanelBg;
        protected override bool UseVanillaSkin => true;

        public override void RefreshNow()
        {
            try
            {
                if (_panelRoot == null) return;
                if (_scrollRoot != null)
                {
                    _scrollRoot.SetActive(false);      // 先隐藏再销毁：避免重建那一帧新旧两套同时参与布局
                    Destroy(_scrollRoot);
                }
                _scrollRoot = null;
                BuildPage();
            }
            catch (Exception) { }
        }

        public override void RefreshAllTexts()
        {
            base.RefreshAllTexts();
            if (_visible && _panelRoot != null) RefreshNow();
        }

        // 【注意】关窗路径不重写 OnVisibilityChanged：销毁统一由 Hide() 重写接管（见上），
        //   两条入口同时生效会导致「Hide → 销毁 → 回调再销毁」的重复拆解。

        // ===== 页面 =====

        private void BuildPage()
        {
            var root = MakeScrollArea();
            if (root == null) return;

            // 【2026-12-08 用户要求】所有项已并入 NML 的模组设置（管理模组 → 齿轮 → economy_general /
            //   economy_advanced 两个分组）。本页保留成**镜像 / 兜底**：NML 未装时它是唯一入口，
            //   装了就以 NML 那边为准（两边读写的是同一批 UnrestConfig 字段，不会各存一份状态）。
            NoteRow(root, UIHelpers.L("settings_nml_mirror_note"));

            // ── 画面 ──
            Section(root, "settings_group_visual");
            // 这两项外层页也显示 ⇒ 点完顺手刷新外层，免得「二级页已是 1.5、外面还写着 1.2」
            StepRow(root, "settings_scale", ScaleText(), pUp =>
            {
                SettingsWindow.ChangeScale(pUp ? 0.1f : -0.1f);
                try { SettingsWindow.Instance?.RefreshNow(); } catch (Exception) { }
            });
            ToggleRow(root, "settings_anim", () => UiPrefs.Animations, () =>
            {
                SettingsWindow.ToggleAnimations();
                try { SettingsWindow.Instance?.RefreshNow(); } catch (Exception) { }
            });
            ActionRow(root, "sidebar_reset", "settings_reset_action", () =>
            {
                try { EconomyHUD.Instance?.ResetLayout(); } catch (Exception) { }
            });
            ToggleRow(root, "settings_perf",
                () => { var c = Cfg; return c != null && c.PerfDiagnosticsEnabled; },
                SettingsWindow.TogglePerfDiagnostics);

            // ── 地图 ──
            Section(root, "settings_group_map");
            ToggleCfg(root, "settings_smooth_border", c => c.SmoothBorderEnabled, (c, v) => c.SmoothBorderEnabled = v, "smooth_border_enabled");
            ToggleCfg(root, "settings_steel_yield", c => c.SmoothBorderOverSteelAtlas, (c, v) => c.SmoothBorderOverSteelAtlas = v, "smooth_border_over_steel_atlas");
            ToggleCfg(root, "settings_hoi4_labels", c => c.Hoi4LabelsEnabled, (c, v) => c.Hoi4LabelsEnabled = v, "hoi4_labels_enabled");
            StepCfg(root, "settings_city_scale", c => c.Hoi4LabelCityScale, (c, v) => c.Hoi4LabelCityScale = v, 0.02f, 0.15f, 2.0f, "hoi4_label_city_scale", 2);
            StepCfg(root, "settings_country_scale", c => c.Hoi4LabelScale, (c, v) => c.Hoi4LabelScale = v, 0.05f, 0.4f, 3.0f, "hoi4_label_scale", 2);
            ToggleRow(root, SettingsWindow.KeyArmyLabel,
                () => { try { return Core.Military.ArmyRegistry.MapLabelEnabled; } catch (Exception) { return false; } },
                SettingsWindow.ToggleArmyLabel);
            ToggleRow(root, "settings_gdp_nameplate",
                () => { try { return Core.NameplateGdp.Enabled; } catch (Exception) { return false; } },
                () => { try { Core.NameplateGdp.Enabled = !Core.NameplateGdp.Enabled; } catch (Exception) { } });

            // ── 商队 ──
            // 【2026-12-08 用户问「为什么商队无法隐藏」】「商队显示」= 画不画（本页这一行），
            //   「商队派发」= 生不生成。两个开关分开，关显示不影响经济行为。
            Section(root, "settings_group_caravan");
            ToggleCfg(root, "settings_caravan_visible", c => c.CaravanVisible, (c, v) => c.CaravanVisible = v, "caravan_visible");
            ToggleCfg(root, "settings_caravan_dispatch", c => c.CaravanEnabled, (c, v) => c.CaravanEnabled = v, "caravan_enabled");
            StepCfg(root, "settings_caravan_per_kingdom", c => c.CaravanPerKingdom, (c, v) => c.CaravanPerKingdom = Mathf.RoundToInt(v), 1f, 0f, 40f, "caravan_per_kingdom", 0);
            StepCfg(root, "settings_caravan_max", c => c.CaravanGlobalMax, (c, v) => c.CaravanGlobalMax = Mathf.RoundToInt(v), 10f, 0f, 1000f, "caravan_max_inflight", 0);   // 【2026-12-13 修·通路审查】原键 caravan_global_max 与 NML 注册 Id 不符，写回查不到 item ⇒ 改完不落盘;
            ToggleCfg(root, "settings_sea_trade", c => c.SeaTradeEnabled, (c, v) => c.SeaTradeEnabled = v, "sea_trade_enabled");

            // ── 经济 ──
            Section(root, "settings_group_economy");
            StepCfg(root, "settings_estates_interval", c => c.EstatesRecomputeYears, (c, v) => c.EstatesRecomputeYears = Mathf.RoundToInt(v), 1f, 1f, 10f, "estates_recompute_years", 0);
            StepCfg(root, "settings_market_interval", c => c.MarketRecomputeYears, (c, v) => c.MarketRecomputeYears = Mathf.RoundToInt(v), 1f, 1f, 10f, "market_recompute_years", 0);
            ToggleCfg(root, "settings_price_level", c => c.PriceLevelEnabled, (c, v) => c.PriceLevelEnabled = v, "price_level_enabled");
            ToggleCfg(root, "settings_royal_trust", c => c.RoyalTrustEnabled, (c, v) => c.RoyalTrustEnabled = v, "royal_trust_enabled");
            CycleRow(root, "settings_royal_trust_diff", TrustLevelText(), () =>
            {
                var c = Cfg;
                if (c == null) return;
                c.RoyalTrustDifficulty = (c.RoyalTrustDifficulty + 1) % 3;
                try { EconomyConfigCallbacks.SetConfigInt("royal_trust_difficulty", c.RoyalTrustDifficulty); } catch (Exception) { }
            });
            NoteRow(root, UIHelpers.L("settings_royal_trust_hint"));

            // ── 军事 ──
            Section(root, "settings_group_military");
            ToggleCfg(root, "settings_tech_armory", c => c.TechArmoryEnabled, (c, v) => c.TechArmoryEnabled = v, "tech_armory_enabled");
            NoteRow(root, UIHelpers.L("settings_armory_price"));
            NoteRow(root, UIHelpers.Lf("settings_mobilize_uplift", UpliftText()));

            // ── 兼容 ──
            Section(root, "settings_group_compat");
            NoteRow(root, UIHelpers.Lf("settings_compat_each", FlagsLine()));
            NoteRow(root, UIHelpers.Lf("settings_compat_yield", YieldLine()));
            ToggleRow(root, SettingsWindow.KeyCompat,
                () => { try { return Core.Compat.ModFlags.Empirecraft || Core.Compat.ModFlags.ModernWar || Core.Compat.ModFlags.Diplomacy; } catch (Exception) { return false; } },
                SettingsWindow.CycleCompat);
            // 外交大修：没装又没强制时整块不出现（口径与旧设置窗一致，判定收在 SettingsWindow.DujRowVisible）
            try
            {
                if (SettingsWindow.DujRowVisible())
                {
                    ToggleRow(root, SettingsWindow.KeyDuj,
                        () => { try { return Core.Compat.ModFlags.Diplomacy; } catch (Exception) { return false; } },
                        SettingsWindow.CycleDuj);
                    NoteRow(root, UIHelpers.L(SettingsWindow.KeyDujHint));
                }
            }
            catch (Exception) { }
            // 排行榜口径（帝国榜数据来自帝盒 ⇒ 只有帝盒在场才有意义）
            try
            {
                if (Core.Compat.CompatMode.EcDetected)
                    CycleRow(root, SettingsWindow.KeyRankMode, RankModeText(), SettingsWindow.ToggleRankMode);
            }
            catch (Exception) { }
            ToggleRow(root, SettingsWindow.KeyKingdomLinks,
                () => { try { return UiPrefs.KingdomPanelLinksEnabled; } catch (Exception) { return false; } },
                SettingsWindow.ToggleKingdomLinks);
            NoteRow(root, UIHelpers.L("settings_hint_game"));
            NoteRow(root, UIHelpers.L("settings_hint_keys"));
            WideButtonRow(root, "settings_reset_default", ResetCompatToAuto);

            // ── 调试 ──
            Section(root, "settings_group_debug");
            CycleRow(root, "settings_log_verbosity", LogVerbosityText(), () => WriteLogVerbosity(NextLogVerbosity(ReadLogVerbosity())));
        }

        /// <summary>
        /// 建滚动区：ScrollRect + RectMask2D + ContentSizeFitter 口径照 CabinetPaperWindow.MakeScrollList，
        /// 另加一条**恒可见**的竖向滚动条（宽 ScrollBarW，≥6px）。
        /// 高度取「窗口可用高度」：外层内容区本身就是滚动容器，但它只放这一块 ⇒ 内外都不产生双滚动。
        /// </summary>
        private RectTransform MakeScrollArea()
        {
            if (_content == null) return null;
            try
            {
                float viewH = Mathf.Max(160f, Size.y - BelowTitleOffset - Padding - SkinBottomInset - 6f);

                var rootGo = new GameObject("AdvScroll", typeof(RectTransform), typeof(LayoutElement), typeof(ScrollRect));
                var rootRt = rootGo.GetComponent<RectTransform>();
                rootRt.SetParent(_content.transform, false);
                var le = rootGo.GetComponent<LayoutElement>();
                le.minWidth = 0f;
                le.preferredWidth = 0f;
                le.flexibleWidth = 1f;
                le.minHeight = viewH;
                le.preferredHeight = viewH;
                le.flexibleHeight = 0f;
                _scrollRoot = rootGo;

                float barW = Mathf.Max(6f, Fs(ScrollBarW));

                // 视口：α=1/255 的命中图（α=0 会把 RectMask2D 一起废掉）+ 遮罩
                var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
                var vpRt = vpGo.GetComponent<RectTransform>();
                vpRt.SetParent(rootRt, false);
                vpRt.anchorMin = Vector2.zero;
                vpRt.anchorMax = Vector2.one;
                vpRt.offsetMin = Vector2.zero;
                vpRt.offsetMax = new Vector2(-(barW + 6f), 0f);
                var vimg = vpGo.GetComponent<Image>();
                vimg.sprite = null;
                vimg.type = Image.Type.Simple;
                vimg.color = new Color(0f, 0f, 0f, 1f / 255f);
                vimg.raycastTarget = true;

                // 内容：VerticalLayoutGroup + ContentSizeFitter（多高就是多高，超出由遮罩裁、由滚动露出来）
                var cGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                var cRt = cGo.GetComponent<RectTransform>();
                cRt.SetParent(vpRt, false);
                cRt.anchorMin = new Vector2(0f, 1f);
                cRt.anchorMax = new Vector2(1f, 1f);
                cRt.pivot = new Vector2(0.5f, 1f);
                cRt.sizeDelta = Vector2.zero;
                cRt.anchoredPosition = Vector2.zero;
                var vlg = cGo.GetComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(2, 2, 2, 8);
                vlg.spacing = Fs(4f);
                vlg.childAlignment = TextAnchor.UpperLeft;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;
                var csf = cGo.GetComponent<ContentSizeFitter>();
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

                // 滚动条：右侧竖条，恒可见（Permanent）
                var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
                var sbRt = sbGo.GetComponent<RectTransform>();
                sbRt.SetParent(rootRt, false);
                sbRt.anchorMin = new Vector2(1f, 0f);
                sbRt.anchorMax = new Vector2(1f, 1f);
                sbRt.pivot = new Vector2(1f, 0.5f);
                sbRt.anchoredPosition = Vector2.zero;
                sbRt.sizeDelta = new Vector2(barW, 0f);
                var sbBg = sbGo.GetComponent<Image>();
                sbBg.color = new Color(0.16f, 0.17f, 0.21f, 0.9f);
                sbBg.raycastTarget = true;

                var hGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
                var hRt = hGo.GetComponent<RectTransform>();
                hRt.SetParent(sbRt, false);
                hRt.anchorMin = Vector2.zero;
                hRt.anchorMax = Vector2.one;
                hRt.offsetMin = Vector2.zero;
                hRt.offsetMax = Vector2.zero;
                var hImg = hGo.GetComponent<Image>();
                hImg.color = new Color(0.79f, 0.63f, 0.29f, 0.95f);
                hImg.raycastTarget = true;

                var sb = sbGo.GetComponent<Scrollbar>();
                sb.handleRect = hRt;
                sb.targetGraphic = hImg;
                sb.direction = Scrollbar.Direction.BottomToTop;
                sb.size = 0.4f;
                sb.value = 1f;
                sb.navigation = new Navigation { mode = Navigation.Mode.None };

                var sr = rootGo.GetComponent<ScrollRect>();
                sr.viewport = vpRt;
                sr.content = cRt;
                sr.horizontal = false;
                sr.vertical = true;
                sr.movementType = ScrollRect.MovementType.Clamped;
                sr.scrollSensitivity = Fs(26f);
                sr.verticalScrollbar = sb;
                sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
                sr.verticalScrollbarSpacing = 4f;

                return cRt;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ===== 行构件 =====

        private void Section(RectTransform pParent, string pLabelKey)
        {
            try
            {
                var go = UIHelpers.CreateText(UIHelpers.L(pLabelKey), pParent, Fs(12.5f), SectionColor, _gameFont, Fs(SectionH), "Section");
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = Fs(SectionH);
                le.preferredHeight = Fs(SectionH);
                le.flexibleHeight = 0f;
                var t = go.GetComponent<Text>();
                if (t != null) { t.horizontalOverflow = HorizontalWrapMode.Wrap; t.fontStyle = FontStyle.Bold; }
            }
            catch (Exception) { }
        }

        /// <summary>说明行（占满整行、可换行）：用于「各模组在场」「让位状态」「提示」这类整句文案。</summary>
        private void NoteRow(RectTransform pParent, string pText)
        {
            try
            {
                var go = UIHelpers.CreateText(pText, pParent, Fs(11f), UIStyles.TextMuted, _gameFont, Fs(NoteH), "Note");
                var t = go.GetComponent<Text>();
                if (t != null)
                {
                    t.horizontalOverflow = HorizontalWrapMode.Wrap;
                    t.verticalOverflow = VerticalWrapMode.Truncate;
                    t.alignment = TextAnchor.MiddleLeft;
                }
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = Fs(NoteH);
                le.preferredHeight = Fs(NoteH);
                le.flexibleHeight = 0f;
            }
            catch (Exception) { }
        }

        /// <summary>行容器：标签（吃剩余宽，超宽自动缩字号）｜值（固定宽）｜按钮（固定宽）。</summary>
        private RectTransform NewRow(RectTransform pParent, string pLabel, out Text pValue)
        {
            pValue = null;
            var go = new GameObject("AdvRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(pParent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = Fs(RowH);
            le.preferredHeight = Fs(RowH);
            le.flexibleHeight = 0f;
            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.spacing = Fs(4f);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            // 标签：flexibleWidth=1 吃掉剩余宽度；bestFit 保证长名字自动缩字号，绝不被右侧按钮压住
            var lg = UIHelpers.CreateText(pLabel, go.transform, Fs(11.5f), UIStyles.TextPrimary, _gameFont, Fs(RowH), "Label");
            var lt = lg.GetComponent<Text>();
            if (lt != null)
            {
                lt.horizontalOverflow = HorizontalWrapMode.Overflow;
                lt.verticalOverflow = VerticalWrapMode.Truncate;
                lt.resizeTextForBestFit = true;
                lt.resizeTextMinSize = Mathf.Max(8, Mathf.RoundToInt(Fs(8f)));
                lt.resizeTextMaxSize = Mathf.RoundToInt(Fs(11.5f));
                lt.alignment = TextAnchor.MiddleLeft;
            }
            var lle = lg.AddComponent<LayoutElement>();
            lle.minWidth = Fs(60f);
            lle.preferredWidth = 0f;
            lle.flexibleWidth = 1f;
            lle.minHeight = Fs(RowH);
            lle.preferredHeight = Fs(RowH);

            // 当前值：固定宽、右对齐、不换行（放不下就缩字号，绝不吃掉标签）
            var vg = UIHelpers.CreateText("", go.transform, Fs(11.5f), UIStyles.TextSecondary, _gameFont, Fs(RowH), "Value");
            var vt = vg.GetComponent<Text>();
            if (vt != null)
            {
                vt.alignment = TextAnchor.MiddleRight;
                vt.horizontalOverflow = HorizontalWrapMode.Overflow;
                vt.resizeTextForBestFit = true;
                vt.resizeTextMinSize = Mathf.Max(8, Mathf.RoundToInt(Fs(8f)));
                vt.resizeTextMaxSize = Mathf.RoundToInt(Fs(11.5f));
            }
            var vle = vg.AddComponent<LayoutElement>();
            vle.minWidth = Fs(ValW);
            vle.preferredWidth = Fs(ValW);
            vle.flexibleWidth = 0f;
            vle.minHeight = Fs(RowH);
            vle.preferredHeight = Fs(RowH);
            pValue = vt;
            return rt;
        }

        /// <summary>行内按钮（固定 56 × ui_scale）：点完立刻整页重建，值当场可见。</summary>
        private void RowButton(RectTransform pRow, string pLabel, Action pAction)
        {
            try
            {
                float w = Fs(BtnW);
                var btn = UIHelpers.CreateButton(pLabel, pRow, w, Fs(BtnH), _gameFont, BtnColor, Fs(11f));
                btn.gameObject.name = "RowBtn";
                var le = btn.gameObject.GetComponent<LayoutElement>();
                if (le == null) le = btn.gameObject.AddComponent<LayoutElement>();
                le.minWidth = w;
                le.preferredWidth = w;
                le.flexibleWidth = 0f;
                le.minHeight = Fs(BtnH);
                le.preferredHeight = Fs(BtnH);
                AttachButtonFeedback(btn);
                btn.onClick.AddListener(() =>
                {
                    try { pAction(); } catch (Exception) { }
                    RefreshNow();
                });
            }
            catch (Exception) { }
        }

        /// <summary>整行宽按钮（「一键回到默认」这类主操作，不做成 56px 小按钮）。</summary>
        private void WideButtonRow(RectTransform pParent, string pLabelKey, Action pAction)
        {
            try
            {
                var btn = UIHelpers.CreateButton(UIHelpers.L(pLabelKey), pParent, 0f, Fs(30f), _gameFont, UIStyles.GoldDeep, Fs(12.5f));
                btn.gameObject.name = "WideBtn";
                var le = btn.gameObject.GetComponent<LayoutElement>();
                if (le == null) le = btn.gameObject.AddComponent<LayoutElement>();
                le.minWidth = 0f;
                le.preferredWidth = 0f;
                le.flexibleWidth = 1f;
                le.minHeight = Fs(30f);
                le.preferredHeight = Fs(30f);
                le.flexibleHeight = 0f;
                AttachButtonFeedback(btn);
                btn.onClick.AddListener(() =>
                {
                    try { pAction(); } catch (Exception) { }
                    RefreshNow();
                });
            }
            catch (Exception) { }
        }

        // ===== 四类行 =====

        /// <summary>开关行：右侧「开/关」+ 一个「切换」按钮。</summary>
        private void ToggleRow(RectTransform pParent, string pLabelKey, Func<bool> pGet, Action pFlip)
        {
            try
            {
                bool on = SafeGet(pGet);
                Text v;
                var row = NewRow(pParent, UIHelpers.L(pLabelKey), out v);
                PaintBool(v, on);
                RowButton(row, UIHelpers.L("settings_toggle"), pFlip);
            }
            catch (Exception) { }
        }

        /// <summary>开关行（配置字段版）：切换后写字段 + Best-effort 写回 config.json。</summary>
        private void ToggleCfg(RectTransform pParent, string pLabelKey,
            Func<UnrestConfig, bool> pGet, Action<UnrestConfig, bool> pSet, string pConfigKey)
        {
            try
            {
                var c = Cfg;
                bool on = false;
                try { on = c != null && pGet(c); } catch (Exception) { }
                Text v;
                var row = NewRow(pParent, UIHelpers.L(pLabelKey), out v);
                PaintBool(v, on);
                RowButton(row, UIHelpers.L("settings_toggle"), () =>
                {
                    var cc = Cfg;
                    if (cc == null) return;
                    bool nv = !on;
                    try { pSet(cc, nv); } catch (Exception) { }
                    if (!string.IsNullOrEmpty(pConfigKey))
                    {
                        try { EconomyConfigCallbacks.SetConfigBool(pConfigKey, nv); } catch (Exception) { }
                    }
                });
            }
            catch (Exception) { }
        }

        /// <summary>+/- 行（直接回调版，如界面缩放）。</summary>
        private void StepRow(RectTransform pParent, string pLabelKey, string pValueText, Action<bool> pStep)
        {
            try
            {
                Text v;
                var row = NewRow(pParent, UIHelpers.L(pLabelKey), out v);
                if (v != null) { v.text = pValueText; v.color = UIStyles.TextPrimary; }
                RowButton(row, "−", () => pStep(false));
                RowButton(row, "+", () => pStep(true));
            }
            catch (Exception) { }
        }

        /// <summary>+/- 行（配置数值版）：步进后钳到 [min,max]。</summary>
        private void StepCfg(RectTransform pParent, string pLabelKey,
            Func<UnrestConfig, float> pGet, Action<UnrestConfig, float> pSet,
            float pStep, float pMin, float pMax, string pConfigKey, int pDecimals)
        {
            try
            {
                var c = Cfg;
                float now = 0f;
                try { if (c != null) now = pGet(c); } catch (Exception) { }
                Text v;
                var row = NewRow(pParent, UIHelpers.L(pLabelKey), out v);
                if (v != null)
                {
                    v.text = pDecimals > 0 ? now.ToString("F" + pDecimals) : Mathf.RoundToInt(now).ToString();
                    v.color = UIStyles.TextPrimary;
                }
                RowButton(row, "−", () => StepApply(pGet, pSet, -pStep, pMin, pMax, pConfigKey));
                RowButton(row, "+", () => StepApply(pGet, pSet, pStep, pMin, pMax, pConfigKey));
            }
            catch (Exception) { }
        }

        private static void StepApply(Func<UnrestConfig, float> pGet, Action<UnrestConfig, float> pSet,
            float pDelta, float pMin, float pMax, string pConfigKey)
        {
            try
            {
                var c = Cfg;
                if (c == null) return;
                float v = Mathf.Clamp(pGet(c) + pDelta, pMin, pMax);
                pSet(c, v);
                if (!string.IsNullOrEmpty(pConfigKey))
                {
                    try { EconomyConfigCallbacks.SetConfigFloat(pConfigKey, v); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        /// <summary>循环行（难易度 / 日志档位这类多态值）：右侧显示当前档位名 + 一个「切换」按钮。</summary>
        private void CycleRow(RectTransform pParent, string pLabelKey, string pValueText, Action pNext)
        {
            try
            {
                Text v;
                var row = NewRow(pParent, UIHelpers.L(pLabelKey), out v);
                if (v != null) { v.text = pValueText; v.color = UIStyles.TextPrimary; }
                RowButton(row, UIHelpers.L("settings_toggle"), pNext);
            }
            catch (Exception) { }
        }

        /// <summary>动作行：左侧名称 + 一个 56px 按钮（面板位置重置这类一次性动作）。</summary>
        private void ActionRow(RectTransform pParent, string pLabelKey, string pButtonKey, Action pAction)
        {
            try
            {
                Text v;
                var row = NewRow(pParent, UIHelpers.L(pLabelKey), out v);
                if (v != null) { v.text = string.Empty; v.color = ValueOff; }
                RowButton(row, UIHelpers.L(pButtonKey), pAction);
            }
            catch (Exception) { }
        }

        private void PaintBool(Text pText, bool pOn)
        {
            try
            {
                if (pText == null) return;
                pText.text = UIHelpers.L(pOn ? "cab_econ_on" : "cab_econ_off");
                pText.color = pOn ? ValueOn : ValueOff;
            }
            catch (Exception) { }
        }

        private static bool SafeGet(Func<bool> pGet)
        {
            try { return pGet != null && pGet(); } catch (Exception) { return false; }
        }

        // ===== 各行的取值文案 =====

        private static string ScaleText()
        {
            var c = Cfg;
            return c != null ? c.UiScale.ToString("F1") : "1.2";
        }

        private static string TrustLevelText()
        {
            int lv = 1;
            try { var c = Cfg; if (c != null) lv = Mathf.Clamp(c.RoyalTrustDifficulty, 0, 2); } catch (Exception) { }
            return UIHelpers.L("settings_trust_level_" + lv);
        }

        /// <summary>排行榜口径文案（王国榜 / 帝国榜）。</summary>
        private static string RankModeText()
        {
            try
            {
                UiPrefs.Load();
                return UIHelpers.L(UiPrefs.RankMode == 1 ? "overview_empires" : "overview_kingdoms");
            }
            catch (Exception) { return "?"; }
        }

        /// <summary>
        /// 动员期军饷**倍率**（1.30 = 上浮 30%）。
        /// 【2026-12-08】倍率本身已由 NML 高级设置 mobilize_salary_mult 驱动（ArmyMobilization.UpliftRate
        /// 不再是 const，而是从 UnrestConfig.MobilizeSalaryMultiplier 派生的上浮比例），
        /// 所以这里读到的就是**当前生效值**；本页只做只读展示，改去 NML 那边改。
        /// </summary>
        private static string UpliftText()
        {
            try { return (1f + Core.Military.ArmyMobilization.UpliftRate).ToString("F2"); }
            catch (Exception) { return "1.30"; }
        }

        /// <summary>七家模组在场表（AW3 / 帝盒 / 外交 / 近代 / Civ / CG / WF …）。</summary>
        private static string FlagsLine()
        {
            try { return Core.Compat.ModFlags.Line(); }
            catch (Exception) { return "?"; }
        }

        /// <summary>让位状态：兼容模式 + 外交大修两个模式位（StateKey/DujStateKey 返回的是**语言键**，这里翻成文案）。</summary>
        private static string YieldLine()
        {
            try
            {
                return UIHelpers.L(Core.Compat.CompatMode.StateKey()) + " · " + UIHelpers.L(Core.Compat.CompatMode.DujStateKey());
            }
            catch (Exception) { return "?"; }
        }

        // ===== 兼容：一键回到默认（两个模式位都回「自动」）=====

        /// <summary>
        /// 「一键回到默认」= 兼容模式与外交大修两个模式位都回 <c>Auto</c>（自动探测）。
        /// 用 Cycle 逐档转回自动（有上限，防枚举意外导致死循环），不直接写私有状态。
        /// </summary>
        private static void ResetCompatToAuto()
        {
            try
            {
                for (int i = 0; i < 4 && Core.Compat.CompatMode.Current != Core.Compat.CompatMode.State.Auto; i++)
                    Core.Compat.CompatMode.Cycle();
                for (int i = 0; i < 4 && Core.Compat.CompatMode.DujState != Core.Compat.CompatMode.State.Auto; i++)
                    Core.Compat.CompatMode.CycleDuj();
            }
            catch (Exception) { }
        }

        // ===== 调试：日志详细度 =====

        // 【并行交付】分级后端（UnrestConfig.LogVerbosity + RuntimeLog.Log(string, LogLevel)）由另一工位实现。
        // 本页用反射接住它：后端一落地就自动生效；没落地时这一行仍能四档循环，并把值 Best-effort 写进
        // config.json 的 log_verbosity 键、同时在 runtime.log 留一行自证。
        private const int LogVerbosityDefault = 2;
        private static System.Reflection.FieldInfo _lvField;
        private static bool _lvFieldTried;
        private static int _lvFallback = LogVerbosityDefault;

        internal static int ReadLogVerbosity()
        {
            try
            {
                if (!_lvFieldTried)
                {
                    _lvFieldTried = true;
                    _lvField = typeof(UnrestConfig).GetField("LogVerbosity",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
                var c = Cfg;
                if (c != null && _lvField != null && _lvField.FieldType == typeof(int))
                    return Mathf.Clamp((int)_lvField.GetValue(c), 0, 3);
            }
            catch (Exception) { }
            return _lvFallback;
        }

        internal static void WriteLogVerbosity(int pValue)
        {
            try
            {
                _lvFallback = Mathf.Clamp(pValue, 0, 3);
                var c = Cfg;
                if (c != null && _lvField != null && _lvField.FieldType == typeof(int))
                    _lvField.SetValue(c, _lvFallback);
            }
            catch (Exception) { }
            try { EconomyConfigCallbacks.SetConfigInt("log_verbosity", _lvFallback); } catch (Exception) { }
            SelfProveLogVerbosity(_lvFallback);
        }

        // 【2026-12-08 用户要求】三档即可：关闭 / 简略 / 全部（后端仍用 0–3 阈值，1「仅错误」不再暴露给玩家）
        private const int VerbosityOff = 0;
        private const int VerbosityBrief = 2;    // Error + Warn + Info
        private const int VerbosityFull = 3;     // 含 Debug

        /// <summary>三档循环：关闭 → 简略 → 全部 → 关闭。</summary>
        private static int NextLogVerbosity(int pCurrent)
        {
            if (pCurrent <= VerbosityOff) return VerbosityBrief;
            if (pCurrent < VerbosityFull) return VerbosityFull;
            return VerbosityOff;
        }

        private static string LogVerbosityText()
        {
            int v = ReadLogVerbosity();
            string key = v <= VerbosityOff ? "settings_log_off" : (v >= VerbosityFull ? "settings_log_all" : "settings_log_brief");
            return UIHelpers.L(key);
        }

        /// <summary>写档后打一行自证（runtime.log 里能看到「日志详细度=N」，方便实机核对这一行真的接上了）。</summary>
        private static void SelfProveLogVerbosity(int pValue)
        {
            try
            {
                string logName = "日志详细度=" + pValue;   // 变量名带 logName ⇒ 硬编码中文审计按「日志」分类，不进玩家文案
                var t = typeof(Core.RuntimeLog);
                var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var levelType = t.Assembly.GetType("EconomyMod.Core.LogLevel", false);
                if (levelType != null && levelType.IsEnum)
                {
                    object info = null;
                    try { info = Enum.Parse(levelType, "Info"); } catch (Exception) { }
                    if (info != null)
                    {
                        var mi2 = t.GetMethod("Log", flags, null, new Type[] { typeof(string), levelType }, null);
                        if (mi2 != null) { mi2.Invoke(null, new object[] { logName, info }); return; }
                    }
                }
                var mi1 = t.GetMethod("Log", flags, null, new Type[] { typeof(string) }, null);
                if (mi1 != null) mi1.Invoke(null, new object[] { logName });
            }
            catch (Exception) { }
        }
    }
}
