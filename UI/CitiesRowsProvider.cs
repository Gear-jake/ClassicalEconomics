using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-11-30 架构④】城市名册行（从 KingdomPanelWindow.BuildCities 搬出）。
    /// 逻辑完全没变：存活城 → 按人口降序 → 两列 → 每城一行（首都★ + 人口/军队/地块/忠诚）。
    /// </summary>
    internal sealed class CitiesRowsProvider : IRowsProvider
    {
        public string Id { get { return "cities"; } }

        public void Build(IRowCanvas canvas, Kingdom k)
        {
            if (canvas == null) return;
            canvas.Header("城市名册 · 人口 / 军队 / 地块 / 忠诚度");
            if (k == null || k.cities == null) return;

            var alive = new List<City>(k.cities.Count);
            for (int i = 0; i < k.cities.Count; i++)
            {
                var c0 = k.cities[i];
                if (c0 != null && !c0.isRekt()) alive.Add(c0);
            }
            if (alive.Count == 0) { canvas.Lines("当前王国没有城市"); return; }

            alive.Sort((a, b) =>
            {
                int pa = 0, pb = 0;
                try { pa = a.getPopulationPeople(); } catch (Exception) { }
                try { pb = b.getPopulationPeople(); } catch (Exception) { }
                return pb.CompareTo(pa);
            });

            int perCol = Mathf.Max(1, Mathf.CeilToInt(alive.Count / 2f));
            for (int i = 0; i < alive.Count; i++)
            {
                var city = alive[i];
                canvas.UseColumn(Mathf.Clamp(i / perCol, 0, 1));

                bool capital = city == k.capital;
                int pop = 0, army = 0, zones = 0, loyalty = -1;
                try { pop = city.getPopulationPeople(); } catch (Exception) { }
                try { army = city.countWarriors(); } catch (Exception) { }
                try { zones = city.zones != null ? city.zones.Count : 0; } catch (Exception) { }
                try { loyalty = city.getLoyalty(pForceRecalc: true); } catch (Exception) { }

                string value = pop.ToString("N0") + " 人 · " + army + " 军 · " + zones + " 区 · "
                    + (loyalty >= 0 ? loyalty + "%" : "-");

                canvas.LinkRow((capital ? "★ " : "") + EconomyMod.Core.GameHelpers.SafeCityName(city), value, null, city, "city");
            }
        }
    }
}
