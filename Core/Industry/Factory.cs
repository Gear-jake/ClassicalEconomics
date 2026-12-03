using UnityEngine;

namespace EconomyMod.Core.Industry
{
    /// <summary>工厂种类（实业线解锁；v1 为**抽象工厂**：数据层建造 + 年度产出，不占地图形）。</summary>
    internal enum FactoryKind
    {
        MetalWorks = 0,   // 金属工场（实业 2 阶）
        Armory = 1,       // 装备工场（实业 3 阶）
        FoodPlant = 2,    // 食品加工厂（实业 4 阶）
    }

    /// <summary>
    /// 【Wave6 · 实业工厂】抽象工厂：花城库金币建成，之后每年给该城**税基加成**与一项非税基效果。
    ///
    /// 为什么先做抽象层（不画地图实体）：原版新增建筑要 sprite + 手动 `atlas_asset`（否则每帧 NRE，见
    /// 近代战争 `MoreBuildings.cs:33-38` 的注释）+ 注册 `city_build_orders`，属周级且要美术；
    /// 抽象工厂当天就能给玩家可测的"造厂 → 多收税"。
    ///
    /// 守恒：建造费经 `LedgerTransfer` 从城库支出（材料与人工离开流通），**不凭空造钱**。
    /// 税基加成由 `PatchTaxFlow` 在税收改道处乘进税率（keep = loot − tax 的补数形式不变 ⇒ 守恒不变）。
    /// </summary>
    internal static class Factory
    {
        /// <summary>每城税基加成上限（三类叠加封顶）。</summary>
        private const float MaxTaxBaseBonus = 0.20f;

        /// <summary>该工厂要求的实业阶位。</summary>
        internal static int TierOf(FactoryKind kind)
        {
            switch (kind)
            {
                case FactoryKind.MetalWorks: return 2;
                case FactoryKind.Armory: return 3;
                case FactoryKind.FoodPlant: return 4;
                default: return 99;
            }
        }

        /// <summary>该工厂的建造价（金币，从城库扣）。</summary>
        internal static long CostOf(FactoryKind kind)
        {
            switch (kind)
            {
                case FactoryKind.MetalWorks: return 800L;
                case FactoryKind.Armory: return 1500L;
                case FactoryKind.FoodPlant: return 2000L;
                default: return long.MaxValue;
            }
        }

        /// <summary>该工厂的税基加成（叠加后封顶 20%）。</summary>
        internal static float TaxBaseBonusOfKind(FactoryKind kind)
        {
            switch (kind)
            {
                case FactoryKind.MetalWorks: return 0.08f;
                case FactoryKind.Armory: return 0.06f;
                case FactoryKind.FoodPlant: return 0.05f;
                default: return 0f;
            }
        }

        /// <summary>该城累计税基加成（0~0.20）。</summary>
        internal static float TaxBaseBonusOf(City city)
        {
            if (city == null) return 0f;
            float sum = 0f;
            if (Has(city, FactoryKind.MetalWorks)) sum += TaxBaseBonusOfKind(FactoryKind.MetalWorks);
            if (Has(city, FactoryKind.Armory)) sum += TaxBaseBonusOfKind(FactoryKind.Armory);
            if (Has(city, FactoryKind.FoodPlant)) sum += TaxBaseBonusOfKind(FactoryKind.FoodPlant);
            return sum > MaxTaxBaseBonus ? MaxTaxBaseBonus : sum;
        }

        /// <summary>该城是否已有某类工厂。</summary>
        internal static bool Has(City city, FactoryKind kind)
        {
            return CountOf(city, kind) > 0;
        }

        /// <summary>该城某类工厂数量（0/1；v1 每城每类 1 座）。</summary>
        internal static int CountOf(City city, FactoryKind kind)
        {
            if (city == null || city.data == null) return 0;
            try
            {
                long v;
                city.data.get(KeyOf(kind), out v);
                return v > 0L ? 1 : 0;
            }
            catch (System.Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// 建造一座工厂：要求实业阶位达标、城库钱够、该城尚未同类。返回是否成功。
        /// 由内阁「实业」页的按钮调用（玩家）或 AI 年度自动建造。
        /// </summary>
        internal static bool Build(City city, FactoryKind kind)
        {
            if (city == null || city.data == null) return false;
            if (!Models.UnrestConfig.Instance.TechEnabled) return false;
            var kingdom = city.kingdom;
            if (kingdom == null) return false;
            // 【2026-12-03】科技线已删除：不再按科技阶限制工厂产出。
            if (Has(city, kind)) return false;

            long cost = CostOf(kind);
            float discount = 0f;   // 榷令·扩：-20%
            if (discount > 0f) cost = (long)(cost * (1f - discount));
            long paid = Treasury.LedgerTransfer.Move(
                Treasury.LedgerRef.Of(city),
                Treasury.LedgerRef.Outside,     // 材料与人工离开流通：真实成本，不造钱
                cost,
                Treasury.FlowKind.Consumption,
                "factory_build");
            if (paid < cost) return false;      // 钱不够：整笔不成交（Move 已按实付记账）

            try
            {
                city.data.set(KeyOf(kind), 1L);
            }
            catch (System.Exception)
            {
                return false;
            }
            if (Models.UnrestConfig.Instance.LogToWorldLog)
            {
                Debug.Log("[ClassicalEconomics] 工厂建成：城#" + city.id + " " + NameOf(kind) + "（花费 " + paid + "）");
            }
            return true;
        }

        /// <summary>年度效果：食品加工厂每年给该国缓解一次民怨（饥荒免疫的抽象表达）。</summary>
        internal static void RunYear(int year)
        {
            if (!Models.UnrestConfig.Instance.TechEnabled) return;
            try
            {
                var world = World.world;
                if (world == null || world.cities == null) return;
                var cities = world.cities.list;   // CityManager → list（同 ControlEngine/RoadBuilder 的用法）
                if (cities == null) return;
                for (int i = 0; i < cities.Count; i++)
                {
                    var city = cities[i];
                    if (city == null || !Has(city, FactoryKind.FoodPlant)) continue;
                    var kingdom = city.kingdom;
                    if (kingdom == null) continue;
                    Cabinet.CabinetPressure.Add(kingdom, -2);
                }
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>中文名（日志/UI 用；游戏内文案走 Locales）。</summary>
        internal static string NameOf(FactoryKind kind)
        {
            switch (kind)
            {
                case FactoryKind.MetalWorks: return "金属工场";
                case FactoryKind.Armory: return "装备工场";
                case FactoryKind.FoodPlant: return "食品加工厂";
                default: return "工厂";
            }
        }

        /// <summary>存档键（<c>city.data.custom_data_long</c>，1 = 已建）。</summary>
        private static string KeyOf(FactoryKind kind)
        {
            switch (kind)
            {
                case FactoryKind.MetalWorks: return SaveSchema.FactoryMetal;
                case FactoryKind.Armory: return SaveSchema.FactoryArmory;
                case FactoryKind.FoodPlant: return SaveSchema.FactoryFood;
                default: return SaveSchema.FactoryMetal;
            }
        }
    }
}
