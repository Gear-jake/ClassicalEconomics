using System;
using EconomyMod.Core.Market;
using EconomyMod.Models;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【R5.2 专营令】对某一种特产下专营令：该国境内该特产的**每一笔城际成交额**里，抽
    /// <c>monopoly_rate</c>（默认 0.15，钳 [0, 0.5]）改道进国库，卖方城按余额少收。
    ///
    /// **守恒铁律**：这是**拆同一笔钱**，不是造钱 ——
    ///   <c>Withdraw(买方城, m) == Deposit(卖方城, m×(1-r)) + Deposit(国库, m×r)</c>
    ///   （两笔存入各自用"余额差"复核实收，差额退回买方；见 NationalMarket 的拆账点）。
    ///
    /// 门控（缺一即整条路径不生效、一行不写）：
    ///   ① `econ_rework_enabled`（总开关）；② `monopoly_enabled`（本机制开关）；
    ///   ③ `treasury_enabled`（国库腿需要国库）。
    ///
    /// 副作用（与设计一致）：被专营特产的生产城所在国每年民怨上升 `monopoly_pressure`（默认 1.5/城/年）
    /// —— "与民争利"要付代价。民怨走 <see cref="CabinetPressure"/> 共同通道（R5.1 已建）。
    ///
    /// 数据落原版 <c>custom_data_long</c>（键 <see cref="SaveSchema.NationMonopoly"/>，随档保存）：
    /// 存的是特产在 <see cref="SpecialtyCatalog"/> 里的**序号 + 1**（0 = 未启用），
    /// 因为存档键只能存 long。本类**只读写这一个键**，不碰任何金库金额 ——
    /// 真转账发生在 NationalMarket 的拆账点。
    /// </summary>
    internal static class NationMonopoly
    {
        private const float FallbackRate = 0.15f;      // monopoly_rate
        private const float FallbackPressure = 1.5f;   // monopoly_pressure

        /// <summary>专营费率（配置钳 [0, 0.5]；无配置时用默认值）。</summary>
        internal static float Rate()
        {
            var c = UnrestConfig.Instance;
            float r = c != null ? c.MonopolyRate : FallbackRate;
            if (r < 0f) r = 0f;
            if (r > 0.5f) r = 0.5f;      // 上限 0.5：再多就不是"抽成"而是没收
            return r;
        }

        /// <summary>被专营生产城的每年民怨增量（配置钳 ≥0）。</summary>
        internal static float PressurePerCity()
        {
            var c = UnrestConfig.Instance;
            float p = c != null ? c.MonopolyPressure : FallbackPressure;
            return p < 0f ? 0f : p;
        }

        /// <summary>三个门槛全开才算"专营机制生效"。</summary>
        internal static bool Enabled()
        {
            var c = UnrestConfig.Instance;
            if (c == null) return false;
            return c.EconReworkEnabled && c.MonopolyEnabled && c.TreasuryEnabled;
        }

        /// <summary>读该国当前被专营的特产 id（空 = 未启用；纯读，不写任何东西）。</summary>
        internal static string Of(Kingdom k)
        {
            if (k == null || k.data == null) return null;
            try
            {
                long v;
                k.data.get(SaveSchema.NationMonopoly, out v);
                if (v <= 0L) return null;
                int idx = (int)v - 1;
                if (idx < 0 || idx >= SpecialtyCatalog.Count) return null;
                var def = SpecialtyCatalog.At(idx);
                return def != null ? def.Id : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>该国是否对指定特产下了专营令（市场拆账的读路径：不满足条件 ⇒ 零改道）。</summary>
        internal static bool IsActiveFor(Kingdom k, string specialtyId)
        {
            if (!Enabled()) return false;
            if (string.IsNullOrEmpty(specialtyId)) return false;
            string cur = Of(k);
            return !string.IsNullOrEmpty(cur) && string.Equals(cur, specialtyId, StringComparison.Ordinal);
        }

        /// <summary>把特产 id 映射成存档用的序号（1 基；找不到返回 0 = 未启用）。</summary>
        internal static long CodeOf(string specialtyId)
        {
            if (string.IsNullOrEmpty(specialtyId)) return 0L;
            for (int i = 0; i < SpecialtyCatalog.Count; i++)
            {
                var def = SpecialtyCatalog.At(i);
                if (def != null && string.Equals(def.Id, specialtyId, StringComparison.Ordinal)) return i + 1L;
            }
            return 0L;
        }

        /// <summary>下/撤专营令：<paramref name="specialtyId"/> 空 = 撤销。返回是否发生了改变。</summary>
        internal static bool Set(Kingdom k, string specialtyId)
        {
            if (k == null || k.data == null) return false;
            long code = CodeOf(specialtyId);
            if (!string.IsNullOrEmpty(specialtyId) && code <= 0L) return false;   // 未知特产 id：拒绝
            long cur;
            try { k.data.get(SaveSchema.NationMonopoly, out cur); } catch (Exception) { cur = 0L; }
            if (cur == code) return false;
            try { k.data.set(SaveSchema.NationMonopoly, code); return true; } catch (Exception) { return false; }
        }

        /// <summary>成交额 <paramref name="amount"/> 里改道国库的份额（未启用/未设令 = 0）。</summary>
        internal static long CutOf(long amount, bool active)
        {
            if (!active || amount <= 0L) return 0L;
            long cut = (long)(amount * (double)Rate());
            if (cut < 0L) cut = 0L;
            if (cut > amount) cut = amount;      // 兜底：抽成不得超过成交额（rate 已钳，双保险）
            return cut;
        }
    }
}