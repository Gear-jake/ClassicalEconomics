using System;

namespace EconomyMod.Core.Nation
{
    /// <summary>
    /// 【2026-11-30 架构③配套】财政修正聚合器：引擎只问"本年乘数是多少"，
    /// 不再直接认识 LawEngine / 国策 / 其他系统（单向依赖：修正源 → 引擎）。
    /// 以后新增修正来源只在这里登记一行。
    /// </summary>
    internal static class FiscalModifiers
    {
        internal static float TaxMul
        {
            get
            {
                float m = 1f;
                try { m *= LawEngine.TaxMul; } catch (Exception) { }
                return m < 0.5f ? 0.5f : m;
            }
        }

        internal static float TradeMul
        {
            get
            {
                float m = 1f;
                try { m *= LawEngine.TradeMul; } catch (Exception) { }
                return m < 0.5f ? 0.5f : m;
            }
        }

        internal static int StabilityBonus
        {
            get
            {
                int s = 0;
                try { s += LawEngine.StabilityBonus; } catch (Exception) { }
                return s;
            }
        }
    }
}
