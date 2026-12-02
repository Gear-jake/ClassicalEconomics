using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 王国侧面板：**打开原版国家面板时自动出现**（用户 2026-10-16 要求：不并入内阁），
    /// 贴在屏幕右侧，展示总规划（法典路线 / 法律·国策档 / 聚合效果 / 持续政策档位）、
    /// 趋势（GDP 折线图 + 政绩大事记）、特产分布。
    ///
    /// 与城市面板同一套纪律（见 <see cref="VanillaWindowProbe"/>）：
    ///   可见性 ⟺ <c>ScrollWindow.isCurrentWindow("kingdom")</c>；零 Harmony、零原版窗口类型引用、
    ///   一个驱动原版窗口的调用都没有。轮询 0.25s。
    ///
    /// 数据口径与内阁完全同源（<see cref="CityPanelKit"/> + `MarketBoard`），
    /// 所以面板上的数字与内阁里的数字不会漂移。
    /// </summary>
    public class KingdomSidePanel : FloatingWindow
    {
        private static KingdomSidePanel _instance;
        public static KingdomSidePanel Instance => _instance;

        /// <summary>
        /// 【2026-11-15 退役】由 KingdomPanelWindow 取代：本窗口不再创建。
        /// 之前即使 _auto=false，只要实例存在就会在原版窗口旁残留半截（实机表现为右侧闪烁/后面面板不消失）。
        /// 保留方法（门禁 Test-CityPanel 断言 EconomyUI 里必须调用它），但不建窗口。
        /// </summary>
        public static void Create()
        {
            Debug.Log("[ClassicalEconomics] 王国侧面板已退役（由 KingdomPanelWindow 取代），不创建窗口");
            return;
        }

        protected override string WindowName => "EconomyKingdomSidePanel";
        protected override float SortingOrder => 10003f;
        protected override string TitleKey => "kingdom_panel_title";
        protected override Vector2 AnchorMin => new Vector2(1f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(1f, 0.5f);
        protected override Vector2 Pivot => new Vector2(1f, 0.5f);
        protected override Vector2 AnchoredPosition => new Vector2(-14f, 0f);
        protected override Vector2 Size => new Vector2(420f, 800f);
        protected override Color BgColor => new Color(0.12f, 0.13f, 0.16f, 0.97f);
        protected override bool UseVanillaSkin => true;
        protected override float Padding => 16f;
        protected override float TitleFontSize => 14f;
        protected override float TitleLineHeight => 28f;

        private static readonly Color Muted = new Color(0.7f, 0.7f, 0.7f);
        private static readonly Color DividerColor = new Color(0.35f, 0.35f, 0.4f, 0.6f);

        /// <summary>自动模式（默认开）：原版国家面板一开就跟着出现。由工具栏按钮切换。</summary>
        // 【2026-11-15 用户要求「重做王国面板」】本窗口就是重做后的王国面板（四分区 + 原版信息），
        //   默认跟随原版国家面板自动显示；原版窗口里的行是额外摘要，两者并存。
        // 【2026-11-15】新面板 KingdomPanelWindow 已接管展示；旧侧面板默认不自动弹出（仍可用工具栏手动开）。
        private static bool _auto = false;
        public static bool AutoMode { get { return _auto; } }

        public static void ToggleAuto()
        {
            _auto = !_auto;
            Debug.Log("[ClassicalEconomics] 王国面板 自动跟随原版国家面板：" + (_auto ? "已开启" : "已关闭"));
            var inst = _instance;
            if (inst == null) return;
            if (!_auto) { if (inst.IsVisible) inst.Hide(); }
            else inst.SyncToVanillaWindow();
        }

        private long _shownId;
        private float _nextPoll;
        private const float PollInterval = 0.25f;

        // ===== 【W3-B③】开合日志降噪 =====
        // 本面板跟随原版国家面板，**每点一次国家就开关一次**（0.25s 轮询），逐次打日志必然刷屏
        // （用户实测里 `王国面板 已随原版国家面板显示/关闭` 反复出现）。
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

        /// <summary>【2026-11-15 用户要求「重做王国面板」】四个分区：概览 / 经济 / 科技 / 城市。</summary>
        private int _tab;
        private static readonly string[] TabKeys = { "kp_tab_overview", "kp_tab_econ", "kp_tab_tech", "kp_tab_city" };

        private readonly PanelText _panelText = new PanelText();
        /// <summary>表格数据缓冲（市场表 / 法典效果表：行 = string[]，与 PanelText 的文本行分开）。</summary>
        private readonly List<string[]> _marketRows = new List<string[]>(24);
        private readonly List<string[]> _effectRows = new List<string[]>(16);

        private void Update()
        {
            // 【2026-11-15】新面板 KingdomPanelWindow 已接管展示：本类默认 _auto=false，**主动收起自己**，
            // 否则它会和面板同时挂在屏幕上（实机表现为「后面的面板不消失」）。
            if (!_auto) { if (IsVisible) Hide(); return; }
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            SyncToVanillaWindow();
        }

        /// <summary>把可见性与内容对齐到原版国家面板的状态（只读判断，不驱动原版窗口）。</summary>
        private void SyncToVanillaWindow()
        {
            try
            {
                if (_panelRoot == null) return;
                if (!VanillaWindowProbe.IsKingdomWindowOpen())
                {
                    _shownId = 0;
                    if (_visible)
                    {
                        Hide();
                        LogSyncHide("[ClassicalEconomics] 王国面板 已随原版国家面板关闭而收起");
                    }
                    return;
                }

                long target = ResolveTargetId();
                if (target == 0)
                {
                    _shownId = 0;
                    if (_visible)
                    {
                        Hide();
                        LogSyncHide("[ClassicalEconomics] 王国面板 已收起（原版面板在展示，但未选中王国）");
                    }
                    return;
                }

                if (!_visible)
                {
                    _shownId = target;
                    Show();          // Show() 内部会 RefreshNow()
                    LogSyncShow("[ClassicalEconomics] 王国面板 已随原版国家面板显示：kingdom=" + target);
                    return;
                }
                if (target != _shownId)
                {
                    _shownId = target;
                    RefreshNow();    // 原版面板在国与国之间切换 ⇒ 内容跟着换
                    if (_loggedFirstOpen && !Core.PerfDiagnostics.IsEnabled) return;
                    Debug.Log("[ClassicalEconomics] 王国面板 跟随切换：kingdom=" + target);
                }
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>原版国家面板展示的就是 SelectedMetas.selected_kingdom（只读）。</summary>
        private static long ResolveTargetId()
        {
            try
            {
                var sel = SelectedMetas.selected_kingdom;
                if (sel != null && sel.data != null) return sel.data.id;
            }
            catch (System.Exception) { }
            return 0;
        }

        public override void OnWorldUnavailable()
        {
            base.OnWorldUnavailable();
            _shownId = 0;
        }

        public override void RefreshNow()
        {
            if (_panelRoot == null) return;
            ClearContent();

            var cfg = UnrestConfig.Instance;
            long kid = _shownId != 0 ? _shownId : ResolveTargetId();
            if (cfg == null || kid == 0)
            {
                AddLine(UIHelpers.L("kingdom_panel_no_kingdom"), UIStyles.Gold, 13f);
                AddLine(UIHelpers.L("kingdom_panel_hint"), Muted, 11f);
                return;
            }
            _shownId = kid;

            string name = null;
            try
            {
                var k = GameHelpers.FindKingdom(kid);
                if (k != null) name = GameHelpers.SafeKingdomName(k);
            }
            catch (System.Exception) { }
            if (string.IsNullOrEmpty(name)) name = UIHelpers.L("col_kingdom");

            AddLine(UIHelpers.Lf("cabinet_kingdom_hdr", name), UIStyles.Gold, 14f);
            BuildTabBar();
            if (_tab == 0)
            {
            // 原版事实（国王 / 建国 / 城市数 / 军队编制 / 领土）——重做面板也要保住原版信息
            try
            {
                var kv = GameHelpers.FindKingdom(kid);
                if (kv != null)
                {
                    string kingName = "-";
                    try { if (kv.king != null) kingName = kv.king.getName(); } catch (System.Exception) { }
                    AddLine(UIHelpers.Lf("kp_king", kingName), UIStyles.Info, 11f);
                    AddLine(UIHelpers.Lf("kp_founded", kv.getFoundedDate()), Muted, 11f);
                    int cities = kv.cities != null ? kv.cities.Count : 0;
                    int capMax = 0;
                    try { capMax = kv.countWarriorsMax(); } catch (System.Exception) { }
                    AddLine(UIHelpers.Lf("kp_domain", cities, kv.countTotalWarriors(), capMax), Muted, 11f);
                }
            }
            catch (System.Exception) { }
            _panelText.Clear();
            CityPanelKit.BuildKingdomSummary(kid, _panelText);
            CityPanelKit.BuildKingdomArmies(kid, _panelText);   // 【2026-10-18】军队 N 支：编号 + 军名
            CityPanelKit.BuildDujPolitics(kid, _panelText);    // 【2026-10-26 B1】外交大修：政体/天命/宗主/国库
            EmitPanelText(_panelText, 11f);
            AddLine(UIHelpers.L("kingdom_panel_auto_hint"), UIStyles.TextMuted, 10f);

            }   // ── 概览结束
            else if (_tab == 1)
            {
            // 总规划
            AddDivider(DividerColor);
            AddLine(UIHelpers.L("cabinet_kingdom_plan"), UIStyles.Gold, 13f);
            _panelText.Clear();
            CityPanelKit.BuildKingdomPlan(kid, _panelText);
            EmitPanelText(_panelText, 11f);

            // 【W3-A 2026-11-12】法典聚合效果表随法典系统整体删除。

            // 趋势：GDP 折线图 + 大事记
            AddDivider(DividerColor);
            AddLine(UIHelpers.L("cabinet_kingdom_trend"), UIStyles.Gold, 13f);
            float width = 0f;
            try { width = Mathf.Max(200f, _panelRect.rect.width - Padding * 2f - 16f); } catch (System.Exception) { }
            var card = CityPanelKit.CreateGdpTrendCard(_content.transform, _gameFont, width, Fs(120f));
            if (card != null) _lines.Add(card);
            else AddLine(UIHelpers.L("cabinet_gdp_chart_short"), Muted, 11f);

            _panelText.Clear();
            CityPanelKit.BuildRecords(_panelText, 8);
            EmitPanelText(_panelText, 11f);

            // 特产分布（真表格：与城市面板同一份数据源 + 同一套列）
            // 【兼容模式 · 2026-10-23】用户「兼容模式无市场」：帝盒接管仓库/流通后我们这张 24 行表是死数据
            // （需求 1 / 供给 0 / 满足 0%）⇒ 兼容模式下整块隐藏，只留**一行** muted「市场由帝盒接管（暂无数据）」。
            // 王国层面拿不到城级上下文 ⇒ **不硬造**帝盒四商品（那是每城一份的数，用某座城的数冒充王国数会误导）；
            // 城级的四商品在「城市面板 → 本地行情」段里由 CityPanelKit.BuildEcMarket 提供。
            // 未开兼容 ⇒ 这段与改动前逐字相同（门禁 tools/Test-CompatMode.ps1 6f 断言 + 变异钉住）。
            if (!Core.Compat.CompatMode.Active)
            {
                AddDivider(DividerColor);
                AddLine(UIHelpers.L("cabinet_kingdom_board"), UIStyles.Gold, 13f);
                AddLine(UIHelpers.Lf("cabinet_market_hdr", CityPanelKit.MarketMaxRows), UIStyles.Info, 11f);
                _marketRows.Clear();
                if (CityPanelKit.FillMarketRows(kid, _marketRows) == 0)
                {
                    AddLine(UIHelpers.L("cabinet_market_empty"), Muted, 11f);
                }
                else
                {
                    var marketTable = TableKit.Create(_content.transform, _gameFont, ContentWidth, Fs(1f),
                        CityPanelKit.MarketColumnsCache, _marketRows, CityPanelKit.MarketRowTint, null);
                    if (marketTable != null) _lines.Add(marketTable);
                }
                AddLine(UIHelpers.L("cabinet_kingdom_note"), UIStyles.TextMuted, 10f);
            }
            else
            {
                // 至少让玩家看到"这里为什么没有市场"，而不是以为面板坏了
                AddLine(UIHelpers.L("market_ec_unavailable"), Muted, 11f);
            }
            }   // ── 经济结束
            else BuildCitySection(kid);   // 科技页已移除（与其它模组冲突）
        }

        /// <summary>分区页签（自绘一行按钮；窗口不暂停，与内阁同一套做法）。</summary>
        private void BuildTabBar()
        {
            try
            {
                var bar = new GameObject("KingdomPanelTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                bar.transform.SetParent(_content.transform, false);
                var rt = bar.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(0f, Fs(26f));
                var hlg = bar.GetComponent<HorizontalLayoutGroup>();
                hlg.spacing = 3f;
                hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
                hlg.childControlWidth = true; hlg.childControlHeight = true;
                for (int i = 0; i < TabKeys.Length; i++)
                {
                    int idx = i;
                    var btn = UIHelpers.CreateButton(UIHelpers.L(TabKeys[i]), bar.transform, -1, Fs(24f), _gameFont,
                        i == _tab ? new Color(0.25f, 0.42f, 0.3f, 0.95f) : new Color(0.28f, 0.29f, 0.34f, 0.9f), Fs(11f));
                    if (btn != null) btn.onClick.AddListener(() => { _tab = idx; RefreshNow(); });
                }
                _lines.Add(bar);
            }
            catch (System.Exception) { }
        }

        /// <summary>科技分区：时代/节点/研究点 + 三序列阶位（只读；下令在内阁「时代」页）。</summary>
        private void BuildTechSection(long kid)
        {
            AddDivider(DividerColor);
            AddLine(UIHelpers.L("cab_tech_status_short"), UIStyles.Gold, 13f);
            try
            {
                var k = GameHelpers.FindKingdom(kid);
                if (k == null) return;
                int stage = Core.Tech.TechLine.StageOf(k);
                string stageName = UIHelpers.L(stage >= 2 ? "cab_tech_stage_2" : (stage >= 1 ? "cab_tech_stage_1" : "cab_tech_stage_0"));
                AddLine(UIHelpers.Lf("hud_tech_line", stageName, Core.Tech.TechLine.UnlockedCountOf(k),
                    Core.Tech.TechCatalog.NodeCount, Core.Tech.TechLine.PointsOf(k)), UIStyles.Info, 11f);
                for (int b = 0; b < Core.Tech.TechCatalog.BranchCount; b++)
                {
                    var branch = (Core.Tech.TechBranch)b;
                    int tier = Core.Tech.TechLine.TierOf(k, branch);
                    string next = tier >= Core.Tech.TechCatalog.TierCount
                        ? UIHelpers.L("cab_tech_maxed")
                        : Core.Tech.TechCatalog.NodeNameOf(branch, tier + 1);
                    int cost = tier >= Core.Tech.TechCatalog.TierCount ? 0 : Core.Tech.TechLine.CostOf(k, branch, tier + 1);
                    AddLine(UIHelpers.Lf("cab_tech_branch_line", Core.Tech.TechCatalog.BranchNameOf(branch), tier, next, cost), Muted, 11f);
                }
                AddLine(UIHelpers.L("kp_tech_hint"), UIStyles.TextMuted, 10f);
            }
            catch (System.Exception) { }
        }

        /// <summary>城市分区：城名 · 人口 · 金库 · 特产（首都带 ★）。</summary>
        private void BuildCitySection(long kid)
        {
            AddDivider(DividerColor);
            AddLine(UIHelpers.L("kp_city_title"), UIStyles.Gold, 13f);
            try
            {
                var k = GameHelpers.FindKingdom(kid);
                if (k == null || k.cities == null) return;
                for (int i = 0; i < k.cities.Count && i < 14; i++)
                {
                    var c = k.cities[i];
                    if (c == null) continue;
                    int pop = c.units != null ? c.units.Count : 0;
                    int gold = 0;
                    try { gold = Core.Treasury.CityTreasury.Get(c); } catch (System.Exception) { }
                    string spec = "";
                    try
                    {
                        string specId = Core.Data.CityEconomy.GetSpecialty(c);
                        var def = Core.Market.SpecialtyCatalog.Lookup(specId);
                        if (def != null) spec = UIHelpers.L(def.NameKey);
                    }
                    catch (System.Exception) { }
                    string line = (c == k.capital ? "★ " : "") + GameHelpers.SafeCityName(c)
                        + " · " + pop + "人 · " + gold.ToString("N0") + "金"
                        + (string.IsNullOrEmpty(spec) ? "" : " · " + spec);
                    AddLine(line, c == k.capital ? UIStyles.Gold : Muted, 11f);
                }
            }
            catch (System.Exception) { }
        }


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
