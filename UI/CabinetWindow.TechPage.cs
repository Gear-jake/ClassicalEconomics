using System;
using EconomyMod.Core;
using EconomyMod.Core.Tech;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【Wave6】内阁第 6 页「时代」：科技线路的全部可操作面。
    ///
    /// 为什么必须有这一页：科技的所有效果（换装 / 兵种特质 / 工厂 / 商业政策）都自动跑，
    /// 但玩家**没法指定**研究哪个节点、投多少钱、造哪座工厂、开哪条政策 —— 那些都需要按钮。
    /// 本页是科技线路**唯一**的写入口，其余全是只读展示（与既有「经济线」页同一纪律）。
    ///
    /// 数据全部读引擎真实接口（TechLine / Factory / TechPolicy），不复算、不估算。
    /// </summary>
    public partial class CabinetWindow
    {
        private void BuildTechPage()
        {
            long kid = NationEngine.NationKingdomId;
            var kingdom = kid != 0L ? GameHelpers.FindKingdom(kid) : null;
            if (kingdom == null)
            {
                AddLine(UIHelpers.L("cab_tech_no_nation"), Muted, 12f);
                return;
            }

            int stage = TechLine.StageOf(kingdom);
            int unlocked = TechLine.UnlockedCountOf(kingdom);
            long points = TechLine.PointsOf(kingdom);
            int nextCost = TechLine.NextCostOf(kingdom);

            AddLine(UIHelpers.Lf("cab_tech_status",
                TechStageName(stage), unlocked, TechCatalog.NodeCount, points, nextCost), UIStyles.Gold, 12f);
            AddDivider(DividerColor);

            // ① 立即投入（国库 → 首都，换研究点）
            var rowInvest = NewRow(2, 28f, fill: true);
            AddRowButton(rowInvest, UIHelpers.L("cab_tech_invest_btn"), BtnGood, () =>
            {
                long spent = TechLine.Invest(kingdom, 200L);
                GameHelpers.NotifyLocalized(spent > 0L ? "cab_tech_ok" : "cab_tech_fail");
                RefreshNow();
            }, 200f);
            AddRowButton(rowInvest, UIHelpers.L("cab_tech_build_btn"), BtnColor, () =>
            {
                var capital = CapitalOf(kingdom);
                if (capital == null) return;
                bool built = Core.Industry.Factory.Build(capital, Core.Industry.FactoryKind.MetalWorks);
                GameHelpers.NotifyLocalized(built ? "cab_tech_ok" : "cab_tech_fail");
                RefreshNow();
            }, 200f);
            AddDivider(DividerColor);

            // ② 三序列：阶位 + 下一节点 + 解锁按钮
            AddLine(UIHelpers.L("cab_tech_branch_title"), UIStyles.Gold, 12f);
            AddBranchRow(kingdom, TechBranch.Industry);
            AddBranchRow(kingdom, TechBranch.Finance);
            AddBranchRow(kingdom, TechBranch.Military);
            AddDivider(DividerColor);

            // ③ 工厂（首都建造，建造费从城库出）
            AddLine(UIHelpers.L("cab_tech_factory_title"), UIStyles.Gold, 12f);
            var capital = CapitalOf(kingdom);
            if (capital == null)
            {
                AddLine(UIHelpers.L("cab_tech_no_capital"), Muted, 12f);
            }
            else
            {
                AddFactoryRow(capital, Core.Industry.FactoryKind.MetalWorks);
                AddFactoryRow(capital, Core.Industry.FactoryKind.Armory);
                AddFactoryRow(capital, Core.Industry.FactoryKind.FoodPlant);
            }
            AddDivider(DividerColor);

            // ④ 商业政策（四条开关）
            AddLine(UIHelpers.L("cab_tech_policy_title"), UIStyles.Gold, 12f);
            AddPolicyRow(kingdom, TechPolicyKind.Tariff);
            AddPolicyRow(kingdom, TechPolicyKind.Stabilize);
            AddPolicyRow(kingdom, TechPolicyKind.MonopolyPlus);
            AddPolicyRow(kingdom, TechPolicyKind.Conscription);
        }

        private void AddBranchRow(Kingdom kingdom, TechBranch branch)
        {
            int tier = TechLine.TierOf(kingdom, branch);
            string nodeName = tier >= TechCatalog.TierCount ? UIHelpers.L("cab_tech_maxed")
                : TechCatalog.NodeNameOf(branch, tier + 1);
            int cost = tier >= TechCatalog.TierCount ? 0 : TechLine.CostOf(kingdom, branch, tier + 1);
            var row = NewRow(2, 26f, fill: true);
            AddRowButton(row, UIHelpers.Lf("cab_tech_branch_line",
                TechCatalog.BranchNameOf(branch), tier, nodeName, cost), BtnColor, () =>
            {
                if (tier >= TechCatalog.TierCount) return;
                bool ok = TechLine.Unlock(kingdom, branch, tier + 1);
                GameHelpers.NotifyLocalized(ok ? "cab_tech_ok" : "cab_tech_fail");
                RefreshNow();
            }, 300f);
        }

        private void AddFactoryRow(City capital, Core.Industry.FactoryKind kind)
        {
            bool built = Core.Industry.Factory.Has(capital, kind);
            var row = NewRow(1, 26f, fill: true);
            AddRowButton(row, UIHelpers.Lf("cab_tech_factory_line",
                UIHelpers.L(Core.Industry.Factory.NameOf(kind) == "金属工场" ? "cab_tech_factory_metal"
                    : Core.Industry.Factory.NameOf(kind) == "装备工场" ? "cab_tech_factory_armory" : "cab_tech_factory_food"),
                Core.Industry.Factory.CostOf(kind), built ? 1 : 0), built ? BtnColor : BtnGood, () =>
            {
                if (built) return;
                bool ok = Core.Industry.Factory.Build(capital, kind);
                GameHelpers.NotifyLocalized(ok ? "cab_tech_ok" : "cab_tech_fail");
                RefreshNow();
            }, 320f);
        }

        private void AddPolicyRow(Kingdom kingdom, TechPolicyKind kind)
        {
            bool can = TechPolicy.TierOk(kingdom, kind);
            bool on = TechPolicy.IsOn(kingdom, kind);
            var row = NewRow(1, 26f, fill: true);
            AddRowButton(row, UIHelpers.Lf("cab_tech_policy_line",
                UIHelpers.L(TechPolicy.KeyOf(kind)),
                UIHelpers.L(on ? "cab_tech_policy_on" : "cab_tech_policy_off"),
                can ? 1 : 0), on ? BtnGood : (can ? BtnColor : BtnBad), () =>
            {
                if (!can) return;
                TechPolicy.Toggle(kingdom, kind);
                RefreshNow();
            }, 300f);
        }

        /// <summary>从原版王国窗口的「科技」页签进来：直接切到本页并刷新。</summary>
        internal void OpenOnTechPage()
        {
            _page = CabinetPage.Tech;
            RefreshNow();
        }

        private static City CapitalOf(Kingdom kingdom)
        {
            try { return kingdom != null ? kingdom.capital : null; } catch (Exception) { return null; }
        }

        private static string TechStageName(int stage)
        {
            return UIHelpers.L(stage >= 2 ? "cab_tech_stage_2" : stage >= 1 ? "cab_tech_stage_1" : "cab_tech_stage_0");
        }
    }
}
