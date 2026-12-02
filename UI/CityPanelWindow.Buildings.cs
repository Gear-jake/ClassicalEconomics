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
    /// <summary>城市面板 · 设施页（工厂/书院） 分区（从 CityPanelWindow 拆出）。</summary>
    public partial class CityPanelWindow
    {
    private void BuildBuildings(City c)
    {
        Header("书院与藏书");
        Row("藏书", BookCount(c) + " 本", Cyan);
        Row("书位", BookSlots(c) + " 个");
        Row("剩余书位", Math.Max(0, BookSlots(c) - BookCount(c)) + " 个");
        Sep();
        Header("工厂");
        Row("金属工场", Industry.Factory.Has(c, Industry.FactoryKind.MetalWorks) ? "已建" : "未建",
            Industry.Factory.Has(c, Industry.FactoryKind.MetalWorks) ? Cyan : Muted);
        Row("装备工场", Industry.Factory.Has(c, Industry.FactoryKind.Armory) ? "已建" : "未建",
            Industry.Factory.Has(c, Industry.FactoryKind.Armory) ? Cyan : Muted);
        Row("食品加工厂", Industry.Factory.Has(c, Industry.FactoryKind.FoodPlant) ? "已建" : "未建",
            Industry.Factory.Has(c, Industry.FactoryKind.FoodPlant) ? Cyan : Muted);

        UseColumn(1);
        Header("建造（花城库）");
        MakeButton(_page, "建金属工场", NavOn, _colX, _y, _colW, 26f, () => TryBuild(c, Industry.FactoryKind.MetalWorks));
        _y += 30f;
        MakeButton(_page, "建装备工场", NavOn, _colX, _y, _colW, 26f, () => TryBuild(c, Industry.FactoryKind.Armory));
        _y += 30f;
        MakeButton(_page, "建食品加工厂", NavOn, _colX, _y, _colW, 26f, () => TryBuild(c, Industry.FactoryKind.FoodPlant));
        _y += 34f;
        AdvanceBottom();
        Lines("建造会从城市金库扣款，失败会自动退款");

        UseColumn(2);
        Header("说明");
        Lines("工厂给全王国加税基；食品加工厂额外降民怨");
    }
    }
}
