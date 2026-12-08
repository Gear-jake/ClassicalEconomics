using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Treasury = EconomyMod.Core.Treasury;
using Data = EconomyMod.Core.Data;
using Industry = EconomyMod.Core.Industry;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-16 用户要求「城市的细节也做一套」】自绘城市面板：
    /// 与王国面板同一套架构 —— 绝对坐标排版（近代战争 PoliticsWidgets.Place 式）、
    /// 本体 9-slice 皮肤（VanillaSkin）、页面统一 localScale 缩放、原版 Tooltip 悬停、
    /// 选中即独占显示（先 ScrollWindow.hideAllEvent 收掉原版城市窗口）。
    ///
    /// 分区：概览 / 经济 / 人口 / 设施 / 关系。
    /// 数据来源：原版 City 字段 + 我们自己的 CityTreasury / CityEconomy / Factory / StabilityEngine。
    /// </summary>
    public partial class CityPanelWindow : FloatingWindow
    {
        private static CityPanelWindow _instance;
        public static CityPanelWindow Instance { get { return _instance; } }

        private const float NavW = 96f;
        private const float ColGap = 14f;
        private const float RowH = 24f;
        private const float HeadH = 58f;
        private const float TilesH = 46f;

        private static readonly string[] NavKeys = { "cp_tab_overview", "cp_tab_econ", "cp_tab_pop", "cp_tab_build", "cp_tab_rel" };
        private int _tab;

        private long _shownId;
        private long _lastTarget;
        private long _leaderShownId = -1L;   // 城主换人时重建头部头像
        private Image _leaderAvatar;
        private Actor _leaderActor;
        private float _leaderAvatarNext;
        private float _nextPoll;
        private const float PollInterval = 0.25f;
        private int _hideVanillaFrames;
        private float _suppressUntil;   // 「原版」按钮：这段时间内不抢原版窗口
        private float _suppressShowUntil;   // 跳去原版窗口后，这段时间内不要自动弹回来

        private static readonly Color Gold = WideKit.Gold;
        private static readonly Color Cyan = WideKit.Cyan;
        private static readonly Color Value = WideKit.Value;
        private static readonly Color Soft = WideKit.Soft;
        private static readonly Color Muted = WideKit.Muted;
        private static readonly Color NavOn = new Color(0.25f, 0.42f, 0.30f, 0.95f);
        private static readonly Color NavOff = new Color(0.16f, 0.17f, 0.21f, 0.9f);
        private static readonly Color SepColor = WideKit.DividerGold;

        private Transform _page;
        private float _pageW;
        private float _y;
        private float _colX;
        private float _colW;
        private int _colIndex;
        private float[] _colXs;
        private float[] _colYs;
        private float _maxBottom;
        private GameObject _dim;
        private float _lastDiag;

        protected override string WindowName { get { return "EconomyCityPanel"; } }
        protected override float SortingOrder { get { return 10005f; } }
        protected override string TitleKey { get { return "city_panel_title"; } }
        protected override Vector2 AnchorMin { get { return new Vector2(0.5f, 0.5f); } }
        protected override Vector2 AnchorMax { get { return new Vector2(0.5f, 0.5f); } }
        protected override Vector2 Pivot { get { return new Vector2(0.5f, 0.5f); } }
        protected override Vector2 AnchoredPosition { get { return new Vector2(0f, 0f); } }
        protected override Vector2 Size { get { return new Vector2(1020f, 760f); } }
        protected override Color BgColor { get { return new Color(0.10f, 0.11f, 0.14f, 0.98f); } }
        protected override bool UseVanillaSkin { get { return true; } }
        protected override float Padding { get { return 14f; } }
        protected override float TitleFontSize { get { return 15f; } }
        protected override float TitleLineHeight { get { return 30f; } }

        public static void Create()
        {
            // PANEL_DISABLED 2026-11-20 用户要求：暂时停用自定义面板，改走「替换原版面板」方案
            return;

            if (_instance != null) return;
            _instance = CreateWindow<CityPanelWindow>("EconomyCityPanel");
        }

        private void Update()
        {
            // 城主换人 ⇒ 头像必须跟着换（否则头像会一直停在旧城主）
            try
            {
                if (_visible)
                {
                    var cur = SelectedMetas.selected_city;
                    long id = cur != null && cur.leader != null ? cur.leader.getID() : -1L;
                    if (id != _leaderShownId) RefreshNow();
                }
            }
            catch (Exception) { }
            // 头像逐帧刷新（0.08s 一帧，够用又不费）
            try
            {
                if (_visible && _leaderAvatar != null && _leaderActor != null && Time.unscaledTime >= _leaderAvatarNext)
                {
                    _leaderAvatarNext = Time.unscaledTime + 0.08f;
                    var anim = _leaderActor.getSpriteAnimation();
                    var sp = anim != null ? anim.getCurrentGraphics() : null;
                    if (sp != null) _leaderAvatar.sprite = sp;
                }
            }
            catch (Exception) { }
            if (_dim != null && _dim.activeSelf != _visible) _dim.SetActive(_visible);
            if (_visible && ScrollWindow.getCurrentWindow() != null && Time.unscaledTime > _suppressUntil
                && !Core.UIPanelGate.Suppressed) HideVanillaWindows();
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            Sync();
        }

        private void Sync()
        {
            try
            {
                if (_panelRoot == null) return;
                if (!_visible && _dim != null && _dim.activeSelf) _dim.SetActive(false);
                long target = ResolveTargetId();
                if (Time.unscaledTime < _suppressShowUntil) return;
            if (target != _lastTarget)
                {
                    _lastTarget = target;
                    _shownId = target;
                    if (target == 0L) { if (_visible) Hide(); return; }
                    HideVanillaWindows();
                    try { var kp = KingdomPanelWindow.Instance; if (kp != null && kp.IsVisible) kp.Hide(); } catch (Exception) { }
                    Show();
                    _hideVanillaFrames = 3;
                    return;
                }
                if (_hideVanillaFrames > 0) { _hideVanillaFrames--; HideVanillaWindows(); }
                if (target == 0L) { if (_visible) Hide(); return; }
                if (!_visible && ScrollWindow.getCurrentWindow() != null && Time.unscaledTime > _suppressUntil) { HideVanillaWindows(); Show(); _hideVanillaFrames = 3; return; }
                if (_visible) RefreshNow();
            }
            catch (Exception) { }
        }

        private static void HideVanillaWindows()
        {
            try { ScrollWindow.hideAllEvent(false); } catch (Exception) { }
        }

        private static long ResolveTargetId()
        {
            try
            {
                var c = SelectedMetas.selected_city;
                if (c != null && c.data != null) return c.data.id;
            }
            catch (Exception) { }
            return 0L;
        }

        public override void OnWorldUnavailable()
        {
            base.OnWorldUnavailable();
            _shownId = 0L;
            _lastTarget = 0L;
            try { if (_dim != null) { Destroy(_dim); _dim = null; } } catch (Exception) { }
        }

        // ===== 重建 =====

        public override void RefreshNow()
        {
            if (_panelRoot == null) return;
            ClearContent();

            long kid = _shownId != 0L ? _shownId : ResolveTargetId();
            var c = kid != 0L ? FindCity(kid) : null;
            if (c == null)
            {
                AddLine(UIHelpers.L("city_panel_no_city"), Gold, 14f);
                return;
            }

            EnsureDim();

            float canvasW = 0f;
            try { canvasW = _panelRect.rect.width; } catch (Exception) { }
            float uiScale = Mathf.Max(0.5f, Fs(1f));
            float designW = canvasW > 1f ? (canvasW / uiScale) : Size.x;
            _pageW = Mathf.Max(620f, designW - Padding * 2f - 18f);

            var pageGo = new GameObject("CpPage", typeof(RectTransform));
            pageGo.transform.SetParent(_content.transform, false);
            var prt = pageGo.GetComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 1f);
            prt.anchoredPosition = Vector2.zero;
            prt.sizeDelta = new Vector2(_pageW * uiScale, 400f * uiScale);
            pageGo.transform.localScale = Vector3.one * uiScale;
            _lines.Add(pageGo);
            _page = pageGo.transform;

            BuildHeader(c, uiScale);

            float navY = HeadH + TilesH;
            for (int i = 0; i < NavKeys.Length; i++)
            {
                int idx = i;
                MakeButton(_page, UIHelpers.L(NavKeys[i]), i == _tab ? NavOn : NavOff, 0f, navY + i * 32f, NavW, 30f,
                    () => { _tab = idx; RefreshNow(); });
            }

            float contentX = NavW + ColGap;
            BeginColumns(contentX, _pageW - contentX, 3, navY);
            switch (_tab)
            {
                case 1: BuildEconomy(c); break;
                case 2: BuildPopulation(c); break;
                case 3: BuildBuildings(c); break;
                case 4: BuildRelations(c); break;
                default: BuildOverview(c); break;
            }

            float pageH = Mathf.Max(_maxBottom + 16f, navY + NavKeys.Length * 32f + 66f);
            prt.sizeDelta = new Vector2(_pageW * uiScale, pageH * uiScale);
            var ple = pageGo.GetComponent<LayoutElement>();
            if (ple == null) ple = pageGo.AddComponent<LayoutElement>();
            ple.preferredWidth = _pageW * uiScale;
            ple.preferredHeight = pageH * uiScale;
            ple.minHeight = pageH * uiScale;
            ple.flexibleHeight = 0f;
            try
            {
                var crt = _content.GetComponent<RectTransform>();
                if (crt != null && crt.sizeDelta.y < pageH * uiScale) crt.sizeDelta = new Vector2(crt.sizeDelta.x, pageH * uiScale + 24f);
            }
            catch (Exception) { }

            if (Time.unscaledTime - _lastDiag > 5f)
            {
                _lastDiag = Time.unscaledTime;
                Debug.Log(string.Format("[ClassicalEconomics][CpPanel] tab={0} canvasW={1:F0} uiScale={2:F2} pageW={3:F0} pageH={4:F0}",
                    _tab, canvasW, uiScale, _pageW, pageH));
            }
        }

        // ===== 头部 + 六格 =====

        private void BuildHeader(City c, float uiScale)
        {
            Color nameColor = Gold;
            try { if (c.kingdom != null && c.kingdom.getColor() != null) nameColor = c.kingdom.getColor().getColorText(); } catch (Exception) { }

            var shield = MakeImage(_page, 0f, 0f, 46f, 46f, new Color(0.18f, 0.20f, 0.24f, 0.9f));
            try
            {
                var sp = c.kingdom != null ? c.kingdom.getSpriteIcon() : null;
                if (sp == null) sp = SpriteTextureLoader.getSprite("ui/Icons/iconKingdom");   // 兜底，别再显示黑块
                var img = shield.GetComponent<Image>();
                if (sp != null) { img.sprite = sp; img.preserveAspect = true; img.color = Color.white; }   // 【修】底色会染暗精灵
            }
            catch (Exception) { }

            MakeInput(_page, 54f, 0f, 330f, 24f, Safe(() => c.name), 16f, nameColor, (txt) => RenameCity(c, txt));
            Text(_page, 54f, 28f, 340f, 22f, Safe(() => c.kingdom != null ? GameHelpers.SafeKingdomName(c.kingdom) : "-"), 12f, Muted, TextAnchor.MiddleLeft);

            // 城主头像：直接读人物当前帧精灵逐帧刷新（不依赖预置体，也不给它上暗色底，
            // 之前发黑就是因为 MakeImage 的底色把精灵染色了）
            _leaderShownId = c.leader != null ? c.leader.getID() : -1L;
            _leaderActor = c.leader;
            try
            {
                if (c.leader != null)
                {
                    var avGo = MakeImage(_page, 400f, 0f, 44f, 44f, Color.white);
                    _leaderAvatar = avGo.GetComponent<Image>();
                    // 【2026-11-18 修白块】如果人物当前帧精灵拿不到（刚出生/动画未加载），
                    // 就先用国色底 + 名字首字占位，别显示一个纯白方块。
                    try
                    {
                        var kc = c.kingdom != null ? c.kingdom.getColor() : null;
                        if (_leaderAvatar != null) _leaderAvatar.color = kc != null ? kc.getColorMain() : new Color(0.35f, 0.40f, 0.46f, 1f);
                        Text(avGo.transform, 0f, 10f, 44f, 24f, Safe(() => c.leader != null && !string.IsNullOrEmpty(c.leader.getName()) ? c.leader.getName().Substring(0, 1) : "?"),
                            16f, Color.white, TextAnchor.MiddleCenter);
                    }
                    catch (Exception) { }
                    if (_leaderAvatar != null)
                    {
                        _leaderAvatar.preserveAspect = true;
                        _leaderAvatar.raycastTarget = false;
                        var a0 = _leaderActor;
                        try
                        {
                            var anim0 = a0.getSpriteAnimation();
                            var sp0 = anim0 != null ? anim0.getCurrentGraphics() : null;
                            if (sp0 != null) _leaderAvatar.sprite = sp0;
                        }
                        catch (Exception) { }
                    }
                }
                else
                {
                    _leaderAvatar = null;
                    var icoGo = MakeImage(_page, 400f, 0f, 44f, 44f, Color.white);
                    var ico = SpriteTextureLoader.getSprite("ui/Icons/iconCity");
                    var iimg = icoGo.GetComponent<Image>();
                    if (ico != null) { iimg.sprite = ico; iimg.preserveAspect = true; }
                }
            }
            catch (Exception) { }

            Text(_page, 452f, 0f, 250f, 22f, Safe(() => c.leader != null ? c.leader.getName() : "-"), 14f, Value, TextAnchor.MiddleLeft);
            Text(_page, 452f, 24f, 250f, 20f, "城主 · 点击查看", 11f, Muted, TextAnchor.MiddleLeft);
            if (c.leader != null)
            {
                // 【2026-11-18】热区扩到头像 + 名字整块
                var hit = MakeImage(_page, 396f, 0f, 312f, 46f, new Color(1f, 1f, 1f, 0.02f));
                var hitImg = hit.GetComponent<Image>();
                if (hitImg != null) hitImg.raycastTarget = true;   // 【修】默认关着，点了没反应
                var btn = hit.AddComponent<Button>();
                btn.targetGraphic = hit.GetComponent<Image>();
                var leader = c.leader;
                btn.onClick.AddListener(() => { try { JumpActor(leader); } catch (Exception) { } });
                ObjTip(hit, c.leader, "unit");
            }
            // 逃生舱：任何原版功能都必须还能用 —— 一键切回原版城市窗口
            MakeButton(_page, "原版窗口", new Color(0.24f, 0.27f, 0.32f, 0.95f), _pageW - 96f, 0f, 88f, 26f, () =>
            {
                _suppressUntil = Time.unscaledTime + 6f;
                Hide();
                try { ScrollWindow.showWindow("city"); } catch (Exception) { }
            });

            // 六格
            float y = HeadH + 2f;
            float w = _pageW / 6f;
            string[] names = { "人口", "兵", "食物", "领土", "城库", "税率" };
            string[] vals =
            {
                Safe(() => c.getPopulationPeople().ToString()),
                Safe(() => c.countWarriors().ToString()),
                Safe(() => c.getTotalFood().ToString("0")),
                Safe(() => (c.zones != null ? c.zones.Count : 0).ToString()),
                Safe(() => Treasury.CityTreasury.Get(c).ToString("0")),
                Safe(() => (Data.CityEconomy.TaxRateOf(c, (int)Core.Estates.EstateSet.Merchant, c.kingdom) * 100f).ToString("F0") + "%")
            };
            string[] icons = { "ui/Icons/iconPopulation", "ui/Icons/iconArmy", "ui/Icons/iconResPie", "ui/Icons/iconVillages", "ui/Icons/iconResGold", "ui/Icons/iconMoney" };
            string[] tips = { "城市人口", "驻军单位数", "食物储备", "控制地块数", "城市金库", "市民税率" };
            for (int i = 0; i < 6; i++)
            {
                var cell = MakeImage(_page, i * w, y, w - 5f, 40f, new Color(0.14f, 0.16f, 0.19f, 0.9f));
                try { ApplyVanillaSprite(cell.GetComponent<Image>(), VanillaSkin.InnerSprite); } catch (Exception) { }
                Text(cell.transform, 0f, 2f, w - 6f, 16f, names[i], 11f, Muted, TextAnchor.MiddleCenter);
                Text(cell.transform, 0f, 18f, w - 6f, 22f, vals[i], 18f, Value, TextAnchor.MiddleCenter);
                Tip(cell, names[i], tips[i]);
                try
                {
                    var icoGo = new GameObject("CpTileIcon", typeof(RectTransform), typeof(Image));
                    icoGo.transform.SetParent(cell.transform, false);
                    var irt = icoGo.GetComponent<RectTransform>();
                    irt.anchorMin = irt.anchorMax = new Vector2(0f, 0.5f);
                    irt.pivot = new Vector2(0f, 0.5f);
                    irt.anchoredPosition = new Vector2(6f, 0f);
                    irt.sizeDelta = new Vector2(22f, 22f);
                    var sp = SpriteTextureLoader.getSprite(icons[i]);
                    var iimg = icoGo.GetComponent<Image>();
                    if (sp != null) { iimg.sprite = sp; iimg.preserveAspect = true; iimg.raycastTarget = false; }
                    else iimg.enabled = false;
                }
                catch (Exception) { }
            }
        }

        // ===== 分区 =====

        private void BuildOverview(City c)
        {
            Header(UIHelpers.L("cp_tab_overview"));
            // 【2026-11-16 用户要求】这些行都要能跳转
            LinkRow("所属王国", Safe(() => c.kingdom != null ? GameHelpers.SafeKingdomName(c.kingdom) : "-"),
                () => JumpKingdom(c), c.kingdom, "kingdom");
            LinkRow("是否首都", Safe(() => c.kingdom != null && c.kingdom.capital == c ? "是" : "否"),
                () => JumpCapital(c), c.kingdom != null ? c.kingdom.capital : null, "city");
            Row("人口", Safe(() => c.getPopulationPeople().ToString("0")));
            LinkRow("驻军", Safe(() => c.countWarriors() + " 兵" + (c.army != null ? " · 军 " + c.army.data.id : "")),
                () => JumpArmy(c), c.army, "army");
            LinkRow("文化", Safe(() => c.kingdom != null && c.kingdom.culture != null ? c.kingdom.culture.name : "-"),
                () => JumpCulture(c), c.kingdom != null ? c.kingdom.culture : null, "culture");
            LinkRow("宗教", Safe(() => c.kingdom != null && c.kingdom.religion != null ? c.kingdom.religion.name : "-"),
                () => JumpReligion(c), c.kingdom != null ? c.kingdom.religion : null, "religion");

            UseColumn(1);
            Header("经济概况");
            Row("城库", Treasury.CityTreasury.Get(c).ToString("0") + " 金", Gold);
            Row("特产", Safe(() => SpecialtyName(c)), Cyan);
            Row("库存", Safe(() => Data.CityEconomy.Of(c).SpecialtyStock.ToString("0")));
            Row("食物", Safe(() => c.getTotalFood().ToString("0")));
            Row("税基加成", Safe(() => (Industry.Factory.TaxBaseBonusOf(c) * 100f).ToString("F1") + "%"));

            UseColumn(2);
            Header("稳定与民怨");
            // 【C3 2026-11-19】稳定系统已实装：真实计算值（王国稳定 ± 本城控制力偏差）
            int cityStab = 100;
            try { cityStab = Core.Unrest.StabilityEngine.GetCityStability(c); } catch (Exception) { }
            Row("城市稳定", cityStab + " / 100", cityStab >= 70 ? Cyan : (cityStab >= 40 ? WideKit.Orange : WideKit.Red));
            Row("控制力", Safe(() => (Core.Control.ControlEngine.ControlOf(c) * 100f).ToString("F0") + "%"), Core.Control.ControlEngine.ControlOf(c) >= 0.5f ? Cyan : WideKit.Orange);
            Row("领土", Safe(() => (c.zones != null ? c.zones.Count : 0) + " 格"));
            Row("工厂", FactoryCount(c) + " 座");
            Row("港口", PortsOf(c) > 0 ? "有" : "无", PortsOf(c) > 0 ? Cyan : Muted);
            Row("年海运收益", SeaIncomeOf(c).ToString("0") + " 金", Gold);
        }









        /// <summary>原生滑动条（不用 SliderExtended）：四阶层税率用。</summary>
        private Slider MakeSlider(Transform parent, float x, float y, float w, float h, float min, float max, float value,
            UnityEngine.Events.UnityAction<float> onChange)
        {
            var go = new GameObject("CpSlider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            Place(go, x, y, w, h);
            var slider = go.GetComponent<Slider>();

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(go.transform, false);
            var brt = bgGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0.28f); brt.anchorMax = new Vector2(1f, 0.72f);
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            var bimg = bgGo.GetComponent<Image>();
            bimg.color = new Color(0f, 0f, 0f, 0.5f);
            bimg.raycastTarget = false;

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            var fart = fillArea.GetComponent<RectTransform>();
            fart.anchorMin = new Vector2(0f, 0.28f); fart.anchorMax = new Vector2(1f, 0.72f);
            fart.offsetMin = Vector2.zero; fart.offsetMax = Vector2.zero;
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(fillArea.transform, false);
            var frt = fill.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero; frt.anchorMax = new Vector2(1f, 1f);
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            var fimg = fill.GetComponent<Image>();
            fimg.color = new Color(0.50f, 0.85f, 0.92f, 0.9f);
            fimg.raycastTarget = false;

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            var hart = handleArea.GetComponent<RectTransform>();
            hart.anchorMin = Vector2.zero; hart.anchorMax = Vector2.one;
            hart.offsetMin = new Vector2(6f, 0f); hart.offsetMax = new Vector2(-6f, 0f);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(handleArea.transform, false);
            var hrt = handle.GetComponent<RectTransform>();
            hrt.sizeDelta = new Vector2(12f, 0f);
            var himg = handle.GetComponent<Image>();
            himg.color = new Color(0.95f, 0.93f, 0.89f, 1f);

            slider.fillRect = frt;
            slider.handleRect = hrt;
            slider.targetGraphic = himg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = false;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(onChange);
            return slider;
        }

        /// <summary>一行税率：标签 + 滑动条 + 百分比（拖动即写库，不重建面板）。</summary>
        private void TaxRow(City c, int estate, string label)
        {
            float cur = 0f;
            try { cur = Data.CityEconomy.TaxRateOf(c, estate, c.kingdom); } catch (Exception) { }
            Text(_page, _colX, _y, 52f, RowH, label, 14f, Soft, TextAnchor.MiddleLeft);
            var valGo = Text(_page, _colX + _colW - 54f, _y, 54f, RowH, (cur * 100f).ToString("F0") + "%", 14f, Value, TextAnchor.MiddleRight);
            var vt = valGo.GetComponent<Text>();
            int ee = estate;
            MakeSlider(_page, _colX + 56f, _y + 7f, _colW - 116f, 12f, 0f, 0.6f, cur, (v) =>
            {
                try { Data.CityEconomy.SetTaxRate(c, ee, Data.CityEconomy.ClampTaxRate(v)); } catch (Exception) { }
                try { if (vt != null) vt.text = (v * 100f).ToString("F0") + "%"; } catch (Exception) { }
            });
            _y += RowH + 8f;
            AdvanceBottom();
        }

        // ===== 数据 =====

        // ===== 跳转（打开原版窗口前先压制自动收起 6 秒）=====

        private void Suppress() { _suppressUntil = Time.unscaledTime + 8f; _suppressShowUntil = Time.unscaledTime + 8f; Core.UIPanelGate.Suppress(8f); }

        /// <summary>打开原版人物窗口（原版入口 = ActionLibrary.openUnitWindow）。</summary>
        /// <summary>打开原版人物窗口：原版入口优先，失败走 SelectedUnit 手工路径（与王国面板保持一致）。</summary>
        private void JumpActor(Actor a)
        {
            if (a == null) return;
            Suppress();
            try { Hide(); } catch (Exception) { }
            try
            {
                ActionLibrary.openUnitWindow(a);
                Debug.Log("[ClassicalEconomics] 人物跳转：已打开 " + (a.getName() ?? "?"));
                return;
            }
            catch (Exception e1)
            {
                Debug.LogWarning("[ClassicalEconomics] openUnitWindow 失败，走手工路径: " + e1.Message);
            }
            try
            {
                SelectedUnit.select(a);
                ScrollWindow.showWindow("unit", pSkipAnimation: true);
            }
            catch (Exception e2)
            {
                Debug.LogWarning("[ClassicalEconomics] 人物跳转失败: " + e2.Message);
            }
        }

        private void JumpKingdom(City c)
        {
            try
            {
                if (c == null || c.kingdom == null) return;
                SelectedMetas.selected_kingdom = c.kingdom;   // 王国面板会接管并收起本面板
            }
            catch (Exception) { }
        }

        private void JumpCapital(City c)
        {
            try
            {
                if (c == null || c.kingdom == null) return;
                var cap = c.kingdom.capital;
                if (cap != null && cap != c) SelectedMetas.selected_city = cap;
                else SelectedMetas.selected_kingdom = c.kingdom;
            }
            catch (Exception) { }
        }

        private void JumpArmy(City c)
        {
            try
            {
                if (c == null || c.army == null) return;
                Suppress();
                SelectedMetas.selected_army = c.army;
                ScrollWindow.showWindow("army");
            }
            catch (Exception) { }
        }

        private void JumpCulture(City c)
        {
            try
            {
                if (c == null || c.kingdom == null || c.kingdom.culture == null) return;
                Suppress();
                SelectedMetas.selected_culture = c.kingdom.culture;
                ScrollWindow.showWindow("culture");
            }
            catch (Exception) { }
        }

        private void JumpReligion(City c)
        {
            try
            {
                if (c == null || c.kingdom == null || c.kingdom.religion == null) return;
                Suppress();
                SelectedMetas.selected_religion = c.kingdom.religion;
                ScrollWindow.showWindow("religion");
            }
            catch (Exception) { }
        }

        private static City FindCity(long id)
        {
            try
            {
                var all = World.world != null && World.world.cities != null ? World.world.cities.list : null;
                if (all != null)
                    for (int i = 0; i < all.Count; i++)
                    {
                        var c = all[i];
                        if (c != null && c.data != null && c.data.id == id) return c;
                    }
            }
            catch (Exception) { }
            return null;
        }

        private static string SpecialtyName(City c)
        {
            try
            {
                var def = Core.Market.SpecialtyCatalog.Lookup(Data.CityEconomy.GetSpecialty(c));
                return def != null ? UIHelpers.L(def.NameKey) : "-";
            }
            catch (Exception) { return "-"; }
        }

        /// <summary>本城藏书数（原版 City.countBooks）。</summary>
        private static int BookCount(City c)
        {
            try { return c != null ? c.countBooks() : 0; } catch (Exception) { return 0; }
        }

        /// <summary>本城书位总数（带 book_slots 的建筑累加：library=5 / 另一类=3）。</summary>
        private static int BookSlots(City c)
        {
            int n = 0;
            try
            {
                if (c == null || c.buildings == null) return 0;
                for (int i = 0; i < c.buildings.Count; i++)
                {
                    var bd = c.buildings[i];
                    if (bd == null || bd.asset == null) continue;
                    n += Math.Max(0, bd.asset.book_slots);
                }
            }
            catch (Exception) { }
            return n;
        }

        /// <summary>该城是否有港口（原版建筑类型 type_docks，两级港口都算）。</summary>
        private static int PortsOf(City c)
        {
            try
            {
                var dict = c != null ? c.buildings_dict_type : null;
                if (dict == null) return 0;
                List<Building> list;
                if (dict.TryGetValue("type_docks", out list) && list != null) return list.Count;
            }
            catch (Exception) { }
            return 0;
        }

        /// <summary>该城年海运收益（与 SeaTrade 同口径：只有港口城才计）。</summary>
        private static long SeaIncomeOf(City c)
        {
            try
            {
                if (PortsOf(c) <= 0) return 0L;
                var cfg = Models.UnrestConfig.Instance;
                if (cfg == null || !cfg.SeaTradeEnabled) return 0L;
                float bonus = 1f;
                try { if (c.kingdom != null) bonus = 0f; } catch (Exception) { }
                if (bonus <= 0f) bonus = 1f;
                return (long)Math.Round(Math.Max(1, cfg.SeaTradeRouteIncome) * bonus);
            }
            catch (Exception) { return 0L; }
        }

        private static int FactoryCount(City c)
        {
            int n = 0;
            foreach (Industry.FactoryKind k in Enum.GetValues(typeof(Industry.FactoryKind)))
            {
                try { if (Industry.Factory.Has(c, k)) n++; } catch (Exception) { }
            }
            return n;
        }

        private static void ShiftTax(City c, float delta)
        {
            try
            {
                for (int e = 0; e < 4; e++)
                {
                    float rate = Data.CityEconomy.TaxRateOf(c, e, c.kingdom);
                    Data.CityEconomy.SetTaxRate(c, e, Data.CityEconomy.ClampTaxRate(rate + delta));
                }
            }
            catch (Exception) { }
        }

        private void TryBuild(City c, Industry.FactoryKind kind)
        {
            try { Industry.Factory.Build(c, kind); } catch (Exception) { }
            RefreshNow();
        }

        private static void RenameCity(City c, string input)
        {
            try
            {
                if (c == null || string.IsNullOrWhiteSpace(input)) return;
                string name = input.Trim();
                if (name == c.name) return;
                c.data.custom_name = true;
                c.setName(name);
            }
            catch (Exception) { }
        }

        // ===== 排版 =====

        private void BeginColumns(float x, float width, int count, float top)
        {
            _colXs = new float[count];
            _colYs = new float[count];
            float colW = (width - ColGap * (count - 1)) / count;
            for (int i = 0; i < count; i++) { _colXs[i] = x + i * (colW + ColGap); _colYs[i] = top; }
            _colW = colW;
            _colIndex = 0;
            _colX = _colXs[0];
            _y = _colYs[0];
            _maxBottom = top;
        }

        private void UseColumn(int index)
        {
            if (_colXs == null || index < 0 || index >= _colXs.Length) return;
            _colIndex = index;
            _colX = _colXs[index];
            _y = _colYs != null && index < _colYs.Length ? _colYs[index] : HeadH + TilesH;
        }

        private void Header(string text)
        {
            Text(_page, _colX, _y, _colW, 24f, text, 15f, Gold, TextAnchor.MiddleLeft);
            _y += 26f;
            AdvanceBottom();
        }

        private void Row(string label, string value, Color? valueColor = null, string iconPath = null)
        {
            float dx = 0f;
            if (!string.IsNullOrEmpty(iconPath))
            {
                try
                {
                    var sp = SpriteTextureLoader.getSprite(iconPath);
                    if (sp != null)
                    {
                        var ico = MakeImage(_page, _colX, _y + 3f, 18f, 18f, Color.white);
                        var img = ico.GetComponent<Image>();
                        img.sprite = sp; img.preserveAspect = true; img.raycastTarget = false;
                        dx = 22f;
                    }
                }
                catch (Exception) { }
            }
            // 【P1 修复】数值列不再裸压字：先按可用宽度缩字号，仍放不下就截断加省略号，
            // 并挂 preferredWidth 做宽度兜底（与 KingdomPanelWindow.FitValue 同口径）。
            // 【文本统一】一行两段走 TextLayout.PairRowAt：锚点分列 + 数值列定宽，
            // 标签右边界 = 数值列左边界 − 8px ⇒ 长数值只会缩字/截断，压不到标签上。
            float valueW = Mathf.Max(24f, _colW * 0.48f);
            TextLayout.PairRowAt((RectTransform)_page, _colX + dx, _y, _colW - dx, RowH, label, value,
                CpFont(), 14f, 14f, Soft, valueColor ?? Value, valueW);
            _y += RowH;
            AdvanceBottom();
        }

        private void LinkRow(string label, string value, Action onClick, object obj = null, string kind = null)
        {
            var hit = MakeImage(_page, _colX, _y, _colW, RowH, new Color(1f, 1f, 1f, 0.02f));
            // 【修·关键】MakeImage 默认 raycastTarget=false ⇒ 可跳转行之前全部点不动
            var hitImg = hit.GetComponent<Image>();
            if (hitImg != null) hitImg.raycastTarget = true;
            var btn = hit.AddComponent<Button>();
            btn.targetGraphic = hitImg;
            btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
            // 【P1 修复】可跳转行同上：青色值列压字时玩家分不清点的是哪一行 → 同一套缩字号 + 省略号 + 宽度兜底。
            // 【文本统一】可跳转行与 Row 同口径（青色数值同样缩字/截断）。
            float linkValueW = Mathf.Max(24f, _colW * 0.48f);
            TextLayout.PairRowAt((RectTransform)_page, _colX, _y, _colW, RowH, label, value,
                CpFont(), 14f, 14f, Soft, Cyan, linkValueW);
            if (obj != null && !string.IsNullOrEmpty(kind)) ObjTip(hit, obj, kind);
            _y += RowH;
            AdvanceBottom();
        }

        /// <summary>数值列自适应（与 KingdomPanelWindow.FitValue 同口径，按本页 14 号基准换算）：
        /// 先用 14 号；放不下换 11.5 号；仍然放不下按估算字数截断加省略号 —— 宁可省略也不压到左边标签上。</summary>
        private static string FitValue(string value, float width, out float size)
        {
            size = 14f;
            if (string.IsNullOrEmpty(value)) return "-";
            int room = Mathf.Max(3, Mathf.FloorToInt(width / 13.5f));
            if (value.Length <= room) return value;
            size = 11.5f;
            room = Mathf.Max(3, Mathf.FloorToInt(width / 11f));
            if (value.Length <= room) return value;
            return value.Substring(0, Mathf.Max(1, room - 1)) + "…";
        }

        /// <summary>给绝对定位的文本挂一层宽度兜底：本页没有布局组，preferredWidth 不改现排布；
        /// 但一旦外层接 LayoutGroup / ContentSizeFitter（或以后有人照抄），宽度就有下界，不会无限外扩。</summary>
        private static void SetPreferredWidth(GameObject go, float width)
        {
            try
            {
                if (go == null) return;
                var le = go.GetComponent<LayoutElement>();
                if (le == null) le = go.AddComponent<LayoutElement>();
                le.preferredWidth = width;
                le.minWidth = Mathf.Min(width, 40f);
                le.flexibleWidth = 0f;
            }
            catch (Exception) { }
        }

        private void Lines(string text)
        {
            Text(_page, _colX, _y, _colW, 20f, text, 12f, Muted, TextAnchor.UpperLeft);
            _y += 20f;
            AdvanceBottom();
        }

        private void Sep()
        {
            MakeImage(_page, _colX, _y + 3f, _colW, 1f, SepColor);
            _y += 8f;
            AdvanceBottom();
        }

        private void AdvanceBottom()
        {
            if (_colYs != null && _colIndex >= 0 && _colIndex < _colYs.Length) _colYs[_colIndex] = _y;
            if (_y > _maxBottom) _maxBottom = _y;
        }

        private void EnsureDim()
        {
            try
            {
                if (_dim == null)
                {
                    // 复用上一次留下的暗层（它在 Canvas 根上，不随 ClearContent 回收；
                    // 之前每次 Refresh 都把引用丢成 null ⇒ 旧暗层永远 active，全屏一直发黑）
                    var existing = transform.Find("CpDim");
                    if (existing != null) { _dim = existing.gameObject; _dim.SetActive(true); return; }
                    var go = new GameObject("CpDim", typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(transform, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
                    var img = go.GetComponent<Image>();
                    img.color = new Color(0f, 0f, 0f, 0.32f);
                    img.raycastTarget = false;
                    go.transform.SetSiblingIndex(0);
                    _dim = go;
                }
                _dim.SetActive(true);
            }
            catch (Exception) { }
        }

        /// <summary>套本体 9-slice 精灵（皮肤唯一来源 VanillaSkin）。</summary>
        private static void ApplyVanillaSprite(Image img, Sprite sp)
        {
            if (img == null || sp == null) return;
            img.sprite = sp;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = WideKit.VanillaBorderMultiplier;
            img.color = Color.white;
        }

        private void Place(GameObject go, float x, float y, float w, float h)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private GameObject MakeImage(Transform parent, float x, float y, float w, float h, Color color)
        {
            var go = new GameObject("CpImg", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            Place(go, x, y, w, h);
            return go;
        }

        private GameObject Text(Transform parent, float x, float y, float w, float h, string text, float size, Color color, TextAnchor anchor)
        {
            var go = new GameObject("CpText", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.fontSize = Mathf.RoundToInt(size);
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            try { t.font = LocalizedTextManager.current_font; } catch (Exception) { }
            Place(go, x, y, w, h);
            // 【文本统一】绝对定位文本一律按设计宽收口：缩字 → 截断加省略号，画不出自己的矩形。
            try { TextLayout.FitSingle(t, Fs(w)); } catch (Exception) { }
            return go;
        }

        /// <summary>当前本地化字体（取不到就交给 Text 用默认字体，绝不抛）。</summary>
        private static Font CpFont()
        {
            try { return LocalizedTextManager.current_font; } catch (Exception) { return null; }
        }

        private GameObject MakeButton(Transform parent, string label, Color bg, float x, float y, float w, float h, Action onClick)
        {
            var go = new GameObject("CpBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var bimg = go.GetComponent<Image>();
            bimg.color = bg;
            try
            {
                if (bg == NavOn) ApplyVanillaSprite(bimg, VanillaSkin.TabOnSprite);
                else if (bg == NavOff) ApplyVanillaSprite(bimg, VanillaSkin.TabOffSprite);
                else ApplyVanillaSprite(bimg, VanillaSkin.ButtonSprite);
            }
            catch (Exception) { }
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bimg;
            btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
            Place(go, x, y, w, h);
            Text(go.transform, 8f, 0f, w - 10f, h, label, 13f, new Color(0.92f, 0.93f, 0.95f), TextAnchor.MiddleLeft);
            return go;
        }

        private GameObject MakeInput(Transform parent, float x, float y, float w, float h, string value, float size, Color color, Action<string> onEnd)
        {
            var go = new GameObject("CpInput", typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var iimg = go.GetComponent<Image>();
            iimg.color = new Color(0f, 0f, 0f, 0.35f);
            try { ApplyVanillaSprite(iimg, VanillaSkin.InnerSprite); } catch (Exception) { }
            Place(go, x, y, w, h);

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            var t = textGo.GetComponent<Text>();
            t.supportRichText = false;
            t.color = color;
            t.fontSize = Mathf.RoundToInt(size);
            t.alignment = TextAnchor.MiddleLeft;
            try { t.font = LocalizedTextManager.current_font; } catch (Exception) { }
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 1f); trt.offsetMax = new Vector2(-6f, -1f);

            var input = go.GetComponent<InputField>();
            input.targetGraphic = iimg;
            input.textComponent = t;
            input.lineType = InputField.LineType.SingleLine;
            input.text = value ?? "";
            input.onEndEdit.AddListener(s => { try { onEnd(s); } catch (Exception) { } RefreshNow(); });
            return go;
        }

        private static void Tip(GameObject go, string title, string body)
        {
            if (go == null) return;
            try
            {
                KingdomPanelWindow.EnsureHintAssetPublic();
                var hint = go.GetComponent<CeHint>();
                if (hint == null) hint = go.AddComponent<CeHint>();
                hint.Title = title;
                hint.Body = body;
                var g = go.GetComponent<Graphic>();
                if (g == null) g = go.GetComponentInChildren<Graphic>();
                if (g != null) g.raycastTarget = true;
            }
            catch (Exception) { }
        }

        private static void ObjTip(GameObject go, object obj, string kind)
        {
            if (go == null || obj == null || string.IsNullOrEmpty(kind)) return;
            try
            {
                var hint = go.GetComponent<CeObjHint>();
                if (hint == null) hint = go.AddComponent<CeObjHint>();
                hint.Target = obj;
                hint.Kind = kind;
                var g = go.GetComponent<Graphic>();
                if (g != null) g.raycastTarget = true;
            }
            catch (Exception) { }
        }

        private static string Safe(Func<string> f)
        {
            try { return f(); } catch (Exception) { return "-"; }
        }
    }
}
