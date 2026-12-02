using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30】原版建筑清单（从旧内阁 BuildNativeBuildings 原样搬出，供新纸本页复用）。
    /// 建筑 ID 按本国种族拼接；末尾按 AssetManager.buildings 存在性过滤，绝不显示点不动的按钮。
    /// </summary>
    internal static class NativeBuildings
    {
        internal struct Entry
        {
            internal string Id;
            internal string Label;
        }

        private static string RaceOf(Kingdom k)
        {
            if (k == null) return string.Empty;
            try
            {
                var a = k.getActorAsset();
                if (a != null) return a.id;
            }
            catch (Exception) { }
            return string.Empty;
        }

        private static string Compose(string pBase, string suffix, string plain, string race)
        {
            switch (suffix)
            {
                case "_N":
                case "":
                    if (string.IsNullOrEmpty(suffix)) return plain;
                    return pBase + "_" + race + suffix.Substring(1);
                case "@":
                    return pBase + "_" + race;
                default:
                    return pBase + suffix;
            }
        }

        /// <summary>原版造价文本，例如 "　木20 石10 金50"；全为 0 时返回空串。</summary>
        private static string CostText(string id)
        {
            try
            {
                var a = AssetManager.buildings.get(id);
                if (a == null || a.cost == null) return string.Empty;
                var parts = new List<string>(4);
                if (a.cost.wood > 0) parts.Add("木" + a.cost.wood);
                if (a.cost.stone > 0) parts.Add("石" + a.cost.stone);
                if (a.cost.common_metals > 0) parts.Add("铜" + a.cost.common_metals);
                if (a.cost.gold > 0) parts.Add("金" + a.cost.gold);
                if (parts.Count == 0) return string.Empty;
                return "　（" + string.Join(" ", parts.ToArray()) + "）";
            }
            catch (Exception) { return string.Empty; }
        }

        private static bool Exists(string id)
        {
            try { return !string.IsNullOrEmpty(id) && AssetManager.buildings.get(id) != null; } catch (Exception) { return false; }
        }

        /// <summary>返回当前王国可放置的原版建筑（已过滤不存在项）。</summary>
        internal static List<Entry> Available(Kingdom k)
        {
            var list = new List<Entry>(24);
            string race = RaceOf(k);

            var defs = new (string Base, string Suffix, string Label, string Plain)[]
            {
                ("house", "_N1", "民居 I", "house_1"),
                ("house", "_N2", "民居 II", "house_2"),
                ("house", "_N3", "民居 III", "house_3"),
                ("house", "_N4", "民居 IV", "house_4"),
                ("house", "_N5", "民居 V", "house_5"),
                ("barracks", "@", "兵营", "barracks"),
                ("watch_tower", "@", "箭塔", "watch_tower"),
                ("well", "", "水井", "well"),
                ("mine", "", "矿场", "mine"),
                ("statue", "", "雕像", "statue"),
                ("hall", "_N0", "议事厅", "hall_human_0"),
                ("windmill", "_N0", "风车", "windmill_human_0"),
                ("bonfire", "", "篝火", "bonfire"),
                ("library", "@", "图书馆", "library"),
                ("market", "@", "市场", "market"),
                ("temple", "@", "神殿", "temple"),
                ("tent", "@", "帐篷", "tent"),
                ("docks", "@", "码头", "docks"),
                ("fishing_docks", "@", "渔码头", "fishing_docks"),
            };

            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                string id = Compose(d.Base, d.Suffix, d.Plain, race);
                if (!Exists(id)) continue;
                // 【2026-11-30 用户要求】按钮上带原版造价（wood/stone/common_metals/gold）
                list.Add(new Entry { Id = id, Label = d.Label + CostText(id) });
            }
            return list;
        }
    }
}
