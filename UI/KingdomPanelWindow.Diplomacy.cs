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
    /// <summary>王国面板 · 外交页（战争/联盟/商路/关系）。</summary>
    public partial class KingdomPanelWindow
    {
    private void BuildDiplomacy(Kingdom k)
    {
        Header("战争（进行中）");
        int wars = 0;
        try
        {
            var list = World.world != null && World.world.wars != null ? World.world.wars.list : null;
            if (list != null)
                for (int i = 0; i < list.Count && wars < 6; i++)
                {
                    var w = list[i];
                    if (w == null || w.isRekt()) continue;
                    // 【2026-11-17】结束的战争（winner≠Nobody）不再计入「正在交战」
                    if (w.data != null && w.data.winner != WarWinner.Nobody) continue;
                    bool mine = false;
                    try { mine = w.hasKingdom(k); } catch (Exception) { }
                    if (!mine) continue;
                    wars++;
                    // 【2026-11-18】按原版战争的读法展示「攻方 vs 守方」，而不是「一个国家一行」；
                    // 点一行直接开原版战争窗口（SelectedMetas.selected_war + showWindow("war")）。
                    Kingdom atk = null, def = null;
                    try { atk = w.main_attacker; def = w.main_defender; } catch (Exception) { }
                    string aName = atk != null ? GameHelpers.SafeKingdomName(atk) : "?";
                    string dName = def != null ? GameHelpers.SafeKingdomName(def) : "?";
                    var warRef = w;
                    LinkRow("攻 " + aName, dName + " 守", () =>
                    {
                        try
                        {
                            SelectedMetas.selected_war = warRef;
                            _suppressUntil = Time.unscaledTime + 8f;
                            _suppressShowUntil = Time.unscaledTime + 8f;
                            Core.UIPanelGate.Suppress(8f);
                            Hide();
                            ScrollWindow.showWindow("war");
                        }
                        catch (Exception) { }
                    }, warRef, "war");
                }
        }
        catch (Exception) { }
        if (wars == 0) Lines("当前没有战争");
        Sep();
        Header("商路");
        Row("港口", Core.Trade.SeaTrade.PortsOf(k) + " 座", Core.Trade.SeaTrade.PortsOf(k) > 0 ? Cyan : Muted);
        Row("航线", Core.Trade.SeaTrade.RoutesOf(k) + " 条");
        Row("年海运收益", Core.Trade.SeaTrade.RouteIncomeOf(k).ToString("N0") + " 金", Gold);
        MakeButton(_page, Core.Trade.SeaTrade.HasPolicy(k, Core.Trade.SeaTrade.PolicyNavigationAct) ? "航海法案：开" : "航海法案：关",
            Core.Trade.SeaTrade.HasPolicy(k, Core.Trade.SeaTrade.PolicyNavigationAct) ? NavOn : NavOff,
            _colX, _y, _colW, 26f, () =>
            {
                Core.Trade.SeaTrade.TogglePolicy(k, Core.Trade.SeaTrade.PolicyNavigationAct);
                RefreshNow();
            });
        _y += 30f;
        MakeButton(_page, Core.Trade.SeaTrade.HasPolicy(k, Core.Trade.SeaTrade.PolicyEmbargo) ? "禁运：开" : "禁运：关",
            Core.Trade.SeaTrade.HasPolicy(k, Core.Trade.SeaTrade.PolicyEmbargo) ? NavOn : NavOff,
            _colX, _y, _colW, 24f, () =>
            {
                Core.Trade.SeaTrade.TogglePolicy(k, Core.Trade.SeaTrade.PolicyEmbargo);
                RefreshNow();
            });
        _y += 28f;
        AdvanceBottom();
        Row("在途商队", Core.Trade.MerchantUnits.LandActive + " 支");
        Row("在途商船", Core.Trade.MerchantUnits.SeaActive + " 艘", Cyan);
        Row("本年到站", Core.Trade.MerchantUnits.ArrivalsThisYear + " 次");
        // 【用户要求】地图上找商队/商船：点一行就把镜头拉过去
        int tripCount = Core.Trade.MerchantUnits.Count;
        int shownTrips = Math.Min(3, tripCount);
        for (int ti = 0; ti < shownTrips; ti++)
        {
            int idx = ti;
            // 【2026-11-29】商队改为虚拟航次后没有单位对象：这里只保留"镜头跟随"，
            // 不再挂人物链接（原来会点开一个"背着背包的人类"）。
            LinkRow(Core.Trade.MerchantUnits.IsSeaAt(idx) ? ("视角跟商船 " + (idx + 1)) : ("视角跟商队 " + (idx + 1)),
                "点此跟随",
                () => { Core.Trade.MerchantUnits.Focus(idx); });
        }
        if (tripCount > shownTrips) Lines("还有 " + (tripCount - shownTrips) + " 支在途（上限见 CaravanGlobalMax）");

        UseColumn(1);
        Header("联盟");
        try
        {
            var a = k.getAlliance();
            if (a == null) Lines("未加入联盟");
            else
            {
                LinkRow("联盟", Safe(() => a.data.name), () => JumpAlliance(k), a, "alliance");
                int n = 0;
                try { n = a.kingdoms_list != null ? a.kingdoms_list.Count : 0; } catch (Exception) { }
                Row("成员", n + " 国");
                Sep();
                if (a.kingdoms_list != null)
                    for (int i = 0; i < a.kingdoms_list.Count && i < 8; i++)
                    {
                        var m = a.kingdoms_list[i];
                        if (m == null) continue;
                        LinkRow(GameHelpers.SafeKingdomName(m), m == k ? "本国" : "成员",
                            () => JumpKingdom(m), m, "kingdom");
                    }
            }
        }
        catch (Exception) { }

        UseColumn(2);
        Header("关系（对其余王国）");
        try
        {
            var all = World.world.kingdoms.list;
            int shown = 0;
            for (int i = 0; i < all.Count && shown < 10; i++)
            {
                var o = all[i];
                if (o == null || o.isRekt() || o == k) continue;
                shown++;
                string state = "和平";
                Color col = Value;
                bool atWar = false;
                try
                {
                    var list = World.world.wars.list;
                    for (int wi = 0; wi < list.Count; wi++)
                    {
                        var w = list[wi];
                        if (w == null || w.isRekt()) continue;
                        if (w.data != null && w.data.winner != WarWinner.Nobody) continue;
                        if (w.hasKingdom(k) && w.hasKingdom(o)) { atWar = true; break; }
                    }
                }
                catch (Exception) { }
                if (atWar) { state = "战争"; col = WideKit.Red; }
                else
                {
                    bool ally = false;
                    try { var a1 = k.getAlliance(); var a2 = o.getAlliance(); ally = a1 != null && a1 == a2; } catch (Exception) { }
                    bool tw = false;
                    try { tw = Core.Trade.TradeWar.IsTradeWar(k, o); } catch (Exception) { }
                    if (ally) { state = "盟友"; col = Cyan; }
                    else if (tw) { state = "贸易战"; col = WideKit.Orange; }
                }
                LinkRow(GameHelpers.SafeKingdomName(o), state,
                    () => { try { SelectedMetas.selected_kingdom = o; } catch (Exception) { } }, o, "kingdom");
            }
        }
        catch (Exception) { }

        List<Kingdom> vassals;
        if (KingdomPanelLegacyAdapters.TryGetVassals(k, out vassals))
        {
            UseColumn(2);
            Sep();
            Header("外交大修附庸");
            if (vassals.Count == 0) Lines("无附庸");
            for (int vi = 0; vi < vassals.Count; vi++)
            {
                var vassal = vassals[vi];
                if (vassal == null || vassal.isRekt()) continue;
                LinkRow(GameHelpers.SafeKingdomName(vassal), "附庸  →", () => JumpKingdom(vassal), vassal, "kingdom");
            }
        }
    }
    }
}
