using EconomyMod.Core;
using UnityEngine;
using UnityEngine.UI;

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

        // ===== 【拟真化 · 2026-12-08】纸本页（复古纸面）度量 / 配色 / 素材 =====
        // 行高沿用 UIHelpers.CreateText 的 lineHeight 口径：lineHeight = 这一行占多高（字号必须 ≤ 行高）。
        // 原版窗口正文行同样是"字号小于行高、行与行之间留 2px"，所以这里给三档固定行高，
        // 各页不再各自写 20/22/24 的字面量。
        public const float PaperTitleH        = 46f;   // 标题栏高
        public const float PaperTitleGap      = 8f;    // 标题栏 → 正文（要求 6~8px，取 8）
        public const float PaperRowH          = 22f;   // 正文行（label + value）
        public const float PaperSectionH      = 24f;   // 段落标题行
        public const float PaperNoteH         = 20f;   // 说明文字行
        public const float PaperValueW        = 130f;  // 数值列宽（右对齐）
        public const float PaperIconSize      = 20f;   // 标题左侧小图标边长
        public const float PaperRuleH         = 1f;    // 分隔线粗细

        /// <summary>
        /// **界面缩放的唯一口径**（已钳到 0.8~3.0）。所有窗口的尺寸 / 字号 / 行高都必须乘它；
        /// 裸数字就是 ui_scale 漏网（WideKit.Fs 的注释里也立了这条规矩）。
        /// </summary>
        public static float Scale { get { return WideKit.Fs(1f); } }

        public static readonly Color PaperInk   = new Color32(28, 24, 18, 255);   // 正文墨色
        public static readonly Color PaperMuted = new Color32(78, 70, 56, 255);   // 次级说明
        public static readonly Color PaperUnit  = new Color32(112, 104, 88, 255); // 单位：比正文再弱一档
        public static readonly Color PaperRule  = new Color32(196, 184, 152, 255); // 标题下横线
        public static readonly Color PaperEdge  = new Color32(178, 166, 138, 255); // 外框描边

        // ── 圆角边框素材（原版取法）──
        // window_back_button_bg = 原版窗口里的方形按钮底（9-slice、四角圆），
        // KingdomWindowIntegration 用的就是这一张（Resources.Load + Image.Type.Sliced）。
        // 取不到就退回本模组自绘的白色圆角 9-slice —— 素材只是装饰，缺了不许影响可用性。
        private static Sprite _frameSprite;
        private static bool _frameProbed;

        public static Sprite FrameSprite
        {
            get
            {
                if (_frameProbed) return _frameSprite;
                _frameProbed = true;
                try { _frameSprite = Resources.Load<Sprite>("ui/window_back_button_bg"); }
                catch (System.Exception) { _frameSprite = null; }
                if (_frameSprite == null)
                {
                    try { _frameSprite = UIHelpers.RoundedSprite(); } catch (System.Exception) { }
                }
                return _frameSprite;
            }
        }

        /// <summary>
        /// 9-slice 边框换算：让**屏幕上的边框厚度**落到 pTargetPx。
        /// 坑（FloatingWindow.ApplyVanillaSkin 记过）：原版精灵 pixelsPerUnit = 1，与画布
        /// referencePPU=100 差 100 倍，不补偿会把边框放大 100 倍；这里按"目标像素"反解 multiplier，
        /// 换素材也不会忽然变成一整块实心。
        /// </summary>
        public static float FrameMultiplier(Sprite pSprite, float pTargetPx)
        {
            try
            {
                if (pSprite == null) return 1f;
                var b = pSprite.border;
                float border = Mathf.Max(Mathf.Max(b.x, b.y), Mathf.Max(b.z, b.w));
                if (border <= 0.5f) border = Mathf.Min(pSprite.rect.width, pSprite.rect.height) * 0.12f;
                if (border <= 0.5f) return 1f;
                float ppu = Mathf.Max(1f, pSprite.pixelsPerUnit);
                float mult = border * 100f / (ppu * Mathf.Max(2f, pTargetPx));
                return Mathf.Clamp(mult, 1f, 400f);
            }
            catch (System.Exception) { return 1f; }
        }

        /// <summary>
        /// 在 pParent 里铺一层"原版式圆角边框"：外层描边色 + 内层纸色，两层九宫格叠出细边。
        /// 为什么用两层而不是四条 1px 直线：直线的四个角必然是直角（看着像贴上去的方框），
        /// 两层圆角才是原版窗口的样子。两层都 raycastTarget=false，不吃点击。
        /// </summary>
        public static void AddRoundedFrame(RectTransform pParent, Color pEdge, Color pFill, float pThickness, float pEdgePx)
        {
            try
            {
                if (pParent == null) return;
                var spr = FrameSprite;
                if (spr == null) return;
                float mult = FrameMultiplier(spr, pEdgePx);
                var edge = MakeFrameLayer(pParent, "FrameEdge", pEdge, spr, mult);
                var fill = MakeFrameLayer(pParent, "FrameFill", pFill, spr, mult);
                if (edge != null) { edge.offsetMin = Vector2.zero; edge.offsetMax = Vector2.zero; edge.SetAsFirstSibling(); }
                if (fill != null)
                {
                    fill.offsetMin = new Vector2(pThickness, pThickness);
                    fill.offsetMax = new Vector2(-pThickness, -pThickness);
                    fill.SetSiblingIndex(1);
                }
            }
            catch (System.Exception) { }
        }

        private static RectTransform MakeFrameLayer(RectTransform pParent, string pName, Color pColor, Sprite pSprite, float pMult)
        {
            var go = new GameObject(pName, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(pParent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
            var img = go.GetComponent<Image>();
            img.sprite = pSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = pMult;
            img.color = pColor;
            img.raycastTarget = false;
            return rt;
        }

        // ── 数值排版（右对齐 + 千分位 + 单位弱化）──

        /// <summary>
        /// 合成值判定：一行里出现**多个数字段**（"3 人 · 忠诚 128 · 稳定 99"）或结构化分隔符（· / | →）。
        /// 这种串不是"一个数 + 一个单位"，绝不能进 GroupDigits —— 那条路会按**每 3 个字符**插逗号
        /// （实机事故：城名行渲染成「3,人·忠,诚12,8·稳,定99」）。
        /// </summary>
        public static bool IsCompositeValue(string pRaw)
        {
            try
            {
                if (string.IsNullOrEmpty(pRaw)) return false;
                if (pRaw.IndexOf('·') >= 0 || pRaw.IndexOf('/') >= 0
                    || pRaw.IndexOf('|') >= 0 || pRaw.IndexOf('→') >= 0) return true;
                int runs = 0;
                bool inRun = false, prevDigit = false;
                for (int i = 0; i < pRaw.Length; i++)
                {
                    char c = pRaw[i];
                    bool digit = c >= '0' && c <= '9';
                    // 逗号/小数点接在数字后面算同一个数字段（"1,234" 仍是 1 段）
                    bool numChar = digit || (prevDigit && (c == ',' || c == '.'));
                    if (numChar) { if (!inRun) { runs++; inRun = true; } }
                    else inRun = false;
                    prevDigit = digit;
                }
                return runs > 1;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>把 "1,234金 / 12% / -3.5" 这类显示串拆成「数字主体」与「单位」。
        /// 单位 = 数字两侧的非数字装饰（%、金、人、年、辆…），渲染时用弱一档的颜色。</summary>
        public static void SplitValue(string pRaw, out string pNumber, out string pUnit)
        {
            pNumber = pRaw == null ? string.Empty : pRaw.Trim();
            pUnit = string.Empty;
            try
            {
                if (string.IsNullOrEmpty(pNumber)) return;
                // 合成值：整串原样交回（不拆、不分组），由调用方按"纯文本"右对齐排
                if (IsCompositeValue(pNumber)) return;
                int first = -1, last = -1;
                for (int i = 0; i < pNumber.Length; i++)
                {
                    char c = pNumber[i];
                    if (c < '0' || c > '9') continue;
                    if (first < 0) first = i;
                    last = i;
                }
                if (first < 0) { pUnit = pNumber; pNumber = string.Empty; return; }   // 纯文字值不拆
                string prefix = pNumber.Substring(0, first).Trim();
                string core = pNumber.Substring(first, last - first + 1);
                string suffix = pNumber.Substring(last + 1).Trim();
                if (prefix == "-" || prefix == "\u2212") { core = "-" + core; prefix = string.Empty; }
                pNumber = GroupDigits(core);
                pUnit = prefix + suffix;
            }
            catch (System.Exception) { }
        }

        /// <summary>千分位统一：整数部分每三位一个逗号；已有逗号/空格先剥掉（避免脏串越滚越乱）。</summary>
        public static string GroupDigits(string pCore)
        {
            try
            {
                if (string.IsNullOrEmpty(pCore)) return pCore;
                string s = pCore.Replace(",", string.Empty).Replace(" ", string.Empty).Replace("_", string.Empty);
                bool neg = s.StartsWith("-", System.StringComparison.Ordinal);
                if (neg) s = s.Substring(1);
                // 只给**纯数字**加千分位：带字母/汉字/多段数字的串原样返回（见 IsCompositeValue）
                if (!IsPlainDigits(s)) return pCore;
                int dot = s.IndexOf('.');
                string ip = dot >= 0 ? s.Substring(0, dot) : s;
                string fp = dot >= 0 ? s.Substring(dot) : string.Empty;
                if (ip.Length == 0) return pCore;
                var sb = new System.Text.StringBuilder(ip.Length + ip.Length / 3 + 4);
                int head = ip.Length % 3;
                if (head == 0) head = 3;
                sb.Append(ip, 0, head);
                for (int i = head; i < ip.Length; i += 3) { sb.Append(','); sb.Append(ip, i, 3); }
                sb.Append(fp);
                return (neg ? "-" : string.Empty) + sb.ToString();
            }
            catch (System.Exception) { return pCore; }
        }

        /// <summary>纯数字判定（可带一个小数点）：GroupDigits 的唯一放行条件。</summary>
        private static bool IsPlainDigits(string pS)
        {
            try
            {
                if (string.IsNullOrEmpty(pS)) return false;
                bool any = false, dot = false;
                for (int i = 0; i < pS.Length; i++)
                {
                    char c = pS[i];
                    if (c >= '0' && c <= '9') { any = true; continue; }
                    if (c == '.' && !dot) { dot = true; continue; }
                    return false;
                }
                return any;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>容忍千分位与空格的整数解析（解析失败返回 false，调用方按纯文本处理）。</summary>
        public static bool TryParseLong(string pNumber, out long pValue)
        {
            pValue = 0L;
            try
            {
                if (string.IsNullOrEmpty(pNumber)) return false;
                string s = pNumber.Replace(",", string.Empty).Trim();
                long v;
                if (!long.TryParse(s, System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
                pValue = v;
                return true;
            }
            catch (System.Exception) { return false; }
        }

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
