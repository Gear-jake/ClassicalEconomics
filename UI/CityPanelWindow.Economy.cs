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
    /// <summary>城市面板 · 经济页（税率滑条与特产） 分区（从 CityPanelWindow 拆出）。</summary>
    public partial class CityPanelWindow
    {
    private void BuildEconomy(City c)
    {
        Header("税率（四阶层 · 拖动调节）");
        string[] names = { "贵族", "市民", "平民", "士兵" };
        for (int e = 0; e < 4; e++) TaxRow(c, e, names[e]);
        Sep();
        MakeButton(_page, "本城 -1%", new Color(0.24f, 0.27f, 0.32f, 0.95f), _colX, _y, _colW * 0.48f, 26f, () => ShiftTax(c, -0.01f));
        MakeButton(_page, "本城 +1%", new Color(0.24f, 0.27f, 0.32f, 0.95f), _colX + _colW * 0.52f, _y, _colW * 0.48f, 26f, () => ShiftTax(c, 0.01f));
        _y += 30f;
        AdvanceBottom();

        UseColumn(1);
        Header("特产与库存");
        Row("特产", Safe(() => SpecialtyName(c)), Cyan);
        Row("库存", Safe(() => Data.CityEconomy.Of(c).SpecialtyStock.ToString("N0")));
        Row("城库", Treasury.CityTreasury.Get(c).ToString("N0") + " 金", Gold);

        UseColumn(2);
        Header("设施加成");
        Row("金属工场", Industry.Factory.Has(c, Industry.FactoryKind.MetalWorks) ? "有" : "无");
        Row("装备工场", Industry.Factory.Has(c, Industry.FactoryKind.Armory) ? "有" : "无");
        Row("食品加工厂", Industry.Factory.Has(c, Industry.FactoryKind.FoodPlant) ? "有" : "无");
        Row("税基加成", Safe(() => (Industry.Factory.TaxBaseBonusOf(c) * 100f).ToString("F1") + "%"));
    }
    }
}
