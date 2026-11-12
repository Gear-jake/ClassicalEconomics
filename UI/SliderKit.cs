using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2-E】通用数值滑条工具：**原生 <see cref="Slider"/>** + 四层纯色 Image。只做控件，不知道业务。
    ///
    /// 纪律（每条都是踩过的坑，改前先读）：
    ///   1. **零素材 / 零 EventTrigger / 零预制体**：轨道 / 填充 / 手柄全是 <see cref="Image"/> 染色，
    ///      不加载任何 Sprite，不 Instantiate 原版窗口预制体。
    ///   2. **绝不使用原版那套滑块控件**：它的派生类在按下时会去摸「当前原版窗口」的滚动条，
    ///      而本模组的悬浮窗**不是**原版窗口 ⇒ 会触发暂停链路。只用 `UnityEngine.UI.Slider`。
    ///   3. **容器是 VerticalLayoutGroup（childControlHeight = true）⇒ 每行必须自带
    ///      <see cref="LayoutElement"/> 高度**，否则整行被压成 0 高（滑条"看不见"）。
    ///   4. **回写一律 <see cref="Slider.SetValueWithoutNotify"/>**：程序同步数值时不得触发
    ///      `onValueChanged`（否则拖拽中会递归回写、或把玩家正在拖的手柄拉回去）。
    ///   5. **拖动抑制**：内容区是 <see cref="ScrollRect"/> 时，拖滑条会顺手把列表一起滚。
    ///      本文件的 <see cref="SliderScrollGuard"/> 挂在滑条自身：
    ///        · 它实现 `IBeginDragHandler` ⇒ 拖拽链在滑条这一层终止，**不再冒泡**给父级 ScrollRect；
    ///        · 再叠一层保守做法：按下 / 开拖时临时把 `ScrollRect.horizontal/vertical` 关掉，
    ///          松手 / 结束拖拽（或行被回收）时恢复。
    ///      滑条不可交互时守卫 `enabled = false`（Unity 不把事件派发给停用的 Behaviour），列表照常能滚。
    ///   6. 尺寸 / 字号一律由调用方按 `ui_scale` 算好传进来（<c>scale</c> 参数）；
    ///      本文件不读任何配置，便于在任意窗口复用。
    /// </summary>
    internal static class SliderKit
    {
        // 行高 / 标签 / 数值 / 轨道 / 手柄的基础像素（乘 scale）
        private const float RowHeightPx = 30f;
        private const float LabelWidthPx = 88f;
        private const float ValueWidthPx = 44f;
        private const float TrackThicknessPx = 6f;
        private const float HandleWidthPx = 12f;
        private const float HandleHeightPx = 18f;
        private const float MinSliderWidthPx = 90f;

        /// <summary>一根滑条行的元件引用（行对象由调用方放进窗口的行池管理生命周期）。</summary>
        internal sealed class Row
        {
            internal GameObject Root;
            internal Slider Slider;
            internal Text LabelText;
            internal Text ValueText;
            internal SliderScrollGuard Guard;
            internal ScrollRect Scroll;
            /// <summary>右侧数值的后缀（如 <c>"%"</c>），构造时给定。</summary>
            internal string ValueSuffix = "";
        }

        /// <summary>
        /// 造一根滑条行（**只造一次**，之后用 <see cref="Bind"/> 改数值 / 回调 / 可用性）。
        /// 返回 null 表示构造失败（异常已吞掉，调用方跳过本行即可）。
        /// </summary>
        internal static Row CreateRow(Transform parent, Font font, float scale, string rowName,
            string label, string valueSuffix)
        {
            try
            {
                if (parent == null) return null;
                if (scale <= 0.01f) scale = 1f;
                float rowH = RowHeightPx * scale;

                var row = new Row();

                // ── 行容器：横向自动排布 + 显式高度（纪律 3）──
                var root = new GameObject(rowName, typeof(RectTransform),
                    typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                root.transform.SetParent(parent, false);
                var le = root.GetComponent<LayoutElement>();
                le.minHeight = rowH;
                le.preferredHeight = rowH;
                var h = root.GetComponent<HorizontalLayoutGroup>();
                h.spacing = 6f;
                h.childAlignment = TextAnchor.MiddleLeft;
                h.childControlWidth = true;
                h.childControlHeight = true;
                h.childForceExpandWidth = false;
                h.childForceExpandHeight = false;
                row.Root = root;

                // ── ① 左：标签 ──
                var lab = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
                lab.transform.SetParent(root.transform, false);
                var labLe = lab.GetComponent<LayoutElement>();
                labLe.minWidth = LabelWidthPx * scale;
                labLe.preferredWidth = LabelWidthPx * scale;
                labLe.minHeight = rowH;
                labLe.preferredHeight = rowH;
                var lt = lab.GetComponent<Text>();
                lt.text = label ?? "";
                lt.font = font;
                lt.fontSize = Mathf.Max(2, Mathf.RoundToInt(11f * scale));
                lt.color = UIStyles.TextPrimary;
                lt.alignment = TextAnchor.MiddleLeft;
                lt.horizontalOverflow = HorizontalWrapMode.Overflow;
                lt.verticalOverflow = VerticalWrapMode.Overflow;
                lt.raycastTarget = false;
                row.LabelText = lt;

                // ── ② 中：滑条本体（透明命中层 + Slider + 拖动守卫）──
                var sgo = new GameObject("Slider", typeof(RectTransform), typeof(Image),
                    typeof(Slider), typeof(SliderScrollGuard));
                sgo.transform.SetParent(root.transform, false);
                var sgoLe = sgo.GetComponent<LayoutElement>();
                if (sgoLe == null) sgoLe = sgo.AddComponent<LayoutElement>();
                sgoLe.minWidth = MinSliderWidthPx * scale;
                sgoLe.flexibleWidth = 1f;
                sgoLe.minHeight = rowH;
                sgoLe.preferredHeight = rowH;
                var hit = sgo.GetComponent<Image>();
                // 命中层几乎全透明但必须吃射线（点轨道任意位置都能改值）。
                hit.color = new Color(1f, 1f, 1f, 0.001f);
                hit.raycastTarget = true;

                // 轨道（Background）
                var bg = NewImage(sgo.transform, "Background",
                    new Color(0.30f, 0.28f, 0.24f, 1f), TrackThicknessPx * scale);
                bg.name = "Background";
                // 填充（FillArea → Fill，锚点由 Slider 运行时改 anchorMax.x）
                var fa = NewContainer(sgo.transform, "FillArea", TrackThicknessPx * scale, 4f * scale);
                var fill = NewImage(fa.transform, "Fill", UIStyles.AccentGold, TrackThicknessPx * scale);
                Stretch(fill.gameObject);
                // 手柄（HandleArea → Handle）
                var ha = NewContainer(sgo.transform, "HandleArea", rowH, 8f * scale);
                var handle = NewImage(ha.transform, "Handle", UIStyles.Silver,
                    HandleHeightPx * scale, HandleWidthPx * scale);

                var slider = sgo.GetComponent<Slider>();
                slider.transition = Selectable.Transition.None;   // 不吃按键/悬停动画，纯色自管
                slider.direction = Slider.Direction.LeftToRight;
                slider.fillRect = fill.rectTransform;
                slider.handleRect = handle.rectTransform;
                slider.targetGraphic = handle;
                row.Slider = slider;

                var guard = sgo.GetComponent<SliderScrollGuard>();
                guard.Target = slider;
                guard.Scroll = parent.GetComponentInParent<ScrollRect>();
                row.Guard = guard;
                row.Scroll = guard.Scroll;

                // ── ③ 右：数值文本 ──
                var val = new GameObject("Value", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
                val.transform.SetParent(root.transform, false);
                var valLe = val.GetComponent<LayoutElement>();
                valLe.minWidth = ValueWidthPx * scale;
                valLe.preferredWidth = ValueWidthPx * scale;
                valLe.minHeight = rowH;
                valLe.preferredHeight = rowH;
                var vt = val.GetComponent<Text>();
                vt.text = "";
                vt.font = font;
                vt.fontSize = Mathf.Max(2, Mathf.RoundToInt(11f * scale));
                vt.color = UIStyles.Gold;
                vt.alignment = TextAnchor.MiddleRight;
                vt.horizontalOverflow = HorizontalWrapMode.Overflow;
                vt.verticalOverflow = VerticalWrapMode.Overflow;
                vt.raycastTarget = false;
                row.ValueText = vt;

                row.ValueSuffix = valueSuffix ?? "";
                return row;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 滑条行构造失败（已跳过该行）: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// 把一根已存在的滑条行绑到「当前数值 + 当前回调 + 是否可交互」。
        /// 每轮刷新都调用：内部先 `RemoveAllListeners()`，不会重复叠加回调。
        /// </summary>
        internal static void Bind(Row row, float minValue, float maxValue, bool wholeNumbers,
            float value, bool interactable, Action<float> onChanged)
        {
            if (row == null || row.Slider == null) return;
            try
            {
                if (maxValue <= minValue) maxValue = minValue + 1f;
                var s = row.Slider;
                s.minValue = minValue;
                s.maxValue = maxValue;
                s.wholeNumbers = wholeNumbers;
                s.interactable = interactable;
                // ★ 程序回写一律跳过 onValueChanged（纪律 4）
                s.SetValueWithoutNotify(Mathf.Clamp(value, minValue, maxValue));

                if (row.Guard != null) row.Guard.enabled = interactable;
                if (row.LabelText != null)
                    row.LabelText.color = interactable ? UIStyles.TextPrimary : UIStyles.TextMuted;
                if (row.ValueText != null)
                    row.ValueText.color = interactable ? UIStyles.Gold : UIStyles.TextMuted;
                if (s.fillRect != null)
                {
                    var fi = s.fillRect.GetComponent<Image>();
                    if (fi != null) fi.color = interactable ? UIStyles.AccentGold : UIStyles.TextMuted;
                }
                if (s.handleRect != null)
                {
                    var hi = s.handleRect.GetComponent<Image>();
                    if (hi != null) hi.color = interactable ? UIStyles.Silver : UIStyles.TextMuted;
                }

                UpdateValueText(row);

                s.onValueChanged.RemoveAllListeners();
                if (interactable && onChanged != null)
                {
                    s.onValueChanged.AddListener(delegate (float v)
                    {
                        UpdateValueText(row);
                        try { onChanged(v); } catch (Exception) { }
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 滑条绑定失败（已忽略本次绑定）: " + e.Message);
            }
        }

        /// <summary>仅刷新右侧数值文本（程序改了数值但没走 <see cref="Bind"/> 时用）。</summary>
        internal static void UpdateValueText(Row row)
        {
            if (row == null || row.ValueText == null || row.Slider == null) return;
            try
            {
                row.ValueText.text = Mathf.RoundToInt(row.Slider.value).ToString() + row.ValueSuffix;
            }
            catch (Exception) { }
        }

        /// <summary>改标签文字（语言切换后重刷用）。</summary>
        internal static void SetLabel(Row row, string label)
        {
            if (row == null || row.LabelText == null) return;
            row.LabelText.text = label ?? "";
        }

        // ───────────────────────── 内部构件 ─────────────────────────

        /// <summary>轨道 / 填充：横向拉满、纵向定厚、居中；给 <paramref name="fixedWidth"/> 时改成居中定尺（手柄用）。</summary>
        private static Image NewImage(Transform parent, string name, Color color, float thickness,
            float fixedWidth = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, thickness);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            if (fixedWidth > 0f)   // 手柄：居中定尺，位置由 Slider 写 anchoredPosition
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(fixedWidth, thickness);
            }
            return img;
        }

        /// <summary>FillArea / HandleArea：横向拉满的中间层，左右各留一点内缩。</summary>
        private static GameObject NewContainer(Transform parent, string name, float height, float insetX)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(-insetX, height);
            return go;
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

    /// <summary>
    /// 【2-E】滑条拖拽守卫（挂在滑条 GameObject 上）：
    ///   · 实现 Begin/Drag/EndDrag ⇒ 拖拽链在滑条这一层终止，父级 ScrollRect 的 `OnBeginDrag` 收不到；
    ///   · 同时按最保守写法临时关掉 ScrollRect 的横 / 竖滚动，松手（或行被回收）恢复；
    ///   · 滑条不可交互时本组件被 `enabled = false`：Unity 不会把事件派发给停用的 Behaviour，
    ///     于是列表照常可以拖动滚动。
    /// </summary>
    internal sealed class SliderScrollGuard : MonoBehaviour, IBeginDragHandler, IDragHandler,
        IEndDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        internal Slider Target;
        internal ScrollRect Scroll;

        private bool _applied;
        private bool _savedHorizontal;
        private bool _savedVertical;

        private bool Interactive()
        {
            return Target != null && Target.IsInteractable();
        }

        private void SuppressScroll()
        {
            if (_applied || Scroll == null) return;
            _savedHorizontal = Scroll.horizontal;
            _savedVertical = Scroll.vertical;
            Scroll.horizontal = false;
            Scroll.vertical = false;
            _applied = true;
        }

        private void RestoreScroll()
        {
            if (!_applied) return;
            _applied = false;
            if (Scroll == null) return;
            Scroll.horizontal = _savedHorizontal;
            Scroll.vertical = _savedVertical;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Interactive()) SuppressScroll();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Interactive()) SuppressScroll();
        }

        /// <summary>空实现 = 吃掉拖拽（<see cref="Slider"/> 自己那份 OnDrag 在同一个 GameObject 上，照常执行）。</summary>
        public void OnDrag(PointerEventData eventData) { }

        public void OnPointerUp(PointerEventData eventData) { RestoreScroll(); }

        public void OnEndDrag(PointerEventData eventData) { RestoreScroll(); }

        private void OnDisable() { RestoreScroll(); }

        private void OnDestroy() { RestoreScroll(); }
    }
}
