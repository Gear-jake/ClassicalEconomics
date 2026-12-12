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
            // 【2026-12-12 · 冲突裁决 · 只标注不修改】外交大修的 vd_treasury 与本账本独立：
            //   本轮**不合并结算**（理由见 docs/兼容/外交国库口径.md），只加一行标注，
            //   让玩家知道「同屏两个国库数」不是本账本算错了。整局打一次，不按年刷。
            if (!_diplomacyNoted && DiplomacyPresent())
            {
                _diplomacyNoted = true;
                RuntimeLog.Log("[审计] 外交大修账本另计（其 vd_treasury 与本账本独立）");
            }
            if (_year < 0 || year != _year + 1)
            {
                // 新基线：只记一行，供之后对账用
                RuntimeLog.Log(FormattableString.Invariant($"[审计] 年={year} 基线={closing} 钱包={wallets} 城库={cities} 国库={kingdoms} 玩家库={player}"));
            }
            else
            {
                decimal residual = closing - (_opening + _minted - _destroyed);
                // 只在差额非 0 时输出（正常年份一行都不打）。
                // 【2026-12-05 · 实机（CG 灭世 + Civilizations）反馈】原来一律打 `[审计·异常]`，
                //   但装了战斗/经济类外部模组时，钱包会被它们的击杀、劫掠、市场直接改写 ——
                //   那不是「我们的账不平」，标成异常只会天天刷红字，掩盖真正的凭空造钱。
                //   现在分两类：
                //     · 差额为负（钱随单位死亡/消耗消失）⇒ `[审计·外部净额]`，属正常外部销毁；
                //     · 差额为正（凭空多钱）⇒ 外部模组在场且占比过半时才升级为 `[审计·异常]`，其余记外部净额。
                if (residual != 0)
                {
                    bool externalPresent = ExternalModsPresent();
                    decimal scale = Math.Abs(closing) > 1m ? Math.Abs(closing) : 1m;
                    double pct = (double)(Math.Abs(residual) / scale);
                    bool alarm = !externalPresent || (residual > 0 && pct > 0.5);
                    string tag = alarm ? "[审计·异常]" : "[审计·外部净额]";
                    RuntimeLog.Log(FormattableString.Invariant($"{tag} 年={year} 期初={_opening} 铸币={_minted} 销毁={_destroyed} 期末={closing} 差额={residual} 占比={pct:P0} 钱包={wallets} 城库={cities} 国库={kingdoms} 玩家库={player}"));
                }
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

        private static int _externalProbe = -1;

        /// <summary>
        /// 【2026-12-05】是否有会直接改写钱包/国库的外部模组在场。
        /// 这里**故意不引用 Core.Compat.ModFlags**：门禁的观测夹具是单文件编译 AnnualAudit，
        /// 引用 Compat 命名空间会让夹具编译失败（实测 Test-EconomyObservation 报 CS0234）。
        /// 因此用最笨也最稳的办法：扫已加载程序集名，命中一次就缓存。
        /// </summary>
        /// <summary>
        /// 【2026-12-05 代码审查·H-1】由上层注入的「是否有外部模组在场」判断。
        /// 为什么用委托而不是直接引用 Core.Compat：门禁夹具单文件编译本文件，
        /// 引 Compat 会 CS0234；注入后口径与 ModFlags **只有一处定义**，避免两套探测器漂移。
        /// </summary>
        internal static System.Func<bool> ExternalProbe;

        /// <summary>
        /// 【2026-12-12 · 冲突裁决】外交大修是否在场（它的 vd_treasury 是另一个钱袋）。
        /// 注入理由同 ExternalProbe：本文件被门禁夹具**单文件编译**，直接引用 Core.Compat 会 CS0234；
        /// 注入后口径仍只有 ModFlags 一处，不会出现两套探测器漂移。
        /// </summary>
        internal static System.Func<bool> DiplomacyProbe;

        /// <summary>「外交账本另计」这行只说明一次（整局一次，不按年刷）。</summary>
        private static bool _diplomacyNoted;

        private static bool ExternalModsPresent()
        {
            try { if (ExternalProbe != null) return ExternalProbe(); } catch (System.Exception) { }
            if (_externalProbe >= 0) return _externalProbe == 1;
            _externalProbe = 0;
            try
            {
                string[] tokens = { "sakuga", "earlymodern", "earlymordenwar", "civilizations", "empirecraft", "diplomacyoverhaul" };
                var asms = System.AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    string n = null;
                    try { n = asms[i].GetName().Name; } catch (System.Exception) { }
                    if (string.IsNullOrEmpty(n)) continue;
                    for (int k = 0; k < tokens.Length; k++)
                    {
                        if (n.IndexOf(tokens[k], System.StringComparison.OrdinalIgnoreCase) >= 0) { _externalProbe = 1; return true; }
                    }
                }
            }
            catch (System.Exception) { }
            return false;
        }

        private static bool DiplomacyPresent()
        {
            try { if (DiplomacyProbe != null) return DiplomacyProbe(); } catch (System.Exception) { }
            return false;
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
