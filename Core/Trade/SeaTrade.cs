using System;
using System.Collections.Generic;
using UnityEngine;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;

namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【M2 航海贸易 v2】跨王国航线 + 港口分级 + 航海法案。
    ///
    /// 与 v1 的差别：
    ///   · 航线不再等于「本国港口数」，而是**每座港口城各自找一条最优对外航线**（跨王国）；
    ///   · 可达性用原版 <c>TileIsland.reachableByCityFrom</c>（无需寻路）；
    ///   · 打分 = 基础分 − 距离 + 特产互补 + 同盟加分 − 交战国扣分（禁运）；
    ///   · 港口分级：只有渔港=1，有正港=2，两港以上=3；等级决定该城收益系数；
    ///   · 航海法案（政策位）：本国有该法案 ⇒ 收益 +20%，但陆商（Caravan）收益 −10%；
    ///   · 存档：<c>rb_seatrade_policy</c>（位掩码）—— 纯追加键。
    /// 收益仍只走 LedgerTransfer(Player → Kingdom, FlowKind.SeaTrade)。
    /// </summary>
    internal static class SeaTrade
    {
        internal const string ModuleKey = "seatrade";
        // 字面量只在 SaveSchema 里出现（门禁 rb-literal-outside-SaveSchema）
        internal static string PolicyKey { get { return SaveSchema.SeaTradePolicy; } }
        internal const int PolicyNavigationAct = 1;   // bit0 航海法案
        internal const int PolicyEmbargo = 2;         // bit1 禁运：与交战国/贸易战对象断航

        private sealed class Route
        {
            internal long ToKingdomId;
            internal long ToCityId;
            internal int Income;
            internal bool Risky;
        }

        private static readonly Dictionary<long, List<Route>> _routes = new Dictionary<long, List<Route>>(64);
        private static readonly List<City> _ports = new List<City>(256);

        /// <summary>本年风暴/海盗命中次数（诊断与面板展示）。</summary>
        internal static int StormHits;
        internal static int PirateHits;

        internal static bool Enabled
        {
            get
            {
                var cfg = UnrestConfig.Instance;
                return cfg != null && cfg.SeaTradeEnabled && cfg.EconReworkEnabled;
            }
        }

        // ===== 政策 =====

        internal static int PolicyOf(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return 0;
                long v;
                k.data.get(PolicyKey, out v);
                return (int)(v > 0L ? v : 0L);
            }
            catch (Exception) { return 0; }
        }

        internal static bool HasPolicy(Kingdom k, int bit)
        {
            return (PolicyOf(k) & bit) != 0;
        }

        internal static void TogglePolicy(Kingdom k, int bit)
        {
            try
            {
                if (k == null || k.data == null) return;
                int cur = PolicyOf(k);
                k.data.set(PolicyKey, (cur & bit) != 0 ? (long)(cur & ~bit) : (long)(cur | bit));
            }
            catch (Exception) { }
        }

        // ===== 港口 =====

        internal static int PortsOf(Kingdom k)
        {
            int n = 0;
            try
            {
                if (k == null || k.cities == null) return 0;
                for (int i = 0; i < k.cities.Count; i++) if (PortLevel(k.cities[i]) > 0) n++;
            }
            catch (Exception) { }
            return n;
        }

        internal static int PortsOfCity(City c) { return PortLevel(c); }

        /// <summary>港口等级：0 无港口；1 只有渔港；2 有正港；3 两座及以上港口建筑。</summary>
        internal static int PortLevel(City c)
        {
            try
            {
                if (c == null || c.buildings_dict_type == null) return 0;
                List<Building> list;
                if (!c.buildings_dict_type.TryGetValue("type_docks", out list) || list == null || list.Count == 0) return 0;
                int big = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b == null || b.asset == null) continue;
                    string id = b.asset.id ?? "";
                    if (id.StartsWith("docks_")) big++;
                }
                if (big == 0) return 1;
                return list.Count >= 2 ? 3 : 2;
            }
            catch (Exception) { return 0; }
        }

        internal static int RoutesOf(Kingdom k)
        {
            try
            {
                List<Route> list;
                return _routes.TryGetValue(k != null ? k.id : 0L, out list) && list != null ? list.Count : 0;
            }
            catch (Exception) { return 0; }
        }

        internal static int RouteIncomeOf(Kingdom k)
        {
            int sum = 0;
            try
            {
                List<Route> list;
                if (_routes.TryGetValue(k != null ? k.id : 0L, out list) && list != null)
                    for (int i = 0; i < list.Count; i++) sum += list[i].Income;
            }
            catch (Exception) { }
            return sum;
        }

        // ===== 年度 =====

        internal static void RunYear(int year)
        {
            try
            {
                var cfg = UnrestConfig.Instance;
                if (cfg == null || !cfg.SeaTradeEnabled) return;
                StormHits = 0;
                PirateHits = 0;
                BuildRoutes(cfg);

                var all = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (all == null) return;

                int kingdoms = 0;
                long total = 0L;
                for (int i = 0; i < all.Count; i++)
                {
                    var k = all[i];
                    if (k == null || k.isRekt()) continue;
                    int income = RouteIncomeOf(k);
                    if (income <= 0) continue;
                    long moved = 0L;
                    try
                    {
                        moved = LedgerTransfer.Transfer(LedgerKind.Player, null, LedgerKind.Kingdom, k,
                            income, FlowKind.SeaTrade, "seatrade");
                    }
                    catch (Exception) { }
                    if (moved > 0L) { total += moved; kingdoms++; }
                }

                try { MerchantUnits.SpawnSeaYear(year); } catch (Exception) { }

                if (kingdoms > 0)
                    Debug.Log("[ClassicalEconomics] 海运贸易：本年 " + kingdoms + " 国合计 " + total + " 金（航线按港口分级与外交打分生成）");
                string riskLine = "海运风险：风暴 " + StormHits + " 次、海盗 " + PirateHits + " 次（本年航线判定）";
                Core.RuntimeLog.Log(riskLine);
            }
            catch (Exception) { }
        }

        /// <summary>重建航线表：每座港口城挑一条最优对外航线。</summary>
        private static void BuildRoutes(UnrestConfig cfg)
        {
            try
            {
                _routes.Clear();
                _ports.Clear();
                var all = World.world != null && World.world.kingdoms != null ? World.world.kingdoms.list : null;
                if (all == null) return;

                for (int i = 0; i < all.Count; i++)
                {
                    var k = all[i];
                    if (k == null || k.isRekt() || k.cities == null) continue;
                    for (int c = 0; c < k.cities.Count; c++)
                    {
                        var city = k.cities[c];
                        if (city != null && PortLevel(city) > 0) _ports.Add(city);
                    }
                }
                if (_ports.Count < 2) return;

                int baseIncome = Math.Max(1, cfg.SeaTradeRouteIncome);
                int maxRoutes = Math.Max(1, cfg.SeaTradeMaxRoutes);

                for (int i = 0; i < _ports.Count; i++)
                {
                    var city = _ports[i];
                    var k = city.kingdom;
                    if (k == null || k.isRekt()) continue;

                    List<Route> mine;
                    if (!_routes.TryGetValue(k.id, out mine) || mine == null)
                    {
                        mine = new List<Route>(4);
                        _routes[k.id] = mine;
                    }
                    if (mine.Count >= maxRoutes) continue;

                    City best = null;
                    float bestScore = float.MinValue;
                    int level = PortLevel(city);
                    for (int j = 0; j < _ports.Count; j++)
                    {
                        var other = _ports[j];
                        if (other == null || other == city) continue;
                        var ok = other.kingdom;
                        if (ok == null || ok.isRekt() || ok == k) continue;
                        if (!Reachable(city, other)) continue;

                        float score = Score(k, ok, city, other);
                        // 港口等级高的城收益更高
                        score += level * 6f;
                        if (score > bestScore) { bestScore = score; best = other; }
                    }
                    if (best == null) continue;

                    float bonus = 1f;
                    try { bonus = 0f; } catch (Exception) { }
                    bonus = Num.Safe(bonus, 1f, "SeaTrade.tradeBonus");
                    if (bonus <= 0f) bonus = 1f;
                    if (HasPolicy(k, PolicyNavigationAct)) bonus *= 1.2f;

                    int income = (int)Num.LongSafe(Math.Round(baseIncome * bonus * (0.6f + 0.2f * level)),
                        1L, "SeaTrade.routeIncome", int.MaxValue);
                    if (income < 1) income = 1;

                    var route = new Route
                    {
                        ToKingdomId = best.kingdom != null ? best.kingdom.id : 0L,
                        ToCityId = best.data != null ? best.data.id : 0L,
                        Income = income,
                        Risky = Rand() < Math.Max(0, Math.Min(1000, cfg.SeaTradeRiskPermille)) / 1000f
                    };
                    // 【B4】先判风暴，再判海盗（海盗优先，命中则本航线条目收益归零）
                    if (Rand() < Math.Max(0, Math.Min(1000, cfg.SeaTradeStormPermille)) / 1000f)
                    {
                        route.Income /= 2;
                        StormHits++;
                    }
                    if (Rand() < Math.Max(0, Math.Min(1000, cfg.SeaTradePiratePermille)) / 1000f)
                    {
                        route.Income = 0;
                        PirateHits++;
                    }
                    mine.Add(route);
                }
            }
            catch (Exception) { }
        }

        private static float Rand()
        {
            try { return UnityEngine.Random.value; } catch (Exception) { return 0.5f; }
        }

        /// <summary>外交与地理打分：距离越近越好、同盟加分、交战国禁运扣分、特产互补加分。</summary>
        private static float Score(Kingdom a, Kingdom b, City ca, City cb)
        {
            float score = 60f;
            try
            {
                var ta = ca.getTile();
                var tb = cb.getTile();
                if (ta != null && tb != null)
                {
                    float d = Mathf.Sqrt(Toolbox.SquaredDist(ta.x, ta.y, tb.x, tb.y));
                    score -= Mathf.Min(40f, d * 0.15f);
                }
            }
            catch (Exception) { }

            try
            {
                bool ally = false;
                try { var a1 = a.getAlliance(); var a2 = b.getAlliance(); ally = a1 != null && a1 == a2; } catch (Exception) { }
                if (ally) score += 15f;
            }
            catch (Exception) { }

            try
            {
                bool war = false;
                var wars = World.world.wars.list;
                for (int i = 0; i < wars.Count; i++)
                {
                    var w = wars[i];
                    if (w == null || w.isRekt()) continue;
                    if (w.hasKingdom(a) && w.hasKingdom(b)) { war = true; break; }
                }
                if (war) score -= 50f;
                if (war && HasPolicy(a, PolicyEmbargo)) score -= 500f;   // 主动禁运：直接不成交
            }
            catch (Exception) { }

            try
            {
                bool tw = false;
                try { tw = TradeWar.IsTradeWar(a, b); } catch (Exception) { }
                if (tw) score -= 25f;
                if (tw && HasPolicy(a, PolicyEmbargo)) score -= 500f;
            }
            catch (Exception) { }

            // 特产互补：两城特产不同则加分
            try
            {
                string sa = Data.CityEconomy.GetSpecialty(ca);
                string sb = Data.CityEconomy.GetSpecialty(cb);
                if (!string.IsNullOrEmpty(sa) && !string.IsNullOrEmpty(sb) && sa != sb) score += 20f;
            }
            catch (Exception) { }

            return score;
        }

        /// <summary>原版海运可达判定（无需寻路）。</summary>
        private static bool Reachable(City a, City b)
        {
            try
            {
                var ta = a.getTile();
                var tb = b.getTile();
                if (ta == null || tb == null) return false;
                if (ta.region == null || tb.region == null) return false;
                if (ta.region.island == null || tb.region.island == null) return false;
                return ta.region.island.reachableByCityFrom(tb.region.island);
            }
            catch (Exception) { return false; }
        }

        internal static void Reset()
        {
            _routes.Clear();
            _ports.Clear();
        }
    }
}
