using System;
using UnityEngine;
namespace EconomyMod.Core.Unrest
{
    /// <summary>
    /// 【Wave5 · 接缝空壳 · 线 P2b「稳定度」】稳定度 = 100 − 税率压力(0~40) − 饥荒(0~20) − 战争(0~20) − 贸易战(0~12)；产物喂 UnrestEngine.EffectiveGiniThreshold()（只改阈值入口，不改动荡引擎内部公式）。
    ///
    /// **本壳供后续功能线填充，勿在此实现业务逻辑。** 接缝已替这条线准备好：
    ///   · 年度入口 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/>（挂在 AnnualEconomy.RunYear，**不新增 AnnualStage**）；
    ///   · 每帧入口 <see cref="Core.NewSystems.AnnualDispatcher.Poll"/>（仅 Caravan 用）；
    ///   · 过账唯一入口 <see cref="Core.Treasury.LedgerTransfer.Transfer"/>（守恒：付=收，缺口不补差）；
    ///   · 开关 <see cref="Models.UnrestConfig.StabilityEnabled"/>；换局清理由 AnnualDispatcher.Reset 调 <see cref="Reset"/>。
    ///
    /// 填写纪律：只改本文件 · 钱一律走 LedgerTransfer · 同一年重复调用返回（幂等）· 异常内吞 · 数值进 UnrestConfig。
    /// </summary>
    internal static class StabilityEngine
    {
        /// <summary>模块键（诊断/计数用，稳定标识，不许改）。</summary>
        internal const string ModuleKey = "stability";

        /// <summary>本模块开关（内部调参，不进设置界面）。</summary>
        internal static bool Enabled
        {
            get { return Models.UnrestConfig.Instance.StabilityEnabled; }
        }

        /// <summary>年度入口（空壳：门控后直接返回，不改变任何行为）。</summary>
        internal static void RunYear(int year)
        {
            if (!Enabled) return;
            // 纯查询实现：稳定度按现行数据现算，不需要年度缓存 ⇒ 这里只做幂等占位。
        }

        /// <summary>
        /// 【C3 2026-11-19 实装】王国稳定度 0~100：
        ///   100 − 民怨压力(≤45) − 战争(每场 8，≤24) + 控制力修正(±20)。
        /// 数据全部来自现行运行态，无需存档；异常/缺对象时回退 100（不影响原版）。
        /// </summary>
        internal static int GetKingdomStability(long kingdomId)
        {
            if (!Enabled) return 100;
            try
            {
                var k = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.get(kingdomId) : null;
                if (k == null || k.data == null || k.isRekt()) return 100;

                int stab = 100;

                // 民怨压力（CabinetPressure 越高越不稳）
                try
                {
                    int pressure = Cabinet.CabinetPressure.Get(k);
                    if (pressure > 0) stab -= Math.Min(45, pressure / 4);
                }
                catch (Exception) { }

                // 战争负担
                try
                {
                    int wars = ActiveWarCount(k);
                    stab -= Math.Min(24, wars * 8);
                }
                catch (Exception) { }

                // 控制力修正：城市平均控制力 0.5 为中性
                try
                {
                    float sum = 0f; int n = 0;
                    if (k.cities != null)
                        for (int i = 0; i < k.cities.Count; i++)
                        {
                            var c = k.cities[i];
                            if (c == null || c.data == null) continue;
                            sum += Num.Safe(Control.ControlEngine.ControlOf(c), 0.5f, "Stability.kingdomControl");
                            n++;
                        }
                    if (n > 0) stab += Mathf.RoundToInt((sum / n - 0.5f) * 40f);
                }
                catch (Exception) { }

                return Mathf.Clamp(stab, 0, 100);
            }
            catch (Exception) { return 100; }
        }

        /// <summary>城市稳定度 = 王国稳定度 ± 该城控制力偏差（0.5 中性，±20）。</summary>
        internal static int GetCityStability(City city)
        {
            if (!Enabled) return 100;
            try
            {
                if (city == null || city.data == null) return 100;
                var k = city.kingdom;
                int baseStab = k != null ? GetKingdomStability(k.id) : 100;
                float ctrl = Num.Safe(Control.ControlEngine.ControlOf(city), 0.5f, "Stability.cityControl");
                int delta = Mathf.RoundToInt((ctrl - 0.5f) * 40f);
                return Mathf.Clamp(baseStab + delta, 0, 100);
            }
            catch (Exception) { return 100; }
        }

        /// <summary>该国当前参与的、尚未结束的战争数。</summary>
        private static int ActiveWarCount(Kingdom k)
        {
            try
            {
                var wars = World.world != null ? World.world.wars : null;
                if (wars == null || wars.list == null) return 0;
                int n = 0;
                for (int i = 0; i < wars.list.Count; i++)
                {
                    var w = wars.list[i];
                    if (w == null || w.data == null) continue;
                    if (w.data.winner != WarWinner.Nobody) continue;   // 已分胜负 = 结束
                    if (w.hasKingdom(k)) n++;
                }
                return n;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>换局 / 新地图 / 热重载：清空本模块状态（空壳无状态可清）。</summary>
        internal static void Reset()
        {
        }
    }
}
