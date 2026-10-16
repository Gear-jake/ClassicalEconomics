using System.Collections.Generic;
using EconomyMod.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【表格】一列的定义：表头文案键 + 宽度权重 + 是否右对齐（数值列右对齐 = 数字按位对齐）。
    /// </summary>
    internal sealed class TableColumn
    {
        internal readonly string HeaderKey;
        internal readonly float Weight;
        internal readonly bool Right;

        internal TableColumn(string pHeaderKey, float pWeight, bool pRight = false)
        {
            HeaderKey = pHeaderKey;
            Weight = pWeight;
            Right = pRight;
        }
    }

    /// <summary>
    /// 【W4-UI · 真表格】把所有"用 ｜ 拼成一行"的伪表格换成**按列分格的单元格**。
    ///
    /// 为什么必须这么做：游戏字体是比例字体，`商品｜需求城｜库存` 这种拼串在不同行里
    /// 每个字的宽度都不一样 ⇒ 列永远对不齐（实机截图已证实）。
    ///
    /// 本构件的做法（与 HUD 王国排行同一套骨架，所以风格一致）：
    ///   · 每行一个 HorizontalLayoutGroup，每个单元格一个 Text + LayoutElement.preferredWidth；
    ///   · 列宽 = 内容宽 × 列权重（最后一列吃掉取整误差，不出现缝隙）；
    ///   · 表头：金色加粗 + 深一档底色 + 下方 1px 分割线；
    ///   · 数据行：交替底色（斑马纹），可再叠加按语义的行底色（如"满足率不足"泛红）；
    ///   · 左列截断（Truncate）不换行、数值列溢出（Overflow）不换行 ⇒ 行高恒定，不会出现
    ///     "换行压到下一行"的老问题（UIHelpers.FitRowHeightToText 解决的是文本行，表格不该靠它）。
    ///
    /// 只读：本构件不碰任何游戏状态，只建 UI。
    /// </summary>
    internal static class TableKit
    {
        private const float HeaderHeight = 24f;
        private const float RowHeight = 21f;
        private const float CellSpacing = 6f;
        private const float BaseFont = 11f;

        /// <summary>斑马纹底色（奇偶行差异很小，只为引导视线）。</summary>
        internal static readonly Color Zebra = new Color(1f, 1f, 1f, 0.035f);
        /// <summary>表头底色。</summary>
        internal static readonly Color HeaderBg = new Color(1f, 1f, 1f, 0.075f);
        /// <summary>表头下分割线。</summary>
        internal static readonly Color HeaderLine = new Color(1f, 0.80f, 0.35f, 0.35f);
        /// <summary>语义行底色（可直接传给 rowTint）。</summary>
        internal static readonly Color WarnBg = new Color(0.94f, 0.27f, 0.27f, 0.10f);

        /// <summary>
        /// 建一张表。返回根对象（已带上正确的 preferredHeight，可被面板的垂直布局直接排布）。
        /// </summary>
        /// <param name="pParent">内容区 transform</param>
        /// <param name="pFont">游戏字体</param>
        /// <param name="pWidth">表格总宽（像素，用面板的 ContentWidth）</param>
        /// <param name="pScale">UI 缩放（面板传 Fs(1f)）</param>
        /// <param name="pCols">列定义</param>
        /// <param name="pRows">每行一个 string[]，长度应与列数一致（缺的按空串处理）</param>
        /// <param name="pRowTint">可选的语义行底色回调（返回 null 用斑马纹）</param>
        /// <param name="pRowColors">可选的行文字颜色回调</param>
        internal static GameObject Create(Transform pParent, Font pFont, float pWidth, float pScale,
            IList<TableColumn> pCols, IList<string[]> pRows,
            System.Func<int, Color?> pRowTint = null,
            System.Func<int, Color> pRowColors = null)
        {
            if (pParent == null || pFont == null || pCols == null || pCols.Count == 0) return null;
            float scale = pScale > 0.01f ? pScale : 1f;
            float width = pWidth > 40f ? pWidth : 240f;
            int rowCount = pRows != null ? pRows.Count : 0;

            var root = new GameObject("Table", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            root.transform.SetParent(pParent, false);
            var vlg = root.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 1f;
            vlg.childControlWidth = false;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.UpperLeft;

            float headH = HeaderHeight * scale;
            float rowH = RowHeight * scale;
            var le = root.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = headH + rowCount * rowH + (rowCount + 1) * vlg.spacing;
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(width, le.preferredHeight);
            PerfCounters.AddUiCreated(1);

            BuildRow(root.transform, pFont, width, scale, pCols, HeaderLabels(pCols), headH, true, null,
                UIStyles.Gold, scale * BaseFont, FontStyle.Bold);
            AddDivider(root.transform, width, scale);
            for (int i = 0; i < rowCount; i++)
            {
                Color? tint = pRowTint != null ? pRowTint(i) : null;
                if (tint == null && (i % 2) == 1) tint = Zebra;
                Color text = pRowColors != null ? pRowColors(i) : UIStyles.TextPrimary;
                BuildRow(root.transform, pFont, width, scale, pCols, pRows[i], rowH, false, tint,
                    text, scale * BaseFont, FontStyle.Normal);
            }
            return root;
        }

        private static string[] HeaderLabels(IList<TableColumn> cols)
        {
            var labels = new string[cols.Count];
            for (int i = 0; i < cols.Count; i++) labels[i] = UIHelpers.L(cols[i].HeaderKey);
            return labels;
        }

        private static void BuildRow(Transform pParent, Font pFont, float pWidth, float pScale,
            IList<TableColumn> pCols, string[] pCells, float pHeight, bool pHeader, Color? pBg,
            Color pTextColor, float pFontSize, FontStyle pStyle)
        {
            var row = new GameObject(pHeader ? "Head" : "Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(pParent, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = CellSpacing * pScale;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(pWidth, pHeight);
            row.AddComponent<LayoutElement>().preferredHeight = pHeight;

            var bg = row.AddComponent<Image>();
            bg.color = pHeader ? HeaderBg : (pBg ?? new Color(0f, 0f, 0f, 0f));
            bg.raycastTarget = false;

            float avail = pWidth - hlg.spacing * (pCols.Count - 1);
            float used = 0f;
            for (int i = 0; i < pCols.Count; i++)
            {
                float w = (i == pCols.Count - 1)
                    ? Mathf.Max(24f, avail - used)                  // 最后一列吃掉取整误差 ⇒ 不留缝
                    : Mathf.Max(24f, Mathf.Round(avail * pCols[i].Weight));
                used += w;

                string text = (pCells != null && i < pCells.Length && pCells[i] != null) ? pCells[i] : "";
                var cell = UIHelpers.CreateText(text, row.transform, pFontSize, pTextColor, pFont, pHeight, "Cell");
                var txt = cell.GetComponent<Text>();
                txt.alignment = pCols[i].Right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                txt.fontStyle = pStyle;
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;   // 只有 Wrap/Overflow 两种；靠纵向 Truncate 截断，不会压到下一行
                txt.verticalOverflow = VerticalWrapMode.Truncate;
                cell.GetComponent<RectTransform>().sizeDelta = new Vector2(w, pHeight);
                var cel = cell.AddComponent<LayoutElement>();
                cel.preferredWidth = w;
                cel.preferredHeight = pHeight;
                PerfCounters.AddUiCreated(1);
            }
        }

        private static void AddDivider(Transform pParent, float pWidth, float pScale)
        {
            var go = new GameObject("TableLine", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(pWidth, Mathf.Max(1f, pScale));
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = pWidth;
            le.preferredHeight = Mathf.Max(1f, pScale);
            var img = go.GetComponent<Image>();
            img.color = HeaderLine;
            img.raycastTarget = false;
            PerfCounters.AddUiCreated(1);
        }

        /// <summary>常用表格列：商品 / 需求城 / 供给城 / 库存 / 满足率 / 价格。</summary>
        internal static TableColumn[] MarketColumns()
        {
            return new[]
            {
                new TableColumn("market_col_goods", 0.20f),
                new TableColumn("market_col_demand", 0.16f, true),
                new TableColumn("market_col_supply", 0.16f, true),
                new TableColumn("market_col_stock", 0.16f, true),
                new TableColumn("market_col_met", 0.16f, true),
                new TableColumn("market_col_price", 0.16f, true),
            };
        }

        /// <summary>常用表格列：效果 / 幅度（法典聚合总览等两列表）。</summary>
        internal static TableColumn[] EffectColumns()
        {
            return new[]
            {
                new TableColumn("law_eff_col_name", 0.62f),
                new TableColumn("law_eff_col_delta", 0.38f, true),
            };
        }

        /// <summary>常用表格列：名次 / 姓名 / 所属国 / 财富。</summary>
        internal static TableColumn[] WealthColumns()
        {
            return new[]
            {
                new TableColumn("rich_col_rank", 0.13f, true),
                new TableColumn("rich_col_name", 0.37f),
                new TableColumn("rich_col_kingdom", 0.26f),
                new TableColumn("rich_col_wealth", 0.24f, true),
            };
        }
    }
}
