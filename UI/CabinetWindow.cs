// 【已停用 2026-12-07】本类已停用（EconomyUI 不再 Create），改动仅供历史参考，功能以 CabinetPaperWindow 为准
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Nation;
using EconomyMod.Models;
using EconomyMod.Services;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 内阁面板（中央银行家）：玩家认领国家的治理台。
    /// RulerBox 式枢纽-页面布局：顶部 Tab 切换 4 个页面——财税 / 政策 / 法令·建设 / 外交，
    /// 每个页面获得整幅内容宽度（不再挤在一个小页里）；窗口 600×760。
    /// 未认领时显示国家列表（认领页）。
    /// </summary>
    public partial class CabinetWindow : FloatingWindow
    {
        private static CabinetWindow _instance;
        public static CabinetWindow Instance => _instance;

        public static void Create()
        {
            if (_instance != null) return;
            _instance = CreateWindow<CabinetWindow>("EconomyCabinet");
        }

        protected override string WindowName => "EconomyCabinet";
        protected override float SortingOrder => 10003f;
        protected override string TitleKey => "cabinet_title";
        protected override Vector2 AnchorMin => new Vector2(0.5f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(0.5f, 0.5f);
        protected override Vector2 Pivot => new Vector2(0.5f, 0.5f);
        protected override Vector2 AnchoredPosition => new Vector2(560f, 0f);
        protected override Vector2 Size => new Vector2(600f, 760f);
        protected override Color BgColor => new Color(0.12f, 0.13f, 0.16f, 0.97f);
        /// <summary>【W2】套用本体窗口皮肤（不注册为 ScrollWindow，游戏不暂停）。</summary>
        protected override bool UseVanillaSkin => true;

        private enum CabinetPage { Finance = 0, Policy, Decree, Diplomacy, EconomyLine, Tech }
        // 【2026-11-26】科技页随科技树整块移除（与其他模组冲突），页签 6 → 5
        private const int PageCount = 5;
        private static readonly string[] PageKeys = { "cabinet_tab_finance", "cabinet_tab_policy", "cabinet_tab_decree", "cabinet_tab_diplomacy", "cabinet_tab_economyline" };

        /// <summary>「退出国家扮演」两步确认：首次点击进入待确认态（避免误触清空金库）。</summary>
        private bool _leaveArmed;

        private static readonly Color Muted = new Color(0.7f, 0.7f, 0.7f);
        private static readonly Color DividerColor = new Color(0.35f, 0.35f, 0.4f, 0.6f);
        private static readonly Color BtnColor = new Color(0.35f, 0.35f, 0.4f, 0.85f);
        private static readonly Color BtnGood = new Color(0.25f, 0.42f, 0.3f, 0.9f);
        private static readonly Color BtnBad = new Color(0.45f, 0.28f, 0.28f, 0.9f);
        private static readonly Color TabOn = new Color(0.25f, 0.42f, 0.3f, 0.95f);
        private static readonly Color TabOff = new Color(0.28f, 0.29f, 0.34f, 0.9f);
        /// <summary>被外部模组接管而不可进入的页签底色（外交大修在场时的「外交」）。</summary>
        private static readonly Color TabDisabled = new Color(0.2f, 0.2f, 0.22f, 0.8f);

        private RectTransform _contentRect;
        private Button[] _tabButtons = new Button[PageCount];
        private readonly GameObject[] _pages = new GameObject[PageCount];
        private readonly List<GameObject>[] _pageLines = new List<GameObject>[PageCount];
        private CabinetPage _page = CabinetPage.Finance;
        private long _dipTargetId;   // 外交页：右侧操作区当前选中的国家（0 = 未选）
        private long _dipWarArmedId;  // 外交页：宣战二次确认的目标国（0 = 未待确认）
        private string _dipSearch = "";   // 外交页：搜索框内容（整页重建后仍保留）
        private bool _refreshing;  // 重入保护：年度刷新恰逢按钮触发时防止双重 Destroy

        private List<GameObject> CurLines => _pageLines[(int)_page];
        private GameObject CurPage => _pages[(int)_page];

        protected override void BuildPanel()
        {
            var canvas = GetComponent<Canvas>();
            UIHelpers.SetupCanvas(canvas, SortingOrder);

            _panelRect = UIHelpers.CreatePanelRoot(transform, WindowName + "Panel",
                AnchorMin, AnchorMax, Pivot, AnchoredPosition, Size, BgColor);
            _panelRoot = _panelRect.gameObject;

            UIHelpers.CreateDragArea(_panelRect, _panelRect, Padding + 36);
            // 【2-A】标题字号/行高必须过 Fs()：原先这里裸传 TitleFontSize/TitleLineHeight，
            // 与基类 FloatingWindow.cs:241 的 Fs(TitleFontSize) 不一致 ⇒ ui_scale 一放大，
            // 内阁窗标题不跟着放大（相对其它窗口偏小）。
            _titleText = UIHelpers.CreateWindowTitle(_panelRect, UIHelpers.L(TitleKey), _gameFont,
                UIStyles.Gold, Fs(TitleFontSize), Padding, Fs(TitleLineHeight));
            UIHelpers.CreateResizeHandles(_panelRect, OnPanelResized);
            UIHelpers.CreateCloseButton(_panelRect, _gameFont, Hide);

            // Tab 栏（RulerBox 式页面切换）
            var tabBar = new GameObject("CabinetTabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabBar.transform.SetParent(_panelRoot.transform, false);
            var tabRt = tabBar.GetComponent<RectTransform>();
            tabRt.anchorMin = new Vector2(0, 1); tabRt.anchorMax = new Vector2(1, 1);
            tabRt.pivot = new Vector2(0.5f, 1f);
            // 【W2】本体皮肤下需避让厚边框，否则页签会压在边框上（实机反馈"按钮偏上，出框了"）
            tabRt.anchoredPosition = new Vector2(0, -BelowTitleOffset);
            tabRt.sizeDelta = new Vector2(-Padding * 2, Fs(30f));
            var hlg = tabBar.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4; hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true; hlg.childControlHeight = true;

            for (int i = 0; i < PageCount; i++)
            {
                int page = i;
                var btn = UIHelpers.CreateButton(UIHelpers.L(PageKeys[i]), tabBar.transform, -1, Fs(28f), _gameFont, TabOff, Fs(12f));
                // 【纠正一 2026-12-07】外交大修在场时外交页签置灰且不可点：两套外交界面不能并存
                if (page == (int)CabinetPage.Diplomacy && Core.Compat.ModFlags.Diplomacy)
                {
                    btn.interactable = false;
                    var tabImg = btn.GetComponent<Image>();
                    if (tabImg != null) tabImg.color = TabDisabled;
                    var tabLabel = btn.GetComponentInChildren<Text>();
                    if (tabLabel != null) tabLabel.color = Muted;
                }
                btn.onClick.AddListener(() => SwitchPage((CabinetPage)page));
                _tabButtons[i] = btn;
            }

            // 页签下方一行说明：仅外交大修接管时有；下面的内容区整体让开它的高度，免得压住第一行
            float noteH = 0f;
            if (Core.Compat.ModFlags.Diplomacy)
            {
                noteH = Fs(16f);
                var note = UIHelpers.CreateText(UIHelpers.L("cabinet_dip_taken_over"), _panelRect, Fs(11f), Muted, _gameFont, noteH);
                var nrt = note.GetComponent<RectTransform>();
                nrt.anchorMin = new Vector2(0f, 1f);
                nrt.anchorMax = new Vector2(1f, 1f);
                nrt.pivot = new Vector2(0.5f, 1f);
                nrt.sizeDelta = new Vector2(-Padding * 2f, noteH);
                nrt.anchoredPosition = new Vector2(0f, -(BelowTitleOffset + Fs(30f) + 2f));
            }

            // 滚动内容区（页面容器挂这里）
            var scrollGo = UIHelpers.CreateScrollContent(_panelRect, Padding,
                BelowTitleOffset + Fs(30f) + 6f + (noteH > 0f ? noteH + 2f : 0f), false, SkinBottomInset);
            _content = scrollGo.gameObject;
            _contentRect = scrollGo;

            // 4 个页面容器（SetActive 切换）
            for (int i = 0; i < PageCount; i++)
            {
                var go = new GameObject("CabinetPage" + i, typeof(RectTransform), typeof(VerticalLayoutGroup));
                go.transform.SetParent(_content.transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = Vector2.zero;
                var vhl = go.GetComponent<VerticalLayoutGroup>();
                vhl.spacing = 4;
                vhl.padding = new RectOffset(2, 2, 2, 2);
                vhl.childControlWidth = true; vhl.childControlHeight = false;
                vhl.childForceExpandWidth = true; vhl.childForceExpandHeight = false;
                _pages[i] = go;
                _pageLines[i] = new List<GameObject>();
            }

            UpdateTabHighlights();
            SwitchPage(CabinetPage.Finance);
        }

        private void SwitchPage(CabinetPage page)
        {
            // 【纠正一 2026-12-07】外交大修接管时不进入外交页（页签已置灰，这里是双保险）
            if (page == CabinetPage.Diplomacy && Core.Compat.ModFlags.Diplomacy) return;
            _page = page;
            _leaveArmed = false;   // 切页复位"退出扮演"的待确认态
            for (int i = 0; i < PageCount; i++)
                _pages[i].SetActive(i == (int)page);
            UpdateTabHighlights(); // 高亮随打开的页面（曾漏调：点击 Tab 后永远停在第一个）
            RefreshNow();
        }

        private void UpdateTabHighlights()
        {
            for (int i = 0; i < PageCount; i++)
            {
                if (_tabButtons[i] == null) continue;
                var img = _tabButtons[i].GetComponent<Image>();
                if (img != null)
                {
                    // 外交大修接管时外交页签恒为「禁用色」——否则每次切页都会被 TabOn/TabOff 覆盖回来
                    bool locked = i == (int)CabinetPage.Diplomacy && Core.Compat.ModFlags.Diplomacy;
                    img.color = locked ? TabDisabled : (i == (int)_page ? TabOn : TabOff);
                }
            }
        }

        public override void RefreshNow()
        {
            if (_refreshing) return; // 重入保护（年度刷新与按钮点击同帧交错时跳过本次）
            _refreshing = true;
            try
            {
                DoRefreshNow();
            }
            finally
            {
                _refreshing = false;
            }
        }

        private void DoRefreshNow()
        {
            // 整页彻底重建：销毁当前页所有子物体（防止 ChartCard 等因注册遗漏累积成黑块）
            PerfCounters.AddUiDestroyed(CurPage.transform.childCount);
            for (int i = CurPage.transform.childCount - 1; i >= 0; i--)
                Destroy(CurPage.transform.GetChild(i).gameObject);
            CurLines.Clear();

            // 【2026-10-18 实机 bug 的防御清理】共用滚动根 `_content` 下只应存在页容器（`CabinetPage0..N`）。
            // 历史上表格被误挂到这里（不随页销毁 ⇒ 累积成"两份法典效果"），
            // 这里顺手清掉任何非页容器的残留，已开着的窗口不必重启也能恢复正常。
            if (_content != null)
            {
                var keep = new System.Collections.Generic.HashSet<string>();
                for (int i = 0; i < PageCount; i++) keep.Add("CabinetPage" + i);
                var croot = _content.transform;
                for (int i = croot.childCount - 1; i >= 0; i--)
                {
                    var child = croot.GetChild(i);
                    if (child == null) continue;
                    if (keep.Contains(child.name)) continue;
                    PerfCounters.AddUiDestroyed(1);
                    Destroy(child.gameObject);
                }
            }

            var cfg = UnrestConfig.Instance;
            if (cfg == null) return;

            if (AnnualPipeline.IsSettling)
            {
                AddLine(UIHelpers.L("settling_marker"), UIStyles.Warning, 12f);
            }

            // 【0-E】统一命令回执：上一次治理动作的结果（成功 = 花了多少/得到什么；失败 = 原因）。
            // 放在门控之前，保证"玩法已关闭"时玩家仍能看到刚才那次操作为什么没生效。
            if (!string.IsNullOrEmpty(NationCommand.LastReceiptText))
            {
                string receipt = NationCommand.LastReceiptText;
                if (NationCommand.LastReceiptCost > 0L)
                {
                    // "花了多少"：金币数直接跟在回执后（不新增 locale 键，FormatGold 已有千分位口径）
                    receipt = receipt + " · " + NationEngine.FormatGold(NationCommand.LastReceiptCost);
                }
                AddLine(receipt, NationCommand.LastReceiptOk ? UIStyles.Positive : UIStyles.Warning, 11f);
            }

            if (!cfg.NationPlayEnabled)
            {
                AddLine(UIHelpers.L("cabinet_disabled"), Muted, 12f);
                return;
            }

            if (NationEngine.NationKingdomId == 0) BuildClaimSection();
            else BuildPage((int)_page);
        }

        private void BuildPage(int page)
        {
            switch ((CabinetPage)page)
            {
                case CabinetPage.Finance: BuildFinancePage(); break;
                case CabinetPage.Policy: BuildPolicyPage(); break;
                case CabinetPage.Decree: BuildDecreePage(); break;
                default: BuildDiplomacyPage(); break;
                // 【W3-A 2026-11-12】CabinetPage.Law / BuildLawPage / CabinetPage.Bank / BuildBankPage
                //   随法典与银行系统整体删除（页签 7 → 5）。
                    case CabinetPage.EconomyLine: BuildEconomyLinePage(); break;
                // case CabinetPage.Tech：科技页已整块移除
            }
        }


        // ===== 行/按钮小构件（挂当前页） =====

        /// <summary>向当前页添加一行文本。</summary>
        private new void AddLine(string text, Color color, float size)
        {
            var go = UIHelpers.CreateText(text, CurPage.transform, Fs(size), color, _gameFont, Fs(22f));
            CurLines.Add(go);
        }

        private new void AddDivider(Color color)
        {
            CurLines.Add(UIHelpers.CreateDivider(CurPage.transform, color));
        }

        private GameObject NewRow(int expectButtons, float height = 28f, bool fill = false)
        {
            var row = new GameObject("CabinetRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(CurPage.transform, false);
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = Fs(height);
            le.flexibleWidth = 1f;
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            // fill=true：子按钮均分整行（随窗口拖拽缩放自适应）；
            // fill=false：紧凑——按钮按固定宽排布，不拉满整行
            hlg.childForceExpandWidth = fill;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            CurLines.Add(row);
            return row;
        }

        private void AddRowButton(GameObject row, string label, Color bg, System.Action onClick, float width = 120f, bool fill = false)
        {
            var btn = UIHelpers.CreateButton(label, row.transform, Fs(width), Fs(28f), _gameFont, bg, Fs(12f));
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = Fs(width);
            le.flexibleWidth = fill ? 1f : 0f; // fill=true 均分剩余（随窗口缩放）
            le.preferredHeight = Fs(28f);
            btn.onClick.AddListener(() => onClick());
        }

        private void AddRowSpacer(GameObject row)
        {
            var go = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(row.transform, false);
            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredWidth = 1f;
            le.flexibleHeight = 1f;
        }

        private static int SafeYear()
        {
            try { return EconomyModMain.GetCurrentGameYear(); }
            catch (System.Exception) { return 0; }
        }

        public override void RefreshAllTexts()
        {
            base.RefreshAllTexts();
            for (int i = 0; i < PageCount; i++)
            {
                if (_tabButtons[i] == null) continue;
                var t = _tabButtons[i].GetComponentInChildren<Text>();
                if (t != null) t.text = UIHelpers.L(PageKeys[i]);
            }
            if (_visible && _panelRoot != null) RefreshNow();
        }

        /// <summary>窗口内容区随改变缩放重建（页面结构不变，仅刷新当前页）。</summary>
        protected override void OnPanelResized()
        {
            if (_visible) RefreshNow();
        }

        /// <summary>UI 缩放配置变更后整窗重建（Tab 栏高度/滚动区偏移都依赖 Fs，仅刷当前页不够）。</summary>
        public void RebuildPanelFromScale()
        {
            if (_panelRoot != null) Destroy(_panelRoot);
            for (int i = 0; i < PageCount; i++)
            {
                _pages[i] = null;
                _pageLines[i] = new List<GameObject>();
            }
            BuildPanel();
            if (_visible)
            {
                _panelRoot.SetActive(true);
                RefreshNow();
            }
        }
    }
}
