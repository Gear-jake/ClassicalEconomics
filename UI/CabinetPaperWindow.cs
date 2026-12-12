using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core;
// 【2026-12-08 法令页兼容接口】三个长名收成别名：律条引擎 / 帝盒兼容探针 / 外交大修反射读头。
using Laws = EconomyMod.Core.Nation.LawEngine;
using CompatApi = EconomyMod.Core.Compat.CompatMode;
using DujApi = EconomyMod.Core.Compat.DujMetrics;
// 【2026-12-08 法条数据层】反射探测已搬进 Core/Nation/LawSource.cs，页面只读这一个入口。
using LawSrc = EconomyMod.Core.Nation.LawSource;
// 【2026-12-09 · 帝盒展示口径】反射读取层只此一个入口，本窗不写反射。
using EcDisplay = EconomyMod.Core.Compat.EmpirecraftDisplay;
using EcScope = EconomyMod.Core.Compat.EmpireScope;
// 【2026-12-10 · 三家只读口径】外交大修 / 近代战争 / AW3 的反射读头也收成别名（与帝盒同规格、同纪律）；
//   收支究竟由谁供数只问 LedgerPriority，本窗不自己判谁在场。
using DujDisplay = EconomyMod.Core.Compat.DujDisplay;
using LedgerSrc = EconomyMod.Core.Compat.LedgerSource;
using LedgerChan = EconomyMod.Core.Compat.LedgerChannel;
using LedgerTotalsApi = EconomyMod.Core.Compat.LedgerTotals;
using LedgerReadApi = EconomyMod.Core.Compat.LedgerRead;
using LedgerPri = EconomyMod.Core.Compat.LedgerPriority;
using EconomyMod.Core.Market;
using EconomyMod.Core.Military;
using EconomyMod.Core.Trade;
using EconomyMod.Core.Trust;
using EconomyMod.Models;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 重排版】纸本页（二级界面）：
    ///   左页 = 主内容（列表/账目），右页 = 操作/详情；顶部标题行 + 分隔线 + 页脚。
    /// 这一版修：①不再显示基类标题（之前"内阁"盖在页标题上）；②行宽跟随列宽（之前溢出）；
    /// ③文字统一深墨/次级灰两档，字号 12/10，避免浅色看不清。
    /// 外交改为「先选国家 → 再操作」。
    /// </summary>
    public sealed class CabinetPaperWindow : FloatingWindow
    {
        private const float W = 760f;
        private const float H = 560f;
        private const float PadX = 28f;
        private const float TitleH = 46f;

        private static CabinetPaperWindow _instance;
        private static int _page;
        private static long _diploTargetId;
        private static int _diploPending;
        private static string _armyResult;   // 军队指令的最近一次结果   // 0=无 1=宣战 2=停战 3=结盟（二次确认）

        // 【2026-11-30 用户反馈"字看不清"】整体加深并放大一档
        private static readonly Color Ink = new Color32(28, 24, 18, 255);
        private static readonly Color Muted = new Color32(78, 70, 56, 255);
        private static readonly Color Red = new Color32(132, 30, 28, 255);
        private static readonly Color Gold = new Color32(146, 108, 52, 255);

        private RectTransform _left;
        private RectTransform _right;
        private Text _header;
        private Text _subtitle;
        private Text _footer;
        private readonly List<GameObject> _rows = new List<GameObject>();

        // 【拟真化 · 2026-12-08】换页动画 / 标题图标 的载体
        private RectTransform _pagesRect;     // 页容器（淡入 + 上移 8px 只动它）
        private CanvasGroup _pagesGroup;
        private Image _pageIcon;              // 标题栏左侧小图标
        private Coroutine _pageAnim;          // 换页动画句柄（重建/关窗必须停）

        // 【2026-12-07 · 外交页】搜索框 + 全量国家列表
        private const float DipSearchH = 26f;      // 搜索框高
        private const float DipListH = 336f;       // 列表视口高（左列剩余空间）
        private static string _dipSearch;          // 搜索词（静态：整页重建后仍保留玩家输入）
        private RectTransform _dipListContent;     // 列表滚动内容（筛选只重建这里，不碰输入框 ⇒ 不丢焦点）
        private static readonly Color RowSel = new Color32(255, 226, 156, 255);   // 选中行文字（按钮底是深色）

        // 【2026-12-07 · 长列表滚动】统一口径（MakeScrollList 与各页共用）：
        //   视口最短高度 / 整行按钮高度 / 滚动内容行间距 / 内容 padding / 军团列表视口上限
        private const float ScrollMinH = 56f;
        private const float MakeButtonH = 24f;
        private const float ScrollRowGap = 2f;
        private const float ScrollPadH = 6f;
        private const float ArmyListMaxH = 250f;   // 军团列表封顶：给「合计 + 花钱列装」留出高度预算

        // 【文本统一 · 税率行】两个增减按钮的固定设计宽。宽度只由这个常量决定、永不随文本变化，
        //   "-2%" 变 "+10%" 也不会把按钮撑大（实机踩过：按钮忽宽忽窄，还"反着点回不去"）。
        private const float TaxBtnW = 56f;

        // 【2026-12-07 · 军队页】选中军团 + 行军签名
        private static long _armySelectedId;       // 只存 id，对象每次现取（军团会被回收）
        private string _armySig;                   // 上次渲染时「选中 / 选点中 / 目标格」的签名
        private float _armyPollAt;                 // 下次轮询签名的时间点

        internal static bool IsOpen { get { return _instance != null && _instance._visible; } }
        internal static int CurrentPage { get { return _page; } }

        protected override string WindowName { get { return "CabinetPaper"; } }
        protected override float SortingOrder { get { return 10006f; } }
        protected override string TitleKey { get { return "cabinet_title"; } }
        protected override Vector2 AnchorMin { get { return new Vector2(0f, 1f); } }
        protected override Vector2 AnchorMax { get { return new Vector2(0f, 1f); } }
        protected override Vector2 Pivot { get { return new Vector2(0f, 1f); } }
        /// <summary>
        /// 【2026-12-01】新默认位置：在侧栏右侧 16px（x = 侧栏右缘 + 16），顶部与信息栏底部对齐
        /// （y = -(16 + 信息栏缩放后高度 + 20)）。旧默认 (120,-300) 会同时压住信息栏和侧栏。
        /// </summary>
        internal static Vector2 DefaultPos
        {
            get
            {
                try
                {
                    // 侧栏会被 ui_scale 等比放大 ⇒ 右缘 = x + 宽 × 缩放；再让 16px
                    // 侧栏 Width 已经是缩放后的实际宽度 ⇒ 这里不能再乘 ScaleNow（否则 1.2 会算成 1.44）
                    float x = CabinetRailWindow.DefaultPos.x + CabinetRailWindow.Width + 16f;
                    float y = -(16f + CabinetV6Window.ScaledHeight + 20f);
                    return new Vector2(x, y);
                }
                catch (Exception) { return new Vector2(107f, -260f); }
            }
        }

        /// <summary>位置：优先用玩家上次拖到的点（PaperX/PaperY），没设过才用 DefaultPos。</summary>
        protected override Vector2 AnchoredPosition
        {
            get
            {
                try
                {
                    EconomyMod.Services.UiPrefs.Load();
                    if (EconomyMod.Services.UiPrefs.HasPaperPos)
                        return new Vector2(EconomyMod.Services.UiPrefs.PaperX, EconomyMod.Services.UiPrefs.PaperY);
                }
                catch (Exception) { }
                return DefaultPos;
            }
        }
        // 【缩放统一】面板本身也随 ui_scale 放大：只放大字号不放大框，行一多必然顶穿面板。
        protected override Vector2 Size { get { return new Vector2(Fs(W), Fs(H)); } }
        protected override Color BgColor { get { return new Color32(238, 231, 210, 255); } }
        protected override bool UseVanillaSkin { get { return false; } }

        internal static void OpenPage(int page)
        {
            try
            {
                _page = Mathf.Clamp(page, 0, CabinetRailWindow.Pages.Length - 1);
                if (_instance == null) _instance = CreateWindow<CabinetPaperWindow>("CabinetPaper");
                try { Core.RuntimeLog.Log("[内阁] 打开纸本页 " + _page); } catch (Exception) { }
                if (!_instance._visible) _instance.Show(); else _instance.Rebuild();
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 纸本页打开失败：" + e.Message); }
        }

        internal static void CloseIfOpen()
        {
            try { if (_instance != null) _instance.Hide(); } catch (Exception) { }
        }

        protected override void Awake() { base.Awake(); _instance = this; }

        public override void RefreshNow() { Rebuild(); }

        public override void Show()
        {
            // 先按屏高定缩放，再滑入（否则滑入终点按旧缩放算，缩小时会滑偏）
            FitScreenHeight();
            base.Show();      // 基类负责 SetActive / 状态按钮 / 暂停计数，内部 RefreshNow() ⇒ Rebuild()
        }

        public override void Hide()
        {
            // 【拟真化】关窗先掐动画：协程不许在窗口不可见之后继续写文本
            StopPageEnter();
            StopRowAnims();
            StopNumberAnimations(true);
            base.Hide();
        }

        /// <summary>
        /// 【拟真化】打开：从左侧滑入。基类默认是"从画布右缘推入"，纸本页贴在侧栏右边，
        /// 左进更顺；这里只保留一路上滑，不再自己额外调一次 UIFx.SlideX（之前基类与自己各滑一次，
        /// 两个补间同时写 anchoredPosition，实机上会抖）。
        /// </summary>
        protected override void PlayShowAnimation()
        {
            try
            {
                if (_panelRect == null) return;
                UIFx.SlideX(_panelRect, -Fs(W) - 60f, _restingX, null, 0.18f);
            }
            catch (Exception) { }
        }

        // ===== 【拟真化 · 2026-12-08】换页动画 / 页图标 / 数值单元 =====

        /// <summary>页名左侧的小图标（复用现有 IconLoader，按页取图；缺图就不显示，不占位）。</summary>
        private static readonly string[] PageIcons = { "crown", "ledger", "coin", "cabinet", "shield", "nation" };

        private void SyncPageIcon()
        {
            try
            {
                if (_pageIcon == null) return;
                int i = Mathf.Clamp(_page, 0, PageIcons.Length - 1);
                var sp = IconLoader.Get(PageIcons[i]);
                _pageIcon.sprite = sp;
                _pageIcon.enabled = sp != null;
            }
            catch (Exception) { }
        }

        /// <summary>换页：整块内容淡入（0.12s）+ 从下方 8px 上移到位的轻量动画。只动页容器，不重建任何行。</summary>
        private void PlayPageEnter()
        {
            try
            {
                StopPageEnter();
                if (_pagesRect == null || _pagesGroup == null) return;
                if (!UIFx.AnimationsEnabled)
                {
                    _pagesGroup.alpha = 1f;
                    _pagesRect.anchoredPosition = Vector2.zero;
                    return;
                }
                _pageAnim = StartCoroutine(PageEnterCo());
                TryRowsEnter();
            }
            catch (Exception) { }
        }

        // ===== 【拟真化】行入场：换页时新行 0.9 → 1.0 淡入，行间延迟 12ms（超过 20 行不做，避免卡）=====

        private int _lastPageShown = -1;
        private readonly List<Coroutine> _rowsCos = new List<Coroutine>();

        private void TryRowsEnter()
        {
            try
            {
                bool changed = _lastPageShown != _page;
                _lastPageShown = _page;
                if (!changed || !UIFx.AnimationsEnabled) return;
                int n = Mathf.Min(_rows.Count, 20);
                for (int i = 0; i < n; i++)
                {
                    var go = _rows[i];
                    if (go == null) continue;
                    var cg = go.GetComponent<CanvasGroup>();
                    if (cg == null) cg = go.AddComponent<CanvasGroup>();
                    cg.alpha = 0.9f;
                    var co = StartCoroutine(RowFadeCo(cg, i * 0.012f));
                    if (co != null) _rowsCos.Add(co);
                }
            }
            catch (Exception) { }
        }

        private System.Collections.IEnumerator RowFadeCo(CanvasGroup cg, float delay)
        {
            const float dur = 0.10f;
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            float t = 0f;
            while (t < dur)
            {
                if (cg == null) yield break;
                t += Time.unscaledDeltaTime;
                cg.alpha = Mathf.Lerp(0.9f, 1f, Mathf.Clamp01(t / dur));
                yield return null;
            }
            if (cg != null) cg.alpha = 1f;
        }

        private void StopRowAnims()
        {
            for (int i = 0; i < _rowsCos.Count; i++)
            {
                var co = _rowsCos[i];
                if (co == null) continue;
                try { StopCoroutine(co); } catch (Exception) { }
            }
            _rowsCos.Clear();
        }

        private System.Collections.IEnumerator PageEnterCo()
        {
            const float dur = 0.12f;
            const float rise = 8f;
            float t = 0f;
            if (_pagesGroup != null) _pagesGroup.alpha = 0f;
            if (_pagesRect != null) _pagesRect.anchoredPosition = new Vector2(0f, -rise);
            while (t < dur)
            {
                if (_pagesRect == null || _pagesGroup == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / dur));
                _pagesGroup.alpha = k;
                _pagesRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-rise, 0f, k));
                yield return null;
            }
            if (_pagesRect != null) _pagesRect.anchoredPosition = Vector2.zero;
            if (_pagesGroup != null) _pagesGroup.alpha = 1f;
            _pageAnim = null;
        }

        private void StopPageEnter()
        {
            try { if (_pageAnim != null) { StopCoroutine(_pageAnim); _pageAnim = null; } }
            catch (Exception) { }
        }

        /// <summary>
        /// 数值单元：数字右对齐（含千分位）+ 单位用弱一档颜色，整组右贴边。
        /// 数值变化时走 AnimateNumber 滚动（0.3s）；首帧直接落值（不闪）。带语义色（红/绿）时不滚动，
        /// 因为那种值是"警告读数"，滚动反而让人看不出严重程度。
        /// </summary>
        private RectTransform ValueCell(Transform parent, string value, Color? color, string label, float width, float maxWidth = 0f)
        {
            var host = new GameObject("val", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            host.transform.SetParent(parent, false);
            var hg = host.GetComponent<HorizontalLayoutGroup>();
            hg.childAlignment = TextAnchor.MiddleRight;
            hg.childControlWidth = true;
            hg.childControlHeight = false;
            hg.childForceExpandWidth = true;   // 数值列宽度是定值：子文本必须吃满这一列，不许自己长宽
            hg.childForceExpandHeight = false;
            hg.spacing = 2f;
            var le = host.AddComponent<LayoutElement>();
            le.preferredWidth = Fs(width);
            le.minWidth = Fs(width);
            le.flexibleWidth = 0f;

            // 【2026-12-08 修复 · 城名行逗号】合成值（"3 人 · 忠诚 128 · 稳定 99"）不进 SplitValue：
            //   那条链路会对"数字主体"调 GroupDigits 插千分位，而合成串里混着汉字 —— GroupDigits 会按
            //   **每 3 个字符**插一个逗号，实机渲染成「3,人·忠,诚12,8·稳,定99」（用户截图里那串乱逗号）。
            //   这里整串只画一次、右对齐，宽度按 measured 给足（上限 maxWidth）⇒ 数字不会被城名挤成叠字。
            if (UIStyles.IsCompositeValue(value))
            {
                var cgo = UIHelpers.CreateText(value, host.transform, Fs(14f), color ?? Ink, _gameFont, Fs(UIStyles.PaperRowH));
                var ct = cgo.GetComponent<UnityEngine.UI.Text>();
                ct.alignment = TextAnchor.MiddleRight;
                ct.horizontalOverflow = HorizontalWrapMode.Overflow;
                ct.fontStyle = FontStyle.Normal;
                float measured = Fs(width);
                try { measured = Mathf.Max(measured, ct.preferredWidth + Fs(4f)); } catch (Exception) { }
                float cap = maxWidth > 0f ? Fs(maxWidth) : measured;
                float need = Mathf.Min(measured, cap);
                le.preferredWidth = need;
                le.minWidth = need;        // 下行组不再压缩它
                le.flexibleWidth = 0f;
                // 只有真放不下（实测 > 上限）才改成截断：此时宁可省略号，也绝不向左溢出压城名
                // 真放不下就交给 FitText 收口（缩字 → 截断加省略号）。
                // 注意：HorizontalWrapMode 只有 Wrap / Overflow，"Truncate" 在 VerticalWrapMode 上，写错会 CS0117。
                TextLayout.FitSingle(ct, cap);
                return host.GetComponent<RectTransform>();
            }

            // 【文本统一 · 2026-12-08】不再拆「数字 + 单位」两个 Text：
            // 两段各自 Overflow ⇒ 变宽时互相穿插；复合值还会被 GroupDigits 每 3 字符插一个逗号
            // （实机 "3 人 · 128 军 · 5 区 · 99%" 被打成 "3人，·忠诚,128,1·稳定,99" 就是这条路）。
            // 现在整串一段右对齐，由 FitText 收口（缩字 → 再超截断），数值列宽写死 ⇒ 画不到左边标签上。
            string num = value == null ? string.Empty : value.Trim();
            string unit = string.Empty;

            // 纯文字值（"未启用 / 无 / 高"）：不拆、不滚动，整串按正文排
            if (string.IsNullOrEmpty(num))
            {
                var tgo0 = UIHelpers.CreateText(value, host.transform, Fs(14f), color ?? Ink, _gameFont, Fs(UIStyles.PaperRowH));
                var tt0 = tgo0.GetComponent<UnityEngine.UI.Text>();
                tt0.alignment = TextAnchor.MiddleRight;
                TextLayout.FitSingle(tt0, Fs(width));
                return host.GetComponent<RectTransform>();
            }

            var tgo = UIHelpers.CreateText(num, host.transform, Fs(14f), color ?? Ink, _gameFont, Fs(UIStyles.PaperRowH));
            var tt = tgo.GetComponent<UnityEngine.UI.Text>();
            tt.alignment = TextAnchor.MiddleRight;
            tt.fontStyle = FontStyle.Bold;
            // 数值列宽是**已知参数**，直接按它收口：FitText 会缩字、再超就截断加省略号
            TextLayout.FitSingle(tt, Fs(width));
            long parsed;
            if (color == null && UIStyles.TryParseLong(num, out parsed))
                AnimateNumber(tt, _page + "|" + label, parsed, 0.3f);
            else
                tt.text = num;

            if (!string.IsNullOrEmpty(unit))
            {
                Color uc = color.HasValue
                    ? new Color(color.Value.r, color.Value.g, color.Value.b, 0.72f)
                    : UIStyles.PaperUnit;
                var ugo = UIHelpers.CreateText(unit, host.transform, Fs(12f), uc, _gameFont, Fs(UIStyles.PaperRowH));
                var ut = ugo.GetComponent<UnityEngine.UI.Text>();
                ut.alignment = TextAnchor.MiddleLeft;
                ut.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            return host.GetComponent<RectTransform>();
        }

        /// <summary>列内 1px 细分隔线（自占一行、不吃压缩）。</summary>
        private static GameObject Rule(RectTransform col, Color color)
        {
            var go = new GameObject("rule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(col, false);
            var le = go.AddComponent<LayoutElement>();
            float rh = Mathf.Max(1f, Fs(UIStyles.PaperRuleH));
            le.preferredHeight = rh;
            le.minHeight = rh;
            le.flexibleHeight = 0f;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        /// <summary>
        /// 屏幕高度不足时按屏高 0.62 缩小整窗。只缩 localScale、不改 sizeDelta ——
        /// BuildPanel 里边框/页脚/两栏都是用常量 H=560 定位的，直接改尺寸会让它们集体错位。
        /// </summary>
        private void FitScreenHeight()
        {
            try
            {
                if (_panelRect == null) return;
                float screenH = 0f;
                var self = transform as RectTransform;
                if (self != null) screenH = self.rect.height;   // 画布单位：不用 Screen.height，免得和 CanvasScaler 打架
                if (screenH <= 1f) screenH = Screen.height;
                if (screenH <= 1f) return;
                float want = screenH * 0.62f;
                float hh = Fs(H);
                float s = want >= hh ? 1f : Mathf.Max(0.5f, want / hh);
                _panelRect.localScale = new Vector3(s, s, 1f);
            }
            catch (Exception) { }
        }

        // 【2026-12-01】位置记忆：拖动中不写盘，停手 0.5s 后一次性落盘
        private Vector2 _posKnown;
        private bool _posReady;
        private float _posSettleAt;

        private void TrackWindowPosition()
        {
            try
            {
                if (_panelRect == null) return;
                var now = _panelRect.anchoredPosition;
                if (!_posReady) { _posReady = true; _posKnown = now; return; }
                if (Vector2.Distance(now, _posKnown) < 0.5f)
                {
                    if (_posSettleAt > 0f && Time.realtimeSinceStartup >= _posSettleAt)
                    {
                        _posSettleAt = 0f;
                        CaptureRestingX();
                        // 只有真的变了才写盘：滑入动画每次结束也会走到这里，位置没变就不必动 ui_prefs
                        bool moved = !Mathf.Approximately(EconomyMod.Services.UiPrefs.PaperX, now.x)
                            || !Mathf.Approximately(EconomyMod.Services.UiPrefs.PaperY, now.y);
                        EconomyMod.Services.UiPrefs.PaperX = now.x;
                        EconomyMod.Services.UiPrefs.PaperY = now.y;
                        if (moved) EconomyMod.Services.UiPrefs.Save();
                    }
                    return;
                }
                _posKnown = now;
                _posSettleAt = Time.realtimeSinceStartup + 0.5f;
            }
            catch (Exception) { }
        }

        private void Update()
        {
            if (!_visible || _panelRect == null) return;
            TrackWindowPosition();
        }

        /// <summary>
        /// 军队页签名轮询：行军令是**地图侧**改的（选点完成 / 抵达清除），面板收不到任何回调，
        /// 所以每 0.35s 比一次签名（选中军团 + 是否选点中 + 目标格），变了才整页重画。
        /// 为什么不每帧无条件重画：Rebuild 会销毁重建整页（含按钮），每帧重建会把点击与悬停全打断。
        /// </summary>
        private void PollArmyPage()
        {
            try
            {
                if (_page != 4) return;
                if (CabinetRailWindow.CurrentKingdom() == null) return;   // 未认领/世界卸载时签名恒变，别在这里重画
                if (Time.unscaledTime < _armyPollAt) return;
                _armyPollAt = Time.unscaledTime + 0.35f;
                string sig = ArmySignature();
                if (sig == null || sig == _armySig) return;
                Rebuild();
            }
            catch (Exception) { }
        }

        protected override void BuildPanel()
        {
            base.BuildPanel();
            try
            {
                // 关掉基类标题（之前和页标题叠在一起）
                try { if (_titleText != null) _titleText.gameObject.SetActive(false); } catch (Exception) { }

                var body = _panelRect.GetComponent<Image>();
                if (body != null)
                {
                    // 【拟真化】底板不再是一块直角色块：套原版圆角九宫格（window_back_button_bg，
                    // 取不到会自动退回本模组自绘的白色圆角 9-slice），四角是圆的。
                    var frame = UIStyles.FrameSprite;
                    if (frame != null)
                    {
                        body.sprite = frame;
                        body.type = Image.Type.Sliced;
                        body.pixelsPerUnitMultiplier = UIStyles.FrameMultiplier(frame, 10f);
                        body.color = new Color32(238, 231, 210, 255);
                    }
                    else
                    {
                        // 素材全取不到：退回纯色纸面（绝不能把底板画成空图）
                        body.sprite = null;
                        body.type = Image.Type.Simple;
                        body.color = new Color32(238, 231, 210, 255);
                    }
                }
                // 外框 + 内衬：两层圆角叠出 1.5px 描边。原版窗口就是"纸面嵌在框里"，
                // 不是四条 1px 直线拼的方框 —— 那样四角必然是硬直角（一眼就是外挂）。
                UIStyles.AddRoundedFrame(_panelRect, UIStyles.PaperEdge, new Color32(238, 231, 210, 255), 1.5f, 10f);

                // 标题栏：左侧原版风格小图标 + 页名**居中**（原版窗口标题一律居中，不靠左）
                var iconGo = new GameObject("PageIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(_panelRect, false);
                var iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 1f);
                iconRt.pivot = new Vector2(0f, 1f);
                iconRt.anchoredPosition = new Vector2(Fs(PadX), -Fs((TitleH - UIStyles.PaperIconSize) * 0.5f));
                iconRt.sizeDelta = new Vector2(Fs(UIStyles.PaperIconSize), Fs(UIStyles.PaperIconSize));
                _pageIcon = iconGo.GetComponent<Image>();
                _pageIcon.preserveAspect = true;
                _pageIcon.raycastTarget = false;

                _header = Text(0f, (TitleH - 30f) * 0.5f, W, 30f, 22f, Red, TextAnchor.MiddleCenter);
                _subtitle = Text(W - 300f, (TitleH - 22f) * 0.5f, 268f, 22f, 10f, Muted, TextAnchor.MiddleRight);
                Img(PadX, TitleH, W - PadX * 2f, 1f, UIStyles.PaperRule);

                // 中缝
                Img(W * 0.5f - 1f, TitleH + UIStyles.PaperTitleGap, 2f, H - TitleH - 40f, new Color32(206, 196, 168, 255));

                // 页容器：换页动画只动它（淡入 + 上移 8px），行本身不参与任何动画
                var pagesGo = new GameObject("Pages", typeof(RectTransform), typeof(CanvasGroup));
                var pagesRt = pagesGo.GetComponent<RectTransform>();
                pagesRt.SetParent(_panelRect, false);
                pagesRt.anchorMin = Vector2.zero;
                pagesRt.anchorMax = Vector2.one;
                pagesRt.offsetMin = Vector2.zero;
                pagesRt.offsetMax = Vector2.zero;
                _pagesRect = pagesRt;
                _pagesGroup = pagesGo.GetComponent<CanvasGroup>();
                _pagesGroup.interactable = true;
                _pagesGroup.blocksRaycasts = true;

                // 两列（固定留白，用布局组纵向排列）—— 挂进页容器
                _left = Col(0f, 0.5f, PadX, 10f);
                _right = Col(0.5f, 1f, 10f, PadX);

                _footer = Text(0f, H - 22f, W - 20f, 16f, 10f, Muted, TextAnchor.MiddleRight);
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 纸本页版式失败：" + e.Message); }
        }

        private RectTransform Col(float a0, float a1, float padL, float padR)
        {
            var go = new GameObject("col", typeof(RectTransform), typeof(VerticalLayoutGroup));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_pagesRect != null ? _pagesRect : _panelRect, false);
            rt.anchorMin = new Vector2(a0, 0f);
            rt.anchorMax = new Vector2(a1, 1f);
            rt.offsetMin = new Vector2(Fs(padL), Fs(30f));
            rt.offsetMax = new Vector2(-Fs(padR), -(Fs(TitleH) + Fs(UIStyles.PaperTitleGap)));
            var v = go.GetComponent<VerticalLayoutGroup>();
            v.spacing = 2f;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return rt;
        }

        private void Rebuild()
        {
            // 【拟真化】旧行马上要被销毁 ⇒ 先掐掉还在往它们写数的协程（否则回调打到已销毁的 Text）。
            StopNumberAnimations();
            StopRowAnims();
            // 倒序销毁：滚动容器先建、内容行后挂（行是 Content 的子物体），倒序保证先销毁行再销毁容器，
            // 不依赖「销毁父物体时子物体先被登记」这种帧内顺序。
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                var go = _rows[i];
                if (go == null) continue;
                go.SetActive(false);
                Destroy(go);
            }
            _rows.Clear();
            _dipListContent = null;   // 页面被销毁 ⇒ 列表内容容器一起没了，清掉引用防旧句柄写坏
            if (_left == null) return;

            if (_header != null) _header.text = CabinetRailWindow.Pages[Mathf.Clamp(_page, 0, 5)];
            if (_subtitle != null) _subtitle.text = "第 " + (_page + 1) + " 页 / 共 " + CabinetRailWindow.Pages.Length + " 页";
            SyncPageIcon();
            if (_footer != null) _footer.text = "内阁 · 第 " + Date.getCurrentYear() + " 年";

            var k = CabinetRailWindow.CurrentKingdom();
            if (k == null) { Note(_left, "尚未认领国家"); PlayPageEnter(); return; }

            // 【2026-12-10 · 扮演范围】御前顶部常显一行：本页所有「国家」数字都是哪个范围的口径。
            ScopeNote(k);

            // 【信任度线】罢相预警：任何一页都在最上方先亮红字，并安排一次"退扮演"（静态哨兵保证只退一次）
            TrustAlert();

            switch (_page)
            {
                case 0: PageOverview(k); break;
                case 1: PageWarehouse(k); break;
                case 2: PageEconomy(k); break;
                case 3: PageLaw(k); break;
                case 4: PageArmy(k); break;
                default: PageDiplomacy(k); break;
            }
            PlayPageEnter();
        }

        // ===== 信任度（纸本页接线）=====

        /// <summary>
        /// 御前页右栏顶部的"国王信任"区块：一行"分数 · 五档"，一条 20 段纯色进度条。
        /// 为什么分成两行：分数与档位是读数、进度条是手感；挤成一行时进度条只剩不到百像素，五档分界看不出来。
        /// </summary>
        private void TrustSection(RectTransform col)
        {
            try
            {
                var snap = TrustWidgets.Read();
                _rows.Add(TrustWidgets.ScoreRow(col, _gameFont, snap));
                _rows.Add(TrustWidgets.Bar(col, snap));
                if (!snap.Enabled) Note(col, "信任度未启用（设置里打开后生效）");
            }
            catch (Exception) { Note(col, "信任度读取失败"); }
        }

        /// <summary>
        /// 罢相预警：显示红字，并在确认"待处理"后安排一次退扮演。
        /// 为什么先亮红字再退：同步退扮演会当场关窗，玩家一个字都读不到；红字必须先落到屏幕上。
        /// 为什么协程能用：窗口组件挂在 DontDestroyOnLoad 的根物体上，面板 SetActive(false) 不会中断它。
        /// </summary>
        private void TrustAlert()
        {
            bool pending = false;
            try { pending = TrustWidgets.IsDismissalPending(); } catch (Exception) { }
            if (!pending) return;

            try { _rows.Add(TrustWidgets.Alert(_right, _gameFont, "国王正在考虑罢免你")); } catch (Exception) { }

            // 只退一次：静态哨兵在 TrustWidgets 里，重复 Rebuild 不会反复退扮演
            if (!TrustWidgets.TryBeginDismissalExit()) return;
            try { StartCoroutine(ExitRoleplayAfterHint()); } catch (Exception) { }
        }

        /// <summary>0.8 秒后再退扮演（用 Realtime 是因为开面板时游戏被暂停，WaitForSeconds 会永远等不到）。</summary>
        private System.Collections.IEnumerator ExitRoleplayAfterHint()
        {
            yield return new WaitForSecondsRealtime(0.8f);
            try { CabinetV6Window.ExitRoleplay(); } catch (Exception) { }
        }

        /// <summary>
        /// 王命卡片：目标与期限（12 号字换行）+ 接旨 / 请求延期 / 拒绝。
        /// 为什么三按钮走 TrustWidgets 而不是本页的 Action：延期用完、已接旨时要变灰并写出原因，
        /// 本页 Action 只有"可点"一种形态，没有禁用态。
        /// 为什么按钮里调 TrustEngine 而不是在副本上 Accept：RoyalDirective 是 struct，
        /// TrustEngine.Directive 给的是快照，必须在权威实例上操作才会进存档。
        /// </summary>
        private void DirectiveCard()
        {
            RoyalDirective d;
            if (!TrustWidgets.TryReadDirective(out d)) return;

            Section(_left, "王命");
            try { _rows.Add(TrustWidgets.Wrapped(_left, _gameFont, TrustWidgets.DirectiveText(d), 12f, Ink)); }
            catch (Exception) { Note(_left, "王命内容读取失败"); }

            bool accepted = d.Accepted;
            bool delayed = d.Delayed;

            _rows.Add(TrustWidgets.ActionRow(_left, _gameFont, accepted ? "已接旨" : "接旨", !accepted, null,
                () => { TrustWidgets.AcceptDirective(); Rebuild(); }));

            _rows.Add(TrustWidgets.ActionRow(_left, _gameFont, delayed ? "已延期" : "请求延期（-5 信任）", !delayed,
                delayed ? "每条王命只能延期一次" : null,
                () => { TrustWidgets.DelayDirective(); Rebuild(); }));

            _rows.Add(TrustWidgets.ActionRow(_left, _gameFont, "拒绝（-15 信任）", true, null,
                () => { TrustWidgets.DeclineDirective(); Rebuild(); }));
        }

        // ===== 各页 =====

        private void PageOverview(Kingdom k)
        {
            // 【2026-12-10 · 三家只读口径】本年账目的来源由 LedgerPriority 单点判定：
            //   帝盒（TreasurySystem.Report 的 12 个月滚动账）→ 外交（Ledger 的 11 类年度流量，优先取已封账的去年）
            //   → 自算（我方年度计数器）。读不到就顺着同一条链往下退，标签跟着**实际来源**换。
            //   外交部不在此列：它的年度流量是它自己的国库视角，与我们的三层全社会账不同口径，硬接只会造第三套数。
            LedgerTotalsApi totals = LedgerReadApi.Income(k);
            long inc = totals.Income, exp = totals.Expense;
            LedgerSrc src = totals.Source;
            string ecTag = "";
            string srcTagKey = LedgerPri.SuffixKey(src);
            if (srcTagKey != null) ecTag = UIHelpers.L(srcTagKey);
            bool ecLedger = src == LedgerSrc.Empirecraft;
            Section(_left, "本年账目");
            Line(_left, "收入" + ecTag, "+" + inc.ToString("0"), new Color32(24, 92, 108, 255));
            Line(_left, "支出" + ecTag, "-" + exp.ToString("0"), new Color32(158, 92, 30, 255));
            Line(_left, "净额" + ecTag, (inc - exp).ToString("0"), Gold);
            // 【2026-12-10 · 收入明细】帝盒的账按科目记（ResidentTax / LandTax / Customs / Military …）。
            //   只登合计时「净收入 0」分不清是「真没税」还是「读错了」；这里把那本账拆开登两行。
            //   明细永远从 TryTreasuryReport 现取（与上面三个数同一次调用口径），不做任何派生。
            if (ecLedger)
            {
                long ecInc2, ecExp2;
                int ecMonths = 0;
                var ecIncSrc = new List<EcDisplay.EcMoney>();
                var ecExpSrc = new List<EcDisplay.EcMoney>();
                if (EcDisplay.TryTreasuryReport(k, out ecInc2, out ecExp2, out ecMonths, ecIncSrc, ecExpSrc))
                {
                    Line(_left, UIHelpers.L("ec_income_detail"), EcSourceText(ecIncSrc));
                    Line(_left, UIHelpers.L("ec_expense_detail"), EcSourceText(ecExpSrc));
                    if (ecMonths <= 0) Note(_left, UIHelpers.L("ec_ledger_empty"));
                    // 【2026-12-10 用户疑问「收入 8 怎么显示为 0」】帝盒把 InternalTransfer 单列：
                    //   income 汇总里**不含**它（TreasuryRules.Sum 走 transfer_in/out 分支），
                    //   但 income_sources 明细里保留 ⇒ 不解释就成了「收入 0、明细却有 8」。补一行说明。
                    long trIn = 0L, trOut = 0L;
                    for (int si = 0; si < ecIncSrc.Count; si++) if (ecIncSrc[si].Key == "InternalTransfer") trIn = ecIncSrc[si].Amount;
                    for (int si = 0; si < ecExpSrc.Count; si++) if (ecExpSrc[si].Key == "InternalTransfer") trOut = ecExpSrc[si].Amount;
                    if (trIn > 0L || trOut > 0L) Note(_left, UIHelpers.Lf("ec_transfer_note", trIn, trOut));
                }
            }
            // 【2026-12-10 · 外交口径】它的账按 11 类记（Tax/Tribute/Reparations 进；Guard/Arms/Works/Plots/
            //   Overlord/ReparationsPaid 出；Lost/King 是"上缴里收不上来的"与"分给统治者不进国库的"，从国库视角同样扣掉）。
            //   明细与上面三个数同一次读取、同一年（去年已封账就都用去年），并附它账簿里的一次性事件。
            else if (src == LedgerSrc.Diplomacy) { try { DujLedgerDetail(_left, k); } catch (Exception) { Note(_left, "外交账本读取失败"); } }

            Section(_left, "国家");
            int cities = 0, pop = 0;
            // 【2026-12-09 · P2】人口统一走「Σ getPopulationPeople」，不再各页各写一遍。
            // 【2026-12-10 · 扮演范围】帝国模式下这两项是成员王国求和（不 Active 时只有本国一个元素，数值不变）。
            try { cities = EcScope.Cities(k); pop = EcScope.Population(k); } catch (Exception) { }
            Line(_left, "城市", cities + " 座");
            // 【2026-12-12 · 冲突裁决 · 只标注不修改】钢铁图志把人口按 1K 折算（并 patch 了原版统计行）。
            //   我们仍显示真实人口、不跟随折算；只在这一行后面缀一句极短提示，让玩家知道两边为什么不同。
            string popText = pop.ToString("0");
            if (Core.Compat.ConflictRules.NoteSteelAtlasPopulation) popText += UIHelpers.L("compat_steel_pop_note");
            Line(_left, "人口", popText);
            // 金库：帝国模式优先用帝盒的帝国级金库（Empire.CurrentMoney，与它帝国页同源），
            // 读不到才退回我们自己的王国金库 —— 绝不拿 0 冒充。
            long purse = 0L;
            try { purse = NationEngine.Treasury; } catch (Exception) { purse = 0L; }
            bool empirePurse = false;
            if (EcScope.ActiveFor(k))
            {
                long empireGold;
                if (EcScope.TryEmpireTreasury(k, out empireGold)) { purse = empireGold; empirePurse = true; }
            }
            Line(_left, empirePurse ? UIHelpers.L("scope_treasury") : "国王金库", purse.ToString("0") + " 金");

            // 【2026-11-30 用户要求】左页底部：国土小地图
            Section(_left, "国土");
            try
            {
                var sprite = TerritoryRenderers.Render(k, 190, 120);
                if (sprite != null) ImgRect(_left, 190f, 120f, sprite);
                else Note(_left, "暂时画不出国土图（缺地块数据）");
            }
            catch (Exception) { Note(_left, "国土图渲染失败"); }

            // 【信任度线】王命卡片：目标 + 期限 + 接旨/延期/拒绝（放左页底部，右页留给朝局数据）
            DirectiveCard();

            // 【信任度线】御前页右栏顶部：国王信任（分数 + 五档 + 分段进度条）
            TrustSection(_right);

            Section(_right, "朝局");
            // 【2026-12-09 · 帝盒口径】物价指数改读帝盒 CommodityMarketSystem.PriceLevel（1.0 = 照底价，按需求额加权）。
            float priceLv = 0f;
            bool ecPrice = k != null && EcDisplay.TryPriceLevel(k, out priceLv);
            float pricePct = ecPrice ? priceLv * 100f : PriceLevel.IndexPercent;
            Line(_right, "物价指数" + (ecPrice ? UIHelpers.L("ec_src_suffix") : ""), Mathf.RoundToInt(pricePct) + "%");
            Line(_right, "在途商队", MerchantUnits.LandActive + " 支");
            Line(_right, "在途商船", MerchantUnits.SeaActive + " 艘");

            // 【2026-12-09 · P2 消除同名两套数】帝盒在场 → 展示它的人口组（12 阶层）；不在场 → 我们自己的 4 阶层扫实体。
            //   帝盒在场却读不到（无小人模式关闭 / 人口库未建账）时显示「—」：0 会读成「真的没人」。
            // 短路求值：k == null 时 TryClassPopulation 不会执行，out 不赋值 ⇒ 必须先给初值（CS0165）
            float[] ecSizes = null;
            float ecPopTotal = 0f;
            bool ecEstates = k != null && EcDisplay.TryClassPopulation(k, out ecSizes, out ecPopTotal);
            Section(_right, (ecEstates || EcDisplay.Present) ? UIHelpers.L("ec_estate_header") : "阶层（税率 / 人口）");
            if (ecEstates) EstateLinesEc(k, ecSizes, ecPopTotal);
            else if (EcDisplay.Present) Note(_right, EcDisplay.Dash);
            else { try { EstateLines(k, pop); } catch (Exception) { Note(_right, "阶层数据读取失败"); } }

            // 【2026-11-30 用户要求】右页：文化 / 种族 / 宗教
            Section(_right, "文化 · 种族 · 宗教");
            string culture = "-", religion = "-", race = "-";
            try { if (k.culture != null) culture = k.culture.name; } catch (Exception) { }
            try { if (k.religion != null) religion = k.religion.name; } catch (Exception) { }
            try { var ra = k.getActorAsset(); if (ra != null) race = string.IsNullOrEmpty(ra.name_locale) ? ra.id : UIHelpers.L(ra.name_locale); } catch (Exception) { }
            Line(_right, "文化", culture);
            Line(_right, "种族", race);
            Line(_right, "宗教", religion);

            Action(_right, "退出扮演（L）", () => CabinetV6Window.ExitRoleplay());
        }

        /// <summary>四个阶层的税率与人口占比（阶层判定走我们自己的 EstateClassifier）。</summary>
        private void EstateLines(Kingdom k, int totalPop)
        {
            int[] counts = new int[4];
            int sampled = 0;
            try
            {
                var units = k.getUnits();
                if (units != null)
                {
                    float line = 0f;
                    try { var d = EconomyMod.Core.Data.CityEconomy.Of(k.capital); if (d != null) line = d.BurgherLine; } catch (Exception) { }
                    foreach (var u in units)
                    {
                        if (u == null || !u.isAlive()) continue;
                        int e = 0;
                        try { e = EconomyMod.Core.Estates.EstateClassifier.EstateOf(u, line); } catch (Exception) { }
                        if (e >= 0 && e < 4) counts[e]++;
                        if (++sampled >= 800) break;
                    }
                }
            }
            catch (Exception) { }

            int total = Math.Max(1, sampled);
            string[] names = { "贵族", "士兵", "市民", "平民" };
            for (int i = 0; i < 4; i++)
            {
                float rate = 0f;
                try { rate = EconomyMod.Core.Estates.EstateProfile.RateOf(i); } catch (Exception) { }
                // 【2026-12-09 修挤压】原来用全角空格连接两个百分比（"5%　6%"），渲染出来两段贴在一起，
                //   换成「% · %」明确分段。
                string v = (rate * 100f).ToString("0.#") + "% · " + (counts[i] * 100f / total).ToString("0") + "%";
                Line(_right, names[i], v);
            }
        }

        /// <summary>
        /// 帝盒 12 阶层人口占比（含背景人口）。税率是**帝盒国级单档**（GetTaxRate = 帝国基准 + 政体档位），
        /// 不是逐阶层各一档，所以只登一行；逐行重复同一个税率等于假装有 12 个税率。
        /// 12 行放不下一屏，挂固定高度滚动容器；读不到就整块不登（不伪造 0%）。
        /// </summary>
        private void EstateLinesEc(Kingdom k, float[] pSizes, float pTotal)
        {
            double rate;
            if (EcDisplay.TryTaxRate(k, out rate))
                Line(_right, UIHelpers.L("ec_tax_national"), (rate * 100d).ToString("0.#") + "%");

            var col = MakeScrollList(_right, "ClassScroll", UIStyles.PaperRowH * 6f + 6f);
            if (col == null) col = _right;
            float denom = pTotal > 0f ? pTotal : 1f;
            for (int i = 0; i < pSizes.Length; i++)
            {
                string key = EcDisplay.ClassKey(i);
                string name = string.IsNullOrEmpty(key) ? i.ToString() : UIHelpers.L(key);
                Line(col, name, (pSizes[i] * 100f / denom).ToString("0.#") + "%");
            }
        }

        private void PageWarehouse(Kingdom k)
        {
            // 【2026-12-08 修复 · 仓库页硬截断】原来只画前 8 座城，且左栏没有滚动 ——
            // 第 9 座起既看不到也滚不到。现在左栏整栏是滚动容器，城数不再截断。
            var cityCol = MakeScrollList(_left, "CityScroll");
            if (cityCol == null) cityCol = _left;   // 视口建不出来就退回直挂，避免整页空掉

            Section(cityCol, "城市（人口 · 忠诚 · 稳定）");
            float cityValueMaxW = CityValueMaxW();
            string citySample0 = null, citySample1 = null;
            try
            {
                if (k.cities != null)
                    for (int i = 0; i < k.cities.Count; i++)
                    {
                        var c = k.cities[i];
                        if (c == null || c.isRekt()) continue;
                        // 【2026-11-30 用户要求】用**原版忠诚数值**（城市面板"忠诚"悬浮里那个合计，如 171），
                        // 不是百分比；后面再加王国稳定度（0~100，来自 StabilityEngine）。
                        long loy = 0L;
                        bool hasLoy = false;
                        try { loy = (long)c.getLoyalty(false); hasLoy = true; } catch (Exception) { }
                        if (!hasLoy) { try { loy = (long)c.getLoyalty(true); hasLoy = true; } catch (Exception) { } }
                        // 【2026-12-09】逐城稳定改读帝盒 CityStabilitySystem.Effective ——
                        //   原来把**国级**稳定度贴在每一座城上，同一个词两套数；帝盒读不到才退回国级自算。
                        float cityStab;
                        int stab;
                        if (EcDisplay.TryCityStability(c, out cityStab)) stab = Mathf.RoundToInt(cityStab);
                        else
                        {
                            stab = 100;
                            try { stab = EconomyMod.Core.Unrest.StabilityEngine.GetKingdomStability(k.id); } catch (Exception) { }
                        }
                        // 数值一律 "0" + InvariantCulture：不带千分位（N0 在部分语言下会出逗号），
                        // 分隔统一「 · 」（半角中点 + 两侧空格），标点全半角。
                        string v = c.getPopulationPeople().ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " 人"
                            + (hasLoy ? " · 忠诚 " + loy.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "")
                            + " · 稳定 " + stab.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                        string title = (c == k.capital ? "★ " : "") + c.name;
                        if (citySample0 == null) citySample0 = title + " | " + v;
                        else if (citySample1 == null) citySample1 = title + " | " + v;
                        Line(cityCol, title, v, null, cityValueMaxW, true);
                    }
            }
            catch (Exception) { }
            LogCitySample(citySample0, citySample1);   // 实机核对：前 2 行原文（逗号是否消失一眼可辨）

            // 【2026-11-30 用户要求】恢复"点建筑 → 点地图放置"的原版建造流程
            // 【2026-12-07 · 长列表】右栏整栏包一层滚动：可放置原版建筑是按种族过滤的列表（最多近 20 条），
            // 满量时 20×24 直接顶出面板；这里与外交页同一套滚动口径，建筑多也只在右栏里滚。
            var whCol = MakeScrollList(_right, "WarehouseScroll");
            if (whCol == null) whCol = _right;   // 视口建不出来就退回直挂

            // 【2026-12-10 · 帝盒接管建造】无小人模式下帝盒按月自己施工（CityConstructionSystem.Settle →
            //   Advance / StartNext 自己挑地皮、盖房、拆荒屋、修路），玩家再点原版建筑就是在它背后插队。
            //   所以这里**整块隐藏**原版建筑区（不是禁用），只留一行说明 + 各城既有建筑数（只读）。
            string ecBuildWhy;
            if (EcDisplay.BuildingsManagedByEmpire(out ecBuildWhy))
            {
                Section(whCol, UIHelpers.L("ec_build_header"));
                Note(whCol, UIHelpers.L("ec_build_managed"));
                try
                {
                    if (k != null && k.cities != null)
                        for (int ci = 0; ci < k.cities.Count && ci < 12; ci++)
                        {
                            var c0 = k.cities[ci];
                            if (c0 == null || c0.isRekt()) continue;
                            int total;
                            if (!EcDisplay.TryCityBuildings(c0, out total)) continue;
                            Line(whCol, (c0 == k.capital ? "★ " : string.Empty) + c0.name,
                                total.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " 座");
                        }
                }
                catch (Exception) { }
            }
            else
            {
                Section(whCol, "兴建原版建筑");
                if (NationEngine.IsNativePlacing)
                {
                    Line(whCol, "放置模式", NationEngine.NativeBuildName, new Color32(160, 96, 24, 255));
                    Action(whCol, "取消放置", () => { try { NationEngine.CancelNativePlacement(); } catch (Exception) { } });
                }
                else
                {
                    Note(whCol, "点一个建筑 → 再点地图上的本国领土（右键取消）");
                    try
                    {
                        var builds = NativeBuildings.Available(k);
                        for (int b = 0; b < builds.Count; b++)
                        {
                            var entry = builds[b];
                            Action(whCol, entry.Label, () => { try { NationEngine.BeginNativePlacement(entry.Id, entry.Label); } catch (Exception) { } });
                        }
                    }
                    catch (Exception) { }
                }
            }

            Section(whCol, "特殊建筑（走国库）");
            var cap = k.capital;
            if (cap == null) { Note(whCol, "没有首都"); return; }
            Note(whCol, "首都：" + cap.name);
            int yr = Date.getCurrentYear();
            var cityRef = cap;
            if (NationEngine.MarketBuildAvailable) Action(whCol, "建造 市集", () => { try { NationEngine.TryBuild(k, cityRef, NationEngine.BuildingKind.Market, yr); } catch (Exception) { } });
            if (NationEngine.GranaryBuildAvailable) Action(whCol, "建造 粮仓", () => { try { NationEngine.TryBuild(k, cityRef, NationEngine.BuildingKind.Granary, yr); } catch (Exception) { } });
        }

        /// <summary>
        /// 城名列的数值列可用宽（设计稿单位）：整栏宽 × 0.62，下限 PaperValueW。
        /// 合成值（人口 · 忠诚 · 稳定）比单个数字宽得多，不给足宽就会被 Overflow 向左糊到城名上。
        /// </summary>
        private float CityValueMaxW()
        {
            try
            {
                float colUnits = _left != null ? _left.rect.width : 0f;      // 画布单位
                float unit = Mathf.Max(0.01f, Fs(1f));                        // 1 设计单位 = Fs(1) 画布单位
                float designW = colUnits / unit;
                if (designW < 160f) designW = 300f;                          // 布局还没跑（rect=0）时按 300 设计单位兜底
                // 【2026-12-09 修重叠】原 0.62 把标签列压到只剩 38%-8px，「阶层（税率 / 人口）」这类标题被截成
            //   「阶层（税率…」。降到 0.46：标签有 54%，数值列仍够放「5% · 6%」这种两段值。
            return Mathf.Max(UIStyles.PaperValueW, designW * 0.46f);
            }
            catch (Exception) { return UIStyles.PaperValueW * 1.6f; }
        }

        private static string _citySampleSig;

        /// <summary>实机核对用：把城名行前 2 行的**原文**写进 runtime.log（同一签名只打一次，不刷屏）。</summary>
        private void LogCitySample(string line0, string line1)
        {
            try
            {
                string a = string.IsNullOrEmpty(line0) ? "<空>" : line0;
                string b = string.IsNullOrEmpty(line1) ? "<空>" : line1;
                string sig = a + "\n" + b;
                if (sig == _citySampleSig) return;
                _citySampleSig = sig;
                Core.RuntimeLog.Log("[纸本页] 城名行样本=" + a + " || " + b);
            }
            catch (Exception) { }
        }

        private void PageEconomy(Kingdom k)
        {
            // 【2026-12-10 · 帝盒商品 / 近代战争商品】两家都自带商品表（帝盒 CommodityMarketSystem +
            //   Commodities.json；近代战争 InternationalTradeSystem.Goods + NationalMarket），我们那 8 种特产
            //   只是我们自己的口径，并排出现就是「同名两套数」。所以先按来源取一家：帝盒的名称走它自己的
            //   本地化键 commodity_<id>，近代战争用它自己的商品 id，都不自造翻译。
            // 【2026-12-10 · 三家只读口径】商品区同样只问来源：帝盒商品市场 > 近代战争国别市场 > 我方的 8 种特产。
            //   两套商品并排出现就是「同名两套数」，所以只允许一家上场；近代战争读不到（市场没跑起来）才退回自算。
            var ecGoods = new List<EcDisplay.EcGood>();
            LedgerSrc goodsSrc = LedgerPri.Resolve(LedgerChan.Goods, k);
            bool ecMarket = goodsSrc == LedgerSrc.Empirecraft && k != null && EcDisplay.TryGoods(k, ecGoods);
            var emwGoods = new List<DujDisplay.ModernGood>();
            bool emwMarket = !ecMarket && goodsSrc == LedgerSrc.ModernWar && k != null
                && DujDisplay.TryGoods(k, out emwGoods);
            if (ecMarket)
            {
                Section(_left, UIHelpers.L("ec_goods_header"));
                var goodCol = MakeScrollList(_left, "GoodsScroll", 168f);
                if (goodCol == null) goodCol = _left;   // 视口建不出来就退回直挂，避免整块消失
                if (ecGoods.Count == 0) Note(goodCol, EcDisplay.Dash);
                for (int i = 0; i < ecGoods.Count; i++)
                {
                    var good = ecGoods[i];
                    string price = good.Price.ToString("0.0") + " 金"
                        + (good.Live ? string.Empty : UIHelpers.L("ec_goods_base_tag"));
                    Line(goodCol, good.Name, price);
                }
            }
            else if (emwMarket)
            {
                // 【近代战争 · 商品价与国库实物】同一套 UI 形态（滚动列表 + 名称/数值两列），只把口径换成它的：
                //   价 = NationalMarket.Quote（国别现价，季度定价）、存 = NationalMarket.Stock（全国实际持有）、
                //   国库 = TreasuryBudget.Stock（**首都仓**实物，它对"国库实物"的定义就是这个）。
                //   商品 id 用它自己的（InternationalTradeSystem.Goods），不自造翻译、不与我们 8 种特产换算。
                Section(_left, UIHelpers.L("emw_goods_header"));
                var emwCol = MakeScrollList(_left, "ModernGoodsScroll", 168f);
                if (emwCol == null) emwCol = _left;   // 视口建不出来就退回直挂，避免整块消失
                if (emwGoods.Count == 0) Note(emwCol, UIHelpers.L("emw_goods_empty"));
                for (int i = 0; i < emwGoods.Count; i++)
                {
                    var eg = emwGoods[i];
                    string gv = eg.Price.ToString("0.0") + " 金 · 存 " + eg.Stock.ToString("0")
                        + (eg.Treasury > 0 ? " · 国库 " + eg.Treasury.ToString("0") : string.Empty);
                    Line(emwCol, eg.Id, gv);
                }
                int more = DujDisplay.LastGoodsTotal - emwGoods.Count;
                if (more > 0) Note(emwCol, UIHelpers.Lf("emw_goods_more", more));
            }
            else
            {
                Section(_left, "特产现价");
                var ids = new[] { "beer", "pottery", "ironware", "textile", "honey", "herbs", "fur", "spice" };
                for (int i = 0; i < ids.Length; i++)
                {
                    var def = SpecialtyCatalog.Lookup(ids[i]);
                    if (def == null) continue;
                    LineWithIcon(_left, "cargo_" + ids[i] + "_64", UIHelpers.L(def.NameKey), PriceLevel.Apply(def.BasePrice) + " 金");
                }
            }

            // 【2026-11-30 用户要求】左页底部加经济折线（收入 / 支出 / 结余）
            // 【2026-12-10】帝盒在场时这条线改画它的月度流水（见 EconomyChart），X 轴标「帝盒口径」。
            Section(_left, "近年经济");
            try { EconomyChart(_left, 300f, 108f, k); } catch (Exception) { Note(_left, "折线绘制失败"); }

            // 【2026-11-30 用户要求】税收调节：全国一档 + 逐城一档（都走我们的四阶层税率库）
            Section(_right, "税收");
            float nationRate = 0f;
            try { nationRate = EconomyMod.Core.Data.CityEconomy.TaxRateOf(k.capital, 3, k); } catch (Exception) { nationRate = 0f; }
            int avgPct = (int)Math.Round(nationRate * 100f);

            // 【信任度线 · 门控】加税不许越过信任允许的上限；减税永远放行（设计稿只限制"加"）
            var taxSnap = TrustWidgets.Read();
            int taxCapPct = Mathf.RoundToInt(taxSnap.TaxCap * 100f);
            string nationTaxWhy = TrustWidgets.TaxBlockReason(taxSnap, nationRate, 0.05f);

            // 【布局】全国税率：左侧文本 + 右侧两个 96×22 小按钮放在**同一行**（按钮不再独占整行，行文本优先）
            // 【2026-12-10 · 扮演范围】帝国模式下这一对按钮改的是**每个成员王国**（逐国独立 try/catch），
            //   所以标题与按钮文案都写明「帝国」，下面再补一行作用国数 —— 不让玩家以为只调了自己一国。
            bool empireTax = EcScope.ActiveFor(k);
            int realmN = EcScope.RealmCount(k);
            TaxPair(_right, (empireTax ? UIHelpers.Lf("scope_tax_fmt", realmN) : "全国税率（平民）") + "  " + avgPct + "%", 96f,
                empireTax ? "帝国 -5%" : "全国 -5%", empireTax ? "帝国 +5%" : "全国 +5%",
                nationTaxWhy != null, nationTaxWhy,
                () => { try { AdjustNationTax(k, -0.05f); } catch (Exception) { } },
                () => { try { AdjustNationTax(k, +0.05f); } catch (Exception) { } });
            if (empireTax) Note(_right, UIHelpers.Lf("scope_act_fmt", realmN));

            int blockedCities = 0;
            try
            {
                if (k.cities != null)
                    for (int ci = 0; ci < k.cities.Count && ci < 6; ci++)
                    {
                        var city = k.cities[ci];
                        if (city == null || city.isRekt()) continue;
                        float cityRate = 0f;
                        try { cityRate = EconomyMod.Core.Data.CityEconomy.TaxRateOf(city, 3, k); } catch (Exception) { cityRate = 0f; }
                        int pct = (int)Math.Round(cityRate * 100f);
                        var cr = city;
                        string cityWhy = TrustWidgets.TaxBlockReason(taxSnap, cityRate, 0.02f);
                        if (cityWhy != null) blockedCities++;

                        // 城名与税率一起放左侧文本、右侧两个 74×22 小按钮：城市名不会再被按钮顶掉
                        TaxPair(_right, (cr == k.capital ? "★ " : "") + cr.name + "  " + pct + "%", 74f, "-2%", "+2%",
                            cityWhy != null, null,   // 城市行不逐条写红字（6 城会叠 6 行提示），末尾汇总一行
                            () => { try { AdjustCityTax(cr, -0.02f); } catch (Exception) { } },
                            () => { try { AdjustCityTax(cr, +0.02f); } catch (Exception) { } });
                    }
            }
            catch (Exception) { }

            // 汇总提示：国家行已经写清原因时就不再重复（同一档位下 6 座城会全灰）
            if (blockedCities > 0 && string.IsNullOrEmpty(nationTaxWhy))
                Warn(_right, "灰掉的加税按钮已达信任上限 " + taxCapPct + "%");

            Section(_right, "商队");
            Line(_right, "在途商队", MerchantUnits.LandActive + " 支");
            Line(_right, "在途商船", MerchantUnits.SeaActive + " 艘");
            Line(_right, "本年到达", MerchantUnits.ArrivalsThisYear + " 次");
            Line(_right, "本年损耗", MerchantUnits.LostThisYear + " 金");
        }

        private void PageDecree(Kingdom k)
        {
            int year = Date.getCurrentYear();
            Section(_left, "诏令（短期）");
            Line(_left, "救济", NationEngine.ReliefReadyYear > year ? (NationEngine.ReliefReadyYear + " 年后") : "可颁布");
            Line(_left, "庆典", NationEngine.FestivalReadyYear > year ? (NationEngine.FestivalReadyYear + " 年后") : "可颁布");
            Action(_left, "颁布 救济", () => { try { NationEngine.TryEmergencyRelief(year); } catch (Exception) { } });
            Action(_left, "颁布 庆典", () => { try { NationEngine.TryFestival(year); } catch (Exception) { } });

            // 【2026-12-08 修复 · 诏令页顶穿】国策条目原来直挂右栏、无滚动，条数一涨就顶穿面板底。
            // 右栏整栏改成滚动容器（与法令页/外交页同一套口径）。
            var decCol = MakeScrollList(_right, "DecreeScroll");
            if (decCol == null) decCol = _right;   // 视口建不出来就退回直挂

            Section(decCol, "国策（长期）");
            int slots = 3;
            try { var cfg = UnrestConfig.Instance; if (cfg != null) slots = cfg.PolicySlots; } catch (Exception) { }
            Line(decCol, "槽位", NationEngine.SlotCount + " / " + slots);
            for (int i = 0; i < NationEngine.PolicyKindCount; i++)
            {
                var kind = (NationEngine.PolicyKind)i;
                int tier = NationEngine.GetPolicyTier(kind);
                string nm = NationEngine.PolicyName(kind);
                Line(decCol, nm, tier > 0 ? ("第 " + tier + " 档") : "未启用");
                var kk = kind;
                int next = Math.Min(NationEngine.TierCount, tier + 1);
                if (tier <= 0) Action(decCol, "启用 " + nm, () => { try { NationEngine.EnablePolicy(kk, 1, year); } catch (Exception) { } });
                else if (tier < NationEngine.TierCount) Action(decCol, "升档 " + nm, () => { try { NationEngine.EnablePolicy(kk, next, year); } catch (Exception) { } });
                else Action(decCol, "停用 " + nm, () => { try { NationEngine.DisablePolicy(kk); } catch (Exception) { } });
            }
        }

        /// <summary>
        /// 【2026-11-30 方案 B】律条页：长期被动、占 3 个法条槽、花钱颁布/免费废除。
        ///
        /// 【2026-12-08 扩充 · 兼容接口】两条线：
        ///   ① 本模组律条 6 条 → **16 条 · 四类**（税制/贸易/军事/民生，每类 4 条），仍同时最多 3 条 ⇒ 玩家必须选；
        ///   ② 顶部先按**在场模组**选数据源，优先级 帝盒 &gt; 外交大修 &gt; 本模组，并明写「当前法律来源」。
        /// 兼容源一律反射 + try/catch：任何一步读不到就整块退回本模组 16 条，页面不会空掉、更不会崩。
        /// 纪律：本页对别人的数据只读；唯一的写是「帝盒法则切换」——走它自己的官方入口 WorldLawAsset.toggle(bool)。
        /// </summary>
        private void PageLaw(Kingdom k)
        {
            int year = Date.getCurrentYear();

            // ── ① 数据层：三种来源（本模组 / 帝盒 / 外交大修）统一走 LawSource ─────
            // 本页不再自己反射读别人的法律：谁在场、能不能点、失败原因都由数据层给。
            try { LawSrc.Refresh(k); } catch (Exception) { }

            // ── ② 顶部一行：当前法律来源 ─────────────────────────────
            Line(_left, UIHelpers.L("law_src_label"), UIHelpers.L(LawSrc.SourceNameKey),
                LawSrc.Current == EconomyMod.Core.Nation.LawSourceKind.Ours ? (Color?)null : Red);
            string headKey = LawText0(LawSrc.HeaderKey);
            if (headKey.Length > 0) Note(_left, UIHelpers.L(headKey));
            string failKey = LawText0(LawSrc.FailNoteKey);
            if (failKey.Length > 0) Note(_left, UIHelpers.L(failKey));

            // ── ③ 本模组口径读数 ──────────────────────────────────
            // 【2026-12-13 修·通路审查】原注释说「换成别人的法条只改了界面，律条照样进 TaxMul」，那已过时：
            //   LawSource 接管后 LawEngine 四个出口首行就返回中性值，律条**真的不生效**。
            //   继续亮我方读数会让人以为「3 条法在行、税收却 100%」是 bug ⇒ 接管时只给一行说明。
            Section(_left, UIHelpers.L("law_sum_header"));
            bool lawOurs = EconomyMod.Core.Nation.LawSource.Current == EconomyMod.Core.Nation.LawSourceKind.Ours;
            if (!lawOurs) Note(_left, UIHelpers.L("law_engine_yielded"));
            Line(_left, UIHelpers.L("law_slots"), Laws.ActiveCount + " / " + Laws.MaxLaws);
            if (lawOurs)
            Line(_left, UIHelpers.L("law_taxmul"), (Laws.TaxMul * 100f).ToString("0") + "%",
                Laws.TaxMul >= 1f ? new Color32(24, 92, 108, 255) : new Color32(158, 92, 30, 255));
            if (lawOurs) Line(_left, UIHelpers.L("law_trademul"), (Laws.TradeMul * 100f).ToString("0") + "%",
                Laws.TradeMul >= 1f ? new Color32(24, 92, 108, 255) : new Color32(158, 92, 30, 255));
            if (lawOurs) Line(_left, UIHelpers.L("law_stab"),
                (Laws.StabilityBonus >= 0 ? "+" : "") + Laws.StabilityBonus);
            if (lawOurs && Laws.ArmyCapBonus != 0) Line(_left, UIHelpers.L("law_armycap"), "+" + Laws.ArmyCapBonus);

            // ── ④ 右栏：整栏一个滚动 ────────────────────────────────
            // 【2026-12-07 长列表】16 条 + 四类小标题 + 每条的按钮，条数一涨就只在右栏里滚，绝不顶穿面板。
            var lawCol = MakeScrollList(_right, "LawScroll");
            if (lawCol == null) lawCol = _right;   // 视口建不出来就退回直挂

            string noteKey = LawText0(LawSrc.NoteKey);
            if (noteKey.Length > 0) Note(lawCol, UIHelpers.L(noteKey));

            int count = 0;
            try { count = LawSrc.Count; } catch (Exception) { count = 0; }
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                string nm = LawText(() => LawSrc.NameOf(idx));
                if (nm.Length == 0) continue;
                string eff = LawText(() => LawSrc.EffectOf(idx));
                bool on = LawFlag(() => LawSrc.IsActive(idx));

                // 一条 = 一行「○ 名 …… 效果」（左名右值，走 PairRow）+ 一个**固定宽**按钮。
                // 按钮不占文字的行内宽度，所以不会出现「数值与单位错位、逗号乱入」。
                Line(lawCol, (on ? "● " : "○ ") + nm, eff,
                    on ? (Color?)new Color32(24, 92, 108, 255) : (Color?)null);

                if (!LawFlag(() => LawSrc.CanToggle(idx)))
                {
                    string st = LawText(() => LawSrc.StateOf(idx));
                    if (st.Length > 0) Note(lawCol, st);
                    continue;
                }
                string btnLabel = on ? UIHelpers.Lf("law_btn_repeal", nm) : UIHelpers.Lf("law_btn_enact", nm);
                FixedButton(lawCol, btnLabel, 132f, () =>
                {
                    try
                    {
                        string fk, fa;
                        if (!LawSrc.TryToggle(idx, out fk, out fa))
                        {
                            string msg = string.IsNullOrEmpty(fa) ? UIHelpers.L(fk) : UIHelpers.Lf(fk, fa);
                            if (!string.IsNullOrEmpty(msg)) Note(lawCol, msg);
                        }
                    }
                    catch (Exception) { }
                });
            }

            LawDecreeSection(lawCol, year);   // 诏令是我们自己的机制，三种来源下都保留
        }

        /// <summary>读 LawSource 的文本字段：任何异常都退化成空串（页面不空、也不崩）。</summary>
        private static string LawText(Func<string> pRead)
        {
            try { return pRead == null ? string.Empty : (pRead() ?? string.Empty); } catch (Exception) { return string.Empty; }
        }

        private static string LawText0(string pValue) { return pValue ?? string.Empty; }

        private static bool LawFlag(Func<bool> pRead)
        {
            try { return pRead != null && pRead(); } catch (Exception) { return false; }
        }

        /// <summary>固定宽小按钮：宽度只由参数决定，文案超宽由 TextLayout 缩字/截断。</summary>
        private void FixedButton(RectTransform col, string label, float w, Action onClick)
        {
            _rows.Add(MakeButton(col, label, UnityEngine.Color.white, true, onClick, true, w, 22f).gameObject);
        }

        /// <summary>来源名（0 本模组 / 1 帝盒 / 2 外交大修）。</summary>
        private static string LawSourceName(int pSrc)
        {
            if (pSrc == 1) return UIHelpers.L("law_src_ec");
            if (pSrc == 2) return UIHelpers.L("law_src_duj");
            return UIHelpers.L("law_src_ours");
        }

        /// <summary>不可点按钮（与 <see cref="Action"/> 同尺寸；走 MakeButton 的禁用态：灰掉 + 半透明）。</summary>
        private void ActionDisabled(RectTransform col, string label)
        {
            _rows.Add(MakeButton(col, label, UnityEngine.Color.white, false, null, true).gameObject);
        }

        /// <summary>
        /// 外交大修（DiplomacyOverhaul）：它的政策/法案/政体由它自己管，本页**只读展示** + 一句「由外交大修管理」。
        /// 数据全经 <see cref="DujApi"/>（DujMetrics，全项目唯一的反射读头）：
        ///   它已把 DiplomacyOverhaul.Policies / Policy / Bill / Parliament / Government 逐项 try 过，缺哪个就那一项降级。
        /// 这里不写它任何类型名、不 Assembly.Load —— 与 Test-DujYield 的纪律一致。
        /// </summary>
        private void DiplomacyLawSection(RectTransform col, Kingdom k, List<DujApi.PolicyRow> rows, string pErr)
        {
            Section(col, UIHelpers.L("law_duj_header"));
            Note(col, UIHelpers.L("law_duj_note"));
            try
            {
                int form;
                bool republic;
                if (DujApi.TryGovernment(k, out form, out republic))
                    Line(col, UIHelpers.L("law_duj_gov"),
                        UIHelpers.L(republic ? "law_duj_gov_republic" : "law_duj_gov_monarchy"));
            }
            catch (Exception) { }

            if (rows == null || rows.Count == 0)
            {
                Note(col, string.IsNullOrEmpty(pErr) ? UIHelpers.L("law_duj_none")
                    : UIHelpers.Lf("law_duj_error_fmt", pErr));
                return;
            }
            for (int tab = 0; tab < 3; tab++)
            {
                bool any = false;
                for (int i = 0; i < rows.Count; i++) { if (rows[i].Tab == tab) { any = true; break; } }
                if (!any) continue;
                Section(col, UIHelpers.L("law_duj_tab_" + tab));
                for (int i = 0; i < rows.Count; i++)
                {
                    DujApi.PolicyRow row = rows[i];
                    if (row.Tab != tab) continue;
                    int tier = row.Current;
                    if (tier < 0) tier = 0;
                    if (tier > row.Count - 1) tier = row.Count - 1;
                    string nm = (row.Options != null && tier >= 0 && tier < row.Options.Length)
                        ? UIHelpers.L(row.Options[tier]) : UIHelpers.L("law_duj_none");
                    Line(col, nm,
                        row.Active ? UIHelpers.Lf("law_duj_tier_fmt", tier + 1, row.Count) : UIHelpers.L("law_duj_inactive"),
                        row.Active ? (Color?)new Color32(24, 92, 108, 255) : (Color?)null);
                }
            }
        }

        /// <summary>诏令（短期）：救济 / 庆典。与律条共用右栏滚动；三种法律来源下都保留（这是我们自己的机制）。</summary>
        private void LawDecreeSection(RectTransform col, int pYear)
        {
            Section(col, UIHelpers.L("law_decree_header"));
            bool reliefOk = NationEngine.ReliefReadyYear <= pYear;
            bool festOk = NationEngine.FestivalReadyYear <= pYear;
            Line(col, UIHelpers.L("law_decree_relief"),
                reliefOk ? UIHelpers.L("law_decree_ready") : UIHelpers.Lf("law_decree_wait_fmt", NationEngine.ReliefReadyYear),
                reliefOk ? (Color?)new Color32(24, 92, 108, 255) : (Color?)null);
            if (reliefOk) Action(col, UIHelpers.L("law_btn_relief"), () => { try { NationEngine.TryEmergencyRelief(pYear); } catch (Exception) { } });
            Line(col, UIHelpers.L("law_decree_festival"),
                festOk ? UIHelpers.L("law_decree_ready") : UIHelpers.Lf("law_decree_wait_fmt", NationEngine.FestivalReadyYear),
                festOk ? (Color?)new Color32(24, 92, 108, 255) : (Color?)null);
            if (festOk) Action(col, UIHelpers.L("law_btn_festival"), () => { try { NationEngine.TryFestival(pYear); } catch (Exception) { } });
        }

        // ===== 军队页 =====
        // 左页：军团一览（点一行选中）+ 花钱列装；右页：军令（原版接口）+ 行军指挥。
        // 三条纪律：①钱只走 EquipProcurement（Withdraw + RecordSink 已在那边收口）；
        //          ②行军只调 MarchOrders（选点/叠加层/滞回/取消都在那边）；③本页只显示 + 一次调用。
        private void PageArmy(Kingdom k)
        {
            // 进页先叫醒动员心跳：行军令的滞回重发与抵达清除都由它驱动（读档后第一次进这页也要补跑）
            try { ArmyMobilization.EnsureTicker(); } catch (Exception) { }

            var armies = OwnArmies(k);
            if (_armySelectedId != 0L && SelectedArmy(armies) == null) _armySelectedId = 0L;
            var selected = SelectedArmy(armies);

            // ===== 左页上半：军团一览（点一行 = 选中，右页「行军指挥」对它生效）=====
            // 【2026-12-08 修复 · 军队页整体滚动】原来只有军团列表自己滚，「合计 + 列装区」直挂左栏 ——
            // 军团满编时列装区被推出面板。现在**整栏一个滚动**（军团列表不再嵌套第二层滚动）。
            var leftCol = MakeScrollList(_left, "ArmyLeftScroll");
            if (leftCol == null) leftCol = _left;   // 视口建不出来就退回直挂，避免整页空掉

            // 【2026-12-10 · 帝盒军团】帝盒把征召兵合编成「军」：兵力只是数字、地图上最多一名统领实体，
            //   完全不进 world.armies。所以原版军团列表在它接管后必然只剩残留（实机就剩 1 支）。
            //   先读帝盒 CorpsSystem（本国是帝国核心时按整个帝国合计，与帝盒军事页同源）：读得到就登它的军团，
            //   读不到才登原版 —— 原版那套选中 / 行军指挥逻辑一个字没动（帝盒军团暂时不接行军指挥）。
            var ecCorps = new List<EcDisplay.EcCorps>();
            int ecCorpsCount = 0;
            float ecCorpsStrength = 0f, ecCorpsFull = 0f;
            bool ecCorpsOk = k != null && EcDisplay.TryCorps(k, ecCorps, out ecCorpsCount, out ecCorpsStrength, out ecCorpsFull);

            if (ecCorpsOk)
            {
                Section(leftCol, UIHelpers.L("ec_corps_header"));
                if (ecCorps.Count == 0) Note(leftCol, UIHelpers.L("kp_mil_armies_none"));
                for (int i = 0; i < ecCorps.Count; i++)
                {
                    var corps = ecCorps[i];
                    string cname = string.IsNullOrEmpty(corps.Owner) ? corps.Name : corps.Owner + " · " + corps.Name;
                    if (string.IsNullOrEmpty(cname)) cname = UIHelpers.L("ec_corps_row");
                    string task = string.IsNullOrEmpty(corps.Task) ? string.Empty : "　" + corps.Task;
                    Line(leftCol, cname, corps.Strength + task);
                }
                Line(leftCol, UIHelpers.L("ec_corps_total"),
                    ecCorpsCount + " 支 · " + EcDisplay.ShortStrengthText(ecCorpsStrength)
                    + "/" + EcDisplay.ShortStrengthText(ecCorpsFull));
            }
            else
            {
                Section(leftCol, "军团");
                if (armies.Count == 0) Note(leftCol, UIHelpers.L("kp_mil_armies_none"));
                for (int i = 0; i < armies.Count; i++)
                {
                    var army = armies[i];
                    if (army == null) continue;
                    long armyId = ArmyId(army);
                    bool sel = armyId != 0L && armyId == _armySelectedId;
                    int cnt = 0;
                    try { cnt = army.units != null ? army.units.Count : 0; } catch (Exception) { }
                    string captain = string.Empty;
                    try { var c = army.getCaptain(); if (c != null) captain = c.getName(); } catch (Exception) { }
                    string label = (sel ? "▶ " : string.Empty)
                        + UIHelpers.Lf("army_label_fmt", ArmyName(army), cnt)
                        + (string.IsNullOrEmpty(captain) ? string.Empty : " · " + captain);
                    long pick = armyId;
                    // 行挂在滚动内容里，随视口一起销毁（与外交页同一回收口径），故不进 _rows
                    MakeButton(leftCol, label, sel ? RowSel : UnityEngine.Color.white, true,
                        () => { _armySelectedId = pick; }, true);
                }
                int totalUnits = 0;
                for (int i = 0; i < armies.Count; i++)
                {
                    try { if (armies[i] != null && armies[i].units != null) totalUnits += armies[i].units.Count; }
                    catch (Exception) { }
                }
                Line(leftCol, "合计", armies.Count + " 支 · " + totalUnits + " 人");
            }

            // ===== 左页下半：花钱列装（本批装备 / 每件单价 / 待列装人数 / 本次应支 + 按钮）=====
            // 【2026-12-10 · AW3 基数】军饷行：春秋在场时改读它的合成动员兵额（钱仍走我方账本，一行结算都没动）。
            ArmyWageSection(leftCol, k);

            ArmyProcureSection(leftCol, k);

            // ===== 右页：军令 + 行军指挥（原版接口，业务不动）=====
            // 【2026-12-07 · 长列表】整栏包一层滚动：军令条目会随「上次结果 / 行军状态」增减，
            // 与左页军团列表同一套口径，内容再长也只在自己栏里滚，不会压到地图和原版 UI 上。
            var armyCol = MakeScrollList(_right, "ArmyRightScroll");
            if (armyCol == null) armyCol = _right;   // 视口建不出来就退回直挂

            Section(armyCol, "军令");
            Line(armyCol, "上次结果", _armyResult ?? "—");
            // 【2026-12-10 · 扮演范围】帝国模式：下面每个军令对成员王国**逐国执行**，先把作用国数写在前面。
            if (EcScope.ActiveFor(k)) Note(armyCol, UIHelpers.Lf("scope_act_fmt", EcScope.RealmCount(k)));

            Action(armyCol, "全国征兵（每城补到上限）", () =>
            {
                var realms = EcScope.Realms(k);
                int raised = 0, cityCount = 0, ok = 0, fail = 0;
                for (int i = 0; i < realms.Count; i++)
                {
                    try
                    {
                        int cc;
                        raised += EconomyMod.Core.Military.ArmyCommands.ConscriptAll(realms[i], out cc);
                        cityCount += cc;
                        ok++;
                    }
                    catch (Exception) { fail++; }
                }
                _armyResult = "全国征兵：+" + raised + " 人（" + cityCount + " 城）" + ScopeTail(realms.Count, ok, fail);
            });
            Action(armyCol, "首都征兵", () =>
            {
                var realms = EcScope.Realms(k);
                int raised = 0, ok = 0, fail = 0;
                for (int i = 0; i < realms.Count; i++)
                {
                    try { raised += EconomyMod.Core.Military.ArmyCommands.ConscriptCity(realms[i].capital); ok++; }
                    catch (Exception) { fail++; }
                }
                _armyResult = "首都征兵：+" + raised + " 人" + ScopeTail(realms.Count, ok, fail);
            });
            Action(armyCol, "王国动员（征兵 + 建军）", () =>
            {
                var realms = EcScope.Realms(k);
                int raised = 0, newArmies = 0, ok = 0, fail = 0;
                for (int i = 0; i < realms.Count; i++)
                {
                    try
                    {
                        int na;
                        raised += EconomyMod.Core.Military.ArmyCommands.Mobilize(realms[i], out na);
                        newArmies += na;
                        ok++;
                    }
                    catch (Exception) { fail++; }
                }
                _armyResult = "王国动员：+" + raised + " 人 · 新编 " + newArmies + " 军团" + ScopeTail(realms.Count, ok, fail);
            });
            Action(armyCol, UIHelpers.L("paper_mil_issue_free"), () =>
            {
                var realms = EcScope.Realms(k);
                int given = 0, ok = 0, fail = 0;
                for (int i = 0; i < realms.Count; i++)
                {
                    try { given += EconomyMod.Core.Military.ArmyCommands.IssueWeapons(realms[i]); ok++; }
                    catch (Exception) { fail++; }
                }
                _armyResult = "分发武器：补发 " + given + " 件" + ScopeTail(realms.Count, ok, fail);
            });

            Note(armyCol, UIHelpers.L("paper_mil_issue_hint"));

            // ===== 右页下半：行军指挥（选点 / 目标叠加层 / 滞回 / 取消全部在 MarchOrders）=====
            ArmyMarchSection(armyCol, selected);

            // 记下本页签名：Update 里发现签名变化才重画（地图选点完成后目标格要立刻出现）
            _armySig = ArmySignature();
        }

        /// <summary>【2026-11-30 用户要求】外交改成"先选国家 → 再操作"。</summary>
        // 【2026-11-30】外交重大扩展：宣战 / 停战 / 结盟 / 赠礼 / 视角，全部走原版接口，
        // 且宣战与停战必须二次确认（用户要求，避免误点开战）。
        private void PageDiplomacy(Kingdom k)
        {
            // ===== 左页：搜索框 + 全量国家列表（筛选只重建列表 Content，输入框保留 ⇒ 不丢输入焦点）=====
            Section(_left, "选择国家");
            BuildDipSearch(_left);
            _dipListContent = BuildDipListView(_left);
            RebuildDipList();

            // ===== 右页：动作区（宣战 / 停战 / 结盟 / 赠礼 / 视角，业务与二次确认逻辑不动）=====
            Section(_right, "操作");
            // 【2026-12-13 通路审查】贡赋不在本页：它由 TreasuryEngine 的年度上行流自动结算，
            //   且外交大修在场时整段跳过（SuppressOurF5）。这里给一行说明，免得玩家以为功能没了。
            Note(_right, UIHelpers.L("dip_tribute_note"));
            var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
            if (list == null) { Note(_right, "没有其他国家"); return; }
            Kingdom target = null;
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o != null && o.id == _diploTargetId && !o.isRekt()) { target = o; break; }
            }
            if (target == null) { Note(_right, "尚未选择国家（点左页任意一行）"); return; }

            int tc = 0; try { tc = target.cities != null ? target.cities.Count : 0; } catch (Exception) { }
            bool enemy = false; try { enemy = k.isEnemy(target); } catch (Exception) { }
            bool alliance = false;
            try { alliance = k.hasAlliance() && target.hasAlliance() && k.getAlliance() == target.getAlliance(); } catch (Exception) { }
            // 【2026-11-30】把关系分与两道门槛摆出来，玩家才知道"给钱能加关系、关系够才能结盟/通商"
            int relScore = 0, allianceNeed = 0, pactNeed = 0;
            try { EconomyMod.Core.NationDiplomacy.RelationOf(target, out relScore, out allianceNeed, out pactNeed); } catch (Exception) { }
            Line(_right, "目标", target.name);
            Line(_right, "城市", tc + " 座");
            Line(_right, "关系", relScore.ToString(),
                relScore >= allianceNeed ? new Color32(40, 108, 72, 255) : (relScore >= pactNeed ? new Color32(150, 110, 30, 255) : new Color32(168, 40, 36, 255)));
            Note(_right, "结盟需 " + allianceNeed + " · 通商需 " + pactNeed + "（赠礼每次 +25）");
            Line(_right, "关系", enemy ? "交战中" : (alliance ? "同盟" : "和平"),
                enemy ? new Color32(168, 40, 36, 255) : (alliance ? new Color32(40, 108, 72, 255) : (Color?)null));

            var tg = target;

            // 二次确认条
            if (_diploPending != 0)
            {
                string ask = _diploPending == 1 ? ("确认向 " + tg.name + " 宣战？")
                    : (_diploPending == 2 ? ("确认与 " + tg.name + " 停战？")
                    : ("确认与 " + tg.name + " 结盟？"));
                Note(_right, ask);
                int act = _diploPending;
                Action(_right, "确认", () => { DoDiplo(k, tg, act); _diploPending = 0; });
                Action(_right, "取消", () => { _diploPending = 0; });
                return;
            }

            Action(_right, "赠礼 200 金", () =>
            {
                try
                {
                    EconomyMod.Core.Treasury.LedgerTransfer.Transfer(
                        EconomyMod.Core.Treasury.LedgerKind.Player, null,
                        EconomyMod.Core.Treasury.LedgerKind.Kingdom, tg, 200L,
                        EconomyMod.Core.Treasury.FlowKind.Trade, "diplo_gift");
                }
                catch (Exception) { }
            });

            // 【信任度线 · 门控】信任 <40 国王不许开战；40~59 已由本页既有的"二次确认"覆盖（设计稿 §4 口径）
            bool warAllowed = true;
            string warWhy = null;
            try
            {
                warAllowed = TrustEngine.CanDeclareWar;
                if (!warAllowed) warWhy = "信任不足（" + TrustEngine.Score + "/40），国王不准宣战";
            }
            catch (Exception) { warAllowed = true; }
            if (!enemy)
            {
                _rows.Add(TrustWidgets.ActionRow(_right, _gameFont, "宣战（需确认）", warAllowed, warWhy,
                    () => { _diploPending = 1; Rebuild(); }));
            }
            if (enemy) Action(_right, "停战（需确认）", () => { _diploPending = 2; });
            if (!enemy && !alliance) Action(_right, "结盟（需确认）", () => { _diploPending = 3; });

            Action(_right, "镜头移到该国首都", () =>
            {
                try
                {
                    var cap = tg.capital;
                    if (cap != null && MapBox.instance != null && MapBox.instance.camera != null)
                    {
                        var mv = MapBox.instance.camera.GetComponent<MoveCamera>();
                        var t = cap.getTile();
                        if (mv != null && t != null) mv.focusOn(t.posV3);
                    }
                }
                catch (Exception) { }
            });
        }

        /// <summary>执行外交动作：1=宣战 2=停战 3=结盟（全部走原版管理器）。</summary>
        private static void DoDiplo(Kingdom k, Kingdom t, int act)
        {
            try
            {
                if (act == 1)
                {
                    var types = AssetManager.war_types_library;
                    WarTypeAsset type = null;
                    try { if (types != null && types.list != null && types.list.Count > 0) type = types.list[0]; } catch (Exception) { }
                    if (type != null)
                    {
                        var war = World.world.wars.newWar(k, t, type);
                        // 【2026-11-30 修"同盟不参战"】recalculate() 只做 mergeWars（同盟之间的战事合并），
                        // **不会**把同盟成员拉进我们这场新战争。原版真正把成员拉进去的是
                        // War.joinAttackers(kingdom) / joinDefenders(kingdom)（Alliance.join 内部就是这么调的）。
                        // 所以这里显式让双方盟友入战：我方盟友当攻击方，敌方盟友当防守方。
                        try
                        {
                            if (war != null && k.hasAlliance() && k.getAlliance() != null)
                            {
                                k.getAlliance().recalculate();
                                var members = k.getAlliance().kingdoms_list;
                                if (members != null)
                                    for (int i = 0; i < members.Count; i++)
                                    {
                                        var m = members[i];
                                        if (m == null || m == k || m.isRekt()) continue;
                                        war.joinAttackers(m);
                                    }
                            }
                        }
                        catch (Exception) { }
                        try
                        {
                            if (war != null && t.hasAlliance() && t.getAlliance() != null)
                            {
                                t.getAlliance().recalculate();
                                var members = t.getAlliance().kingdoms_list;
                                if (members != null)
                                    for (int i = 0; i < members.Count; i++)
                                    {
                                        var m = members[i];
                                        if (m == null || m == t || m.isRekt()) continue;
                                        war.joinDefenders(m);
                                    }
                            }
                        }
                        catch (Exception) { }
                    }
                }
                else if (act == 2)
                {
                    var war = World.world.wars.getWar(t, k, false);
                    if (war != null) World.world.wars.endWar(war, WarWinner.Nobody);
                }
                else if (act == 3)
                {
                    World.world.alliances.forceAlliance(k, t);
                }
            }
            catch (Exception) { }
        }

        // ===== 外交页：搜索框 + 列表 + 关系 =====

        /// <summary>搜索框：按国名子串过滤（大小写不敏感，输入即筛）。</summary>
        private void BuildDipSearch(RectTransform col)
        {
            try
            {
                var go = new GameObject("DipSearch", typeof(RectTransform), typeof(Image), typeof(InputField));
                go.transform.SetParent(col, false);
                var le = go.AddComponent<LayoutElement>();
                le.preferredHeight = DipSearchH;
                le.minHeight = DipSearchH;
                le.flexibleHeight = 0f;

                var img = go.GetComponent<Image>();
                img.sprite = null;
                img.type = Image.Type.Simple;
                img.color = new Color32(246, 241, 226, 255);
                img.raycastTarget = true;

                var txt = DipInputText(go.transform, Ink, 13f);
                var ph = DipInputText(go.transform, Muted, 13f);
                ph.text = UIHelpers.L("cabinet_dip_search_hint");

                var input = go.GetComponent<InputField>();
                input.targetGraphic = img;
                input.textComponent = txt;
                input.placeholder = ph;
                input.lineType = InputField.LineType.SingleLine;
                input.characterLimit = 24;
                // 先写值再挂监听：程序性赋值不能触发一次过滤（否则每次进页都重建一遍列表）
                input.text = _dipSearch ?? string.Empty;
                input.onValueChanged.AddListener(s =>
                {
                    try
                    {
                        _dipSearch = s ?? string.Empty;
                        RebuildDipList();
                    }
                    catch (Exception) { }
                });
                _rows.Add(go);
            }
            catch (Exception) { }
        }

        /// <summary>输入框内部文本（content 与 placeholder 共用）。</summary>
        private Text DipInputText(Transform parent, Color color, float size)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<UnityEngine.UI.Text>();
            t.supportRichText = false;
            t.color = color;
            t.fontSize = Mathf.RoundToInt(size);
            t.alignment = TextAnchor.MiddleLeft;
            t.raycastTarget = false;
            if (_gameFont != null) t.font = _gameFont;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8f, 1f);
            rt.offsetMax = new Vector2(-8f, -1f);
            return t;
        }

        /// <summary>【2026-12-07 · 长列表】外交页列表视口：直接复用通用滚动容器（固定 DipListH 高）。</summary>
        private RectTransform BuildDipListView(RectTransform col)
        {
            return MakeScrollList(col, "DipList", DipListH);
        }

        /// <summary>
        /// 【2026-12-07 · 长列表】可复用的滚动列表：
        ///   外层「视口」= RectTransform + Image（α=1/255 命中图，肉眼不可见但滚轮/拖拽打得中）+ ScrollRect + RectMask2D；
        ///   内层「Content」= RectTransform + VerticalLayoutGroup（childControlHeight=true、childForceExpandHeight=false）
        ///                + ContentSizeFitter（vertical=PreferredSize）⇒ 内容多高就是多高，超出的由遮罩裁掉、由滚动露出来。
        /// 返回 Content：调用方把行挂进 Content（行不再进 _rows，随视口一起销毁）；视口自己进 _rows，页重建时统一回收，不泄漏。
        /// height &gt; 0 = 固定像素高（外交页 336、军团列表按行数算）；height &lt;= 0 = 吃父容器剩余高度
        /// （flexibleHeight=1 ⇒ 布局组把剩余空间全给它，适合「整栏包滚动」）。
        /// </summary>
        private RectTransform MakeScrollList(RectTransform parent, string name, float height = -1f)
        {
            if (parent == null) return null;
            try
            {
                var viewGo = new GameObject(string.IsNullOrEmpty(name) ? "ScrollList" : name,
                    typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
                viewGo.transform.SetParent(parent, false);

                var le = viewGo.AddComponent<LayoutElement>();
                if (height > 0f)
                {
                    le.preferredHeight = Fs(height);
                    le.minHeight = Fs(height);
                    le.flexibleHeight = 0f;
                }
                else
                {
                    // 吃剩余高度：先给一个「至少能滚一行半」的下限，flexibleHeight=1 让布局组把剩下的都分给它
                    le.preferredHeight = Fs(ScrollMinH);
                    le.minHeight = Fs(ScrollMinH);
                    le.flexibleHeight = 1f;
                }

                var viewRt = viewGo.GetComponent<RectTransform>();
                // 这张图只当「滚轮/拖拽命中区」：α=1/255（肉眼不可见，但 raycastTarget 有效；α=0 会连遮罩一起废掉）
                var vimg = viewGo.GetComponent<Image>();
                vimg.sprite = null;
                vimg.type = Image.Type.Simple;
                vimg.color = new Color(0f, 0f, 0f, 1f / 255f);
                vimg.raycastTarget = true;

                var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                var contentRt = contentGo.GetComponent<RectTransform>();
                contentRt.SetParent(viewRt, false);
                contentRt.anchorMin = new Vector2(0f, 1f);
                contentRt.anchorMax = new Vector2(1f, 1f);
                contentRt.pivot = new Vector2(0.5f, 1f);
                contentRt.sizeDelta = Vector2.zero;
                contentRt.anchoredPosition = Vector2.zero;

                var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
                int pad = Mathf.RoundToInt(Fs(2f));
                vlg.padding = new RectOffset(pad, pad, pad, pad);
                vlg.spacing = Fs(ScrollRowGap);
                vlg.childAlignment = TextAnchor.UpperLeft;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                var csf = contentGo.GetComponent<ContentSizeFitter>();
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

                var sr = viewGo.GetComponent<ScrollRect>();
                sr.content = contentRt;
                sr.viewport = viewRt;
                sr.horizontal = false;
                sr.vertical = true;
                sr.movementType = ScrollRect.MovementType.Clamped;
                sr.scrollSensitivity = 24f;

                _rows.Add(viewGo);
                return contentRt;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 滚动列表创建失败：" + e.Message);
                return null;
            }
        }

        /// <summary>重建列表内容（搜索词/选中变化时调用）。不碰输入框 ⇒ 输入焦点不丢。</summary>
        private void RebuildDipList()
        {
            if (_dipListContent == null) return;
            for (int i = _dipListContent.childCount - 1; i >= 0; i--)
            {
                var ch = _dipListContent.GetChild(i);
                if (ch == null) continue;
                Destroy(ch.gameObject);
            }

            Kingdom mine = null;
            try { mine = CabinetRailWindow.CurrentKingdom(); } catch (Exception) { }

            var found = new List<Kingdom>();
            try
            {
                var all = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (all == null)
                {
                    DipInfoRow(UIHelpers.L("cabinet_dip_empty"));
                    return;
                }
                // 全量遍历（不再只取前 10 行）：排除当前国、已灭亡国、无城国
                string q = (_dipSearch ?? string.Empty).Trim();
                for (int i = 0; i < all.Count; i++)
                {
                    var o = all[i];
                    if (o == null || o.data == null) continue;
                    if (mine != null && o == mine) continue;
                    if (DipIsGone(o)) continue;
                    string nm = DipName(o);
                    if (q.Length > 0 && nm.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    found.Add(o);
                }
            }
            catch (Exception)
            {
                DipInfoRow(UIHelpers.L("cabinet_dip_empty"));
                return;
            }

            found.Sort((a, b) => string.Compare(DipName(a), DipName(b), StringComparison.CurrentCultureIgnoreCase));
            if (found.Count == 0) { DipInfoRow(UIHelpers.L("cabinet_dip_empty")); return; }
            DipInfoRow(UIHelpers.Lf("cabinet_dip_list_count", found.Count));
            for (int i = 0; i < found.Count; i++) DipRow(found[i]);
        }

        /// <summary>列表一行：国名 · 城市 N · 关系（整行可点 = 选中目标）。</summary>
        private void DipRow(Kingdom o)
        {
            long id = 0L;
            // 与选中判定（o.id == _diploTargetId）用同一个来源，避免两条 id 不一致时高亮错位
            try { id = o.id; } catch (Exception) { try { id = o.data.id; } catch (Exception) { return; } }
            string rel;
            Color relColor;
            DipRelation(o, out rel, out relColor);
            int cities = -1;
            try { cities = o.countCities(); } catch (Exception) { }
            string citiesTxt = cities >= 0 ? cities.ToString() : "—";
            bool sel = id == _diploTargetId;
            string label = (sel ? "▶ " : string.Empty) + UIHelpers.Lf("cabinet_dip_row", DipName(o), citiesTxt, rel);
            long pick = id;
            // 行挂在列表容器里，由 RebuildDipList 统一回收，故不进 _rows
            MakeButton(_dipListContent, label, sel ? RowSel : UnityEngine.Color.white, true,
                () => { _diploTargetId = pick; _diploPending = 0; }, true);
        }

        /// <summary>列表里的纯文本行（计数/空态提示）。</summary>
        private void DipInfoRow(string text)
        {
            if (_dipListContent == null) return;
            var go = new GameObject("info", typeof(RectTransform));
            go.transform.SetParent(_dipListContent, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 18f;
            le.minHeight = 18f;
            le.flexibleHeight = 0f;
            var t = UIHelpers.CreateText(text, go.transform, 11f, Muted, _gameFont, 18f);
            Stretch(t);
            var tt = t.GetComponent<UnityEngine.UI.Text>();
            if (tt != null) tt.alignment = TextAnchor.MiddleLeft;
        }

        /// <summary>关系：读得到给「敌对/中立/同盟」，读不到显示「—」（绝不猜）。</summary>
        private static void DipRelation(Kingdom o, out string text, out Color color)
        {
            text = UIHelpers.L("cabinet_dip_relation_unknown");
            color = Muted;
            try
            {
                var mine = CabinetRailWindow.CurrentKingdom();
                if (mine == null || o == null || o.data == null) return;
                bool enemy = false;
                try { enemy = mine.isEnemy(o); } catch (Exception) { }
                if (enemy)
                {
                    text = UIHelpers.L("cabinet_dip_relation_war");
                    color = Red;
                    return;
                }
                bool ally;
                try { ally = mine.hasAlliance() && o.hasAlliance() && mine.getAlliance() == o.getAlliance(); }
                catch (Exception) { return; }   // 联盟读不到 ⇒ 保持「—」
                if (ally)
                {
                    text = UIHelpers.L("cabinet_dip_relation_ally");
                    color = new Color32(40, 108, 72, 255);
                    return;
                }
                text = UIHelpers.L("cabinet_dip_relation_neutral");
                color = Muted;
            }
            catch (Exception) { }
        }

        private static string DipName(Kingdom o)
        {
            try
            {
                string n = GameHelpers.SafeKingdomName(o);
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch (Exception) { }
            try { if (o != null && o.data != null && !string.IsNullOrEmpty(o.data.name)) return o.data.name; }
            catch (Exception) { }
            return "?";
        }

        /// <summary>已灭亡（isRekt / 无城）的国家不列出；读不到也当不可交互。</summary>
        private static bool DipIsGone(Kingdom o)
        {
            try
            {
                if (o.isRekt()) return true;
                if (!o.hasCities()) return true;
            }
            catch (Exception) { return true; }
            return false;
        }

        // ===== 军队页：军团 / 列装 / 行军（业务全在 Core/Military，这里只显示 + 一次调用）=====

        /// <summary>整行按钮 + 不可用原因（原因只在禁用时另起一行红字，不挤行内文本）。</summary>
        private void ButtonRow(RectTransform col, string label, bool enabled, string why, Action onClick)
        {
            _rows.Add(MakeButton(col, label, UnityEngine.Color.white, enabled, onClick, true).gameObject);
            if (!enabled && !string.IsNullOrEmpty(why)) Warn(col, why);
        }

        private static long ArmyId(Army a)
        {
            try { return a != null && a.data != null ? a.data.id : 0L; }
            catch (Exception) { return 0L; }
        }

        /// <summary>军团真名（原版军团名；取不到才用「无名军」，绝不显示序号）。</summary>
        private static string ArmyName(Army a)
        {
            try
            {
                string n = ArmyRegistry.LabelOf(a);
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch (Exception) { }
            try { if (a != null && !string.IsNullOrEmpty(a.name)) return a.name; } catch (Exception) { }
            try { if (a != null && a.data != null && !string.IsNullOrEmpty(a.data.name)) return a.data.name; }
            catch (Exception) { }
            return UIHelpers.L("army_unnamed");
        }

        /// <summary>本国存活军团（只列自己的，不把全世界的军团都列进来）。</summary>
        private static List<Army> OwnArmies(Kingdom k)
        {
            var res = new List<Army>();
            try
            {
                if (k == null || World.world == null || World.world.armies == null) return res;
                var list = World.world.armies.list;
                if (list == null) return res;
                for (int i = 0; i < list.Count; i++)
                {
                    var a = list[i];
                    if (a == null) continue;
                    try { if (a.isRekt()) continue; } catch (Exception) { continue; }
                    bool mine = false;
                    try { mine = a.getKingdom() == k; }
                    catch (Exception)
                    {
                        try { var cap = a.getCaptain(); mine = cap != null && cap.kingdom == k; }
                        catch (Exception) { mine = false; }
                    }
                    if (mine) res.Add(a);
                }
            }
            catch (Exception) { }
            return res;
        }

        private static Army SelectedArmy(List<Army> armies)
        {
            if (_armySelectedId == 0L || armies == null) return null;
            for (int i = 0; i < armies.Count; i++)
            {
                var a = armies[i];
                if (a != null && ArmyId(a) == _armySelectedId) return a;
            }
            return null;
        }

        private static Army FindArmy(long id)
        {
            try
            {
                if (id == 0L || World.world == null || World.world.armies == null) return null;
                var a = World.world.armies.get(id);
                if (a == null || a.isRekt()) return null;
                return a;
            }
            catch (Exception) { return null; }
        }

        /// <summary>行军相关的「行签名」：选中的军团 + 是否选点中 + 目标格；变了才重画。</summary>
        private static string ArmySignature()
        {
            long id = _armySelectedId;
            if (id == 0L) return "0";
            var a = FindArmy(id);
            if (a == null) return id.ToString() + "|gone";
            int tx = 0, ty = 0;
            bool has = false;
            try { has = MarchOrders.TryGetTarget(a, out tx, out ty); } catch (Exception) { }
            bool picking = false;
            try { picking = MarchOrders.IsPicking; } catch (Exception) { }
            return id.ToString() + "|" + (picking ? "1" : "0") + "|" + (has ? tx + "," + ty : "-");
        }

        /// <summary>
        /// 花钱列装：只显示「本批装备 / 每件单价 / 待列装人数 / 本次应支」并调一次 EquipProcurement。
        /// 钱不经这里：KingdomTreasury.Withdraw + LedgerTransfer.RecordSink + 失败全额退回都在那边收口。
        /// </summary>
        private void ArmyProcureSection(RectTransform col, Kingdom k)
        {
            Section(col, UIHelpers.L("kp_mil_proc_title"));

            string block = string.Empty;
            int count = 0, unitCost = 0;
            long total = 0L;
            string weapon = string.Empty;
            try { block = EquipProcurement.BlockReason() ?? string.Empty; }
            catch (Exception) { block = "failed"; }
            try { EquipProcurement.Estimate(k, out count, out unitCost, out total, out weapon); }
            catch (Exception) { }

            // 【2026-12-10 · 扮演范围】帝国模式：待列装人数 / 本次应支按成员王国求和（每国各自扣款），
            // 单价取第一个可读的值（各王国共用同一把武器），不把单价相加。
            if (EcScope.ActiveFor(k))
            {
                count = 0; total = 0L;
                var realms = EcScope.Realms(k);
                for (int i = 0; i < realms.Count; i++)
                {
                    try
                    {
                        int c2, u2; long t2; string w2 = string.Empty;
                        EquipProcurement.Estimate(realms[i], out c2, out u2, out t2, out w2);
                        count += c2; total += t2;
                        if (unitCost <= 0 && u2 > 0) unitCost = u2;
                        if (string.IsNullOrEmpty(weapon) && !string.IsNullOrEmpty(w2)) weapon = w2;
                    }
                    catch (Exception) { }
                }
            }

            string gold = UIHelpers.L("kp_mil_gold");
            string people = UIHelpers.L("kp_mil_people");
            Line(col, UIHelpers.L("kp_mil_proc_weapon"), string.IsNullOrEmpty(weapon) ? "—" : weapon);
            Line(col, UIHelpers.L("kp_mil_proc_price"), unitCost > 0 ? unitCost + " " + gold : "—");
            Line(col, UIHelpers.L("kp_mil_proc_count"), count + " " + people);
            Line(col, UIHelpers.L("kp_mil_proc_total"), total > 0L ? total.ToString("0") + " " + gold : "—",
                total > 0L ? Gold : (Color?)null);

            bool ready = block.Length == 0 && count > 0 && total > 0L;
            string why = block.Length > 0 ? ProcBlockText(block) : (count > 0 ? null : UIHelpers.L("kp_mil_nothing"));
            // 帝国模式：按钮上方先写清「这一下会作用到几个王国」。
            if (EcScope.ActiveFor(k)) Note(col, UIHelpers.Lf("scope_act_fmt", EcScope.RealmCount(k)));
            ButtonRow(col, UIHelpers.L("kp_mil_proc_btn"), ready, why, () => ProcureEquip(k));
        }

        /// <summary>EquipProcurement.BlockReason 的码 → 玩家文案（码只有三种，别在这里加新码）。</summary>
        private static string ProcBlockText(string code)
        {
            try
            {
                if (code == "yield") return UIHelpers.L("kp_mil_yield");
                if (code == "notreasury") return UIHelpers.L("kp_mil_no_treasury");
            }
            catch (Exception) { }
            return UIHelpers.L("paper_mil_proc_failed");
        }

        /// <summary>点一次列装：调 EquipProcurement.Procure（扣款/记账/退回都在那边），结果写进「上次结果」。</summary>
        private static void ProcureEquip(Kingdom k)
        {
            // 【2026-12-10 · 扮演范围】帝国模式下逐国列装：每国各自扣自己的国库、各自记账（Ledger 口径不变），
            // 一国失败不影响其它国；单国时循环只有一个元素，结果文案与改造前逐字相同。
            var realms = EcScope.Realms(k);
            try
            {
                int done = 0, price = 0;
                long spent = 0L;
                string weapon = string.Empty;
                int ok = 0, fail = 0;
                var last = EquipProcurement.Result.NoUnits;
                for (int i = 0; i < realms.Count; i++)
                {
                    try
                    {
                        int d = 0, p = 0;
                        long s = 0L;
                        string w = string.Empty;
                        var r = EquipProcurement.Procure(realms[i], out d, out s, out p, out w);
                        if (r != EquipProcurement.Result.Ok) { last = r; fail++; continue; }
                        done += d; spent += s; price = p; weapon = w; ok++;
                    }
                    catch (Exception) { fail++; }
                }

                if (ok == 0)
                {
                    if (last == EquipProcurement.Result.Poor) _armyResult = UIHelpers.L("toast_mil_poor");
                    else if (last == EquipProcurement.Result.NoUnits) _armyResult = UIHelpers.L("kp_mil_nothing");
                    else if (last == EquipProcurement.Result.Yielded) _armyResult = UIHelpers.L("kp_mil_yield");
                    else if (last == EquipProcurement.Result.NoTreasury) _armyResult = UIHelpers.L("kp_mil_no_treasury");
                    else if (last == EquipProcurement.Result.NoAmmo) _armyResult = UIHelpers.L("kp_mil_no_ammo");
                    else _armyResult = UIHelpers.L("paper_mil_proc_failed");
                    return;
                }

                _armyResult = UIHelpers.Lf("paper_mil_proc_done", done, spent.ToString("0")) + ScopeTail(realms.Count, ok, fail);
                try { GameHelpers.NotifyLocalized("toast_mil_equip", GameHelpers.SafeKingdomName(k), done, spent); }
                catch (Exception) { }
            }
            catch (Exception) { _armyResult = UIHelpers.L("paper_mil_proc_failed"); }
        }

        /// <summary>
        /// 行军指挥：选中军团 → 下令行军（地图选点）→ 面板显示目标格 / 取消。
        /// 选点模式、目标叠加层、滞回重发、抵达清除全在 MarchOrders 收口，这里只读它、只调它。
        /// </summary>
        /// <param name="col">挂点：军队页整栏滚动时是滚动内容，否则是 _right（由 PageArmy 决定）。</param>
        private void ArmyMarchSection(RectTransform col, Army selected)
        {
            if (col == null) return;
            Section(col, UIHelpers.L("kp_mil_march_title"));
            if (selected == null)
            {
                Note(col, UIHelpers.L("kp_mil_none_selected"));
                Note(col, UIHelpers.L("kp_mil_march_hint"));
                return;
            }

            Line(col, UIHelpers.L("kp_mil_selected"), ArmyName(selected));

            int tx = 0, ty = 0;
            bool has = false;
            bool picking = false;
            try { has = MarchOrders.TryGetTarget(selected, out tx, out ty); } catch (Exception) { }
            try { picking = MarchOrders.IsPicking; } catch (Exception) { }

            if (picking) Note(col, UIHelpers.L("kp_mil_march_pick"));
            else if (has) Line(col, UIHelpers.L("kp_mil_march_target"), tx + " , " + ty, Gold);
            else Line(col, UIHelpers.L("kp_mil_march_target"), UIHelpers.L("kp_mil_march_none"));

            var army = selected;
            ButtonRow(col, UIHelpers.L("kp_mil_march_btn"), !picking, null, () =>
            {
                try { MarchOrders.BeginPick(army); } catch (Exception) { }
            });
            ButtonRow(col, UIHelpers.L("kp_mil_march_cancel"), has || picking, null, () =>
            {
                try
                {
                    MarchOrders.Cancel(army);
                    MarchOrders.EndPick();
                }
                catch (Exception) { }
            });
            Note(col, UIHelpers.L("kp_mil_march_hint"));
        }


        // ===== 控件 =====

        private RectTransform Img(float x, float y, float w, float h, Color color)
        {
            var go = new GameObject("img", typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(_panelRect, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            // 【缩放统一】设计单位 → 实际像素：位置与尺寸都乘 Fs（1px 的线保底 1px，别被缩没）
            rt.anchoredPosition = new Vector2(Fs(x), -Fs(y));
            rt.sizeDelta = new Vector2(Fs(w), Mathf.Max(1f, Fs(h)));
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private Text Text(float x, float y, float w, float h, float size, Color color, TextAnchor anchor)
        {
            // 【缩放统一】字号 / 行高 / 位置 / 尺寸全部乘 Fs（设计单位只在这里换算一次）
            float fh = Fs(h);
            var go = UIHelpers.CreateText("", _panelRect, Fs(size), color, _gameFont, fh);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(Fs(x), -Fs(y));
            rt.sizeDelta = new Vector2(Fs(w), fh);
            var t = go.GetComponent<UnityEngine.UI.Text>();
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        /// <summary>布局列内的固定尺寸图片（用于国土小地图）。</summary>
        private void ImgRect(RectTransform col, float w, float h, Sprite sprite)
        {
            var go = new GameObject("img", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(col, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = Fs(w);
            le.preferredHeight = Fs(h);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            _rows.Add(go);
        }

        /// <summary>经济折线：1px Image 拼线（不用渐变/贴图），底下画两条基线。</summary>
        private void EconomyChart(RectTransform col, float w, float h, Kingdom k)
        {
            var host = new GameObject("chart", typeof(RectTransform));
            host.transform.SetParent(col, false);
            var le = host.AddComponent<LayoutElement>();
            le.preferredWidth = Fs(w);
            le.preferredHeight = Fs(h);
            var hrt = host.GetComponent<RectTransform>();
            _rows.Add(host);

            // 【2026-12-10 · 三家只读口径】折线的数据源也走同一条来源链（不另判谁在场）：
            //   帝盒 → 它自己的月度流水（TreasurySystem.MonthlyFlows，近 12 个游戏月），这条线一进场就有，
            //          不用等我们每年采样攒够 2 年（那正是「没有折线」的原因）；
            //   外交 → 它的 11 类年度流量 × 去年/今年（**它没有 12 期月度序列**，只有两个桶，见 DujChart 注释）；
            //   其余 → 我方年度采样（EconHistory）。
            LedgerSrc chartSrc = LedgerPri.Resolve(LedgerChan.Income, k);
            var ecFlows = new List<EcDisplay.EcFlow>();
            if (k != null && chartSrc == LedgerSrc.Empirecraft
                && EcDisplay.TryMonthlyFlows(k, ecFlows) && ecFlows.Count >= 2)
            {
                EmpireChart(host.transform, col, w, h, ecFlows);
                return;
            }
            var dujFlows = new List<DujDisplay.DujFlow>();
            if (k != null && chartSrc == LedgerSrc.Diplomacy
                && DujDisplay.TryFlows(k, out dujFlows) && dujFlows.Count >= 2)
            {
                DujChart(host.transform, col, w, h, dujFlows);
                return;
            }

            int n = EconomyMod.Core.Nation.EconHistory.Count;
            if (n < 2) { Note(col, "至少需要 2 年数据（当前 " + n + " 年）"); return; }

            long max = EconomyMod.Core.Nation.EconHistory.MaxValue();
            if (max <= 0L) max = 1L;

            // 基线 + 边框
            Rect(host.transform, 0f, h - 1f, w, 1f, new Color32(196, 184, 152, 255));
            Rect(host.transform, 0f, 0f, w, 1f, new Color32(196, 184, 152, 255));
            Rect(host.transform, 0f, 0f, 1f, h, new Color32(196, 184, 152, 255));

            float stepX = (w - 2f) / (n - 1);
            var incomeCol = new Color32(38, 110, 128, 255);
            var expenseCol = new Color32(176, 112, 36, 255);

            int prevY = -1, prevE = -1;
            for (int i = 0; i < n; i++)
            {
                var pt = EconomyMod.Core.Nation.EconHistory.At(i);
                int yIn = (int)((float)pt.Income / max * (h - 8f)) + 4;
                int yEx = (int)((float)pt.Expense / max * (h - 8f)) + 4;
                float x = 1f + i * stepX;
                if (prevY >= 0) Segment(host.transform, 1f + (i - 1) * stepX, prevY, x, yIn, 2f, incomeCol);
                if (prevE >= 0) Segment(host.transform, 1f + (i - 1) * stepX, prevE, x, yEx, 2f, expenseCol);
                prevY = yIn;
                prevE = yEx;
            }

            Note(col, "■ 收入　■ 支出　（近 " + n + " 年，峰值 " + max.ToString("0") + "）");
        }

        /// <summary>
        /// 帝盒口径的财政折线：直接画 TreasurySystem.MonthlyFlows 的收入/支出（近 12 个月）。
        /// 与帝盒自己财政页同源，所以屏幕上两个数不会再是两套算法。
        /// </summary>
        private void EmpireChart(Transform host, RectTransform col, float w, float h, List<EcDisplay.EcFlow> pFlows)
        {
            long max = 1L;
            for (int i = 0; i < pFlows.Count; i++)
            {
                if (pFlows[i].In > max) max = pFlows[i].In;
                if (pFlows[i].Out > max) max = pFlows[i].Out;
            }

            // 基线 + 边框（与原口径同一套画法，只是数据源换成帝盒）
            Rect(host, 0f, h - 1f, w, 1f, new Color32(196, 184, 152, 255));
            Rect(host, 0f, 0f, w, 1f, new Color32(196, 184, 152, 255));
            Rect(host, 0f, 0f, 1f, h, new Color32(196, 184, 152, 255));

            float stepX = (w - 2f) / Mathf.Max(1, pFlows.Count - 1);
            var incomeCol = new Color32(38, 110, 128, 255);
            var expenseCol = new Color32(176, 112, 36, 255);

            int prevY = -1, prevE = -1;
            for (int i = 0; i < pFlows.Count; i++)
            {
                int yIn = (int)((float)pFlows[i].In / max * (h - 8f)) + 4;
                int yEx = (int)((float)pFlows[i].Out / max * (h - 8f)) + 4;
                float x = 1f + i * stepX;
                if (prevY >= 0) Segment(host, 1f + (i - 1) * stepX, prevY, x, yIn, 2f, incomeCol);
                if (prevE >= 0) Segment(host, 1f + (i - 1) * stepX, prevE, x, yEx, 2f, expenseCol);
                prevY = yIn;
                prevE = yEx;
            }

            Note(col, UIHelpers.Lf("ec_chart_legend", pFlows.Count, max.ToString("0")));
        }

        /// <summary>
        /// 外交口径的财政折线。**它没有 12 期流水**：`Ledger` 只有「今年 / 去年」两个桶 × 11 类流量
        /// （12 期月度序列是帝盒 `MonthlyFlows` 的东西）。所以这张图画的是「类别 × 两年」的收支结构：
        /// 横轴按它 `Ledger.Flow` 的声明顺序，纵轴金额，两条线分别是去年（封账）与今年（在记）。
        /// 只画"两年里至少有一年非零"的类别：全零类别留在明细行里，不占折线位置（否则横轴大半是零线）。
        /// 画法与帝盒那张同一套（Segment/Rect），颜色区分去年/今年，图注标清是外交口径。
        /// </summary>
        private void DujChart(Transform host, RectTransform col, float w, float h, List<DujDisplay.DujFlow> pFlows)
        {
            var pts = new List<DujDisplay.DujFlow>(pFlows != null ? pFlows.Count : 0);
            long max = 1L;
            if (pFlows != null)
            {
                for (int i = 0; i < pFlows.Count; i++)
                {
                    var f = pFlows[i];
                    if (!f.Known) continue;
                    if (f.Last <= 0L && f.This <= 0L) continue;
                    if (f.Last > max) max = f.Last;
                    if (f.This > max) max = f.This;
                    pts.Add(f);
                }
            }
            if (pts.Count < 2) { Note(col, DujDisplay.Dash); return; }

            // 基线 + 边框（与帝盒那张同一套画法，只是数据源换成它的年度流量）
            Rect(host, 0f, h - 1f, w, 1f, new Color32(196, 184, 152, 255));
            Rect(host, 0f, 0f, w, 1f, new Color32(196, 184, 152, 255));
            Rect(host, 0f, 0f, 1f, h, new Color32(196, 184, 152, 255));

            var lastCol = new Color32(160, 140, 100, 255);
            var thisCol = new Color32(38, 110, 128, 255);
            float stepX = (w - 2f) / Mathf.Max(1, pts.Count - 1);

            int prevL = -1, prevT = -1;
            for (int i = 0; i < pts.Count; i++)
            {
                int yL = (int)((float)pts[i].Last / max * (h - 8f)) + 4;
                int yT = (int)((float)pts[i].This / max * (h - 8f)) + 4;
                float x = 1f + i * stepX;
                if (prevL >= 0) Segment(host, 1f + (i - 1) * stepX, prevL, x, yL, 2f, lastCol);
                if (prevT >= 0) Segment(host, 1f + (i - 1) * stepX, prevT, x, yT, 2f, thisCol);
                prevL = yL;
                prevT = yT;
            }
            Note(col, UIHelpers.Lf("duj_chart_legend", pts.Count, max.ToString("0")));
        }

        /// <summary>
        /// 外交账本的明细：进 / 出两侧按它的类目名拼一行（类目名是它 `Ledger.Flow` 的枚举名，不自造翻译），
        /// 外加账簿里最近 3 条一次性事件（赔款 / 密谋 / 禁军欠饷 / 称臣或离去）。
        /// 明细与御前的三个合计用**同一次读取、同一年**：它结过年账就都取去年，否则都取今年 ——
        /// 否则会出现"合计是去年的、明细是今年的"这种对不上的组合。
        /// </summary>
        private void DujLedgerDetail(RectTransform col, Kingdom k)
        {
            var flows = new List<DujDisplay.DujFlow>();
            if (!DujDisplay.TryFlows(k, out flows) || flows.Count == 0) { Note(col, DujDisplay.Dash); return; }
            bool closed = DujDisplay.ClosedYear(k);
            var inSb = new System.Text.StringBuilder(64);
            var outSb = new System.Text.StringBuilder(64);
            for (int i = 0; i < flows.Count; i++)
            {
                var f = flows[i];
                if (!f.Known) continue;
                long v = closed ? f.Last : f.This;
                if (v <= 0L) continue;
                var sb = f.Inflow ? inSb : outSb;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(f.Name).Append(" ").Append(v.ToString("0"));
            }
            Line(col, UIHelpers.L("duj_income_detail"), inSb.Length > 0 ? inSb.ToString() : DujDisplay.Dash);
            Line(col, UIHelpers.L("duj_expense_detail"), outSb.Length > 0 ? outSb.ToString() : DujDisplay.Dash);

            var entries = new List<DujDisplay.DujEntry>();
            if (!DujDisplay.TryEntries(k, out entries) || entries.Count == 0) return;
            Note(col, UIHelpers.Lf("duj_ledger_header", entries.Count));
            int shown = entries.Count < 3 ? entries.Count : 3;
            for (int i = 0; i < shown; i++)
            {
                var e = entries[i];
                string who = string.IsNullOrEmpty(e.Name) ? (e.Key != null ? e.Key : string.Empty) : e.Name;
                string amt = e.Amount == 0 ? string.Empty
                    : (e.Amount > 0 ? " +" : " -") + Mathf.Abs(e.Amount).ToString("0");
                Line(col, e.Year.ToString("0"), who + amt);
            }
        }

        /// <summary>
        /// 【军队页 · 军饷（AW3 基数）】春秋在场时把军饷那一行换成"它的兵额基数 + 我方的实付"两个数并列。
        ///
        /// 为什么两个数都显示：兵额是 AW3 维护的（谁在动员、多少配额、到哪一阶段），钱是我们维护的
        /// （`LedgerTransfer` / `ArmyMobilization` / `TreasuryEngine`）**一行结算都不改**。玩家的疑问通常是
        /// "兵征了那么多、饷为什么这么少"，只有把两个数摆在一起，差异才有解释的入口。
        /// 它读不到（该国没有正在动员的仗 / 机制没开）时只登说明 + 我方实付，**不拿 0 冒充它的兵额**。
        /// </summary>
        private void ArmyWageSection(RectTransform col, Kingdom k)
        {
            if (k == null) return;
            if (!LedgerPri.Present(LedgerSrc.Aw3)) return;   // 它不在场：这一行整块不出现（不占版面）
            Section(col, UIHelpers.L("aw3_wage_header"));

            DujDisplay.Aw3Wage wage;
            if (DujDisplay.TryWageBasis(k, out wage))
            {
                Line(col, UIHelpers.L("aw3_wage_quota"), wage.Quota.ToString("0"));
                string phase = string.IsNullOrEmpty(wage.PhaseName) ? DujDisplay.Dash : wage.PhaseName;
                Line(col, UIHelpers.L("aw3_wage_phase"), phase);
            }
            else
            {
                Note(col, UIHelpers.L("aw3_wage_empty"));
            }

            // 我方实付：本年 `FlowKind.Salary` 的国库流出（军饷与城主秩禄同桶，口径见 MoneyFlow）。
            long paid = 0L;
            try { paid = EconomyMod.Core.Treasury.MoneyFlow.Aggregate(k).SalaryOut; }
            catch (Exception) { paid = 0L; }
            Line(col, UIHelpers.L("aw3_wage_paid"), paid.ToString("0") + " 金");
            Note(col, UIHelpers.L("aw3_wage_note"));
        }

        /// <summary>
        /// 把帝盒账本的科目金额拼成一行：取前 3 名，其余并成「其他」；空表给「—」（不拿 0 冒充）。
        /// 科目名直接用帝盒 TreasuryCategory 的名（ResidentTax / LandTax / Customs …），不自造翻译。
        /// </summary>
        private static string EcSourceText(List<EcDisplay.EcMoney> pSrc)
        {
            if (pSrc == null || pSrc.Count == 0) return EcDisplay.Dash;
            var sb = new System.Text.StringBuilder(64);
            int shown = pSrc.Count < 3 ? pSrc.Count : 3;
            long rest = 0L;
            for (int i = 0; i < pSrc.Count; i++)
            {
                if (i < shown)
                {
                    if (sb.Length > 0) sb.Append(" · ");
                    sb.Append(pSrc[i].Key).Append(' ').Append(pSrc[i].Amount.ToString("0"));
                }
                else rest += pSrc[i].Amount;
            }
            if (rest > 0L)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(UIHelpers.L("ec_money_other")).Append(' ').Append(rest.ToString("0"));
            }
            return sb.ToString();
        }

        private static void Rect(Transform parent, float x, float y, float w, float h, Color color)
        {
            var go = new GameObject("px", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>两点之间画一条粗线（用旋转的 1px 矩形，避免依赖线条渲染）。</summary>
        private static void Segment(Transform parent, float x1, float y1, float x2, float y2, float thickness, Color color)
        {
            float dx = x2 - x1, dy = y2 - y1;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f) return;
            var go = new GameObject("seg", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x1, y1);
            rt.sizeDelta = new Vector2(len, thickness);
            rt.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>
        /// 全国税率：把本国所有城市四阶层统一加减（口径来自 CityEconomy 的税率库）。
        /// 【2026-12-10 · 扮演范围】帝国模式下对每个成员王国各跑一遍，逐国独立 try/catch：
        /// 一国抛异常不影响其它国；仅本国时循环只有一个元素，行为与改造前逐位相同。
        /// </summary>
        private static void AdjustNationTax(Kingdom k, float delta)
        {
            var realms = EcScope.Realms(k);
            for (int r = 0; r < realms.Count; r++)
            {
                try { AdjustKingdomTax(realms[r], delta); }
                catch (Exception) { }
            }
        }

        /// <summary>单国的「全国税率」调整（原来的实现原样搬进来，一个字没改）。</summary>
        private static void AdjustKingdomTax(Kingdom k, float delta)
        {
            if (k == null || k.cities == null) return;
            for (int i = 0; i < k.cities.Count; i++)
            {
                var c = k.cities[i];
                if (c == null || c.isRekt()) continue;
                for (int e = 0; e < 4; e++)
                {
                    float cur = 0f;
                    try { cur = EconomyMod.Core.Data.CityEconomy.TaxRateOf(c, e, k); } catch (Exception) { cur = 0f; }
                    if (cur < 0f) cur = 0f;
                    float next = Mathf.Clamp(cur + delta, 0f, 0.5f);
                    try { EconomyMod.Core.Data.CityEconomy.SetTaxRate(c, e, next); } catch (Exception) { }
                }
            }
        }

        /// <summary>单城税率：只调该城某一阶层（这里给"平民"档）。</summary>
        private static void AdjustCityTax(City c, float delta)
        {
            if (c == null) return;
            float cur = 0f;
            try { cur = EconomyMod.Core.Data.CityEconomy.TaxRateOf(c, 3, c.kingdom); } catch (Exception) { cur = 0f; }
            if (cur < 0f) cur = 0f;
            float next = Mathf.Clamp(cur + delta, 0f, 0.5f);
            try { EconomyMod.Core.Data.CityEconomy.SetTaxRate(c, 3, next); } catch (Exception) { }
        }

        // ===== 【2026-12-10 · 扮演范围】 =====

        /// <summary>
        /// 御前顶部那一行作用域：帝国模式写「范围：整个帝国（N 国）」+ 口径提示；
        /// 否则写「范围：仅本国」，并在签不了帝国时补一句为什么（帝盒缺席 / 不是帝国成员）。
        /// 文案一律走本地化键，六语齐备。
        /// </summary>
        private void ScopeNote(Kingdom k)
        {
            try
            {
                if (EcScope.ActiveFor(k))
                {
                    Note(_left, UIHelpers.Lf("scope_empire_fmt", EcScope.RealmCount(k)));
                    Note(_left, UIHelpers.L("scope_hint"));
                }
                else
                {
                    string why = EcScope.UnavailableKey(k);
                    Note(_left, UIHelpers.L("scope_local") + (why == null ? " · " + UIHelpers.L("scope_hint") : " · " + UIHelpers.L(why)));
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 逐国执行的结果尾巴：单国时返回空串（沿用各按钮原来的文案，帝国关闭时输出与改造前逐字相同）；
        /// 帝国模式才追加「成功 N / 失败 M」，因为逐国 try/catch 后可能部分成功。
        /// </summary>
        private static string ScopeTail(int pRealms, int pOk, int pFail)
        {
            if (pRealms <= 1) return string.Empty;
            try { return " · " + UIHelpers.Lf("scope_result_fmt", pOk, pFail); }
            catch (Exception) { return string.Empty; }
        }

        private void Section(RectTransform col, string title)
        {
            var go = new GameObject("sec", typeof(RectTransform));
            go.transform.SetParent(col, false);
            go.AddComponent<LayoutElement>().preferredHeight = Fs(UIStyles.PaperSectionH);
            var t = UIHelpers.CreateText(title, go.transform, Fs(15f), Red, _gameFont, Fs(UIStyles.PaperSectionH));
            Stretch(t);
            var tt = t.GetComponent<UnityEngine.UI.Text>();
            tt.alignment = TextAnchor.MiddleLeft;
            TextLayout.FitSingle(tt, 0f);   // 段标题过长就缩字/截断，不许压到下一条分隔线
            _rows.Add(go);
            // 【拟真化】段标题下一条细分隔线（色 = UIStyles.SectionDivider，与本体段落线同色），
            // 让"这一段"与"上一段"在视觉上有收口，不再一整片糊在一起。
            _rows.Add(Rule(col, UIStyles.SectionDivider));
        }

        /// <summary>
        /// 【2026-12-05 · A6】带货图标的文本行：在标签前插一张 18×18 的货物图（美术早已入库，之前没接）。
        /// 取不到图标就退化成纯文本（与 <see cref="Line"/> 完全一致），不会因为缺图出现空洞。
        /// </summary>
        private void LineWithIcon(RectTransform col, string iconName, string label, string value, Color? color = null)
        {
            UnityEngine.Sprite icon = null;
            try { icon = SpriteTextureLoader.getSprite("ui/Icons/" + iconName); } catch (Exception) { }
            if (icon == null) { Line(col, label, value, color); return; }

            var go = new GameObject("rowIcon", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(col, false);
            var rle = go.AddComponent<LayoutElement>();
            rle.preferredHeight = Fs(UIStyles.PaperRowH);
            rle.minHeight = Fs(UIStyles.PaperRowH);
            rle.flexibleHeight = 0f;
            var hg = go.GetComponent<HorizontalLayoutGroup>();
            hg.childAlignment = TextAnchor.MiddleLeft;
            hg.childControlWidth = true;
            hg.childControlHeight = true;
            hg.childForceExpandWidth = false;
            hg.childForceExpandHeight = false;
            hg.spacing = 4f;

            var ico = new GameObject("ico", typeof(RectTransform), typeof(Image));
            ico.transform.SetParent(go.transform, false);
            var iImg = ico.GetComponent<Image>();
            iImg.sprite = icon;
            iImg.preserveAspect = true;
            iImg.raycastTarget = false;
            var ile = ico.AddComponent<LayoutElement>();
            ile.preferredWidth = Fs(18f);
            ile.preferredHeight = Fs(18f);
            ile.flexibleWidth = 0f;

            var a = UIHelpers.CreateText(label, go.transform, Fs(14f), Ink, _gameFont, Fs(22f));
            Stretch(a);
            var at = a.GetComponent<UnityEngine.UI.Text>();
            at.alignment = TextAnchor.MiddleLeft;
            TextLayout.FitSingle(at, 0f);   // 特产名过长就缩字/截断，不挤价格列
            a.AddComponent<LayoutElement>().flexibleWidth = 1f;
            // 数值：数字右对齐 + 千分位 + 单位弱一档（与 Line 同一套排版）
            ValueCell(go.transform, value, color, label, UIStyles.PaperValueW);
            _rows.Add(go);
        }

        // 【2026-12-08】valueMaxW / labelTruncate：合成值（多段数字）需要更宽的数值列，
        //   宽了就按 measure 给足；此时城名改用截断，宁可名字出省略号也不让数字糊到名字上。
        private void Line(RectTransform col, string label, string value, Color? color = null, float valueMaxW = 0f, bool labelTruncate = false)
        {
            // 【文本统一】一行两段一律走 TextLayout.PairRow：label 与 value 靠**锚点分列**（不是布局组抢宽度），
            // value 左边界恒 = 行右 − 数值列宽 − 8px；放不下先缩 value 字号，再不行 label 截断。
            // valueMaxW：合成值（"3 人 · 128 军 · 5 区 · 99%"）给更宽的数值列；
            // labelTruncate 保留在签名里只为不动调用点 —— 截断策略已统一由 FitText 决定。
            float vw = valueMaxW > 0f ? valueMaxW : UIStyles.PaperValueW;
            var pairRow = TextLayout.PairRow(col, label, value, _gameFont, 14f, 14f,
                Ink, color ?? Ink, UIStyles.PaperRowH, vw);
            if (pairRow != null) { _rows.Add(pairRow.gameObject); return; }
            // 兜底（正常情况下不会走到）：布局层建不出来时，至少留一行空位，不吞掉标签
            var go = new GameObject("row", typeof(RectTransform));
            go.transform.SetParent(col, false);
            go.AddComponent<LayoutElement>().preferredHeight = Fs(UIStyles.PaperRowH);
            _rows.Add(go);
        }

        private void Note(RectTransform col, string text)
        {
            // 【文本统一】说明行不再钉死 20 高：长说明会换行，行高按换行后的真实高度回写。
            // 写死高度时文字溢出会压到下一行（实机：军队页「免费分发武器（只补空手）」与说明行上下压字）。
            var noteRow = TextLayout.BodyRow(col, text, _gameFont, 12f, Muted);
            if (noteRow != null) { _rows.Add(noteRow.gameObject); return; }
            var go = new GameObject("note", typeof(RectTransform));
            go.transform.SetParent(col, false);
            go.AddComponent<LayoutElement>().preferredHeight = Fs(UIStyles.PaperNoteH);
            var t = UIHelpers.CreateText(text, go.transform, Fs(12f), Muted, _gameFont, Fs(UIStyles.PaperNoteH));
            Stretch(t);
            t.GetComponent<UnityEngine.UI.Text>().alignment = TextAnchor.MiddleLeft;
            _rows.Add(go);
        }

        // 每个不同 label 只打一条诊断（Rebuild 会重复创建按钮，不按 label 去重会刷屏）
        private static readonly HashSet<string> _btnLogged = new HashSet<string>();

        /// <summary>
        /// 纸本页按钮统一入口：**保留** UIHelpers.CreateButton 给的原版 9-slice 底板
        /// （button_9slice + Image.Type.Sliced，底色调白 = 不改素材本色）。
        ///
        /// 【2026-12-01 用户实测"底板回来了但条内空白"】不再依赖 CreateButton 的传参：
        /// 拿到 label 后把 text/enabled/font/fontSize/alignment/overflow/raycast 一次性强制写全，
        /// 并在 rect 仍是 0 时按锚点拉满父级（0 高度会让默认 Truncate 的文本整条不画）。
        /// 按钮宽高改由参数决定：整行按钮 24 高；税率小按钮 74/96 × 22（窄按钮给行内文本让位）。
        /// </summary>
        private Button MakeButton(Transform parent, string label, Color textColor, bool enabled, Action onClick, bool rebuild,
            float width = -1f, float height = 24f)
        {
            // 【缩放统一】按钮宽高与字号同源缩放（宽度 -1 = 交给布局组拉伸，保持 -1）
            var btn = UIHelpers.CreateButton(label, parent, width > 0f ? Fs(width) : width, Fs(height), _gameFont, Color.white, Fs(14f));

            bool txtNull = false;
            var txt = btn.GetComponentInChildren<UnityEngine.UI.Text>();
            if (txt == null)
            {
                // CreateButton 的 Label 没拿到（结构被改/被清空）就自建一个同构 Label，保证一定有可画的文本对象
                txtNull = true;
                var go = new GameObject("Label", typeof(RectTransform), typeof(UnityEngine.UI.Text));
                go.transform.SetParent(btn.transform, false);
                var rt0 = go.GetComponent<RectTransform>();
                rt0.anchorMin = Vector2.zero;
                rt0.anchorMax = Vector2.one;
                rt0.offsetMin = Vector2.zero;
                rt0.offsetMax = Vector2.zero;
                txt = go.GetComponent<UnityEngine.UI.Text>();
            }

            try { txt.gameObject.SetActive(true); } catch (Exception) { }
            txt.text = label;
            txt.enabled = true;
            if (txt.font == null) txt.font = _gameFont;
            if (txt.fontSize < Mathf.RoundToInt(Fs(12f))) txt.fontSize = Mathf.RoundToInt(Fs(12f));
            txt.color = enabled ? textColor : BtnTextOff;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            txt.transform.SetAsLastSibling();

            // rect 为 0（锚点没拉伸 / 父级当时还没尺寸）会让文本被裁成空，这里按 0..1 兜底拉满
            var lrt = txt.rectTransform;
            if (lrt.rect.width < 8f || lrt.rect.height < 8f)
            {
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
            }

            // 固定宽高的按钮（税率小按钮）用 preferredWidth 定死；默认宽度留给"整行按钮"由布局拉伸
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = Fs(height);
            le.minHeight = Fs(height);
            le.flexibleHeight = 0f;
            if (width > 0f)
            {
                le.preferredWidth = Fs(width);
                le.minWidth = Fs(width);
                le.flexibleWidth = 0f;
            }
            // 【拟真化】悬停 +8% / 按下 -12%（uGUI ColorTint）+ 按下回弹 0.96 → 1.0（0.08s）
            AttachButtonFeedback(btn);
            // 禁用态：降饱和 + 40% 透明（原版禁用按钮是"灰掉"，不是"一条半透明黑条"）
            if (!enabled)
            {
                var colors = btn.colors;
                colors.disabledColor = new Color(0.78f, 0.78f, 0.78f, 0.6f);
                btn.colors = colors;
                txt.color = new Color(0.62f, 0.60f, 0.56f, 0.6f);
            }
            btn.interactable = enabled;
            if (enabled && onClick != null)
                btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } if (rebuild) Rebuild(); });

            // 按钮文字同样收口：超宽缩字/截断，不许画到按钮外面（实机「免费分发武器（只补空手）」压出边框）
            TextLayout.FitSingle(txt, 0f);
            LogButtonOnce(label, txtNull, btn, txt);
            return btn;
        }

        /// <summary>
        /// 一次性诊断日志（每个 label 只打一条）。复现"条内空白"时这条能区分：
        /// ①文本对象不存在 ②rect 为 0 被裁 ③字号/字体为 0 ④底色透明 ⑤父级/自身未激活 ⑥文字生成器没出字形。
        /// </summary>
        private static void LogButtonOnce(string label, bool txtNull, UnityEngine.UI.Button btn, UnityEngine.UI.Text txt)
        {
            try
            {
                string key = label == null ? "<null>" : label;
                if (_btnLogged.Contains(key)) return;
                _btnLogged.Add(key);

                var lrt = txt != null ? txt.rectTransform : null;
                var brt = btn != null ? btn.GetComponent<RectTransform>() : null;
                string col = txt != null ? ("#" + ColorUtility.ToHtmlStringRGBA(txt.color)) : "<none>";
                int w = lrt != null ? Mathf.RoundToInt(lrt.rect.width) : -1;
                int h = lrt != null ? Mathf.RoundToInt(lrt.rect.height) : -1;
                int bw = brt != null ? Mathf.RoundToInt(brt.rect.width) : -1;
                int bh = brt != null ? Mathf.RoundToInt(brt.rect.height) : -1;
                int prefW = txt != null ? Mathf.RoundToInt(txt.preferredWidth) : -1;
                int prefH = txt != null ? Mathf.RoundToInt(txt.preferredHeight) : -1;
                int vis = txt != null ? txt.cachedTextGenerator.characterCountVisible : -1;

                Core.RuntimeLog.Log("[税收按钮] label=" + key
                    + " txtNull=" + (txtNull ? 1 : 0)
                    + " text=" + (txt != null && txt.text != null ? txt.text : "<null>")
                    + " color=" + col
                    + " size=(" + w + "," + h + ")"
                    + " fontSize=" + (txt != null ? txt.fontSize : -1)
                    + " font=" + (txt != null && txt.font != null ? txt.font.name : "<null>")
                    + " active=" + (txt != null && txt.gameObject.activeInHierarchy ? 1 : 0)
                    + " btn=(" + bw + "," + bh + ")"
                    + " pref=(" + prefW + "," + prefH + ")"
                    + " vis=" + vis
                    + " selfActive=" + (txt != null && txt.gameObject.activeSelf ? 1 : 0)
                    + " parent=" + (txt != null && txt.transform.parent != null ? txt.transform.parent.name : "<null>"));
            }
            catch (Exception) { }
        }

        private void Action(RectTransform col, string label, Action onClick)
        {
            _rows.Add(MakeButton(col, label, UnityEngine.Color.white, true, onClick, true).gameObject);
        }

        // 【2026-11-30 用户实测"税收按钮看不见字"】本地化字体缺 U+2212/U+FF0B/U+FF05 字形，
        // 这类符号会渲染成空白；所以税率文案一律用 ASCII 的 - + %，并用暖/冷色区分加/减，
        // 让"加税"与"减税"不靠字形也能一眼分辨。
        private static readonly Color TaxUp = new Color32(232, 178, 90, 255);    // #E8B25A 暖色 = 加税
        private static readonly Color TaxDown = new Color32(159, 216, 232, 255); // #9FD8E8 冷色 = 减税
        private static readonly Color BtnTextOff = new Color32(168, 162, 146, 255); // 禁用态文字（原版深底上的暗色）

        /// <summary>
        /// 一行「左侧文本 + 右侧两个税率小按钮」。
        /// 为什么合并成一行：按钮独占整行（纵向堆叠）时会和行文本抢纵向空间，
        /// 实机出现过"城名与 20% 被按钮压住、国家名那行整段消失"；改成水平组后行高固定 24，
        /// 文本拿弹性宽度（minHeight=22 / flexibleHeight=0 不被压缩），按钮只吃右侧固定宽（74 或 96）。
        /// 禁用说明另起一行红字，不挤占行内文本宽度。
        /// </summary>
        private void TaxPair(RectTransform col, string text, float btnWidth,
            string minusLabel, string plusLabel, bool plusBlocked, string plusWhy,
            Action onMinus, Action onPlus)
        {
            // 【文本统一】税率行改成**三段定宽**：标签吃剩余宽度 + 两个固定宽按钮（锚点定位）。
            // 按钮宽度只由参数决定、永不随文本变化（"-2%"→"+10%" 不会把按钮撑大），
            // 标签右边界 = 行右 − 2×56 − 间距 ⇒ 按钮盖住标签在结构上不可能。
            var tri = TextLayout.TriRow(col, text, minusLabel, plusLabel, onMinus, onPlus,
                _gameFont, 14f, Ink, TaxDown, TaxUp, 24f, TaxBtnW, 22f, !plusBlocked, "tax");
            if (tri != null) { _rows.Add(tri.gameObject); if (plusBlocked && !string.IsNullOrEmpty(plusWhy)) Warn(col, plusWhy); return; }
            var row = new GameObject("taxrow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(col, false);
            var rle = row.AddComponent<LayoutElement>();
            rle.preferredHeight = Fs(24f);
            rle.minHeight = Fs(24f);
            rle.flexibleHeight = 0f;
            var hg = row.GetComponent<HorizontalLayoutGroup>();
            hg.spacing = 4f;
            hg.childAlignment = TextAnchor.MiddleLeft;
            hg.childControlWidth = true;
            hg.childControlHeight = true;
            hg.childForceExpandWidth = true;
            hg.childForceExpandHeight = false;

            var txt = UIHelpers.CreateText(text, row.transform, Fs(14f), Ink, _gameFont, Fs(22f));
            Stretch(txt);
            var tt = txt.GetComponent<UnityEngine.UI.Text>();
            tt.alignment = TextAnchor.MiddleLeft;
            tt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var tle = txt.AddComponent<LayoutElement>();
            tle.minHeight = Fs(22f);
            tle.preferredHeight = Fs(22f);
            tle.flexibleHeight = 0f;
            tle.flexibleWidth = 1f;

            MakeButton(row.transform, minusLabel, TaxDown, true, onMinus, true, btnWidth, 22f);
            MakeButton(row.transform, plusLabel, TaxUp, !plusBlocked, onPlus, true, btnWidth, 22f);

            _rows.Add(row);

            if (plusBlocked && !string.IsNullOrEmpty(plusWhy)) Warn(col, plusWhy);
        }

        /// <summary>11 号红字提示行（固定 16 高、不参与压缩）：门控拦下按钮时写原因。</summary>
        private void Warn(RectTransform col, string text)
        {
            var go = new GameObject("warn", typeof(RectTransform));
            go.transform.SetParent(col, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = Fs(16f);
            le.minHeight = Fs(16f);
            le.flexibleHeight = 0f;
            var t = UIHelpers.CreateText(text, go.transform, Fs(11f), Red, _gameFont, Fs(16f));
            Stretch(t);
            var tt = t.GetComponent<UnityEngine.UI.Text>();
            tt.alignment = TextAnchor.MiddleLeft;
            tt.horizontalOverflow = HorizontalWrapMode.Wrap;
            TextLayout.FitSingle(tt, 0f);
            _rows.Add(go);
        }

        private static void Stretch(GameObject go)
        {
            if (go == null) return;
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
