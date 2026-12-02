using UnityEngine;

namespace EconomyMod.Core.Tech
{
    /// <summary>商业政策（财计/实业/军备线解锁，玩家逐条开关）。</summary>
    internal enum TechPolicyKind
    {
        Tariff = 0,        // 关市之征（财计 2）：全国税基 +5%
        Stabilize = 1,     // 平准（财计 3）：每年民怨 −2
        MonopolyPlus = 2,  // 榷令·扩（实业 3）：工厂建造费 −20%
        Conscription = 3,  // 征兵制（军备 1）：每年每城换装名额 +4
    }

    /// <summary>
    /// 【Wave6 · 商业政策】四条按科技解锁、可逐条开关的政策。
    ///
    /// 存档：`kingdom.data.custom_data_long["rb_tech_policy"]` 位掩码（bit = <see cref="TechPolicyKind"/>）。
    /// 效果**全部落在我们自己的通道**上，不碰原版数值：
    ///   · 关市之征 → `PatchTaxFlow` 的税基乘子（+5%，与工厂加成叠加）；
    ///   · 平准     → 年度 `CabinetPressure.Add(k, -2)`；
    ///   · 榷令·扩  → `Factory.Build` 造价 ×0.8；
    ///   · 征兵制   → `TechMilitary` 每年每城换装名额 +4。
    /// 这样四条政策在实机里都立刻可见（税单、民怨、造价、换装速度），而不是"点了没反应"。
    /// </summary>
    internal static class TechPolicy
    {
        /// <summary>解锁该政策需要的序列与阶位。</summary>
        internal static bool TierOk(Kingdom k, TechPolicyKind kind)
        {
            if (k == null) return false;
            switch (kind)
            {
                case TechPolicyKind.Tariff: return TechLine.TierOf(k, TechBranch.Finance) >= 2;
                case TechPolicyKind.Stabilize: return TechLine.TierOf(k, TechBranch.Finance) >= 3;
                case TechPolicyKind.MonopolyPlus: return TechLine.TierOf(k, TechBranch.Industry) >= 3;
                case TechPolicyKind.Conscription: return TechLine.TierOf(k, TechBranch.Military) >= 1;
                default: return false;
            }
        }

        /// <summary>该政策是否已开启。</summary>
        internal static bool IsOn(Kingdom k, TechPolicyKind kind)
        {
            long mask = MaskOf(k);
            return (mask & (1L << (int)kind)) != 0L;
        }

        /// <summary>切换政策；未解锁/未开启科技时返回 false。</summary>
        internal static bool Toggle(Kingdom k, TechPolicyKind kind)
        {
            if (k == null || k.data == null) return false;
            if (!Models.UnrestConfig.Instance.TechEnabled) return false;
            if (!TierOk(k, kind)) return false;
            long mask = MaskOf(k);
            long bit = 1L << (int)kind;
            long next = (mask & bit) != 0L ? (mask & ~bit) : (mask | bit);
            try { k.data.set(SaveSchema.TechPolicy, next); } catch (System.Exception) { return false; }
            if (Models.UnrestConfig.Instance.LogToWorldLog)
            {
                Debug.Log("[ClassicalEconomics] 商业政策：" + NameOf(kind) + ((mask & bit) != 0L ? " 关闭" : " 开启")
                    + "（王国#" + k.id + "）");
            }
            return true;
        }

        /// <summary>关市之征：全国税基加成（0 或 0.05）。</summary>
        internal static float TaxBaseBonusOf(Kingdom k)
        {
            return IsOn(k, TechPolicyKind.Tariff) ? 0.05f : 0f;
        }

        /// <summary>征兵制：每年每城额外换装名额（0 或 4）。</summary>
        internal static int ModernizeBonusOf(Kingdom k)
        {
            return IsOn(k, TechPolicyKind.Conscription) ? 4 : 0;
        }

        /// <summary>榷令·扩：工厂建造折扣（0 或 0.2）。</summary>
        internal static float BuildDiscountOf(Kingdom k)
        {
            return IsOn(k, TechPolicyKind.MonopolyPlus) ? 0.20f : 0f;
        }

        /// <summary>年度效果：平准每年给该国缓解一次民怨。</summary>
        internal static void RunYear(int year)
        {
            if (!Models.UnrestConfig.Instance.TechEnabled) return;
            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null) return;
                var kingdoms = GameHelpers.KingdomSnapshot();
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    var k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    if (IsOn(k, TechPolicyKind.Stabilize)) Cabinet.CabinetPressure.Add(k, -2);
                }
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>中文名（日志/UI 用）。</summary>
        internal static string NameOf(TechPolicyKind kind)
        {
            switch (kind)
            {
                case TechPolicyKind.Tariff: return "关市之征";
                case TechPolicyKind.Stabilize: return "平准";
                case TechPolicyKind.MonopolyPlus: return "榷令·扩";
                case TechPolicyKind.Conscription: return "征兵制";
                default: return "政策";
            }
        }

        /// <summary>locale 键（政策名/说明）。</summary>
        internal static string KeyOf(TechPolicyKind kind)
        {
            switch (kind)
            {
                case TechPolicyKind.Tariff: return "cab_tech_policy_tariff";
                case TechPolicyKind.Stabilize: return "cab_tech_policy_stabilize";
                case TechPolicyKind.MonopolyPlus: return "cab_tech_policy_monopoly";
                case TechPolicyKind.Conscription: return "cab_tech_policy_conscription";
                default: return "cab_tech_policy_tariff";
            }
        }

        private static long MaskOf(Kingdom k)
        {
            if (k == null || k.data == null) return 0L;
            try
            {
                long v;
                k.data.get(SaveSchema.TechPolicy, out v);
                return v > 0L ? v : 0L;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }
    }
}
