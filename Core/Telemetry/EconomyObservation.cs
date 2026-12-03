using System;
using UnityEngine;

namespace EconomyMod.Core.Telemetry
{
    internal static class EconomyObservation
    {
        private static object _world;

        internal static void OnSnapshot(int year)
        {
            RefreshWorld();
            if (_world == null) return;
            try { Treasury.AnnualAudit.Observe(year); }
            catch (Exception e)
            {
                Treasury.AnnualAudit.Reset();
                RuntimeLog.Log("[审计] 取样失败，已重置基线: " + e.Message);
            }
            try { LogGate.OnYear(year); } catch (Exception) { }
            try { ExportSnapshot(year); }
            catch (Exception e) { RuntimeLog.Log("[遥测] 年度取样失败: " + e.Message); }
        }

        private static void ExportSnapshot(int year)
        {
            if (!PerfSwitches.On("telemetry", false)) return;
            string root = EconomyModMain.Instance?.GetDeclaration()?.FolderPath;
            if (string.IsNullOrEmpty(root)) return;
            string id = WorldIdentity.GetOrCreateWorldId();
            if (string.IsNullOrEmpty(id)) return;
            float now = Time.unscaledTime;
            string phase = EconomyCycleModulator.CurrentPhase.ToString();
            foreach (var entry in EconomyEngine.KingdomStats.Values)
            {
                var kingdom = GameHelpers.FindKingdom(entry.KingdomId);
                if (kingdom?.data == null || !kingdom.isAlive()) continue;
                long cityVault = 0;
                foreach (var city in kingdom.cities)
                    if (city?.data != null && city.kingdom == kingdom) cityVault += Treasury.CityTreasury.Get(city);
                AnnualTelemetry.Record(root, id, year, entry.KingdomId, kingdom.name, entry.ActorCount,
                    entry.Population, entry.GDP, entry.AvgWealth, entry.GiniCoefficient,
                    Treasury.KingdomTreasury.Get(kingdom), cityVault, phase, 0, now);
            }
        }

        internal static void Tick()
        {
            RefreshWorld();
            if (!PerfSwitches.On("audit", false)) Treasury.AnnualAudit.Stop();
            AnnualTelemetry.Tick(Time.unscaledTime);
            try { TipDiagnostics.Tick(); } catch (Exception) { }
        }

        private static void RefreshWorld()
        {
            var current = World.world?.map_stats;
            if (ReferenceEquals(_world, current)) return;
            Reset();
            _world = current;
        }

        internal static void Reset()
        {
            AnnualTelemetry.Reset();
            Treasury.AnnualAudit.Reset();
            LogGate.Reset();
            TipDiagnostics.Reset();
            _world = null;
        }
    }
}
