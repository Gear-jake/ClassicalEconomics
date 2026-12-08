using EconomyMod.Models;
using EconomyMod.Core.Treasury;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【R1 · F7/F8】消费回补：原版 4 个"钱花掉就没了"的销毁点，回流到城市金库。
    ///
    /// 4 个销毁点（已穷举，`spendMoney` 且无接收方）：
    ///   1. `BehTryToEatCityFood.eatFood`（private；买食物款）
    ///   2. `BehRepairEquipment.execute`（修装备款，一次调用可能修多件）
    ///   3. `ItemCrafting.craftItem`（打造装备款）
    ///   4. `BehLaunchFireworks.execute`（烟花款）
    ///
    /// 计量方式（**实现要点**）：统一用"钱包前后差值"而不是各处的价目公式 ——
    ///   · 免单分支（`pNeedToPay==false`）差值为 0 → 天然不回补（原版免单语义不被破坏）；
    ///   · 修装备一次循环可能修多件、且"钱越修越少"会导致后续件买不起 → 只有差值才知道真正花了多少；
    ///   · 少收/多收都不会发生：回补额恒 ≤ 实际扣款。
    ///
    /// 平衡阀：`market_leak_rate`（默认 0）—— 回补额 = 实付 × (1 - leak)，leak 部分才是真销毁。
    ///
    /// 安全线：两个开关关闭 / 无城市 / 无扣款 → 不回补（镜像）。
    /// </summary>
    internal static class PatchFoodPayment
    {
        private const string HarmonyId = "com.classicaleconomics.consumption";
        private static bool _installed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;

            // 【兼容模式 P1-a · 2026-10-22】与「帝盒 / 外交大修 / 近代战争」共存时让位：
            //   本补丁改的是**原版钱流**，三方都有同类系统 ⇒ 装了就会双计/互相抽干（见 docs/兼容-功能覆盖矩阵与处置.md）。
            //   ⚠️ 未开启兼容时行为与今天**完全一致**（门禁 tools/Test-CompatMode.ps1 锁死这条）。
            if (Compat.CompatMode.Active)
            {
                UnityEngine.Debug.Log("[ClassicalEconomics] 兼容模式：跳过补丁 PatchFoodPayment（原版钱流让位给第三方）");
                return;
            }            try
            {
                var harmony = new Harmony(HarmonyId);
                // 目标方法签名不同 → 后缀也要分两种：带 pCity 的用 WithCity，只有 pActor 的用 ActorOnly
                // （Harmony 按**形参名**注入，签名不匹配会在安装期直接报错）
                PatchOne(harmony, "买食物", AccessTools.Method(typeof(BehTryToEatCityFood), "eatFood"),
                    nameof(RefundPostfixWithCity));

                // 【R3】在同一挂钩点上再加一个**接管前缀**（Harmony 支持对同一方法多次 Patch）：
                // 只有 market_takeover 打开时才生效，其余情况第一行即返回 true（原版路径不变）。
                try
                {
                    var eatFood = AccessTools.Method(typeof(BehTryToEatCityFood), "eatFood");
                    if (eatFood == null)
                    {
                        Debug.LogWarning("[ClassicalEconomics] 食物结算接管：目标方法未找到，跳过");
                    }
                    else
                    {
                        harmony.Patch(eatFood,
                            prefix: new HarmonyMethod(typeof(PatchFoodPayment), nameof(EatFoodTakeoverPrefix)));
                        Debug.Log("[ClassicalEconomics] 食物结算接管补丁已安装（市场接管）");
                    }
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[ClassicalEconomics] 食物结算接管补丁安装失败: " + e.Message);
                }
                // 【2026-12-07 用户裁定：同一方法上别人也打补丁 ⇒ 打造链让位】
                //   ItemCrafting.craftItem 被 AW3 与 Civilizations 同时改（它们的打造/时代体系是玩法本体），
                //   我们这里只是"打造扣款回流城库"的记账。它们在场时我们不挂这条，钱由它们的打造流程照常走。
                if (!(Core.Compat.ModFlags.Aw3 || Core.Compat.ModFlags.Civilizations))
                {
                    PatchOne(harmony, "打造装备", AccessTools.Method(typeof(ItemCrafting), "craftItem"),
                        nameof(RefundPostfixWithCity));
                }
                else
                {
                    Core.RuntimeLog.Warn("[打造] AW3 / Civilizations 在场 ⇒ 打造扣款回流让位（不挂 ItemCrafting.craftItem）");
                }
                // 【2026-12-07 同一方法 AW3 与外交大修也在改 ⇒ 让位】修装备的回流只是记账，它们的修理是玩法本体。
                if (!(Core.Compat.ModFlags.Aw3 || Core.Compat.ModFlags.Diplomacy))
                {
                    PatchOne(harmony, "修装备", AccessTools.Method(typeof(BehRepairEquipment), "execute"),
                        nameof(RefundPostfixActorOnly));
                }
                PatchOne(harmony, "放烟花", AccessTools.Method(typeof(BehLaunchFireworks), "execute"),
                    nameof(RefundPostfixActorOnly));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 消费回补补丁安装失败: " + e.Message);
            }
        }

        /// <summary>单个销毁点独立 try/catch：一处失败不影响其余三处。</summary>
        private static void PatchOne(Harmony harmony, string label, System.Reflection.MethodInfo target,
            string postfixName)
        {
            try
            {
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 消费回补：" + label + " 目标方法未找到，跳过");
                    return;
                }
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(PatchFoodPayment), nameof(CapturePrefix)),
                    postfix: new HarmonyMethod(typeof(PatchFoodPayment), postfixName));
                Debug.Log("[ClassicalEconomics] 消费回补补丁已安装：" + label);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 消费回补补丁安装失败（" + label + "）: " + e.Message);
            }
        }

        private static bool Enabled()
        {
            var cfg = UnrestConfig.Instance;
            return cfg.EconReworkEnabled && cfg.TreasuryEnabled;
        }

        /// <summary>【R3】接管食物结算：总开关 + 金库开关 + <c>market_takeover</c> 三者全开才生效。</summary>
        private static bool TakeoverEnabled()
        {
            var cfg = UnrestConfig.Instance;
            return cfg.EconReworkEnabled && cfg.TreasuryEnabled && cfg.MarketTakeover;
        }

        /// <summary>
        /// <c>City.eatFoodItem(string)</c> 在 0.51.719 里是 **internal**（反编译确认 L1934）→ 模组不能直接调，
        /// 走反射（与 R1 处理 `Actor.data` 同一套路）。
        ///
        /// 【P2 性能 · 2026-10-12】安装期**绑定一次开放实例委托**（<c>Action&lt;City,string&gt;</c>），
        /// 而不是每次调用 `MethodInfo.Invoke` —— 后者每次都有参数数组装箱 + 可见性校验；
        /// 大世界里"买食物"每年可发生数十万次，是唯一处在**行为热路径**上的反射。
        /// 绑定失败 ⇒ 返回 false ⇒ 接管整体退回原版（安全线不变）。
        /// </summary>
        private static System.Action<City, string> _eatFoodItemFn;
        private static bool _eatFoodItemResolved;

        private static bool EnsureEatFoodItem()
        {
            if (_eatFoodItemResolved) return _eatFoodItemFn != null;
            _eatFoodItemResolved = true;
            try
            {
                var mi = AccessTools.Method(typeof(City), "eatFoodItem");
                if (mi != null)
                    _eatFoodItemFn = (System.Action<City, string>)System.Delegate.CreateDelegate(typeof(System.Action<City, string>), mi);
            }
            catch (System.Exception) { _eatFoodItemFn = null; }
            if (_eatFoodItemFn == null)
                Debug.LogWarning("[ClassicalEconomics] City.eatFoodItem 委托绑定失败 → 食物结算接管退回原版");
            return _eatFoodItemFn != null;
        }

        /// <summary>
        /// 【R3 · 第 2 步 接管】把"买食物"从原版常数价改成**本地市价**。
        ///
        /// 挂钩点就是 R1 已在用的私有 <c>BehTryToEatCityFood.eatFood(Actor, City, ResourceAsset, bool)</c>
        /// —— 形参与计划书里的接管代码逐项一致，不需要改挂钩。
        ///
        /// 语义（用户 2026-10-12 拍板）：
        ///   · 买不起**市价** → 直接跳过进食（<c>return false</c>）→ 挨饿；
        ///     **刻意不回原版** —— 回原版会按旧价扣款，等于市价被漏掉（计划书原稿此处自相矛盾，已按正文意图修正）。
        ///   · 免单分支（<c>pNeedToPay == false</c>）不涉钱 → 交还原版。
        ///   · 钱走"付款人 → 城库"，与 R1 的回补口径一致（含 <c>market_leak_rate</c> 损耗）。
        ///
        /// 与原回补后缀的关系：本方法自己完成"付款 + 进食 + 入城库"，故把 <c>__state</c> 置 <c>-1</c>
        /// 通知 <see cref="Refund"/> 跳过 —— 否则同一笔钱会进两次城库（守恒门禁会红）。
        /// 前缀执行顺序不确定（Harmony 未定义顺序），但两种顺序都安全：
        /// 若 <see cref="CapturePrefix"/> 先跑记了钱包，本方法再置 -1 → 后缀看到 -1 跳过；
        /// 若本方法先跑，<see cref="CapturePrefix"/> 记到的是付款后的钱包 → 后缀算出差值 ≤ 0 → 同样跳过。
        ///
        /// 【W4·计时】本方法**每次进食**都会跑（per-actor 热路径，5864 单位下每秒数百次），
        /// 此前在性能报表里完全没有名字 —— 包一层 <c>FoodPayment.Prefix</c> 子阶段把它量出来。
        /// 计时开销：<c>PerfCounters.IsEnabled == false</c> 时只有一次 bool 判断（不读 Stopwatch、不分配）；
        /// 开启时每次进食多一次 Stopwatch 读数。方法体原样搬到 <see cref="EatFoodTakeoverBody"/>。
        /// </summary>
        private static bool EatFoodTakeoverPrefix(Actor pActor, City pCity, ResourceAsset pFoodItem,
            bool pNeedToPay, ref int __state)
        {
            long sub = PerfCounters.BeginSub();
            bool takeOver = EatFoodTakeoverBody(pActor, pCity, pFoodItem, pNeedToPay, ref __state);
            PerfCounters.EndSub("FoodPayment.Prefix", sub);
            return takeOver;
        }

        /// <summary><see cref="EatFoodTakeoverPrefix"/> 的本体（原样搬移，未经改动）。</summary>
        private static bool EatFoodTakeoverBody(Actor pActor, City pCity, ResourceAsset pFoodItem,
            bool pNeedToPay, ref int __state)
        {
            if (!TakeoverEnabled() || pActor == null || pCity == null || pFoodItem == null) return true;
            if (!pNeedToPay) return true;      // 免单：原版不收钱，交还原版

            bool spent = false;
            try
            {
                int price = Core.Market.LocalMarket.LocalPriceInt(pCity);
                if (price <= 0) return true;   // 还没定过价 → 交还原版（安全线）
                if (!EnsureEatFoodItem()) return true;   // 反射不可用 → 交还原版（安全线）

                if (!pActor.hasEnoughMoney(price))
                {
                    __state = -1;              // 没花钱，但也不让原回补动账
                    return false;              // 买不起市价 → 挨饿
                }

                pActor.spendMoney(price);
                spent = true;
                _eatFoodItemFn(pCity, pFoodItem.id);      // 缓存的委托（非每次反射）
                pActor.consumeFoodResource(pFoodItem);

                float leak = LeakRate();
                int toCity = leak <= 0f ? price : (int)(price * (1f - leak));
                if (toCity > 0) CityTreasury.Deposit(pCity, toCity, FlowKind.Consumption, "food_market");

                __state = -1;                  // 钱已按市价转移完毕 → 抑制原回补
                return false;                  // 跳过原版（原版会按 money_cost 再扣一次）
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 食物结算接管异常: " + e);
                // 已经扣过钱就不能再回原版（会二次扣款），跳过并抑制原回补
                __state = spent ? -1 : __state;
                return !spent;
            }
        }

        private static float LeakRate()
        {
            float leak = UnrestConfig.Instance.MarketLeakRate;
            if (leak < 0f) return 0f;
            if (leak > 1f) return 1f;
            return leak;
        }

        /// <summary>统一前缀：记下付款前钱包。<c>-1</c> = 本次调用不回补。</summary>
        private static void CapturePrefix(Actor pActor, ref int __state)
        {
            __state = -1;
            if (!Enabled() || pActor == null) return;
            try { __state = pActor.money; }
            catch (System.Exception) { __state = -1; }
        }

        /// <summary>回补（目标方法签名里带 <c>pCity</c> 的两处：买食物 / 打造）。</summary>
        private static void RefundPostfixWithCity(Actor pActor, City pCity, int __state)
        {
            Refund(pActor, pCity, __state);
        }

        /// <summary>回补（目标方法签名里只有 <c>pActor</c> 的两处：修装备 / 放烟花）。</summary>
        private static void RefundPostfixActorOnly(Actor pActor, int __state)
        {
            Refund(pActor, null, __state);
        }

        private static void Refund(Actor pActor, City pCity, int __state)
        {
            if (__state < 0 || pActor == null) return;   // -1 = R3 接管已按市价结清（或本次未付款）
            try
            {
                int spent = __state - pActor.money;
                if (spent <= 0) return;                       // 免单 / 未付款 / 方法提前返回

                var city = pCity != null ? pCity : pActor.city;
                if (city == null) return;                     // 安全线：无城市 → 原版（钱照原版销毁）

                float leak = LeakRate();
                int refund = leak <= 0f ? spent : (int)(spent * (1f - leak));
                if (refund <= 0) return;

                CityTreasury.Deposit(city, refund, FlowKind.Consumption, "consumption");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[经济] 消费回补异常: " + e);
            }
        }
    }
}
