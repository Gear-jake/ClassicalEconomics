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

        /// <summary>本地行情：食物（需求/供给/库存/满足率/市价）+ 本城特产（库存/年产/王国价）。</summary>
        internal static void BuildLocalQuote(City city, long kingdomId, PanelText into)
        {
            if (into == null || city == null) return;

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

        /// <summary>市场表（王国口径，照「经济重生」形态）：上限 24 行、需求降序、逐商品一行。</summary>
        internal static void BuildMarketBoard(long kingdomId, PanelText into)
        {
            if (into == null) return;

            MarketBoard.KingdomBoard(kingdomId, _rows);
            if (_rows.Count == 0)
            {
                into.Row(UIHelpers.L("cabinet_market_empty"), PanelLineTone.Muted);
                into.Row(UIHelpers.L("cabinet_market_note"), PanelLineTone.Muted);
                return;
            }

            into.Row(UIHelpers.Lf("cabinet_market_hdr", MarketBoard.MaxRows), PanelLineTone.Info);
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                float meet = r.DemandCities <= 0 ? 1f : (float)r.SupplyCities / r.DemandCities;
                if (meet > 1f) meet = 1f;
                into.Row(UIHelpers.Lf("cabinet_market_row",
                        UIHelpers.L(r.NameKey), r.DemandCities, r.SupplyCities, r.KingdomStock,
                        (meet * 100f).ToString("F0"), r.Price),
                    meet < 0.5f ? PanelLineTone.Warn : PanelLineTone.Primary);
            }
            into.Row(UIHelpers.L("cabinet_market_note"), PanelLineTone.Muted);
        }

        /// <summary>控制力 / 税基 / 财富（市场价值口径）。</summary>
        internal static void BuildControlWealth(City city, PanelText into)
        {
            if (into == null) return;
            var es = MarketBoard.CityEstates(city);
            into.Row(UIHelpers.Lf("cabinet_city_control", (es.Control * 100f).ToString("F0")),
                es.Control < 0.5f ? PanelLineTone.Warn : PanelLineTone.Primary);
            into.Row(UIHelpers.Lf("cabinet_city_tax_wealth",
                UIHelpers.FormatCompact(es.TaxBase), UIHelpers.FormatCompact(es.Wealth)), PanelLineTone.Info);
        }

        /// <summary>4 阶层人口与份额。</summary>
        internal static void BuildEstates(City city, PanelText into)
        {
            if (into == null) return;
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
            string key = state == 3 ? "cabinet_city_unrest_uprising"
                : state == 2 ? "cabinet_city_unrest_active"
                : "cabinet_city_unrest_accum";
            PanelLineTone tone = state == 3 ? PanelLineTone.Danger : state == 2 ? PanelLineTone.Danger : PanelLineTone.Warn;
            into.Row(UIHelpers.Lf("cabinet_city_unrest", UIHelpers.L(key), years), tone);
        }

        // ============================================================================
        //  王国面板（§用户要求：打开原版国家面板时出现，而不是并入内阁）
        // ============================================================================

        /// <summary>金库 / 本期收支 / 经济总量（人员数据来自年度快照）。</summary>
        internal static void BuildKingdomSummary(long kingdomId, PanelText into)
        {
            if (into == null) return;
            try
            {
                into.Row(UIHelpers.Lf("cabinet_treasury", NationEngine.FormatGold(NationEngine.Treasury)), PanelLineTone.Gold);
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

                into.Row(UIHelpers.L("cabinet_kingdom_effects"), PanelLineTone.Muted);
                BuildLawEffects(kingdomId, into);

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

        /// <summary>法典聚合乘数（与内阁法典页同一份口径，三列一行）。</summary>
        internal static void BuildLawEffects(long kingdomId, PanelText into)
        {
            if (into == null) return;
            try
            {
                var m = LawEngine.GetMods(kingdomId);
                var parts = new List<string>(12);
                System.Action<string, float> addPct = (key, v) =>
                {
                    if (System.Math.Abs(v - 1f) > 0.0001f)
                        parts.Add(UIHelpers.L(key) + (v > 1f ? " +" : " -") + (System.Math.Abs(v - 1f) * 100f).ToString("F1") + "%");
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
                if (System.Math.Abs(m.GiniShift) > 0.0001f)
                    parts.Add(UIHelpers.L("law_eff_gini") + (m.GiniShift > 0f ? " +" : " -") + System.Math.Abs(m.GiniShift).ToString("F2"));
                if (System.Math.Abs(m.Military) > 0.0001f)
                    parts.Add(UIHelpers.L("law_eff_military") + (m.Military > 0f ? " +" : " -") + System.Math.Abs(m.Military).ToString("F1"));

                if (parts.Count == 0)
                {
                    into.Row(UIHelpers.L("cabinet_law_effect_none"), PanelLineTone.Muted);
                    return;
                }
                for (int i = 0; i < parts.Count; i += 3)
                {
                    int end = System.Math.Min(parts.Count, i + 3);
                    into.Row(string.Join("｜", parts.GetRange(i, end - i).ToArray()), PanelLineTone.Info);
                }
            }
            catch (System.Exception) { }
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
                var snaps = HistoryService.GetRecent(40);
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
