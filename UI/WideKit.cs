using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【设计系统·部件即 API】全模组 UI 的**单一来源**：配色 / 字号 / 行高 / 间距 / 缩放 / 画布换算，
    /// 以及一组「一行调用」的页面级部件。
    ///
    /// 模型取自帝国盒子（EMPIRECRAFT）的 `Scripts\UI\Components\WideKit.cs`（681 行 / 28 个 Add* / Begin*）：
    /// 每个部件一个方法、参数就是设计规范，业务窗口只写一行调用。调研见
    /// `docs/接手分析/R1-帝国盒子UI风格.md`。
    ///
    /// ── 本轮的边界（重要）─────────────────────────────────────────────────────
    /// · 本轮目标是「有单一来源」，**不是重画界面**。所有被收编的常量都与原值逐位相同，
    ///   合并后像素级观感不变；唯一例外见 §palette 的说明。
    /// · 帝盒的面板靠本体 9-slice（FactionFrame 系，border 11/11/24/24）。我们**不引入新皮肤**：
    ///   仍走 `VanillaSkin`（抽本体）/ `UIArt`（自绘石板）/ `paper`（事件窗纸质）三套，
    ///   WideKit 只集中它们的**参数**（9-slice 边距、border multiplier），不改变它们的选取顺序。
    /// · 帝盒的宽窗容器是本体 `ScrollWindow`，而 `MapBox.cs:1692` 决定了它一开窗就暂停游戏
    ///   （`_is_paused = Config.paused || ScrollWindow.isWindowActive() || ...`）。
    ///   我们的 `FloatingWindow` 是自建 Canvas、不暂停 ⇒ **容器层不抄**，只抄 token 与部件配方。
    /// ────────────────────────────────────────────────────────────────────────
    /// </summary>
    internal static class WideKit
    {
        // ═══════════════════════════════════════════════════════════════════
        // §palette 配色：8 个语义 token
        //
        // 取值直接来自帝国盒子 `WideKit.cs:43-44`（原文一行八个 const string，见 R1 §1.2）：
        //     Gold "#F3C34A", Cyan "#7FD8EA", Muted "#8FA0A8", Green "#65D66E",
        //     Red  "#FF6666", Orange "#E9A85B", Value "#F2EEE2", Soft "#C8C2B4"
        //
        // ⚠️ 本轮**不改写** `UIStyles` 里已有的颜色（Gold/TextPrimary 取自本体窗口，
        //    其余是深色金融主题）。原因是那会改变每一个标题与正文的观感，属于「重画界面」，
        //    而本轮明确只做「单一来源」。所以本块是**下一轮的落地目标调色板**：
        //    新代码直接用它；老窗口在 §6 的迁移轮次里逐个替换。
        //    语义约定（照帝盒的用法归纳）：
        //      Gold   标题 / 选中 / 强调 / 正统      Cyan   小标题 / 信息来源
        //      Muted  说明文字 / 未选中 / 单位        Green  好值 / 正向
        //      Red    坏值 / 敌对 / 危险             Orange 警告 / 生效提示
        //      Value  主要数值 / 正文亮色             Soft   次要正文 / 键值行左标签
        // ═══════════════════════════════════════════════════════════════════

        public const string GoldHex = "#F3C34A";
        public const string CyanHex = "#7FD8EA";
        public const string MutedHex = "#8FA0A8";
        public const string GreenHex = "#65D66E";
        public const string RedHex = "#FF6666";
        public const string OrangeHex = "#E9A85B";
        public const string ValueHex = "#F2EEE2";
        public const string SoftHex = "#C8C2B4";

        public static readonly Color Gold = FromHex(GoldHex);
        public static readonly Color Cyan = FromHex(CyanHex);
        public static readonly Color Muted = FromHex(MutedHex);
        public static readonly Color Green = FromHex(GreenHex);
        public static readonly Color Red = FromHex(RedHex);
        public static readonly Color Orange = FromHex(OrangeHex);
        public static readonly Color Value = FromHex(ValueHex);
        public static readonly Color Soft = FromHex(SoftHex);

        /// <summary>透明（等于 sizeDelta=0 的占位行底色 / 无斑马时的行底色）。</summary>
        internal static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        // ── 已被多处硬编码字面量重复的语义色：这里给出**唯一出处**，值与既有实现逐位相同 ──

        /// <summary>金色分隔线 / 表头下横线（原 `UIStyles.DividerGold`，与 `TableKit.HeaderLine` 同值）。</summary>
        internal static readonly Color DividerGold = new Color(1f, 0.80f, 0.35f, 0.35f);

        /// <summary>隔行垫底（斑马纹）：奇偶行差异极小，只用来引导视线。原 `TableKit.Zebra`。</summary>
        internal static readonly Color Zebra = new Color(1f, 1f, 1f, 0.035f);

        /// <summary>表头行底色。原 `TableKit.HeaderBg`。</summary>
        internal static readonly Color HeaderBg = new Color(1f, 1f, 1f, 0.075f);

        /// <summary>滚动区遮罩底（非透明版）：保留一点点暗色，让内容与边框分开。原 `UIHelpers.CreateScrollContent`。</summary>
        internal static readonly Color ScrollMask = new Color(0f, 0f, 0f, 0.18f);

        /// <summary>关闭按钮底色。原 `UIHelpers.CreateCloseButton`。</summary>
        internal static readonly Color CloseButton = new Color(0.80f, 0.20f, 0.20f, 0.85f);

        // ═══════════════════════════════════════════════════════════════════
        // §type 字号 / 行高 / 间距
        //
        // 这些是**基准值（ui_scale = 1.0 时的单位）**，实际使用时一律过一层 Fs()：
        //     Fs(Width) / Fs(BodyLineHeight) / ...
        // 直接拿基准值去建控件 = ui_scale 漏网（本轮修掉的两处就是这种，见 Fs 的注释）。
        // ═══════════════════════════════════════════════════════════════════

        // ── 字号 ──
        internal const float SectionHeaderSize = 13f;   // 区块标题（原 UIStyles.SectionHeaderSize）
        internal const float StatLabelSize    = 10f;    // 指标卡标签（原 UIStyles.StatLabelSize）
        internal const float StatValueSize    = 16f;    // 指标卡数值（原 UIStyles.StatValueSize）
        internal const float BodySize         = 12f;    // 正文（原 UIStyles.BodySize）
        internal const float BadgeSize        = 10f;    // 徽章（原 UIStyles.BadgeSize）
        internal const float CaptionSize      = 10f;    // 说明文字（弱色一行）
        internal const float TableFontSize    = 11f;    // 表格单元格（原 TableKit.BaseFont）

        // ── 行高 ──
        internal const float BodyLineHeight  = 22f;     // 正文行（原 UIStyles.BodyLineHeight）
        internal const float TitleLineHeight = 28f;     // 窗口标题行（原 UIStyles.TitleLineHeight）
        internal const float StatCardHeight  = 52f;     // 指标卡高（原 UIComponents.CreateStatGrid 内字面量）
        internal const float ValueRowHeight  = 22f;     // 键值行高
        internal const float TableHeaderHeight = 24f;   // 表头行（原 TableKit.HeaderHeight）
        internal const float TableRowHeight    = 21f;   // 表格数据行（原 TableKit.RowHeight）

        // ── 间距 ──
        internal const float CardGap       = 8f;        // 卡片/指标卡之间的横缝（原 UIStyles.CardGap）
        internal const float RowGap        = 2f;        // 行与行之间的竖缝（原 UIHelpers.CreateScrollContent 的 vlg.spacing）
        internal const float CellSpacing   = 6f;        // 表格列缝（原 TableKit.CellSpacing）
        internal const float DividerHeight = 1f;        // 分隔线粗细

        /// <summary>键值行左标签占的宽度比例（0.42 取自帝盒 `AddValueRow` 的 labelWidth 默认算法）。</summary>
        internal const float LabelColumnRatio = 0.42f;

        // ── 面板尺寸（原 UIStyles）──
        internal const float HudWidth   = 380f;
        internal const float HudHeight  = 560f;
        internal const float ListWidth  = 360f;
        internal const float ListHeight = 500f;

        // ── 9-slice 边距（三套皮肤各自的参数集中在这里，皮肤选择逻辑仍在原处）──
        /// <summary>`UIArt` 自绘素材（64~96px 圆角石板）的四边切边。原 `UIArt.Get` 内字面量 16f。</summary>
        internal const float ArtSliceBorder = 16f;

        /// <summary>本体 UI 精灵的 `pixelsPerUnit = 1`，我们画布是 100 ⇒ 必须乘回这个倍数，
        /// 否则 9-slice 边框会被放大到四边互相重叠（见 docs/ui-style-guide.md §4）。原 `VanillaSkin.PanelBorderMultiplier`。</summary>
        internal const float VanillaBorderMultiplier = 20f;

        /// <summary>自绘圆角兜底素材的边长（`UIHelpers.RoundedSprite()` 程序化生成）。</summary>
        internal const int RoundedSpriteSize = 24;

        /// <summary>自绘圆角兜底素材的圆角半径。</summary>
        internal const int RoundedCornerRadius = 6;

        // ═══════════════════════════════════════════════════════════════════
        // §scale 缩放：ui_scale 的唯一钳制与唯一乘算入口
        // ═══════════════════════════════════════════════════════════════════

        internal const float UiScaleDefault = 1.2f;
        internal const float UiScaleMin = 0.8f;
        internal const float UiScaleMax = 3.0f;      // 2026-10-19 由 1.6 提到 3.0

        /// <summary>当前 ui_scale（已钳制）。读配置一次，不缓存 —— 设置页改动后立即生效。</summary>
        internal static float UiScale
        {
            get
            {
                try
                {
                    var cfg = UnrestConfig.Instance;
                    return ClampUiScale(cfg != null ? cfg.UiScale : UiScaleDefault);
                }
                catch (System.Exception) { return UiScaleDefault; }
            }
        }

        /// <summary>把任意 ui_scale 原始值钳到 [UiScaleMin, UiScaleMax]。</summary>
        internal static float ClampUiScale(float pRaw) => Mathf.Clamp(pRaw, UiScaleMin, UiScaleMax);

        /// <summary>
        /// **字号/行高/尺寸的唯一缩放乘算入口**。任何 `sizeDelta`、`fontSize`、`preferredHeight`
        /// 的字面量都必须写 `Fs(字面量)`，不许直接写裸数字 —— 裸数字就是 ui_scale 漏网。
        /// （本轮修掉的两处正是：`EconomyHUD.cs:269` 与 `CabinetWindow.cs:76` 把 `TitleFontSize`
        ///  直接传给了 `CreateWindowTitle`，与基类 `FloatingWindow.cs:241` 的 `Fs(TitleFontSize)` 不一致。）
        /// </summary>
        internal static float Fs(float pSize) => pSize * UiScale;

        // ═══════════════════════════════════════════════════════════════════
        // §canvas 画布换算：ScaleWithScreenSize 公式的唯一实现
        //
        // 为什么不能读 `canvas.scaleFactor` / 画布 rect：`Build()` 每次重建都会新建画布，
        // 而 CanvasScaler 是在它自己的 Update（下一帧）才落值 ⇒ 构建那一帧读到的永远是未缩放值。
        // 实机 [UnitDiag]：`Screen=2560x1459 canvasScaleFactor=1 rect=2560x1459` 而真实因子 1.342。
        // ⇒ 按 CanvasScaler 自己的配置复算（与 CanvasScaler.Handle 同一套公式）。
        //
        // 本实现统一了原先三处重复：
        //   ① `UIHelpers.SetupCanvas`（写参考分辨率/match，第 231-240 行）
        //   ② `EconomyHUD.LayoutHeight()`（复算，第 98-114 行）
        //   ③ `SideBar.CanvasHeight()`（读组件复算，第 288-315 行）
        // ①② 已改为调用这里。③ 在 `UI\SideBar.cs`（2-B 的写作用域）里，本轮**未改**，
        //   由 2-B 把 `SideBar.CanvasHeight()` 换成 `WideKit.LayoutHeight(_root.GetComponent<CanvasScaler>())`。
        // ═══════════════════════════════════════════════════════════════════

        internal const float ReferenceWidth = 1920f;
        internal const float ReferenceHeight = 1080f;
        internal const float MatchWidthOrHeight = 0.5f;

        /// <summary>`SetupCanvas` 要用的配置：ScaleWithScreenSize + 参考分辨率 + match。</summary>
        internal static void ConfigureScaler(CanvasScaler pScaler)
        {
            if (pScaler == null) return;
            pScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            pScaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            pScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            pScaler.matchWidthOrHeight = MatchWidthOrHeight;
        }

        /// <summary>按本模组的画布约定（ReferenceWidth × ReferenceHeight / match 0.5）复算缩放因子。</summary>
        internal static float ScaleFactor() => ScaleFactor(null);

        /// <summary>
        /// 缩放因子。传 `null` 用本模组约定；传 compact 组件则按它自己的配置复算
        /// （Expand / Shrink / 手工 scaleFactor 都支持，与 CanvasScaler.Handle 同公式）。
        /// </summary>
        internal static float ScaleFactor(CanvasScaler pScaler)
        {
            try
            {
                float sf = 1f;
                if (Screen.width > 0 && Screen.height > 0)
                {
                    float refW = ReferenceWidth, refH = ReferenceHeight;
                    float match = MatchWidthOrHeight;
                    CanvasScaler.ScreenMatchMode mode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    if (pScaler != null)
                    {
                        refW = Mathf.Max(1f, pScaler.referenceResolution.x);
                        refH = Mathf.Max(1f, pScaler.referenceResolution.y);
                        match = pScaler.matchWidthOrHeight;
                        mode = pScaler.screenMatchMode;
                    }
                    float logW = Mathf.Log((float)Screen.width / Mathf.Max(1f, refW), 2f);
                    float logH = Mathf.Log((float)Screen.height / Mathf.Max(1f, refH), 2f);
                    float k;
                    if (mode == CanvasScaler.ScreenMatchMode.Expand) k = Mathf.Min(logW, logH);
                    else if (mode == CanvasScaler.ScreenMatchMode.Shrink) k = Mathf.Max(logW, logH);
                    else k = Mathf.Lerp(logW, logH, match);
                    sf = Mathf.Pow(2f, k);
                    if (pScaler != null && pScaler.scaleFactor > 0.01f) sf *= pScaler.scaleFactor;
                }
                else if (pScaler != null && pScaler.scaleFactor > 0.01f)
                {
                    sf = pScaler.scaleFactor;   // ConstantPixelSize 等模式：用组件上的值
                }
                return sf > 0.01f ? sf : 1f;
            }
            catch (System.Exception) { return 1f; }
        }

        /// <summary>屏幕可视高（**布局单位**，即屏幕上真正放得下的高度）。滚动视口的高度上限由它决定。</summary>
        internal static float LayoutHeight() => LayoutHeight(null);

        /// <summary>屏幕可视高（布局单位）；`pScaler` 为 null 时用本模组画布约定。</summary>
        internal static float LayoutHeight(CanvasScaler pScaler)
        {
            try
            {
                float sf = ScaleFactor(pScaler);
                float units = Screen.height / (sf > 0.01f ? sf : 1f);
                return units > 1f ? units : ReferenceHeight;
            }
            catch (System.Exception) { return ReferenceHeight; }
        }

        /// <summary>屏幕可视宽（布局单位）。</summary>
        internal static float LayoutWidth() => LayoutWidth(null);

        /// <summary>屏幕可视宽（布局单位）；`pScaler` 为 null 时用本模组画布约定。</summary>
        internal static float LayoutWidth(CanvasScaler pScaler)
        {
            try
            {
                float sf = ScaleFactor(pScaler);
                float units = Screen.width / (sf > 0.01f ? sf : 1f);
                return units > 1f ? units : ReferenceWidth;
            }
            catch (System.Exception) { return ReferenceWidth; }
        }

        // ═══════════════════════════════════════════════════════════════════
        // §color 取色工具
        // ═══════════════════════════════════════════════════════════════════

        /// <summary>hex → Color（失败返回白色，不抛异常）。</summary>
        internal static Color FromHex(string pHex)
        {
            try
            {
                if (!string.IsNullOrEmpty(pHex) && ColorUtility.TryParseHtmlString(pHex, out var c)) return c;
            }
            catch (System.Exception) { }
            return Color.white;
        }

        /// <summary>Color → `#RRGGBB`（富文本 `<color=...>` 用）。</summary>
        internal static string Hex(Color pColor) => "#" + ColorUtility.ToHtmlStringRGB(pColor);

        /// <summary>
        /// 数值好坏的**三档取色**（照帝盒 `WideKit.cs:51-53` 的 `Grade`）：
        /// 不低于 good 绿、不低于 fair 金、否则红；`pHigherIsBetter:false` 时反过来（越低越好）。
        /// 用 §palette 的 Gold / Green / Red，与帝盒同色。
        /// </summary>
        internal static Color Grade(float pValue, float pGood, float pFair, bool pHigherIsBetter = true)
        {
            return pHigherIsBetter
                ? (pValue >= pGood ? Green : pValue >= pFair ? Gold : Red)
                : (pValue <= pGood ? Green : pValue <= pFair ? Gold : Red);
        }

        /// <summary>`Grade` 的 hex 版本（拼富文本时用）。</summary>
        internal static string GradeHex(float pValue, float pGood, float pFair, bool pHigherIsBetter = true)
            => Hex(Grade(pValue, pGood, pFair, pHigherIsBetter));

        // ═══════════════════════════════════════════════════════════════════
        // §zebra 隔行垫底
        //
        // 帝盒的做法是整个模组的通用手法：`if (index % 2 == 0) AddInsetBackground(row, size)`
        // （`WideKit.cs:353` 的设置行、`:490` 的键值行、`:530` 的进度条行……）。
        // 我们目前只有 `TableKit` 内部有斑马纹，普通行没有 —— 这里把它变成公共能力。
        // ═══════════════════════════════════════════════════════════════════

        /// <summary>第 `pIndex` 行的斑马底色：奇数行返回 Zebra，偶数行返回 null（不垫底）。
        /// 与 `TableKit` 的 `(i % 2) == 1` 约定一致。</summary>
        internal static Color? ZebraTint(int pIndex) => (pIndex % 2) == 1 ? Zebra : (Color?)null;

        /// <summary>给一行垫上斑马底：奇数行着色，偶数行保持全透明（不改变行的其它外观）。</summary>
        internal static void ApplyZebra(GameObject pRow, int pIndex)
        {
            if (pRow == null) return;
            var img = pRow.GetComponent<Image>();
            if (img == null) return;
            img.color = ZebraTint(pIndex) ?? Clear;
            img.raycastTarget = false;
        }

        // ═══════════════════════════════════════════════════════════════════
        // §parts 部件即 API
        //
        // 全部构建在**既有**构件之上，不改它们的外观：
        //   UIComponents.CreateSectionHeader / CreateStatGrid  —— 区块标题、指标卡排
        //   UIHelpers.CreateText / CreateDivider / RoundedSprite —— 文本、分割线、圆角底
        // 返回的 GameObject 由调用方自行登记（FloatingWindow 的 _lines 统一销毁）。
        // ═══════════════════════════════════════════════════════════════════

        /// <summary>区块标题：金色粗体 + 下划线（等价 `UIComponents.CreateSectionHeader`）。</summary>
        internal static GameObject AddTitle(Transform pParent, string pText, Font pFont, float pWidth, float pScale = 1f)
        {
            if (pParent == null || pFont == null) return null;
            var go = UIComponents.CreateSectionHeader(pParent, pText, pFont, pWidth, pScale);
            PerfCounters.AddUiCreated(1);
            return go;
        }

        /// <summary>主指标排（KPI 一行打平）：等价 `UIComponents.CreateStatGrid`。</summary>
        internal static GameObject AddStatRow(Transform pParent,
            (string label, string value, Color color)[] pStats, Font pFont, float pWidth, float pScale = 1f)
        {
            if (pParent == null || pFont == null || pStats == null || pStats.Length == 0) return null;
            var go = UIComponents.CreateStatGrid(pParent, pStats, pFont, pWidth, pScale);
            PerfCounters.AddUiCreated(1);
            return go;
        }

        /// <summary>单张指标卡（不想排成一排时用）：等价 `UIComponents.CreateStatCard`。</summary>
        internal static GameObject AddStatCard(Transform pParent, string pLabel, string pValue, Color pValueColor,
            Font pFont, float pWidth, float pHeight, float pScale = 1f)
        {
            if (pParent == null || pFont == null) return null;
            var go = UIComponents.CreateStatCard(pParent, pLabel, pValue, pValueColor, pFont, pWidth, pHeight, pScale);
            PerfCounters.AddUiCreated(1);
            return go;
        }

        /// <summary>徽章（胶囊）：等价 `UIComponents.CreateBadge`。</summary>
        internal static GameObject AddBadge(Transform pParent, string pText, Color pAccent, Font pFont,
            float pWidth, float pHeight, float pScale = 1f)
        {
            if (pParent == null || pFont == null) return null;
            var go = UIComponents.CreateBadge(pParent, pText, pAccent, pFont, pWidth, pHeight, pScale);
            PerfCounters.AddUiCreated(1);
            return go;
        }

        /// <summary>分割线（1px 横线，铺满 `pWidth`）。默认用金色分隔线。</summary>
        internal static GameObject AddDivider(Transform pParent, float pWidth, float pScale = 1f, Color? pColor = null)
        {
            if (pParent == null) return null;
            var go = UIHelpers.CreateDivider(pParent, pColor ?? DividerGold);
            go.name = "Divider";
            float h = Mathf.Max(1f, DividerHeight * (pScale > 0.01f ? pScale : 1f));
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(pWidth, h);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = pWidth;
            le.preferredHeight = h;
            PerfCounters.AddUiCreated(1);
            return go;
        }

        /// <summary>说明文字：弱色、字号 `CaptionSize`、整行宽、可换行（等价一行 `UIHelpers.CreateText`）。</summary>
        internal static GameObject AddCaption(Transform pParent, string pText, Font pFont, float pWidth,
            float pScale = 1f, Color? pColor = null)
        {
            if (pParent == null || pFont == null) return null;
            float k = pScale > 0.01f ? pScale : 1f;
            float h = Fs(CaptionSize + 6f) * k;
            var go = UIHelpers.CreateText(pText ?? "", pParent, Fs(CaptionSize) * k,
                pColor ?? UIStyles.TextMuted, pFont, h, "Caption");
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(pWidth, h);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = pWidth;
            le.preferredHeight = h;
            PerfCounters.AddUiCreated(1);
            return go;
        }

        /// <summary>
        /// 键值行：**左灰标签 + 右彩色数值**（照帝盒 `AddValueRow`，`WideKit.cs:485-502`）。
        /// 这是他们最常用的一行 —— 我们把「标签｜数值」这种拼串换成按列分格，
        /// 比例字体下左右才能对齐（与 TableKit 同一个理由）。
        /// </summary>
        /// <param name="pZebraIndex">≥0 时按奇偶垫斑马底；&lt;0 不垫底。默认 -1（不垫，保持与既有行一致）。</param>
        internal static GameObject AddValueRow(Transform pParent, string pLabel, string pValue, Font pFont,
            float pWidth, Color? pValueColor = null, float pScale = 1f, int pZebraIndex = -1)
        {
            if (pParent == null || pFont == null) return null;
            float k = pScale > 0.01f ? pScale : 1f;
            float h = Fs(ValueRowHeight) * k;
            float spacing = Fs(RowGap) * k;

            var row = new GameObject("ValueRow", typeof(RectTransform), typeof(HorizontalLayoutGroup),
                typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(pParent, false);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(pWidth, h);
            var rowLe = row.GetComponent<LayoutElement>();
            rowLe.preferredWidth = pWidth;
            rowLe.preferredHeight = h;

            var bg = row.GetComponent<Image>();
            bg.color = pZebraIndex >= 0 ? (ZebraTint(pZebraIndex) ?? Clear) : Clear;
            bg.raycastTarget = false;

            // 左列：灰标签（占 LabelColumnRatio，长了截断不换行 —— 换行会把行高撑歪）
            float labelW = Mathf.Max(24f * k, (pWidth - spacing) * LabelColumnRatio);
            var lbl = UIHelpers.CreateText(pLabel ?? "", row.transform, Fs(BodySize) * k,
                UIStyles.TextMuted, pFont, h, "Label");
            lbl.GetComponent<Text>().alignment = TextAnchor.MiddleLeft;
            lbl.GetComponent<Text>().verticalOverflow = VerticalWrapMode.Truncate;
            lbl.GetComponent<RectTransform>().sizeDelta = new Vector2(labelW, h);
            var lblLe = lbl.AddComponent<LayoutElement>();
            lblLe.preferredWidth = labelW;
            lblLe.preferredHeight = h;

            // 右列：彩色数值（吃掉剩余宽度，右对齐 = 数字按位对齐；溢出也不换行）
            float valueW = Mathf.Max(24f * k, pWidth - spacing - labelW);
            var val = UIHelpers.CreateText(pValue ?? "", row.transform, Fs(BodySize) * k,
                pValueColor ?? UIStyles.TextPrimary, pFont, h, "Value");
            var vt = val.GetComponent<Text>();
            vt.alignment = TextAnchor.MiddleRight;
            vt.horizontalOverflow = HorizontalWrapMode.Overflow;
            vt.verticalOverflow = VerticalWrapMode.Truncate;
            val.GetComponent<RectTransform>().sizeDelta = new Vector2(valueW, h);
            var valLe = val.AddComponent<LayoutElement>();
            valLe.preferredWidth = valueW;
            valLe.preferredHeight = h;

            PerfCounters.AddUiCreated(1);
            return row;
        }

        /// <summary>空行（垂直留白）：只占高度、不画东西。</summary>
        internal static GameObject AddBlank(Transform pParent, float pScale = 1f, float pHeight = -1f)
        {
            if (pParent == null) return null;
            float k = pScale > 0.01f ? pScale : 1f;
            float h = pHeight > 0f ? Fs(pHeight) * k : Fs(CardGap) * k;
            var go = new GameObject("Blank", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(pParent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, h);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 0f;
            le.preferredHeight = h;
            le.minHeight = h;
            PerfCounters.AddUiCreated(1);
            return go;
        }
    }
}
