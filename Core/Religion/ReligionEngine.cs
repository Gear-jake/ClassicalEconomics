using System;
using UnityEngine;
using EconomyMod.Models;

namespace EconomyMod.Core.Faith
{
    /// <summary>
    /// 【M3 宗教 v1】年度宗教引擎：凝聚力 + 教义效果。
    ///
    /// 数据全部来自原版：
    ///   · 国教 = <c>kingdom.getReligion()</c>；
    ///   · 神殿 = 城里 <c>buildings_dict_type["type_temple"]</c> 的数量；
    ///   · 信众占比 = 本国 units 里 <c>religion == 国教</c> 的比例（年度一次，O(人口)）；
    ///   · 教义 = <see cref="ReligionTraits"/> 注册的宗教特质，用 <c>religion.hasTrait</c> 读回。
    /// 输出只走既有通道：<c>Cabinet.CabinetPressure.Add</c>（稳定压力）；不直接改钱包。
    /// </summary>
    internal static class ReligionEngine
    {
        internal const string ModuleKey = "religion";
        internal static string PolicyKey { get { return SaveSchema.ReligionPolicy; } }
        internal const int PolicyTolerance = 1;    // bit0 宽容
        internal const int PolicyPersecution = 2;  // bit1 迫害

        internal static int PolicyOf(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return 0;
                long v;
                k.data.get(PolicyKey, out v);
                return (int)(v > 0L ? v : 0L);
            }
            catch (Exception) { return 0; }
        }

        internal static bool HasPolicy(Kingdom k, int bit) { return (PolicyOf(k) & bit) != 0; }

        /// <summary>
        /// 【C3 · 宗教改革】一次性动作：把国教改成本国信众最多的那个宗教（没有更优则不变）。
        /// 代价 = 民怨压力 +ReligReformPressure；成功返回改后的宗教名，失败返回 null。
        /// </summary>
        internal static string Reform(Kingdom k)
        {
            try
            {
                if (k == null || k.units == null || k.units.Count == 0) return null;
                var main = k.getReligion();
                var count = new System.Collections.Generic.Dictionary<Religion, int>(8);
                for (int i = 0; i < k.units.Count; i++)
                {
                    var a = k.units[i];
                    if (a == null) continue;
                    Religion r = null;
                    try { r = a.religion; } catch (Exception) { }
                    if (r == null || r == main) continue;
                    int c;
                    count.TryGetValue(r, out c);
                    count[r] = c + 1;
                }
                Religion best = null;
                int bestN = 0;
                foreach (var kv in count)
                {
                    if (kv.Key != null && kv.Value > bestN) { bestN = kv.Value; best = kv.Key; }
                }
                if (best == null || bestN <= 0) return null;
                try { Cabinet.CabinetPressure.Add(k, Models.UnrestConfig.Instance.ReligionReformPressure); } catch (Exception) { }
                try { k.setReligion(best); } catch (Exception) { }
                string bestName = null;
                try { bestName = best.data != null ? best.data.name : null; } catch (Exception) { }
                if (string.IsNullOrEmpty(bestName)) bestName = best.id.ToString();
                try { Core.RuntimeLog.Log("宗教改革：王国#" + k.id + " 改奉 " + bestName); } catch (Exception) { }
                return bestName;
            }
            catch (Exception) { return null; }
        }

        /// <summary>两条宗教政策互斥：切换某条时清掉另一条。</summary>
        internal static void SetPolicy(Kingdom k, int bit)
        {
            try
            {
                if (k == null || k.data == null) return;
                int cur = PolicyOf(k);
                int other = bit == PolicyTolerance ? PolicyPersecution : PolicyTolerance;
                int next = (cur & bit) != 0 ? (cur & ~bit) : ((cur & ~other) | bit);
                k.data.set(PolicyKey, (long)next);
            }
            catch (Exception) { }
        }

        /// <summary>少数派占比（0..1）：不信国教者 / 总人口。</summary>
        internal static float MinorityShareOf(Kingdom k)
        {
            try
            {
                if (k == null || k.units == null || k.units.Count == 0) return 0f;
                var main = k.getReligion();
                int total = 0, other = 0;
                for (int i = 0; i < k.units.Count; i++)
                {
                    var a = k.units[i];
                    if (a == null) continue;
                    total++;
                    try { if (main == null || a.religion != main) other++; } catch (Exception) { }
                }
                return total > 0 ? (float)other / total : 0f;
            }
            catch (Exception) { return 0f; }
        }

        internal static bool Enabled
        {
            get
            {
                // 【2026-11-26 用户决定】宗教整块移除（与其他模组冲突），恒关。
                return false;
            }
        }

        /// <summary>本国神殿数。</summary>
        internal static int TemplesOf(Kingdom k)
        {
            int n = 0;
            try
            {
                if (k == null || k.cities == null) return 0;
                for (int i = 0; i < k.cities.Count; i++)
                {
                    var c = k.cities[i];
                    if (c == null || c.buildings_dict_type == null) continue;
                    System.Collections.Generic.List<Building> list;
                    if (c.buildings_dict_type.TryGetValue("type_temple", out list) && list != null) n += list.Count;
                }
            }
            catch (Exception) { }
            return n;
        }

        /// <summary>信众占比（0..1）。</summary>
        internal static float FaithShareOf(Kingdom k, Religion r)
        {
            try
            {
                if (k == null || r == null || k.units == null || k.units.Count == 0) return 0f;
                int same = 0, total = 0;
                for (int i = 0; i < k.units.Count; i++)
                {
                    var a = k.units[i];
                    if (a == null) continue;
                    total++;
                    try { if (a.religion == r) same++; } catch (Exception) { }
                }
                return total > 0 ? (float)same / total : 0f;
            }
            catch (Exception) { return 0f; }
        }

        /// <summary>凝聚力 0..100：神殿 + 信众占比 + 教义修正。</summary>
        internal static int CohesionOf(Kingdom k)
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null) return 0;
                var r = k != null ? k.getReligion() : null;
                float v = TemplesOf(k) * cfg.ReligionCohesionPerTemple + FaithShareOf(k, r) * 40f;
                if (ReligionTraits.Has(r, ReligionTraits.Piety)) v += 15f;
                if (HasPolicy(k, PolicyTolerance)) v += 5f;
                if (HasPolicy(k, PolicyPersecution)) v -= 10f;
                if (ReligionTraits.Has(r, ReligionTraits.Tolerance)) v += 5f;
                if (ReligionTraits.Has(r, ReligionTraits.Zeal)) v -= 5f;
                return Math.Max(0, Math.Min(100, (int)Math.Round(v)));
            }
            catch (Exception) { return 0; }
        }

        internal static void RunYear(int year)
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null || !cfg.ReligionEnabled) return;
                var all = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (all == null) return;

                ReligionTraits.Init();

                int touched = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    var k = all[i];
                    if (k == null || k.isRekt()) continue;
                    var r = k.getReligion();
                    if (r == null) continue;

                    // 文艺复兴后按宗教稳定授予一条教义（同一宗教永远同一条）
                    try
                    {
                        if (0 >= (int)0)
                        {
                            bool has = false;
                            for (int t = 0; t < ReligionTraits.All.Length; t++)
                                if (ReligionTraits.Has(r, ReligionTraits.All[t])) { has = true; break; }
                            if (!has)
                            {
                                string pick = ReligionTraits.PickFor(r);
                                if (!string.IsNullOrEmpty(pick)) r.addTrait(pick, true);
                            }
                        }
                    }
                    catch (Exception) { }

                    int cohesion = CohesionOf(k);
                    float pressure = 0f;

                    // 【Q4=A 2026-11-18】凝聚力此前"算了不用"；现在接进民怨：
                    // 50 为中性，凝聚力越高越缓解（满 100 → −2），越低越加压（0 → +2）。
                    try { pressure -= (cohesion - 50) * 0.04f; } catch (Exception) { }

                    // 教义效果（稳定压力：负 = 缓解）
                    if (ReligionTraits.Has(r, ReligionTraits.Tolerance)) pressure -= 2f;
                    if (HasPolicy(k, PolicyTolerance)) pressure -= 3f;
                    if (HasPolicy(k, PolicyPersecution)) pressure += 4f;
                    if (ReligionTraits.Has(r, ReligionTraits.Zeal)) pressure += 2f;
                    if (ReligionTraits.Has(r, ReligionTraits.Piety)) pressure -= 1f;

                    // 神殿带来的稳定（每 2 座神殿 -1 压力，最多 -3）
                    int temples = TemplesOf(k);
                    pressure -= Math.Min(3f, temples * 0.5f);

                    try
                    {
                        int delta = (int)Math.Round(pressure);
                        if (delta != 0) Cabinet.CabinetPressure.Add(k, delta);
                        touched++;
                    }
                    catch (Exception) { }
                }

                if (touched > 0)
                    Debug.Log("[ClassicalEconomics] 宗教：本年结算 " + touched + " 国（教义 " + string.Join("/", ReligionTraits.All) + "）");
            }
            catch (Exception) { }
        }

        internal static void Reset()
        {
        }
    }
}
