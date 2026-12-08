using EconomyMod.Core.Compat;
using System.Collections.Generic;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 数据采集层：按周期遍历 World.world.units，读取每个存活 Actor 的
    /// 原生 money/loot 字段（只读，不写入原生数据）。
    /// 仅维护富豪榜 Top10 与年度富豪税候选池，不保留全量快照
    /// （统计计算由 EconomyEngine 在单遍遍历中顺带完成）。
    /// </summary>
    public static class DataCollector
    {
        /// <summary>富豪榜数据行（采集时顺带构建，供富豪榜直接使用，避免再次全量遍历）。</summary>
        public class RichEntryData
        {
            public long Id;
            public string Name;
            public string Kingdom;
            public float Wealth;
        }

        /// <summary>最近一次采集得到的财富 Top10（降序；未采集时为空）。</summary>
        public static readonly List<RichEntryData> TopRich = new List<RichEntryData>(10);
        /// <summary>
        /// 【兼容模式 G · 富豪榜口径说明】`TopRich` **只扫实体小人**的财富 —— 帝盒把人口虚拟化了，
        /// 它的「虚拟人口」不在这份榜单里，于是兼容模式下榜单数字明显偏小（用户口径：不许换源，
        /// 帝盒没有等价的"个人财富榜"接口，硬换只会误导），只允许在榜单顶部打一行口径说明。
        ///
        /// 为什么闸在这里、而不是 UI：`CompatMode.Active` 的读取白名单由
        /// `tools/Test-CompatMode.ps1` 的 `$AllowedActiveReaders` 锁定（零越界断言），
        /// 本文件已在白名单内（人口覆盖那处），UI 只消费本标志 ⇒ 不必再给 UI 开白名单口子。
        /// 未开兼容时本值为 false，富豪榜**一行都不变**。
        /// </summary>
        internal static bool RichListCompatNoteVisible { get { return CompatMode.Active; } }

        /// <summary>
        /// 采集时顺带收集的"富裕"智慧生物（wealth &gt; SpendingEngine.WealthyThreshold），
        /// 供 SpendingEngine.RunOncePerYear 直接消费，避免每年重复全量遍历。
        /// </summary>
        public static readonly List<Actor> WealthyPool = new List<Actor>();

        /// <summary>最近一次采集确认的文明 Actor 引用；消费者仍须实时复核存活、成员关系与财富。</summary>
        public static readonly List<Actor> AllCivPool = new List<Actor>(4096);

        /// <summary>富豪税"贫困线以下"公民缓冲（收税单遍顺带收集，避免 ApplyWealthTax 再全量遍历两遍）。</summary>
        private static readonly List<Actor> _poorPool = new List<Actor>(256);

        /// <summary>富豪税"税线以上"富人缓冲（收税单遍顺带收集，二遍仅遍历此池扣税，避免再全量遍历一遍）。</summary>
        private static readonly List<Actor> _richPool = new List<Actor>(256);

        // 富豪榜条目对象池：每年采集最多新建 0 个对象（复用池中条目）
        private static readonly List<RichEntryData> _entryPool = new List<RichEntryData>(10);

        /// <summary>进入主菜单或切换世界时释放 Unity 世界对象引用，不影响经济历史。</summary>
        public static void ClearWorldReferences()
        {
            for (int i = 0; i < TopRich.Count; i++) ReturnEntry(TopRich[i]);
            TopRich.Clear();
            WealthyPool.Clear();
            AllCivPool.Clear();
            _poorPool.Clear();
            _richPool.Clear();
        }

        private static void AddPositiveMoney(Actor actor, long amount)
        {
            while (actor != null && amount > 0)
            {
                int chunk = (int)System.Math.Min(amount, int.MaxValue);
                actor.addMoney(chunk);
                amount -= chunk;
            }
        }

        /// <summary>
        /// 执行一次采集。遍历 ActorManager.units_only_alive（public List&lt;Actor&gt;），
        /// 读取原生 money/loot 字段（只读），并顺带读取公民职业。
        /// 主线程仅"采集"：将纯数据（财富/王国/职业）写入 TradeSimulationWorker 缓冲，
        /// 全部统计计算在后台线程完成；富豪榜/富池等需 Actor 引用的池仍在主线程维护。
        /// 仅采集已建城或已建国的文明生物，排除未参与文明的野兽动物。
        /// applySideEffects=false 用于实时刷新（跳过工资发放等年度副作用，只做统计）。
        /// postCycle=false 用于按钮同步路径（采集后由调用方 ComputeAndConsumeSync 同步计算，不投递后台任务）。
        /// 返回后台统计是否提交成功（false = 已有周期在途，调用方应稍后重试）。
        /// maxUnits 为实时刷新预算：单次最多记录该数量的单位（默认 int.MaxValue 全量采集，语义不变）。
        /// </summary>
        public static bool Collect(bool applySideEffects = true, bool postCycle = true, int maxUnits = int.MaxValue)
        {
            _lastCollectComplete = true;   // 【名牌 GDP】默认视为完整；被 maxUnits 截断时置 false
            // 在途周期存在时拒绝本次采集：PostCycle 会被拒（数据滞留缓冲被下轮 BeginCycle 清空），
            // 且调用方随后的同步计算会以 _generation++ 作废在途任务，破坏年度周期（S2 根因防护）。
            if (postCycle && TradeSimulationWorker.IsBusy()) return false;
            // 将上一轮富豪榜条目归还对象池，避免每年新建
            for (int i = 0; i < TopRich.Count; i++) ReturnEntry(TopRich[i]);
            TopRich.Clear();
            WealthyPool.Clear();
            // 全文明缓冲每周期重建（v2.1.0 修复：此前从未清空、跨年持续追加，
            // 导致富豪税/繁荣注币/泡沫蒸发重复处理历史单位——GDP 虚高关键原因之一）
            AllCivPool.Clear();

            TradeSimulationWorker.BeginCycle();
            bool payWages = LaborEngine.BeginCycle(applySideEffects);
            GameHelpers.RefreshKingdomIndex();

            long actorsStamp = PerfSections.Begin();
            long wageTicks = 0;
            int wageCalls = 0;
            var aliveList = World.world != null && World.world.units != null
                ? World.world.units.units_only_alive : null;
            if (aliveList != null)
            {
                PerfCounters.NoteContext("fullscan:DataCollector");
                PerfCounters.MarkFullActorScan(aliveList.Count);
                int processed = 0;
                foreach (var actor in aliveList)
                {
                    if (actor == null || !actor.isAlive())
                        continue;
                    if (!GameHelpers.IsCivilizedActorExcludingSummons(actor))
                        continue;
                    AllCivPool.Add(actor);

                    float wealth;
                    if (!GameHelpers.TryGetWealth(actor, out wealth))
                        continue;

                    long kid = 0L;
                    try
                    {
                        if (actor.hasKingdom() && actor.kingdom != null && actor.kingdom.data != null)
                            kid = actor.kingdom.data.id;
                    }
                    catch (System.Exception) { }

                    // 【名牌 GDP】所属城市 id（与 kid 同一次读取；Actor.city 是 public 字段）
                    long cid = 0L;
                    try
                    {
                        var acity = actor.city;
                        if (acity != null && acity.data != null) cid = acity.data.id;
                    }
                    catch (System.Exception) { }

                    byte jobCode = LaborEngine.JobCodeOf(actor);
                    // 纯数据记录 → 后台统计
                    TradeSimulationWorker.AddActor(wealth, kid, cid, jobCode);

                    // 富豪榜 Top10（仅上榜竞争时插入，成本 O(1)~O(10)）
                    UpdateTopRich(actor, wealth);

                    // 富裕生物供 SpendingEngine 消费（避免其再次全量遍历）
                    if (wealth > SpendingEngine.WealthyThreshold) WealthyPool.Add(actor);

                    // 劳动分工：按职业发放工资（劳动创造财富）。实时刷新跳过此副作用。
                    if (payWages)
                    {
                        if (actorsStamp == 0) LaborEngine.PayCycleWage(actor, jobCode);
                        else
                        {
                            long wageStart = System.Diagnostics.Stopwatch.GetTimestamp();
                            LaborEngine.PayCycleWage(actor, jobCode);
                            wageTicks += System.Diagnostics.Stopwatch.GetTimestamp() - wageStart;
                            wageCalls++;
                        }
                    }

                    // 实时刷新预算：单次最多记录 maxUnits 个已采集单位（默认 int.MaxValue，不截断）
                    if (++processed >= maxUnits)
                    {
                        // 【名牌 GDP】预算截断 ⇒ 本周期数据**不完整**（只可能出现在实时刷新路径）。
                        // 残缺的城市 GDP 会被整批拒绝发布（见 CityGdpLedger），避免名牌显示假数字。
                        _lastCollectComplete = false;
                        break;
                    }
                }
            }

            if (actorsStamp != 0)
            {
                double ticksToMs = 1000d / System.Diagnostics.Stopwatch.Frequency;
                double actorMs = (System.Diagnostics.Stopwatch.GetTimestamp() - actorsStamp) * ticksToMs;
                if (actorMs >= 20)
                    RuntimeLog.Debug(System.FormattableString.Invariant($"性能·角色采集：耗时={actorMs:F1}ms 工资={wageTicks * ticksToMs:F1}ms 调用={wageCalls} 存活={aliveList?.Count ?? 0}"));
            }
            PerfSections.End("CollectActors", actorsStamp);
            long kingdomsStamp = PerfSections.Begin();
            // 王国事实（人口/承载/食物/城市/船只/首都坐标）→ 纯数据，供后台统计（人口/生产函数/价格）
            var kingdoms = World.world != null ? World.world.kingdoms : null;
            if (kingdoms != null)
            {
                foreach (var k in kingdoms)
                {
                    if (k == null || k.data == null) continue;
                    int pop = 0, cap = 0, cities = 0, boats = 0;
                    try { pop = k.getPopulationTotal(); } catch (System.Exception) { }
                    // 【兼容模式 P2 · 2026-10-22】帝盒把人口**虚拟化**了：原版 getPopulationTotal 只数实体小人，
                    //   实机症状是「世界里 462 人、我们只算出 5 人 ⇒ GDP 5 / 人均 0.8 / 基尼 0.833 自相矛盾」。
                    //   用户口径「读这些模组自己的」⇒ 兼容模式下人口改读帝盒 `CityPopulationSystem.GetTotal(city)` 的求和；
                    //   拿不到就**保持原值**（绝不写 0 冒充数据）。
                    if (CompatMode.Active)
                    {
                        try
                        {
                            float ecPop;
                            if (CompatMetrics.TryKingdomPopulation(k, out ecPop) && ecPop > 0f) pop = (int)ecPop;
                        }
                        catch (System.Exception) { }
                    }
                    try { cap = k.getPopulationTotalPossible(); } catch (System.Exception) { }
                    try { foreach (var c in k.getCities()) cities++; } catch (System.Exception) { }
                    try { boats = k.countBoats(); } catch (System.Exception) { }
                    TradeSimulationWorker.AddKingdom(k.data.id, GameHelpers.SafeKingdomName(k),
                        pop, cap, cities, boats);
                    // 【W3-A】原第五参数（LawEngine.GetMods 快照）随法典系统删除。
                }
            }

            // 提交后台计算（主线程零计算；结果由 EconomyTickRunner 轮询消费）。
            // postCycle=false（按钮同步路径）时不投递后台任务，交由调用方同步计算。
            PerfSections.End("CollectKingdoms", kingdomsStamp);
            if (!postCycle) return true;
            long queueStamp = PerfSections.Begin();
            try { return TradeSimulationWorker.PostCycle(true, _lastCollectComplete); }
            finally { PerfSections.End("CollectQueueWorker", queueStamp); }
        }

        /// <summary>【名牌 GDP】最近一次采集是否**完整**遍历了世界单位列表
        /// （false = 被 maxUnits 预算截断，只可能出现在实时刷新路径）。</summary>
        internal static bool LastCollectComplete { get { return _lastCollectComplete; } }

        private static bool _lastCollectComplete = true;

        /// <summary>
        /// 年度累进税（全员再分配）：对全球所有"财富 &gt; 人均×税线"的公民按
        /// "超出部分×税率"征税（每人单次上限自身财富 MaxRatio），均分给所有
        /// "财富 &lt; 人均×贫困线"的公民。覆盖全人口而非 TopN，规模与劳动工资
        /// 同量级，直接、持续地降低全球基尼系数。
        /// 合并遍历：一遍收穷/收富缓冲，二遍仅对富人缓冲扣税，穷人缓冲分发
        /// （原为两遍全量遍历 + 一遍穷人缓冲，现仅一遍全量遍历）。
        /// 依赖本周期全球人均（EconomyEngine.AvgWealth），须在后台统计消费后调用。
        /// </summary>
        public static void ApplyWealthTax()
        {
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.WealthTaxEnabled) return;

            float avg = EconomyEngine.AvgWealth;
            if (avg <= 0f) return;
            float ratio = Mathf.Clamp(cfg.WealthTaxRatio, 0f, 0.5f);
            // 【R3】税率来源切换（**不改税制结构**：仍是"富人线以上按比例征、税款均分给穷人"）：
            //   estates 开关打开 → 按阶层取率（贵族 5% / 士兵 8% / 市民 15% / 平民 20%，来自 EstateProfile）；
            //   关闭 → 沿用旧的统一 wealth_tax_ratio（镜像承诺：关掉阶层 = 回到 R2 之前的行为）。
            bool estateTiers = cfg.EconReworkEnabled && cfg.EstatesEnabled;
            if (!estateTiers && ratio <= 0f) return;

            float taxLine = avg * Mathf.Max(1f, cfg.WealthTaxLineMult);
            const float PoorLineMult = 0.8f;  // 贫困线：人均 × 0.8（内部固定，简化配置）
            const float MaxRatio = 0.5f;      // 单人单次扣税上限占其财富比例（内部固定）
            float poorLine = avg * PoorLineMult;

            // 第一遍：只遍历最近一次主线程采集确认的文明引用；财富仍在本阶段实时读取。
            // 因 taxLine ≥ avg > poorLine = avg × 0.8，两池互斥，单遍分类与原两遍分类逐位一致。
            var poor = _poorPool;
            var rich = _richPool;
            poor.Clear();
            rich.Clear();
            foreach (var actor in AllCivPool)
            {
                if (actor == null || !actor.isAlive()) continue;
                if (!GameHelpers.IsCivilizedActorExcludingSummons(actor)) continue;
                float w;
                if (!GameHelpers.TryGetWealth(actor, out w)) continue;
                if (w < poorLine) poor.Add(actor);
                else if (w > taxLine) rich.Add(actor);
            }
            // 先确认存在接收者，再执行扣款，避免税款因贫困池为空而消失。
            if (poor.Count == 0) return;

            long totalTax = 0;
            // 第二遍：仅对富人缓冲扣税（不再遍历全量 aliveList）。
            foreach (var actor in rich)
            {
                if (actor == null || !actor.isAlive()) continue;
                float w;
                if (!GameHelpers.TryGetWealth(actor, out w)) continue;
                if (w > taxLine)
                {
                    // 【R3】税率按阶层取（关闭阶层开关时退回统一比率）
                    float rate = ratio;
                    if (estateTiers)
                    {
                        // 市民线取本城缓存（R2 分类时写入；0 = 尚未分类 → Unit 全算平民）
                        int line = 0;
                        try
                        {
                            var acity = actor.city;
                            if (acity != null)
                            {
                                var cd = Data.CityEconomy.Of(acity);
                                if (cd != null) line = cd.BurgherLine;
                            }
                        }
                        catch (System.Exception) { }
                        rate = Mathf.Clamp(Estates.EstateProfile.RateOf(Estates.EstateClassifier.EstateOf(actor, line)), 0f, 0.5f);
                    }
                    if (rate <= 0f) continue;
                    long tax = (long)Mathf.Min((w - taxLine) * rate, w * MaxRatio);
                    if (tax > 0)
                    {
                        int charged = (int)System.Math.Min(tax, int.MaxValue);
                        try { actor.addMoney(-charged); totalTax += charged; } catch (System.Exception) { }
                    }
                }
            }
            if (totalTax <= 0) return;

            int poorCount = poor.Count;

            // 第二遍：税款均分给贫困线以下公民（只遍历穷人缓冲，余数补给第一个）。
            // 注意：per==0（税款总额 < 贫困人口数）时仍须分发——余数=totalTax 全部补给第一个穷人，
            // 保证收上来的税款绝不凭空消失（金币守恒）。
            long per = totalTax / poorCount;
            long remainder = totalTax - per * poorCount;
            for (int i = 0; i < poorCount; i++)
            {
                var actor = poor[i];
                if (actor == null || !actor.isAlive()) continue;
                long give = per + (i == 0 ? remainder : 0);
                if (give <= 0) continue;
                try { AddPositiveMoney(actor, give); } catch (System.Exception) { }
            }

            GameHelpers.Log($"[ClassicalEconomics] 年度累进税：征税 {totalTax} 金币 → {poorCount} 名贫困公民（人均+{per}）");
        }

        /// <summary>将单位按财富降序插入 TopRich（最多保留 10 条）。</summary>
        private static void UpdateTopRich(Actor actor, float wealth)
        {
            if (TopRich.Count == 10 && wealth <= TopRich[TopRich.Count - 1].Wealth)
                return; // 快速淘汰：未超过当前末位

            string kingdomName = "";
            try
            {
                if (actor.hasKingdom() && actor.kingdom != null &&
                    actor.kingdom.data != null && actor.kingdom.data.name != null)
                    kingdomName = actor.kingdom.data.name;
            }
            catch (System.Exception) { }

            // 从对象池取条目，避免每年为 Top10 新建对象
            var entry = RentEntry();
            entry.Id = actor.id;
            entry.Name = GameHelpers.SafeName(actor);
            entry.Kingdom = kingdomName;
            entry.Wealth = wealth;

            int idx = 0;
            while (idx < TopRich.Count && TopRich[idx].Wealth >= wealth) idx++;
            TopRich.Insert(idx, entry);
            if (TopRich.Count > 10)
            {
                ReturnEntry(TopRich[10]);
                TopRich.RemoveAt(10);
            }
        }

        private static RichEntryData RentEntry()
        {
            if (_entryPool.Count > 0)
            {
                var e = _entryPool[_entryPool.Count - 1];
                _entryPool.RemoveAt(_entryPool.Count - 1);
                return e;
            }
            return new RichEntryData();
        }

        private static void ReturnEntry(RichEntryData e)
        {
            if (e == null) return;
            e.Name = null;
            e.Kingdom = null;
            e.Wealth = 0f;
            e.Id = 0L;
if (_entryPool.Count < 16) _entryPool.Add(e);
        }

        // ===== 静态缓冲缩容（MemoryCleanupEngine 空闲期调用；只缩容，不清内容，语义不变）=====

        private static int TrimList<T>(List<T> list)
        {
            try
            {
                if (list.Capacity > 4096 && list.Capacity > list.Count * 4)
                {
                    list.TrimExcess();
                    return 1;
                }
            }
            catch (System.Exception) { }
            return 0;
        }

        /// <summary>对全部静态 List 缓冲/缓存执行 TrimExcess，返回实际收缩的列表数。</summary>
        public static int TrimMemory()
        {
            int shrunk = 0;
            shrunk += TrimList(TopRich);
            shrunk += TrimList(WealthyPool);
            shrunk += TrimList(AllCivPool);
            shrunk += TrimList(_poorPool);
            shrunk += TrimList(_richPool);
            shrunk += TrimList(_entryPool);
            return shrunk;
        }
    }
}
