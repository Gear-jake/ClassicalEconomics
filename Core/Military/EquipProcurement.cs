using System;
using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Core.Compat;
using EconomyMod.Core.Treasury;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-12-07 · 王国面板「军事」页】花钱列装。
    ///
    /// 一句话：玩家点一下，**国库出钱**，把本国军人各配一件**原版可锻造武器**（不新建任何 ItemAsset）。
    ///
    /// 口径（用户定，不要自行改）：
    ///   · 单价 = 2 + equipment_value / 2（原版装备价值折算，与 SpendingEngine 的档位价同一量级）；
    ///   · 每个单位每次只发一件，同一游戏年内同一单位不可重复购买；
    ///   · **钱只走账本 API**：扣款 = <see cref="KingdomTreasury.Withdraw"/>（不足返回 0、不部分扣款），
    ///     扣成之后用 <see cref="LedgerTransfer.RecordSink"/> 记一笔「钱真实流出流通」（原版 spendMoney 语义）。
    ///     失败必须一分不扣：先预检余额，真扣了却没发出去的按件数**原额退回**（<see cref="KingdomTreasury.Deposit"/>）；
    ///   · 近代战争 / 帝盒在场 ⇒ 整个按钮禁用（它们的军械/秩禄体系负责发装，我们让位）。
    ///
    /// 落盘：本年已列装的单位 id 记在王国扩展数据 <see cref="SaveSchema.MilitaryEquipYear"/>
    /// （格式 "年;id,id,..."）。为什么要落盘而不是只放内存：只放内存时，玩家"存档 → 读档"
    /// 就能把同一批人再收一遍钱（白嫖），而且截图里看不出任何异常。
    /// </summary>
    internal static class EquipProcurement
    {
        /// <summary>操作结果（两个静态类各自一套，面板据此挑文案）。</summary>
        internal enum Result
        {
            Ok = 0,
            Yielded,      // 近代战争 / 帝盒在场，让位
            NoTreasury,   // 金库未启用（经济重构或金库开关关闭）⇒ LedgerTransfer 恒返回 0
            NoUnits,      // 没有需要列装的军人（没有军队 / 全部已达标 / 本年已列装过）
            NoAsset,      // 原版武器池为空（资产表异常）
            Poor,         // 国库不够（**一分未扣**）
            Failed,       // 其他失败（未扣款，或已扣的全额退回）
        }

        /// <summary>基础工费：单价 = <see cref="BaseCost"/> + equipment_value / 2。</summary>
        private const int BaseCost = 2;

        /// <summary>本年名单上限（超出按"已列装"处理，避免存档字符串无限增长）。</summary>
        private const int CacheLimit = 20000;

        private static readonly List<EquipmentAsset> _pool = new List<EquipmentAsset>(64);
        private static readonly HashSet<string> _poolSeen = new HashSet<string>();
        private static readonly List<Actor> _targets = new List<Actor>(256);
        private static readonly HashSet<long> _equippedThisYear = new HashSet<long>();

        private static int _cacheYear = -1;
        private static long _cacheKingdomId = -1L;
        private static MethodInfo _slotSetItem;
        private static bool _yieldLogged;

        // ===== 门控 =====

        /// <summary>是否让位给外部军械体系（近代战争 / 帝盒）。</summary>
        internal static bool Yielded()
        {
            try { return ModFlags.ModernWar || ModFlags.Empirecraft; }
            catch (Exception) { return false; }
        }

        /// <summary>为什么点不了（给面板显示用）；可点返回空串。</summary>
        internal static string BlockReason()
        {
            try
            {
                if (Yielded()) return "yield";
                if (!LedgerTransfer.Ready) return "notreasury";
                return string.Empty;
            }
            catch (Exception) { return "failed"; }
        }

        // ===== 预估（只读：按钮上先把"几个人 / 单价 / 总价"给玩家看）=====

        /// <summary>
        /// 预估一次列装：应发人数、每件单价、总价、武器名。
        /// 只读——不扣钱、不发装、不写任何游戏状态（面板每次刷新都会调）。
        /// </summary>
        internal static void Estimate(Kingdom k, out int count, out int unitCost, out long total, out string weaponName)
        {
            count = 0;
            unitCost = 0;
            total = 0L;
            weaponName = string.Empty;
            try
            {
                if (k == null || k.data == null) return;
                int year = YearNow();
                var asset = PickAsset(k, year);
                if (asset == null) return;
                unitCost = UnitCost(asset);
                weaponName = AssetName(asset);
                CollectTargets(k, year, asset);
                count = _targets.Count;
                total = (long)count * unitCost;
                _targets.Clear();   // 不长期持有 Actor 引用（世界卸载后它们会变成野引用）
            }
            catch (Exception) { }
        }

        // ===== 主入口 =====

        /// <summary>
        /// 执行一次列装。任何一步失败都只打日志、返回结果码，绝不抛给 UI。
        /// 返回 <see cref="Result.Ok"/> 时 <paramref name="equipped"/> 与 <paramref name="spent"/> 是**实发/实付**。
        /// </summary>
        internal static Result Procure(Kingdom k, out int equipped, out long spent, out int unitCost, out string weaponName)
        {
            equipped = 0;
            spent = 0L;
            unitCost = 0;
            weaponName = string.Empty;
            if (k == null || k.data == null) return Result.Failed;
            try
            {
                if (Yielded())
                {
                    YieldLog();
                    return Result.Yielded;
                }
                if (!LedgerTransfer.Ready) return Result.NoTreasury;

                int year = YearNow();
                var asset = PickAsset(k, year, true);
                if (asset == null) return Result.NoAsset;
                unitCost = UnitCost(asset);
                weaponName = AssetName(asset);

                CollectTargets(k, year, asset);
                if (_targets.Count == 0) return Result.NoUnits;

                long need = (long)_targets.Count * unitCost;
                long balance = KingdomTreasury.Get(k);
                if (balance < need) { _targets.Clear(); return Result.Poor; }

                long paid = KingdomTreasury.Withdraw(k, need, FlowKind.Consumption, "military_equip");
                if (paid < need)
                {
                    // 只扣到一部分（预检已挡，正常到不了这里）⇒ 立刻原额退回，保证「失败不部分扣款」
                    Refund(k, paid);
                    _targets.Clear();
                    return Result.Failed;
                }
                // 审计的销毁侧在最后按**净支出**补记（见下），这里不记，避免把退回的那部分也记成流出

                int planned = _targets.Count;
                int done = 0;
                for (int i = 0; i < planned; i++)
                {
                    if (TryEquip(k, _targets[i], asset)) done++;
                }
                _targets.Clear();

                long refund = (long)(planned - done) * unitCost;
                if (refund > 0L) Refund(k, refund);
                spent = need - refund;
                equipped = done;
                // 钱真的退出流通的只有净支出这一笔：补记审计的销毁侧（只记审计，不再动钱包）
                if (spent > 0L) LedgerTransfer.RecordSink(k, spent, "military_equip");

                if (done > 0)
                {
                    PersistYearCache(k, year);
                    try { RuntimeLog.Log("[军事] 列装完成 王国=" + GameHelpers.SafeKingdomName(k) + " 实发=" + done + "/" + planned + " 单价=" + unitCost + " 实付=" + spent + " 武器=" + weaponName); }
                    catch (Exception) { }
                }
                return done > 0 ? Result.Ok : Result.Failed;
            }
            catch (Exception e)
            {
                try { RuntimeLog.Log("[军事] 列装异常：" + e.Message); } catch (Exception) { }
                return Result.Failed;
            }
        }

        // ===== 内部：收款/退款 =====

        /// <summary>原额退回国库（Deposit 冲正）。只用于「钱扣了但没发出去」，类别沿用扣款那一类，让年账净额自洽。</summary>
        private static void Refund(Kingdom k, long amount)
        {
            if (amount <= 0L) return;
            try { KingdomTreasury.Deposit(k, amount, FlowKind.Consumption, "military_equip_refund"); }
            catch (Exception) { }
        }

        // ===== 内部：目标名单 =====

        /// <summary>
        /// 收目标：本国存活军人 − 本年已列装 − 已有同等或更好武器。
        /// 「不降级」是有意的：给已经拿着更好武器的人换一把差的不叫配发，叫浪费国库。
        /// </summary>
        private static void CollectTargets(Kingdom k, int year, EquipmentAsset asset)
        {
            _targets.Clear();
            LoadYearCache(k, year);
            try
            {
                var units = k.units;
                if (units == null) return;
                int floor = asset != null ? asset.equipment_value : 0;
                for (int i = 0; i < units.Count; i++)
                {
                    var a = units[i];
                    if (a == null) continue;
                    try
                    {
                        if (!a.isAlive()) continue;
                        if (!a.isWarrior()) continue;
                        long id = a.id;
                        if (id != 0L && _equippedThisYear.Contains(id)) continue;
                        if (CurrentWeaponValue(a) >= floor) continue;
                        _targets.Add(a);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        /// <summary>单位当前武器的 equipment_value（无武器 = 0）。</summary>
        private static int CurrentWeaponValue(Actor a)
        {
            try
            {
                if (a == null || !a.hasWeapon()) return 0;
                var cur = a.getWeaponAsset();
                return cur != null ? cur.equipment_value : 0;
            }
            catch (Exception) { return 0; }
        }

        // ===== 内部：发装 =====

        /// <summary>生成一件原版物品并塞进该单位的武器槽（旧武器回城市仓库，与原版换装一致）。</summary>
        private static bool TryEquip(Kingdom k, Actor a, EquipmentAsset asset)
        {
            if (a == null || asset == null) return false;
            try
            {
                var owner = a.kingdom != null ? a.kingdom : k;
                var item = World.world.items.generateItem(asset, owner, "armory", 3, a, 0, false);
                if (item == null) return false;
                var slot = a.equipment.getSlot(asset.equipment_type);
                if (slot == null) return false;
                if (!slot.isEmpty())
                {
                    Item old = slot.getItem();
                    slot.takeAwayItem();
                    try { if (a.city != null && old != null) a.city.tryToPutItem(old); } catch (Exception) { }
                }
                if (!SlotSetItem(slot, item, a)) return false;
                long id = a.id;
                if (id != 0L && _equippedThisYear.Count < CacheLimit) _equippedThisYear.Add(id);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>ActorEquipmentSlot.setItem 在编译期程序集里非 public（getItem/isEmpty/takeAwayItem 公开）⇒ 反射缓存。</summary>
        private static bool SlotSetItem(ActorEquipmentSlot slot, Item item, Actor owner)
        {
            try
            {
                if (slot == null || item == null) return false;
                if (_slotSetItem == null)
                {
                    _slotSetItem = slot.GetType().GetMethod("setItem",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                if (_slotSetItem == null) return false;
                _slotSetItem.Invoke(slot, new object[] { item, owner });
                return true;
            }
            catch (Exception) { return false; }
        }

        // ===== 内部：原版可锻造武器池（照 SpendingEngine 的做法，只取武器子类型池）=====

        private static void EnsurePool()
        {
            if (_pool.Count > 0) return;
            try
            {
                var bySub = AssetManager.items.equipment_by_subtypes;
                foreach (var kv in bySub)
                {
                    var list = kv.Value;
                    if (list == null) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var a = list[i];
                        if (a == null || string.IsNullOrEmpty(a.id)) continue;
                        if (!_poolSeen.Add(a.id)) continue;
                        if (a.equipment_type != EquipmentType.Weapon) continue;
                        if (a.equipment_value <= 0 || a.base_stats == null) continue;
                        if (IsForeignKit(a)) continue;   // 外部模组自带配套弹药/资源的装备不进池
                        _pool.Add(a);
                    }
                }
            }
            catch (Exception) { _pool.Clear(); _poolSeen.Clear(); }   // 资产表读失败：连去重集一起清，否则下次重试会把整池都当重复跳过
            if (_pool.Count > 1) _pool.Sort((x, y) => x.equipment_value.CompareTo(y.equipment_value));
        }

        /// <summary>外部模组自带配套资源/弹药的装备：一律不进池（同 SpendingEngine.IsForeignKit）。</summary>
        private static bool IsForeignKit(ItemAsset a)
        {
            try
            {
                string id = a.id ?? string.Empty;
                string subtype = a.equipment_subtype ?? string.Empty;
                if (id.StartsWith("em_", StringComparison.Ordinal)) return true;
                if (string.Equals(subtype, "em_firearm", StringComparison.Ordinal)) return true;
            }
            catch (Exception) { }
            return false;
        }

        // ===== 材质阶梯与选档（原版 ItemLibrary 的 initWeapons/initAmulets/… 已核实）=====

        /// <summary>材质阶梯（由低到高），与 <see cref="MaterialValue"/> 同下标。</summary>
        private static readonly string[] MaterialLadder = { "bone", "copper", "bronze", "silver", "iron", "steel", "mythril", "adamantine" };

        /// <summary>阶梯对应的原版装备价值（bone 5 · copper 10 · bronze 15 · silver 20 · iron 30 · steel 40 · mythril 50 · adamantine 70）。</summary>
        private static readonly int[] MaterialValue = { 5, 10, 15, 20, 30, 40, 50, 70 };

        private const int TierBone = 0;
        private const int TierCopper = 1;
        private const int TierBronze = 2;
        private const int TierSilver = 3;
        private const int TierIron = 4;
        private const int TierSteel = 5;
        private const int TierMythril = 6;
        private const int TierAdamantine = 7;

        // 年份闸（玩家可调的节奏旋钮，不是原版数据）：前 100 年最高 bronze；100 年起 iron（silver 随之放开）；
        // 250 年起 steel；400 年起 mythril/adamantine。改这三个数就能整体快进/放慢列装档次。
        private const int YearIron = 100;
        private const int YearSteel = 250;
        private const int YearExotic = 400;

        /// <summary>稀有档补充门槛：原版 mythril/adamantine 的 minimum_city_storage_resource_1 留空(=0)，这里补默认库存线。</summary>
        private const int ExoticMinResource = 15;

        /// <summary>
        /// 选品：按「该国当前能造的最高材质档」挑一件，不再伪随机。
        ///
        /// 口径（原版 <c>ItemLibrary</c> 已核实）：
        ///   · 材质与 equipment_value 严格单调：bone 5 · copper 10 · bronze 15 · silver 20 · iron 30 · steel 40 ·
        ///     mythril 50 · adamantine 70（护甲另有 leather 5，与 bone 同档）；
        ///   · 每条装备自带 <c>minimum_city_storage_resource_1</c>（bronze/iron/steel 需城市 common_metals），
        ///     这就是原版「能不能造」的库存门槛；资源 id 取 <c>cost_resource_id_1</c>（与 setCost 同源）；
        ///   · 年份闸只是玩家节奏，与库存门槛取交集后，在「可造 ∩ 已放开」里取最高档，同档取 equipment_value 最高。
        /// </summary>
        /// <param name="writeLog">true 时打一行「选档」日志（只给真实列装走，面板预估不刷日志）。</param>
        private static EquipmentAsset PickAsset(Kingdom k, int year, bool writeLog = false)
        {
            EnsurePool();
            if (_pool.Count == 0) return null;

            int cap = YearCapIndex(year);
            EquipmentAsset best = null;
            int bestTier = -1;
            int bestValue = int.MinValue;
            var craftable = new List<string>(MaterialLadder.Length);
            var stockCache = new Dictionary<string, int>(8);
            bool gateUnknown = false;

            for (int tier = 0; tier < MaterialLadder.Length; tier++)
            {
                bool tierCraftable = false;
                for (int i = 0; i < _pool.Count; i++)
                {
                    var a = _pool[i];
                    if (a == null) continue;
                    if (TierOf(a) != tier) continue;
                    if (!Craftable(k, a, tier, stockCache, ref gateUnknown)) continue;
                    tierCraftable = true;                      // 可造档：只要该档有一件库存够，就记进日志
                    if (tier > cap) continue;                  // 年份闸：该档还没放开
                    if (tier > bestTier || (tier == bestTier && a.equipment_value > bestValue))
                    {
                        best = a;
                        bestTier = tier;
                        bestValue = a.equipment_value;
                    }
                }
                if (tierCraftable) craftable.Add(MaterialLadder[tier]);
            }

            if (writeLog) LogPick(best, year, cap, craftable, gateUnknown);
            return best;
        }

        /// <summary>材质 → 阶梯下标；未知材质（wood/stone/模组材质…）按 equipment_value 落到「不超过它的最高档」兜底。</summary>
        private static int TierOf(ItemAsset a)
        {
            try
            {
                string m = MaterialKey(a);
                for (int i = 0; i < MaterialLadder.Length; i++)
                {
                    if (string.Equals(MaterialLadder[i], m, StringComparison.Ordinal)) return i;
                }
                int v = a != null ? a.equipment_value : 0;
                for (int i = MaterialLadder.Length - 1; i >= 0; i--)
                {
                    if (v >= MaterialValue[i]) return i;
                }
            }
            catch (Exception) { }
            return TierBone;
        }

        /// <summary>材质的规范化键（小写、去空白）；读不到返回空串。</summary>
        private static string MaterialKey(ItemAsset a)
        {
            try
            {
                string m = a != null ? a.material : null;
                return string.IsNullOrEmpty(m) ? string.Empty : m.Trim().ToLowerInvariant();
            }
            catch (Exception) { return string.Empty; }
        }

        /// <summary>
        /// 库存门槛判定：该档材质若带 minimum_city_storage_resource_1，就要求「本国所有城市里该资源库存的最大值」≥ 门槛。
        /// 读不到资源 id / 读不到城市库存 ⇒ 当作不设门槛（日志里注明），绝不因此把高档件锁死。
        /// </summary>
        private static bool Craftable(Kingdom k, ItemAsset a, int tier, Dictionary<string, int> stockCache, ref bool gateUnknown)
        {
            int need = 0;
            try { need = a != null ? a.minimum_city_storage_resource_1 : 0; } catch (Exception) { need = 0; }
            if (need <= 0 && (tier == TierMythril || tier == TierAdamantine)) need = ExoticMinResource;
            if (need <= 0) return true;

            string res = ResourceFor(a);
            if (string.IsNullOrEmpty(res)) { gateUnknown = true; return true; }

            int stock = MaxCityResource(k, res, stockCache);
            if (stock < 0) { gateUnknown = true; return true; }
            return stock >= need;
        }

        /// <summary>装备的对应资源 id：优先原版 <c>cost_resource_id_1</c>（与 setCost 同源），退化为材质 → 资源映射。</summary>
        private static string ResourceFor(ItemAsset a)
        {
            try
            {
                string id = a != null ? a.cost_resource_id_1 : null;
                if (!string.IsNullOrEmpty(id) && !string.Equals(id, "none", StringComparison.Ordinal)) return id;
            }
            catch (Exception) { }
            switch (MaterialKey(a))
            {
                case "bone": return "bones";
                case "leather": return "leather";
                case "wood": return "wood";
                case "stone": return "stone";
                case "copper": return "common_metals";
                case "bronze": return "common_metals";
                case "iron": return "common_metals";
                case "steel": return "common_metals";
                case "silver": return "silver";
                case "mythril": return "mythril";
                case "adamantine": return "adamantine";
                default: return null;
            }
        }

        /// <summary>
        /// 本国所有城市里某资源库存的最大值（原版 <c>City.getResourcesAmount(id)</c>，与 CityTreasury/NationalMarket 同一读法）。
        /// 返回 -1 = 读不到（没有城市 / 读取抛异常）⇒ 调用方按「不设门槛」处理。
        /// </summary>
        private static int MaxCityResource(Kingdom k, string resId, Dictionary<string, int> stockCache)
        {
            int cached;
            if (stockCache != null && stockCache.TryGetValue(resId, out cached)) return cached;
            int max = -1;
            try
            {
                var cities = k != null ? k.cities : null;
                if (cities != null && cities.Count > 0)
                {
                    max = 0;
                    for (int i = 0; i < cities.Count; i++)
                    {
                        var c = cities[i];
                        if (c == null) continue;
                        try
                        {
                            int v = c.getResourcesAmount(resId);
                            if (v > max) max = v;
                        }
                        catch (Exception) { }
                    }
                }
            }
            catch (Exception) { max = -1; }
            if (stockCache != null) stockCache[resId] = max;
            return max;
        }

        /// <summary>年份闸：返回当前年份允许的最高阶梯下标。</summary>
        private static int YearCapIndex(int year)
        {
            if (year >= YearExotic) return TierAdamantine;
            if (year >= YearSteel) return TierSteel;
            if (year >= YearIron) return TierIron;
            return TierBronze;   // 前 100 年（含纪元前 year<0）最高只到 bronze
        }

        /// <summary>年份闸的可读标签（写进日志，便于实机核对）。</summary>
        private static string YearCapLabel(int cap)
        {
            switch (cap)
            {
                case TierAdamantine: return "≤adamantine";
                case TierSteel: return "≤steel";
                case TierIron: return "≤iron";
                default: return "≤bronze";
            }
        }

        /// <summary>一行选档日志：<c>[列装] 选档：&lt;material&gt; value=N（可造档：…；年份闸：≤…）</c>。</summary>
        private static void LogPick(ItemAsset asset, int year, int cap, List<string> craftable, bool gateUnknown)
        {
            try
            {
                var sb = new System.Text.StringBuilder(160);
                sb.Append("[列装] 选档：");
                if (asset == null) sb.Append("无（没有可造且已放开的档）");
                else sb.Append(MaterialKey(asset)).Append(" value=").Append(asset.equipment_value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append("（可造档：");
                sb.Append(craftable == null || craftable.Count == 0 ? "无" : string.Join(",", craftable.ToArray()));
                sb.Append("；年份闸：").Append(YearCapLabel(cap));
                if (gateUnknown) sb.Append("；城市资源不可读，按不设门槛");
                sb.Append("） 年=").Append(year.ToString(System.Globalization.CultureInfo.InvariantCulture));
                RuntimeLog.Log(sb.ToString());
            }
            catch (Exception) { }
        }

        private static int UnitCost(ItemAsset asset)
        {
            int value = asset != null ? asset.equipment_value : 0;
            return BaseCost + value / 2;
        }

        private static string AssetName(ItemAsset asset)
        {
            if (asset == null) return string.Empty;
            try
            {
                string n = asset.getTranslatedName();
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch (Exception) { }
            try { return asset.id ?? string.Empty; } catch (Exception) { return string.Empty; }
        }

        // ===== 内部：本年名单（落盘）=====

        private static void LoadYearCache(Kingdom k, int year)
        {
            long kid = (k != null && k.data != null) ? k.data.id : 0L;
            if (_cacheYear == year && _cacheKingdomId == kid) return;
            _equippedThisYear.Clear();
            _cacheYear = year;
            _cacheKingdomId = kid;
            if (k == null || k.data == null) return;
            try
            {
                string raw = string.Empty;
                k.data.get(SaveSchema.MilitaryEquipYear, out raw);
                if (string.IsNullOrEmpty(raw)) return;
                int sep = raw.IndexOf(';');
                if (sep <= 0) return;
                int storedYear;
                if (!int.TryParse(raw.Substring(0, sep), out storedYear) || storedYear != year) return;
                string ids = raw.Substring(sep + 1);
                if (ids.Length == 0) return;
                string[] parts = ids.Split(',');
                for (int i = 0; i < parts.Length && _equippedThisYear.Count < CacheLimit; i++)
                {
                    long v;
                    if (long.TryParse(parts[i], out v) && v != 0L) _equippedThisYear.Add(v);
                }
            }
            catch (Exception) { _equippedThisYear.Clear(); }
        }

        private static void PersistYearCache(Kingdom k, int year)
        {
            if (k == null || k.data == null) return;
            try
            {
                var sb = new System.Text.StringBuilder(64 + _equippedThisYear.Count * 7);
                sb.Append(year.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';');
                bool first = true;
                foreach (long id in _equippedThisYear)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                k.data.set(SaveSchema.MilitaryEquipYear, sb.ToString());
            }
            catch (Exception) { }
        }

        // ===== 内部：杂项 =====

        private static int YearNow()
        {
            try { return Date.getCurrentYear(); } catch (Exception) { return -1; }
        }

        private static void YieldLog()
        {
            if (_yieldLogged) return;
            _yieldLogged = true;
            try { RuntimeLog.Log("[军事] 列装让位：近代战争/帝盒在场，装备发行由它们的军械体系负责"); }
            catch (Exception) { }
        }
    }
}
