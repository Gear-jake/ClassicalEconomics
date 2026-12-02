using UnityEngine;
using EconomyMod.Core;

namespace EconomyMod.UI
{
    /// <summary>
    /// 全球富豪榜悬浮窗：非模态窗口——标题栏可拖拽、四边/四角可缩放、右上角 × 关闭、
    /// Tab 皇冠按钮切换显隐；点击空白处不会关闭。实时列出财富（money+loot）前 10 的存活开智生物。
    /// 采用设计系统 token（深色金融主题），第 1 名金色高亮。
    /// </summary>
    public class RichListWindow : FloatingWindow
    {
        private static RichListWindow _instance;

        private const float PanelWidth = UIStyles.ListWidth;
        private const float PanelHeight = UIStyles.ListHeight;

        private static readonly Color Bg           = UIStyles.PanelBg;
        private static readonly Color TextColor    = UIStyles.TextPrimary;
        private static readonly Color SubColor     = UIStyles.TextSecondary;
        private static readonly Color GoldRow      = UIStyles.Gold;
        private static readonly Color DividerColor = UIStyles.Divider;

        public static RichListWindow Instance => _instance;

        // ===== FloatingWindow 配置 =====
        protected override string WindowName => "EconomyRichList";
        protected override float SortingOrder => 10000;
        protected override string TitleKey => "rich_title";
        protected override Vector2 AnchorMin => new Vector2(1f, 0.5f);
        protected override Vector2 AnchorMax => new Vector2(1f, 0.5f);
        protected override Vector2 Pivot => new Vector2(0f, 0.5f);
        protected override Vector2 AnchoredPosition => new Vector2(-(PanelWidth + 16f), 0f);
        protected override Vector2 Size => new Vector2(PanelWidth, PanelHeight);
        protected override Color BgColor => Bg;
        /// <summary>【布局修复】富豪榜固定 Top10，应完整显示，不出现"最后一行被框裁掉"。</summary>
        protected override bool AutoFitHeight => true;

        /// <summary>【W2 PoC】本窗口作为新皮肤样板：套用本体窗口底板/关闭按钮。</summary>
        protected override bool UseVanillaSkin => true;

        public static void Create()
        {
            if (_instance != null) return;
            _instance = CreateWindow<RichListWindow>("EconomyRichList");
        }

        /// <summary>重建内容（每次打开或每年周期刷新时调用，拉取实时数据）。</summary>
        public override void RefreshNow()
        {
            ClearContent();
            BuildList();
            FitPanelToContent();
        }

        /// <summary>语言切换：标题走基类；内容为键控文案，可见时立即重建。</summary>
        public override void RefreshAllTexts()
        {
            base.RefreshAllTexts();
            if (_visible && _panelRoot != null) RefreshNow();
        }

        private void BuildList()
        {
            // 直接使用采集器已维护好的 Top10 缓存，避免每年再次全量遍历世界单位
            var entries = DataCollector.TopRich;

            // 副标题：当前年份 + 文明数
            int year = 0;
            try { year = EconomyModMain.GetCurrentGameYear(); } catch (System.Exception) { }
            AddLine(UIHelpers.Lf("rich_subtitle", year, EconomyEngine.AliveActorCount), SubColor, 12f);

            // 【兼容模式 G · 2026-10-23】榜单**数据源不换**（帝盒没有等价的"个人财富榜"接口，硬换会误导），
            //   只在其人口被虚拟化时于顶部加一行**口径说明**：TopRich 只统计实体小人。
            //   闸在 `DataCollector.RichListCompatNoteVisible`（它读 CompatMode.Active，白名单内文件），
            //   未开兼容时这里一行都不加 —— 榜单与兼容前逐像素一致。
            if (DataCollector.RichListCompatNoteVisible)
                AddLine(UIHelpers.L("richlist_compat_note"), new Color(0.82f, 0.76f, 0.55f), 11f);

            AddDivider(DividerColor);

            if (entries.Count == 0)
            {
                // 区分"未进入世界"与"世界内暂无文明"
                bool noWorld = false;
                try { noWorld = World.world == null || World.world.units == null; } catch (System.Exception) { noWorld = true; }
                AddLine(UIHelpers.L(noWorld ? "rich_noworld" : "rich_empty"), new Color(0.7f, 0.7f, 0.7f), 12f);
                return;
            }

            // 【2026-10-16 表格化】原来用 rich_row 模板拼一行（名次/姓名/国家/财富挤在一起，列对不齐），
            // 现在画成真表格：名次（右对齐）/ 姓名 / 所属国 / 财富（右对齐），第 1 名整行金色高亮。
            _rows.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                string kingdom = string.IsNullOrEmpty(e.Kingdom) ? UIHelpers.L("rich_nok") : e.Kingdom;
                _rows.Add(new[] { (i + 1).ToString(), e.Name, kingdom, e.Wealth.ToString("F0") });
            }
            var table = TableKit.Create(_content.transform, _gameFont, ContentWidth, Fs(1f),
                _wealthColumns, _rows,
                i => i == 0 ? new Color(1f, 0.84f, 0.2f, 0.15f) : (Color?)null,
                i => i == 0 ? GoldRow : TextColor);
            if (table != null)
            {
                _lines.Add(table);
                // 行点击跳转：表格行是 "Row" 子物体，默认底图不接收射线，这里补 Button。
                int rowIndex = 0;
                foreach (Transform child in table.transform)
                {
                    if (child == null || child.name != "Row") continue;
                    int idx = rowIndex++;
                    var img = child.GetComponent<UnityEngine.UI.Image>();
                    if (img != null) img.raycastTarget = true;
                    var btn = child.gameObject.AddComponent<UnityEngine.UI.Button>();
                    if (img != null) btn.targetGraphic = img;
                    btn.onClick.AddListener(() => { try { OpenRichActor(idx); } catch (System.Exception) { } });
                }
            }
        }

        /// <summary>点击榜单某一行：选中该人物并打开原版人物窗口（与面板里"点击查看"同一条路）。</summary>
        private void OpenRichActor(int index)
        {
            try
            {
                var entries = DataCollector.TopRich;
                if (entries == null || index < 0 || index >= entries.Count) return;
                long id = entries[index].Id;
                if (id == 0L) return;
                Actor found = null;
                try { if (World.world != null && World.world.units != null) found = World.world.units.get(id); } catch (System.Exception) { }
                if (found == null || found.isRekt()) return;
                try { SelectedUnit.select(found); } catch (System.Exception) { }
                try { ScrollWindow.showWindow("unit", pSkipAnimation: true); } catch (System.Exception) { }
            }
            catch (System.Exception) { }
        }

        /// <summary>富豪榜表格列（静态缓存）。</summary>
        private static readonly TableColumn[] _wealthColumns = TableKit.WealthColumns();
        /// <summary>表格数据缓冲（行 = string[]）。</summary>
        private readonly System.Collections.Generic.List<string[]> _rows =
            new System.Collections.Generic.List<string[]>(10);
    }
}
