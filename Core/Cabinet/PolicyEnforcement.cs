using System;
using EconomyMod.Core.Control;
using System.Collections.Generic;
using EconomyMod.Core.Control;
using EconomyMod.Models;
using EconomyMod.Core.Control;

namespace EconomyMod.Core.Cabinet
{
    /// <summary>
    /// 【R5.3 政策执行度】法典/国策的乘数**不再一开就满** —— 按"行政能力"打折：
    ///
    ///   <c>E = clamp(enforce_min + enforce_control_w × control + enforce_stability_w × stability, enforce_min, 1)</c>
    ///   <c>control   = 本国城市控制力均值</c>（<see cref="ControlEngine.ControlOf"/>，无城市取 0.05）
    ///   <c>stability = 1 - clamp01(民怨 / pressure_full)</c>（<see cref="CabinetPressure"/>）
    ///
    /// 生效方式（<see cref="Discount"/>）：把法典满值沿"中性值 → 满值"插值 ——
    ///   · 乘数字段（中性 1.0）：<c>m' = 1 + (m - 1) × E</c>
    ///   · 平移字段（中性 0.0，如 GiniShift / Military）：<c>x' = x × E</c>
    ///   ⇒ E = 1 时**逐字段等于原值**（这就是"关闭开关 ⇒ 与 R0–R4 完全一致"的镜像保证）。
    ///
    /// 门控：`econ_rework_enabled && policy_enforcement_enabled`，缺一即 <c>E ≡ 1</c>、一个字段都不改。
    ///
    /// 性能：E 依赖控制力与民怨（都会在年内变动），且 <see cref="LawEngine.GetMods"/> 会被逐 actor 调用，
    /// 所以按**王国 × 年**缓存一次（<see cref="ClearCache"/> 在 <see cref="LawEngine.RunAnnual"/> 开头清空）。
    /// 这是刻意的取舍：年内 E 固定，避免"同一年的工资/税收按不同执行度结算"的抖动。
    /// </summary>
    internal static class PolicyEnforcement
    {
        private const float FallbackMin = 0.35f;        // enforce_min
        private const float FallbackControlW = 0.65f;   // enforce_control_w
        private const float FallbackStabilityW = 0.35f; // enforce_stability_w
        private const float FallbackPressureFull = 100f;// pressure_full
        private const float FallbackControl = 0.05f;    // 无城市 ⇒ 控制力下界（安全侧）

        private static readonly Dictionary<long, float> _cache = new Dictionary<long, float>(8);

        /// <summary>两个门槛全开才算"执行度生效"。</summary>
        internal static bool Enabled()
        {
            var c = UnrestConfig.Instance;
            if (c == null) return false;
            return c.EconReworkEnabled && c.PolicyEnforcementEnabled;
        }

        private static float PressureFull()
        {
            var c = UnrestConfig.Instance;
            float v = c != null ? c.PressureFull : FallbackPressureFull;
            return v > 1f ? v : FallbackPressureFull;
        }

        private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }

        /// <summary>稳定度 = 1 - clamp01(民怨 / 民怨满值)。</summary>
        internal static float Stability(int pressure)
        {
            if (pressure <= 0) return 1f;
            return 1f - Clamp01(pressure / PressureFull());
        }

        /// <summary>E 公式本体（不含开关；开关见 <see cref="Effective"/>）。</summary>
        internal static float Compute(float control, int pressure)
        {
            var cfg = UnrestConfig.Instance;
            float min = cfg != null ? cfg.EnforceMin : FallbackMin;
            float wControl = cfg != null ? cfg.EnforceControlW : FallbackControlW;
            float wStab = cfg != null ? cfg.EnforceStabilityW : FallbackStabilityW;
            min = Clamp01(min);
            float e = min + wControl * Clamp01(control) + wStab * Stability(pressure);
            if (e < min) return min;      // 下钳：再糟也不会跌到 min 以下
            if (e > 1f) return 1f;        // 上钳：再好也不会超过满值
            return e;
        }

        /// <summary>生效值：开关关掉 ⇒ 恒 1（= 不打折，逐字段等于原值）。</summary>
        internal static float Effective(float control, int pressure)
        {
            if (!Enabled()) return 1f;
            return Compute(control, pressure);
        }

        /// <summary>本国城市控制力均值（纯读；无城市返回控制力下界）。</summary>
        internal static float AverageControl(Kingdom k)
        {
            try
            {
                if (k == null) return FallbackControl;
                var cities = k.cities;
                if (cities == null || cities.Count == 0) return FallbackControl;
                float sum = 0f;
                int n = 0;
                for (int i = 0; i < cities.Count; i++)
                {
                    var c = cities[i];
                    if (c == null || c.data == null) continue;
                    float ctrl = ControlEngine.ControlOf(c);
                    sum += Clamp01(ctrl);
                    n++;
                }
                return n > 0 ? sum / n : FallbackControl;
            }
            catch (Exception) { return FallbackControl; }
        }

        /// <summary>某王国的执行度（按王国 × 年缓存；未启用/找不王国 ⇒ 1）。</summary>
        internal static float OfId(long kingdomId)
        {
            if (!Enabled() || kingdomId == 0L) return 1f;
            float cached;
            if (_cache.TryGetValue(kingdomId, out cached)) return cached;
            float e = 1f;
            try
            {
                var k = GameHelpers.FindKingdom(kingdomId);
                if (k != null) e = Effective(AverageControl(k), CabinetPressure.Get(k));
            }
            catch (Exception) { e = 1f; }
            _cache[kingdomId] = e;
            return e;
        }

        /// <summary>年界清缓存（由 <see cref="LawEngine.RunAnnual"/> 调用）。</summary>
        internal static void ClearCache()
        {
            if (_cache.Count > 0) _cache.Clear();
        }

        /// <summary>把法典满值按执行度插值（乘数走 1+(m-1)E；平移走 xE）。E ≥ 1 ⇒ 原样返回。</summary>
        internal static LawMods Discount(LawMods m, float e)
        {
            if (e >= 1f) return m;        // 镜像铁律：E=1 时逐字段等于原值
            if (e < 0f) e = 0f;
            var r = m;
            r.Productivity = Mix(m.Productivity, e);
            r.TaxRate = Mix(m.TaxRate, e);
            r.UnrestAccum = Mix(m.UnrestAccum, e);
            r.Price = Mix(m.Price, e);
            r.Consumer = Mix(m.Consumer, e);
            r.DisasterResist = Mix(m.DisasterResist, e);
            r.BuildCost = Mix(m.BuildCost, e);
            r.Wage = Mix(m.Wage, e);
            r.Happiness = Mix(m.Happiness, e);
            r.Birth = Mix(m.Birth, e);
            r.GiniShift = m.GiniShift * e;
            r.Military = m.Military * e;
            return r;
        }

        /// <summary>乘数插值：中性 1.0 与满值之间按 E 取值。</summary>
        private static float Mix(float v, float e) { return 1f + (v - 1f) * e; }
    }
}