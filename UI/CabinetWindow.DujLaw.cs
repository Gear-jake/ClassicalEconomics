using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Models;
using UnityEngine;

namespace EconomyMod.UI
{
    /// <summary>
    /// 【2026-10-25 · S2】内阁「法典」页 —— **外交大修在场**时整页替换成它的 12 条政策。
    ///
    /// 用户口径：「法典按照外交大修的法律显示可调节的东西」「帝盒和外交大修冲突，只考虑有外交大修的情况」。
    ///
    /// 数据全部走 <see cref="EconomyMod.Core.Compat.DujMetrics"/>（反射、fail-soft）：
    /// · 政策清单：`Policies.All` → 按它自己的 `PolicyTab`（0 内政 / 1 军事 / 2 外交）分组；
    /// · 每档显示名：`Policy.OptionName(kingdom, i)`（它自己的六语键，自动处理共和国变体）；
    /// · 可点性：`Policy.active` / `Policy.shown(kingdom)` / `CanPropose(kingdom)`；
    /// · 改档：`Parliament.Enact(kingdom, Bill{policy, option, player:true})`
    ///   —— 与它自己议会窗口「锁定并立即生效」是**同一个入口**，不是我们发明的后门；
    /// · 锁：`Parliament.Locked / SetLocked`（锁定后议会不再起草改它的议案）。
    ///
    /// 纪律：任何反射失败都只让**那一行**显示 `cabinet_law_duj_na` 或跳过，
    /// 绝不整页消失、绝不抛异常（门禁 tools/Test-DujYield.ps1 断言）。
    /// </summary>
    public partial class CabinetWindow
    {
        /// <summary>政策行缓冲（每次重建清空，避免每帧分配）。</summary>
        private readonly List<Core.Compat.DujMetrics.PolicyRow> _dujRows =
            new List<Core.Compat.DujMetrics.PolicyRow>(16);

        /// <summary>
        /// 取外交大修自己的本地化文本：先问游戏本地化表（它把键注册在 `LocalizedTextManager` 里），
        /// 再退回我们自己的表，最后原样返回键名（**绝不返回空白**，否则界面出现空按钮）。
        /// </summary>
        private static string DujText(string pKey)
        {
            if (string.IsNullOrEmpty(pKey)) return "";
            try
            {
                if (LocalizedTextManager.stringExists(pKey))
                {
                    string s = LocalizedTextManager.getText(pKey);
                    if (!string.IsNullOrEmpty(s) && s != pKey) return s;
                }
            }
            catch (System.Exception) { }
            try
            {
                string s = UIHelpers.L(pKey);
                if (!string.IsNullOrEmpty(s) && s != pKey) return s;
            }
            catch (System.Exception) { }
            return pKey;
        }

        /// <summary>S2 的法典页：外交大修的政策清单（可调）+ 议会抬头 + 国库/天命。</summary>
        private void BuildDujLawPage(Kingdom pKingdom)
        {
            AddLine(UIHelpers.Lf("cabinet_law_duj_title", GameHelpers.SafeKingdomName(pKingdom)), UIStyles.Gold, 13f);

            bool parliament = Core.Compat.DujMetrics.ParliamentEnabled;
            AddLine(UIHelpers.L(parliament ? "cabinet_law_duj_parl_on" : "cabinet_law_duj_parl_off"),
                parliament ? UIStyles.TextPrimary : UIStyles.Warning, 12f);

            int seats;
            string ruling;
            if (Core.Compat.DujMetrics.TryParliamentHead(pKingdom, out seats, out ruling))
            {
                AddLine(UIHelpers.Lf("cabinet_law_duj_head", seats,
                        string.IsNullOrEmpty(ruling) ? "—" : ruling), UIStyles.Info, 12f);
            }

            _dujRows.Clear();
            string error;
            if (!Core.Compat.DujMetrics.TryPolicies(pKingdom, _dujRows, out error) || _dujRows.Count == 0)
            {
                AddLine(UIHelpers.L("cabinet_law_duj_na"), UIStyles.Warning, 12f);
                return;
            }

            AddDivider(DividerColor);
            // 页签 0 内政 / 1 军事 / 2 外交 —— 顺序照它 `PolicyTab` 的枚举顺序，**不写死条目**。
            for (int tab = 0; tab < 3; tab++)
            {
                // 军事页签在它的军事系统关掉时整块不出现（那些政策本来就不生效）
                if (tab == 1 && !Core.Compat.DujMetrics.MilitaryEnabled) continue;
                int count = 0;
                for (int i = 0; i < _dujRows.Count; i++) if (_dujRows[i].Tab == tab) count++;
                if (count == 0) continue;
                AddLine(UIHelpers.L("cabinet_law_duj_tab_" + tab), UIStyles.Gold, 12f);
                for (int i = 0; i < _dujRows.Count; i++)
                {
                    if (_dujRows[i].Tab != tab) continue;
                    BuildDujPolicyRow(pKingdom, _dujRows[i]);
                }
            }

            AddDivider(DividerColor);
            int treasury;
            if (Core.Compat.DujMetrics.TryTreasury(pKingdom, out treasury))
                AddLine(UIHelpers.Lf("cabinet_law_duj_treasury", treasury), UIStyles.Info, 12f);
            int phase;
            float mandate;
            int damage;
            if (Core.Compat.DujMetrics.TryCycle(pKingdom, out phase, out mandate, out damage))
                AddLine(UIHelpers.Lf("cabinet_law_duj_cycle", (int)mandate, damage), UIStyles.Info, 12f);
        }

        /// <summary>一条政策：名字一行 + 档位按钮一列 + 锁定按钮。点了当场生效并重建本页。</summary>
        private void BuildDujPolicyRow(Kingdom pKingdom, Core.Compat.DujMetrics.PolicyRow pRow)
        {
            AddLine(DujText(pRow.Id), pRow.Active ? UIStyles.TextPrimary : Muted, 12f);

            int n = Mathf.Max(1, pRow.Count);
            GameObject row = NewRow(n + 1, 30f, fill: true);
            bool clickable = pRow.Active && pRow.CanPropose;
            for (int o = 0; o < n; o++)
            {
                int option = o;
                object handle = pRow.Handle;
                bool on = pRow.Current == o;
                AddRowButton(row, DujText(pRow.Options[o]), on ? TabOn : TabOff, () =>
                {
                    if (!clickable) return;
                    if (Core.Compat.DujMetrics.TryEnact(pKingdom, handle, option)) DoRefreshNow();
                }, 100f, true);
            }

            bool locked = pRow.Locked;
            object lockHandle = pRow.Handle;
            AddRowButton(row, UIHelpers.L(locked ? "cabinet_law_duj_unlock" : "cabinet_law_duj_lock"),
                locked ? TabOn : TabOff, () =>
                {
                    if (Core.Compat.DujMetrics.TrySetLocked(pKingdom, lockHandle, !locked)) DoRefreshNow();
                }, 90f);
        }
    }
}
