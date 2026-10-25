using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Market;
using EconomyMod.Services;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyMod.UI
{
    /// <summary>面板文本行的语义色（各窗口自行映射到 UIStyles 常量）。</summary>
    internal enum PanelLineTone { Primary, Info, Gold, Muted, Warn, Danger, Positive }

    /// <summary>
    /// 一段"渲染好的文本行"：字符串 + 语义色 + 是否段落标题。
    /// 存在的意义 —— **数据与排版只写一遍**：城市侧面板与王国侧面板是两块不同的窗口，
    /// 但表里的数字与文案必须完全一致，所以口径计算全部落在本类，窗口只负责把行变成 GameObject。
    /// </summary>
    internal sealed class PanelText
    {
        internal readonly List<string> Lines = new List<string>(48);
        internal readonly List<PanelLineTone> Tones = new List<PanelLineTone>(48);
        internal readonly List<bool> Heads = new List<bool>(48);

        internal void Clear() { Lines.Clear(); Tones.Clear(); Heads.Clear(); }
        internal int Count => Lines.Count;

        /// <summary>段落标题（金色）。</summary>
        internal void Head(string text) { Lines.Add(text); Tones.Add(PanelLineTone.Gold); Heads.Add(true); }

        internal void Row(string text, PanelLineTone tone) { Lines.Add(text); Tones.Add(tone); Heads.Add(false); }

        internal void Row(string text) { Row(text, PanelLineTone.Primary); }

        internal void Divider() { Lines.Add(""); Tones.Add(PanelLineTone.Muted); Heads.Add(false); }
    }

    /// <summary>
    /// 【§6.1/§6.3】城市与王国面板的**唯一文案+口径来源**（只读）。
    ///
    /// 三条纪律：
    ///   1. 只读：本类不写任何游戏状态，也不碰原版窗口（不打补丁、不取原版窗口对象）；
    ///   2. 同源：城市页与城市侧面板都调用本类 ⇒ 两个窗口上的数字永远一致；
    ///   3. 有上限：市场表行数受 <see cref="MarketBoard.MaxRows"/>（24）约束，按需求降序。
    ///
    /// 全部键都在 6 个语言文件里（门禁 Test-LocalizationCoverage + Test-CityPanel 断言）。
    /// </summary>
    internal static class CityPanelKit
    {
        /// <summary>市场表缓冲（本类私有；每次构建重建，不跨调用持有 ⇒ 不存在"遍历中被覆盖"）。</summary>
        private static readonly List<SpecialtyQuote> _rows = new List<SpecialtyQuote>(MarketBoard.MaxRows);

        /// <summary>市场表行数上限（面板上"上限 N 行·按需求降序"那句用）。</summary>
        internal static int MarketMaxRows => MarketBoard.MaxRows;

        /// <summary>市场表列定义（静态缓存：列结构不变，避免每次刷新重复分配）。</summary>
        internal static readonly TableColumn[] MarketColumnsCache = TableKit.MarketColumns();

        /// <summary>法典效果表列定义（效果 / 幅度）。</summary>
        internal static readonly TableColumn[] EffectColumnsCache = TableKit.EffectColumns();

        /// <summary>语义色 → 配色常量（城市页与城市侧面板共用，保证两处同色）。</summary>
        internal static Color ColorOf(PanelLineTone tone)
        {
            switch (tone)
            {
                case PanelLineTone.Gold: return UIStyles.Gold;
                case PanelLineTone.Info: return UIStyles.Info;
                case PanelLineTone.Muted: return UIStyles.TextMuted;
                case PanelLineTone.Warn: return UIStyles.Warning;
                case PanelLineTone.Danger: return UIStyles.Danger;
                case PanelLineTone.Positive: return UIStyles.Positive;
                default: return UIStyles.TextPrimary;
            }
        }

        /// <summary>
        /// 帝盒四商品的显示顺序与文案键。**顺序必须与帝盒 `MarketSystem.Goods` 一致**：
        /// 已核实其源码 `public static readonly Good[] Goods = { Good.Food, Good.Wood, Good.Stone, Good.Metal };`
        /// ⇒ index 0..3 = 食物 / 木材 / 石头 / 金属（CompatMetrics.TryMarketSlot 用的就是这个下标）。
        /// </summary>
        private static readonly string[] EcGoodKeys =
        {
            "market_good_food", "market_good_wood", "market_good_stone", "market_good_metal"
        };

        /// <summary>
        /// 【兼容模式 · 2026-10-23】帝盒市场区块：**它那四商品**（食物/木材/石头/金属）× 库存 / 容量 / 价格。
        ///
        /// 为什么整块另起：帝盒的市场只有 4 种商品（`MarketSystem.Goods`，已核实其源码），帝国级流通由它的
        /// `Settle` 结算；我们那 24 种是另一套模型，两者不同源、也不能相加。用户口径「帝盒有的我们让位，
        /// 只保留显示层」⇒ 兼容模式下把**它的**行情补进来，我们自己那张表保留但另行标注。
        ///
        /// 纪律：
        ///   · 逐行走 <see cref="Core.Compat.CompatMetrics.TryMarketSlot"/>（反射、逐项 fail-soft）；
        ///   · **拿不到就整块不显示**——一行都取不到时连标题都不出，绝不写 0 冒充数据；
        ///   · 未开兼容时本方法一行都不执行 ⇒ 面板与本改动前完全一致。
        /// </summary>
        internal static void BuildEcMarket(City city, PanelText into)
        {
            if (into == null || city == null) return;
            if (!Core.Compat.CompatMode.Active) return;
            try
            {
                int n = Core.Compat.CompatMetrics.MarketGoodCount;
                if (n <= 0) return;
                // 它的商品数通常就是 4；万一它以后加商品，我们没有对应文案 ⇒ 只画已知的这几种（不猜名字）
                if (n > EcGoodKeys.Length) n = EcGoodKeys.Length;

                // 先探一轮：一行都取不到 ⇒ 整块不显示（不是显示 0）
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    int probeStock, probeCap;
                    float probePrice;
                    if (Core.Compat.CompatMetrics.TryMarketSlot(city, i, out probeStock, out probeCap, out probePrice)) { any = true; break; }
                }
                if (!any) return;

                into.Head(UIHelpers.L("market_ec_head"));
                for (int i = 0; i < n; i++)
                {
                    int stock, cap;
                    float price;
                    // 逐项 fail-soft：这一行取不到就跳过这一行（不写 0）
                    if (!Core.Compat.CompatMetrics.TryMarketSlot(city, i, out stock, out cap, out price)) continue;
                    into.Row(UIHelpers.Lf("market_ec_row", UIHelpers.L(EcGoodKeys[i]), stock, cap, price.ToString("F2")),
                        PanelLineTone.Info);
                }
                // 【2026-10-23 用户口径修正】原来这里还有一行 `market_ours_note`「本模组口径，帝盒无对应」——
                // 兼容模式下我们那张 24 行表**整块不画**了（见 BuildLocalQuote / 两块侧面板的市场段），
                // 所以不需要分界标注，那行字已删。键值仍留在六语文件里（旧存档/旧面板不受影响）。
            }
            catch (System.Exception) { }
        }

        /// <summary>本地行情：食物（需求/供给/库存/满足率/市价）+ 本城特产（库存/年产/王国价）。</summary>
        internal static void BuildLocalQuote(City city, long kingdomId, PanelText into)
        {
            if (into == null || city == null) return;

            // 【兼容模式 · 2026-10-23】帝盒有的市场让位：先画**它的**四商品区块（拿不到整块不显示），
            // 再决定要不要画我们自己的行情。未开兼容 ⇒ 本行不成立，行为不变。
            int ecBefore = into.Count;
            if (Core.Compat.CompatMode.Active) BuildEcMarket(city, into);

            // 【2026-10-23 用户口径修正 ·「兼容模式无市场」】兼容模式下**我们这套行情整块不画**：
            // 帝盒接管仓库与流通后，本地行情/特产/24 行表只剩引擎禁用后的死数据（需求 1 / 供给 0 / 满足 0%），
            // 用户明确不要。这里只留帝盒那一块；一块都没取到 ⇒ 只留**一行** muted 说明（market_ec_unavailable），
            // **绝不回退**去画我们那张死表。未开兼容时下面这段不执行 ⇒ 输出与改动前逐字相同
            // （门禁 tools/Test-CompatMode.ps1 6f 逐条断言 + 变异钉住）。
            if (Core.Compat.CompatMode.Active)
            {
                if (into.Count == ecBefore) into.Row(UIHelpers.L("market_ec_unavailable"), PanelLineTone.Muted);
                // 【A5 · 2026-10-23】特产同样是死值：帝盒**没有特产概念**（其 822 个 .cs 内 grep `特产` 0 命中，
                // 见 docs/分析-帝盒EmpireCraft经济系统.md §4.4），我们的生产/流通已让位 ⇒ 库存/年产/王国价
                // 会永远停在切换那一年的数。所以不画那三个数（更不写 0），只留一行说明，
                // 免得玩家以为"特产被吞了"。（二选一里选了「给一行文案」：整块静默消失更难解释。）
                into.Row(UIHelpers.L("specialty_compat_na"), PanelLineTone.Muted);
                return;
            }

            var q = MarketBoard.CityMarket(city);
            if (q.Price <= 0f && q.Demand <= 0f)
            {
                into.Row(UIHelpers.L("cabinet_city_food_na"), PanelLineTone.Muted);
            }
            else
            {
                into.Row(UIHelpers.Lf("cabinet_city_food",
                        q.Demand.ToString("F0"), q.Supply.ToString("F0"), q.FoodStock,
                        (q.MeetRate * 100f).ToString("F0"), q.Price.ToString("F2")),
                    q.MeetRate < 0.5f ? PanelLineTone.Warn : PanelLineTone.Primary);
            }

            string specId = null;
            int stock = 0;
            try
            {
                specId = Core.Data.CityEconomy.GetSpecialty(city);
                stock = Core.Data.CityEconomy.Of(city).SpecialtyStock;
            }
            catch (System.Exception) { }

            var def = SpecialtyCatalog.Lookup(specId);
            if (def == null)
            {
                into.Row(UIHelpers.L("cabinet_city_spec_none"), PanelLineTone.Muted);
                return;
            }

            int yearly = 0;
            try
            {
                float control = Core.Control.ControlEngine.ControlOf(city);
                int pop = city.units != null ? city.units.Count : 0;
                yearly = SpecialtyCatalog.OutputOf(def, pop, control);
            }
            catch (System.Exception) { }

            int price = MarketBoard.PriceOf(kingdomId, def.Id);
            if (price <= 0) price = def.BasePrice;

            string name = UIHelpers.L(def.NameKey);
            if (def.IsProcessed && def.InputResources.Length > 0)
            {
                var parts = new List<string>(def.InputResources.Length);
                for (int i = 0; i < def.InputResources.Length && i < def.InputAmounts.Length; i++)
                    parts.Add(UIHelpers.Lf("cabinet_city_spec_input", def.InputResources[i], def.InputAmounts[i]));
                into.Row(UIHelpers.Lf("cabinet_city_spec_proc", name, def.Id, stock, yearly, price,
                    string.Join("＋", parts.ToArray())), PanelLineTone.Positive);
            }
            else
            {
                into.Row(UIHelpers.Lf("cabinet_city_spec", name, def.Id, stock, yearly, price), PanelLineTone.Positive);
            }
        }

        /// <summary>
        /// 【2026-10-16 表格化】市场表数据源：只产出**单元格数组**，由面板交给 <see cref="TableKit"/> 画成真表格。
        /// 为什么改：原来是 `商品｜需求城｜库存…` 拼成一行，游戏字体是比例字体 ⇒ 列必然错位（实机截图已证）。
        /// 口径不变：上限 24 行、需求降序、逐商品一行。
        /// </summary>
        internal static int FillMarketRows(long kingdomId, List<string[]> into)
        {
            if (into == null) return 0;

            // 【兼容模式 · 2026-10-23】帝盒接管仓库/流通，我们这张 24 行表只剩死数据（需求 1 / 供给 0 / 满足 0%）。
            // 这里**不产出行**（两块侧面板的市场段已各自整块隐藏，这里是第二道闸：任何别的调用方也拿不到死数据）。
            // 未开兼容 ⇒ 本行不成立，输出与改动前逐字相同（门禁 tools/Test-CompatMode.ps1 6f 断言 + 变异钉住）。
            if (Core.Compat.CompatMode.Active) { into.Clear(); return 0; }
            into.Clear();
            MarketBoard.KingdomBoard(kingdomId, _rows);
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                float meet = r.DemandCities <= 0 ? 1f : (float)r.SupplyCities / r.DemandCities;
                if (meet > 1f) meet = 1f;
                into.Add(new[]
                {
                    UIHelpers.L(r.NameKey),
                    r.DemandCities.ToString(),
                    r.SupplyCities.ToString(),
                    r.KingdomStock.ToString(),
                    (meet * 100f).ToString("F0") + "%",
                    r.Price.ToString()
                });
            }
            return into.Count;
        }

        /// <summary>市场表第 i 行的语义底色（满足率不足 50% 泛红；否则交给表格斑马纹）。</summary>
        internal static Color? MarketRowTint(int index)
        {
            if (index < 0 || index >= _rows.Count) return null;
            var r = _rows[index];
            float meet = r.DemandCities <= 0 ? 1f : (float)r.SupplyCities / r.DemandCities;
            return meet < 0.5f ? TableKit.WarnBg : (Color?)null;
        }

        /// <summary>控制力 / 税基 / 财富（市场价值口径）。</summary>
        internal static void BuildControlWealth(City city, PanelText into)
        {
            if (into == null) return;
            var es = MarketBoard.CityEstates(city);

            // 【兼容模式 · 2026-10-23】帝盒有等价物 ⇒ 这三个数换成**它自己的**（用户原话「这些数值换成帝盒自带的」）：
            //   控制力 ← `AdministrativeControlSystem.Get(city)`（0~1，同一份它用来上色的值）；
            //   税基   ← `CityPopulationData.last_income`（它的**年化收入**，不是我们那套人口×容量）；
            //   财富   ← `CityExtension.GetTreasuryBalance(city)`（它的**城市金库**，不是原版 gold）。
            // ⚠️ 闸门刻意写成短路式 `ec && Try…(…)`：`CompatMode.Active` 为假时**一次反射都不发起**，
            //   未开兼容的输出与改动前逐字相同（门禁 tools/Test-CompatMode.ps1 6e 逐条断言这几个短路点）。
            bool ec = Core.Compat.CompatMode.Active && city != null;
            float ecControl = 0f;
            bool hasEcControl = ec && Core.Compat.CompatMetrics.TryCityControl(city, out ecControl);
            long ecIncome = 0L;
            bool hasEcIncome = ec && Core.Compat.CompatMetrics.TryCityIncome(city, out ecIncome);
            long ecTreasury = 0L;
            bool hasEcTreasury = ec && Core.Compat.CompatMetrics.TryCityTreasury(city, out ecTreasury);

            if (ec)
            {
                // 控制力拿不到 ⇒ **整行不出现**（绝不写 0%：0% 与「读不到」是两件事）
                if (hasEcControl)
                    into.Row(UIHelpers.Lf("cabinet_city_control", (ecControl * 100f).ToString("F0")),
                        ecControl < 0.5f ? PanelLineTone.Warn : PanelLineTone.Primary);
                // 税基/财富：任一拿不到 ⇒ 该值显示「—」（不写 0 冒充数据）
                into.Row(UIHelpers.Lf("cabinet_city_tax_wealth_ec",
                    hasEcIncome ? UIHelpers.FormatCompact(ecIncome) : UIHelpers.L("compat_value_na"),
                    hasEcTreasury ? UIHelpers.FormatCompact(ecTreasury) : UIHelpers.L("compat_value_na")), PanelLineTone.Info);
            }
            else
            {
                into.Row(UIHelpers.Lf("cabinet_city_control", (es.Control * 100f).ToString("F0")),
                    es.Control < 0.5f ? PanelLineTone.Warn : PanelLineTone.Primary);
                into.Row(UIHelpers.Lf("cabinet_city_tax_wealth",
                    UIHelpers.FormatCompact(es.TaxBase), UIHelpers.FormatCompact(es.Wealth)), PanelLineTone.Info);
            }

            // 【道路连接 ③】通/不通 + **谁在负责铺路**（让玩家知道"为什么有路/为什么还没路"）。
            //   2.3.1 起检测结果**决定行为**：装了/启用 Frontiers ⇒ 由它铺（我们一条 tile 都不碰）；
            //   没检测到 ⇒ 由本模组的 RoadBuilder 兜底铺（照抄 Frontiers 的 Roads）。
            //   文案必须跟着这个分叉走，否则玩家会看到"不通（原版/他模组）"而以为没人管。
            try
            {
                bool roadOk = Core.Control.RoadLink.HasRoadToCapital(city);
                into.Row(UIHelpers.Lf("cabinet_city_road",
                        UIHelpers.L(roadOk ? "cabinet_city_road_yes" : "cabinet_city_road_no"),
                        UIHelpers.L(Core.Control.RoadLink.FrontiersDetected
                            ? "cabinet_city_road_by_frontiers" : "cabinet_city_road_by_us")),
                    roadOk ? PanelLineTone.Primary : PanelLineTone.Muted);
            }
            catch (System.Exception) { }
        }

        /// <summary>4 阶层人口与份额。</summary>
        internal static void BuildEstates(City city, PanelText into)
        {
            if (into == null) return;

            // 【兼容模式 · 2026-10-23】帝盒把人口**虚拟化** ⇒ 我们的 4 阶层（只数实体小人）在无小人模式下全是 0。
            // 换成它自己的 12 阶层聚合（并桶规则与理由写在 Core/Compat/CompatMetrics.TryCityClassBuckets 的注释里）：
            //   合计 ← `CityPopulationSystem.GetTotal(city)`（**含虚拟人口**，就是帝盒界面上那个数）；
            //   四行 ← `CityExtraData.population.groups` 的 `social_class`/`size` 聚合，
            //          百分比按四桶之和算（不是按 GetTotal：虚拟人口里可能有我们没归桶的部分，分母要自洽）。
            // ⚠️ 拿不到 `groups` ⇒ **整块落回今天的输出**（不报错、不写 0）；未开兼容时这段一次都不执行。
            bool ec = Core.Compat.CompatMode.Active && city != null;
            float ecNoble = 0f, ecSoldier = 0f, ecCitizen = 0f, ecCommon = 0f;
            bool hasEcBuckets = ec && Core.Compat.CompatMetrics.TryCityClassBuckets(city, out ecNoble, out ecSoldier, out ecCitizen, out ecCommon);
            float ecPop = 0f;
            bool hasEcPop = ec && Core.Compat.CompatMetrics.TryCityPopulation(city, out ecPop);
            if (hasEcBuckets)
            {
                float sum = ecNoble + ecSoldier + ecCitizen + ecCommon;
                // `GetTotal` 本身 = Σ `groups.size`（同源，见 docs/分析-帝盒EmpireCraft经济系统.md §4.5）
                // ⇒ 合计那次调用拿不到时用它自己的四桶之和，仍然是它的数，不写 0。
                float total = hasEcPop && ecPop > 0f ? ecPop : sum;
                into.Row(UIHelpers.Lf("cabinet_city_estates", (int)System.Math.Round(total)), PanelLineTone.Info);
                string[] ecKeys = { "estate_name_noble", "estate_name_soldier", "estate_name_burgher", "estate_name_commoner" };
                float[] ecVals = { ecNoble, ecSoldier, ecCitizen, ecCommon };
                for (int i = 0; i < ecKeys.Length; i++)
                {
                    float v = ecVals[i] > 0f ? ecVals[i] : 0f;
                    int n = (int)System.Math.Round(v);
                    float share = total > 0f ? v / total : 0f;
                    into.Row(UIHelpers.Lf("cabinet_city_estate_row", UIHelpers.L(ecKeys[i]), n, (share * 100f).ToString("F0")),
                        n > 0 ? PanelLineTone.Primary : PanelLineTone.Muted);
                }
                return;
            }

            var q = MarketBoard.CityEstates(city);
            into.Row(UIHelpers.Lf("cabinet_city_estates", q.TotalPop), PanelLineTone.Info);
            string[] keys = { "estate_name_noble", "estate_name_soldier", "estate_name_burgher", "estate_name_commoner" };
            for (int i = 0; i < keys.Length; i++)
            {
                int n = 0;
                if (q.Pop != null && i < q.Pop.Length) n = q.Pop[i] > 0 ? q.Pop[i] : 0;
                float share = q.TotalPop > 0 ? (float)n / q.TotalPop : 0f;
                into.Row(UIHelpers.Lf("cabinet_city_estate_row", UIHelpers.L(keys[i]), n, (share * 100f).ToString("F0")),
                    n > 0 ? PanelLineTone.Primary : PanelLineTone.Muted);
            }
        }

        /// <summary>社会震荡行（0=安定；1=累积；2=暴动；3=街头起义）。</summary>
        internal static void BuildUnrest(long kingdomId, PanelText into)
        {
            if (into == null) return;
            int state = 0, years = 0;
            try
            {
                if (kingdomId != 0) state = UnrestEngine.GetState(kingdomId, out years);
            }
            catch (System.Exception) { }

            if (state == 0)
            {
                into.Row(UIHelpers.L("cabinet_city_unrest_none"), PanelLineTone.Positive);
                return;
            }
            // 【2026-10-18】去掉 state == 3（街头起义）分支：该路径 2026-10-16 已按用户指令删除，
            // GetState 不会再返回 3。现在只有 2=已叛乱 / 1=累积中。
            string key = state == 2 ? "cabinet_city_unrest_active"
                : "cabinet_city_unrest_accum";
            PanelLineTone tone = state == 2 ? PanelLineTone.Danger : PanelLineTone.Warn;
            into.Row(UIHelpers.Lf("cabinet_city_unrest", UIHelpers.L(key), years), tone);
        }

        // ============================================================================
        //  王国面板（§用户要求：打开原版国家面板时出现，而不是并入内阁）
        // ============================================================================

        /// <summary>金库 / 本期收支 / 经济总量（人员数据来自年度快照）。</summary>
        /// <summary>面板用的军队缓冲（本类私有；每次构建重建）。</summary>
        private static readonly List<Army> _armies = new List<Army>(16);

        /// <summary>
        /// 【2026-10-18】驻军段落：本城军队的**编号 + 军队名（城市+军）+ 兵力构成 + 队长**。
        /// 只读：编号来自 <see cref="Core.Military.ArmyRegistry"/>（每年重算），本方法不写任何状态。
        /// </summary>
        /// <summary>【2026-10-26 用户要求 B1】王国侧栏：外交大修的政治体检（政体 / 天命 / 宗主或附庸数 / 国库）。
        /// 只在 S2（DujActive）出；每行独立 fail-soft，读不到就跳过那一行，不整块消失、不抛异常。</summary>
        internal static void BuildDujPolitics(long pKingdomId, PanelText into)
        {
            if (into == null) return;
            if (!Core.Compat.CompatMode.DujActive) return;
            Kingdom k = null;
            try { k = GameHelpers.FindKingdom(pKingdomId); } catch (System.Exception) { }
            if (k == null || k.data == null) return;

            into.Head(UIHelpers.L("duj_panel_hdr"));

            int form;
            bool republic;
            if (Core.Compat.DujMetrics.TryGovernment(k, out form, out republic))
            {
                into.Row(UIHelpers.Lf("duj_gov", UIHelpers.L(republic ? "duj_gov_republic" : "duj_gov_monarchy")),
                    PanelLineTone.Info);
            }

            int phase;
            float mandate;
            int damage;
            if (Core.Compat.DujMetrics.TryCycle(k, out phase, out mandate, out damage))
            {
                into.Row(UIHelpers.Lf("duj_mandate", (int)mandate, damage),
                    damage > 0 ? PanelLineTone.Positive : (damage < 0 ? PanelLineTone.Warn : PanelLineTone.Info));
            }

            Kingdom lord;
            bool hasVassals;
            Kingdom root;
            if (Core.Compat.DujMetrics.TryVassalOf(k, out lord, out hasVassals, out root))
            {
                if (lord != null && lord.data != null)
                    into.Row(UIHelpers.Lf("duj_overlord", GameHelpers.SafeKingdomName(lord)), PanelLineTone.Muted);
                else if (hasVassals)
                {
                    int count;
                    if (Core.Compat.DujMetrics.TryVassalCount(k, out count))
                        into.Row(UIHelpers.Lf("duj_vassals", count), PanelLineTone.Muted);
                }
            }

            int treasury;
            if (Core.Compat.DujMetrics.TryTreasury(k, out treasury))
                into.Row(UIHelpers.Lf("duj_treasury", treasury), PanelLineTone.Primary);
        }

        /// <summary>【2026-10-26 用户要求 B1】城市面板：城市归心 + 去年上缴（都来自外交大修）。</summary>
        internal static void BuildDujCity(City pCity, PanelText into)
        {
            if (into == null || pCity == null) return;
            if (!Core.Compat.CompatMode.DujActive) return;

            int loyalty;
            if (Core.Compat.DujMetrics.TryCityLoyalty(pCity, out loyalty))
                into.Row(UIHelpers.Lf("duj_loyalty", loyalty),
                    loyalty >= 85 ? PanelLineTone.Positive : PanelLineTone.Warn);

            int lastTax;
            if (Core.Compat.DujMetrics.TryCityLedgerLastYear(pCity, out lastTax))
                into.Row(UIHelpers.Lf("duj_last_tax", lastTax), PanelLineTone.Muted);
        }
        internal static void BuildArmies(City city, PanelText into)
        {
            if (into == null || city == null || city.data == null) return;
            if (!Core.Military.ArmyRegistry.Enabled()) return;
            try
            {
                into.Divider();
                into.Head(UIHelpers.L("panel_army_head"));
                _armies.Clear();
                Core.Military.ArmyRegistry.CollectCity(city.data.id, _armies);
                if (_armies.Count == 0)
                {
                    into.Row(UIHelpers.L("panel_army_none"), PanelLineTone.Muted);
                    return;
                }
                for (int i = 0; i < _armies.Count; i++)
                {
                    var a = _armies[i];
                    string label = Core.Military.ArmyRegistry.LabelOf(a);
                    // 【2026-10-18】按用户口径：显示**数量**（兵力）与**名称**，不是"第 N 军"编号
                    into.Row(UIHelpers.Lf("panel_army_row_fmt", label,
                        Core.Military.ArmyRegistry.StrengthOf(a)), PanelLineTone.Info);
                    into.Row(UIHelpers.Lf("panel_army_detail_fmt",
                        Core.Military.ArmyRegistry.MeleeOf(a),
                        Core.Military.ArmyRegistry.RangeOf(a)), PanelLineTone.Muted);
                    string cap = Core.Military.ArmyRegistry.CaptainOf(a);
                    if (!string.IsNullOrEmpty(cap))
                        into.Row(UIHelpers.Lf("panel_army_captain_fmt", cap), PanelLineTone.Muted);
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>【2026-10-18】本国军队一行：`军队 N 支：第1军 长安军 · 第2军 洛阳军 …`（只读）。</summary>
        internal static void BuildKingdomArmies(long kingdomId, PanelText into)
        {
            if (into == null) return;
            if (!Core.Military.ArmyRegistry.Enabled()) return;
            try
            {
                _armies.Clear();
                Core.Military.ArmyRegistry.CollectKingdom(kingdomId, _armies);
                if (_armies.Count == 0)
                {
                    into.Row(UIHelpers.L("kingdom_army_none"), PanelLineTone.Muted);
                    return;
                }
                var sb = new System.Text.StringBuilder(160);
                int shown = _armies.Count < 6 ? _armies.Count : 6;
                int totalTroops = 0;
                for (int i = 0; i < _armies.Count; i++) totalTroops += Core.Military.ArmyRegistry.StrengthOf(_armies[i]);
                for (int i = 0; i < shown; i++)
                {
                    if (i > 0) sb.Append(" · ");
                    sb.Append(UIHelpers.Lf("army_label_fmt",
                        Core.Military.ArmyRegistry.LabelOf(_armies[i]),
                        Core.Military.ArmyRegistry.StrengthOf(_armies[i])));
                }
                if (_armies.Count > shown) sb.Append(" …");
                into.Row(UIHelpers.Lf("kingdom_army_fmt", _armies.Count, totalTroops, sb.ToString()), PanelLineTone.Info);
            }
            catch (System.Exception) { }
        }

        internal static void BuildKingdomSummary(long kingdomId, PanelText into)
        {
            if (into == null) return;
            try
            {
                // 【兼容模式 · 2026-10-23】帝盒启用时我们的国库让位（NationEngine.Treasury 恒 0）⇒ 显示**该王国**的帝盒金库余额。
            long _tre = NationEngine.Treasury;
            try
            {
                if (Core.Compat.CompatMode.Active)
                {
                    var _k = GameHelpers.FindKingdom(kingdomId);
                    long _ec;
                    if (_k != null && Core.Compat.CompatMetrics.TryKingdomTreasury(_k, out _ec)) _tre = _ec;
                    // 【2026-10-23 实测】帝国级国家的钱挂在帝国账本（Empire.CurrentMoney）而不是王国 extra data 上，
                    //   王国金库读到 0 时回落到帝国金库，避免帝国面板永远显示 0。
                    if (_tre <= 0L && _k != null)
                    {
                        string _en; long _em; int _mem;
                        if (Core.Compat.CompatMetrics.TryKingdomEmpire(_k, out _en, out _em, out _mem) && _em > 0L) _tre = _em;
                    }
                }
            }
            catch (System.Exception) { }
            into.Row(UIHelpers.Lf("cabinet_treasury", NationEngine.FormatGold(_tre)), PanelLineTone.Gold);
                into.Row(UIHelpers.Lf("cabinet_flow",
                    NationEngine.FormatGold(NationEngine.LastIncome),
                    NationEngine.FormatGold(NationEngine.LastExpense)), PanelLineTone.Muted);
            }
            catch (System.Exception) { }

            try
            {
                EconomyMod.Models.KingdomStats ks;
                if (EconomyEngine.KingdomStats.TryGetValue(kingdomId, out ks) && ks != null)
                {
                    into.Row(UIHelpers.Lf("cabinet_kingdom_econ",
                        UIHelpers.FormatCompact(ks.GDP), ks.Population,
                        ks.AvgWealth.ToString("F1"), ks.GiniCoefficient.ToString("F3")), PanelLineTone.Info);
                }
                else
                {
                    into.Row(UIHelpers.L("cabinet_kingdom_econ_na"), PanelLineTone.Muted);
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>总规划：法典路线 + 法律/国策启用数 + 聚合效果 + 持续政策档位。</summary>
        internal static void BuildKingdomPlan(long kingdomId, PanelText into)
        {
            if (into == null) return;

            try
            {
                int style = LawEngine.GetStyle(kingdomId);
                if (style >= 0 && style < LawEngine.StyleKeys.Length)
                    into.Row(UIHelpers.Lf("cabinet_kingdom_style", UIHelpers.L(LawEngine.StyleKeys[style])), PanelLineTone.Info);

                int lawsOn = 0;
                for (int i = 0; i < LawEngine.LawKeys.Length; i++)
                    if (LawEngine.GetLawLevel(kingdomId, LawEngine.LawKeys[i]) > 0) lawsOn++;
                int polsOn = 0;
                for (int i = 0; i < LawEngine.PolicyKeys.Length; i++)
                    if (LawEngine.GetPolicyLevel(kingdomId, LawEngine.PolicyKeys[i]) > 0) polsOn++;
                into.Row(UIHelpers.Lf("cabinet_kingdom_lawsum", lawsOn, LawEngine.LawKeys.Length), PanelLineTone.Primary);
                into.Row(UIHelpers.Lf("cabinet_kingdom_polsum", polsOn, LawEngine.PolicyKeys.Length), PanelLineTone.Primary);

                // 【2026-10-16 表格化】法典效果清单不再拼进文本行（原来 3 项用「｜」拼一行，列对不齐），
                // 改由调用方取 FillLawEffectCells 的数据画成「效果 / 幅度」两列表格，见面板与内阁法典页。

                into.Row(UIHelpers.L("cabinet_kingdom_tiers"), PanelLineTone.Muted);
                for (int kind = 0; kind < NationEngine.PolicyKindCount; kind++)
                {
                    var pk = (NationEngine.PolicyKind)kind;
                    int tier = NationEngine.GetPolicyTier(pk);
                    into.Row(UIHelpers.Lf("cabinet_kingdom_pol_row", NationEngine.PolicyName(pk),
                            tier >= 0 ? UIHelpers.Lf("cabinet_policy_active_short", tier + 1) : UIHelpers.L("cabinet_kingdom_pol_off")),
                        tier >= 0 ? PanelLineTone.Positive : PanelLineTone.Muted);
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 【2026-10-16 表格化】法典聚合乘数 → **两列表格数据**（效果 / 幅度）。
        /// 口径与内阁法典页完全同一份（都读 <see cref="LawEngine.GetMods"/>），只是不再拼成一行文本。
        /// 返回行数；返回 0 表示没有任何偏离中性的条目（调用方显示 cabinet_law_effect_none）。
        /// </summary>
        internal static int FillLawEffectCells(long kingdomId, List<string[]> into)
        {
            if (into == null) return 0;
            into.Clear();
            try
            {
                var m = LawEngine.GetMods(kingdomId);
                System.Action<string, float> addPct = (key, v) =>
                {
                    if (System.Math.Abs(v - 1f) > 0.0001f)
                        into.Add(new[]
                        {
                            UIHelpers.L(key),
                            (v > 1f ? "+" : "-") + (System.Math.Abs(v - 1f) * 100f).ToString("F1") + "%"
                        });
                };
                System.Action<string, float> addRaw = (key, v) =>
                {
                    if (System.Math.Abs(v) > 0.0001f)
                        into.Add(new[] { UIHelpers.L(key), (v > 0f ? "+" : "-") + System.Math.Abs(v).ToString("F2") });
                };
                addPct("law_eff_production", m.Productivity);
                addPct("law_eff_tax", m.TaxRate);
                addPct("law_eff_price", m.Price);
                addPct("law_eff_consume", m.Consumer);
                addPct("law_eff_disaster", m.DisasterResist);
                addPct("law_eff_build", m.BuildCost);
                addPct("law_eff_wage", m.Wage);
                addPct("law_eff_unrest", m.UnrestAccum);
                addPct("law_eff_happy", m.Happiness);
                addPct("law_eff_birth", m.Birth);
                addRaw("law_eff_gini", m.GiniShift);
                if (System.Math.Abs(m.Military) > 0.0001f)
                    into.Add(new[] { UIHelpers.L("law_eff_military"), (m.Military > 0f ? "+" : "-") + System.Math.Abs(m.Military).ToString("F1") });
            }
            catch (System.Exception) { }
            return into.Count;
        }

        /// <summary>政绩大事记（与内阁财政页同一份数据源）。</summary>
        internal static void BuildRecords(PanelText into, int count = 8)
        {
            if (into == null) return;
            try
            {
                var records = NationEngine.GetRecentRecords(count);
                if (records == null || records.Count == 0)
                {
                    into.Row(UIHelpers.L("cabinet_no_records"), PanelLineTone.Muted);
                    return;
                }
                for (int i = 0; i < records.Count; i++)
                {
                    var r = records[i];
                    string text = r.Closed
                        ? UIHelpers.Lf("cabinet_record_row", r.Year, UIHelpers.L(r.Key),
                            NationEngine.FormatGold(r.Amount),
                            r.GiniBefore.ToString("F2"), r.GiniAfter.ToString("F2"),
                            r.AvgBefore.ToString("F0"), r.AvgAfter.ToString("F0"))
                        : UIHelpers.Lf("cabinet_record_open", r.Year, UIHelpers.L(r.Key),
                            NationEngine.FormatGold(r.Amount),
                            r.GiniBefore.ToString("F2"), r.AvgBefore.ToString("F0"));
                    into.Row(text, r.Amount >= 0 ? PanelLineTone.Muted : PanelLineTone.Positive);
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// GDP 折线图卡（与内阁财政页同一实现与数据源：HistoryService 快照 + ChartMeshGraphic）。
        /// 返回卡 GameObject（失败返回 null）；调用方负责把它登记进自己的行列表。
        /// </summary>
        internal static GameObject CreateGdpTrendCard(Transform parent, Font font, float width, float height)
        {
            try
            {
                long mine = NationEngine.NationKingdomId;
                if (mine == 0 || parent == null) return null;
                var snaps = HistoryService.GetRecent(HistoryService.Capacity);   // 300 年窗口（唯一真源）
                if (snaps == null || snaps.Count < 3) return null;

                var values = new float[snaps.Count];
                var phases = new int[snaps.Count];
                int dataPoints = 0;
                for (int i = 0; i < snaps.Count; i++)
                {
                    var sn = snaps[i];
                    phases[i] = sn.Phase;
                    values[i] = float.NaN;
                    if (sn.Kingdoms == null) continue;
                    for (int j = 0; j < sn.Kingdoms.Count; j++)
                    {
                        if (sn.Kingdoms[j].KingdomId != mine) continue;
                        values[i] = sn.Kingdoms[j].GDP;
                        dataPoints++;
                        break;
                    }
                }
                if (dataPoints < 2) return null;

                float vmin = float.MaxValue, vmax = float.MinValue;
                for (int i = 0; i < values.Length; i++)
                {
                    if (float.IsNaN(values[i])) continue;
                    if (values[i] < vmin) vmin = values[i];
                    if (values[i] > vmax) vmax = values[i];
                }
                if (vmax <= vmin) vmax = vmin + 1f;
                float pad = (vmax - vmin) * 0.15f;

                var card = UIComponents.CreateChartCard(parent, width, height);
                if (card == null) return null;
                card.gameObject.name = "NationGdpCard";
                var el = card.GetComponent<LayoutElement>();
                if (el != null) { el.preferredWidth = -1f; el.flexibleWidth = 1f; }

                var meshGo = new GameObject("GdpChartMesh", typeof(RectTransform), typeof(ChartMeshGraphic));
                meshGo.transform.SetParent(card, false);
                var rt = meshGo.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = Vector2.zero;
                rt.offsetMin = new Vector2(10f, 8f);
                rt.offsetMax = new Vector2(-10f, -8f);
                var chart = meshGo.GetComponent<ChartMeshGraphic>();
                chart.raycastTarget = false;
                chart.yAxisWidth = 44f;
                chart.margin = 4f;
                chart.SetChartData(new float[][] { values }, new[] { UIStyles.Gold }, null,
                    phases, 1, vmin - pad, vmax + pad, true, false, 0f, 0f);
                return card.gameObject;
            }
            catch (System.Exception)
            {
                return null;
            }
        }
    }
}
