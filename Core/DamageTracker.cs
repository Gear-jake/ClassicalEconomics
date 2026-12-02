using System.Collections.Generic;

namespace EconomyMod.Core
{
    /// <summary>已停止伤害采样。保留空的缩容接口供现有 MemoryCleanupEngine 调用。</summary>
    public static class DamageTracker
    {
        internal static Dictionary<long, Dictionary<long, float>> DamageForTrim { get; private set; } =
            new Dictionary<long, Dictionary<long, float>>();
        internal static Dictionary<long, int> PrevHealthForTrim { get; private set; } = new Dictionary<long, int>();
        internal static Dictionary<long, int> InactiveScansForTrim { get; private set; } = new Dictionary<long, int>();

        internal static void ReplaceDamageForTrim(Dictionary<long, Dictionary<long, float>> compact) { DamageForTrim = compact; }
        internal static void ReplacePrevHealthForTrim(Dictionary<long, int> compact) { PrevHealthForTrim = compact; }
        internal static void ReplaceInactiveScansForTrim(Dictionary<long, int> compact) { InactiveScansForTrim = compact; }
    }
}
