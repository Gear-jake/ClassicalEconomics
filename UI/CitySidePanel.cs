using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【§6.4】城市侧面板：贴在屏幕**右侧**的自建悬浮窗，展示所选城市的本地市场 / 特产 / 控制力 /
    /// 阶层·税基·财富 / 社会震荡。
    ///
    /// 红线（§5.4）—— 本类是"只读监听"的**无补丁实现**：
    ///   · **零 Harmony**：不给任何原版窗口类打补丁（那正是本会话"城市列表点不动"的根源，见 §3.1）；
    ///   · **零原版窗口引用**：不取原版窗口组件、不改它的子物体/锚点/布局、不加行/按钮；
    ///   · 只做两件事 —— 轮询读 <c>SelectedMetas.selected_city</c>（public 静态字段），
    ///     以及只读地计算数据后画在**我们自己的** Canvas 上；
    ///   · 因此 `tools/Test-NoVanillaWindowTouch.ps1` 的"原版窗口零接触"契约继续成立（并已加断言）。
    ///
    /// 轮询频率 0.25s，且**不可见时一次都不轮询**（隐藏零开销）。
    /// 面板默认"跟随选中城市"，但**不会自己弹出来**：必须由玩家显式打开一次
    /// （工具栏「城市面板」按钮、或内阁「城市」页的按钮），之后切换城市时内容自动跟随。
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
        /// <summary>套用本体窗口皮肤（仍是自建 Canvas 悬浮窗，不注册为 ScrollWindow ⇒ 不暂停游戏）。</summary>
        protected override bool UseVanillaSkin => true;
        protected override float Padding => 16f;
        protected override float TitleFontSize => 14f;
        protected override float TitleLineHeight => 28f;

        private static readonly Color Muted = new Color(0.7f, 0.7f, 0.7f);
        private static readonly Color BtnColor = new Color(0.35f, 0.35f, 0.4f, 0.85f);
        private static readonly Color BtnGood = new Color(0.25f, 0.42f, 0.3f, 0.9f);
        private static readonly Color DividerColor = new Color(0.35f, 0.35f, 0.4f, 0.6f);

        /// <summary>是否跟随"选中的城市"；false = 固定在上次看的那座城。</summary>
        private bool _follow = true;

        /// <summary>上次渲染的目标城市（用于识别"选择变了"）。</summary>
        private City _lastTarget;
        private float _nextPoll;
        private const float PollInterval = 0.25f;

        private readonly PanelText _panelText = new PanelText();

        public bool FollowSelection => _follow;

        /// <summary>打开并进入"跟随选中城市"模式（工具栏按钮 / 内阁城市页按钮的入口）。</summary>
        public void ShowFollowing()
        {
            _follow = true;
            _lastTarget = null;   // 强制下次刷新重算
            Show();
            RefreshNow();
        }

        /// <summary>轮询选中目标：只读，且仅在窗口可见时进行（不可见 = 零开销）。</summary>
        private void Update()
        {
            if (!_visible || _panelRoot == null) return;
            if (_follow)
            {
                if (Time.unscaledTime < _nextPoll) return;
                _nextPoll = Time.unscaledTime + PollInterval;
                City cur = null;
                try
                {
                    var sel = SelectedMetas.selected_city;
                    if (sel != null && sel.data != null && sel.isAlive()) cur = sel;
                }
                catch (System.Exception) { }
                if (!ReferenceEquals(cur, _lastTarget))
                {
                    _lastTarget = cur;
                    RefreshNow();
                }
            }
            else
            {
                // 固定模式：世界换掉 / 城市灭亡时也要清掉旧数据
                bool dead = false;
                try { dead = _lastTarget == null || _lastTarget.data == null || !_lastTarget.isAlive(); }
                catch (System.Exception) { dead = true; }
                if (dead && _lastTarget != null)
                {
                    if (Time.unscaledTime < _nextPoll) return;
                    _nextPoll = Time.unscaledTime + PollInterval;
                    _lastTarget = null;
                    RefreshNow();
                }
            }
        }

        public override void OnWorldUnavailable()
        {
            base.OnWorldUnavailable();
            _lastTarget = null;
        }

        public override void RefreshNow()
        {
            if (_panelRoot == null) return;
            // 整页重建（与内阁同款：先销毁再建，避免残留）
            PerfCounters.AddUiDestroyed(_content.transform.childCount);
            for (int i = _content.transform.childCount - 1; i >= 0; i--)
                Destroy(_content.transform.GetChild(i).gameObject);
            _lines.Clear();

            var cfg = UnrestConfig.Instance;
            if (cfg == null)
            {
                AddLine(UIHelpers.L("city_panel_no_city"), Muted, 12f);
                return;
            }

            var city = _follow ? ResolveFollowTarget() : _lastTarget;
            if (city == null || city.data == null)
            {
                AddLine(UIHelpers.L("city_panel_no_city"), UIStyles.Gold, 13f);
                AddLine(UIHelpers.L("city_panel_hint"), Muted, 11f);
                BuildFollowToggle();
                return;
            }
            if (!_follow) _lastTarget = city;

            Kingdom kingdom = null;
            long kid = 0;
            try { kingdom = GameHelpers.GetKingdomOfCity(city); } catch (System.Exception) { }
            if (kingdom != null && kingdom.data != null) kid = kingdom.data.id;

            int population = 0;
            try { population = city.units != null ? city.units.Count : 0; } catch (System.Exception) { }

            AddLine(UIHelpers.Lf("cabinet_city_hdr", GameHelpers.SafeCityName(city)), UIStyles.Gold, 14f);
            AddLine(UIHelpers.Lf("cabinet_city_owner",
                    kingdom != null ? GameHelpers.SafeKingdomName(kingdom) : UIHelpers.L("cabinet_city_free"),
                    population,
                    UIHelpers.L(_follow ? "cabinet_city_src_selected" : "cabinet_city_src_pinned")),
                Muted, 11f);

            BuildFollowToggle();
            AddDivider(DividerColor);

            // 本地行情
            AddLine(UIHelpers.L("cabinet_city_local"), UIStyles.Gold, 13f);
            _panelText.Clear();
            CityPanelKit.BuildLocalQuote(city, kid, _panelText);
            EmitPanelText(_panelText, 11f);

            // 市场表（与内阁城市页同一份口径与文案）
            AddDivider(DividerColor);
            AddLine(UIHelpers.L("cabinet_city_market"), UIStyles.Gold, 13f);
            _panelText.Clear();
            CityPanelKit.BuildMarketBoard(kid, _panelText);
            EmitPanelText(_panelText, 11f);

            // 控制力 / 税基 / 财富 / 阶层 / 震荡
            AddDivider(DividerColor);
            _panelText.Clear();
            CityPanelKit.BuildControlWealth(city, _panelText);
            CityPanelKit.BuildEstates(city, _panelText);
            CityPanelKit.BuildUnrest(kid, _panelText);
            EmitPanelText(_panelText, 11f);
        }

        /// <summary>只读取"当前选中的城市"；没有就退回本国首都（与内阁城市页同一回退链）。</summary>
        private static City ResolveFollowTarget()
        {
            try
            {
                var sel = SelectedMetas.selected_city;
                if (sel != null && sel.data != null && sel.isAlive()) return sel;
            }
            catch (System.Exception) { }
            try
            {
                var kingdom = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
                if (kingdom != null)
                {
                    var capital = kingdom.capital;
                    if (capital != null && capital.data != null) return capital;
                }
            }
            catch (System.Exception) { }
            return null;
        }

        private void BuildFollowToggle()
        {
            var row = new GameObject("CityPanelFollowRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(_content.transform, false);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = Fs(28f);
            le.flexibleWidth = 1f;
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            _lines.Add(row);

            var btn = UIHelpers.CreateButton(
                UIHelpers.L(_follow ? "city_panel_follow_on" : "city_panel_follow_off"),
                row.transform, Fs(180f), Fs(28f), _gameFont, _follow ? BtnGood : BtnColor, Fs(11f));
            btn.onClick.AddListener(() =>
            {
                _follow = !_follow;
                if (!_follow) { /* 固定：保留当前目标不动 */ }
                _lastTarget = null;
                RefreshNow();
            });
            var ble = btn.gameObject.AddComponent<LayoutElement>();
            ble.preferredWidth = Fs(180f);
            ble.preferredHeight = Fs(28f);
            ble.flexibleWidth = 1f;
        }

        /// <summary>把语义色文本行落到本窗口（配色与内阁城市页共用 <see cref="CityPanelKit.ColorOf"/>）。</summary>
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
