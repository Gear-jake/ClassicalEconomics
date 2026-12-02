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
    /// <summary>城市面板 · 关系页（跳转原版窗口） 分区（从 CityPanelWindow 拆出）。</summary>
    public partial class CityPanelWindow
    {
    private void BuildRelations(City c)
    {
        Header("关系");
        LinkRow("所属王国", Safe(() => c.kingdom != null ? GameHelpers.SafeKingdomName(c.kingdom) : "-"),
            () => { try { if (c.kingdom != null) { SelectedMetas.selected_kingdom = c.kingdom; ScrollWindow.showWindow("kingdom"); } } catch (Exception) { } },
            c.kingdom, "kingdom");
        LinkRow("文化", Safe(() => c.kingdom != null && c.kingdom.culture != null ? c.kingdom.culture.name : "-"),
            () => { try { if (c.kingdom != null && c.kingdom.culture != null) { SelectedMetas.selected_culture = c.kingdom.culture; ScrollWindow.showWindow("culture"); } } catch (Exception) { } },
            c.kingdom != null ? c.kingdom.culture : null, "culture");
        LinkRow("宗教", Safe(() => c.kingdom != null && c.kingdom.religion != null ? c.kingdom.religion.name : "-"),
            () => { try { if (c.kingdom != null && c.kingdom.religion != null) { SelectedMetas.selected_religion = c.kingdom.religion; ScrollWindow.showWindow("religion"); } } catch (Exception) { } },
            c.kingdom != null ? c.kingdom.religion : null, "religion");
        LinkRow("语言", Safe(() => c.kingdom != null && c.kingdom.language != null ? c.kingdom.language.name : "-"),
            () => { try { if (c.kingdom != null && c.kingdom.language != null) { SelectedMetas.selected_language = c.kingdom.language; ScrollWindow.showWindow("language"); } } catch (Exception) { } },
            c.kingdom != null ? c.kingdom.language : null, "language");

        UseColumn(1);
        Header("国王");
        LinkRow("国王", Safe(() => c.kingdom != null && c.kingdom.king != null ? c.kingdom.king.getName() : "-"),
            () => JumpActor(c.kingdom != null ? c.kingdom.king : null),
            c.kingdom != null ? c.kingdom.king : null, "unit");
        LinkRow("城主", Safe(() => c.leader != null ? c.leader.getName() : "-"),
            () => JumpActor(c.leader), c.leader, "unit");
        UseColumn(2);
        Header("提示");
        Lines("点关系行可直接打开对应原版窗口");
    }
    }
}
