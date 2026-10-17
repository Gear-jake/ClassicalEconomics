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
