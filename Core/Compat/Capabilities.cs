using System;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-11-30 架构②】能力门面：上层按"能力"取数，不直接点名某个外部模组的反射层。
    ///
    /// 之前：UI 里到处 CompatMetrics.TryXXX / DujMetrics.TryXXX（56 处），
    ///       换一家实现或版本变动时，调用点全都要改（shotgun surgery）。
    /// 现在：调用点只写 Capabilities.Treasury.TryKingdom(...)，
    ///       由这里决定去问哪家 adapter，缺失时统一返回 false（fail-soft）。
    /// </summary>
    internal static class Capabilities
    {
        private static bool Diba(Cap cap) { return ExternalMods.Has(ExternalMod.Diba, cap); }
        private static bool Duj(Cap cap) { return ExternalMods.Has(ExternalMod.DiploOverhaul, cap); }

        internal static class Treasury
        {
            internal static bool TryKingdom(Kingdom k, out long value)
            {
                value = 0L;
                if (k == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryKingdomTreasury(k, out value); } catch (Exception) { } }
                if (Duj(Cap.Treasury))
                {
                    try
                    {
                        int v;
                        if (DujMetrics.TryTreasury(k, out v)) { value = v; return true; }
                    }
                    catch (Exception) { }
                }
                return false;
            }

            internal static bool TryCity(City c, out long value)
            {
                value = 0L;
                if (c == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryCityTreasury(c, out value); } catch (Exception) { } }
                return false;
            }

            /// <summary>外交大修口径的国家金库（int，单位同它自己的账本）。</summary>
            internal static bool TryKingdomDuj(Kingdom k, out int value)
            {
                value = 0;
                if (k == null || !Duj(Cap.Treasury)) return false;
                try { return DujMetrics.TryTreasury(k, out value); } catch (Exception) { return false; }
            }

            internal static bool TrySpend(Kingdom k, long amount, out long after)
            {
                after = 0L;
                if (k == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TrySpendKingdomTreasury(k, amount, out after); } catch (Exception) { } }
                return false;
            }
        }

        internal static class Market
        {
            internal static bool TrySlot(City c, int index, out int stock, out int cap, out float price)
            {
                stock = 0; cap = 0; price = 0f;
                if (c == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryMarketSlot(c, index, out stock, out cap, out price); } catch (Exception) { } }
                return false;
            }
        }

        internal static class Classes
        {
            internal static bool TryBuckets(City c, out float noble, out float soldier, out float citizen, out float common)
            {
                noble = 0f; soldier = 0f; citizen = 0f; common = 0f;
                if (c == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryCityClassBuckets(c, out noble, out soldier, out citizen, out common); } catch (Exception) { } }
                return false;
            }
        }

        internal static class Population
        {
            internal static bool TryKingdom(Kingdom k, out float value)
            {
                value = 0f;
                if (k == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryKingdomPopulation(k, out value); } catch (Exception) { } }
                return false;
            }

            internal static bool TryCity(City c, out float value)
            {
                value = 0f;
                if (c == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryCityPopulation(c, out value); } catch (Exception) { } }
                return false;
            }
        }

        internal static class Control
        {
            internal static bool TryCity(City c, out float value)
            {
                value = 0f;
                if (c == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryCityControl(c, out value); } catch (Exception) { } }
                return false;
            }
        }

        internal static class Income
        {
            internal static bool TryCity(City c, out long value)
            {
                value = 0L;
                if (c == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryCityIncome(c, out value); } catch (Exception) { } }
                return false;
            }

            internal static bool TryFiscal(Kingdom k, out long income, out long expense, out long balance)
            {
                income = 0L; expense = 0L; balance = 0L;
                if (k == null) return false;
                if (Diba(Cap.Treasury)) { try { return CompatMetrics.TryKingdomFiscal(k, out income, out expense, out balance); } catch (Exception) { } }
                return false;
            }
        }

        internal static class Empire
        {
            internal static bool TryKingdom(Kingdom k, out string name, out long money, out int members)
            {
                name = null; money = 0L; members = 0;
                if (k == null || !Diba(Cap.Policy)) return false;
                try { return CompatMetrics.TryKingdomEmpire(k, out name, out money, out members); } catch (Exception) { return false; }
            }
        }

        internal static class Government
        {
            internal static bool TryForm(Kingdom k, out int form, out bool republic)
            {
                form = 0; republic = false;
                if (k == null || !Duj(Cap.Policy)) return false;
                try { return DujMetrics.TryGovernment(k, out form, out republic); } catch (Exception) { return false; }
            }

            internal static bool TryCycle(Kingdom k, out int phase, out float mandate, out int damage)
            {
                phase = 0; mandate = 0f; damage = 0;
                if (k == null || !Duj(Cap.Policy)) return false;
                try { return DujMetrics.TryCycle(k, out phase, out mandate, out damage); } catch (Exception) { return false; }
            }
        }

        internal static class Vassal
        {
            internal static bool TryOf(Kingdom k, out Kingdom lord, out bool hasVassals, out Kingdom root)
            {
                lord = null; hasVassals = false; root = null;
                if (k == null || !Duj(Cap.Policy)) return false;
                try { return DujMetrics.TryVassalOf(k, out lord, out hasVassals, out root); } catch (Exception) { return false; }
            }

            internal static bool TryCount(Kingdom k, out int count)
            {
                count = 0;
                if (k == null || !Duj(Cap.Policy)) return false;
                try { return DujMetrics.TryVassalCount(k, out count); } catch (Exception) { return false; }
            }
        }

        internal static class Loyalty
        {
            internal static bool TryCity(City c, out int value)
            {
                value = 0;
                if (c == null || !Duj(Cap.Policy)) return false;
                try { return DujMetrics.TryCityLoyalty(c, out value); } catch (Exception) { return false; }
            }
        }

        internal static class CityLedger
        {
            internal static bool TryLastYearTax(City c, out int value)
            {
                value = 0;
                if (c == null || !Duj(Cap.Ledger)) return false;
                try { return DujMetrics.TryCityLedgerLastYear(c, out value); } catch (Exception) { return false; }
            }
        }

        internal static class Residents
        {
            internal static int MarketGoodCount { get { try { return CompatMetrics.MarketGoodCount; } catch (Exception) { return 0; } } }

            internal static bool TryCollectTax(Kingdom k, float ratio, out long collected)
            {
                collected = 0L;
                if (k == null || !Diba(Cap.Treasury)) return false;
                try { return CompatMetrics.TryCollectResidentTax(k, ratio, out collected); } catch (Exception) { return false; }
            }

            internal static bool TryRelieve(Kingdom k, long amount, out long given)
            {
                given = 0L;
                if (k == null || !Diba(Cap.Treasury)) return false;
                try { return CompatMetrics.TryRelieveResidents(k, amount, out given); } catch (Exception) { return false; }
            }
        }

        internal static class Ledger
        {
            internal static int FlowCount { get { try { return DujMetrics.FlowCount; } catch (Exception) { return 0; } } }

            internal static bool TryReady(Kingdom k)
            {
                if (k == null) return false;
                if (!Duj(Cap.Ledger)) return false;
                try { return DujMetrics.TryLedgerReady(k); } catch (Exception) { return false; }
            }

            internal static bool TryFlow(Kingdom k, int flow, bool lastYear, out int value)
            {
                value = 0;
                if (k == null) return false;
                if (!Duj(Cap.Ledger)) return false;
                try { return DujMetrics.TryLedger(k, flow, lastYear, out value); } catch (Exception) { return false; }
            }
        }

        /// <summary>诊断串：谁在提供哪个能力（设置页/日志用）。</summary>
        internal static string Describe()
        {
            return "treasury=" + (Diba(Cap.Treasury) ? "diba" : (Duj(Cap.Treasury) ? "duj" : "-"))
                 + " policy=" + (Duj(Cap.Policy) ? "duj" : "-");
        }
    }
}
