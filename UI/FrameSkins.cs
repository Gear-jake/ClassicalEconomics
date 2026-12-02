using System;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 架构④】面板外框 interface：窗口只调 Draw(this)，不内联画框细节。
    /// 默认实现把工作委派回窗口现有的铜带画法（行为零变化），
    /// 想换皮肤只要注册另一个实现即可，窗口代码不动。
    /// </summary>
    internal interface IFrameSkin
    {
        string Id { get; }
        void Draw(KingdomPanelWindow owner);
    }

    internal static class FrameSkins
    {
        private static IFrameSkin _current;

        internal static void Register(IFrameSkin skin, bool makeCurrent = false)
        {
            if (skin == null) return;
            if (_current == null || makeCurrent) _current = skin;
        }

        internal static IFrameSkin Current { get { return _current; } }
        internal static string CurrentId { get { return _current != null ? _current.Id : "none"; } }
    }

    /// <summary>默认皮肤：铜带 + 铆钉（现有实现）。</summary>
    internal sealed class BronzeFrameSkin : IFrameSkin
    {
        internal static readonly BronzeFrameSkin Instance = new BronzeFrameSkin();
        public string Id { get { return "bronze-rivets"; } }
        public void Draw(KingdomPanelWindow owner)
        {
            if (owner != null) owner.DrawBronzeFrame();
        }
    }
}
