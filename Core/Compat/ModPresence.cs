using System;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【B1 · 互斥判定】只回答「某个已知模组在不在」，不读它的任何字段、不改它的任何状态。
    ///
    /// 为什么单独一个文件：2026-11-26 把科技军械整块关掉的理由是「与其他模组冲突」，
    /// 但没有留下可判定的证据。这里把判定收成一处可测的探针，
    /// 以后无论恢复还是二次关闭，都不必再靠记忆里的印象。
    ///
    /// 判定口径：只扫已加载程序集的**简单名**（不反射类型、不触发加载），失败一律按「没装」处理。
    /// </summary>
    internal static class ModPresence
    {
        /// <summary>近代战争的程序集名特征（工作坊包 Re-EarlyMordenWar，注意原作者的拼写就是 Morden）。</summary>
        private const string EarlyModernWarToken = "earlymordenwar";

        private static bool _probed;
        private static bool _hasEarlyModernWar;

        /// <summary>是否装载了近代战争（结果缓存一次；程序集不会再卸载）。</summary>
        internal static bool HasReEarlyModernWar()
        {
            if (_probed) return _hasEarlyModernWar;
            _probed = true;
            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                if (assemblies == null) return _hasEarlyModernWar;
                for (int i = 0; i < assemblies.Length; i++)
                {
                    var asm = assemblies[i];
                    if (asm == null) continue;
                    string name;
                    try { name = asm.GetName().Name; } catch (Exception) { continue; }
                    if (string.IsNullOrEmpty(name)) continue;
                    // 简单名里可能带连字符/空格（Re-EarlyMordenWar.dll），统一压平再比
                    string flat = name.Replace("-", string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
                    if (flat.IndexOf(EarlyModernWarToken, StringComparison.Ordinal) >= 0)
                    {
                        _hasEarlyModernWar = true;
                        break;
                    }
                }
            }
            catch (Exception)
            {
                _hasEarlyModernWar = false;
            }
            return _hasEarlyModernWar;
        }

        /// <summary>换局 / 热重载时重探（程序集集合可能变化）。</summary>
        internal static void Reset()
        {
            _probed = false;
            _hasEarlyModernWar = false;
        }
    }
}
