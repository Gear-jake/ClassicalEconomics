using System;
using UnityEngine;
using EconomyMod.Core;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 用户要求】选国家改成"点一下世界上的国家"：
    ///   · 侧栏点「选国家」→ 进入选择模式（不弹选择框）；
    ///   · 选择模式下点地图上的国家 ⇒ 立刻扮演；
    ///   · 悬停在某个国家上按 **L**（扮演键）⇒ 也直接扮演；
    ///   · 已在扮演时按 L 仍是"退出扮演"。
    /// </summary>
    internal sealed class NationPickMode : MonoBehaviour
    {
        private static NationPickMode _instance;
        internal static bool Active { get; private set; }

        internal static void Toggle()
        {
            if (Active) { SetActive(false); return; }
            SetActive(true);
        }

        internal static void SetActive(bool on)
        {
            Active = on;
            if (on)
            {
                Ensure();
                try { GameHelpers.NotifyLocalized("toast_nation_pick_hint"); } catch (Exception) { }
                try { RuntimeLog.Log("[扮演] 进入选国模式：点地图上的国家，或悬停按 L"); } catch (Exception) { }
            }
        }

        private static void Ensure()
        {
            if (_instance != null) return;
            try
            {
                var go = new GameObject("CeNationPickMode");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<NationPickMode>();
            }
            catch (Exception) { }
        }

        private static Kingdom HoveredKingdom()
        {
            try
            {
                var cam = Camera.main;
                if (cam == null) return null;
                Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
                var map = MapBox.instance;
                if (map == null) return null;
                var tile = map.GetTile((int)wp.x, (int)wp.y);
                if (tile == null) return null;
                var zone = tile.zone;
                if (zone == null) return null;
                var city = zone.city;
                if (city == null) return null;
                var k = city.kingdom;
                if (k == null || k.isRekt()) return null;
                return k;
            }
            catch (Exception) { return null; }
        }

        private static void Claim(Kingdom k)
        {
            if (k == null) return;
            int year = 0;
            try { year = Date.getCurrentYear(); } catch (Exception) { }
            bool ok = false;
            try { ok = NationEngine.Claim(k, year, out _); } catch (Exception) { }
            if (ok)
            {
                SetActive(false);
                CabinetV6Window.OpenForRoleplay();
            }
        }

        private void Update()
        {
            try
            {
                // 悬停 + L（未扮演时=认领；已扮演时由信息栏处理为退出）
                if (Input.GetKeyDown(KeyCode.L) && NationEngine.NationKingdomId == 0L)
                {
                    var k = HoveredKingdom();
                    if (k != null) { Claim(k); return; }
                }

                if (!Active) return;

                if (Input.GetMouseButtonDown(0))
                {
                    var k = HoveredKingdom();
                    if (k != null) Claim(k);
                }
                if (Input.GetMouseButtonDown(1)) SetActive(false);   // 右键取消选择模式
            }
            catch (Exception) { }
        }
    }
}
