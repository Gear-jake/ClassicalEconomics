using System;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【2026-10-19】忠诚度 → 城市的**只读**桥接层。
    ///
    /// ## 定位（用户红线：不干涉原版）
    /// 忠诚度**是原版系统**（`City.getLoyalty()` → `LoyaltyCalculator.calculate(this)`，
    /// 自带 3 个世界时间单位缓存、中立国恒 0、另有零计算的 `getCachedLoyalty()`）。
    /// 所以本类 **只读**，**绝不写**忠诚度、**绝不**对 `LoyaltyCalculator` / `getLoyalty` /
    /// `getCachedLoyalty` / `LoyaltyAsset` 下任何 Harmony 补丁 ⇒
    /// "控制力不得反向影响忠诚度"**自动成立**（我们根本不参与它的计算）。
    ///
    /// ## 量纲：不假设 0~100（已用源码定案）
    /// * 原版 UI 按**纯整数**显示：`TooltipLibrary.cs:1900 addLineIntText("loyalty", …)` ⇒ 不是百分比；
    /// * **允许负值**：`City.cs:2382 if (getCachedLoyalty() >= 0)` ⇒ 排除 0~100 假设。
    /// ⇒ 归一化走**运行时自适应**：自己观察 `observedMin/observedMax`（就在税收这条高频路径上采样，
    /// 不额外遍历世界、不加钩子），`t = clamp01((v - min) / max(1, max - min))`。
    ///
    /// ## 信息不足不惩罚（Lead 定）
    /// * 样本不足 `MinSamples` ⇒ `t = 0.5` ⇒ **所有乘子 = 1.0**（不奖励也不惩罚）；
    /// * **中立国**（`getLoyalty()` 恒 0）/ 取不到值 / 异常 ⇒ 乘子 **1.0**（不调制）。
    ///
    /// ## 性能
    /// 只调 `getCachedLoyalty()`（**零计算**，不触发原版重算）；无遍历、无分配、无每帧逻辑。
    /// 每年打一行实测范围日志（`LogToWorldLog` 打开时），这就是"实测分布"的落地方式。
    /// </summary>
    internal static class CityLoyalty
    {
        /// <summary>样本数达到它之前一律按中性 0.5 处理（不奖惩）。</summary>
        private const int MinSamples = 8;

        /// <summary>税收/进贡乘子区间（用户已定 ±15%）。</summary>
        internal const float TaxMin = 0.85f;
        internal const float TaxMax = 1.15f;

        // ── 运行时观察到的量纲范围（自适应，不写死 0~100）──
        private static int _min = int.MaxValue;
        private static int _max = int.MinValue;
        private static int _samples;

        // ── 日志节流（每年一行）──
        private static float _lastLogTime = -999f;
        private static int _loggedSamples;

        internal static int ObservedMin { get { return _samples > 0 ? _min : 0; } }
        internal static int ObservedMax { get { return _samples > 0 ? _max : 0; } }
        internal static int Samples { get { return _samples; } }

        /// <summary>
        /// 归一化后的忠诚度 0..1；**信息不足 ⇒ 0.5（中性）**。
        /// 只读 `getCachedLoyalty()`（零计算）；中立国/负值/异常 ⇒ 返回 0.5。
        /// </summary>
        internal static float Normalized(City pCity)
        {
            try
            {
                if (pCity == null) return 0.5f;
                var k = pCity.kingdom;
                if (k == null || k.isNeutral()) return 0.5f;   // 中立国 getLoyalty 恒 0 ⇒ 不当成"最低忠诚"惩罚

                int v = pCity.getCachedLoyalty();
                if (v < 0) return 0.5f;                        // 原版允许负值表示"未算/异常"⇒ 不惩罚

                Observe(v);
                if (_samples < MinSamples) return 0.5f;

                int span = _max - _min;
                if (span <= 0) return 0.5f;                    // 全等值 ⇒ 无区分度 ⇒ 中性
                float t = (v - _min) / (float)span;
                if (t < 0f) t = 0f;
                if (t > 1f) t = 1f;
                return t;
            }
            catch (Exception)
            {
                return 0.5f;
            }
        }

        /// <summary>税收 / 进贡乘子：**0.85~1.15**（低忠诚 ⇒ 少缴）。信息不足 ⇒ 1.0。</summary>
        internal static float TaxMultiplier(City pCity)
        {
            float t = Normalized(pCity);
            if (t == 0.5f && _samples < MinSamples) return 1f;  // 样本不足 ⇒ 明确不调制
            return TaxMin + (TaxMax - TaxMin) * t;
        }

        private static void Observe(int pValue)
        {
            if (pValue < _min) _min = pValue;
            if (pValue > _max) _max = pValue;
            _samples++;
            LogRangeThrottled();
        }

        /// <summary>每年一行实测范围（诊断；`LogToWorldLog` 关闭时静默）。</summary>
        private static void LogRangeThrottled()
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null || !cfg.LogToWorldLog) return;
                float now = World.world != null ? (float)World.world.getCurWorldTime() : 0f;
                if (now - _lastLogTime < 1f) return;
                if (_samples == _loggedSamples) return;
                _lastLogTime = now;
                _loggedSamples = _samples;
                Debug.Log("[ClassicalEconomics] 忠诚度实测范围 min=" + _min + " max=" + _max
                    + " n=" + _samples + "（自适应归一化；不假设 0~100）");
            }
            catch (Exception) { }
        }

        /// <summary>世界卸载/换图：清掉观察范围（乘子自动回到"信息不足 ⇒ 1.0"）。</summary>
        internal static void ClearWorldReferences()
        {
            _min = int.MaxValue;
            _max = int.MinValue;
            _samples = 0;
            _lastLogTime = -999f;
            _loggedSamples = 0;
        }
    }
}
