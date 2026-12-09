using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Data;
using EconomyMod.Core.Estates;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 城市侧面板：**打开原版城市窗口时自动出现**（用户 2026-10-16 要求），贴在屏幕右侧，
    /// 展示该城的本地行情 / 市场表 / 控制力 / 阶层·税基·财富 / 社会震荡。
    ///
    /// 触发方式 —— 零补丁的只读探测（见 <see cref="VanillaWindowProbe"/>）：
    ///   可见性 ⟺ <c>ScrollWindow.isCurrentWindow("city")</c>（原版自己维护的"当前窗口"状态）。
    ///   我们**不打开也不关闭**原版窗口、**不打任何 Harmony 补丁**、不引用原版窗口类型 ——
    ///   这正是 §3.1/§5.4 的红线（给原版窗口打补丁 ⇒ 原版国家面板的城市列表点不动）。
    ///
    /// 轮询 0.25s；`Test-NoVanillaWindowTouch` 会断言本文件里只有查询、没有驱动。
    /// 工具栏「城市面板」按钮 = 这个自动行为的总开关（关掉就彻底不出现）。
    /// </summary>
    public class CitySidePanel : FloatingWindow
    {
        private static CitySidePanel _instance;
        public static CitySidePanel Instance => _instance;

        public static void Create()
        {
            if (_instance != null) return;
            _instance = CreateWindow<CitySidePanel>("EconomyCitySidePanel");
        }

        protected override string WindowName => "EconomyCitySidePanel";
        protected override float SortingOrder => 10002f;
        protected override string TitleKey => "city_panel_title";
        protected override Vector2 AnchorMin => new Vector2(1f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(1f, 0.5f);
        protected override Vector2 Pivot => new Vector2(1f, 0.5f);
        protected override Vector2 AnchoredPosition => new Vector2(-14f, 0f);
        protected override Vector2 Size => new Vector2(400f, 720f);
        protected override Color BgColor => new Color(0.12f, 0.13f, 0.16f, 0.97f);
        /// <summary>套用本体窗口皮肤（仍是自建 Canvas 悬浮窗，不注册为 ScrollWindow ⇒ 不改动原版窗口状态）。</summary>
        protected override bool UseVanillaSkin => true;
        protected override float Padding => 16f;
        protected override float TitleFontSize => 14f;
        protected override float TitleLineHeight => 28f;

        private static readonly Color Muted = new Color(0.7f, 0.7f, 0.7f);
        private static readonly Color DividerColor = new Color(0.35f, 0.35f, 0.4f, 0.6f);

        /// <summary>自动模式（默认开）：原版城市窗口一开就跟着出现。由工具栏按钮切换。</summary>
        private static bool _auto = true;
        public static bool AutoMode { get { return _auto; } }

        /// <summary>切换自动模式；打开自动且此刻原版窗口正开着时立即出现。</summary>
        public static void ToggleAuto()
        {
            _auto = !_auto;
            Debug.Log("[ClassicalEconomics] 城市面板 自动跟随原版城市窗口：" + (_auto ? "已开启" : "已关闭"));
            var inst = _instance;
            if (inst == null) return;
            if (!_auto) { if (inst.IsVisible) inst.Hide(); }
            else inst.SyncToVanillaWindow();
        }

        private City _shown;
        private float _nextPoll;
        private const float PollInterval = 0.25f;

        // ===== 【W3-B③】开合日志降噪 =====
        // 本面板跟随原版城市窗口，**每点一次城市就开关一次**（0.25s 轮询），逐次打日志必然刷屏。
        // 现在：首轮各打一行（确认跟随生效），之后只在深度诊断开关打开时打，且附带累计次数。
        private static bool _loggedFirstOpen;
        private static bool _loggedFirstClose;
        private static int _openCount;
        private static int _closeCount;

        private static void LogSyncShow(string msg)
        {
            _openCount++;
            bool first = !_loggedFirstOpen;
            _loggedFirstOpen = true;
            if (!first && !Core.PerfDiagnostics.IsEnabled) return;
            Debug.Log(msg + "（累计显示 " + _openCount + " 次 / 收起 " + _closeCount + " 次）");
        }

        private static void LogSyncHide(string msg)
        {
            _closeCount++;
            bool first = !_loggedFirstClose;
            _loggedFirstClose = true;
            if (!first && !Core.PerfDiagnostics.IsEnabled) return;
            Debug.Log(msg + "（累计显示 " + _openCount + " 次 / 收起 " + _closeCount + " 次）");
        }

        private readonly PanelText _panelText = new PanelText();
        /// <summary>市场表数据缓冲（表格的行 = string[]，与 PanelText 的文本行分开）。</summary>
        private readonly List<string[]> _marketRows = new List<string[]>(24);

        // ===== 【2-E】本城税率滑条（4 根，下标与 EstateProfile 一致：0 贵族 / 1 士兵 / 2 市民 / 3 平民）=====
        /// <summary>滑条行名（进基类行池时靠它认回来；每根行名带下标）。</summary>
        private const string TaxRowName = "TaxRateSliderRow";
        /// <summary>税率上限 60%（滑条 0~60、步长 1%；落库按 0~0.60 存，上限与 <see cref="CityEconomy.TaxRateMax"/> 同源）。</summary>
        private const float TaxMaxPercent = CityEconomy.TaxRateMax * 100f;
        /// <summary>4 根滑条的行引用（复用，每轮刷新只改数值与回调）。</summary>
        private readonly List<SliderKit.Row> _taxRows = new List<SliderKit.Row>(EstateProfile.Count);
        /// <summary>
        /// 4 根滑条的标签键 —— 顺序**必须**跟 <c>CityEconomyData.TaxRate*</c> / <see cref="EstateProfile"/>
        /// 的下标一致（0 贵族 / 1 士兵 / 2 市民 / 3 平民），否则会出现"拖贵族条、改市民税"。
        /// </summary>
        private static readonly string[] TaxLabelKeys = BuildTaxLabelKeys();

        /// <summary>按 <see cref="EstateSet"/> 下标落位（0 贵族 / 1 士兵 / 2 市民 / 3 平民），
        /// 顺序不再靠字面量排列对齐 —— 与 <see cref="EstateProfile"/> 同源。</summary>
        private static string[] BuildTaxLabelKeys()
        {
            var keys = new string[EstateProfile.Count];
            keys[(int)EstateSet.Noble] = "estate_rate_noble";
            keys[(int)EstateSet.Soldier] = "estate_rate_soldier";
            keys[(int)EstateSet.Merchant] = "estate_rate_burgher";
            keys[(int)EstateSet.Peasant] = "estate_rate_commoner";
            return keys;
        }

        /// <summary>轮询"原版城市窗口是否在展示"，据此显示/隐藏并跟随切换的城市。</summary>
        private void Update()
        {
            if (!_auto) return;
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            SyncToVanillaWindow();
        }

        /// <summary>把可见性与内容对齐到原版城市窗口的状态（只读判断，不驱动原版窗口）。</summary>
        private void SyncToVanillaWindow()
        {
            try
            {
                if (_panelRoot == null) return;
                if (!VanillaWindowProbe.IsCityWindowOpen())
                {
                    _shown = null;
                    if (_visible)
                    {
                        Hide();
                        LogSyncHide("[ClassicalEconomics] 城市面板 已随原版城市窗口关闭而收起");
                    }
                    return;
                }

                var target = ResolveTarget();
                if (target == null)
                {
                    _shown = null;
                    if (_visible)
                    {
                        Hide();
                        LogSyncHide("[ClassicalEconomics] 城市面板 已收起（原版窗口在展示，但未选中城市）");
                    }
                    return;
                }

                if (!_visible)
                {
                    _shown = target;
                    Show();          // Show() 内部会 RefreshNow()
                    // SafeCityName 是每次都要拼的名字 ⇒ 移进日志判断里，别在关闭日志时也白算一次
                    if (!_loggedFirstOpen || Core.PerfDiagnostics.IsEnabled)
                        LogSyncShow("[ClassicalEconomics] 城市面板 已随原版城市窗口显示：" + GameHelpers.SafeCityName(target));
                    else
                        _openCount++;
                    return;
                }
                if (!ReferenceEquals(target, _shown))
                {
                    _shown = target;
                    RefreshNow();    // 原版窗口在城际间切换 ⇒ 内容跟着换
                    if (_loggedFirstOpen && !Core.PerfDiagnostics.IsEnabled) return;
                    Debug.Log("[ClassicalEconomics] 城市面板 跟随切换：" + GameHelpers.SafeCityName(target));
                }
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>原版城市窗口展示的就是 SelectedMetas.selected_city（只读）。</summary>
        private static City ResolveTarget()
        {
            try
            {
                var sel = SelectedMetas.selected_city;
                if (sel != null && sel.data != null) return sel;
            }
            catch (System.Exception) { }
            return null;
        }

        public override void OnWorldUnavailable()
        {
            base.OnWorldUnavailable();
            _shown = null;
        }

        public override void RefreshNow()
        {
            if (_panelRoot == null) return;
            // 整页重建（走基类的行池回收：不重复 Destroy，也不留残行）
            ClearContent();

            var cfg = UnrestConfig.Instance;
            var city = _shown != null ? _shown : ResolveTarget();
            if (cfg == null || city == null || city.data == null)
            {
                AddLine(UIHelpers.L("city_panel_no_city"), UIStyles.Gold, 13f);
                AddLine(UIHelpers.L("city_panel_hint"), Muted, 11f);
                return;
            }
            _shown = city;

            Kingdom kingdom = null;
            long kid = 0;
            try { kingdom = GameHelpers.GetKingdomOfCity(city); } catch (System.Exception) { }
            if (kingdom != null && kingdom.data != null) kid = kingdom.data.id;

            int population = 0;
            // 【2026-12-09 · P2】人口走真实人口（Σ getPopulationPeople：实体 + 背景人数），
            //   units.Count 只是场上实体数，会把「无小人模式」下的人口显示成接近 0。
            try { population = city.getPopulationPeople(); } catch (System.Exception) { }

            AddLine(UIHelpers.Lf("cabinet_city_hdr", GameHelpers.SafeCityName(city)), UIStyles.Gold, 14f);
            AddLine(UIHelpers.Lf("cabinet_city_owner",
                    kingdom != null ? GameHelpers.SafeKingdomName(kingdom) : UIHelpers.L("cabinet_city_free"),
                    population,
                    UIHelpers.L("city_panel_src_vanilla")),
                Muted, 11f);
            AddLine(UIHelpers.L("city_panel_auto_hint"), UIStyles.TextMuted, 10f);
            AddDivider(DividerColor);

            // 本地行情（兼容模式下这块内容已换成帝盒四商品 ⇒ 标题不再写"本地行情"，避免误导）
            if (!Core.Compat.CompatMode.Active) AddLine(UIHelpers.L("cabinet_city_local"), UIStyles.Gold, 13f);
            _panelText.Clear();
            CityPanelKit.BuildLocalQuote(city, kid, _panelText);
            EmitPanelText(_panelText, 11f);

            // 市场表（真表格：列宽分格 + 表头 + 数值右对齐；原来用「｜」拼一行会错位）
            // 【兼容模式 · 2026-10-23】用户原话「兼容模式无市场」：帝盒接管仓库与流通后，我们这张 24 行表
            // 只剩引擎被禁用后的死数据（需求 1 / 供给 0 / 库存 0 / 满足 0%）。所以兼容模式下这一整块
            // （标题 + 表头 + 表体 + 口径说明）**一行都不画**；帝盒四商品块在上面的「本地行情」段里由
            // CityPanelKit.BuildEcMarket 输出（一块都取不到时那里只出一行 muted market_ec_unavailable）。
            // 未开兼容 ⇒ 这段与改动前逐字相同（门禁 tools/Test-CompatMode.ps1 6f 断言 + 变异钉住）。
            // ⚠️ 用 `if (!Active) { … }` 而不是 `if (Active) return;`：市场段后面还有控制力/阶层/震荡/驻军段，
            //    早退会把它们一起跳过。
            if (!Core.Compat.CompatMode.Active)
            {
                AddDivider(DividerColor);
                AddLine(UIHelpers.L("cabinet_city_market"), UIStyles.Gold, 13f);
                AddLine(UIHelpers.Lf("cabinet_market_hdr", CityPanelKit.MarketMaxRows), UIStyles.Info, 11f);
                _marketRows.Clear();
                int marketCount = CityPanelKit.FillMarketRows(kid, _marketRows);
                if (marketCount == 0)
                {
                    AddLine(UIHelpers.L("cabinet_market_empty"), Muted, 11f);
                }
                else
                {
                    var table = TableKit.Create(_content.transform, _gameFont, ContentWidth, Fs(1f),
                        CityPanelKit.MarketColumnsCache, _marketRows, CityPanelKit.MarketRowTint, null);
                    if (table != null) _lines.Add(table);
                }
                AddLine(UIHelpers.L("cabinet_market_note"), UIStyles.TextMuted, 10f);
            }

            // 控制力 / 税基 / 财富 / 阶层 / 震荡
            AddDivider(DividerColor);
            _panelText.Clear();
            CityPanelKit.BuildDujCity(city, _panelText);          // 【2026-10-26 B1】外交大修：归心 + 去年上缴
            CityPanelKit.BuildControlWealth(city, _panelText);
            CityPanelKit.BuildEstates(city, _panelText);
            CityPanelKit.BuildUnrest(kid, _panelText);
            CityPanelKit.BuildArmies(city, _panelText);      // 【2026-10-18】驻军：第 N 军 · 城市军
            EmitPanelText(_panelText, 11f);

            // 【2-E】本城税率：4 根原生滑条（拖动即时写入该城税率；见 UI\SliderKit.cs）
            AppendTaxRateSection(city);
        }

        /// <summary>
        /// 【2-E】本城税率段：4 根原生滑条（下标 0 贵族 / 1 士兵 / 2 市民 / 3 平民，0~60%、步长 1%）。
        ///
        /// 生效链路：拖动 → <see cref="CityTreasury.SetTaxRate"/> 写入该城
        /// <c>CityEconomyData.TaxRate*</c>（-1 = 未设置 ⇒ 回退全局 <c>UnrestConfig.EstateRate*</c>）
        /// → 下次该市民纳税时，`PatchTaxFlow` 按「本城 × 本阶层」税率结算；
        /// 落盘由 2-D 的 <see cref="CityTreasury.SaveCityTax"/> 在存盘时统一做（拖动不产生存档写）。
        ///
        /// 什么时候灰掉（**不隐藏**，避免玩家以为功能消失）：
        ///   · 兼容模式：`PatchTaxFlow` 在 <c>CompatMode.Active</c> 时根本不安装（PatchTaxFlow.cs:43-47）
        ///     ⇒ 本城税率不影响任何钱流；
        ///   · 经济重构 / 金库接管被关：`PatchTaxFlow.Enabled()` 为假 ⇒ 同样走原版税链。
        /// </summary>
        private void AppendTaxRateSection(City city)
        {
            if (city == null || city.data == null) return;

            AddDivider(DividerColor);
            AddLine(UIHelpers.L("cabinet_city_tax_rates"), UIStyles.Gold, 13f);

            bool compat = Core.Compat.CompatMode.Active;
            var cfg = UnrestConfig.Instance;
            bool chainOn = cfg != null && cfg.EconReworkEnabled && cfg.TreasuryEnabled;
            bool live = !compat && chainOn;

            for (int i = 0; i < EstateProfile.Count; i++)
            {
                var row = TakeTaxRow(i);
                if (row == null) continue;
                int estate = i;                      // 闭包捕获：不能直接用循环变量
                float rate = CityTreasury.TaxRateOf(city, estate);   // 有效税率（未设置时=全局默认）
                SliderKit.Bind(row, 0f, TaxMaxPercent, true, rate * 100f, live,
                    delegate (float v) { CityTreasury.SetTaxRate(city, estate, v / 100f); });
                row.Root.transform.SetAsLastSibling();
            }

            if (!live) AddLine(UIHelpers.L("cabinet_city_tax_slider_na"), Muted, 10f);
        }

        /// <summary>
        /// 取第 <paramref name="index"/> 根滑条行：优先复用上一轮的（`ClearContent` 会把它丢进基类行池），
        /// 没有才新建。**必须先把它从 `_linePool` 里摘掉再启用**，否则同一行会既在池里又在内容区。
        /// </summary>
        private SliderKit.Row TakeTaxRow(int index)
        {
            SliderKit.Row row = index < _taxRows.Count ? _taxRows[index] : null;
            if (row != null && row.Root != null)
            {
                _linePool.Remove(row.Root);
                row.Root.SetActive(true);
                _lines.Add(row.Root);
                SliderKit.SetLabel(row, UIHelpers.L(TaxLabelKeys[index]));   // 语言切换后重刷标签
                return row;
            }
            if (_content == null) return null;
            var created = SliderKit.CreateRow(_content.transform, _gameFont, Fs(1f),
                TaxRowName + index, UIHelpers.L(TaxLabelKeys[index]), "%");
            if (created == null) return null;
            if (index < _taxRows.Count) _taxRows[index] = created;
            else _taxRows.Add(created);
            _lines.Add(created.Root);
            return created;
        }

        /// <summary>把语义色文本行落到本窗口（配色与王国面板共用 <see cref="CityPanelKit.ColorOf"/>）。</summary>
        private void EmitPanelText(PanelText src, float size)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                AddLine(src.Lines[i], CityPanelKit.ColorOf(src.Tones[i]), size);
            }
        }

        public override void RefreshAllTexts()
        {
            base.RefreshAllTexts();
            if (_visible && _panelRoot != null) RefreshNow();
        }
    }
}
