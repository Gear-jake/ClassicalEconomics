using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using EconomyMod.Core.Trust;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【信任度线 · 纸本页小组件】御前页的"国王信任"行 + 分段进度条、王命卡片的按钮行、
    /// 被门控挡下时的灰按钮 + 提示行，以及罢相行的"只退扮演一次"哨兵。
    ///
    /// 为什么单独一个文件而不全塞进 CabinetPaperWindow：
    ///   · 信任这块被三页共用（御前页展示、经济页税率门控、外交页宣战门控），
    ///     阈值/文案/配色只有一份来源才不会三处各写一个上限；
    ///   · 纸本页每页都有自己的私有 Row/Line/Action 助手，往里再塞控件会让 Rebuild 难读。
    ///
    /// 纪律：本文件**只读**信任内核；唯一的写动作是王命三按钮（走 TrustEngine 的 Accept/Delay/Decline）。
    /// 所有数值读取都包 try/catch —— UI 任何一帧都不许因为信任数据抛异常。
    /// </summary>
    internal static class TrustWidgets
    {
        // ===== 纸本页同款墨色 =====
        // 为什么复制色值：CabinetPaperWindow 的 Ink/Muted/Red/Gold 是私有静态字段，
        // 为了共用去改它们的可见性会把"配色属于版式"的边界弄乱，照抄一份最小。
        internal static readonly Color Ink = new Color32(28, 24, 18, 255);
        internal static readonly Color Muted = new Color32(78, 70, 56, 255);
        internal static readonly Color Red = new Color32(132, 30, 28, 255);
        internal static readonly Color Gold = new Color32(146, 108, 52, 255);
        internal static readonly Color Good = new Color32(40, 108, 72, 255);
        private static readonly Color BarEmpty = new Color32(212, 203, 178, 255);
        private static readonly Color BtnBg = new Color32(46, 54, 48, 255);
        private static readonly Color BtnBgOff = new Color32(196, 188, 166, 255);
        private static readonly Color BtnTextOff = new Color32(118, 110, 94, 255);

        /// <summary>进度条分段数：20 段 = 每段 5 分，正好与五档（每 20 分一档）的边界对齐。</summary>
        internal const int BarSegments = 20;

        // ===== 只读快照 =====

        /// <summary>一帧内要用的全部信任读数（读一次，页面里反复用，避免同一数值前后不一致）。</summary>
        internal struct Snapshot
        {
            internal bool Enabled;
            internal int Score;
            internal int Tier;
            internal string TierName;
            internal float TaxCap;      // 0~1 比例；总开关关闭时 1.0（无限制）
            internal bool CanRaiseTax;
            internal bool CanDeclareWar;
            internal bool DismissalPending;
            internal int DismissThreshold;
        }

        /// <summary>读取信任读数。任何一项读失败都退回"放行 + 中性值"，绝不让 UI 变严格或变空。</summary>
        internal static Snapshot Read()
        {
            var s = new Snapshot();
            s.TierName = "平常";
            s.TaxCap = 1f;
            s.CanRaiseTax = true;
            s.CanDeclareWar = true;

            try { s.Enabled = TrustEngine.Enabled; } catch (Exception) { s.Enabled = false; }
            try { s.Score = Mathf.Clamp(TrustEngine.Score, TrustEngine.ScoreMin, TrustEngine.ScoreMax); } catch (Exception) { }
            try { s.Tier = Mathf.Clamp(TrustEngine.TierIndex, 0, TrustEngine.TierCount - 1); } catch (Exception) { }
            try { var n = TrustEngine.TierName; if (!string.IsNullOrEmpty(n)) s.TierName = n; } catch (Exception) { }

            float cap = 1f;
            bool canTax = true;
            try { canTax = TrustEngine.CanRaiseTax(out cap); } catch (Exception) { cap = 1f; canTax = true; }
            if (cap < 0f) cap = 0f;
            if (cap > 1f) cap = 1f;
            s.TaxCap = cap;
            s.CanRaiseTax = canTax;

            try { s.CanDeclareWar = TrustEngine.CanDeclareWar; } catch (Exception) { s.CanDeclareWar = true; }
            try { s.DismissThreshold = TrustEngine.DismissThreshold; } catch (Exception) { }

            s.DismissalPending = ReadDismissalPending();
            return s;
        }

        /// <summary>档位配色：疑相/冷淡用印泥红，平常用墨，倚重金，心腹青绿。</summary>
        internal static Color TierColor(int tier)
        {
            if (tier <= 1) return Red;
            if (tier == 2) return Ink;
            if (tier == 3) return Gold;
            return Good;
        }

        // ===== 控件：御前页"国王信任" =====

        /// <summary>"国王信任" 一行：左标签 + "分数 · 档位"（右对齐、加粗，和纸本页 Line 同版式）。</summary>
        internal static GameObject ScoreRow(RectTransform col, Font font, Snapshot s)
        {
            var row = new GameObject("trust_score", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(col, false);
            row.AddComponent<LayoutElement>().preferredHeight = 22f;
            var hg = row.GetComponent<HorizontalLayoutGroup>();
            hg.childAlignment = TextAnchor.MiddleLeft;
            hg.childControlWidth = true;
            hg.childControlHeight = true;
            hg.childForceExpandWidth = true;
            hg.childForceExpandHeight = false;

            var label = UIHelpers.CreateText("国王信任", row.transform, 14f, Ink, font, 22f);
            Stretch(label);
            label.GetComponent<Text>().alignment = TextAnchor.MiddleLeft;
            label.AddComponent<LayoutElement>().flexibleWidth = 1f;

            string value = s.Enabled ? (s.Score + " · " + s.TierName) : "未启用";
            var val = UIHelpers.CreateText(value, row.transform, 14f, s.Enabled ? TierColor(s.Tier) : Muted, font, 22f);
            Stretch(val);
            var vt = val.GetComponent<Text>();
            vt.fontStyle = FontStyle.Bold;
            vt.alignment = TextAnchor.MiddleRight;
            var vle = val.AddComponent<LayoutElement>();
            vle.preferredWidth = 150f;
            vle.flexibleWidth = 0f;
            return row;
        }

        /// <summary>
        /// 分段进度条（纯色 20 段，不用渐变/贴图 —— 纸本页的视觉语言只有 1px 实心矩形）。
        /// 为什么用横向布局组分发宽度、而不是自己算像素：列宽由 VerticalLayoutGroup 在排版时才知道，
        /// 这里若写死像素宽度，窗口缩放/UI 缩放一变就会溢出或缩不满。
        /// </summary>
        internal static GameObject Bar(RectTransform col, Snapshot s)
        {
            var row = new GameObject("trust_bar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(col, false);
            row.AddComponent<LayoutElement>().preferredHeight = 14f;
            var hg = row.GetComponent<HorizontalLayoutGroup>();
            hg.spacing = 1f;
            hg.childAlignment = TextAnchor.MiddleLeft;
            hg.childControlWidth = true;
            hg.childControlHeight = true;
            hg.childForceExpandWidth = true;
            hg.childForceExpandHeight = false;

            int filled = s.Enabled ? Mathf.Clamp(Mathf.RoundToInt(s.Score / (float)TrustEngine.ScoreMax * BarSegments), 0, BarSegments) : 0;
            Color fill = TierColor(s.Tier);
            for (int i = 0; i < BarSegments; i++)
            {
                var seg = new GameObject("seg", typeof(RectTransform), typeof(Image));
                seg.transform.SetParent(row.transform, false);
                var le = seg.AddComponent<LayoutElement>();
                le.minWidth = 0f;
                le.preferredWidth = 0f;
                le.flexibleWidth = 1f;
                var img = seg.GetComponent<Image>();
                img.sprite = null;
                img.type = Image.Type.Simple;
                img.color = i < filled ? fill : BarEmpty;
                img.raycastTarget = false;
            }
            return row;
        }

        /// <summary>多行说明（12 号字）：按字数估算高度，避免 VerticalLayoutGroup 只按单行排布把第二行压掉。</summary>
        internal static GameObject Wrapped(RectTransform col, Font font, string text, float fontSize, Color color)
        {
            var host = new GameObject("tw", typeof(RectTransform));
            host.transform.SetParent(col, false);
            int chars = text == null ? 0 : text.Length;
            // 右栏可用宽约 330px；中文按 1.0~1.1 字宽估行数（估多了只是多一点留白，估少了才会压字）
            float perLine = Mathf.Max(8f, Mathf.Floor(330f / Mathf.Max(6f, fontSize * 1.1f)));
            int lines = Mathf.Max(1, Mathf.CeilToInt(chars / perLine));
            float h = lines * (fontSize + 8f);
            host.AddComponent<LayoutElement>().preferredHeight = h;
            var go = UIHelpers.CreateText(text, host.transform, fontSize, color, font, h);
            Stretch(go);
            var t = go.GetComponent<Text>();
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return host;
        }

        /// <summary>警示行（如"国王正在考虑罢免你"）：一行红字、加粗，不占多行。</summary>
        internal static GameObject Alert(RectTransform col, Font font, string text)
        {
            var host = new GameObject("alert", typeof(RectTransform));
            host.transform.SetParent(col, false);
            host.AddComponent<LayoutElement>().preferredHeight = 22f;
            var go = UIHelpers.CreateText(text, host.transform, 13f, Red, font, 22f);
            Stretch(go);
            var t = go.GetComponent<Text>();
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return host;
        }

        /// <summary>
        /// 一行按钮（26 高）。enabled=false 时画成灰底灰字且不可点，并在下面附一行原因（红字）。
        /// 为什么不让调用方各自 try/catch 点击：按钮回调一旦抛异常，UGUI 会把异常记到 Console 里刷屏；
        /// 这里统一吞掉（模组纪律：UI 事件不许把异常抛回游戏）。
        /// </summary>
        internal static GameObject ActionRow(RectTransform col, Font font, string label, bool enabled, string note, Action onClick)
        {
            bool hasNote = !string.IsNullOrEmpty(note);
            var host = new GameObject("act", typeof(RectTransform), typeof(VerticalLayoutGroup));
            host.transform.SetParent(col, false);
            var v = host.GetComponent<VerticalLayoutGroup>();
            v.spacing = 2f;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            host.AddComponent<LayoutElement>().preferredHeight = hasNote ? 46f : 26f;

            var btn = UIHelpers.CreateButton(label, host.transform, -1f, 26f, font, BtnBg, 14f);
            // 纸本页的老坑：button_9slice + Sliced 在托管画布上会退化成近全黑条，这里一律换纯色底。
            var bg = btn.GetComponent<Image>();
            if (bg != null)
            {
                bg.sprite = null;
                bg.type = Image.Type.Simple;
                bg.color = enabled ? BtnBg : BtnBgOff;
            }
            var txt = btn.GetComponentInChildren<Text>();
            if (txt != null)
            {
                txt.color = enabled ? Color.white : BtnTextOff;
                txt.fontStyle = FontStyle.Bold;
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                txt.transform.SetAsLastSibling();
            }
            btn.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
            btn.interactable = enabled;
            if (enabled && onClick != null)
                btn.onClick.AddListener(() => { try { onClick(); } catch (Exception) { } });

            if (hasNote)
            {
                var ng = UIHelpers.CreateText(note, host.transform, 11f, enabled ? Muted : Red, font, 18f);
                Stretch(ng);
                var nt = ng.GetComponent<Text>();
                nt.alignment = TextAnchor.MiddleLeft;
                nt.horizontalOverflow = HorizontalWrapMode.Wrap;
                ng.AddComponent<LayoutElement>().preferredHeight = 18f;
            }
            return host;
        }

        // ===== 门控提示（税率）=====

        /// <summary>
        /// 加税被拦的理由（null = 可以加）。
        /// 为什么按"下一步会不会越界"判、而不是只看当前值：税率按钮是 ±5%/±2% 的步进，
        /// 只看当前值会让玩家在 28% 时点一下跳到 33%（越过 30% 上限）—— 门控形同虚设。
        /// </summary>
        internal static string TaxBlockReason(Snapshot s, float currentRate, float stepRate)
        {
            try
            {
                if (!s.CanRaiseTax) return "信任不足（" + s.TierName + "）：国王不准加税";
                int capPct = Mathf.RoundToInt(s.TaxCap * 100f);
                if (currentRate >= s.TaxCap - 0.0001f) return "已达信任上限 " + capPct + "%";
                if (currentRate + stepRate > s.TaxCap + 0.0001f) return "再加税将超过信任上限 " + capPct + "%";
                return null;
            }
            catch (Exception) { return null; }
        }

        // ===== 王命（只读展示 + 三个落地动作）=====

        /// <summary>
        /// 取当前王命的**副本**用于展示。为什么强调副本：RoyalDirective 是 struct，
        /// TrustEngine.Directive 返回的只是快照；在副本上点 Accept/Delay 不会影响存档里的那一条，
        /// 所以三个按钮必须走 TrustEngine.AcceptDirective / DelayDirective / DeclineDirective。
        /// </summary>
        internal static bool TryReadDirective(out RoyalDirective directive)
        {
            directive = default(RoyalDirective);
            try
            {
                var copy = TrustEngine.Directive;
                if (!copy.Active) return false;
                directive = copy;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>王命卡片正文：第一行目标、第二行期限与接旨状态。</summary>
        internal static string DirectiveText(RoyalDirective d)
        {
            int year = 0;
            try { year = Date.getCurrentYear(); } catch (Exception) { }
            string goal;
            try { goal = GoalText(d); } catch (Exception) { goal = "（王命内容读取失败）"; }

            string term;
            if (d.DeadlineYear > 0)
            {
                int left = d.DeadlineYear - year;
                term = "期限：第 " + d.DeadlineYear + " 年" + (left > 0 ? ("（还剩 " + left + " 年）") : "（已到期限年）");
            }
            else term = "期限：未定";

            term += d.Accepted ? " · 已接旨" : " · 尚未接旨";
            return goal + "\n" + term;
        }

        /// <summary>按模板拼目标文案（数值全部来自 TrustEngine 的公开只读探针）。</summary>
        private static string GoalText(RoyalDirective d)
        {
            switch (d.Kind)
            {
                case RoyalDirectiveKind.TreasuryTarget:
                    {
                        string now = string.Empty;
                        try { now = "（现 " + TrustEngine.TreasuryNow().ToString("N0") + " 金）"; } catch (Exception) { }
                        return "国库达到 " + d.TargetValue.ToString("N0") + " 金" + now;
                    }
                case RoyalDirectiveKind.Conquest:
                    {
                        string city = "（未指定城市）";
                        try { city = CityNameOf(d.TargetCityId); } catch (Exception) { }
                        return "夺下 " + city;
                    }
                case RoyalDirectiveKind.StabilityPact:
                    {
                        string now = string.Empty;
                        try { now = "（现稳定 " + TrustEngine.StabilityNow() + " · 民怨 " + TrustEngine.PressureNow() + "）"; } catch (Exception) { }
                        return "稳定度达 " + d.TargetValue + " 且民怨低于 40" + now;
                    }
                case RoyalDirectiveKind.CommercePact:
                    {
                        string now = string.Empty;
                        try { now = "（现 " + TrustEngine.PactCount() + " 项）"; } catch (Exception) { }
                        return "达成 " + d.TargetValue + " 项通商协定且国库年内净增" + now;
                    }
                default:
                    return "国王没有新的要求";
            }
        }

        /// <summary>目标城名（好战王命展示用）：找不到就退成城市编号，绝不抛。</summary>
        private static string CityNameOf(long cityId)
        {
            try
            {
                if (cityId == 0L) return "（未指定城市）";
                var world = World.world;
                var cities = world != null ? world.cities : null;
                var list = cities != null ? cities.list : null;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var c = list[i];
                        if (c == null || c.data == null || c.data.id != cityId) continue;
                        string n = null;
                        try { n = c.name; } catch (Exception) { }
                        return string.IsNullOrEmpty(n) ? ("城市 #" + cityId) : n;
                    }
                }
            }
            catch (Exception) { }
            return "城市 #" + cityId;
        }

        /// <summary>接旨：走 TrustEngine（见 TryReadDirective 的值语义说明）。返回 false = 当前没有王命。</summary>
        internal static bool AcceptDirective()
        {
            try { return TrustEngine.AcceptDirective(); } catch (Exception) { return false; }
        }

        /// <summary>请求延期：-5 信任、最多一次（扣减由 TrustEngine 负责）。</summary>
        internal static bool DelayDirective()
        {
            try { return TrustEngine.DelayDirective(); } catch (Exception) { return false; }
        }

        /// <summary>拒绝王命：-15 信任，随后重排下一条。</summary>
        internal static bool DeclineDirective()
        {
            try { return TrustEngine.DeclineDirective(); } catch (Exception) { return false; }
        }

        // ===== 罢相：读标志 + 只退一次 =====

        private static bool _pendingProbed;
        private static MethodInfo _pendingMethod;
        private static PropertyInfo _pendingProperty;
        private static bool _exitRequested;

        /// <summary>
        /// 读"罢相待处理"标志。
        /// 为什么要反射兜底：信任内核目前只暴露 <c>TrustEngine.DismissalPending</c> 属性，
        /// 而接线方约定里也有 <c>IsDismissalPending()</c> 这种方法形态；本文件不允许改 Core，
        /// 所以按"有方法用方法、没有就退回属性"探测一次并缓存 —— 两种签名哪个先落地都不会编译失败。
        /// </summary>
        private static bool ReadDismissalPending()
        {
            try
            {
                var type = typeof(TrustEngine);
                if (!_pendingProbed)
                {
                    _pendingProbed = true;
                    _pendingMethod = type.GetMethod("IsDismissalPending", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    _pendingProperty = type.GetProperty("DismissalPending", BindingFlags.Public | BindingFlags.Static);
                }
                if (_pendingMethod != null)
                {
                    var v = _pendingMethod.Invoke(null, null);
                    if (v is bool) return (bool)v;
                }
                if (_pendingProperty != null)
                {
                    var v = _pendingProperty.GetValue(null, null);
                    if (v is bool) return (bool)v;
                }
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>
        /// 罢相是否已待处理（供 UI 判断要不要画红字）。
        /// </summary>
        internal static bool IsDismissalPending() { return ReadDismissalPending(); }

        /// <summary>
        /// 领一次"退扮演"许可：同一场罢相只放行一次（重复 Rebuild 不会反复退扮演）。
        /// 为什么在"不待处理"时复位：玩家若被接线方 ClearDismissal 后重新得宠，将来再触发罢相应当还能生效。
        /// </summary>
        internal static bool TryBeginDismissalExit()
        {
            try
            {
                if (!ReadDismissalPending()) { _exitRequested = false; return false; }
                if (_exitRequested) return false;
                _exitRequested = true;
                return true;
            }
            catch (Exception) { return false; }
        }

        private static void Stretch(GameObject go)
        {
            if (go == null) return;
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
