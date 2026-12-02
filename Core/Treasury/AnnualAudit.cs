using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EconomyMod.Core.Treasury
{
    internal static class AnnualAudit
    {
        private static readonly Dictionary<FlowKind, decimal> ExternalNet = new Dictionary<FlowKind, decimal>();
        private static decimal _minted, _destroyed, _opening;
        private static int _year = -1;

        internal static void ExternalTransfer(LedgerAccount from, LedgerAccount to, long amount, FlowKind kind)
        {
            if (from != LedgerAccount.External && to != LedgerAccount.External) return;
            if (_year < 0) return;
            bool mint = from == LedgerAccount.External;
            if (mint) _minted += amount;
            else _destroyed += amount;
            ExternalNet.TryGetValue(kind, out decimal net);
            ExternalNet[kind] = net + (mint ? amount : -amount);
        }

        // Each closing stock is also the next interval's opening stock. This covers money moved between annual callbacks.
        internal static void Observe(int year)
        {
            // 【2026-11-27】审计默认开启：它只做一次全量求和，开销可忽略；
            // 日志保持安静——只在差额非 0 或首次基线时输出，避免刷 log。
            if (year == _year) return;
            var world = World.world;
            var actors = world?.units?.units_only_alive;
            if (actors == null || world.cities == null || world.kingdoms == null) { Reset(); return; }
            decimal wallets = 0, cities = 0, kingdoms = 0;
            foreach (var actor in actors)
                if (actor?.data != null) wallets += actor.money;
            foreach (City city in world.cities)
                if (city?.data != null) cities += CityTreasury.Get(city);
            foreach (Kingdom kingdom in world.kingdoms)
                if (kingdom?.data != null) kingdoms += KingdomTreasury.Get(kingdom);
            decimal player = NationEngine.Treasury;
            decimal closing = wallets + cities + kingdoms + player;
            if (_year < 0 || year != _year + 1)
            {
                // 新基线：只记一行，供之后对账用
                RuntimeLog.Log(FormattableString.Invariant($"[审计] 年={year} 基线={closing} 钱包={wallets} 城库={cities} 国库={kingdoms} 玩家库={player}"));
            }
            else
            {
                decimal residual = closing - (_opening + _minted - _destroyed);
                // 只在差额非 0 时告警（正常年份一行都不打）
                if (residual != 0)
                    RuntimeLog.Log(FormattableString.Invariant($"[审计·异常] 年={year} 期初={_opening} 铸币={_minted} 销毁={_destroyed} 期末={closing} 差额={residual} 钱包={wallets} 城库={cities} 国库={kingdoms} 玩家库={player}"));
                if (residual != 0 && ExternalNet.Count != 0)
                {
                    var details = new StringBuilder("[审计明细] 已记外部流水净额");
                    foreach (var pair in ExternalNet)
                        details.Append(' ').Append(pair.Key).Append('=').Append(pair.Value.ToString(CultureInfo.InvariantCulture));
                    RuntimeLog.Log(details.ToString());
                }
            }
            Reset();
            _year = year;
            _opening = closing;
        }

        internal static void Stop()
        {
            if (_year >= 0) Reset();
        }

        internal static void Reset()
        {
            _year = -1;
            _minted = _destroyed = _opening = 0;
            ExternalNet.Clear();
        }
    }
}
