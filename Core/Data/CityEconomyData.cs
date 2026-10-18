using System.Runtime.CompilerServices;

namespace EconomyMod.Core.Data
{
    /// <summary>
    /// 【R0 · 数据层】每座城市的经济扩展数据。
    ///
    /// 生命周期纪律：
    ///   · 运行时挂在 <see cref="CityEconomy"/> 的 ConditionalWeakTable 上 —— 随 City 一起被 GC，
    ///     跨局无残留（不持有静态 Dictionary&lt;City,…&gt; 那种会把旧世界城市钉死的结构）；
    ///   · 需要持久化的字段（R4 的特产 id）另写 `city.data.custom_data_string`（随档保存）；
    ///   · R0 只定义字段与持有器，**没有任何写路径**（只读镜像里程碑）。
    ///
    /// 字段的"R0 恒值"是刻意的：R0 承诺"只算只记、不改原版行为"，
    /// 所以 R2/R3/R4 真正接管前，这些字段必须保持在原版语义的中性值上。
    /// </summary>
    internal sealed class CityEconomyData
    {
        /// <summary>【R3 用】本地食物价。R0 恒 = <c>ResourceAsset.money_cost</c>（原版默认价）。</summary>
        internal float LocalPriceFood;

        /// <summary>【R4 用】特产 id（持久化到 city.data.custom_data_string）。R0 恒 null。</summary>
        internal string SpecialtyId = null;   // 【2026-10-18】R4 预留字段：显式初始化消除 CS0649（当前恒 null，语义不变）

        /// <summary>【R4】特产库存计数（计划书 §三 备选路线：特产不进原版资源系统，只做城市侧计数）。
        /// 目前**不随档保存**（持久化需新增 SaveSchema 键并同步 Test-SaveSchema 契约，留待扩展层）。</summary>
        internal int SpecialtyStock;

        /// <summary>【R2 用】控制力（0~1）。R0 恒 = 1（完全控制）。</summary>
        internal float Control = 1f;

        /// <summary>【R2 用】4 阶层人口分布。R0 恒 null（不分配）。</summary>
        internal int[] EstatePop;

        /// <summary>
        /// 【R3 用】本城市民财富线（R2 分类时算出并缓存于此）。逐人判定阶层要靠它：
        /// <c>EstateClassifier.EstateOf(actor, line)</c> 的第二个参数。0 = 尚未分类（Unit 全算平民）。
        /// </summary>
        internal int BurgherLine;

        /// <summary>【R0 镜像】本年金库税收流入（MoneyFlow 聚合的只读镜像）。</summary>
        internal long AnnualTaxInflow;

        /// <summary>
        /// 【名牌 GDP】本城市民财富和 = Σ(存活文明单位 money + loot)，**与王国 GDP 同一口径**
        /// （<see cref="EconomyMod.Core.TradeSimulationWorker"/> 里 `r.Wealth` 就是这个和式，
        ///  只是那里按 KingdomId 聚合，这里按 CityId 聚合）—— 不新造口径。
        ///
        /// 写侧：只有 <see cref="EconomyMod.Core.DataCollector"/> 采集完当周期纯数据后，
        /// 在**主线程**一次性写入（见 CityGdpLedger.Publish），且要求本周期记录数 == 世界城市数，
        /// 否则宁可不写（避免部分采集/实时刷新留下半截数字）。
        /// 读侧：名牌每帧读（<see cref="EconomyMod.Core.NameplateGdp"/>），零计算零分配。
        /// 跨局残留由 <see cref="CityEconomy.Clear"/> / 年度 Reset 负责（ConditionalWeakTable 换表）。
        /// </summary>
        internal long CityGdp;
    }

    /// <summary>
    /// 每城经济扩展的持有器：ConditionalWeakTable 键为原生 <see cref="City"/>。
    /// </summary>
    internal static class CityEconomy
    {
        // 注意：ConditionalWeakTable.Clear() 是 .NET Core 3.0 / netstandard2.1 才有的 API，
        // 本工程引用的是游戏自带的老 netstandard —— 所以"清空"用整体换表实现（跨版本可用）。
        private static ConditionalWeakTable<City, CityEconomyData> _table =
            new ConditionalWeakTable<City, CityEconomyData>();

        /// <summary>取该城的经济扩展（不存在则创建）。</summary>
        internal static CityEconomyData Of(City c)
        {
            if (c == null) return null;
            CityEconomyData data;
            if (_table.TryGetValue(c, out data)) return data;
            data = new CityEconomyData();
            _table.Add(c, data);
            return data;
        }

        /// <summary>世界卸载 / 新地图时清空（旧世界城市本来就该被 GC，此处解除表本身对它们的引用）。</summary>
        internal static void Clear()
        {
            _table = new ConditionalWeakTable<City, CityEconomyData>();
        }

        /// <summary>
        /// 读持久化特产 id（`city.data.custom_data_string`，随档保存）。
        /// R0 只提供存取封装并把键交由 <see cref="SaveSchema.CitySpecialty"/> 收口，**没有调用方**；
        /// 真正写入特产从 R4 开始。
        /// </summary>
        internal static string GetSpecialty(City c)
        {
            if (c == null || c.data == null) return null;
            string id;
            c.data.get(SaveSchema.CitySpecialty, out id);   // 键缺失 / 容器为 null → null
            return id;
        }

        /// <summary>
        /// 写持久化特产 id。镜像纪律：总开关关闭时不写（等于纯原版）。
        /// 空串等同于"无特产"（原版 checkString 会把空容器回收，不会在存档里留垃圾键）。
        /// </summary>
        internal static void SetSpecialty(City c, string id)
        {
            if (c == null || c.data == null) return;
            if (!Models.UnrestConfig.Instance.EconReworkEnabled) return;
            c.data.set(SaveSchema.CitySpecialty, id ?? "");
        }

        /// <summary>读该城特产是由哪一版分配规则写的（0 = 旧规则/未记录 ⇒ 需要重算）。</summary>
        internal static int GetSpecialtyVersion(City c)
        {
            if (c == null || c.data == null) return 0;
            int v;
            try { c.data.get(SaveSchema.CitySpecialtyVersion, out v); }
            catch (System.Exception) { return 0; }
            return v;
        }

        /// <summary>写分配规则版本（与 <see cref="SetSpecialty"/> 同款门控：总开关关闭时不写）。</summary>
        internal static void SetSpecialtyVersion(City c, int version)
        {
            if (c == null || c.data == null) return;
            if (!Models.UnrestConfig.Instance.EconReworkEnabled) return;
            c.data.set(SaveSchema.CitySpecialtyVersion, version);
        }
    }
}
