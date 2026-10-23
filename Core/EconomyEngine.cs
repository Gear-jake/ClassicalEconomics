using System;
using System.Collections.Generic;
using EconomyMod.Models;

namespace EconomyMod.Core
{
    /// <summary>
    /// 经济统计结果持有器（主线程零计算）：
    /// 全部统计计算由 <see cref="TradeSimulationWorker"/> 在后台线程完成，
    /// 主线程通过 <see cref="PublishResult"/> 发布结果，本类仅存结果并提供查询。
    /// </summary>
    public static class EconomyEngine
    {
        /// <summary>全局 GDP = 所有存活 Actor 的 (coins + loot) 之和。</summary>
        public static float GlobalGDP { get; private set; }

        /// <summary>人均财富 = GlobalGDP / AliveActorCount。</summary>
        public static float AvgWealth { get; private set; }

        /// <summary>本次采集到的存活开智 Actor 数量（排除野兽动物）。</summary>
        public static int AliveActorCount { get; private set; }

        /// <summary>采集周期序号（每次周期自增）。</summary>
        public static int CycleIndex { get; private set; }

        /// <summary>基尼系数（0=完全均等，1=完全不均等）。</summary>
        public static float GiniCoefficient { get; private set; }

        /// <summary>全球年总产出（生产函数：Workers × Productivity × CapitalFactor）。</summary>
        public static float TotalProduction { get; private set; }

        /// <summary>按王国 ID 聚合的经济统计（id=0 表示无王国桶）。</summary>
        public static Dictionary<long, KingdomStats> KingdomStats { get; private set; } = new Dictionary<long, KingdomStats>();

        /// <summary>
        /// 重置周期序号（新地图/新游戏时调用，下一次采集从 #1 重新计数）。
        /// </summary>
        public static void ResetCycle()
        {
            GlobalGDP = 0f;
            AvgWealth = 0f;
            AliveActorCount = 0;
            CycleIndex = 0;
            GiniCoefficient = 0f;
            TotalProduction = 0f;
            KingdomStats.Clear();
            _topKingdomPool.Clear();
        }

        /// <summary>
        /// 主线程发布后台计算结果（由 TradeSimulationWorker.TryConsume / 手动采集调用）。
        /// </summary>
        public static void PublishResult(TradeSimulationWorker.CycleResult res)
        {
            GlobalGDP = res.GlobalGDP;
            AvgWealth = res.AvgWealth;
            AliveActorCount = res.AliveActorCount;
            GiniCoefficient = res.GiniCoefficient;
            CycleIndex = res.CycleIndex;
            TotalProduction = res.TotalProduction;

            KingdomStats.Clear();
            foreach (var ks in res.Kingdoms)
            {
                KingdomStats[ks.KingdomId] = new KingdomStats
                {
                    KingdomId = ks.KingdomId,
                    KingdomName = ks.Name,
                    GDP = ks.GDP,
                    AvgWealth = ks.AvgWealth,
                    ActorCount = ks.ActorCount,
                    GiniCoefficient = ks.Gini,
                    Population = ks.Population
                };
                // 法典：基尼平移（济贫抑富 / 自由市场拉大）
                float gshift = LawEngine.GetMods(ks.KingdomId).GiniShift;
                if (gshift != 0f)
                    KingdomStats[ks.KingdomId].GiniCoefficient = UnityEngine.Mathf.Clamp(
                        KingdomStats[ks.KingdomId].GiniCoefficient + gshift, 0f, 1f);
            }

            // 【兼容模式 P2 主体 · 2026-10-23】帝盒虚拟人口下我们的 GDP=Σ实体小人财富只覆盖极少数 actor
            //   （实测 18924 人却只有 567 GDP）⇒ 按用户口径「读这些模组自己的」把 GDP/人均/人口整格换成帝盒总账。
            //   兼容关闭时一行不执行；任一项读不到 ⇒ 保持原值（绝不写 0）。
            if (Core.Compat.CompatMode.Active)
            {
                try
                {
                    Core.Compat.CompatMetrics.OverrideKingdoms(KingdomStats);
                    UnityEngine.Debug.Log("[ClassicalEconomics] 兼容覆盖：" + Core.Compat.CompatMetrics.LastOverride());
                    // 【2026-10-23 实机修】全局指标必须与王国级同口径：否则出现"全局 GDP 1994 / 最佳王国 22k"这种自相矛盾。
                    //   全部由**已被帝盒数据覆盖**的 KingdomStats 汇总而来（不额外读原版、不做新的产出估计）。
                    long gGdp = 0L; double gPop = 0d; int gN = 0; double gSum = 0d;
                    foreach (var kv in KingdomStats)
                    {
                        var s = kv.Value;
                        if (s == null || s.GDP <= 0) continue;
                        gGdp += s.GDP; gPop += s.Population; gSum += s.GDP; gN++;
                    }
                    if (gN > 1 && gSum > 0d)
                    {
                        double mean = gSum / gN;
                        double dev = 0d;
                        foreach (var kv in KingdomStats)
                        {
                            var s = kv.Value;
                            if (s == null || s.GDP <= 0) continue;
                            dev += System.Math.Abs(s.GDP - mean);
                        }
                        GlobalGDP = gGdp;
                        AliveActorCount = (int)gPop;
                        if (gPop > 0.5d) AvgWealth = (float)(gGdp / gPop);
                        GiniCoefficient = UnityEngine.Mathf.Clamp((float)(dev / (2d * gN * mean)), 0f, 1f);
                    }
                }
                catch (System.Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 兼容覆盖异常：" + e.Message); }
            }

            // 【名牌 GDP】把本周期按城市聚合的财富和落到每城缓存（同一份 CycleResult，同一 Wealth 口径）。
            // 只在此处（主线程、纯数据已就绪、世界未在卸载）写入；失败只记日志，不影响统计发布。
            try { NameplateGdp.PublishCityGdp(res.Cities, res.CollectionComplete, res.CycleIndex); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 城市 GDP 发布失败（名牌回退为不显示）: " + e.Message); }
        }
        // 复用 TopKingdoms 的排序缓冲（调用方均为立即遍历消费，不跨周期持有）
        private static readonly List<KingdomStats> _topKingdomPool = new List<KingdomStats>();

        /// <summary>按 GDP 降序返回前 n 个王国统计（复用静态缓冲，调用方不可跨周期持有引用）。</summary>
        public static List<KingdomStats> TopKingdoms(int n)
        {
            var list = _topKingdomPool;
            list.Clear();
            list.AddRange(KingdomStats.Values);
            list.Sort((a, b) => b.GDP.CompareTo(a.GDP));
            if (n < 0) n = 0;
            if (n < list.Count)
                list.RemoveRange(n, list.Count - n);
            return list;
        }
    }
}
