using System;
using Newtonsoft.Json;

namespace EconomyMod.Services
{
    /// <summary>
    /// 【W6.2 · 2026-10-18】界面偏好（侧栏形态 / 动画 / 图标），持久化到 mod 目录 `ui_prefs.json`。
    ///
    /// 为什么不进 config.json：用户 2026-10-17 明确要求「设置精简到 10 个以内」——
    /// 那 10 个是**玩法开关**（经济重构/国家经营/金库/市场…）。这里是**界面外观**偏好，
    /// 与玩法无关，单独存一个 sidecar 文件，既不占那 10 个名额，也不污染存档。
    ///
    /// 失败一律静默：偏好读不到就用默认值（界面必须能起来）。
    /// </summary>
    internal static class UiPrefs
    {
        private const string FileName = "ui_prefs.json";

        /// <summary>侧栏当前是否收起（持久化）。</summary>
        internal static bool SideBarCollapsed;

        /// <summary>手机档默认收起（用户 2026-10-18 选定 3-B：手机默认收起）。</summary>
        internal static bool SideBarCollapsedOnPhone = true;

        /// <summary>侧栏动画总开关（用户选定 2-B 交叉淡入 + 2-D 滑入）。</summary>
        internal static bool Animations = true;

        /// <summary>【2026-10-18】控制力地图是否开启（用户点一次就长期生效，重启后自动恢复）。</summary>
        internal static bool ControlMapOn;

        private static bool _loaded;
        private static bool _hasStoredCollapsed;

        /// <summary>启动时该不该收起：有用户显式偏好就用偏好，否则手机档默认收起。</summary>
        internal static bool ResolveStartCollapsed(bool pIsPhone)
        {
            Load();
            if (_hasStoredCollapsed) return SideBarCollapsed;
            return pIsPhone && SideBarCollapsedOnPhone;
        }

        private static string Path()
        {
            try
            {
                var decl = EconomyModMain.Instance?.GetDeclaration();
                if (decl == null || string.IsNullOrEmpty(decl.FolderPath)) return null;
                return System.IO.Path.Combine(decl.FolderPath, FileName);
            }
            catch (System.Exception) { return null; }
        }

        internal static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                string p = Path();
                if (p == null || !System.IO.File.Exists(p)) return;
                var dto = JsonConvert.DeserializeObject<PrefsDto>(System.IO.File.ReadAllText(p));
                if (dto == null) return;
                SideBarCollapsedOnPhone = dto.CollapsedOnPhone;
                Animations = dto.Animations;
                SideBarCollapsed = dto.Collapsed;
                _hasStoredCollapsed = true;
                EconomyMod.UI.UIFx.AnimationsEnabled = Animations;
            }
            catch (System.Exception) { }
        }

        internal static void Save()
        {
            try
            {
                string p = Path();
                if (p == null) return;
                var dto = new PrefsDto
                {
                    CollapsedOnPhone = SideBarCollapsedOnPhone,
                    Animations = Animations,
                    Collapsed = SideBarCollapsed,
                };
                System.IO.File.WriteAllText(p, JsonConvert.SerializeObject(dto, Formatting.Indented));
            }
            catch (System.Exception) { }
        }

        private sealed class PrefsDto
        {
            public bool CollapsedOnPhone { get; set; }
            public bool Animations { get; set; }
            public bool Collapsed { get; set; }
            public bool ControlMapOn { get; set; }
        }
    }
}
