using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Models;
using EconomyMod.Services;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>消费方式类型（统一分派与回退，新增消费只需加枚举值 + 实现 Try* 方法）。</summary>
    public enum SpendKind
    {
        BuyWeapon, BuildInvestment, CraftArsenal,
        WholesaleWeapons, EraEvent, Charity, PayTax
    }

    /// <summary>
    /// 智慧生物消费系统：每年让富裕的智慧生物大量消费金币，缓解"硬币过多"。
    /// 金币不凭空消失——全部真实转移给城市领袖（购买武器 / 缴纳市税）
    /// 或同城最穷的智慧生物（慈善施舍），并让生物获得真实回报：
    /// 购买/打造/批发武器：v1.4.1 起不再调用原版锻造 API，而是按装备强度分层
    /// （弱/中/强，按 equipment_value 在同类装备内分位）直接凭空生成游戏内已有
    /// 的武器/盔甲/头盔/靴子/戒指/护符并给本国单位穿戴——强度越高，概率越低、
    /// 金钱需求越高（弱 30 / 中 80 / 强 200），消费越多可购件数越多。
    /// </summary>
    public static class SpendingEngine
    {
        /// <summary>富裕判定阈值：金币超过该值的智慧生物才会消费（调低以扩大消费覆盖面）。</summary>
        public const int WealthyThreshold = 40;

        private static readonly System.Random _rng = new System.Random();
        private static BuildingAsset _towerAsset;

        // ===== 性能优化：复用消费缓冲，避免 GC 分配 =====
        private static readonly List<Actor> _cityPool = new List<Actor>();
        private static readonly Dictionary<long, bool> _kingdomWarCache = new Dictionary<long, bool>();
        private static readonly Dictionary<City, Actor> _poorestCityActorCache = new Dictionary<City, Actor>();
        private const int BuildCooldownCycles = 50;
        private static readonly Dictionary<long, int> _lastBuildCycle = new Dictionary<long, int>();
        private static readonly List<long> _expiredCityIds = new List<long>();

        /// <summary>每年调用一次：富裕智慧生物按财富比例消费。
        /// 富人列表由 DataCollector.Collect 在单遍遍历中顺带收集（WealthyPool），
        /// 本方法不再全量扫描，仅打乱 + 逐个消费。</summary>
        public static void RunOncePerYear()
        {
            long subCollect = PerfCounters.BeginSub();
            ClearWorldReferences();
            PruneExpiredCityActions(EconomyEngine.CycleIndex);
            try
            {
                if (World.world == null) return;
                var actors = DataCollector.WealthyPool;
                if (actors.Count == 0) return;

                // 打乱富人列表，避免每轮都优先处理同一批
                for (int i = actors.Count - 1; i > 0; i--)
                {
                    int j = _rng.Next(i + 1);
                    var tmp = actors[i]; actors[i] = actors[j]; actors[j] = tmp;
                }

                PerfCounters.EndSub("Spending.Collect", subCollect);
                // 【W4.8·方案A+B：跨帧摊派】原实现把整批富人一次性消费完，实测
                // `Spending.Apply` 单年 1005.50 ms（5000 富人 × 每人生成装备），是年度管线里
                // 最明显的可见卡顿（见 docs/性能矩阵_20261018.md）。
                // 现在改成"每帧只做一部分、剩余留到后续帧"：货币回收**总量不变**，
                // 只是不再在一帧里做完 —— 时间与分配同时被摊平（方案 A 降分配峰值 + 方案 B 限流）。
                _applyActors = actors;
                _applyIndex = 0;
                _applyActive = true;
                _applyKindCounts = new int[8];
                _applyFallback = 0;
                _heavySpentThisYear = 0;   // 昂贵类年度预算随批次清零
                ApplySlice(ApplyStartBudgetMs);
            }
            finally
            {
                ClearWorldReferences();
            }
        }

        /// <summary>本年度消费批次的起始预算（毫秒）：**只做"点火"**。
        /// 【W4②】原值 8ms —— 年度阶段里一次性烧 8ms 是"年度尖峰"的一部分；改成 2ms 后
        /// 年度阶段几乎不花时间，剩余工作全部交给 <see cref="TickFrame"/>（每帧 3ms）消化。
        /// 总量与分配比例一分不变（只是"什么时候做"变了）。</summary>
        private const int ApplyStartBudgetMs = 2;

        /// <summary>每帧续做的预算（毫秒）：3ms 远低于一帧 33ms，肉眼不可见。</summary>
        private const int ApplyFrameBudgetMs = 3;

        /// <summary>【W4②】单次切片的**硬上限**（无论预算是否用尽）。
        /// 昂贵消费类（买武器/造军械/批发武器）单个可达数 ms，光靠毫秒预算挡不住"这一帧做了 1 个很贵的"；
        /// 有这条硬上限，单帧最坏开销 ≈ 预算 + 1 个昂贵 actor。
        /// 【W4-2】48 → 16：48 个廉价消费累加也能到 2~4ms，超出"单帧 ≤2ms"的目标；16 个时典型 ≈0.3~1ms。
        /// 代价：5864 单位里 5000 富人 ÷ 16 ≈ 313 帧消化（@30fps ≈ 10 秒），与"整批跨帧"的既有语义一致。</summary>
        private const int ApplyMaxActorsPerSlice = 16;

        // ===== 跨帧摊派的批次状态（每年重建一次）=====
        private static List<Actor> _applyActors;
        private static int _applyIndex;
        private static bool _applyActive;
        private static int[] _applyKindCounts;
        private static int _applyFallback;
        private static int _applySlices;

        /// <summary>每帧由 EconomyModMain.Update() 调用：把上一年没做完的消费批次继续做完。</summary>
        public static void TickFrame()
        {
            if (!_applyActive) return;
            try { ApplySlice(ApplyFrameBudgetMs); }
            catch (System.Exception) { _applyActive = false; }
        }

        /// <summary>把当前批次在给定时间预算内尽量多做；做完则结算计数并收尾。</summary>
        private static void ApplySlice(int pBudgetMs)
        {
            if (!_applyActive || _applyActors == null) return;
            bool log = UnrestConfig.Instance.LogToWorldLog;
            int cap = UnrestConfig.Instance.SpendingCapPerYear;
            int threshold = SpendingEngine.WealthyThreshold;
            long subApply = PerfCounters.BeginSub();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int processed = _applyIndex;
            int[] kindCounts = _applyKindCounts ?? new int[8];
            int fallbackCount = _applyFallback;
            _applySlices++;
            int sliceStart = _applyIndex;
            while (_applyIndex < _applyActors.Count)
            {
                if (++processed > cap) break;
                // 【W4②】预算**每个 actor 查一次**（原先是 `(_applyIndex & 15) == 0` 每 16 个查一次）：
                //   Stopwatch.GetTimestamp ≈ 25ns，全年 5000 人 ≈ 0.1ms，可以忽略；
                //   而"每 16 个查一次"意味着一次切片最多**超调 16 个昂贵消费**
                //   —— 8ms 预算实测跑出 82ms，尖峰就是这么来的。
                if (watch.ElapsedMilliseconds >= pBudgetMs) break;
                // 【W4②】硬上限：即使预算没到，单次切片也不超过 N 个（见 ApplyMaxActorsPerSlice）
                if (_applyIndex - sliceStart >= ApplyMaxActorsPerSlice) break;
                var actor = _applyActors[_applyIndex];
                _applyIndex++;
                if (actor == null) continue;
                int money;
                try { money = Mathf.Max(0, Mathf.RoundToInt(actor.money)); }
                catch (System.Exception) { continue; }
                if (money <= threshold) continue;
                int spend = Mathf.Clamp((money - threshold) * 2 / 3, 10, 400);
                float consumeMult = ConsumeMult(actor.kingdom);
                if (consumeMult != 1f) spend = Mathf.Clamp((int)(spend * consumeMult), 10, 600);
                SpendKind kind = PickSpendKindByContext(actor);
                bool spent = false;
                string note = "";
                if (kind == SpendKind.BuyWeapon || kind == SpendKind.CraftArsenal || kind == SpendKind.WholesaleWeapons)
                {
                    if (_heavySpentThisYear >= HeavySpendBudgetPerYear) kind = SpendKind.PayTax;
                    else _heavySpentThisYear++;
                }
                spent = kind switch
                {
                    SpendKind.BuyWeapon         => TryBuyWeapon(actor, spend, out note),
                    SpendKind.BuildInvestment   => TryBuildInvestment(actor, spend, out note),
                    SpendKind.CraftArsenal      => TryCraftArsenal(actor, spend, out note),
                    SpendKind.WholesaleWeapons  => TryWholesaleWeapons(actor, spend, out note),
                    SpendKind.EraEvent           => TryEraEvent(actor, spend, out note),
                    SpendKind.Charity            => TryCharity(actor, spend, out note),
                    _                           => TryPayTax(actor, spend, out note),
                };
                kindCounts[(int)kind]++;
                if (!spent && kind != SpendKind.PayTax)
                {
                    spent = TryPayTax(actor, spend, out note);
                    fallbackCount++;
                }
                if (spent && log)
                {
                    if (Core.LogGate.Verbose) Debug.Log($"[ClassicalEconomics] 消费 {GameHelpers.SafeName(actor)} 花费={spend} {note}");
                }
            }
            _applyKindCounts = kindCounts;
            _applyFallback = fallbackCount;
            PerfCounters.EndSub("Spending.Apply", subApply);
            bool done = _applyIndex >= _applyActors.Count || processed > cap;
            if (done)
            {
                for (int i = 0; i < kindCounts.Length; i++)
                {
                    if (kindCounts[i] > 0) PerfCounters.AddCount(KindName((SpendKind)i), kindCounts[i]);
                }
                if (fallbackCount > 0) PerfCounters.AddCount("Spend.PayTaxFallback", fallbackCount);
                if (_applySlices > 1) PerfCounters.AddCount("Spend.ApplySlices", _applySlices);
                _applyActive = false;
                _applyActors = null;
                _applySlices = 0;
            }
        }

        /// <summary>【性能】消费乘数按王国缓存（同一年内 LawEngine 乘数不变，避免每角色一次 GetMods）。</summary>
        private static readonly Dictionary<long, float> _consumeMultCache = new Dictionary<long, float>(8);

        private static float ConsumeMult(Kingdom k)
        {
            if (k == null || k.data == null) return 1f;
            long kid = k.data.id;
            float cached;
            if (_consumeMultCache.TryGetValue(kid, out cached)) return cached;
            // 【W3-A 2026-11-12】法典消费乘数（原 LawEngine.GetMods(kid).Consumer）随法典系统删除 ⇒ 恒 1f。
            float v = 1f;
            _consumeMultCache[kid] = v;
            return v;
        }

        /// <summary>清除年度消费过程中持有的世界对象引用和查询结果。</summary>
        public static void ClearWorldReferences()
        {
            _consumeMultCache.Clear();
            _cityPool.Clear();
            _poorestCityActorCache.Clear();
            _kingdomWarCache.Clear();
        }

        public static void Reset()
        {
            ClearWorldReferences();
            _lastBuildCycle.Clear();
            _expiredCityIds.Clear();
        }

        /// <summary>
        /// 按情境权重选择消费方式：
        /// 战争中王国→武器类权重×3；高基尼(>0.7)→慈善×2；繁荣期→建造投资×2；
        /// 萧条期→慈善×1.5、缴税减半；其他默认权重1。
        /// </summary>
        private static SpendKind PickSpendKindByContext(Actor actor)
        {
            // 默认权重
            float wWeapon = 1f, wBuild = 1f, wCraft = 1f, wWholesale = 1f;
            float wEra = 1f, wCharity = 1f, wTax = 1f;

            // 王国情境
            Kingdom kingdom = null;
            float kingdomGini = 0f;
            bool atWar = false;
            try
            {
                kingdom = actor.kingdom;
                if (kingdom != null)
                {
                    // curKing 为游戏 internal 属性，编译期不可见，用反射安全读取
                    atWar = IsKingdomAtWar(kingdom);
                }
            }
            catch { }

            // 经济阶段情境
            var phase = EconomyCycleModulator.CurrentPhase;

            // 战时：武器类权重 ×3
            if (atWar)
            {
                wWeapon *= 3f; wCraft *= 2f; wWholesale *= 2f;
            }

            // 高基尼：慈善施舍 ×2
            if (EconomyEngine.KingdomStats.TryGetValue(SafeKingdomId(kingdom), out var ks))
                kingdomGini = ks.GiniCoefficient;
            if (kingdomGini > 0.7f) wCharity *= 2f;

            // 繁荣期：建造投资 ×2
            if (phase == EconomyPhase.Boom) wBuild *= 2f;

            // 萧条期：慈善 ×1.5，缴税减半（穷人已穷，少收税）
            if (phase == EconomyPhase.Depression) { wCharity *= 1.5f; wTax *= 0.5f; }

            // 按权重随机选择
            float total = wWeapon + wBuild + wCraft + wWholesale + wEra + wCharity + wTax;
            float r = (float)_rng.NextDouble() * total;
            if ((r -= wWeapon) < 0) return SpendKind.BuyWeapon;
            if ((r -= wBuild) < 0) return SpendKind.BuildInvestment;
            if ((r -= wCraft) < 0) return SpendKind.CraftArsenal;
            if ((r -= wWholesale) < 0) return SpendKind.WholesaleWeapons;
            if ((r -= wEra) < 0) return SpendKind.EraEvent;
            if ((r -= wCharity) < 0) return SpendKind.Charity;
            return SpendKind.PayTax;
        }

        private static long SafeKingdomId(Kingdom k)
        {
            if (k == null || k.data == null) return 0L;
            try { return k.data.id; } catch { return 0L; }
        }

        // ===== 王国战争状态检测（curKing/hasNegativeStatus 为游戏 internal，反射访问）=====

        private static System.Reflection.PropertyInfo _curKingProp;
        private static System.Reflection.PropertyInfo _personProp;
        private static System.Reflection.MethodInfo _hasNegativeStatusMethod;
        private static readonly object[] _hasNegativeStatusArgs = { "war" };

        /// <summary>反射检测王国是否处于战争状态（国王有"war"负面状态）；失败返回 false。</summary>
        private static bool IsKingdomAtWar(Kingdom kingdom)
        {
            long kingdomId = SafeKingdomId(kingdom);
            if (_kingdomWarCache.TryGetValue(kingdomId, out bool cached)) return cached;

            bool atWar = false;
            try
            {
                if (_curKingProp == null)
                {
                    _curKingProp = typeof(Kingdom).GetProperty("curKing",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
                if (_curKingProp == null) return false;
                var curKing = _curKingProp.GetValue(kingdom);
                if (curKing == null) return false;

                if (_personProp == null)
                {
                    _personProp = curKing.GetType().GetProperty("person",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
                if (_personProp == null) return false;
                var person = _personProp.GetValue(curKing);
                if (person == null) return false;

                if (_hasNegativeStatusMethod == null)
                {
                    _hasNegativeStatusMethod = person.GetType().GetMethod("hasNegativeStatus",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
                if (_hasNegativeStatusMethod == null) return false;
                atWar = (bool)_hasNegativeStatusMethod.Invoke(person, _hasNegativeStatusArgs);
            }
            catch (System.Exception) { }
            finally
            {
                _kingdomWarCache[kingdomId] = atWar;
            }
            return atWar;
        }

        /// <summary>购买武器：金币先转给城市领袖（军械收入），再按强度分层购入一件真装备
        /// （强 200 / 中 80 / 弱 30，预算越多越可能买到高档）。</summary>
        private static bool TryBuyWeapon(Actor actor, int spend, out string note)
        {
            note = "购买武器";
            if (!TransferToCity(actor, spend)) return false;
            int got = CraftTiered(actor, spend, 1);
            note = got > 0 ? "购买武器（真装备上身）" : "购买武器（军械入城）";
            return true;
        }

        /// <summary>缴纳市税：金币转给城市领袖。</summary>
        private static bool TryPayTax(Actor actor, int spend, out string note)
        {
            note = "缴纳市税";
            if (!TransferToCity(actor, spend)) return false;
            note = "缴纳市税（市政基金）";
            return true;
        }

        /// <summary>慈善施舍：金币转给同城最穷的智慧生物。</summary>
        private static bool TryCharity(Actor actor, int spend, out string note)
        {
            note = "慈善施舍";
            var target = FindPoorestCityActor(actor);
            long aId = SafeId(actor);
            long tId = SafeId(target);
            if (target == null || tId == 0L || tId == aId) return false;
            if (!DeductAndGive(actor, target, spend)) return false;
            try { if (actor.city != null) _poorestCityActorCache.Remove(actor.city); }
            catch (System.Exception) { }
            note = "慈善施舍（接济穷人）";
            return true;
        }

        /// <summary>建造投资：先扣款（50% 转城主材料人工 + 50% 材料损耗），再放置瞭望塔建筑。
        /// 先付款后动工，杜绝"免费造楼"；建楼失败不退款（投资失败，资金已投）。</summary>
        private static bool TryBuildInvestment(Actor actor, int spend, out string note)
        {
            note = "建造投资";
            if (actor.city == null || actor.current_tile == null) return false;
            // 【2026-12-02】放置前先确认脚下是陆地：否则会在海上盖出「废弃箭塔」。
            //   放在扣款之前判断：位置不合法就整笔不做，避免「钱花了、楼没盖」。
            var placeTile = actor.current_tile;
            if (placeTile.Type == null || placeTile.Type.ocean || placeTile.Type.liquid || placeTile.Type.lava) return false;
            spend = Mathf.Clamp(spend, 40, 200);
            try
            {
                if (_towerAsset == null) _towerAsset = AssetManager.buildings.get("watch_tower_human");
                if (_towerAsset == null) return false;
                long cityId;
                if (!CanUseCityAction(actor, _lastBuildCycle, BuildCooldownCycles, out cityId)) return false;
                int toCity = spend / 2;
                if (!TransferToCity(actor, toCity)) return false;
                actor.addMoney(-(spend - toCity));
                CommitCityAction(_lastBuildCycle, cityId);
                // addBuilding 为 internal 方法，用反射调用
                Building b = AddBuildingViaReflection(_towerAsset, placeTile);
                if (b == null)
                {
                    note = "建造投资（工程失败，资金已投）";
                    return true; // 资金已扣，消费成立（不回退造成双重扣款）
                }
                if (actor.kingdom != null) b.setKingdom(actor.kingdom);
                EventStreamService.Record(EventStreamService.TypeBuildInv, GameHelpers.SafeKingdomName(actor.kingdom), spend);
                note = "建造投资（矗立瞭望塔）";
                return true;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>打造军械：先扣款（30% 转城主军械费 + 70% 锻造消耗），再批量锻造 3-5 件武器。
        /// 先付款后交货，杜绝"免费武器"；锻造失败不退款（钱已成交）。</summary>
        private static bool TryCraftArsenal(Actor actor, int spend, out string note)
        {
            note = "打造军械";
            if (actor.city == null) return false;
            spend = Mathf.Clamp(spend, 60, 300);
            try
            {
                if (!TransferToCity(actor, Mathf.RoundToInt(spend * 0.3f))) return false;
                actor.addMoney(-Mathf.RoundToInt(spend * 0.7f));
            }
            catch (System.Exception) { return false; }
            int success = CraftTiered(actor, Mathf.RoundToInt(spend * 0.7f), 5);
            EventStreamService.Record(EventStreamService.TypeCraftArsenal, GameHelpers.SafeKingdomName(actor.kingdom), success);
            note = "打造军械（" + success + "件装备入城）";
            return true;
        }

        /// <summary>武器批发：先扣款（20% 转城主 + 80% 锻造消耗），再批量锻造 6-10 件武器。
        /// 先付款后交货，杜绝"免费武器"；锻造失败不退款（钱已成交）。</summary>
        private static bool TryWholesaleWeapons(Actor actor, int spend, out string note)
        {
            note = "武器批发";
            if (actor.city == null) return false;
            spend = Mathf.Clamp(spend, 120, 500);
            try
            {
                if (!TransferToCity(actor, Mathf.RoundToInt(spend * 0.2f))) return false;
                actor.addMoney(-Mathf.RoundToInt(spend * 0.8f));
            }
            catch (System.Exception) { return false; }
            int success = CraftTiered(actor, Mathf.RoundToInt(spend * 0.8f), 10);
            EventStreamService.Record(EventStreamService.TypeWholesale, GameHelpers.SafeKingdomName(actor.kingdom), success);
            note = "武器批发（" + success + "件装备入城）";
            return true;
        }

        /// <summary>时代事件赞助：按当前周期阶段选择盛世/复兴/强盛期，花钱为王国开启时代特质（国民加成）。</summary>
        private static bool TryEraEvent(Actor actor, int spend, out string note)
        {
            note = "时代赞助";
            Kingdom kingdom = actor.kingdom;
            if (kingdom == null) return false;
            // 按阶段选择可赞助的时代（萧条/衰退或条件不足返回 null → 回退缴税）
            string kingdomTrait = EraEngine.PickSpendEra(kingdom);
            if (kingdomTrait == null) return false;
            if (kingdom.hasTrait(kingdomTrait)) return false;
            spend = Mathf.Clamp(spend, 50, 250);
            try
            {
                actor.addMoney(-spend);
                try { EraEngine.Start(kingdom, kingdomTrait, EconomyModMain.GetCurrentGameYear()); }
                catch (System.Exception)
                {
                    // 资金已扣但时代未开启：消费成立（投资失败不退款，避免回退缴税双重扣款）
                    note = "时代赞助（资金已投，活动未举办）";
                    return true;
                }
                note = "时代赞助（" + EraEngine.EventName(kingdomTrait) + "，国民加成生效）";
                return true;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>生物扣款、接收者收款（真实转移）。</summary>
        private static bool DeductAndGive(Actor payer, Actor receiver, int amount)
        {
            try
            {
                payer.addMoney(-amount);
                receiver.addMoney(amount);
                return true;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>生物扣款，城市领袖收款；无城市则失败。</summary>
        private static bool TransferToCity(Actor actor, int amount)
        {
            Actor leader = null;
            try
            {
                var city = actor.city;
                leader = city != null ? city.leader : null;
            }
            catch (System.Exception) { return false; }
            if (leader == null || leader.id == actor.id) return false;
            return DeductAndGive(actor, leader, amount);
        }

        /// <summary>寻找同城金币最少的智慧生物（使用复用缓冲）。</summary>
        private static Actor FindPoorestCityActor(Actor actor)
        {
            City city;
            try { city = actor.city; }
            catch (System.Exception) { return null; }
            if (city == null) return null;

            if (_poorestCityActorCache.TryGetValue(city, out var cached))
            {
                if (cached == null || SafeId(cached) != SafeId(actor)) return cached;
            }

            var candidates = _cityPool;
            candidates.Clear();
            try
            {
                if (city.units == null) return null;
                candidates.AddRange(city.units);
            }
            catch (System.Exception) { return null; }

            Actor poorest = null;
            float minMoney = float.MaxValue;
            foreach (var c in candidates)
            {
                if (c == null) continue;
                if (!GameHelpers.IsCivilizedActor(c)) continue;
                try
                {
                    if (c.money < minMoney) { minMoney = c.money; poorest = c; }
                }
                catch (System.Exception) { }
            }

            if (!_poorestCityActorCache.ContainsKey(city))
                _poorestCityActorCache[city] = poorest;
            if (SafeId(poorest) != SafeId(actor)) return poorest;

            poorest = null;
            minMoney = float.MaxValue;
            foreach (var c in candidates)
            {
                if (c == null || SafeId(c) == SafeId(actor)) continue;
                if (!GameHelpers.IsCivilizedActor(c)) continue;
                try
                {
                    if (c.money < minMoney) { minMoney = c.money; poorest = c; }
                }
                catch (System.Exception) { }
            }
            return poorest;
        }


        // ===== 分层装备生成（v1.4.1）：凭空生成游戏内已有装备并给本国单位穿戴 =====

        /// <summary>各档价格：强度越高越贵（金钱需求）。</summary>
        private const int WeakTierPrice = 30;
        private const int MidTierPrice = 80;
        private const int StrongTierPrice = 200;

        private static List<EquipmentAsset> _weakPool;
        private static List<EquipmentAsset> _midPool;
        private static List<EquipmentAsset> _strongPool;

        /// <summary>按 equipment_value 分三档（弱 0-40% / 中 40-80% / 强 80-100% 分位），加载一次缓存。
        /// 数据源只用原版可锻造子类型池 equipment_by_subtypes（经原版 ItemCrafting 检验的干净资产）——
        /// v1.4.1 修复：全量 items.list 里混有带空投射物 ID 的模组/占位资产，装备后一开战即
        /// Projectile.start ArgumentNullException 刷屏崩溃。回退路径保留 items.list 但加 base_stats 过滤。</summary>
        private static void EnsureItemPools()
        {
            if (_weakPool != null) return;
            _weakPool = new List<EquipmentAsset>(64);
            _midPool = new List<EquipmentAsset>(48);
            _strongPool = new List<EquipmentAsset>(24);
            var all = new List<EquipmentAsset>(128);
            try
            {
                var bySub = AssetManager.items.equipment_by_subtypes;
                var seen = new HashSet<string>();
                foreach (var kv in bySub)
                {
                    if (kv.Value == null) continue;
                    foreach (var a in kv.Value)
                    {
                        if (a == null || string.IsNullOrEmpty(a.id) || !seen.Add(a.id)) continue;
                        all.Add(a);
                    }
                }
            }
            catch (System.Exception)
            {
                all.Clear();
            }
            if (all.Count == 0)
            {
                try
                {
                    foreach (var a in AssetManager.items.list)
                        if (a != null && !string.IsNullOrEmpty(a.id) && a.base_stats != null) all.Add(a);
                }
                catch (System.Exception) { }
            }
            // 【2026-12-04 · 近代战争兼容 P0】不要把别人的「需要配套资源」的装备放进随机池：
            //   近代战争的制式枪注册成 is_pool_weapon=true 且 value 很高，会被我们的分档随机抽中，
            //   但它的弹药计数在别处（emw.smallarms.rounds）——我们只发枪不发弹，
            //   结果是单位拿着栓动枪打刺刀（Dry→BayonetMelee），而且不报任何错。
            all.RemoveAll(a => a == null || a.equipment_value <= 0 || a.base_stats == null || IsForeignKit(a));
            all.Sort((x, y) => x.equipment_value.CompareTo(y.equipment_value));
            int n = all.Count;
            if (n == 0) return;
            for (int i = 0; i < n; i++)
            {
                float p = (float)i / n;
                if (p < 0.4f) _weakPool.Add(all[i]);
                else if (p < 0.8f) _midPool.Add(all[i]);
                else _strongPool.Add(all[i]);
            }
        }

        /// <summary>
        /// 【2026-12-04】外部模组自带配套资源/弹药的装备：一律不进我们的随机池。
        /// 目前只挡近代战争（id 前缀 em_ / equipment_subtype em_firearm）。新增外部模组时在这里加一条。
        /// </summary>
        private static bool IsForeignKit(ItemAsset a)
        {
            try
            {
                string id = a.id ?? string.Empty;
                string subtype = a.equipment_subtype ?? string.Empty;
                if (id.StartsWith("em_", System.StringComparison.Ordinal)) return true;
                if (string.Equals(subtype, "em_firearm", System.StringComparison.Ordinal)) return true;
            }
            catch (System.Exception) { }
            return false;
        }

        /// <summary>
        /// 以 budget 预算最多 maxRolls 次购置装备：每次按强度掷档（强 8% / 中 32% / 弱 60%，
        /// 预算不足的档位权重归零），扣对应档价后凭空生成该档随机装备并 equip 到
        /// 同城/同国的随机存活文明单位（旧装备回城市仓库）。返回成功件数。
        /// </summary>
        private static bool _emwYieldLogged;

        private static int CraftTiered(Actor actor, int budget, int maxRolls)
        {
            // 【2026-12-05 · 近代战争兼容】装备发行权让给它（侦察裁决：夺舍 0 / 让渡 5）。
            //   它的军备是三段物理管线（工厂产军品 → 军械库 → 真实 Item + 携行弹药），
            //   我们凭 equipment_value 凭空生成装备会绕过它的科研门槛与弹药配额 ——
            //   只发枪不发弹的结果就是单位拿栓动枪打刺刀。所以它在场时我们不再自行发装。
            if (Core.Compat.ModFlags.ModernWar)
            {
                if (!_emwYieldLogged)
                {
                    _emwYieldLogged = true;
                    Core.RuntimeLog.Log("[近代战争] 装备发行让位：本模组不再凭空生成装备（由它的军械库与弹药管线负责）");
                }
                return 0;
            }
            EnsureItemPools();
            if (actor == null || actor.kingdom == null || _weakPool.Count == 0) return 0;
            int rolls = 0;
            int success = 0;
            // 锻造失败率（v2.0.6）：低概率烧毁（材料已成交不退），保证军械投入有真实消耗
            const float craftFailRate = 0.12f;
            int failures = 0;
            while (budget >= WeakTierPrice && rolls < maxRolls)
            {
                rolls++;
                // 失败判定：锻炉走火/淬火不当 → 材料作废，无装备入账
                if (_rng.NextDouble() < craftFailRate)
                {
                    failures++;
                    budget = Mathf.Max(0, budget - WeakTierPrice);
                    continue;
                }
                int tier = RollTier(budget);
                int price = tier == 2 ? StrongTierPrice : tier == 1 ? MidTierPrice : WeakTierPrice;
                if (budget < price) break;
                budget -= price;
                var pool = tier == 2 ? _strongPool : tier == 1 ? _midPool : _weakPool;
                var asset = pool[_rng.Next(pool.Count)];
                if (asset == null) continue;
                if (GenerateAndEquip(actor, asset)) success++;
            }
            if (failures > 0)
                Core.LogGate.V($"[ClassicalEconomics] 打造军械：{failures} 件锻件烧毁（材料已耗，无装备入账）");
            return success;
        }

        /// <summary>掷档：强度越高概率越低；买不起的档位不参与。</summary>
        private static int RollTier(int budget)
        {
            float wStrong = budget >= StrongTierPrice ? 8f : 0f;
            float wMid = budget >= MidTierPrice ? 32f : 0f;
            float wWeak = 60f;
            float total = wStrong + wMid + wWeak;
            float r = (float)_rng.NextDouble() * total;
            if ((r -= wStrong) < 0f) return 2;
            if ((r -= wMid) < 0f) return 1;
            return 0;
        }

        /// <summary>凭空生成装备并给同城（优先）或同国随机存活文明单位穿戴；旧装备回城市仓库。</summary>
        private static bool GenerateAndEquip(Actor crafter, EquipmentAsset asset)
        {
            try
            {
                var target = FindEquipTarget(crafter);
                if (target == null) return false;
                var item = World.world.items.generateItem(asset, target.kingdom ?? crafter.kingdom,
                    "armory", 3, target, 0, false);
                if (item == null) return false;
                var slot = target.equipment.getSlot(asset.equipment_type);
                if (slot == null) return false;
                if (slot.isEmpty())
                {
                    SlotSetItem(slot, item, target);
                }
                else
                {
                    Item old = slot.getItem();
                    slot.takeAwayItem();
                    if (target.city != null) target.city.tryToPutItem(old);
                    SlotSetItem(slot, item, target);
                }
                return true;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>
        /// 穿戴目标：优先同城市民，城市为空则全王国随机存活文明单位。
        /// 【性能 A-2 · 2026-10-12】原实现每次调用都把整座城市（城市无单位时是整个王国）的
        /// 全部单位扫进池子再随机取一个 —— 后期王国 5.7 万单位时，每个富人每年一次 O(N)，
        /// 实测即为 Spending.Apply 13.5ms/年、峰值 203ms 的主因。
        /// 改为**有界随机探测**：从随机起点最多检查 EquipProbeLimit 个条目，命中即返回；
        /// 语义仍是「随机挑一个文明存活单位」，单次成本从 O(N) 降到 O(K)。
        /// </summary>
        private const int EquipProbeLimit = 48;

        /// <summary>【性能 P2-3】昂贵消费类的年度预算：买武器/造军械/批发武器都会走原版物品生成与装备穿戴
        /// （真实世界状态变更 + 分配）。开战时 PickSpendKindByContext 把这三类权重 ×3/×2/×2，
        /// 抽中比例成倍上升 ⇒ 多年来"一开战就卡"的主因。超出预算的actor降级为缴税（最便宜的路径），
        /// 经济总流水不变，只是当年少生成若干装备。</summary>
        private const int HeavySpendBudgetPerYear = 120;

        /// <summary>当年已用于昂贵类的次数（每年 RunOncePerYear 开头清零）。</summary>
        private static int _heavySpentThisYear;

        /// <summary>【性能 P2-1】七类消费计时名（下标 = SpendKind 枚举序，零分配）。</summary>
        private static readonly string[] _kindNames = { "Spend.BuyWeapon", "Spend.BuildInvestment", "Spend.CraftArsenal", "Spend.WholesaleWeapons", "Spend.EraEvent", "Spend.Charity", "Spend.PayTax" };

        private static string KindName(SpendKind kind) { int i = (int)kind; return (i >= 0 && i < _kindNames.Length) ? _kindNames[i] : "Spend.Other"; }

        private static Actor FindEquipTarget(Actor crafter)
        {
            try
            {
                Actor hit = ProbeEquipTarget(crafter.city != null ? crafter.city.units : null);
                if (hit == null && crafter.kingdom != null) hit = ProbeEquipTarget(crafter.kingdom.units);
                PerfCounters.AddFindEquipTarget(EquipProbeLimit);
                return hit;
            }
            catch (System.Exception) { return null; }
        }

        /// <summary>从随机起点有界探测一个"文明且存活"的单位；探测上限 EquipProbeLimit。</summary>
        private static Actor ProbeEquipTarget(System.Collections.Generic.List<Actor> units)
        {
            if (units == null) return null;
            int count = units.Count;
            if (count == 0) return null;
            int limit = count < EquipProbeLimit ? count : EquipProbeLimit;
            int start = _rng.Next(count);
            for (int k = 0; k < limit; k++)
            {
                int i = start + k;
                if (i >= count) i -= count;
                Actor a = units[i];
                if (a != null && a.isAlive() && GameHelpers.IsCivilizedActor(a)) return a;
            }
            return null;
        }


        // ActorEquipmentSlot.setItem 在编译期程序集中非 public（getItem/isEmpty/takeAwayItem 均公开），
        // 反射缓存调用；签名 setItem(Item, Actor)。
        private static System.Reflection.MethodInfo _slotSetItemMethod;

        private static bool SlotSetItem(ActorEquipmentSlot slot, Item item, Actor owner)
        {
            try
            {
                if (slot == null) return false;
                if (_slotSetItemMethod == null)
                {
                    _slotSetItemMethod = slot.GetType().GetMethod("setItem",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
                if (_slotSetItemMethod == null) return false;
                _slotSetItemMethod.Invoke(slot, new object[] { item, owner });
                return true;
            }
            catch (System.Exception) { return false; }
        }

        private static bool CanUseCityAction(Actor actor, Dictionary<long, int> cooldowns,
            int cooldownCycles, out long cityId)
        {
            cityId = 0L;
            if (actor == null || actor.city == null) return false;
            WorldTile tile;
            try { tile = actor.city.getTile(false); }
            catch (System.Exception) { return false; }
            if (tile == null) return false;

            cityId = ((long)tile.x << 32) | (uint)tile.y;
            int cycle = EconomyEngine.CycleIndex;
            int last;
            return !cooldowns.TryGetValue(cityId, out last) || cycle - last >= cooldownCycles;
        }

        private static void CommitCityAction(Dictionary<long, int> cooldowns, long cityId)
        {
            cooldowns[cityId] = EconomyEngine.CycleIndex;
        }

        private static void PruneExpiredCityActions(int cycle)
        {
            PruneCooldowns(_lastBuildCycle, cycle, BuildCooldownCycles);
        }

        private static void PruneCooldowns(Dictionary<long, int> cooldowns, int cycle, int cooldownCycles)
        {
            _expiredCityIds.Clear();
            foreach (var entry in cooldowns)
                if (cycle - entry.Value >= cooldownCycles) _expiredCityIds.Add(entry.Key);
            for (int i = 0; i < _expiredCityIds.Count; i++) cooldowns.Remove(_expiredCityIds[i]);
        }


        /// <summary>放置建筑：统一走 GameHelpers.PlaceNativeBuilding（真实 5 参签名，结果校验）。</summary>
        private static Building AddBuildingViaReflection(BuildingAsset asset, WorldTile tile)
        {
            return GameHelpers.PlaceNativeBuilding(asset, tile, null);
        }


        private static long SafeId(Actor a)
        {
            if (a == null) return 0L;
            try { return a.id; }
            catch (System.Exception) { return 0L; }
        }
    }
}
