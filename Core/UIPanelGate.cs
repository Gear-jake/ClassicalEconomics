using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【2026-11-17】两个自建面板共用的「别收原版窗口」闸门。
    ///
    /// 背景：王国面板与城市面板各自有「面板可见时自动收起原版窗口」的守护逻辑（防止原版窗口叠在上面）。
    /// 问题：从一个面板点人物打开原版人物窗口时，**另一个面板**的守护不受该面板的局部 _suppressUntil 影响，
    /// 仍可能把刚打开的人物窗口立刻收掉 —— 表现为「点了没反应」。所以把压制时间提到全局。
    /// </summary>
    internal static class UIPanelGate
    {
        private static float _until;

        /// <summary>从现在起 suppressSeconds 秒内，任何自建面板都不要收起原版窗口。</summary>
        internal static void Suppress(float suppressSeconds = 8f)
        {
            try
            {
                float until = Time.unscaledTime + Mathf.Max(1f, suppressSeconds);
                if (until > _until) _until = until;
            }
            catch (System.Exception) { }
        }

        internal static bool Suppressed
        {
            get
            {
                try { return Time.unscaledTime <= _until; } catch (System.Exception) { return false; }
            }
        }

        internal static void Reset() { _until = 0f; }
    }
}
