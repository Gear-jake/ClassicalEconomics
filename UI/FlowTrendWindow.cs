using EconomyMod.Core;
using EconomyMod.Core.Compat;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-10-26 · 财政走势】我们自己的浮窗（非页签、非第三方窗口）：**固定四条线**，
    /// 跟随**当前选中的国家**（没有选中时用玩家自己的国家）。
    ///
    /// 数据来源：<see cref="FlowTrendService"/>（每年采样的四条净值）+ <see cref="DujMetrics.TryTreasury"/>
    /// 的国库数。外交大修的账本只有「今年/去年」两格，所以曲线是我们自己逐年记的历史；
    /// 没有外交大修 / 还没攒够历史 ⇒ 只显示一行提示，不抛异常、不崩（fail-soft）。
    ///
    /// 结构纪律（同 HUD 图表）：**常驻宿主只建一次**，刷新只更新文本 + `SetChartData`，
    /// 绝不每次刷新重建 GameObject（否则 ChartMeshGraphic 的脏标记永远命中不了）。
    /// 四色全部取自 <see cref="VanillaChartPalette"/>（本体调色板），不自己调 RGB。
    /// </summary>
    public class FlowTrendWindow : FloatingWindow
    {
        private static FlowTrendWindow _instance;

        private const float PanelWidth = 380f;
        private const float PanelHeight = 240f;
        private const float ChartHeight = 118f;
        private const float SwatchSize = 12f;

        private static readonly Color Bg = UIStyles.PanelBg;
        private static readonly Color Muted = UIStyles.TextMuted;

        public static FlowTrendWindow Instance => _instance;

        /// <summary>四条线的顺序 = 图例顺序 = 服务层 `TrySeries` 的 0..3。</summary>
        private static readonly string[] SeriesKeys =
        {
            "flowtrend_series_tax", "flowtrend_series_tribute", "flowtrend_series_army", "flowtrend_series_other"
        };

        /// <summary>四色：全部取自本体调色板（金 / 蓝 / 红 / 正向绿），不新增第二套配色。</summary>
        private static readonly Color[] SeriesColors =
        {
            VanillaChartPalette.Gold,
            VanillaChartPalette.Blue,
            VanillaChartPalette.Red,
            VanillaChartPalette.Positive
        };

        // ===== 常驻宿主（只建一次）=====
        private Text _headerText;
        private Text _hintText;
        private RectTransform _chartCard;
        private ChartMeshGraphic _chart;
        // 【2026-10-26 用户反馈「折线图没有数值」】ChartMeshGraphic 只画网格与折线，
        //   刻度文字要自己建（HUD 的两张图也是这么做的）。3 档纵轴数值 + 3 个横轴年份。
        private readonly Text[] _yTicks = new Text[3];
        private readonly Text[] _xTicks = new Text[3];
        private const float XAxisBand = 16f;
        private GameObject _legendRow;
        private readonly Text[] _legendLabels = new Text[4];
        private bool _built;
        // 跟随选中：上次画的是哪一国、哪一年（变了才重建数据）
        private long _shownKingdomId = -1L;
        // 【2026-10-26 用户要求】不做侧栏按钮：本窗口跟随外交大修的「国库」窗口（打开即跟随、关闭即收起）
        private static bool _pinned;
        private static long _treasuryKingdomId = -1L;
        private static float _nextTreasuryCheck;
        private int _shownYear = -1;

        // 图表数据缓冲（4 系列 × 最多 120 点；每次刷新由服务层给新数组）
        private readonly float[][] _series = new float[4][];
        /// <summary>阶段色带抑制数组：全 -1 ⇒ `ChartMeshGraphic.PhaseBand` 走 default（全透明）。
        /// 不传它的话 `null` 会被当成 phase 0（繁荣），整块绘图区铺一层淡绿。</summary>
        private int[] _phases;

        // ===== FloatingWindow 配置 =====
        protected override string WindowName => "EconomyFlowTrend";
        protected override float SortingOrder => 10000;
        protected override string TitleKey => "flowtrend_title";
        // 屏幕中部偏左的空区（可拖动；不与右侧侧栏/底部 tab 打架）
        protected override Vector2 AnchorMin => new Vector2(0f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(0f, 0.5f);
        protected override Vector2 Pivot => new Vector2(0f, 0.5f);
        protected override Vector2 AnchoredPosition => new Vector2(40f, 0f);
        protected override Vector2 Size => new Vector2(PanelWidth, PanelHeight);
        // 【2026-10-26 实机修】固定 240 高会把图与图例压到框外（用户反馈「不会自动展开」）
        //   改成按内容自适应高度，跟「富豪榜」同一条路（FitPanelToContent）。
        protected override bool AutoFitHeight => true;
        protected override float MinAutoHeight => 200f;
        protected override float MaxAutoHeight => 520f;
        protected override Color BgColor => Bg;
        protected override bool UseVanillaSkin => true;

        public static void Create()
        {
            if (_instance != null) return;
            _instance = CreateWindow<FlowTrendWindow>("EconomyFlowTrend");
        }

        /// <summary>刷新：**只更新数据与文本**（宿主首次访问时才创建）。</summary>
        public override void RefreshNow()
        {
            if (_panelRoot == null) return;
            try
            {
                EnsureBuilt();
                UpdateContent();
                FitPanelToContent();   // 高度跟着内容走（AutoFitHeight）
            }
            catch (System.Exception) { }
        }

        public override void RefreshAllTexts()
        {
            base.RefreshAllTexts();
            if (_visible && _panelRoot != null) RefreshNow();
        }

        /// <summary>
        /// 【用户口径「点哪个国家就画哪个」】窗口开着时跟随选中变化：只在**换了国家 / 换了采样年**时重建数据，
        /// 其余帧只做一次 id 比较（不做反射、不扫世界、不重新采样）。
        /// </summary>
        private void Update()
        {
            if (!_visible || _panelRoot == null) return;
            try
            {
                // 跟随外交大修的国库窗口：它一关，我们收起（0.25 秒查一次，读字典很轻）
                if (_pinned && UnityEngine.Time.realtimeSinceStartup >= _nextTreasuryCheck)
                {
                    _nextTreasuryCheck = UnityEngine.Time.realtimeSinceStartup + 0.25f;
                    if (!Core.Compat.DujTreasuryHook.IsOpen()) { Hide(); return; }
                }
                Kingdom k = ResolveTarget();
                long id = (k != null && k.data != null) ? k.data.id : 0L;
                int year = FlowTrendService.LastSampleYear;
                if (id == _shownKingdomId && year == _shownYear) return;
                _shownKingdomId = id;
                _shownYear = year;
                RefreshNow();
            }
            catch (System.Exception) { }
        }

        // 世界退出：基类已 Hide + ClearContent + 归还暂停；本窗口的宿主不在 _lines 里，
        // 会被有意保留（下次 Show 只更新数据）。历史缓存由 FlowTrendService.ClearWorldReferences 清。

        // ───────────────────────── 建一次 ─────────────────────────

        private void EnsureBuilt()
        {
            if (_built || _content == null) return;
            _built = true;
            var parent = _content.transform;

            // 首行：「国名 · 国库存金 N · 去年 M」
            var head = UIHelpers.CreateText(string.Empty, parent, Fs(11f), UIStyles.TextPrimary, _gameFont, Fs(22f), "FlowTrendHeader");
            _headerText = head != null ? head.GetComponent<Text>() : null;
            if (head != null)
            {
                var le = head.GetComponent<LayoutElement>();
                if (le == null) le = head.AddComponent<LayoutElement>();
                le.preferredHeight = Fs(22f);
            }

            // 图表卡 + 折线网格（同 HUD/内阁的做法：网格是卡的独立子物体，四角拉伸）
            _chartCard = UIComponents.CreateChartCard(parent, 320f, ChartHeight);
            if (_chartCard != null)
            {
                _chartCard.gameObject.name = "FlowTrendCard";
                var cel = _chartCard.GetComponent<LayoutElement>();
                if (cel != null) { cel.preferredWidth = -1f; cel.flexibleWidth = 1f; cel.preferredHeight = ChartHeight; }

                var meshGo = new GameObject("FlowTrendMesh", typeof(RectTransform), typeof(ChartMeshGraphic));
                meshGo.transform.SetParent(_chartCard, false);
                var mrt = meshGo.GetComponent<RectTransform>();
                mrt.anchorMin = Vector2.zero;
                mrt.anchorMax = Vector2.one;
                mrt.pivot = Vector2.zero;
                mrt.offsetMin = new Vector2(10f, 8f + XAxisBand);   // 底部让给横轴年份刻度
                mrt.offsetMax = new Vector2(-10f, -8f);
                _chart = meshGo.GetComponent<ChartMeshGraphic>();
                if (_chart != null)
                {
                    _chart.raycastTarget = false;
                    _chart.yAxisWidth = 44f;
                    _chart.margin = 4f;
                }
            }

            // 刻度文字（常驻，只改文本/位置/颜色）——与 HUD 的纵轴 5 档、横轴 5 档同一个做法
            if (_chartCard != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    // CreateText 返回 GameObject，要自己取 Text（HUD 的两张图也是这么写的）
                    GameObject yGo = UIHelpers.CreateText("", _chartCard, Fs(9f), VanillaChartPalette.Grey, _gameFont, Fs(12f));
                    Text y = yGo != null ? yGo.GetComponent<Text>() : null;
                    if (y != null)
                    {
                        y.alignment = TextAnchor.MiddleRight;
                        var rt = y.rectTransform;
                        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0f, 0f);
                        rt.sizeDelta = new Vector2(40f, Fs(12f));
                        _yTicks[i] = y;
                    }
                    GameObject xGo = UIHelpers.CreateText("", _chartCard, Fs(9f), VanillaChartPalette.Grey, _gameFont, Fs(12f));
                    Text x = xGo != null ? xGo.GetComponent<Text>() : null;
                    if (x != null)
                    {
                        x.alignment = TextAnchor.UpperCenter;
                        var rt = x.rectTransform;
                        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0.5f, 0f);
                        rt.sizeDelta = new Vector2(56f, Fs(12f));
                        _xTicks[i] = x;
                    }
                }
            }
            // 图例：四个带色 ■ + 名称（常驻，切语言只改文字）
            _legendRow = new GameObject("FlowTrendLegend", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            _legendRow.transform.SetParent(parent, false);
            var lrt = _legendRow.GetComponent<RectTransform>();
            lrt.sizeDelta = new Vector2(0f, Fs(20f));
            var hlg = _legendRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            var lle = _legendRow.GetComponent<LayoutElement>();
            lle.preferredHeight = Fs(20f);
            for (int i = 0; i < 4; i++)
            {
                var swatch = new GameObject("Swatch" + i, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                swatch.transform.SetParent(_legendRow.transform, false);
                var srt = swatch.GetComponent<RectTransform>();
                srt.sizeDelta = new Vector2(SwatchSize, SwatchSize);
                var sEl = swatch.GetComponent<LayoutElement>();
                sEl.preferredWidth = SwatchSize;
                sEl.preferredHeight = SwatchSize;
                sEl.minWidth = SwatchSize;
                var simg = swatch.GetComponent<Image>();
                simg.color = SeriesColors[i];
                simg.raycastTarget = false;

                var label = UIHelpers.CreateText(string.Empty, _legendRow.transform, Fs(10f), UIStyles.TextSecondary,
                    _gameFont, Fs(18f), "LegendLabel" + i);
                var ltxt = label != null ? label.GetComponent<Text>() : null;
                _legendLabels[i] = ltxt;
                if (label != null)
                {
                    var tEl = label.GetComponent<LayoutElement>();
                    if (tEl == null) tEl = label.AddComponent<LayoutElement>();
                    tEl.preferredWidth = 62f;
                    tEl.preferredHeight = Fs(18f);
                }
            }

            // 脚注：口径说明（它是我们自己的记录，不是它的数）
            var hint = UIHelpers.CreateText(string.Empty, parent, Fs(9f), Muted, _gameFont, Fs(18f), "FlowTrendHint");
            _hintText = hint != null ? hint.GetComponent<Text>() : null;
            if (hint != null)
            {
                var hel = hint.GetComponent<LayoutElement>();
                if (hel == null) hel = hint.AddComponent<LayoutElement>();
                hel.preferredHeight = Fs(18f);
            }

            // 文案（标题由基类管；这里刷首行/图例/脚注）
            UpdateLabels();
        }

        // ───────────────────────── 每次刷新只更新数据 ─────────────────────────

        private void UpdateLabels()
        {
            if (_legendLabels != null)
            {
                for (int i = 0; i < _legendLabels.Length && i < SeriesKeys.Length; i++)
                    if (_legendLabels[i] != null) _legendLabels[i].text = UIHelpers.L(SeriesKeys[i]);
            }
            if (_hintText != null) _hintText.text = UIHelpers.L("flowtrend_hint");
        }

        /// <summary>
        /// 【2026-10-26 用户要求】由 <see cref="Core.Compat.DujTreasuryHook"/> 在**外交大修的国库窗口打开时**调用：
        /// 开起来并锁定到同一个国家（用户要的是「打开金库界面就看这个国家」）。
        /// 本文件**不出现任何第三方类型名**（门禁 window-must-not-touch-third-party-types-or-windows）。
        /// </summary>
        internal static void ShowFor(Kingdom pKingdom)
        {
            try
            {
                if (_instance == null) return;
                _treasuryKingdomId = (pKingdom != null && pKingdom.data != null) ? pKingdom.data.id : -1L;
                _pinned = true;
                if (!_instance.IsVisible) _instance.Show();
                _instance.RefreshNow();
            }
            catch (System.Exception) { }
        }
        /// <summary>跟随当前选中的国家；没选中就用玩家自己的国家。</summary>
        private static Kingdom ResolveTarget()
        {
            try
            {
                // 从国库窗口进来时，锁定它在看的那一个国家（用户要的是「打开金库界面就看这个国家」）
                if (_treasuryKingdomId > 0)
                {
                    Kingdom pin = GameHelpers.FindKingdom(_treasuryKingdomId);
                    if (pin != null && pin.data != null) return pin;
                }
                Kingdom sel = SelectedMetas.selected_kingdom;
                if (sel != null && sel.data != null) return sel;
            }
            catch (System.Exception) { }
            try
            {
                long mine = NationEngine.NationKingdomId;
                if (mine != 0) return GameHelpers.FindKingdom(mine);
            }
            catch (System.Exception) { }
            return null;
        }

        private void UpdateContent()
        {
            UpdateLabels();
            Kingdom k = ResolveTarget();
            if (k == null)
            {
                SetHeader(UIHelpers.L("flowtrend_no_data"), UIStyles.TextMuted);
                ShowChart(false);
                return;
            }

            // 国库 + 去年净额（净额来自我们记的四条线之和，不另算一套口径）
            int treasury = 0;
            bool hasTreasury = false;
            try { hasTreasury = Core.Compat.Capabilities.Treasury.TryKingdomDuj(k, out treasury); } catch (System.Exception) { }

            int years = 0;
            int lastNet = 0;
            bool hasSeries = false;
            try { hasSeries = FlowTrendService.TrySeries(k, _series, out years, out lastNet); } catch (System.Exception) { }

            if (!hasTreasury && !hasSeries)
            {
                // 没有外交大修 / 账本没就绪 / 还没攒到历史 ⇒ 一行提示（不抛、不画空线）
                SetHeader(UIHelpers.L("flowtrend_no_data"), UIStyles.TextMuted);
                ShowChart(false);
                return;
            }

            string name = null;
            try { name = GameHelpers.SafeKingdomName(k); } catch (System.Exception) { }
            if (string.IsNullOrEmpty(name)) name = "-";
            string treasuryText = hasTreasury ? treasury.ToString() : "-";
            string netText = hasSeries ? lastNet.ToString() : "-";
            SetHeader(UIHelpers.Lf("flowtrend_header", name, treasuryText, netText),
                hasSeries ? UIStyles.TextPrimary : UIStyles.TextMuted);

            if (!hasSeries)
            {
                ShowChart(false);
                return;
            }
            ShowChart(true);
            if (_chart == null) return;
            try
            {
                // 【2026-10-25 修】两条都是实机一眼能看出来的毛病：
                //   ① `vmin=0` 会把「贡赋与赔款」为负的年份整点裁出画布（它在下方看不见）。
                //      ⇒ 下界改成 min(0, 实际最小值)，有负值才往下扩。
                //   ② `phases=null` 会被 ChartMeshGraphic 当成「phase 0 = 繁荣」，给整块绘图区
                //      铺一层淡绿阶段带（那是 GDP 图的阶段色带，这里根本不该有）。
                //      ⇒ 传一个全 -1 的数组，PhaseBand 的 default 分支是全透明。
                float maxAbs = 1f;
                float minVal = 0f;
                for (int s = 0; s < 4; s++)
                {
                    float[] arr = _series[s];
                    if (arr == null) continue;
                    for (int i = 0; i < arr.Length; i++)
                    {
                        float a = arr[i];
                        float abs = a < 0f ? -a : a;
                        if (abs > maxAbs) maxAbs = abs;
                        if (a < minVal) minVal = a;
                    }
                }
                int points = 0;
                for (int s = 0; s < 4; s++) if (_series[s] != null && _series[s].Length > points) points = _series[s].Length;
                if (_phases == null || _phases.Length != points) _phases = new int[points];
                for (int i = 0; i < points; i++) _phases[i] = -1;   // -1 ⇒ 不画阶段色带
                _chart.SetChartData(_series, SeriesColors, null, _phases, 4, minVal, maxAbs, false, false, 0f, 0f);

                // 【2026-10-26 用户反馈「折线图没有数值」】纵轴 = 钱（下界到上界 3 档），横轴 = 年份（首/中/尾 3 档）。
                //   坐标照 ChartMeshGraphic 的内部几何算：网格线在 mesh 内 y = margin + plotH*frac，
                //   折线 x = (yAxisWidth + margin) + plotW*frac（见 EconomyHUD.Charts 的同款注释）。
                try
                {
                    float meshH = ChartHeight - 8f - (8f + XAxisBand);
                    float plotH = Mathf.Max(1f, meshH - 8f);            // 上下各 4 的 margin
                    float meshW = Mathf.Max(1f, _chartCard != null ? _chartCard.rect.width - 20f : 300f);
                    float plotX0 = 44f + 4f;
                    float plotW = Mathf.Max(1f, meshW - plotX0);
                    for (int i = 0; i < 3; i++)
                    {
                        float frac = i / 2f;
                        if (_yTicks[i] != null)
                        {
                            int val = Mathf.RoundToInt(minVal + (maxAbs - minVal) * frac);
                            _yTicks[i].text = UIHelpers.FormatCompact(val);
                            _yTicks[i].rectTransform.anchoredPosition =
                                new Vector2(2f, 8f + XAxisBand + 4f + plotH * frac - Fs(6f));
                        }
                        if (_xTicks[i] != null)
                        {
                            if (FlowTrendService.TryYearRange(k, out int y0, out int y1))
                            {
                                int yr = Mathf.RoundToInt(y0 + (y1 - y0) * frac);
                                _xTicks[i].text = UIHelpers.Lf("flowtrend_year", yr);
                            }
                            else _xTicks[i].text = "";
                            _xTicks[i].rectTransform.anchoredPosition =
                                new Vector2(10f + plotX0 + plotW * frac, 4f);
                        }
                    }
                }
                catch (System.Exception) { }
            }
            catch (System.Exception) { }
        }

        private void SetHeader(string pText, Color pColor)
        {
            if (_headerText == null) return;
            _headerText.text = pText;
            _headerText.color = pColor;
        }

        private void ShowChart(bool pOn)
        {
            try
            {
                if (_chartCard != null) _chartCard.gameObject.SetActive(pOn);
                if (_legendRow != null) _legendRow.SetActive(pOn);
            }
            catch (System.Exception) { }
        }
    }
}
