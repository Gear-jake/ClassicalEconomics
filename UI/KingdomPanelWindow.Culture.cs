using System;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Tech = EconomyMod.Core.Tech;
using Treasury = EconomyMod.Core.Treasury;
using Cabinet = EconomyMod.Core.Cabinet;
using Market = EconomyMod.Core.Market;
using Data = EconomyMod.Core.Data;
using Industry = EconomyMod.Core.Industry;
using Integration = EconomyMod.Core.Integration;

namespace EconomyMod.UI
{
    /// <summary>王国面板 · 文化页（宗教+书籍+政策） 分区（从 KingdomPanelWindow 拆出，保持 partial 成员可直接访问）。</summary>
    public partial class KingdomPanelWindow
    {
    private void BuildCulture(Kingdom k)
    {
        // 【2026-11-26 用户决定】宗教与书籍两套系统整块移除（与其他模组冲突），本页只留海贸与地图设置。
        Header("海运");
        UseColumn(1);
        UseColumn(2);
        Header("政策 · 海运");
        Row("航海法案", Core.Trade.SeaTrade.HasPolicy(k, Core.Trade.SeaTrade.PolicyNavigationAct) ? "施行" : "未施行");
        Row("禁运", Core.Trade.SeaTrade.HasPolicy(k, Core.Trade.SeaTrade.PolicyEmbargo) ? "施行" : "未施行");
        Sep();
        Row("本年风暴", Core.Trade.SeaTrade.StormHits + " 次");
        Row("本盗劫掠", Core.Trade.SeaTrade.PirateHits + " 次", Core.Trade.SeaTrade.PirateHits > 0 ? WideKit.Orange : Muted);
        MakeButton(_page, "名牌字体：" + Core.Map.Hoi4Labels.FontName, new Color(0.24f, 0.27f, 0.32f, 0.95f),
            _colX, _y, _colW, 24f, () =>
            {
                Core.Map.Hoi4Labels.CycleFont();
                RefreshNow();
            });
        _y += 28f;
        AdvanceBottom();
        MakeButton(_page, "宗教改革", new Color(0.30f, 0.24f, 0.14f, 0.95f),
            _colX, _y, _colW, 24f, () =>
            {
                try
                {
                    string newFaith = Core.Faith.ReligionEngine.Reform(k);
                    if (!string.IsNullOrEmpty(newFaith)) Debug.Log("[ClassicalEconomics] 宗教改革 → " + newFaith);
                }
                catch (Exception) { }
                RefreshNow();
            });
        _y += 28f;
        AdvanceBottom();
    }
    }
}
