using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>Sanitize computed values before publishing or converting to an integer.</summary>
    internal static class Num
    {
        private static readonly HashSet<string> ReportedSites = new HashSet<string>(System.StringComparer.Ordinal);

        internal static bool Ok(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static float Safe(float value, float fallback, string site)
        {
            if (Ok(value)) return value;
            Bad(site, value);
            return fallback;
        }

        internal static float Clamp(float value, float min, float max, float fallback, string site)
        {
            value = Safe(value, fallback, site);
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        internal static long LongSafe(double value, long fallback, string site, long max = long.MaxValue)
        {
            // double(long.MaxValue) rounds up to 2^63. Check this exclusive bound before casting.
            if (Ok(value) && value >= long.MinValue && value < 9223372036854775808d)
            {
                long converted = (long)value;
                if (converted <= max) return converted;
            }
            Bad(site, value);
            return fallback;
        }

        private static void Bad(string site, double value)
        {
            lock (ReportedSites)
                if (!ReportedSites.Add(site)) return;
            string message = "数值兜底 [" + site + "]: " + value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            RuntimeLog.Log(message);
            Debug.LogWarning("[ClassicalEconomics] " + message);
        }
    }
}
