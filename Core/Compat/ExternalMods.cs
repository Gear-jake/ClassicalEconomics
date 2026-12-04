using System;
using System.Collections.Generic;

namespace EconomyMod.Core.Compat
{
    /// <summary>外部模组标识（只加不改，顺序即稳定 id）。</summary>
    internal enum ExternalMod
    {
        Diba = 0,        // 帝盒 EMPIRECRAFT
        DiploOverhaul = 1, // 外交大修
        ModernWar = 2,   // 近代战争
        Yamato = 3,      // 大和民族
        // 【2026-12-04 兼容战役】新增四家（只加不改，顺序即稳定 id）
        Aw3 = 4,         // 春秋 AncientWarfare3
        Civilizations = 5,
        CombatGods = 6,
        Worldfall = 7,
    }

    /// <summary>能力：上层只问"有没有这个能力"，不问"它是哪个模组的第几个方法"。</summary>
    internal enum Cap
    {
        Treasury = 0,      // 能读写别国/玩家金库
        Policy = 1,        // 政策/政体数据
        Ledger = 2,        // 账本/桑基图
        ArmyEquipment = 3, // 军队换装
        Docks = 4,         // 港口/码头
        Culture = 5,       // 文化/宗教扩展
    }

    /// <summary>统一的"可能失败"结果：不许再静默吞掉。</summary>
    internal struct Outcome<T>
    {
        internal bool Ok;
        internal T Value;
        internal string Reason;

        internal static Outcome<T> Good(T v) { return new Outcome<T> { Ok = true, Value = v }; }
        internal static Outcome<T> Fail(string why) { return new Outcome<T> { Ok = false, Value = default(T), Reason = why }; }
    }

    /// <summary>
    /// 外部模组 adapter 的 interface。**这是唯一允许访问第三方模组反射的地方**（seam）。
    /// 实现方：每个受支持模组一个 adapter；缺失时由 NoopAdapter 顶着，行为=能力全无。
    /// </summary>
    internal interface IExternalMod
    {
        ExternalMod Id { get; }
        string DisplayName { get; }
        bool Present { get; }
        string Version { get; }
        bool Has(Cap cap);
        /// <summary>探测：启动时调一次，缓存结果；返回 false 表示"装了但版本不达标"。</summary>
        bool Probe();
    }

    /// <summary>能力查询门面：上层只碰这个类。</summary>
    internal static class ExternalMods
    {
        private static readonly List<IExternalMod> _mods = new List<IExternalMod>(4);
        private static bool _probed;
        // 【2026-12-04】按枚举总量分配：原来是钉死 4，扩枚举会直接下标越界（侦察报告 P0-6）。
        private static readonly string[] _health = new string[8];

        internal static void Register(IExternalMod mod)
        {
            if (mod == null) return;
            for (int i = 0; i < _mods.Count; i++) if (_mods[i].Id == mod.Id) return;
            _mods.Add(mod);
        }

        internal static void ProbeAll()
        {
            if (_probed) return;
            _probed = true;
            for (int i = 0; i < _mods.Count; i++)
            {
                bool ok = false;
                try { ok = _mods[i].Probe(); } catch (Exception) { ok = false; }
                if ((int)_mods[i].Id >= _health.Length) continue;   // 扩容护栏
            _health[(int)_mods[i].Id] = _mods[i].DisplayName + "=" + (ok ? ("ok/" + _mods[i].Version) : (_mods[i].Present ? "version-too-low" : "absent"));
            }
        }

        internal static bool Has(ExternalMod id, Cap cap)
        {
            ProbeAll();
            for (int i = 0; i < _mods.Count; i++)
                if (_mods[i].Id == id)
                {
                    try { return _mods[i].Present && _mods[i].Has(cap); } catch (Exception) { return false; }
                }
            return false;
        }

        internal static IExternalMod Get(ExternalMod id)
        {
            for (int i = 0; i < _mods.Count; i++) if (_mods[i].Id == id) return _mods[i];
            return null;
        }

        /// <summary>一行健康表，启动时打日志、设置页可展示。</summary>
        internal static string HealthLine()
        {
            ProbeAll();
            var parts = new List<string>(4);
            for (int i = 0; i < _health.Length; i++) if (!string.IsNullOrEmpty(_health[i])) parts.Add(_health[i]);
            return parts.Count == 0 ? "无外部模组" : string.Join(" · ", parts.ToArray());
        }
    }
}
