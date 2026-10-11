using EconomyMod.Models;

namespace EconomyMod.Core.Estates
{
    /// <summary>
    /// 【R2 · 阶层档案】4 阶层的数值表（应税能力 / 税率 / 容忍度）。
    ///
    /// 数值**全部来自 <see cref="UnrestConfig"/>**，本类不持有任何字面量常量；
    /// 这样 <c>Test-EstateClassifier</c> 的「税率写死 → RED」变异才有意义（总纲硬规则：数值进配置）。
    /// </summary>
    internal static class EstateProfile
    {
        /// <summary>阶层下标 —— 与 <c>CityEconomyData.EstatePop</c> 的下标一一对应。</summary>
        internal const int Noble = 0;
        internal const int Soldier = 1;
        internal const int Burgher = 2;
        internal const int Commoner = 3;
        internal const int Count = 4;

        /// <summary>应税能力（人均名义税额），按下标取。</summary>
        internal static int CapacityOf(int estate)
        {
            var cfg = UnrestConfig.Instance;
            switch (estate)
            {
                case Noble: return cfg.EstateCapacityNoble;
                case Soldier: return cfg.EstateCapacitySoldier;
                case Burgher: return cfg.EstateCapacityBurgher;
                default: return cfg.EstateCapacityCommoner;
            }
        }

        /// <summary>税率（0~1），按下标取。调用点须自行钳制到 [0,1]。</summary>
        internal static float RateOf(int estate)
        {
            var cfg = UnrestConfig.Instance;
            switch (estate)
            {
                case Noble: return cfg.EstateRateNoble;
                case Soldier: return cfg.EstateRateSoldier;
                case Burgher: return cfg.EstateRateBurgher;
                default: return cfg.EstateRateCommoner;
            }
        }

        /// <summary>容忍度（0~1），按下标取。</summary>
        internal static float ToleranceOf(int estate)
        {
            var cfg = UnrestConfig.Instance;
            switch (estate)
            {
                case Noble: return cfg.EstateToleranceNoble;
                case Soldier: return cfg.EstateToleranceSoldier;
                case Burgher: return cfg.EstateToleranceBurgher;
                default: return cfg.EstateToleranceCommoner;
            }
        }

        /// <summary>中文名（仅日志用；不做本地化 —— verbose 才打，且不是玩家界面文案）。</summary>
        internal static string NameOf(int estate)
        {
            switch (estate)
            {
                case Noble: return "贵族";
                case Soldier: return "士兵";
                case Burgher: return "市民";
                default: return "平民";
            }
        }
    }
}
