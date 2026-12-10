using System;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core;
using EconomyMod.Core.Market;
using EconomyMod.Core.Trade;
using EconomyMod.Models;
// 【2026-12-09 · 帝盒展示口径】反射读取层只此一个入口，UI 里不散落反射代码。
using EcDisplay = EconomyMod.Core.Compat.EmpirecraftDisplay;
using EcScope = EconomyMod.Core.Compat.EmpireScope;
// 【2026-12-10 · 三家只读口径】收支来源（帝盒/外交/近代/AW3/自算）由 LedgerPriority 单点判定，
//   UI 只问「当前来源是谁」，不自己判谁在场。
using LedgerSrc = EconomyMod.Core.Compat.LedgerSource;
using LedgerTotalsApi = EconomyMod.Core.Compat.LedgerTotals;
using LedgerReadApi = EconomyMod.Core.Compat.LedgerRead;
using LedgerPri = EconomyMod.Core.Compat.LedgerPriority;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-29 v4 · 视觉优先】国家信息栏（HUD）。
    ///
    /// 版式对齐 docs/mockups/infobar_mock_v2.png：
    ///   · 双层底 + 双层金线 + 四角角花；
    ///   · 顶部一行：国名（金）· 年份与政体（灰）· 右侧一句态势（暗金）；一条细分隔线；
    ///   · 左侧圆形国徽：金环 + **原版王国旗帜**（底图 + 徽记，原版配色）；
    ///   · 右侧 2×4 数据格：左侧 3px 彩色竖条 + 大数值 + 小标签；
    ///   · 底部三条进度条：名称、百分比、槽 + 填充。
    /// </summary>
    public partial class CabinetV6Window : FloatingWindow
    {
        private const float BarW = 760f;
        private const float BarH = 168f;

        private static CabinetV6Window _instance;

        protected override string WindowName { get { return "KingdomInfoBar"; } }
        protected override float SortingOrder { get { return 10004f; } }
        protected override string TitleKey { get { return "cabinet_title"; } }
        protected override Vector2 AnchorMin { get { return new Vector2(0f, 1f); } }
        protected override Vector2 AnchorMax { get { return new Vector2(0f, 1f); } }
        protected override Vector2 Pivot { get { return new Vector2(0f, 1f); } }
        /// <summary>
        /// 【2026-12-01】位置：优先用玩家上次拖到的点（ui_prefs 里的 InfoBarX/InfoBarY），
        /// 没设过才用新默认 —— 左上角 (16,-16)。为什么不再用 (24,-170)：旧值会压住侧栏与纸本页。
        /// </summary>
        protected override Vector2 AnchoredPosition
        {
            get
            {
                try
                {
                    EconomyMod.Services.UiPrefs.Load();
                    if (EconomyMod.Services.UiPrefs.HasInfoBarPos)
                        return new Vector2(EconomyMod.Services.UiPrefs.InfoBarX, EconomyMod.Services.UiPrefs.InfoBarY);
                }
                catch (Exception) { }
                return new Vector2(16f, -16f);
            }
        }
        protected override Vector2 Size { get { return new Vector2(BarW, BarH); } }
        protected override Color BgColor { get { return new Color(0f, 0f, 0f, 0f); } }
        protected override bool UseVanillaSkin { get { return false; } }
        /// <summary>允许拖动：整条信息栏可拖到屏幕任意位置（原来固定在左上，挡住地图也挪不开）。</summary>
        protected override RectTransform DragTarget { get { return _panelRect; } }
        /// <summary>基类手柄在本窗口上不生效（内容在 ScaleRoot、尺寸每帧归一化），改自绘拖角。</summary>
        protected override bool AllowResizeHandles { get { return false; } }

        /// <summary>自绘拖角：把拖动位置换算成等比缩放（左上角为锚，长宽比固定）。</summary>
        internal void DragScale(Vector2 screenPos)
        {
            try
            {
                if (_panelRect == null) return;
                var c = new Vector3[4];
                _panelRect.GetWorldCorners(c);
                float left = c[1].x, top = c[1].y;
                float w = Mathf.Abs(screenPos.x - left);
                float h = Mathf.Abs(screenPos.y - top);
                float s = Mathf.Clamp(Mathf.Max(w / BarW, h / BarH), 0.6f, 2.2f);
                if (Mathf.Abs(s - EconomyMod.Services.UiPrefs.InfoBarScale) < 0.005f) return;
                EconomyMod.Services.UiPrefs.InfoBarScale = s;
                _panelRect.sizeDelta = new Vector2(BarW, BarH);
                _panelRect.localScale = new Vector3(s, s, 1f);
            }
            catch (Exception) { }
        }

        /// <summary>四个角的透明拖角（24×24，落最上层）。</summary>
        private void BuildScaleHandles()
        {
            try
            {
                for (int i = 0; i < 4; i++)
                {
                    bool right = (i == 1 || i == 3);
                    bool bottom = (i >= 2);
                    var go = new GameObject("scaleHandle" + i, typeof(RectTransform), typeof(Image));
                    var rt = go.GetComponent<RectTransform>();
                    rt.SetParent(_panelRect, false);
                    rt.anchorMin = rt.anchorMax = new Vector2(right ? 1f : 0f, bottom ? 0f : 1f);
                    rt.pivot = new Vector2(right ? 1f : 0f, bottom ? 0f : 1f);
                    rt.anchoredPosition = new Vector2(right ? -2f : 2f, bottom ? 2f : -2f);
                    rt.sizeDelta = new Vector2(24f, 24f);
                    var img = go.GetComponent<Image>();
                    img.color = new Color(1f, 1f, 1f, 0.001f);   // 几乎不可见，但能收射线
                    img.raycastTarget = true;
                    var h = go.AddComponent<InfoBarScaler>();
                    h.Target = this;
                    rt.SetAsLastSibling();
                }
            }
            catch (Exception) { }
        }

        private RectTransform _scaleRoot;
        private bool _normalizing;
        private bool _draggingCorner;
        private float _nextDeathCheck;
        private bool _loggedDrag;

        /// <summary>鼠标是否落在四个角的 26px 判定区内（屏幕坐标）。</summary>
        private bool NearCorner(Vector2 sp)
        {
            try
            {
                var c = new Vector3[4];
                _panelRect.GetWorldCorners(c);
                for (int i = 0; i < 4; i++)
                {
                    if (Mathf.Abs(sp.x - c[i].x) <= 40f && Mathf.Abs(sp.y - c[i].y) <= 40f) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        protected override void OnPanelResized()
        {
            NormalizeScale();
        }

        private void NormalizeScale()
        {
            if (_normalizing || _panelRect == null) return;
            _normalizing = true;
            try
            {
                float w = _panelRect.sizeDelta.x;
                float h = _panelRect.sizeDelta.y;
                // 【2026-11-30 修"没法缩放"】原来取 min(w/BarW, h/BarH)，
                // 横着拖右边时高度没变 ⇒ min 恒为 1 ⇒ 尺寸被立刻改回去，看起来就是拖不动。
                // 改成 max：往哪个方向拖都会等比放大/缩小。
                float s = Mathf.Clamp(Mathf.Max(w / BarW, h / BarH), 0.6f, 2.2f);
                // 整窗等比缩放：尺寸恒定、只改 localScale（内层保持 1，避免放大两次）
                _panelRect.sizeDelta = new Vector2(BarW, BarH);
                _panelRect.localScale = new Vector3(s, s, 1f);
                if (_scaleRoot != null) _scaleRoot.localScale = Vector3.one;
                EconomyMod.Services.UiPrefs.InfoBarScale = s;
                EconomyMod.Services.UiPrefs.Save();
            }
            catch (Exception) { }
            finally { _normalizing = false; }
        }

        private static readonly Color Gold = new Color32(226, 196, 130, 255);
        private static readonly Color GoldDim = new Color32(138, 108, 60, 255);
        private static readonly Color Text = new Color32(231, 224, 204, 255);
        private static readonly Color Muted = new Color32(154, 147, 127, 255);
        private static readonly Color Cyan = new Color32(143, 184, 196, 255);
        private static readonly Color Orange = new Color32(217, 154, 82, 255);
        private static readonly Color Red = new Color32(206, 96, 84, 255);

        private Text _nameText;
        private Text _subText;
        private Text _moodText;
        /// <summary>【2026-12-10 · 扮演范围】底部左侧一行：范围：仅本国 / 范围：整个帝国（N 国）。</summary>
        private Text _scopeText;
        private Image _emblemBg;
        private Image _emblemIcon;
        private Text[] _values;
        private Text[] _labels;
        private Image[] _accents;
        private Image[] _barFill;
        private Text[] _barPct;
        private float _nextRefresh;
        private bool _diagOnce;

        private static readonly string[] Labels = { "金库", "净收入", "城市", "人口", "军队", "稳定", "领土", "上限" };
        // 图标路径全部来自原版（KingdomPanelWindow.IcoFor 里已验证过的那些）
        private static readonly string[] CellIcons =
        {
            "ui/Icons/iconResPie", "ui/Icons/iconResPie", "ui/Icons/iconCity", "ui/Icons/iconPopulation",
            "ui/Icons/iconArmy", "ui/Icons/iconSuppress", "ui/Icons/iconVillages", "ui/Icons/iconKingdom",
        };

        internal static void OpenForRoleplay()
        {
            try
            {
                // 【2026-11-30】同名窗口只允许一个：清掉历史遗留实例（"多出一块空框"就是它）
                try
                {
                    var all = UnityEngine.Object.FindObjectsOfType<CabinetV6Window>();
                    for (int i = 0; i < all.Length; i++)
                        if (all[i] != null && all[i] != _instance) UnityEngine.Object.Destroy(all[i].gameObject);
                    // 顺带清掉任何名字带 KingdomInfoBar 的残留物体
                    var allTrans = UnityEngine.Object.FindObjectsOfType<RectTransform>();
                    for (int i = 0; i < allTrans.Length; i++)
                    {
                        var t = allTrans[i];
                        if (t == null) continue;
                        if (t.name == "KingdomInfoBar" && (_instance == null || t.gameObject != _instance.gameObject))
                            UnityEngine.Object.Destroy(t.gameObject);
                    }
                }
                catch (Exception) { }
                if (_instance == null) _instance = CreateWindow<CabinetV6Window>("KingdomInfoBar");
                _instance.Show();
                // 认领成功时同时把左侧导航（侧栏）拉出来
                CabinetRailWindow.Open();
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 国家信息栏打开失败：" + e.Message); }
        }

        internal static void CloseIfOpen()
        {
            try { if (_instance != null) _instance.Hide(); } catch (Exception) { }
        }

        protected override void Awake() { base.Awake(); _instance = this; }

        public override void Show()
        {
            bool was = _visible;
            base.Show();
            if (!was && _panelRect != null) UIFx.SlideX(_panelRect, -BarW - 40f, _restingX);
            ApplyScale();
            // L = 退出当前国家扮演（用户指定把快捷键改成 L）
            try { if (Input.GetKeyDown(KeyCode.L)) ExitRoleplay(); } catch (Exception) { }
            RefreshNow();
        }

        public override void RefreshNow() { ApplyScale(); Rebuild(); }

        /// <summary>【2026-12-07】游戏切语言时重建整个信息栏（否则切完语言这里仍是旧语种）。</summary>
        internal static void RefreshAllTexts()
        {
            try { if (_instance != null) _instance.RefreshNow(); } catch (System.Exception) { }
        }

        /// <summary>等比缩放：只改 localScale，长宽比永远不变（用户要求"长宽比不能动"）。</summary>
        private void ApplyScale()
        {
            if (_panelRect == null) return;
            // 【2026-11-30 用户反馈"字太小"】整条信息栏跟随模组设置里的界面缩放（ui_scale）
            float user = EconomyMod.Services.UiPrefs.InfoBarScale;
            if (user < 0.6f) user = 0.6f;
            if (user > 2.2f) user = 2.2f;
            float ui = 1f;
            try { ui = WideKit.UiScale; } catch (Exception) { }
            if (ui < 0.5f) ui = 1f;
            float s = user * ui;
            // 【2026-11-30 用户要求】整块等比缩放：只改窗口自身 localScale，尺寸恒定，
            // 不再"外框变大、里面不动"。
            _panelRect.sizeDelta = new Vector2(BarW, BarH);
            _panelRect.localScale = new Vector3(s, s, 1f);
        }

        /// <summary>
        /// 信息栏缩放后的**实际高度**（画布单位）：侧栏/纸本页按它排默认位置，才不会被信息栏盖住。
        /// 为什么与 ApplyScale 用同一套系数：user(玩家滚轮/拖角) × ui_scale(设置)，两处算法一旦分叉，
        /// 默认位置就会和实际渲染对不上（本该让开却压上去）。
        /// </summary>
        internal static float ScaledHeight
        {
            get
            {
                try
                {
                    EconomyMod.Services.UiPrefs.Load();
                    float user = EconomyMod.Services.UiPrefs.InfoBarScale;
                    if (user < 0.6f) user = 0.6f;
                    if (user > 2.2f) user = 2.2f;
                    float ui = 1f;
                    try { ui = WideKit.UiScale; } catch (Exception) { }
                    if (ui < 0.5f) ui = 1f;
                    return BarH * user * ui;
                }
                catch (Exception) { return BarH; }
            }
        }

        // 【2026-12-01】位置记忆：拖动过程中不写盘，停手 0.5s 后一次性落盘（避免每帧 IO）
        private Vector2 _posKnown;
        private bool _posReady;
        private float _posSettleAt;

        /// <summary>检测位置变化 → 停手 0.5s 后写入 prefs；同时刷新滑入动画终点，免得下次 Show 又滑回旧位置。</summary>
        private void TrackWindowPosition()
        {
            try
            {
                if (_panelRect == null) return;
                var now = _panelRect.anchoredPosition;
                if (!_posReady) { _posReady = true; _posKnown = now; return; }   // 首帧只记录，不当成"用户拖动"
                if (Vector2.Distance(now, _posKnown) < 0.5f)
                {
                    if (_posSettleAt > 0f && Time.realtimeSinceStartup >= _posSettleAt)
                    {
                        _posSettleAt = 0f;
                        CaptureRestingX();
                        // 只有真的变了才写盘：滑入动画每次结束也会走到这里，位置没变就不必动 ui_prefs
                        bool moved = !Mathf.Approximately(EconomyMod.Services.UiPrefs.InfoBarX, now.x)
                            || !Mathf.Approximately(EconomyMod.Services.UiPrefs.InfoBarY, now.y);
                        EconomyMod.Services.UiPrefs.InfoBarX = now.x;
                        EconomyMod.Services.UiPrefs.InfoBarY = now.y;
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

            // 【2026-11-30】拖角缩放：不依赖 Unity 事件（基类手柄在这里不触发），
            // 自己在 Update 里判断"按下时是否靠近四角"，拖动时按左上角锚点算等比。
            try
            {
                if (Input.GetMouseButtonDown(0) && NearCorner(Input.mousePosition))
                {
                    _draggingCorner = true;
                    if (!_loggedDrag) { _loggedDrag = true; RuntimeLog.Log("[信息栏] 进入拖角缩放"); }
                }
                if (_draggingCorner)
                {
                    if (Input.GetMouseButton(0)) DragScale(Input.mousePosition);
                    else
                    {
                        _draggingCorner = false;
                        try { EconomyMod.Services.UiPrefs.Save(); } catch (Exception) { }
                    }
                }
            }
            catch (Exception) { }

            // 【2026-11-29】滚轮在信息栏上滚动 = 等比缩放（长宽比固定）
            try
            {
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f && _panelRect.localScale.x > 0f)
                {
                    var cam = Camera.main;
                    Vector2 sp = Input.mousePosition;
                    var corner = new Vector3[4];
                    _panelRect.GetWorldCorners(corner);
                    bool inside = true;
                    if (cam != null)
                    {
                        var c0 = cam.WorldToScreenPoint(corner[0]);
                        var c2 = cam.WorldToScreenPoint(corner[2]);
                        inside = sp.x >= c0.x && sp.x <= c2.x && sp.y >= c0.y && sp.y <= c2.y;
                    }
                    if (inside)
                    {
                        float s = EconomyMod.Services.UiPrefs.InfoBarScale + wheel * 0.05f;
                        s = Mathf.Clamp(s, 0.7f, 2.0f);
                        if (Mathf.Abs(s - EconomyMod.Services.UiPrefs.InfoBarScale) > 0.001f)
                        {
                            EconomyMod.Services.UiPrefs.InfoBarScale = s;
                            ApplyScale();
                            EconomyMod.Services.UiPrefs.Save();
                        }
                    }
                }
            }
            catch (Exception) { }

            // 【2026-11-30 用户要求】扮演的国家覆灭 → 大横幅「国家已灭亡」+ 退出扮演
            // 【规范审查】原来每帧全量扫王国列表；改成 1 秒一次，足够且不占帧
            try
            {
                if (Time.realtimeSinceStartup < _nextDeathCheck) { }
                else
                {
                    _nextDeathCheck = Time.realtimeSinceStartup + 1f;
                long id = NationEngine.NationKingdomId;
                if (id != 0L)
                {
                    Kingdom alive = null;
                    var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                    if (list != null)
                        for (int i = 0; i < list.Count; i++)
                        {
                            var kk = list[i];
                            if (kk != null && kk.id == id) { alive = kk; break; }
                        }
                    bool dead = alive == null;
                    if (!dead)
                    {
                        try { dead = alive.isRekt() || !alive.hasCities(); } catch (Exception) { }
                    }
                    if (dead)
                    {
                        string nm = null;
                        try { nm = NationEngine.NationName; } catch (Exception) { }
                        NationDeathBanner.Show(nm);
                        ExitRoleplay();
                    }
                }
                }
            }
            catch (Exception) { }

            if (Time.realtimeSinceStartup < _nextRefresh) return;
            _nextRefresh = Time.realtimeSinceStartup + 0.5f;
            Rebuild();
        }

        // ===== 版式 =====

        protected override void BuildPanel()
        {
            base.BuildPanel();
            try
            {
                var body = _panelRect.GetComponent<Image>();
                if (body != null) { body.sprite = null; body.type = Image.Type.Simple; body.color = new Color(0f, 0f, 0f, 0f); }

                // 【2026-11-29 用户要求"拽四个角缩放"】内容全部放进内层容器：
                // 面板尺寸变化 ⇒ 内层整体等比缩放，长宽比永远不变。
                var rootGo = new GameObject("ScaleRoot", typeof(RectTransform));
                _scaleRoot = rootGo.GetComponent<RectTransform>();
                _scaleRoot.SetParent(_panelRect, false);
                _scaleRoot.anchorMin = _scaleRoot.anchorMax = new Vector2(0f, 1f);
                _scaleRoot.pivot = new Vector2(0f, 1f);
                _scaleRoot.anchoredPosition = Vector2.zero;
                _scaleRoot.sizeDelta = new Vector2(BarW, BarH);

                // 双层底
                Img(_panelRect, 0f, 0f, BarW, BarH, new Color32(18, 23, 20, 246));
                Img(_panelRect, 2f, 2f, BarW - 4f, BarH - 4f, new Color32(28, 35, 30, 246));
                // 双层金线（用 4 条 1px 边拼，避免 Sliced 失效）
                Line4(_panelRect, GoldDim, 1f);
                Line4(_panelRect, new Color(Gold.r, Gold.g, Gold.b, 0.75f), 3f);
                Corners();

                // 顶部标题行
                _nameText = Txt(_panelRect, 104f, 6f, 200f, 20f, 13f, Gold, TextAnchor.MiddleLeft);
                _subText = Txt(_panelRect, 150f, 8f, 300f, 18f, 9f, Muted, TextAnchor.MiddleLeft);
                _moodText = Txt(_panelRect, 470f, 8f, 276f, 18f, 9f, GoldDim, TextAnchor.MiddleRight);
                Img(_panelRect, 104f, 26f, BarW - 118f, 1f, new Color(GoldDim.r, GoldDim.g, GoldDim.b, 0.55f));

                BuildEmblem();
                BuildCells();
                BuildBars();
                // 【2026-12-10 · 扮演范围】面板底部左侧一行（坐标从顶往下，BarH-18 落在进度条之下、
                // 退出按钮在右下角不冲突）。文案在 Rebuild 里按范围刷。
                _scopeText = Txt(_panelRect, 10f, BarH - 18f, 380f, 14f, 9f, GoldDim, TextAnchor.MiddleLeft);
                BuildExitButton();   // 最后建，保证压在数据格之上
                BuildScaleHandles(); // 四角拖拽缩放（自绘，最上层）
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 信息栏版式失败：" + e.Message); }
        }

        private void BuildEmblem()
        {
            // 金环 = 两个圆（外金内暗），圆用 minimap_dot_8 拉伸得到
            var ring = Img(_panelRect, 12f, 30f, 80f, 80f, Gold, CircleSprite());
            Img(_panelRect, 15f, 33f, 74f, 74f, new Color32(14, 18, 16, 255), CircleSprite());
            // 原版旗帜：底图 + 徽记
            var bg = Img(_panelRect, 26f, 46f, 52f, 48f, new Color32(80, 70, 42, 255));
            _emblemBg = bg.GetComponent<Image>();
            // 【2026-11-30 用户要求】点国徽 = 打开当前国家的国家面板
            _emblemBg.raycastTarget = true;
            var emblemBtn = bg.gameObject.AddComponent<Button>();
            emblemBtn.targetGraphic = _emblemBg;
            emblemBtn.onClick.AddListener(() => OpenKingdomPanel());
            var ic = Img(_panelRect, 34f, 54f, 36f, 32f, Color.white);
            _emblemIcon = ic.GetComponent<Image>();
            _emblemIcon.preserveAspect = true;
        }

        private void BuildCells()
        {
            _values = new Text[8]; _labels = new Text[8]; _accents = new Image[8];
            const float cw = 150f, ch = 38f;
            // 先铺底与竖条
            for (int i = 0; i < 8; i++)
            {
                int col0 = i % 4, row0 = i / 4;
                float x0 = 104f + col0 * (cw + 6f);
                float y0 = 34f + row0 * (ch + 4f);
                Img(_panelRect, x0, y0, cw, ch, new Color32(34, 42, 37, 235));
                _accents[i] = Img(_panelRect, x0, y0, 3f, ch, Gold).GetComponent<Image>();
            }
            // 再放文字（放在最后创建 = 最上层，避免被后建的底图盖住）
            for (int i = 0; i < 8; i++)
            {
                int col = i % 4, row = i / 4;
                float x = 104f + col * (cw + 6f);
                float y = 34f + row * (ch + 4f);
                // 【2026-11-29 用户要求】每个数据格前面要有原版图标
                var icoGo = new GameObject("ico", typeof(RectTransform), typeof(Image));
                icoGo.transform.SetParent(_panelRect, false);
                var irt = icoGo.GetComponent<RectTransform>();
                irt.anchorMin = irt.anchorMax = new Vector2(0f, 1f);
                irt.pivot = new Vector2(0f, 1f);
                irt.anchoredPosition = new Vector2(x + 8f, -(y + 10f));
                irt.sizeDelta = new Vector2(16f, 16f);
                var icoImg = icoGo.GetComponent<Image>();
                icoImg.raycastTarget = false;
                try
                {
                    var sp = SpriteTextureLoader.getSprite(CellIcons[i]);
                    if (sp != null) { icoImg.sprite = sp; icoImg.preserveAspect = true; }
                    else icoImg.enabled = false;
                }
                catch (Exception) { icoImg.enabled = false; }

                _values[i] = Txt(_panelRect, x + 30f, y + 1f, cw - 34f, 22f, 15f, Text, TextAnchor.MiddleLeft);
                // 数值必须"怎么都不会消失"：加粗 + 溢出显示 + 描边衬托
                _values[i].fontStyle = FontStyle.Bold;
                _values[i].verticalOverflow = VerticalWrapMode.Overflow;
                var sh = _values[i].gameObject.AddComponent<Outline>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.55f);
                sh.effectDistance = new Vector2(1f, -1f);
                _labels[i] = Txt(_panelRect, x + 30f, y + 22f, cw - 34f, 14f, 9f, Muted, TextAnchor.MiddleLeft);
                _labels[i].text = Labels[i];
            }
        }

        private void BuildBars()
        {
            _barFill = new Image[3]; _barPct = new Text[3];
            string[] names = { "物价", "支出占收入", "在途商队" };
            const float cw = 150f;
            for (int i = 0; i < 3; i++)
            {
                float x = 104f + i * (cw + 6f);
                float y = 124f;
                var nm = Txt(_panelRect, x, y, 90f, 14f, 9f, Muted, TextAnchor.MiddleLeft);
                nm.text = names[i];
                _barPct[i] = Txt(_panelRect, x, y, cw, 14f, 9f, Gold, TextAnchor.MiddleRight);
                Img(_panelRect, x, y + 14f, cw, 7f, new Color32(16, 21, 18, 240));
                _barFill[i] = Img(_panelRect, x, y + 14f, cw, 7f, Gold).GetComponent<Image>();
            }
        }

        /// <summary>退出扮演按钮（右上角、标题行右侧；与 L 键等效）。</summary>
        private void BuildExitButton()
        {
            try
            {
                // 直接挂在面板根上（内层容器一律不参与缩放，挂根上才不会被放大两次而跑到框外）
                var quit = UIHelpers.CreateButton("退出扮演 L", _panelRect, 104f, 22f, _gameFont, new Color32(64, 46, 46, 255), 11f);
                // 【2026-11-30 用户要求】放到右下角那条空白处（原来在标题行被数据格压住看不见）
                var qrt = quit.GetComponent<RectTransform>();
                qrt.anchorMin = qrt.anchorMax = new Vector2(1f, 0f);
                qrt.pivot = new Vector2(1f, 0f);
                qrt.anchoredPosition = new Vector2(-10f, 8f);
                quit.gameObject.transform.SetAsLastSibling();
                var qt = quit.GetComponentInChildren<Text>();
                if (qt != null) qt.color = new Color32(216, 140, 132, 255);
                quit.onClick.AddListener(() => ExitRoleplay());
            }
            catch (Exception) { }
        }

        private void Corners()
        {
            const float m = 6f, L = 14f, t = 1f;
            // 左上
            Img(_panelRect, m, m, L, t, Gold); Img(_panelRect, m, m, t, L, Gold);
            // 右上
            Img(_panelRect, BarW - m - L, m, L, t, Gold); Img(_panelRect, BarW - m - t, m, t, L, Gold);
            // 左下
            Img(_panelRect, m, BarH - m - t, L, t, Gold); Img(_panelRect, m, BarH - m - L, t, L, Gold);
            // 右下
            Img(_panelRect, BarW - m - L, BarH - m - t, L, t, Gold); Img(_panelRect, BarW - m - t, BarH - m - L, t, L, Gold);
        }

        private void Line4(RectTransform parent, Color c, float inset)
        {
            float w = BarW - inset * 2f, h = BarH - inset * 2f;
            Img(parent, inset, inset, w, 1f, c);
            Img(parent, inset, BarH - inset - 1f, w, 1f, c);
            Img(parent, inset, inset, 1f, h, c);
            Img(parent, BarW - inset - 1f, inset, 1f, h, c);
        }

        private RectTransform Img(RectTransform parent, float x, float y, float w, float h, Color color, Sprite sprite = null)
        {
            var go = new GameObject("img", typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent != null ? parent : _scaleRoot, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Simple; }
            return rt;
        }

        private Text Txt(RectTransform parent, float x, float y, float w, float h, float size, Color color, TextAnchor anchor)
        {
            var go = UIHelpers.CreateText("", parent != null ? parent : _scaleRoot, size, color, _gameFont, h);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            var t = go.GetComponent<Text>();
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private static Sprite _circle;
        private static Sprite CircleSprite()
        {
            if (_circle != null) return _circle;
            try { _circle = SpriteTextureLoader.getSprite("ui/Icons/iconCircle"); } catch (Exception) { }
            if (_circle == null)
            {
                try { _circle = UIArt.Get("minimap_dot_8", 0); } catch (Exception) { }
            }
            return _circle;
        }

        // ===== 数据 =====

        private void Rebuild()
        {
            if (_values == null) return;
            var k = CurrentKingdom();
            // 【2026-12-10 · 扮演范围】Active = 配置=1 且帝盒在场且该国是成员数 >1 的帝国成员。
            //   为假时下面每一个 EcScope 调用都退化成「只有本国一个元素」，数值与改造前逐位相同。
            bool empire = EcScope.ActiveFor(k);
            long treasury = 0L, income = 0L, expense = 0L;
            try { treasury = NationEngine.Treasury; income = NationEngine.LastIncome; expense = NationEngine.LastExpense; } catch (Exception) { }
            if (empire)
            {
                // 帝国口径金库 = 帝盒 Empire.CurrentMoney（= CoreKingdom.GetMoney，与它帝国页同源）；
                // 读不到就保留 NationEngine.Treasury，绝不用 0 冒充。
                long empireGold;
                if (EcScope.TryEmpireTreasury(k, out empireGold)) treasury = empireGold;
            }
            // 【2026-12-10 · 三家只读口径】净收入/支出的**来源**不再写死帝盒：LedgerPriority 单点判定
            //   （帝盒 > 外交 > 近代 > AW3 > 自算），读不到就顺着同一条链往下退，全失败才回退自算。
            //   帝国模式下账本是帝盒的帝国口径（外交没有帝国层），所以那一支仍走它自己的 TryLedger；
            //   读不到时退回我方年度计数器 —— 绝不把帝国的金库数配上"帝盒"标签。
            long ecIncome, ecExpense;
            bool ecLedger;
            LedgerSrc incSrc;
            if (empire)
            {
                ecLedger = EcScope.TryLedger(k, out ecIncome, out ecExpense);
                incSrc = LedgerSrc.Empirecraft;
                if (!ecLedger)
                {
                    incSrc = LedgerSrc.Self;
                    ecIncome = NationEngine.LastIncome;
                    ecExpense = NationEngine.LastExpense;
                    ecLedger = true;
                }
            }
            else
            {
                LedgerTotalsApi totals = LedgerReadApi.Income(k);
                ecLedger = totals.Ok;
                incSrc = totals.Source;
                ecIncome = totals.Income;
                ecExpense = totals.Expense;
            }
            if (ecLedger) { income = ecIncome; expense = ecExpense; }
            int cities = 0, pop = 0, army = 0, maxCities = 0;
            try
            {
                if (k != null)
                {
                    // 【2026-12-10 · 扮演范围】城市 / 上限 / 兵力上限都按范围求和（仅本国时等于原值）。
                    cities = EcScope.Cities(k);
                    maxCities = EcScope.MaxCities(k);
                    army = EcScope.ArmyCap(k);
                    // 【2026-12-09 · P2】人口统一走「Σ getPopulationPeople」（含背景人口，该原版方法已被帝盒改写）。
                    //   kingdom.units.Count 是纯实体，只允许用在「军队/在场单位」格，不当人口。
                    pop = EcScope.Population(k);
                }
            }
            catch (Exception) { }
            // 【2026-12-10 · 帝盒军团】「军队」格原来读 k.countWarriorsMax() —— 那是**兵力上限**，不是军数；
            //   帝盒把征召兵合编成「军」（兵力只是数字、不进 world.armies）之后它更对不上（实机显示「军队 1」）。
            //   现在先读帝盒 CorpsSystem（本国是帝国核心时按整个帝国合计，与帝盒军事页同源），
            //   读得到就用它的军团数，读不到才退回原版口径。
            int ecCorpsCount = 0;
            float ecCorpsStrength = 0f, ecCorpsFull = 0f;
            // 帝国模式下这里合计整个帝国的军团（核心王国读一回，绝不再逐国相加，否则核心会被计两次）。
            bool ecCorps = EcScope.TryCorps(k, out ecCorpsCount, out ecCorpsStrength, out ecCorpsFull);
            if (ecCorps) army = ecCorpsCount;

            // 【2026-12-09 · P0 砍掉假数】「稳定」原来是写死的 "100"。帝盒有逐城 CityStabilitySystem.Effective，
            //   国级口径 = 认领国所有存活城 Effective 的**等权平均**（不加权：帝盒人口本身要先过谓词，
            //   拿它当权重等于再多套一层口径）。帝盒不在场就退回我们自己的 StabilityEngine（仍是我们口径，
            //   但不再是常量）；城市数为 0 显示「—」，0 会被读成「真的零」。
            float stab = 0f;
            bool ecStab = false;
            if (cities > 0)
            {
                // 帝国模式：成员王国国级稳定的等权平均（口径见 EmpireScope.TryStability）。
                ecStab = EcScope.TryStability(k, out stab);
                if (!ecStab)
                {
                    try { stab = EconomyMod.Core.Unrest.StabilityEngine.GetKingdomStability(k != null ? k.id : -1L); }
                    catch (Exception) { stab = 0f; }
                }
            }
            string stabText = cities > 0 ? Mathf.RoundToInt(stab).ToString() : EcDisplay.Dash;
            // 【2026-12-09 · P2】领土从「城市数 × 8」的估算换成真实地块数（Σ city.zones.Count）。
            int tiles = EcScope.Tiles(k);
            // 【2026-12-09 · 帝盒口径】物价改读帝盒 CommodityMarketSystem.PriceLevel（1.0 = 照底价）；
            //   读不到才用我们自己的 M/Y 指数。
            float pricePct = PriceLevel.IndexPercent;
            bool ecPrice = k != null && EcDisplay.TryPriceLevel(k, out pricePct);
            if (ecPrice) pricePct *= 100f;
            else pricePct = PriceLevel.IndexPercent;

            if (_nameText != null) _nameText.text = k != null ? k.name : "未认领";
            if (_subText != null) _subText.text = "第 " + Date.getCurrentYear() + " 年 · " + (k != null && k.king != null ? k.king.getName() : "-");
            if (_moodText != null) _moodText.text = pricePct > 110f ? "物价偏高" : "物价平稳";
            // 【2026-12-10 · 扮演范围】常显一行作用域，玩家不用猜上面的合计是「一国的」还是「整帝国的」。
            if (_scopeText != null)
                _scopeText.text = empire ? UIHelpers.Lf("scope_empire_fmt", EcScope.RealmCount(k)) : UIHelpers.L("scope_local");

            SetCell(0, treasury.ToString("0"), Gold);
            SetCell(1, (income - expense).ToString("0"), Cyan);
            SetCell(2, cities.ToString(), Text);
            SetCell(3, pop.ToString("0"), Text);
            SetCell(4, army.ToString(), Text);
            SetCell(5, stabText, cities > 0 ? Text : Muted);
            SetCell(6, tiles.ToString(), Text);
            SetCell(7, maxCities.ToString(), Muted);

            // 来源标注（标签跟数值一起换，不另开一行）：同一格里说清这个数是谁算的。
            //   【2026-12-10 · 三家只读口径】收支格的标签跟着**实际来源**走（帝盒 / 外交 / 近代 / AW3 / 自算无标签），
            //   其余格仍沿用帝盒那一条 —— 帝盒不在场时它们本来就不带标签。
            string ecTag = UIHelpers.L("ec_src_suffix");
            string incTagKey = LedgerPri.SuffixKey(incSrc);
            string incTag = incTagKey != null ? UIHelpers.L(incTagKey) : string.Empty;
            if (_labels != null)
            {
                if (_labels[1] != null) _labels[1].text = Labels[1] + incTag;
                if (_labels[5] != null) _labels[5].text = Labels[5] + (ecStab ? ecTag : "");
                if (_labels[4] != null) _labels[4].text = Labels[4] + (ecCorps ? ecTag : "");   // 军队格：标明军团数来自帝盒
            }

            if (k != null && _emblemBg != null)
            {
                try
                {
                    var ca = k.getColor();
                    _emblemBg.color = ca.getColorMainSecond();
                    if (_emblemIcon != null) _emblemIcon.color = ca.getColorBanner();
                    var bg = k.getElementBackground();
                    var ic = k.getElementIcon();
                    if (bg != null) _emblemBg.sprite = bg;
                    if (ic != null) _emblemIcon.sprite = ic;
                }
                catch (Exception) { }
            }

            SetBar(0, pricePct / 150f, Mathf.RoundToInt(pricePct) + "%" + (ecPrice ? ecTag : ""),
                pricePct > 120f ? Red : Gold);
            float ratio = income > 1L ? Mathf.Clamp01((float)expense / (float)income) : 0f;
            SetBar(1, ratio, Mathf.RoundToInt(ratio * 100f) + "%" + incTag, expense > income ? Red : Cyan);
            int gmax = 8;
            try { var cfg = UnrestConfig.Instance; if (cfg != null) gmax = Mathf.Max(1, cfg.CaravanGlobalMax); } catch (Exception) { }
            float cf = Mathf.Clamp01((MerchantUnits.LandActive + MerchantUnits.SeaActive) / (float)gmax);
            SetBar(2, cf, (MerchantUnits.LandActive + MerchantUnits.SeaActive) + "/" + gmax, Gold);

            // 一次性诊断：确认数值确实写进去了、尺寸与颜色正常
            if (!_diagOnce && _values != null && _values.Length > 0 && _values[0] != null)
            {
                _diagOnce = true;
                try
                {
                    var rt = _values[0].GetComponent<RectTransform>();
                    Core.RuntimeLog.Log("信息栏调试：v0='" + _values[0].text + "' color=" + _values[0].color
                        + " size=" + rt.sizeDelta + " active=" + _values[0].gameObject.activeInHierarchy
                        + " parentScale=" + _panelRect.localScale);
                }
                catch (Exception) { }
            }
        }

        private void SetCell(int i, string value, Color color)
        {
            if (_values[i] != null) { _values[i].text = value; _values[i].color = color; }
            if (_accents[i] != null) _accents[i].color = color;
        }

        private void SetBar(int i, float v, string label, Color color)
        {
            if (_barFill == null || _barFill[i] == null) return;
            var rt = _barFill[i].GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(150f * Mathf.Clamp01(v), 7f);
            _barFill[i].color = color;
            if (_barPct[i] != null) { _barPct[i].text = label; _barPct[i].color = color; }
        }

        internal static void ExitRoleplay()
        {
            try { NationEngine.Unbind("toast_nation_unbind"); } catch (Exception) { }
            try { CloseIfOpen(); } catch (Exception) { }
            try { CabinetRailWindow.CloseIfOpen(); } catch (Exception) { }
            try { CabinetPaperWindow.CloseIfOpen(); } catch (Exception) { }
        }

        /// <summary>点国徽：把当前扮演的国家设为"选中对象"，原版/托管国家窗口随即打开。</summary>
        private static void OpenKingdomPanel()
        {
            try
            {
                var k = CurrentKingdom();
                if (k == null) { RuntimeLog.Log("[内阁] 点国徽：当前没有可展示的国家"); return; }
                // 【2026-11-30 修真 bug】原版 KingdomWindow 的 meta_object 读的是
                // SelectedMetas.selected_kingdom（KingdomWindow.cs:14）。只调 setNanoObject 不会写这个字段，
                // 窗口就会以 meta_object=null 打开 ⇒ 它内部一堆容器全 NRE（PowerTab/WarManager/KingElement…）。
                // 必须先绑定 SelectedMetas，再弹窗。
                try { SelectedMetas.selected_kingdom = k; } catch (Exception) { }
                try { SelectedObjects.setNanoObject(k); } catch (Exception) { }
                try { ScrollWindow.showWindow("kingdom", false, false); } catch (Exception) { }
                RuntimeLog.Log("[内阁] 点国徽 → 打开国家面板：" + k.name);
            }
            catch (Exception) { }
        }

        private static Kingdom CurrentKingdom()
        {
            try
            {
                long id = NationEngine.NationKingdomId;
                if (id == 0L) return null;
                var list = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var k = list[i];
                    if (k != null && k.id == id) return k;
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}