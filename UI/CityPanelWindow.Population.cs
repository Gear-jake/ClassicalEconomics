using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Treasury = EconomyMod.Core.Treasury;
using Tech = EconomyMod.Core.Tech;
using Data = EconomyMod.Core.Data;
using Industry = EconomyMod.Core.Industry;

namespace EconomyMod.UI
{
    /// <summary>城市面板 · 人口页 分区（从 CityPanelWindow 拆出）。</summary>
    public partial class CityPanelWindow
    {
    private void BuildPopulation(City c)
    {
        Header("年龄分布");
        int[] bins = new int[10];
        int male = 0, female = 0;
        try
        {
            if (c.units != null)
                for (int i = 0; i < c.units.Count; i++)
                {
                    var a = c.units[i];
                    if (a == null) continue;
                    int age = 0;
                    try { age = a.getAge(); } catch (Exception) { }
                    int b = age / 10; if (b < 0) b = 0; if (b > 9) b = 9;
                    bins[b]++;
                    bool isMale = true;
                    try { isMale = a.isSexMale(); } catch (Exception) { }
                    if (isMale) male++; else female++;
                }
        }
        catch (Exception) { }
        int max = 1;
        for (int i = 0; i < bins.Length; i++) if (bins[i] > max) max = bins[i];
        for (int i = bins.Length - 1; i >= 0; i--)
            Row((i * 10) + "-" + (i * 10 + 9), bins[i] + "  " + new string('█', (int)Math.Round(bins[i] * 16.0 / max)), bins[i] > 0 ? Cyan : Muted);

        UseColumn(1);
        Header("性别");
        Row("男", male.ToString("N0"));
        Row("女", female.ToString("N0"));
        Sep();
        Row("合计", (male + female).ToString("N0"), Gold);
    }
    }
}
