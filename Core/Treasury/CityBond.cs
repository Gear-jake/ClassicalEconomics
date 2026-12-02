using System;
using System.Collections.Generic;
using UnityEngine;
using EconomyMod.Core.Treasury;
using EconomyMod.Core.Data;

namespace EconomyMod.Core.Finance
{
    /// <summary>
    /// 【2026-11-27】城邦公债（文艺复兴的"公债"：威尼斯 prestiti / 佛罗伦萨 Monte）。
    ///
    /// 为什么需要它：
    ///   · 我们原来有五个钱包（个人 / 城库 / 国库 / 玩家库 / 外部），但**玩家库与城库之间没有合法通路**，
    ///     玩家有钱也无法投到城市里，城市的钱也上不来——这正是"破绽清单"里的 W1↔W2 无桥；
    ///   · 公债就是历史上真实的桥：市民/银行把钱借给城邦，城邦按年付息，到期还本。
    ///
    /// 守恒：买入 = 玩家库 → 城库；付息/还本 = 城库 → 玩家库，全部走 LedgerTransfer（不造钱）。
    /// 城库付不出利息时**不补差**：这一步算"违约"，只记日志并把年数顺延，绝不动其他钱包。
    ///
    /// 目前只有引擎与年度结算，买入入口等内阁面板重做后再接（面板冻结中）。
    /// </summary>
    internal static class CityBond
    {
        private sealed class Bond
        {
            internal long CityId;
            internal long Principal;
            internal int RatePermille;   // 年息千分比，例如 60 = 6%
            internal int YearsLeft;
            internal long InterestPaid;
            internal int Defaults;
        }

        private static readonly Dictionary<long, Bond> _bonds = new Dictionary<long, Bond>();
        private static readonly List<long> _scratch = new List<long>(32);

        internal static int Count { get { return _bonds.Count; } }

        internal static long OutstandingPrincipal
        {
            get
            {
                long sum = 0L;
                foreach (var kv in _bonds) sum += kv.Value.Principal;
                return sum;
            }
        }

        /// <summary>本年付息合计（诊断）。</summary>
        internal static long InterestPaidThisYear;

        /// <summary>本年违约次数（城库付不出）。</summary>
        internal static int DefaultsThisYear;

        /// <summary>
        /// 玩家认购某城公债：玩家库 → 城库。返回实际认购额（0 = 未成交）。
        /// </summary>
        internal static long Subscribe(City city, long principal, int ratePermille = 60, int years = 10)
        {
            if (city == null || city.data == null || principal <= 0L) return 0L;
            long moved = LedgerTransfer.Transfer(global::EconomyMod.Core.Treasury.LedgerKind.Player, null,
                global::EconomyMod.Core.Treasury.LedgerKind.City, city, principal,
                global::EconomyMod.Core.Treasury.FlowKind.Debt, "city_bond_buy");
            if (moved <= 0L) return 0L;

            Bond bond;
            if (!_bonds.TryGetValue(city.data.id, out bond))
            {
                bond = new Bond { CityId = city.data.id, RatePermille = Mathf.Clamp(ratePermille, 5, 200), YearsLeft = Mathf.Max(1, years) };
                _bonds[city.data.id] = bond;
            }
            bond.Principal += moved;
            bond.YearsLeft = Mathf.Max(bond.YearsLeft, Mathf.Max(1, years));
            WriteCityBond(city);
            return moved;
        }

        // ===== 存档（每城一条 custom_data_string，随档保存） =====

        private static bool _loadedForWorld;

        /// <summary>写回某城公债（空 = 没债，清键）。</summary>
        private static void WriteCityBond(City city)
        {
            if (city == null || city.data == null) return;
            try
            {
                Bond bond;
                if (!_bonds.TryGetValue(city.data.id, out bond) || bond.Principal <= 0L)
                {
                    city.data.set(SaveSchema.CityBond, "");
                    return;
                }
                string raw = bond.Principal.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";"
                    + bond.RatePermille + ";" + bond.YearsLeft + ";" + bond.InterestPaid + ";" + bond.Defaults;
                city.data.set(SaveSchema.CityBond, raw);
            }
            catch (Exception) { }
        }

        /// <summary>新世界/读档后从城市数据恢复（每个世界只扫一次）。</summary>
        internal static void EnsureLoaded()
        {
            if (_loadedForWorld) return;
            _loadedForWorld = true;
            try
            {
                var list = World.world != null && World.world.cities != null ? World.world.cities.list : null;
                if (list == null) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var c = list[i];
                    if (c == null || c.data == null) continue;
                    string raw = null;
                    try { c.data.get(SaveSchema.CityBond, out raw); } catch (Exception) { }
                    if (string.IsNullOrEmpty(raw)) continue;
                    var parts = raw.Split(';');
                    if (parts.Length < 5) continue;
                    long principal, interest;
                    int rate, years, defaults;
                    if (!long.TryParse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out principal)) continue;
                    if (!int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out rate)) continue;
                    if (!int.TryParse(parts[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out years)) continue;
                    if (!long.TryParse(parts[3], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out interest)) interest = 0L;
                    if (!int.TryParse(parts[4], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out defaults)) defaults = 0;
                    if (principal <= 0L) continue;
                    _bonds[c.data.id] = new Bond
                    {
                        CityId = c.data.id,
                        Principal = principal,
                        RatePermille = rate,
                        YearsLeft = years,
                        InterestPaid = interest,
                        Defaults = defaults,
                    };
                }
            }
            catch (Exception) { }
        }

        /// <summary>年度结算：逐城付息，到期还本。付不出就记违约并顺延，不动别的钱包。</summary>
        internal static void RunYear(int year)
        {
            EnsureLoaded();
            InterestPaidThisYear = 0L;
            DefaultsThisYear = 0;
            if (_bonds.Count == 0) return;

            _scratch.Clear();
            foreach (var kv in _bonds) _scratch.Add(kv.Key);

            for (int i = 0; i < _scratch.Count; i++)
            {
                Bond bond;
                if (!_bonds.TryGetValue(_scratch[i], out bond)) continue;
                var city = FindCity(_scratch[i]);
                if (city == null || city.data == null) { _bonds.Remove(_scratch[i]); continue; }   // 城没了，债作废

                long interest = Math.Max(1L, bond.Principal * bond.RatePermille / 1000L);
                long paid = LedgerTransfer.Transfer(
                    global::EconomyMod.Core.Treasury.LedgerKind.City, city,
                    global::EconomyMod.Core.Treasury.LedgerKind.Player, null,
                    interest, global::EconomyMod.Core.Treasury.FlowKind.Debt, "city_bond_interest");
                if (paid <= 0L)
                {
                    bond.Defaults++;
                    bond.YearsLeft++;         // 违约顺延一年
                    DefaultsThisYear++;
                    WriteCityBond(city);
                }
                else
                {
                    bond.InterestPaid += paid;
                    InterestPaidThisYear += paid;
                }

                bond.YearsLeft--;
                if (bond.YearsLeft <= 0)
                {
                    long repaid = LedgerTransfer.Transfer(
                        global::EconomyMod.Core.Treasury.LedgerKind.City, city,
                        global::EconomyMod.Core.Treasury.LedgerKind.Player, null,
                        bond.Principal, global::EconomyMod.Core.Treasury.FlowKind.Debt, "city_bond_redeem");
                    if (repaid >= bond.Principal) { _bonds.Remove(_scratch[i]); WriteCityBond(city); }
                    else bond.YearsLeft = 1;   // 还不出本金：再给一年
                }
            }
        }

        private static City FindCity(long id)
        {
            try
            {
                var list = World.world != null && World.world.cities != null ? World.world.cities.list : null;
                if (list == null) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    var c = list[i];
                    if (c != null && c.data != null && c.data.id == id) return c;
                }
            }
            catch (Exception) { }
            return null;
        }

        internal static void Reset()
        {
            _loadedForWorld = false;
            _bonds.Clear();
            InterestPaidThisYear = 0L;
            DefaultsThisYear = 0;
        }
    }
}
