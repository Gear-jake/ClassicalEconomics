using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core.Trade
{
    /// <summary>
    /// 【2026-11-30】商队对外门面：真正的实现搬到 <see cref="CaravanEngine"/>（照世界经济重写）。
    /// 这里只保留旧的入口名与计数，避免其它模块（面板/路线层/年度管线）跟着改。
    /// </summary>
    internal static class MerchantUnits
    {
        internal struct Route
        {
            internal Vector3 From;
            internal Vector3 To;
            internal bool Sea;
        }

        internal static int LandActive { get { return CaravanEngine.LandActive; } }
        internal static int SeaActive { get { return CaravanEngine.SeaActive; } }
        internal static int ArrivalsThisYear { get { return CaravanEngine.ArrivalsThisYear; } }
        internal static int LostThisYear { get { return CaravanEngine.LostThisYear; } }
        internal static int Count { get { return CaravanEngine.Count; } }

        internal static void SpawnYear(int year) { try { CaravanEngine.SpawnYear(year); } catch (Exception) { } }
        internal static void SpawnSeaYear(int year) { try { CaravanEngine.SpawnSeaYear(year); } catch (Exception) { } }

        private static bool _overlayReady;

        internal static void Poll()
        {
            if (!_overlayReady)
            {
                _overlayReady = true;
                try { UI.CaravanRouteOverlay.Ensure(); } catch (Exception) { }
            }
            try { CaravanEngine.Tick(); } catch (Exception) { }
        }

        internal static void Reset()
        {
            try { CaravanEngine.Reset(); } catch (Exception) { }
            try { CaravanUnits.Clear(); } catch (Exception) { }
        }

        internal static void CollectPolylines(List<List<Vector3>> into) { try { CaravanEngine.CollectPolylines(into); } catch (Exception) { } }

        internal static bool IsSeaAt(int index) { try { return CaravanEngine.IsSeaAt(index); } catch (Exception) { return false; } }

        internal static void CollectRoutes(List<Route> into) { try { CaravanEngine.CollectRoutes(into); } catch (Exception) { } }
        internal static void Focus(int index) { try { CaravanEngine.Focus(index); } catch (Exception) { } }
    }
}
