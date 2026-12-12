using System;
using System.Collections.Generic;
using System.Reflection;
using EconomyMod.Core.Compat;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-12-07 · 王国面板「军事」页】花钱列装。
    ///
    /// 一句话：玩家点一下，**国库出钱**，把本国军人各配一件**原版可锻造武器**（不新建任何 ItemAsset）。
    ///
    /// 口径（用户定，不要自行改）：
    ///   · **只花金币、不耗材料**（2026-12-07 用户要求）：单价 = max(3, ceil(原版造价 × 1.5))，
    ///     原版造价 = cost_gold + cost_coins_resources + 材料数量 × 资源单价（见 <see cref="UnitCost"/> 与 <see cref="RawCost"/>）；
    ///     列装是「花钱买现成」，比自己在城里造贵，所以乘溢价；不再校验、也不消耗城市库存；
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
            Yielded,      // 帝盒在场，让位（近代战争已改为「带弹才发」，见 ConflictRules.NeedAmmo）
            NoTreasury,   // 金库未启用（经济重构或金库开关关闭）⇒ LedgerTransfer 恒返回 0
            NoUnits,      // 没有需要列装的军人（没有军队 / 全部已达标 / 本年已列装过）
            NoAsset,      // 原版武器池为空（资产表异常）
            NoAmmo,       // 近代战争弹药接口不可用 ⇒ 跳过发枪（绝不发一把没子弹的枪）
            Poor,         // 国库不够（**一分未扣**）
            Failed,       // 其他失败（未扣款，或已扣的全额退回）
        }

        // ===== 列装定价（2026-12-07 用户要求：只花金币，且单价必须高于原版制造这件装备的总代价）=====

        /// <summary>列装溢价：列装是「花钱买现成」，省了材料与工期，所以比自己造贵 50%。
        ///
        /// 【2026-12-08 · 并回 NML 模组设置】本来是 private const 1.5f，现改为读
        /// <see cref="UnrestConfig.EquipPremium"/>（NML 高级设置 equip_premium，默认 1.5）。
        /// 报价只在「面板刷新 / 真的列装」时各算一次，不在每帧路径，所以每次读配置没有性能代价。</summary>
        private static float EquipPremium
        {
            get
            {
                try
                {
                    var c = UnrestConfig.Instance;
                    if (c == null) return 1.5f;
                    float v = c.EquipPremium;
                    return (float.IsNaN(v) || float.IsInfinity(v) || v < 1f) ? 1.5f : v;
                }
                catch (System.Exception) { return 1.5f; }
            }
        }

        /// <summary>单价保底（金）：避免 bones 这类原料价极低的装备白送。</summary>
        private const int MinUnitPrice = 3;

        /// <summary>未列入 <see cref="ResourcePrice"/> 的资源，按 8 金/单位折算。</summary>
        private const int DefaultResourcePrice = 8;

        /// <summary>
        /// 资源单价表（金 / 单位）：把「材料」折算成金币的口径。
        /// 与 <c>ResourceAsset.money_cost</c> 无关——原版那个字段所有资源都是 2，会把 adamantine 算得比铜还便宜。
        /// </summary>
        private static readonly Dictionary<string, int> ResourcePrice = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "bones", 3 },
            { "wood", 2 },
            { "stone", 2 },
            { "leather", 2 },
            { "common_metals", 6 },
            { "gems", 15 },
            { "silver", 20 },
            { "mythril", 45 },
            { "adamantine", 70 },
        };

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

        /// <summary>
        /// 是否整块让位给外部军械体系。
        ///
        /// 【2026-12-12 · 冲突裁决变更】原来近代战争也整块让位。裁决把「发枪不带弹」归到补漏类：
        ///   正确修法是**发枪就发弹**，把发枪整块停掉等于这一项无从修复。
        ///   现在：帝盒仍整块让位（它有完整秩禄/军械体系，重复发装 = 双份）；
        ///   近代战争不再整块让位，改由 ConflictRules.NeedAmmo 强制「带弹才发」（见 Procure）。
        /// </summary>
        internal static bool Yielded()
        {
            try { return ModFlags.Empirecraft; }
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
                // 【2026-12-12 · 冲突裁决 · 补漏】近代战争在场时，枪必须带弹。
                //   它的弹药系统是 transpiler 注入的：失配时只 LogWarning、枪退化成纯装饰，玩家会拿枪打刺刀。
                //   弹药接口读不到就**整笔跳过发枪**（一分不扣），绝不发一把没子弹的枪。
                if (ConflictRules.NeedAmmo && ModernWarAmmo.IsFirearm(asset) && !ModernWarAmmo.Available)
                {
                    try { RuntimeLog.Log("[军事] 发枪跳过：近代战争弹药接口不可用，已跳过（不发没子弹的枪）"); } catch (Exception) { }
                    return Result.NoAmmo;
                }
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
                int ammoSkipped = 0;
                // 【2026-12-12 · 冲突裁决】只有 em_ 枪械才要弹；冷兵器（原版锻造池的刀矛弓）不受这条约束。
                bool needAmmo = ConflictRules.NeedAmmo && ModernWarAmmo.IsFirearm(asset);
                for (int i = 0; i < planned; i++)
                {
                    var target = _targets[i];
                    if (target == null) continue;
                    // 先发弹再发枪：接口调用失败就跳过这个人（计为未发 ⇒ 钱在后面按未发退回），
                    // 于是永远不会出现「手里一把没子弹的枪」这种半成品状态。
                    if (needAmmo && !ModernWarAmmo.TryIssue(target)) { ammoSkipped++; continue; }
                    if (TryEquip(k, target, asset)) done++;
                }
                _targets.Clear();
                if (ammoSkipped > 0)
                {
                    try { RuntimeLog.Log("[军事] 发枪跳过：近代战争弹药接口不可用，已跳过 " + ammoSkipped + " 人（不发没子弹的枪）"); } catch (Exception) { }
                }

                long refund = (long)(planned - done) * unitCost;
                if (refund > 0L) Refund(k, refund);
                spent = need - refund;
                equipped = done;
                // 钱真的退出流通的只有净支出这一笔：补记审计的销毁侧（只记审计，不再动钱包）
                if (spent > 0L) LedgerTransfer.RecordSink(k, spent, "military_equip");

                if (done > 0)
                {
                    PersistYearCache(k, year);
                    try { RuntimeLog.Debug("[军事] 列装完成 王国=" + GameHelpers.SafeKingdomName(k) + " 实发=" + done + "/" + planned + " 单价=" + unitCost + " 实付=" + spent + " 武器=" + weaponName); }
                    catch (Exception) { }
                }
                return done > 0 ? Result.Ok : (ammoSkipped > 0 ? Result.NoAmmo : Result.Failed);
            }
            catch (Exception e)
            {
                try { RuntimeLog.Error("[军事] 列装异常：" + e.Message); } catch (Exception) { }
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

        // 【2026-12-07】稀有档库存线随「城市库存门槛」一起停用（见下方 Craftable 处的注释）；留着只为回滚。
        // private const int ExoticMinResource = 15;

        /// <summary>
        /// 选品：按「年份闸已放开的最高材质档」挑一件，不再伪随机。
        ///
        /// 口径（原版 <c>ItemLibrary</c> 已核实）：
        ///   · 材质与 equipment_value 严格单调：bone 5 · copper 10 · bronze 15 · silver 20 · iron 30 · steel 40 ·
        ///     mythril 50 · adamantine 70（护甲另有 leather 5，与 bone 同档）；
        ///   · 2026-12-07 起不再看 <c>minimum_city_storage_resource_1</c>（城市库存门槛已停用，见下方注释）；
        ///   · 选档只看年份闸：在已放开的档里取最高档，同档取 equipment_value 最高。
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

            // 2026-12-07 用户要求：列装只花金币，不再有「城市库存够不够」这道门槛 ⇒ k 不参与选档了
            //（形参保留，避免动上游两处调用点；原门槛实现留痕见下方 Craftable 注释）。
            for (int tier = 0; tier < MaterialLadder.Length; tier++)
            {
                for (int i = 0; i < _pool.Count; i++)
                {
                    var a = _pool[i];
                    if (a == null) continue;
                    if (TierOf(a) != tier) continue;
                    if (tier > cap) continue;                  // 年份闸：该档还没放开
                    if (tier > bestTier || (tier == bestTier && a.equipment_value > bestValue))
                    {
                        best = a;
                        bestTier = tier;
                        bestValue = a.equipment_value;
                    }
                }
            }

            if (writeLog) LogPick(best, year, cap);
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

        // ---------------------------------------------------------------------------------------------------
        // 【2026-12-07 用户要求】列装只花金币，不再校验/消耗材料，此处停用（原实现留档，不要直接删）。
        //
        //   · 原口径：该档材质若带 minimum_city_storage_resource_1，就要求「本国所有城市里该资源库存的最大值」
        //     ≥ 门槛；mythril/adamantine 原版留空(=0)，另补一条默认库存线 ExoticMinResource=15；
        //   · 为什么停用：列装的语义是「花钱买现成」，材料由卖方出，本国城市库存与这件事无关。
        //     留着这道门槛，会让「国库有钱但城里没矿」的玩家永远列装不了高档件；
        //   · 停用后：选档只看材质阶梯 + 年份闸；单价改为按原版造价折算（见 UnitCost），
        //     扣款 / 退款 / 每年每单位限一次的路径一律不变。
        // ---------------------------------------------------------------------------------------------------
        // private static bool Craftable(Kingdom k, ItemAsset a, int tier, Dictionary<string, int> stockCache, ref bool gateUnknown)
        // {
        //     int need = 0;
        //     try { need = a != null ? a.minimum_city_storage_resource_1 : 0; } catch (Exception) { need = 0; }
        //     if (need <= 0 && (tier == TierMythril || tier == TierAdamantine)) need = ExoticMinResource;
        //     if (need <= 0) return true;
        //
        //     string res = ResourceFor(a);
        //     if (string.IsNullOrEmpty(res)) { gateUnknown = true; return true; }
        //
        //     int stock = MaxCityResource(k, res, stockCache);
        //     if (stock < 0) { gateUnknown = true; return true; }
        //     return stock >= need;
        // }

        /// <summary>
        /// 装备的对应资源 id：优先原版 <c>cost_resource_id_1</c>（与 setCost 同源），退化为材质 → 资源映射。
        /// 库存门槛停用后，它只作为**定价**时「材料 id 缺失」的兜底（见 <see cref="MaterialCost"/>）。
        /// </summary>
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

        // 【2026-12-07 用户要求】城市库存读取随之停用（它是上面 Craftable 门槛的数据源，门槛没了它就没用了）。
        // 留档原因：这条读法（City.getResourcesAmount(id) 取全国最大值）以后做「资源市场」类功能还能复用。
        // private static int MaxCityResource(Kingdom k, string resId, Dictionary<string, int> stockCache)
        // {
        //     int cached;
        //     if (stockCache != null && stockCache.TryGetValue(resId, out cached)) return cached;
        //     int max = -1;
        //     try
        //     {
        //         var cities = k != null ? k.cities : null;
        //         if (cities != null && cities.Count > 0)
        //         {
        //             max = 0;
        //             for (int i = 0; i < cities.Count; i++)
        //             {
        //                 var c = cities[i];
        //                 if (c == null) continue;
        //                 try
        //                 {
        //                     int v = c.getResourcesAmount(resId);
        //                     if (v > max) max = v;
        //                 }
        //                 catch (Exception) { }
        //             }
        //         }
        //     }
        //     catch (Exception) { max = -1; }
        //     if (stockCache != null) stockCache[resId] = max;
        //     return max;
        // }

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

        /// <summary>
        /// 一行选档日志，格式固定以便**对账**：
        /// <c>[列装] 选档：steel value=40 原料价=38（金0+资源22+材料16）列装价=57（×1.5）年=312</c>。
        /// 「金 + 资源 + 材料 = 原料价」与「列装价 = max(3, ceil(原料价 × 溢价))」必须能照着日志当场验算，
        /// 所以三段拆开写、溢价原样写、年份写在最后。
        /// </summary>
        private static void LogPick(ItemAsset asset, int year, int cap)
        {
            try
            {
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                var sb = new System.Text.StringBuilder(160);
                sb.Append("[列装] 选档：");
                if (asset == null)
                {
                    sb.Append("无（年份闸：").Append(YearCapLabel(cap)).Append("）");
                }
                else
                {
                    int gold, coins, materials;
                    RawCost(asset, out gold, out coins, out materials);
                    int raw = gold + coins + materials;
                    sb.Append(MaterialKey(asset))
                      .Append(" value=").Append(asset.equipment_value.ToString(ci))
                      .Append(" 原料价=").Append(raw.ToString(ci))
                      .Append("（金").Append(gold.ToString(ci))
                      .Append("+资源").Append(coins.ToString(ci))
                      .Append("+材料").Append(materials.ToString(ci))
                      .Append("）列装价=").Append(UnitCost(asset).ToString(ci))
                      .Append("（×").Append(EquipPremium.ToString("0.##", ci))
                      .Append("）");
                }
                sb.Append("年=").Append(year.ToString(ci));
                RuntimeLog.Log(sb.ToString());
            }
            catch (Exception) { }
        }

        // ===== 定价：列装只花金币，单价必须高于「原版制造这件装备的总代价」（2026-12-07 用户要求）=====

        /// <summary>
        /// 列装单价 = max(<see cref="MinUnitPrice"/>, ceil(原料金币价 × <see cref="EquipPremium"/>))。
        /// 原料金币价 = <c>cost_gold</c> + <c>cost_coins_resources</c> + 材料数量 × <see cref="ResourceUnitPrice"/>。
        /// 为什么还要乘溢价：列装是「花钱买现成」，省了材料与工期，所以必然比自己在城里造贵。
        /// </summary>
        private static int UnitCost(ItemAsset asset)
        {
            int gold, coins, materials;
            RawCost(asset, out gold, out coins, out materials);
            int raw = gold + coins + materials;
            if (raw < 0) raw = 0;
            int price = (int)Math.Ceiling(raw * (double)EquipPremium);
            return price < MinUnitPrice ? MinUnitPrice : price;
        }

        /// <summary>
        /// 原版造价拆三段（<c>ItemAsset</c> 字段已对 ref719/decomp 核实）：
        ///   · 金 = <c>cost_gold</c>；
        ///   · 资源 = <c>cost_coins_resources</c>（原版 <c>ItemLibrary.post_init</c> 按 <c>ResourceAsset.money_cost</c>
        ///     折算的两种资源金币价，注意它**不含数量**）；
        ///   · 材料 = 两种材料数量 × 本模组的资源单价。
        /// 原版 <c>get_total_cost</c> 只等于「金 + 资源」，不含材料估值；补上材料段才算「自己造这件装备的总代价」。
        /// </summary>
        private static void RawCost(ItemAsset asset, out int gold, out int coins, out int materials)
        {
            gold = 0;
            coins = 0;
            materials = 0;
            if (asset == null) return;
            try { gold = asset.cost_gold; } catch (Exception) { gold = 0; }
            try { coins = asset.cost_coins_resources; } catch (Exception) { coins = 0; }
            if (gold < 0) gold = 0;
            if (coins < 0) coins = 0;
            materials = MaterialCost(asset);
            if (materials < 0) materials = 0;
        }

        /// <summary>材料段：两种材料数量 × 资源单价；资源 id 为 none/空的那一路不计价（没有对应资源可估）。</summary>
        private static int MaterialCost(ItemAsset asset)
        {
            if (asset == null) return 0;
            int sum = 0;
            for (int slot = 1; slot <= 2; slot++)
            {
                int qty = CostResourceAmount(asset, slot);
                if (qty <= 0) continue;
                string id = CostResourceId(asset, slot);
                if (string.IsNullOrEmpty(id) && slot == 1) id = ResourceFor(asset);   // 兜底：原版池内每件都带 id
                if (string.IsNullOrEmpty(id)) continue;
                sum += qty * ResourceUnitPrice(id);
            }
            return sum;
        }

        /// <summary>该装备第 1/2 路材料的资源 id（规范化：小写去空白；"none"/空 ⇒ 空串）。</summary>
        private static string CostResourceId(ItemAsset asset, int slot)
        {
            try
            {
                string id = slot == 2 ? asset.cost_resource_id_2 : asset.cost_resource_id_1;
                if (string.IsNullOrEmpty(id)) return string.Empty;
                id = id.Trim().ToLowerInvariant();
                return string.Equals(id, "none", StringComparison.Ordinal) ? string.Empty : id;
            }
            catch (Exception) { return string.Empty; }
        }

        /// <summary>该装备第 1/2 路材料的数量（读不到 = 0）。</summary>
        private static int CostResourceAmount(ItemAsset asset, int slot)
        {
            try { return slot == 2 ? asset.cost_resource_2 : asset.cost_resource_1; }
            catch (Exception) { return 0; }
        }

        /// <summary>资源单价（金/单位）：查 <see cref="ResourcePrice"/>，未列出的按 <see cref="DefaultResourcePrice"/>。</summary>
        private static int ResourceUnitPrice(string resourceId)
        {
            try
            {
                if (string.IsNullOrEmpty(resourceId)) return DefaultResourcePrice;
                int price;
                if (ResourcePrice.TryGetValue(resourceId.Trim().ToLowerInvariant(), out price)) return price;
            }
            catch (Exception) { }
            return DefaultResourcePrice;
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
            try { RuntimeLog.Warn("[军事] 列装让位：帝盒在场，装备发行由它的秩禄/军械体系负责（近代战争已改为发枪必须带弹，不再整块让位）"); }
            catch (Exception) { }
        }
    }
}
