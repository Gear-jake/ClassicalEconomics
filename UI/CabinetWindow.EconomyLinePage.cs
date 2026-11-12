using System;
using EconomyMod.Core;
using EconomyMod.Core.Cabinet;
using EconomyMod.Core.Market;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【R5.5 显示 + 下令】内阁第 7 页「经济线」：把古典合法的两个机制（榷令 / 政策执行度）
    /// 的**真实状态**摆出来，并给出一个**下令**按钮（专营令）。
    ///
    /// 【D6 · 2026-11-12 用户裁定】「国债」「皇店（王室专营）」古典时代没有这个概念 ⇒ 整体移除：
    /// 第 ① 块（国债/欠息）与第 ④ 块（王室专营收购比例）连同 `NationDebt` / `RoyalVenture`
    /// 两个引擎一起删除。剩下的**专营令**即古典的「榷令」，是合法的。
    ///
    /// 纪律：
    ///   · 这一页是**唯一**的写入口（下令），除此之外全是只读展示；
    ///   · 所有数字都读引擎的真实接口（NationMonopoly / PolicyEnforcement / CabinetPressure），
    ///     不复算、不估算 —— 展示与生效必须同源，否则玩家看到的和实际生效的会不一致；
    ///   · 未认领国家时整页只显示一行提示（不给任何可点按钮）。
    /// </summary>
    public partial class CabinetWindow
    {
        private void BuildEconomyLinePage()
        {
            long kid = NationEngine.NationKingdomId;
            var kingdom = kid != 0L ? GameHelpers.FindKingdom(kid) : null;
            var cfg = UnrestConfig.Instance;

            AddLine(UIHelpers.Lf("cabinet_nation", NationEngine.NationName), UIStyles.Gold, 14f);
            AddDivider(DividerColor);
            if (kingdom == null)
            {
                AddLine(UIHelpers.L("cab_econ_no_nation"), Muted, 12f);
                return;
            }

            // ① 专营令（R5.2，可下令）—— 古典的「榷令」
            AddLine(UIHelpers.L("cab_econ_monopoly_title"), UIStyles.Gold, 12f);
            string good = NationMonopoly.Of(kingdom);
            if (string.IsNullOrEmpty(good))
                AddLine(UIHelpers.L("cab_econ_monopoly_none"), Muted, 12f);
            else
                AddLine(UIHelpers.Lf("cab_econ_monopoly_line", SpecialtyName(good),
                    (NationMonopoly.Rate() * 100f).ToString("F0")), UIStyles.Info, 12f);
            var rowM = NewRow(1, 28f, fill: true);
            AddRowButton(rowM, UIHelpers.L("cab_econ_monopoly_btn"), BtnColor, () =>
            {
                string next = CycleMonopoly(kingdom);
                GameHelpers.NotifyLocalized("cab_econ_monopoly_toast",
                    string.IsNullOrEmpty(next) ? UIHelpers.L("cab_econ_monopoly_none_word") : SpecialtyName(next));
                RefreshNow();
            }, 220f);
            AddDivider(DividerColor);

            // ③ 政策执行度（R5.3，只读）
            AddLine(UIHelpers.L("cab_econ_enforce_title"), UIStyles.Gold, 12f);
            float e = PolicyEnforcement.OfId(kid);
            int controlPct = (int)Math.Round(PolicyEnforcement.AverageControl(kingdom) * 100.0);
            int pressure = CabinetPressure.Get(kingdom);
            AddLine(UIHelpers.Lf("cab_econ_enforce_line", (int)Math.Round(e * 100.0), controlPct, pressure),
                e >= 0.95f ? UIStyles.Positive : UIStyles.Info, 12f);
            AddDivider(DividerColor);

            // ④ 地图军队名牌（2026-10-18，会话开关）
            //    做法照 0.22 DLC：拆掉开发者模式门槛 + 把原版军队旁数字换成"名称 + 数量"。
            AddLine(UIHelpers.L("cab_econ_armylabel_title"), UIStyles.Gold, 12f);
            AddLine(UIHelpers.Lf("cab_econ_armylabel_line",
                    UIHelpers.L(Core.Military.ArmyRegistry.MapLabelEnabled ? "cab_econ_on" : "cab_econ_off")),
                Core.Military.ArmyRegistry.MapLabelEnabled ? UIStyles.Positive : Muted, 12f);
            var rowL = NewRow(1, 28f, fill: true);
            AddRowButton(rowL, UIHelpers.L("cab_econ_armylabel_btn"), BtnColor, () =>
            {
                Core.Military.ArmyRegistry.MapLabelEnabled = !Core.Military.ArmyRegistry.MapLabelEnabled;
                GameHelpers.NotifyLocalized("cab_econ_armylabel_toast",
                    UIHelpers.L(Core.Military.ArmyRegistry.MapLabelEnabled ? "cab_econ_on" : "cab_econ_off"));
                RefreshNow();
            }, 220f);
            AddLine(UIHelpers.L("cab_econ_armylabel_hint"), Muted, 11f);
        }

        /// <summary>特产显示名（缺本地化时回退 id）。</summary>
        private static string SpecialtyName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "-";
            string key = "specialty_" + id;
            string name = UIHelpers.L(key);
            return name == key ? id : name;
        }

        /// <summary>专营令循环：无 → 各特产 → 无。返回切换后的专营特产 id（空 = 已撤销）。</summary>
        private static string CycleMonopoly(Kingdom kingdom)
        {
            int count = SpecialtyCatalog.Count;
            var ids = new string[count + 1];
            ids[0] = null;                                  // 第 0 档 = 不下令
            for (int i = 0; i < count; i++)
            {
                var def = SpecialtyCatalog.At(i);
                ids[i + 1] = def != null ? def.Id : null;
            }
            string cur = NationMonopoly.Of(kingdom);
            int idx = 0;
            for (int i = 0; i < ids.Length; i++)
            {
                if (string.Equals(ids[i], cur, StringComparison.Ordinal)) { idx = i; break; }
            }
            string next = ids[(idx + 1) % ids.Length];
            NationMonopoly.Set(kingdom, next);
            return next;
        }
    }
}