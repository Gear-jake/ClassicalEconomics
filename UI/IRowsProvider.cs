using System;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 架构④】页内行渲染的 canvas：提供方（provider）只依赖这几个动作，
    /// 不依赖 KingdomPanelWindow 的 2850 行内部结构。
    /// </summary>
    internal interface IRowCanvas
    {
        void UseColumn(int index);
        void Header(string text);
        void Lines(string text);
        void LinkRow(string label, string value, Action onClick, object obj = null, string kind = null);
    }

    /// <summary>一页/一块的行渲染实现。窗口只按 id 取实现，不内联业务。</summary>
    internal interface IRowsProvider
    {
        string Id { get; }
        void Build(IRowCanvas canvas, Kingdom k);
    }

    internal static class RowsProviders
    {
        private static readonly System.Collections.Generic.List<IRowsProvider> _providers =
            new System.Collections.Generic.List<IRowsProvider>(8);

        internal static void Register(IRowsProvider provider)
        {
            if (provider == null || string.IsNullOrEmpty(provider.Id)) return;
            for (int i = 0; i < _providers.Count; i++) if (_providers[i].Id == provider.Id) return;
            _providers.Add(provider);
        }

        internal static IRowsProvider For(string id)
        {
            for (int i = 0; i < _providers.Count; i++) if (_providers[i].Id == id) return _providers[i];
            return null;
        }

        internal static string HealthLine()
        {
            var parts = new System.Collections.Generic.List<string>(_providers.Count);
            for (int i = 0; i < _providers.Count; i++) parts.Add(_providers[i].Id);
            return parts.Count == 0 ? "无行提供者" : string.Join(" · ", parts.ToArray());
        }
    }
}
