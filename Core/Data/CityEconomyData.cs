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

        // ===== 【2-C · 逐城税制】4 阶层税率（贵族/士兵/市民/平民）=====
        // 取值契约：CityEconomy.TaxRateUnset(-1) = **未设置** ⇒ 税链回退**原版税率**
        //          `kingdom.getTaxRateLocal()`（= SimGlobalAsset.base_tax_rate_local 0.5，带税率 trait 时 0.2/0.7）；
        //          否则为 0 ~ CityEconomy.TaxRateMax(0.60) 的连续税率。
        // 用 -1 而不是 0 做哨兵：0 是合法的"免税"，不能与"没设过"混为一谈（老存档/新城市默认走原版）。
        // 语义收益：**只有玩家亲手动过滑条的城才偏离原版**，AI 城与未触碰的城 100% 保持原版行为。
        // 【落盘分工】本类只持**内存权威值**；落盘在 2-D 的 `CityTreasury.SaveCityTax / LoadCityTax`
        //   （键族 `SaveSchema.CityTaxPrefix` + 四后缀，千分比精度，缺键 ⇒ 未设置）。
        //   两条入口都转发回本类的 SetTaxRate / StoredTaxRateOf，口径只有一份，别在别处再写一遍。
        // 下标与 <c>EstateProfile</c> 严格一致：0=贵族 1=士兵 2=市民 3=平民。

        /// <summary>【2-C】贵族税率（-1 = 未设置 ⇒ 回退**原版税率**）。</summary>
        internal float TaxRateNoble = CityEconomy.TaxRateUnset;

        /// <summary>【2-C】士兵税率（-1 = 未设置 ⇒ 回退**原版税率**）。</summary>
        internal float TaxRateSoldier = CityEconomy.TaxRateUnset;

        /// <summary>【2-C】市民税率（-1 = 未设置 ⇒ 回退**原版税率**）。</summary>
        internal float TaxRateBurgher = CityEconomy.TaxRateUnset;

        /// <summary>【2-C】平民税率（-1 = 未设置 ⇒ 回退**原版税率**）。</summary>
        internal float TaxRateCommoner = CityEconomy.TaxRateUnset;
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

        /// <summary>【2026-11-13 性能】是否有**任何城市**设过逐城税率。
        /// 税链（`PatchTaxFlow.Prefix`）在**每个市民每次纳税**时都会被调用 —— 极热路径。
        /// 玩家没拖过任何滑条时，"逐城查表 + 每个市民判阶层"算出来的结果就是原版税率，
        /// 纯属浪费 ⇒ 用这个标记让热路径直接短路回原版，恢复成改动前的一次调用。
        /// 由 <see cref="SetTaxRate"/>（rate ≥ 0）置位；新世界/换局由 <see cref="Clear"/> 复位；
        /// 读档时 LoadCityTax 走 SetTaxRate，自然重新置位。</summary>
        private static bool _anyCityTaxSet;

        /// <summary>是否有任何城市设过自定义税率（供税链做热路径短路）。</summary>
        internal static bool AnyCityTaxSet { get { return _anyCityTaxSet; } }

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
            _anyCityTaxSet = false;   // 换局/新世界：没有任何城设过税率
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

        // ===== 【2-C · 逐城税制】税率读取/写入 =====

        /// <summary>未设置哨兵：逐城税率字段 == 它 ⇒ **回退原版税率**（<c>kingdom.getTaxRateLocal()</c>）。</summary>
        internal const float TaxRateUnset = -1f;

        /// <summary>逐城税率上限（0.60 = 60%，与城市面板滑条上限一致）。**只约束逐城自定义值**；
        /// 走原版回退的城不受此帽限制（原版高税 trait 本来就是 0.7）。</summary>
        internal const float TaxRateMax = 0.60f;

        /// <summary>原版本地税率的缺省值 = <c>SimGlobalAsset.base_tax_rate_local</c>（0.5，无税率 trait 时）。
        /// 仅在"未设置 + 拿不到 Kingdom"时用作生效值的显示兜底（例如 2-E 滑条只拿到 City 的场合）。</summary>
        internal const float VanillaDefaultTaxRate = 0.5f;

        /// <summary>把任意输入夹进 [0, TaxRateMax]；NaN / 负值一律当 0（防坏档把 NaN 传下去）。</summary>
        internal static float ClampTaxRate(float rate)
        {
            if (!(rate > 0f)) return 0f;            // 同时挡住 NaN（NaN > 0 为 false）
            return rate > TaxRateMax ? TaxRateMax : rate;
        }

        /// <summary>把"最终生效税率"夹进 [0, 1]（NaN/负 → 0）。用于原版基础值的兜底：
        /// **不套 0.60 帽** —— 原版高税 trait 是 0.7，套帽会把"高税"变成"降税"。</summary>
        internal static float SanityTaxRate(float rate)
        {
            if (!(rate > 0f)) return 0f;
            return rate > 1f ? 1f : rate;
        }

        /// <summary>
        /// 【税链主入口】解析"该市民所在城 × 该市民所属阶层"的**逐城自定义税率**（不含政策偏移，
        /// 偏移由调用方 <c>PatchTaxFlow</c> 叠加 —— 保持本类不依赖 NationEngine，分层干净）。
        ///
        /// 返回 <c>false</c> = **该城该阶层没设过**（或城/市民缺失）⇒ 调用方**必须**回退原版
        /// <c>kingdom.getTaxRateLocal()</c>。这条语义是刻意的：**只有玩家亲手动过滑条的城才偏离原版**，
        /// AI 城与未触碰的城 100% 保持原版行为（原版 = <c>SimGlobalAsset.base_tax_rate_local</c> 0.5，
        /// 带税率 trait 时 0.2 / 0.7）。
        /// 返回 <c>true</c> = rate 权威且已 Clamp 到 [0, 0.60]，**可能合法为 0**（免税）——调用方不得再回退。
        /// </summary>
        internal static bool TryResolveCitizenTaxRate(City city, Actor actor, out float rate)
        {
            rate = 0f;
            // 【性能】没有任何城设过逐城税率 ⇒ 直接返回 false，让调用方走原版税率。
            // 这一行把「每市民纳税」的热路径开销降回改动前水平（见 _anyCityTaxSet 的注释）。
            if (!_anyCityTaxSet) return false;
            if (city == null || actor == null) return false;
            var data = Of(city);                       // 不存在则创建（幂等、零副作用；之后是纯查表）
            if (data == null) return false;
            int estate = Estates.EstateClassifier.EstateOf(actor, data.BurgherLine);
            return TryResolveRate(data, estate, out rate);
        }

        /// <summary>
        /// 【生效税率】（**未设置 ⇒ 原版税率**）：逐城已设值优先；未设置时读
        /// <paramref name="kingdom"/>?.getTaxRateLocal()，拿不到 Kingdom 时退回
        /// <see cref="VanillaDefaultTaxRate"/>(0.5) —— 那是原版无税率 trait 时的缺省值。
        /// 供 2-E 滑条显示"当前实际税率"用；**不含** TaxCut/TaxUp 政策偏移（那属于税链，不要混进显示值）。
        /// </summary>
        internal static float TaxRateOf(City city, int estate, Kingdom kingdom = null)
        {
            float stored = StoredTaxRateOf(city, estate);
            if (stored >= 0f) return ClampTaxRate(stored);       // 已设置（0 = 合法免税）
            try
            {
                if (kingdom != null) return SanityTaxRate(kingdom.getTaxRateLocal());
            }
            catch (System.Exception) { }
            return VanillaDefaultTaxRate;
        }

        /// <summary>读该城该阶层**已保存**的值：&lt; 0 = 未设置（UI 滑条据此回落到原版税率做初始位置）。</summary>
        internal static float StoredTaxRateOf(City city, int estate)
        {
            var data = city != null ? Of(city) : null;
            return data != null ? StoredRate(data, estate) : TaxRateUnset;
        }

        /// <summary>
        /// 写该城该阶层的税率（夹到 [0, TaxRateMax]）。传 &lt; 0 表示**恢复未设置**（回退原版税率）。
        /// 返回是否真的发生了变化（UI 可据此决定要不要重建）。
        /// </summary>
        internal static bool SetTaxRate(City city, int estate, float rate)
        {
            var data = city != null ? Of(city) : null;
            if (data == null) return false;
            float next = rate < 0f ? TaxRateUnset : ClampTaxRate(rate);
            float cur = StoredRate(data, estate);
            if (cur == next) return false;
            if (next >= 0f) _anyCityTaxSet = true;   // 有城设过 ⇒ 关掉税链的热路径短路
            switch (Estates.EstateProfile.SetOf(estate))
            {
                case Estates.EstateSet.Noble: data.TaxRateNoble = next; break;
                case Estates.EstateSet.Soldier: data.TaxRateSoldier = next; break;
                case Estates.EstateSet.Merchant: data.TaxRateBurgher = next; break;
                case Estates.EstateSet.Peasant:
                default: data.TaxRateCommoner = next; break;
            }
            return true;
        }

        /// <summary>
        /// 解析本体：逐城已设值（≥0，含合法的 0 = 免税）⇒ Clamp 后返回 true；
        /// **未设置（-1）⇒ 返回 false**，由调用方回退原版 <c>kingdom.getTaxRateLocal()</c>。
        ///
        /// 【为什么不再回退 UnrestConfig 的 EstateRate\*】那 4 个值是**财富税**口径
        /// （<c>DataCollector.ApplyWealthTax</c> 按它征"超额财富"），默认 0.05/0.08/0.15/0.20；
        /// 拿它当本地税率会让城库税入从原版 50% 掉到 8~20%（−60%~−84%），
        /// 且 AI 城永远停在低位、连带压低 F5 进贡基数与 F4 城主工资。
        /// 回退原版值则"只有玩家亲手动过滑条的城才偏离原版"，AI/未触碰的城逐字不变。
        /// </summary>
        private static bool TryResolveRate(CityEconomyData data, int estate, out float rate)
        {
            rate = 0f;
            if (data == null) return false;

            float stored = StoredRate(data, estate);
            if (!(stored >= 0f)) return false;      // 未设置 / NaN ⇒ 交给调用方走原版税率
            rate = ClampTaxRate(stored);
            return true;
        }

        /// <summary>按下标取逐城已存值（未设置返回 <see cref="TaxRateUnset"/>）。</summary>
        private static float StoredRate(CityEconomyData data, int estate)
        {
            switch (Estates.EstateProfile.SetOf(estate))
            {
                case Estates.EstateSet.Noble: return data.TaxRateNoble;
                case Estates.EstateSet.Soldier: return data.TaxRateSoldier;
                case Estates.EstateSet.Merchant: return data.TaxRateBurgher;
                case Estates.EstateSet.Peasant:
                default: return data.TaxRateCommoner;
            }
        }
    }
}
