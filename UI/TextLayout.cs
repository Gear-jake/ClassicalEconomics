using System;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【文本布局唯一出口】所有"有字的容器"都必须经由这里排版。
    ///
    /// 立这条规矩的原因（实机三次同类事故）：
    ///   ① 两段文字各拿一个 RectTransform、各写各的坐标 ⇒ 数值一变宽就压到邻居身上；
    ///   ② Text.horizontalOverflow = Overflow ⇒ 文本直接画到矩形外，看到的就是"字挤一块"；
    ///   ③ 池化行复用时字号没复位 ⇒ 缩过一次就再也回不去（"反着来无法恢复"）。
    ///
    /// 这里的结构性保证（不是"尽量"）：
    ///   · <see cref="FitText"/> 定稿一律 Wrap + Truncate —— 文本在物理上画不出自己的矩形，
    ///     放不下时由 uGUI 自己加省略号；字号永远从**基线**重算，不会累加缩小；
    ///   · <see cref="PairRow"/> 用锚点分列（不是 HorizontalLayoutGroup 抢宽度）：
    ///     左段右边 = 行右 - 数值列宽 - 间距，**任何输入下都不可能越过数值列**；
    ///   · <see cref="StackRow"/> 标题与正文各占一个 RectTransform、各有独立高度，
    ///     正文高度按换行后的真实 preferredHeight 回写，两行不可能共用同一个 y；
    ///   · <see cref="TriRow"/> 按钮宽高写死（锚点定位），标签只剩"减掉按钮后的宽度"可用。
    ///
    /// 自证：runtime.log 里 [文本] / [税率行] 两行计数，实机可直接看还有哪些地方在挤。
    /// </summary>
    internal static class TextLayout
    {
        /// <summary>分隔符唯一口径：半角点 + 两侧空格（不要全角逗号、不要半角逗号）。</summary>
        public const string Sep = " · ";

        public const float DefaultGap     = 8f;    // 左右两段的最小安全间距（设计稿单位）
        public const float DefaultValueW  = 130f;  // 默认数值列宽
        public const float MinFontRatio   = 0.75f; // 缩字下限（0.9 三档后钳到这里）
        public const float BodyLineRatio  = 1.35f; // 正文行高 ≥ 字号 × 1.35

        private static int _shrinkHits;
        private static int _truncHits;
        private static int _taxRows;
        private static int _taxShrinkHits;

        public static int ShrinkHits { get { return _shrinkHits; } }
        public static int TruncHits  { get { return _truncHits; } }

        private static float S(float pDesign) { return WideKit.Fs(pDesign); }
        private static int   FSp(float pDesign) { return Mathf.Max(6, Mathf.RoundToInt(S(pDesign))); }

        // ───────────────────────── 数值格式化 ─────────────────────────

        /// <summary>整数唯一口径：不用 N0（千分位在部分语言下会变逗号，实机踩过）。</summary>
        public static string Num(long pValue) { return pValue.ToString("0"); }
        public static string Num(int pValue) { return pValue.ToString("0"); }
        /// <summary>一位小数唯一口径（不用 N1）。</summary>
        public static string Num1(float pValue) { return pValue.ToString("0.0"); }
        /// <summary>百分比：整数 + %，正数带 +，负数带 -。pWithSign=false 时不加前导 +。</summary>
        public static string Pct(float pRatio, bool pWithSign)
        {
            try
            {
                int v = Mathf.RoundToInt(pRatio);
                if (pWithSign && v > 0) return "+" + v.ToString("0") + "%";
                return v.ToString("0") + "%";
            }
            catch (Exception) { return "0%"; }
        }
        /// <summary>多段拼接：统一用 " · " 分隔，空段自动跳过。</summary>
        public static string Join(params string[] pParts)
        {
            try
            {
                if (pParts == null || pParts.Length == 0) return string.Empty;
                var sb = new System.Text.StringBuilder(64);
                for (int i = 0; i < pParts.Length; i++)
                {
                    string s = pParts[i];
                    if (string.IsNullOrEmpty(s)) continue;
                    if (sb.Length > 0) sb.Append(Sep);
                    sb.Append(s);
                }
                return sb.ToString();
            }
            catch (Exception) { return string.Empty; }
        }

        // ───────────────────────── 1. FitText ─────────────────────────

        /// <summary>
        /// 把一段文本塞进 maxW：先用原字号测；超了按 0.9 递降最多 3 档（下限 0.75×）；
        /// 仍然超 ⇒ 截断 + 省略号（TextOverflow.Ellipsis 的 uGUI 等价写法 = Wrap + Truncate）。
        /// 返回最终字号。字号永远由**基线**重算，重复调用不会越缩越小。
        /// </summary>
        public static float FitText(Text t, float maxW)
        {
            if (t == null) return 0f;
            try
            {
                var mark = Mark(t);
                int baseSize = mark.BaseSize > 0 ? mark.BaseSize : Mathf.Max(1, Mathf.RoundToInt(t.fontSize));
                mark.BaseSize = baseSize;
                if (maxW <= 1f) { t.fontSize = baseSize; return baseSize; }
                if (string.IsNullOrEmpty(t.text)) { t.fontSize = baseSize; Finalize(t); return baseSize; }

                // 单行测量：Overflow 模式下 preferredWidth = 整串不换行的宽度
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                int cur = baseSize;
                t.fontSize = cur;
                float w = Measure(t);
                bool shrunk = false;
                if (w > maxW)
                {
                    int lower = Mathf.RoundToInt(baseSize * MinFontRatio);
                    for (int k = 1; k <= 3; k++)
                    {
                        int cand = Mathf.RoundToInt(baseSize * Mathf.Pow(0.9f, k));
                        if (cand < lower) cand = lower;
                        cur = cand;
                        t.fontSize = cur;
                        w = Measure(t);
                        shrunk = true;
                        if (w <= maxW) break;
                        if (cur <= lower) break;
                    }
                }

                bool truncated = w > maxW + 0.5f;
                if (truncated) t.text = Ellipsize(t, maxW);
                Finalize(t);

                if (shrunk) _shrinkHits++;
                if (truncated) _truncHits++;
                if (shrunk || truncated) LogFit(truncated);
                return cur;
            }
            catch (Exception) { return t != null ? t.fontSize : 0f; }
        }

        /// <summary>当前文本的基线字号（未 FitText 过则返回其现有字号）。</summary>
        public static int BaseSizeOf(Text t)
        {
            try
            {
                if (t == null) return 0;
                var mark = Mark(t);
                if (mark.BaseSize <= 0) mark.BaseSize = Mathf.Max(1, Mathf.RoundToInt(t.fontSize));
                return mark.BaseSize;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>池化对象复用前必须先复位基线，否则上一次缩过的字号会留在身上。</summary>
        public static void ResetBaseline(Text t, float pNewSize)
        {
            try
            {
                if (t == null) return;
                int s = pNewSize > 0f ? Mathf.RoundToInt(pNewSize) : Mathf.RoundToInt(t.fontSize);
                t.fontSize = s;
                var mark = Mark(t);
                mark.BaseSize = Mathf.Max(1, s);
                Finalize(t);
            }
            catch (Exception) { }
        }

        private static void Finalize(Text t)
        {
            // 结构保证：[横向 Wrap] 画不出矩形；[纵向 Truncate] 放不下时 uGUI 自己补省略号。
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = false;
        }

        private static float Measure(Text t)
        {
            try { return t.preferredWidth; } catch (Exception) { return 0f; }
        }

        private static string Ellipsize(Text t, float maxW)
        {
            try
            {
                string s = t.text;
                if (string.IsNullOrEmpty(s)) return s;
                float wAll = Measure(t);
                if (wAll <= maxW) return s;
                int n = s.Length;
                int guess = Mathf.Clamp(Mathf.FloorToInt(n * (maxW / Mathf.Max(1f, wAll))) - 1, 1, n - 1);
                for (int i = 0; i < 8 && guess >= 1; i++)
                {
                    string cand = SafeCut(s, guess) + "…";
                    t.text = cand;
                    if (Measure(t) <= maxW) return cand;
                    guess = Mathf.Max(1, guess - Mathf.Max(1, guess / 8));
                }
                string last = SafeCut(s, Mathf.Max(1, guess)) + "…";
                t.text = last;
                return last;
            }
            catch (Exception) { return t.text; }
        }

        /// <summary>截断时不劈开代理对（否则会切出半个字符、变成方框）。</summary>
        private static string SafeCut(string s, int n)
        {
            try
            {
                if (string.IsNullOrEmpty(s)) return string.Empty;
                if (n >= s.Length) return s;
                if (n < 1) return string.Empty;
                if (char.IsHighSurrogate(s[n - 1]) && n < s.Length && char.IsLowSurrogate(s[n])) n--;
                if (n < 1) return string.Empty;
                return s.Substring(0, n);
            }
            catch (Exception) { return string.Empty; }
        }

        private static void LogFit(bool truncated)
        {
            // 首次 + 每 20 次打一行：既看清"还在挤"，又不会把 runtime.log 刷爆
            int key = _shrinkHits + _truncHits;
            if (key <= 3 || key % 20 == 0)
            {
                try
                {
                    EconomyMod.Core.RuntimeLog.Log("[文本] 缩字命中 " + _shrinkHits + " 次 / 截断命中 " + _truncHits
                        + " 次" + (truncated ? "（本次截断）" : string.Empty));
                }
                catch (Exception) { }
            }
        }

        /// <summary>税率行计数：便宜核对"固定宽 56/56"是否真的固定。</summary>
        internal static void NoteTaxRow(bool pShrunk, float pBtnW)
        {
            try
            {
                _taxRows++;
                if (pShrunk) _taxShrinkHits++;
                // 节流：首行 + 每 8 行 + 缩字前 3 次命中各打一条，实机够核对、又不刷爆日志
                if (_taxRows <= 1 || _taxRows % 8 == 0 || _taxShrinkHits <= 3)
                {
                    int w = Mathf.RoundToInt(pBtnW);
                    EconomyMod.Core.RuntimeLog.Log("[税率行] 固定宽=" + w + "/" + w + " 标签缩字=" + _taxShrinkHits + " 次");
                }
            }
            catch (Exception) { }
        }

        // ───────────────────────── 基线记录 ─────────────────────────

        private static TextFitMark Mark(Text t)
        {
            var m = t.GetComponent<TextFitMark>();
            if (m == null) m = t.gameObject.AddComponent<TextFitMark>();
            return m;
        }

        // ───────────────────────── 2. PairRow ─────────────────────────

        /// <summary>
        /// 一行两段的标准写法：label 左对齐、value 右对齐。
        /// value 的右边界贴行右、宽度写死为数值列宽；label 的右边界 = 行右 − 数值列宽 − 间距。
        /// **两段靠锚点分列，不靠布局组抢宽度**，所以 value 左边界永远 ≥ label 右边界 + 间距。
        /// </summary>
        public static RectTransform PairRow(Transform parent, string label, string value,
            Font font, float labelSize, float valueSize, Color labelColor, Color valueColor,
            float rowH = 22f, float valueW = 0f, float gap = 0f, string name = "pair")
        {
            try
            {
                if (parent == null) return null;
                float vw = valueW > 0f ? valueW : DefaultValueW;
                float gp = gap > 0f ? gap : DefaultGap;
                var row = RowRoot(parent, name, rowH);
                BuildPair(row, label, value, font, labelSize, valueSize, labelColor, valueColor, vw, gp, 0f);
                return row;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 绝对定位版（KingdomPanelWindow / CityPanelWindow 用绝对坐标排版）：
        /// 行矩形按设计稿坐标摆好后，内部仍是同一套锚点分列。
        /// </summary>
        public static RectTransform PairRowAt(RectTransform parent, float x, float y, float w, float h,
            string label, string value,
            Font font, float labelSize, float valueSize, Color labelColor, Color valueColor,
            float valueW = 0f, float gap = 0f, string name = "pair")
        {
            try
            {
                if (parent == null) return null;
                float vw = valueW > 0f ? valueW : DefaultValueW;
                float gp = gap > 0f ? gap : DefaultGap;
                var go = new GameObject(name, typeof(RectTransform));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(parent, false);
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(S(x), -S(y));
                rt.sizeDelta = new Vector2(S(w), S(h));
                BuildPair(rt, label, value, font, labelSize, valueSize, labelColor, valueColor, vw, gp, w);
                return rt;
            }
            catch (Exception) { return null; }
        }

        private static RectTransform RowRoot(Transform parent, string name, float rowH)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);      // 横向拉满父级：宽度由父级决定，不与兄弟抢
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, S(rowH));
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = S(rowH);
            le.preferredHeight = S(rowH);
            le.flexibleHeight = 0f;
            return rt;
        }

        private static void BuildPair(RectTransform row, string label, string value, Font font,
            float labelSize, float valueSize, Color labelColor, Color valueColor,
            float pValueW, float pGap, float pKnownRowW)
        {
            float valueWPx = S(pValueW);
            float gapPx = S(pGap);

            // ── 数值列：钉在行右侧，宽度写死 ──
            var v = NewText(row, value, font, valueSize, valueColor, TextAnchor.MiddleRight, false);
            var vrt = v.rectTransform;
            vrt.anchorMin = new Vector2(1f, 0f);
            vrt.anchorMax = new Vector2(1f, 1f);
            vrt.pivot = new Vector2(1f, 0.5f);
            vrt.sizeDelta = new Vector2(valueWPx, 0f);
            vrt.anchoredPosition = Vector2.zero;

            // ── 标签：左边界 0，右边界 = 行右 − 数值列宽 − 间距 ──
            var l = NewText(row, label, font, labelSize, labelColor, TextAnchor.MiddleLeft, false);
            var lrt = l.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = new Vector2(-(valueWPx + gapPx), 0f);

            var auto = row.gameObject.AddComponent<TextFitAuto>();
            auto.PairLabel = l;
            auto.PairValue = v;
            auto.PairValueW = valueWPx;
            auto.PairGap = gapPx;
            auto.ExplicitW = pKnownRowW > 0f ? S(pKnownRowW) : 0f;
            auto.Kind = null;
            auto.Apply();
        }

        // ───────────────────────── 3. StackRow ─────────────────────────

        /// <summary>
        /// 上下两段的标准写法：title 一行、body 一行，各自一个 RectTransform、各有独立高度。
        /// body 行高 ≥ 字号 × 1.35，并按换行后的真实高度回写（长说明不会再压到下一行）。
        /// </summary>
        public static RectTransform StackRow(Transform parent, string title, string body,
            Font font, float titleSize, float bodySize, Color titleColor, Color bodyColor,
            float titleH = 22f, float gap = 2f, string name = "stack")
        {
            try
            {
                if (parent == null) return null;
                float bodyMinH = Mathf.Max(bodySize * BodyLineRatio, 16f);
                float totalH = (string.IsNullOrEmpty(title) ? 0f : titleH + gap) + bodyMinH;

                var go = new GameObject(name, typeof(RectTransform));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(parent, false);
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(0f, S(totalH));
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = S(totalH);
                le.preferredHeight = S(totalH);
                le.flexibleHeight = 0f;

                Text titleText = null;
                if (!string.IsNullOrEmpty(title))
                {
                    titleText = NewText(rt, title, font, titleSize, titleColor, TextAnchor.MiddleLeft, false);
                    var trt = titleText.rectTransform;
                    trt.anchorMin = new Vector2(0f, 1f);
                    trt.anchorMax = new Vector2(1f, 1f);
                    trt.pivot = new Vector2(0.5f, 1f);
                    trt.anchoredPosition = Vector2.zero;
                    trt.sizeDelta = new Vector2(0f, S(titleH));
                }

                var bodyText = NewText(rt, body, font, bodySize, bodyColor, TextAnchor.UpperLeft, false);
                bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;   // 正文允许换行
                var brt = bodyText.rectTransform;
                brt.anchorMin = new Vector2(0f, 1f);
                brt.anchorMax = new Vector2(1f, 1f);
                brt.pivot = new Vector2(0.5f, 1f);
                brt.anchoredPosition = new Vector2(0f, -(string.IsNullOrEmpty(title) ? 0f : S(titleH + gap)));
                brt.sizeDelta = new Vector2(0f, S(bodyMinH));

                var auto = go.AddComponent<StackAuto>();
                auto.Title = titleText;
                auto.Body = bodyText;
                auto.BodyMinH = S(bodyMinH);
                auto.TitleH = S(titleH);
                auto.Gap = S(gap);
                auto.Apply();
                return rt;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// 单段文字挂自动行高（池化行用）：文字换行几行，行就多高 —— 既不会被裁掉，也不会压到下一行。
        /// </summary>
        public static void WrapRow(GameObject row, Text body, float minH)
        {
            try
            {
                if (row == null || body == null) return;
                var auto = row.GetComponent<WrapAuto>();
                if (auto == null) auto = row.AddComponent<WrapAuto>();
                auto.Body = body;
                auto.MinH = minH;
                auto.Apply();
            }
            catch (Exception) { }
        }

        /// <summary>只有正文（说明行）：行高按换行后的真实高度算，不再写死 16/20 高。</summary>
        public static RectTransform BodyRow(Transform parent, string body, Font font, float bodySize,
            Color bodyColor, float gap = 0f, string name = "note")
        {
            return StackRow(parent, null, body, font, bodySize, bodySize, bodyColor, bodyColor, 0f, gap, name);
        }

        // ───────────────────────── 4. TriRow（税率行） ─────────────────────────

        /// <summary>
        /// 三段定宽行：标签（吃剩余宽度，超了缩字）+ 左按钮 + 右按钮。
        /// 按钮用锚点钉在行右，**宽度永不随文本变化**；标签右边界 = 行右 − 两个按钮 − 间距，
        /// 所以"按钮盖住标签"在结构上不可能。
        /// </summary>
        public static RectTransform TriRow(Transform parent, string label,
            string minusLabel, string plusLabel, Action onMinus, Action onPlus,
            Font font, float labelSize, Color labelColor, Color minusColor, Color plusColor,
            float rowH = 24f, float btnW = 56f, float btnH = 22f, bool plusEnabled = true, string kind = null)
        {
            try
            {
                if (parent == null) return null;
                var row = RowRoot(parent, "trirow", rowH);
                float bw = S(btnW), bh = S(btnH), gp = S(6f);

                // 两个按钮：右对齐锚点定位，宽度写死（不挂布局组、不吃弹性宽度）
                var plus = MakeFixedButton(row, plusLabel, font, plusColor, plusEnabled, onPlus, bw, bh, 0f);
                var minus = MakeFixedButton(row, minusLabel, font, minusColor, true, onMinus, bw, bh, -(bw + gp));

                var l = NewText(row, label, font, labelSize, labelColor, TextAnchor.MiddleLeft, false);
                var lrt = l.rectTransform;
                lrt.anchorMin = new Vector2(0f, 0f);
                lrt.anchorMax = new Vector2(1f, 1f);
                lrt.pivot = new Vector2(0f, 0.5f);
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = new Vector2(-(bw * 2f + gp * 2f), 0f);

                var auto = row.gameObject.AddComponent<TextFitAuto>();
                auto.PairLabel = l;
                auto.PairValue = null;
                auto.PairValueW = bw * 2f + gp * 2f;
                auto.PairGap = 0f;
                auto.Kind = kind;
                auto.BtnW = btnW;
                auto.Apply();

                if (plus == null || minus == null) { /* 按钮取不到不影响标签可见 */ }
                return row;
            }
            catch (Exception) { return null; }
        }

        private static Button MakeFixedButton(RectTransform row, string label, Font font, Color textColor,
            bool enabled, Action onClick, float w, float h, float offX)
        {
            try
            {
                var btn = UIHelpers.CreateButton(label ?? string.Empty, row, w, h, font, Color.white, FSp(12f));
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(1f, 0.5f);
                rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.sizeDelta = new Vector2(w, h);      // 尺寸唯一来源：参数，不读文本
                rt.anchoredPosition = new Vector2(offX, 0f);

                var txt = btn.GetComponentInChildren<Text>();
                if (txt != null)
                {
                    txt.color = enabled ? textColor : new Color(0.62f, 0.60f, 0.56f, 0.6f);
                    txt.fontStyle = FontStyle.Bold;
                    txt.alignment = TextAnchor.MiddleCenter;
                    txt.raycastTarget = false;
                    FitSingle(txt, Mathf.Max(8f, w - S(8f)));
                }
                btn.interactable = enabled;
                if (enabled && onClick != null)
                    btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });
                return btn;
            }
            catch (Exception) { return null; }
        }

        // ───────────────────────── 单段文本挂载 ─────────────────────────

        /// <summary>
        /// 给一个"自己就是文字"的对象挂上按自身宽度缩字/截断。
        /// pFixedW &gt; 0 用给定宽度（绝对定位排版：宽度已知）；否则等布局给出 rect.width。
        /// </summary>
        public static void FitSingle(Text t, float pFixedW)
        {
            try
            {
                if (t == null) return;
                var auto = t.GetComponent<TextFitAuto>();
                if (auto == null) auto = t.gameObject.AddComponent<TextFitAuto>();
                auto.Single = t;
                auto.PairLabel = null;
                auto.PairValue = null;
                auto.ExplicitW = pFixedW > 1f ? pFixedW : 0f;
                auto.Kind = null;
                auto.Apply();
            }
            catch (Exception) { }
        }

        private static Text NewText(Transform parent, string content, Font font, float designSize,
            Color color, TextAnchor anchor, bool bold)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = content ?? string.Empty;
            t.font = font;
            t.fontSize = FSp(designSize);
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            t.supportRichText = false;
            return t;
        }
    }

    /// <summary>每个 Text 的基线字号（FitText 的"反着来也回得去"就靠它）。</summary>
    internal sealed class TextFitMark : MonoBehaviour
    {
        public int BaseSize;
    }

    /// <summary>
    /// 布局定稿后再缩字：行宽要等父级布局算完才准，所以放到第一次拿到有效宽度时做，且只做一次。
    /// 行/文本被复用（池化）时 OnEnable 会复位，重新按当次文本量一遍。
    /// </summary>
    internal sealed class TextFitAuto : MonoBehaviour
    {
        public Text Single;
        public Text PairLabel;
        public Text PairValue;
        public float PairValueW;
        public float PairGap;
        public float ExplicitW;
        public string Kind;
        public float BtnW;

        private bool _done;
        private int _tries;

        private void OnEnable() { _done = false; _tries = 0; }

        private void LateUpdate()
        {
            if (_done) return;
            Apply();
        }

        /// <summary>已 Disable 的对象也要能用（池化复用时由调用方显式调）。</summary>
        public void Apply()
        {
            try
            {
                float w = ExplicitW;
                if (w <= 1f)
                {
                    var rt = transform as RectTransform;
                    if (rt != null) w = rt.rect.width;
                }
                // 宽度还没算出来：下一帧再试；连续 120 帧都拿不到宽度就放弃（防止隐藏面板里空转）
                if (w <= 1f) { if (++_tries > 120) _done = true; return; }

                bool shrunk = Fit(PairLabel, w - PairValueW - PairGap);
                Fit(PairValue, PairValueW);
                Fit(Single, w);

                if (Kind == "tax") TextLayout.NoteTaxRow(shrunk, BtnW);
                _done = true;
            }
            catch (Exception) { _done = true; }
        }

        private bool Fit(Text t, float maxW)
        {
            if (t == null) return false;
            int before = TextLayout.BaseSizeOf(t);
            float after = TextLayout.FitText(t, maxW);
            return after > 0f && after < before - 0.4f;
        }
    }

    /// <summary>
    /// 单段文字按**换行后的真实高度**撑开自己那一行（池化的说明行/事件行用）。
    /// 与 StackAuto 的分工：这里没有标题，只有一段允许换行的正文。
    /// </summary>
    internal sealed class WrapAuto : MonoBehaviour
    {
        public Text Body;
        public float MinH;

        private bool _done;
        private int _tries;

        private void OnEnable() { _done = false; _tries = 0; }

        private void LateUpdate()
        {
            if (_done) return;
            Apply();
        }

        public void Apply()
        {
            try
            {
                var rt = transform as RectTransform;
                if (rt == null) { _done = true; return; }
                if (rt.rect.width <= 1f) { if (++_tries > 120) _done = true; return; }
                if (Body == null) { _done = true; return; }

                float h = MinH > 0f ? MinH : Body.fontSize * TextLayout.BodyLineRatio;
                Body.horizontalOverflow = HorizontalWrapMode.Wrap;
                Body.verticalOverflow = VerticalWrapMode.Overflow;
                float pref = Body.preferredHeight;
                Body.verticalOverflow = VerticalWrapMode.Truncate;
                if (pref > h) h = Mathf.Ceil(pref) + 1f;

                rt.sizeDelta = new Vector2(rt.sizeDelta.x, h);
                var le = GetComponent<LayoutElement>();
                if (le != null) { le.minHeight = h; le.preferredHeight = h; }
                if (transform.parent != null) LayoutRebuilder.MarkLayoutForRebuild(transform.parent as RectTransform);
                _done = true;
            }
            catch (Exception) { _done = true; }
        }
    }

    /// <summary>上下两段：标题定高、正文按换行后的真实高度回写行高。</summary>
    internal sealed class StackAuto : MonoBehaviour
    {
        public Text Title;
        public Text Body;
        public float TitleH;
        public float BodyMinH;
        public float Gap;

        private bool _done;
        private int _tries;

        private void OnEnable() { _done = false; _tries = 0; }

        private void LateUpdate()
        {
            if (_done) return;
            Apply();
        }

        public void Apply()
        {
            try
            {
                var rt = transform as RectTransform;
                if (rt == null) { _done = true; return; }
                // 宽度还没算出来：下一帧再试；连续 120 帧都拿不到就放弃（防止隐藏面板里空转）
                if (rt.rect.width <= 1f) { if (++_tries > 120) _done = true; return; }

                float w = rt.rect.width;
                if (Title != null) TextLayout.FitText(Title, w);

                float bodyH = BodyMinH;
                if (Body != null)
                {
                    Body.horizontalOverflow = HorizontalWrapMode.Wrap;
                    Body.verticalOverflow = VerticalWrapMode.Overflow;   // 量高度时不能被裁剪影响
                    float pref = Body.preferredHeight;
                    Body.verticalOverflow = VerticalWrapMode.Truncate;
                    if (pref > bodyH) bodyH = Mathf.Ceil(pref) + 1f;
                    var brt = Body.rectTransform;
                    brt.sizeDelta = new Vector2(brt.sizeDelta.x, bodyH);
                }

                float total = (Title != null ? TitleH + Gap : 0f) + bodyH;
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, total);
                var le = GetComponent<LayoutElement>();
                if (le != null) { le.minHeight = total; le.preferredHeight = total; }

                if (transform.parent != null) LayoutRebuilder.MarkLayoutForRebuild(transform.parent as RectTransform);
                _done = true;
            }
            catch (Exception) { _done = true; }
        }
    }
}
