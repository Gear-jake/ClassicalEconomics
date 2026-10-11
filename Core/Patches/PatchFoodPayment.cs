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
            try
            {
                var harmony = new Harmony(HarmonyId);
                // 目标方法签名不同 → 后缀也要分两种：带 pCity 的用 WithCity，只有 pActor 的用 ActorOnly
                // （Harmony 按**形参名**注入，签名不匹配会在安装期直接报错）
                PatchOne(harmony, "买食物", AccessTools.Method(typeof(BehTryToEatCityFood), "eatFood"),
                    nameof(RefundPostfixWithCity));
                PatchOne(harmony, "打造装备", AccessTools.Method(typeof(ItemCrafting), "craftItem"),
                    nameof(RefundPostfixWithCity));
                PatchOne(harmony, "修装备", AccessTools.Method(typeof(BehRepairEquipment), "execute"),
                    nameof(RefundPostfixActorOnly));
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
            if (__state < 0 || pActor == null) return;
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
