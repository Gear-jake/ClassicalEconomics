using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// UI 底图加载器：从 mod 根目录 GameResources/ui/panels/ 加载程序化绘制的 9-slice 素材
    /// （石板金边面板 / 按钮底 / 页签 / 图标徽章），替换纯色半透明底。
    /// 与 IconLoader 同模式：缓存 + 失败集（L1），加载失败回退旧圆角 Sprite，不影响功能。
    /// </summary>
    internal static class UIArt
    {
        private static string _dir;
        private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> _failed = new HashSet<string>();

        private static string ArtDir
        {
            get
            {
                if (_dir != null) return _dir;
                try
                {
                    var decl = EconomyModMain.Instance?.GetDeclaration();
                    _dir = decl != null ? Path.Combine(decl.FolderPath, "GameResources", "ui", "panels") : null;
                }
                catch (System.Exception) { _dir = null; }
                return _dir;
            }
        }

        /// <summary>默认 border 的 9-slice 素材入口，保持现有窗口调用不变。</summary>
        public static Sprite Get(string name) => Get(name, Mathf.RoundToInt(WideKit.ArtSliceBorder));

        /// <summary>按文件名加载自有 9-slice Sprite；不同底板可指定各自的固定边框厚度。</summary>
        public static Sprite Get(string name, int border)
        {
            if (string.IsNullOrEmpty(name)) return null;
            int slice = Mathf.Max(0, border);
            string cacheKey = name + "#" + slice;
            if (_cache.TryGetValue(cacheKey, out var s)) return s;
            if (_failed.Contains(cacheKey)) return null;
            Texture2D tex = null;
            try
            {
                string dir = ArtDir;
                if (string.IsNullOrEmpty(dir)) { _failed.Add(cacheKey); return null; }
                string path = Path.Combine(dir, name + ".png");
                if (!File.Exists(path)) { _failed.Add(cacheKey); return null; }
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(path)))
                {
                    Object.Destroy(tex);
                    tex = null;
                    _failed.Add(cacheKey);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                int safeBorder = Mathf.Clamp(slice, 0, Mathf.Min(tex.width, tex.height) / 2);
                var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(safeBorder, safeBorder, safeBorder, safeBorder));
                _cache[cacheKey] = spr;
                return spr;
            }
            catch (System.Exception)
            {
                if (tex != null) Object.Destroy(tex);
                _failed.Add(cacheKey);
                return null;
            }
        }
    }
}
