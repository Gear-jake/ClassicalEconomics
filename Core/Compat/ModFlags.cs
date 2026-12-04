using System;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-04 · 兼容 W-A】把「有没有某个外部模组」收敛成**逐模组谓词**。
    ///
    /// 为什么不再用 CompatMode.Active 这种全局总闸：七份侦察报告里有三份（AW3 / 帝国盒子 / Civilizations）
    /// 独立指出「全局总闸粒度太粗」——装外交大修也判成帝盒模式的旧 bug 就是同一类。
    /// 现在每一处让位/夺舍只在**它自己那一家**在场时生效。
    ///
    /// 判据沿用 CompatMode 的纪律：**只按程序集名做纯文本匹配，绝不引用/加载第三方类型**，
    /// 命中一次永久缓存（程序集不会卸载），绝不抛异常。
    /// </summary>
    internal static class ModFlags
    {
        private static readonly string[][] Tokens =
        {
            new[] { "ancientwarfare" },              // 春秋 AW3
            new[] { "empirecraft" },                 // 帝国盒子
            new[] { "diplomacyoverhaul", "diplomacy_overhaul" },
            new[] { "earlymodern", "earlymordenwar" },
            new[] { "civilizations" },
            new[] { "sakuga" },                      // Combat Gods
            new[] { "worldfall" },
        };

        private static readonly bool[] _hit = new bool[Tokens.Length];
        private static readonly bool[] _scanned = new bool[Tokens.Length];
        private static int _assemblyCount = -1;

        internal static bool Aw3 { get { return Probe(0); } }
        internal static bool Empirecraft { get { return Probe(1); } }
        internal static bool Diplomacy { get { return Probe(2); } }
        internal static bool ModernWar { get { return Probe(3); } }
        internal static bool Civilizations { get { return Probe(4); } }
        internal static bool CombatGods { get { return Probe(5); } }
        internal static bool Worldfall { get { return Probe(6); } }

        private static bool Probe(int pIndex)
        {
            try
            {
                if (_hit[pIndex]) return true;
                // 程序集数量变了才重扫（新模组载入后会自动跟上），否则用缓存结果。
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                if (_scanned[pIndex] && asms.Length == _assemblyCount) return false;
                _assemblyCount = asms.Length;
                var names = Tokens[pIndex];
                for (int i = 0; i < asms.Length; i++)
                {
                    string n = null;
                    try { n = asms[i].GetName().Name; } catch (Exception) { }
                    if (string.IsNullOrEmpty(n)) continue;
                    for (int k = 0; k < names.Length; k++)
                    {
                        if (n.IndexOf(names[k], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _hit[pIndex] = true;
                            _scanned[pIndex] = true;
                            return true;
                        }
                    }
                }
                _scanned[pIndex] = true;
                return false;
            }
            catch (Exception) { return false; }
        }

        /// <summary>一行诊断：`AW3=0 帝盒=1 外交=0 近代=0 Civ=1 CG=1 WF=1`。</summary>
        internal static string Line()
        {
            return "AW3=" + (Aw3 ? 1 : 0) + " 帝盒=" + (Empirecraft ? 1 : 0) + " 外交=" + (Diplomacy ? 1 : 0)
                + " 近代=" + (ModernWar ? 1 : 0) + " Civ=" + (Civilizations ? 1 : 0)
                + " CG=" + (CombatGods ? 1 : 0) + " WF=" + (Worldfall ? 1 : 0);
        }
    }
}