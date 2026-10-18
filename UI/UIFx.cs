using System;
using System.Collections;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【W6.2 · 2026-10-18】UI 动效工具（淡入淡出 / 滑入 / 弹出）。
    ///
    /// 用户要求（原话）：「有点小，而且没有动画」→ 选中「2-B 切换面板交叉淡入」「2-D 侧栏滑入动画」。
    ///
    /// 三条硬约束：
    ///   ① **不引第三方库**（游戏自带 DOTween 但我们不用）：全部用协程 + `Mathf.SmoothStep`；
    ///   ② **走 `Time.unscaledDeltaTime`**：游戏暂停时 UI 仍能动（暂停是我们自己造成的，不能把自己冻住）；
    ///   ③ **动画可关**：<see cref="AnimationsEnabled"/> 为 false 时**立刻落到终态**并同步回调 ——
    ///      这样"关动画"不会让任何状态机卡在中间态（门禁断言这条）。
    ///
    /// 失败安全：任何异常都吞掉并落到终态（UI 动效不许把面板卡成半透明）。
    /// </summary>
    internal sealed class UIFx : MonoBehaviour
    {
        private static UIFx _runner;

        /// <summary>动画总开关（设置窗口可关；关掉后所有动效立即落终态）。</summary>
        internal static bool AnimationsEnabled = true;

        /// <summary>时长系数（设置窗口可调，1 = 默认）。</summary>
        internal static float DurationScale = 1f;

        internal const float FadeInDuration = 0.15f;    // 面板打开：淡入 + 缩放 0.96→1.0
        internal const float FadeInStartAlpha = 0f;     // 淡入**起点**：必须写死，不能取当前值
        internal const float FadeInStartScale = 0.96f;  // 缩放**起点**：同上
        internal const float FadeOutDuration = 0.08f;   // 面板关闭：淡出
        internal const float SlideDuration = 0.18f;     // 侧栏展开/收起 / 首次滑入
        // 【2026-10-18 用户要求】面板一律**从右侧滑入滑出**（用户原话：「我现在想要的动画是所有面板
        // 从右侧滑入滑出，右侧打开时可以直接收回」）。起点算到"面板完全在屏幕右边缘之外"，
        // 与各窗口自己的 anchor/pivot 无关（用世界角点换算到画布坐标，见 OffScreenDeltaX）。
        internal const float PanelSlideInDuration = 0.22f;
        internal const float PanelSlideOutDuration = 0.16f;

        private static UIFx Runner()
        {
            if (_runner != null) return _runner;
            var go = new GameObject("EconomyUIFx");
            DontDestroyOnLoad(go);
            _runner = go.AddComponent<UIFx>();
            return _runner;
        }

        private static float Dur(float pSeconds)
        {
            float d = pSeconds * Mathf.Clamp(DurationScale, 0.2f, 3f);
            return Mathf.Max(0.01f, d);
        }

        private static void Run(IEnumerator pCo)
        {
            try { Runner().StartCoroutine(pCo); }
            catch (System.Exception) { }
        }

        // ───────────────────────── 淡入 / 淡出 ─────────────────────────

        /// <summary>淡入（0→1）+ 轻微放大（0.96→1.0）。终态一定会被写上。</summary>
        internal static void FadeIn(CanvasGroup pGroup, RectTransform pRect = null, float pDuration = FadeInDuration)
        {
            if (pGroup == null) return;
            if (!AnimationsEnabled) { ApplyVisible(pGroup, pRect, 1f, 1f); return; }
            Run(FadeInCo(pGroup, pRect, Dur(pDuration)));
        }

        private static IEnumerator FadeInCo(CanvasGroup pGroup, RectTransform pRect, float pDur)
        {
            float t = 0f;
            // 【2026-10-18 修】起点必须**写死**：面板首次显示时 alpha 本来就是 1、scale 本来就是 1，
            // 若从"当前值"补间，补间 1→1 等于什么都没发生（用户实机反馈"面板和内阁没有动画"）。
            float startAlpha = FadeInStartAlpha;
            float startScale = FadeInStartScale;
            pGroup.alpha = startAlpha;
            if (pRect != null) pRect.localScale = Vector3.one * startScale;
            while (t < pDur)
            {
                if (pGroup == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / pDur));
                pGroup.alpha = Mathf.Lerp(startAlpha, 1f, k);
                if (pRect != null) pRect.localScale = Vector3.one * Mathf.Lerp(startScale, 1f, k);
                yield return null;
            }
            if (pGroup == null) yield break;
            ApplyVisible(pGroup, pRect, 1f, 1f);
        }

        /// <summary>淡出（当前→0），结束后执行 <paramref name="pOnDone"/>（通常是把面板 SetActive(false)）。</summary>
        internal static void FadeOut(CanvasGroup pGroup, Action pOnDone, float pDuration = FadeOutDuration)
        {
            if (pGroup == null) { if (pOnDone != null) pOnDone(); return; }
            if (!AnimationsEnabled)
            {
                pGroup.alpha = 0f;
                if (pOnDone != null) pOnDone();
                return;
            }
            Run(FadeOutCo(pGroup, pOnDone, Dur(pDuration)));
        }

        private static IEnumerator FadeOutCo(CanvasGroup pGroup, Action pOnDone, float pDur)
        {
            float t = 0f;
            float startAlpha = pGroup.alpha;
            while (t < pDur)
            {
                if (pGroup == null) break;
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / pDur));
                pGroup.alpha = Mathf.Lerp(startAlpha, 0f, k);
                yield return null;
            }
            try { if (pOnDone != null) pOnDone(); } catch (System.Exception) { }
        }

        private static void ApplyVisible(CanvasGroup pGroup, RectTransform pRect, float pAlpha, float pScale)
        {
            try
            {
                if (pGroup != null) { pGroup.alpha = pAlpha; pGroup.interactable = pAlpha > 0.5f; pGroup.blocksRaycasts = pAlpha > 0.5f; }
                if (pRect != null) pRect.localScale = Vector3.one * pScale;
            }
            catch (System.Exception) { }
        }

        // ───────────────────────── 滑入 / 滑出 ─────────────────────────

        // ───────────────────────── 面板：从右侧滑入 / 滑出 ─────────────────────────

        /// <summary>
        /// 把面板**完全推到画布右边缘之外**所需的 x 位移（画布坐标单位）。
        ///
        /// 用世界角点换算：各窗口的 anchor/pivot 各不相同（富豪榜锚在右侧、设置窗居中…），
        /// 直接按 anchoredPosition 加减会算错，所以取"面板左下角在画布里的 x"与"画布右边缘"之差。
        /// 换算在**画布本地坐标**里做，天然免疫 CanvasScaler 的 scaleFactor。
        /// </summary>
        internal static float OffScreenDeltaX(RectTransform pPanel)
        {
            try
            {
                if (pPanel == null) return 240f;
                var canvas = pPanel.GetComponentInParent<Canvas>();
                var canvasRt = canvas != null ? canvas.GetComponent<RectTransform>() : null;
                if (canvasRt == null) return pPanel.rect.width + 240f;
                var corners = new Vector3[4];
                pPanel.GetWorldCorners(corners);                       // 0=左下 1=左上 2=右上 3=右下
                float leftX = canvasRt.InverseTransformPoint(corners[0]).x;
                float need = (canvasRt.rect.xMax - leftX) + 32f;       // 再加一点余量，避免边缘露白
                return Mathf.Max(pPanel.rect.width, need);
            }
            catch (System.Exception) { return 240f; }
        }

        /// <summary>
        /// 面板从屏幕右侧滑入：起点在屏幕外，终点是**调用方给的停靠位置** <paramref name="pRestX"/>。
        ///
        /// 为什么必须显式传停靠位置（而不是读当前 anchoredPosition）：收回动画还没跑完时用户又点开，
        /// 当前位置在屏幕外/半途 —— 拿它当终点会把面板滑到错位置。停靠位置由窗口自己记住
        /// （<c>FloatingWindow._restingX</c>），与动画状态无关。
        /// </summary>
        internal static void SlideInFromRight(RectTransform pPanel, float pRestX, Action pOnDone = null)
        {
            if (pPanel == null) { if (pOnDone != null) pOnDone(); return; }
            float y = pPanel.anchoredPosition.y;
            if (!AnimationsEnabled)
            {
                pPanel.anchoredPosition = new Vector2(pRestX, y);      // 关动画：直接落位（不留在屏幕外）
                if (pOnDone != null) pOnDone();
                return;
            }
            float dist = OffScreenDeltaX(pPanel);
            Run(SlideXCo(pPanel, pRestX + dist, pRestX, pOnDone, Dur(PanelSlideInDuration)));
        }

        /// <summary>面板向右滑出（收回）：终点在屏幕外，跑完把位置复位到停靠点，再由调用方隐藏。</summary>
        internal static void SlideOutToRight(RectTransform pPanel, float pRestX, Action pOnDone = null)
        {
            if (pPanel == null) { if (pOnDone != null) pOnDone(); return; }
            float y = pPanel.anchoredPosition.y;
            if (!AnimationsEnabled)
            {
                pPanel.anchoredPosition = new Vector2(pRestX, y);      // 关动画：位置复原，交给调用方隐藏
                if (pOnDone != null) pOnDone();
                return;
            }
            float dist = OffScreenDeltaX(pPanel);
            Run(SlideXCo(pPanel, pRestX, pRestX + dist, () =>
            {
                // 复位到停靠点：这样下次滑入一定从正确位置出发（即使这次被打断）
                try { if (pPanel != null) pPanel.anchoredPosition = new Vector2(pRestX, y); } catch (System.Exception) { }
                if (pOnDone != null) pOnDone();
            }, Dur(PanelSlideOutDuration)));
        }

        /// <summary>水平滑动（用于侧栏展开/收起、首次从右边缘滑入）。</summary>
        internal static void SlideX(RectTransform pRect, float pFromX, float pToX, Action pOnDone = null, float pDuration = SlideDuration)
        {
            if (pRect == null) { if (pOnDone != null) pOnDone(); return; }
            if (!AnimationsEnabled)
            {
                pRect.anchoredPosition = new Vector2(pToX, pRect.anchoredPosition.y);
                if (pOnDone != null) pOnDone();
                return;
            }
            Run(SlideXCo(pRect, pFromX, pToX, pOnDone, Dur(pDuration)));
        }

        private static IEnumerator SlideXCo(RectTransform pRect, float pFromX, float pToX, Action pOnDone, float pDur)
        {
            float t = 0f;
            float y = pRect.anchoredPosition.y;
            pRect.anchoredPosition = new Vector2(pFromX, y);
            while (t < pDur)
            {
                if (pRect == null) break;
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / pDur));
                pRect.anchoredPosition = new Vector2(Mathf.Lerp(pFromX, pToX, k), y);
                yield return null;
            }
            try
            {
                if (pRect != null) pRect.anchoredPosition = new Vector2(pToX, y);
                if (pOnDone != null) pOnDone();
            }
            catch (System.Exception) { }
        }
    }
}
