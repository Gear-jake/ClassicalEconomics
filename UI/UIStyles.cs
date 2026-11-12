using EconomyMod.Core;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 设计 Token（深色金融主题）：色彩 / 字号 / 间距 / 圆角 集中管理。
    /// 全部面板共用，便于整体换肤与一致性维护。
    ///
    /// 【2-A 收编】字号 / 行高 / 间距 / 面板尺寸的**数值**已迁到 <see cref="WideKit"/>；
    /// 这里的同名成员保留为**转发别名**，只为不动既有调用点（140+ 处）与门禁的符号形状。
    /// 新代码请直接用 `WideKit.*`。
    /// </summary>
    internal static class UIStyles
    {
        // ===== 中性色 =====
        public static readonly Color PanelBg       = new Color(0.03f, 0.04f, 0.07f, 0.96f);
        public static readonly Color CardBg        = new Color(0.08f, 0.09f, 0.14f, 0.88f);
        public static readonly Color CardBgAlt     = new Color(0.11f, 0.12f, 0.18f, 0.92f);
        // 【W2】正文色改为**取自本体窗口**（有兜底），使窗口"外框是本体、里面也是本体"。
        public static Color TextPrimary   => VanillaSkin.BodyColor;
        public static readonly Color TextSecondary = new Color(0.70f, 0.72f, 0.78f);
        public static readonly Color TextMuted     = new Color(0.49f, 0.51f, 0.58f);
        public static readonly Color Divider       = new Color(0.23f, 0.25f, 0.31f, 0.65f);

        // ===== 品牌/强调（金色系）=====
        // 【W2】标题金色直接取自本体窗口标题（实测 RGBA(1, 0.608, 0.11)）
        public static Color Gold => VanillaSkin.TitleColor;
        public static readonly Color GoldDeep    = new Color(0.79f, 0.63f, 0.29f);
        // ===== 视觉丰富化（v1.6.0 UI 精致化）=====
        public static readonly Color AccentGold   = new Color(1f, 0.85f, 0.45f, 1f);   // 明金强调
        public static readonly Color SectionBar   = new Color(1f, 0.78f, 0.3f, 0.85f); // 段落标题金色装饰条
        public static readonly Color RowRank1     = new Color(1f, 0.84f, 0.2f, 0.15f); // 排行第1底色
        public static readonly Color RowRank2     = new Color(0.75f, 0.78f, 0.85f, 0.1f); // 排行第2底色
        public static readonly Color RowRank3     = new Color(0.85f, 0.6f, 0.3f, 0.1f);  // 排行第3底色
        public static readonly Color InnerBorder  = new Color(1f, 0.82f, 0.4f, 0.1f);  // 面板内边框
        // 【2-A 收编】金色分隔线：与 TableKit.HeaderLine 逐位同值 ⇒ 唯一出处改到 WideKit.DividerGold
        public static readonly Color DividerGold  = WideKit.DividerGold;
        /// <summary>段落标题下划线：本体风格的柔和暖灰（原为亮金 GoldDeep，过于"设计感"）。</summary>
        public static readonly Color SectionDivider = new Color(0.78f, 0.72f, 0.56f, 0.30f);
        public static readonly Color Bronze      = new Color(0.69f, 0.55f, 0.34f);
        public static readonly Color Silver      = new Color(0.75f, 0.78f, 0.83f);

        // ===== 经济阶段（语义色）=====
        // 【W2.6】改为取自本体语义色（见 VanillaChartPalette）：图表色带与阶段徽章同源，
        // 不再自造一套"设计色"。色相 = 本体 Toolbox 的 positive/neutral/negative/blue。
        public static readonly Color PhaseBoom       = VanillaChartPalette.PhaseSolid(0);
        public static readonly Color PhaseRecession  = VanillaChartPalette.PhaseSolid(1);
        public static readonly Color PhaseDepression = VanillaChartPalette.PhaseSolid(2);
        public static readonly Color PhaseRecovery   = VanillaChartPalette.PhaseSolid(3);

        // ===== 语义色 =====
        public static readonly Color Positive = new Color(0.20f, 0.83f, 0.60f);
        public static readonly Color Negative = new Color(0.97f, 0.44f, 0.44f);
        public static readonly Color Warning  = new Color(0.98f, 0.75f, 0.14f);
        public static readonly Color Danger   = new Color(0.94f, 0.27f, 0.27f);
        public static readonly Color Info     = new Color(0.38f, 0.65f, 0.98f);

        // ===== 事件类型色 =====
        // 【2-A 收编】凡是与上面「语义色」逐位同值的，改为引用同一份常量（原为重复字面量，
        // 值完全相同 ⇒ 像素级观感不变）。改一处不再需要同步改两处。
        public static readonly Color EvUnrest    = Negative;                      // 动荡 = 负向
        public static readonly Color EvIncite    = new Color(0.95f, 0.32f, 0.36f); // 煽动
        public static readonly Color EvSuppress  = Info;                          // 镇压 = 信息
        public static readonly Color EvPlunder   = Warning;                       // 掠夺 = 警告
        public static readonly Color EvRevolution= new Color(0.90f, 0.32f, 0.52f); // 革命
        public static readonly Color EvUprising  = new Color(0.93f, 0.16f, 0.12f); // 起义
        public static readonly Color EvBuild     = new Color(0.85f, 0.75f, 0.50f); // 建造
        public static readonly Color EvCraft     = new Color(0.90f, 0.90f, 0.40f); // 军械
        public static readonly Color EvWholesale = new Color(1f, 0.70f, 0.30f);   // 批发
        public static readonly Color EvGolden    = new Color(1f, 0.85f, 0.40f);   // 盛世
        public static readonly Color EvRevival   = new Color(0.40f, 0.91f, 0.91f); // 复兴
        public static readonly Color EvFlourish  = new Color(0.98f, 0.57f, 0.24f); // 强盛
        public static readonly Color EvCollapse  = new Color(0.72f, 0.11f, 0.11f); // 崩溃
        public static readonly Color EvDisaster  = new Color(0.76f, 0.25f, 0.05f); // 灾害
        public static readonly Color EvBanking   = new Color(0.93f, 0.29f, 0.60f); // 银行危机
        public static readonly Color EvBubble    = new Color(0.96f, 0.62f, 0.04f); // 泡沫破裂

        // ===== 字号 =====
        // 【2-A 收编】数值唯一出处已迁到 WideKit；这里只做转发（值逐位相同）。
        public const float SectionHeaderSize = WideKit.SectionHeaderSize;
        public const float StatLabelSize    = WideKit.StatLabelSize;
        public const float StatValueSize    = WideKit.StatValueSize;
        public const float BodySize         = WideKit.BodySize;
        public const float BadgeSize        = WideKit.BadgeSize;

        // ===== 行高 =====
        public const float BodyLineHeight    = WideKit.BodyLineHeight;
        public const float TitleLineHeight   = WideKit.TitleLineHeight;

        // ===== 间距（4px 基准）=====
        public const float CardGap        = WideKit.CardGap;

        // ===== 圆角 =====

        // ===== 面板尺寸 =====
        public const float HudWidth   = WideKit.HudWidth;
        public const float HudHeight  = WideKit.HudHeight;
        public const float ListWidth  = WideKit.ListWidth;
        public const float ListHeight = WideKit.ListHeight;

        /// <summary>经济阶段 → 语义色。</summary>
        public static Color PhaseColor(EconomyPhase phase)
        {
            switch (phase)
            {
                case EconomyPhase.Boom:       return PhaseBoom;
                case EconomyPhase.Recession:  return PhaseRecession;
                case EconomyPhase.Depression: return PhaseDepression;
                default:                      return PhaseRecovery;
            }
        }
    }
}
