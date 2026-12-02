using System;
using System.Reflection;
using System.Threading;

namespace EconomyMod.Core.Compat
{
    // 外交大修的附庸入口是精确的类型名和静态签名；不遍历任何程序集的类型列表。
    internal static class VassalProbe
    {
        private static int _assemblyGeneration;
        private static int _resolvedGeneration = -1;
        private static Func<Kingdom, Kingdom> _getOverlord;

        static VassalProbe()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (_, __) => Interlocked.Increment(ref _assemblyGeneration);
        }

        private static void Resolve()
        {
            if (_getOverlord != null) return;
            int generation = Volatile.Read(ref _assemblyGeneration);
            if (_resolvedGeneration == generation) return;
            _resolvedGeneration = generation;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var type = assembly.GetType("DiplomacyOverhaul.Vassals", false);
                    var method = type?.GetMethod("GetOverlord", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(Kingdom) }, null);
                    if (method == null || method.ReturnType != typeof(Kingdom)) continue;
                    _getOverlord = (Func<Kingdom, Kingdom>)Delegate.CreateDelegate(typeof(Func<Kingdom, Kingdom>), method);
                    return;
                }
                catch (Exception) { }
            }
        }

        internal static bool IsVassal(Kingdom kingdom)
        {
            if (kingdom == null) return false;
            try
            {
                Resolve();
                var overlord = _getOverlord?.Invoke(kingdom);
                return overlord != null && overlord != kingdom;
            }
            catch (Exception) { return false; }
        }
    }
}
