using System.Collections.Generic;
using EconomyMod.Models;
using EconomyMod.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>抉择事件：**后果执行**部分（W3.4 拆分自 DecisionEvents.cs）。
    /// 全部组合现有通道（金库/征税/济贫/外交好感/动荡/战争），金币守恒；
    /// 与核心判定分离后，改效果不会碰到抽签与冷却逻辑。</summary>
    public static partial class DecisionEvents
    {
        // ===== 后果执行（全部组合现有通道，金币守恒）=====

        private static void Execute(EventDef d, Kingdom k, int optIndex, int year, bool isPlayer)
        {
            if (d == null || optIndex < 0 || optIndex >= d.options.Count) return;
            if (k == null || k.data == null) return; // 王国已亡：事件自然落空（不退款——金库/条件本就属于已亡国）
            var o = d.options[optIndex];
            long goldMoved = 0;
            var stats = NationEngine.NationStats();
            float gdp = stats?.GDP ?? 0f;
            bool playerInvolved = isPlayer || k.data.id == NationEngine.NationKingdomId;

            // 【兼容模式 · 帝盒 · 事件侧让位】用户口径「帝盒有的我们全让位，只留显示层与事件层」：
            //   **我们自己的钱**（我们的金库 / 实体小人的钱包）在兼容模式下一分不动；需要动钱的四段效果分两种处置：
            //     · 金库变动（GDP 比例）、个体财富（逐人加/扣钱）⇒ **整段跳过**（帝盒已有对应机制）；
            //     · 居民征税、济贫发放（A2，2026-10-24）⇒ **改走帝盒账本**：扣/补的是帝盒的「民间真钱现金」
            //       (`civilian_wallet_reserve.cash`)，收上来的钱进帝盒自己的税收管道，发出去的钱从帝盒王国国库出；
            //       帝盒那套账拿不到 ⇒ 仍然整段跳过（不回退去动我们的钱、不写 0 冒充）。
            //   叙事（结果横幅 + 史书事件流 + 玩家通知）、特质、关系、稳定、事件权重等非钱效果**一律照旧** ——
            //   所以事件仍然抽、仍然弹窗、玩家仍然能决断。
            // ⚠ 不重复闸：NationEngine.TrySpend / AddTreasury / CollectFromResidents / DistributeToPoor
            //   内部各自已有 CompatMode.Active 闸；这里闸的是**本文件的效果出入口**（含 goldMoved 记账，
            //   否则会给玩家报一笔没发生的钱）。
            bool compatMoneyOff = Compat.CompatMode.Active;

            // 1. 金库变动（GDP 比例；负 = 支出）—— 兼容模式跳过（金库真源在帝盒 KingdomExtraData.Money）
            if (!compatMoneyOff && o.treasuryGdpRatio != 0f && playerInvolved)
            {
                long amount = (long)(gdp * o.treasuryGdpRatio);
                if (amount > 0) { NationEngine.AddTreasury(amount); goldMoved = amount; }
                else if (amount < 0)
                {
                    long cost = -amount;
                    if (NationEngine.TrySpend(cost)) goldMoved = -cost;
                }
            }

            // 2. 居民征税（财富比例 → 金库；真实转移）
            //    · 未开兼容：一行未改 —— 我们自己的口径（实体国民 → 我们金库）。
            //    · 兼容模式（A2）：改走**帝盒账本** —— 税率作用在帝盒自己的「可征税民间现金」(`TaxableCash`)上，
            //      扣下来的真钱经帝盒的税收管道 `TreasurySystem.CollectResidentTax` 入城市/国库（含它的控制力打折、
            //      税基流失、腐败漏损、央地分成）。它这套账拿不到 ⇒ **整段跳过**：不回退去扣我们的钱、不写 0。
            if (o.residentsTaxRatio > 0f && playerInvolved)
            {
                if (compatMoneyOff) { long ecTax = 0L; if (Compat.CompatMetrics.TryCollectResidentTax(k, o.residentsTaxRatio, out ecTax)) goldMoved += ecTax; }
                else
                {
                    long target = (long)((stats?.ActorCount ?? 0) * (stats?.AvgWealth ?? 0f) * o.residentsTaxRatio);
                    long collected = NationEngine.CollectFromResidents(k, target);
                    NationEngine.AddTreasury(collected);
                    goldMoved += collected;
                }
            }

            // 3. 济贫分发（金库 → 贫民；真实转移）
            //    · 未开兼容：一行未改 —— `TrySpend` 出账 + `DistributeToPoor` 给国民发真金币。
            //    · 兼容模式（A2）：帝盒王国国库 → 各城民间真钱现金（权重 = 平民桶人口，退化为总人口）；
            //      它这套账拿不到 ⇒ **整段跳过**（不回退我们的 TrySpend/DistributeToPoor、不写 0）。
            if (o.poorReliefRatio > 0f && playerInvolved)
            {
                long fund = (long)(NationEngine.Treasury * o.poorReliefRatio);
                if (compatMoneyOff) { long ecGiven = 0L; if (fund > 0L) Compat.CompatMetrics.TryRelieveResidents(k, fund, out ecGiven); }
                else if (fund > 0 && NationEngine.TrySpend(fund))
                    NationEngine.DistributeToPoor(k, fund, stats);
            }

            // 4. 全局外交好感
            if (o.goodwillAll != 0)
                NationDiplomacy.AddGoodwillAll(o.goodwillAll);

            // 5. 动荡
            if (o.unrest)
            {
                try { UnityEngine.Debug.Log("[ClassicalEconomics] 煽动类事件效果已删除（用户指令：只保留基尼过高→暴动）"); } catch (System.Exception) { }
            }

            _readyYear[d.id] = year + System.Math.Max(0, d.cooldownYears);

            // 5.4 商路断绝：商业税减半至指定年（BankEngine 消费）
            if (o.commercePenaltyYears > 0)
                BankEngine.SetCommercePenalty(year + o.commercePenaltyYears);

            // 5.45 v1.8 效果库扩展：宣战/结盟/迁都/建筑升级/个体财富/世界大战
            if (o.declareWarTarget >= -1 && o.declareWarTarget != 0)
            {
                var t = NationDiplomacy.PickTarget(k, o.declareWarTarget, true);
                if (t != null)
                {
                    string msg;
                    NationDiplomacy.StartWarBetween(k, t, out msg);
                }
            }
            if (o.formAllianceTarget >= -1 && o.formAllianceTarget != 0)
            {
                var t = NationDiplomacy.PickTarget(k, o.formAllianceTarget, false);
                if (t != null)
                {
                    string msg;
                    NationDiplomacy.FormAllianceBetween(k, t, out msg);
                }
            }
            if (o.moveCapital) TryMoveCapital(k);
            if (o.upgradeBuildings > 0) TryUpgradeBuildings(k, o.upgradeBuildings);
            if (o.citizenWealthRatio != 0f) TryCitizenWealth(k, stats, o.citizenWealthRatio);
            if (o.worldWar) TryWorldWar(k);

            // 5.5 连锁：按选项把后续事件排入队列（跨年生成，绕过概率/冷却）
            if (!string.IsNullOrEmpty(d.chainNext) && FindDef(d.chainNext) != null
                && (d.chainAfterOption < 0 || d.chainAfterOption == optIndex)
                && k.data != null)
            {
                _chains.Add(new ChainSpawn
                {
                    DefId = d.chainNext,
                    KingdomId = k.data.id,
                    DueYear = year + System.Math.Max(1, d.chainDelay)
                });
            }

            // 6. 结果横幅（进史书级事件流，Detail=渲染后文本供事件窗展示）+ 玩家屏上通知。
            // Detail 先做名字代入：{king}/{kingdom} 在记录时即替换（AI 国无弹窗，渲染只能读 Detail）。
            string resKey = "ev_" + d.id + "_res" + (optIndex + 1);
            string resText = Contextualize(Services.LocalizationService.Get(resKey), k.data.id);
            EventStreamService.Record(TypeDecision, GameHelpers.SafeKingdomName(k), optIndex + 1, resText);
            if (isPlayer)
            {
                if (goldMoved != 0)
                    GameHelpers.Notify(string.Format(resText, NationEngine.FormatGold(System.Math.Abs(goldMoved))));
                else GameHelpers.Notify(resText);
            }
        }

        // ===== v1.8 效果执行辅助（全部静默失败，遵循 fail-closed 惯例）=====

        /// <summary>迁都：选王国第二大城市（按 GDP 优先级；无第二城不动）。</summary>
        private static void TryMoveCapital(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return;
                _capitalPool.Clear();
                NationEngine.SnapshotCities(k, _capitalPool);
                if (_capitalPool.Count < 2) return;
                City best = null;
                long bestPop = -1;
                for (int i = 0; i < _capitalPool.Count; i++)
                {
                    var c = _capitalPool[i];
                    if (c == null) continue;
                    if (k.capital != null && c == k.capital) continue; // 跳过当前首都
                    long pop = 0;
                    try { pop = c.getPopulationPeople(); } catch (System.Exception) { }
                    if (pop > bestPop) { bestPop = pop; best = c; }
                }
                if (best != null) k.setCapital(best);
            }
            catch (System.Exception) { }
        }

        /// <summary>升级 N 座可升级建筑：逐城遍历，Building.upgradeBuilding() 反射一次；静默跳过不可升级/施工中。</summary>
        private static void TryUpgradeBuildings(Kingdom k, int n)
        {
            try
            {
                if (k == null || k.data == null || n <= 0) return;
                if (_upgradeMethod == null && !_upgradeProbed)
                {
                    _upgradeProbed = true;
                    try
                    {
                        _upgradeMethod = typeof(Building).GetMethod("upgradeBuilding",
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                            | System.Reflection.BindingFlags.Instance);
                    }
                    catch (System.Exception) { }
                }
                if (_upgradeMethod == null) return;

                _capitalPool.Clear();
                NationEngine.SnapshotCities(k, _capitalPool);
                int done = 0;
                for (int ci = 0; ci < _capitalPool.Count && done < n; ci++)
                {
                    var c = _capitalPool[ci];
                    if (c == null || c.buildings == null) continue;
                    for (int bi = 0; bi < c.buildings.Count && done < n; bi++)
                    {
                        var b = c.buildings[bi];
                        if (b == null) continue;
                        try
                        {
                            object r = _upgradeMethod.Invoke(b, null);
                            if (r is bool ok && ok) done++;
                        }
                        catch (System.Exception) { }
                    }
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>个体财富：ratio>0 给 top 富豪发钱（分块 addMoney）；&lt;0 按人均比例随机扣钱（clamp 0 保底）。
        /// **兼容模式整段跳过**（帝盒自己在管个人财富/阶层；我们只留叙事）。</summary>
        private static void TryCitizenWealth(Kingdom k, EconomyMod.Models.KingdomStats stats, float ratio)
        {
            try
            {
                if (Compat.CompatMode.Active) return;
                if (k == null || k.units == null || ratio == 0f) return;
                long perCapita = (long)((stats?.AvgWealth ?? 0f) * System.Math.Abs(ratio));
                if (perCapita <= 0) return;
                var pool = _citizenPool;
                pool.Clear();
                foreach (var a in k.units)
                {
                    if (a == null || !a.isAlive()) continue;
                    if (!GameHelpers.IsCivilizedActor(a)) continue;
                    pool.Add(a);
                }
                if (ratio > 0)
                {
                    // 发财：按财富排序取 top 25%（至少 1 人）
                    pool.Sort((x, y) =>
                    {
                        try { return GameHelpers.TryGetWealth(x, out float wx) && GameHelpers.TryGetWealth(y, out float wy)
                            ? wy.CompareTo(wx) : 0; }
                        catch (System.Exception) { return 0; }
                    });
                    int count = System.Math.Max(1, pool.Count / 4);
                    for (int i = 0; i < count && i < pool.Count; i++)
                        GameHelpers.AddPositiveMoney(pool[i], perCapita);
                }
                else
                {
                    // 破产：随机扣池中 30%（至少 1 人），逐人扣到 0 为止
                    int count = System.Math.Max(1, pool.Count * 3 / 10);
                    for (int i = 0; i < count && pool.Count > 0; i++)
                    {
                        var a = pool[UnityEngine.Random.Range(0, pool.Count)];
                        pool.RemoveAt(pool.IndexOf(a));
                        try { if (GameHelpers.TryGetWealth(a, out float w) && w > 0) a.addMoney(-(int)System.Math.Min(int.MaxValue, System.Math.Min(perCapita, w))); }
                        catch (System.Exception) { }
                    }
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>世界大战：public eventSpite（全世界攻事件国；单世界仅一场总战争，已存在则无效果）。</summary>
        private static void TryWorldWar(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return;
                var d = World.world != null ? World.world.diplomacy : null;
                if (d == null) return;
                d.eventSpite(k);
            }
            catch (System.Exception) { }
        }

        // v1.8 效果辅助缓存（主线程年度路径；仅分配一次）
        private static readonly List<City> _capitalPool = new List<City>(8);
        private static readonly List<Actor> _citizenPool = new List<Actor>(64);
        private static System.Reflection.MethodInfo _upgradeMethod;
        private static bool _upgradeProbed;

    }
}
