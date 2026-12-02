using System;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 架构④】国土渲染 interface：面板只依赖它，不依赖具体实现。
    /// 实现方可以是轻量采样（TerritoryPreview），也可以是托管面板里的高精度版本。
    /// </summary>
    internal interface ITerritoryRenderer
    {
        string Id { get; }
        Sprite Render(Kingdom k, int width, int height);
    }

    /// <summary>渲染器登记表：先注册者优先；上层只问 Render，不关心谁画的。</summary>
    internal static class TerritoryRenderers
    {
        private static ITerritoryRenderer _primary;

        internal static void Register(ITerritoryRenderer renderer, bool primary = false)
        {
            if (renderer == null) return;
            if (_primary == null || primary) _primary = renderer;
        }

        internal static Sprite Render(Kingdom k, int width, int height)
        {
            try { return _primary != null ? _primary.Render(k, width, height) : null; }
            catch (Exception) { return null; }
        }

        internal static string PrimaryId { get { return _primary != null ? _primary.Id : "none"; } }
    }

    /// <summary>托管面板的高精度实现：面板在场时用它，不在场退回轻量采样。</summary>
    internal sealed class HostedTerritoryRenderer : ITerritoryRenderer
    {
        public string Id { get { return "hosted-hifi"; } }
        public Sprite Render(Kingdom k, int width, int height)
        {
            try
            {
                var inst = KingdomPanelWindow.Instance;
                if (inst != null) return inst.RenderTerritory(k, width, height);
            }
            catch (Exception) { }
            return SimpleTerritoryRenderer.Instance.Render(k, width, height);
        }
    }

    /// <summary>轻量实现：直接复用 TerritoryPreview 的采样。</summary>
    internal sealed class SimpleTerritoryRenderer : ITerritoryRenderer
    {
        internal static readonly SimpleTerritoryRenderer Instance = new SimpleTerritoryRenderer();
        public string Id { get { return "simple-sampled"; } }
        public Sprite Render(Kingdom k, int width, int height) { return TerritoryPreview.Build(k, width, height); }
    }
}
