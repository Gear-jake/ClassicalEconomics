using System;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-11-30 用户要求】船只战利品收归国库。
    ///
    /// 调查结论（原版 0.51）：<c>Actor.loot</c> 只有**平民交税**那条链会消费
    /// （<c>BehActorGiveTax</c> → <c>takeAllOwnLoot()</c>），而船（<c>asset.is_boat</c>）
    /// 不跑职业行为、也没人给它派税，所以它打劫/击杀攒下的 loot 会**永久趴着**，
    /// 等于从经济循环里漏出去（钱只进不出、又不参与我们的账）。
    ///
    /// 做法：每年一次，把**本国船只**身上的 loot 收进国家金库，
    /// 用原版 <c>lootEmpty()</c> 清零（不自己改 data 字段），金额走 <c>NationEngine.AddTreasury</c>。
    /// 只在扮演状态下生效，不影响未认领的局。
    /// </summary>
    internal static class BoatLootSweep
    {
        internal static int LastSweepBoats;
        internal static long LastSweepAmount;

        internal static void RunYear(int year)
        {
            try
            {
                long kid = NationEngine.NationKingdomId;
                if (kid == 0L) return;
                var world = World.world;
                if (world == null || world.units == null) return;
                var list = world.units.units_only_alive;
                if (list == null) return;

                int boats = 0;
                long total = 0L;
                for (int i = 0; i < list.Count; i++)
                {
                    var a = list[i];
                    if (a == null || !a.isAlive()) continue;
                    bool isBoat = false;
                    try { isBoat = a.asset != null && a.asset.is_boat; } catch (Exception) { }
                    if (!isBoat) continue;
                    long owner = 0L;
                    try { owner = a.kingdom != null ? a.kingdom.id : 0L; } catch (Exception) { }
                    if (owner != kid) continue;
                    int loot = 0;
                    try { loot = a.loot; } catch (Exception) { loot = 0; }
                    if (loot <= 0) continue;
                    try
                    {
                        a.lootEmpty();      // 原版清零入口
                        boats++;
                        total += loot;
                    }
                    catch (Exception) { }
                }

                LastSweepBoats = boats;
                LastSweepAmount = total;
                if (total > 0L)
                {
                    try { EconomyMod.Core.Treasury.NationTreasury.Instance.Credit(total, "boat_loot_sweep"); } catch (Exception) { }
                    try { RuntimeLog.Debug("[船只] 战利品收归国库：" + boats + " 艘 · " + total + " 金（" + year + " 年）"); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        internal static void Reset()
        {
            LastSweepBoats = 0;
            LastSweepAmount = 0L;
        }
    }
}
