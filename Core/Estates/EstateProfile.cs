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
        /// <summary>阶层下标 —— 与 <c>CityEconomyData.EstatePop</c> 的下标一一对应；**全部由 <see cref="EstateSet"/> 派生**，不再手写数字。</summary>
        internal const int Noble = (int)EstateSet.Noble;
        internal const int Soldier = (int)EstateSet.Soldier;
        internal const int Burgher = (int)EstateSet.Merchant;
        internal const int Commoner = (int)EstateSet.Peasant;
        internal const int Count = (int)EstateSet.Peasant + 1;

        /// <summary>int 下标 → 阶层枚举（越界/脏数据按平民，与下面三张表的 default 分支同义）。</summary>
        internal static EstateSet SetOf(int estate)
        {
            switch (estate)
            {
                case Noble: return EstateSet.Noble;
                case Soldier: return EstateSet.Soldier;
                case Burgher: return EstateSet.Merchant;
                default: return EstateSet.Peasant;
            }
        }

        /// <summary>阶层枚举 → int 下标（写数组 / 查表 / 落存档用）。</summary>
        internal static int IndexOf(EstateSet estate) { return (int)estate; }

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

    }

    /// <summary>
    /// 【P4 · 阶层下标契约】四阶层枚举 —— 数值**就是**存档/数组里的那份 int（0..3），磁盘格式不变。
    ///
    /// 权威顺序（与 <see cref="EstateProfile"/> 的能力/税率/容忍度三张表、<c>CityEconomyData.EstatePop</c>
    /// 的下标、<c>SaveSchema</c> 的四个税率后缀一一对应）：
    ///   0 = 贵族 Noble · 1 = 士兵 Soldier · 2 = 市民 Merchant · 3 = 平民 Peasant。
    ///
    /// C# 不允许给「enum ↔ int」写自定义转换运算符，故 int → 枚举 / 枚举 → int 走
    /// <see cref="EstateProfile.SetOf"/> / <see cref="EstateProfile.IndexOf"/> 两个静态入口，
    /// 其余场合直接显式 `(int)` / `(EstateSet)` 强转。
    /// </summary>
    internal enum EstateSet
    {
        /// <summary>贵族（下标 0）。</summary>
        Noble = 0,
        /// <summary>士兵（下标 1）。</summary>
        Soldier = 1,
        /// <summary>市民 / 资产阶级（下标 2）。</summary>
        Merchant = 2,
        /// <summary>平民（下标 3）。</summary>
        Peasant = 3
    }
}
