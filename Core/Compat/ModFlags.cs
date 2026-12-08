using System;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-04 建；2026-12-05 加固】逐模组在场谓词。
    ///
    /// 加固原因（用户质疑「误检怎么办」）：原来只按**程序集名子串**判，这有三个真实风险：
    ///   ① 程序集名可能与目录名/模组名不同（AW3 的目录是 `Ancient Warfare 3`，带空格）；
    ///   ② 帝盒的编译产物 DLL 名是中文（`长明火_CHM_EMPIRECRAFT_帝国盒子_`），子串未必命中；
    ///   ③ 纯子串匹配还可能被无关程序集误命中（假阳）。
    /// 现在改成**双证据**：程序集名子串 **或** 该模组的招牌类型在场，二者其一即判在场；
    /// 并且把「是靠哪一条证据命中的」打进日志，误检能被看见而不是靠猜。
    /// </summary>
    internal static class ModFlags
    {
        /// <summary>每家两条证据：程序集名子串 + 招牌类型全名（类型这条更可靠）。</summary>
        private static readonly string[][] Tokens =
        {
            new[] { "ancientwarfare", "ancient warfare" },                                  // 春秋 AW3
            new[] { "empirecraft", "帝国盒子", "empire craft" },                              // 帝国盒子
            new[] { "diplomacyoverhaul", "diplomacy_overhaul", "diplomacy overhaul" },        // 外交大修
            new[] { "earlymodern", "earlymordenwar", "re-earlymordenwar" },                   // 近代战争
            new[] { "civilizations" },                                                        // Civilizations
            new[] { "sakuga" },                                                               // Combat Gods
            new[] { "worldfall" },                                                            // Worldfall
            new[] { "steelatlas", "steel atlas" },                                          // Steel Atlas 钢铁图志
        };

        /// <summary>招牌类型：这些类型一旦能解析到，说明该模组真的加载了（比程序集名可靠）。</summary>
        private static readonly string[][] ProbeTypes =
        {
            new[] { "AncientWarfare3.core.policy.CityEconomyService" },
            new[] { "EmpireCraftWorldLawLibrary", "ExtensionManager`2" },
            new[] { "DiplomacyOverhaul.Core.Plugin" },
            new[] { "MilitaryIndustry" },
            new[] { "Civilizations.Research", "Civilizations.Politics" },
            new[] { "Sakuga.SakugaMod" },
            new[] { "FirstPerson.WorldBoxMod" },
            new[] { "SteelAtlas.ModMain" },
        };

        private static readonly string[] Names =
        { "AW3", "帝国盒子", "外交大修", "近代战争", "Civilizations", "CombatGods", "Worldfall", "SteelAtlas" };

        private static readonly bool[] _hit = new bool[8];
        private static readonly string[] _evidence = new string[8];
        // 【2026-12-05 修】必须**逐个模组**记扫描状态：原来只用一个全局 _scanned，
        //   第一个模组探完就把 _scanned 置真、把 _assemblyCount 记成当前数量，
        //   于是后面六家一进门就「数量没变 ⇒ 直接 false」——全场只剩第一家会被真正扫描。
        //   实机表现就是「装了 Combat Gods 却显示未在场」。
        private static readonly bool[] _scannedIndex = new bool[8];
        private static int _assemblyCount = -1;
        /// <summary>未命中的模组每隔这么久重扫一次（模组可能晚于我们加载）。</summary>
        private static float _nextRescan;

        internal static bool Aw3 { get { return Probe(0); } }
        internal static bool Empirecraft { get { return Probe(1); } }
        internal static bool Diplomacy { get { return Probe(2); } }
        internal static bool ModernWar { get { return Probe(3); } }
        internal static bool Civilizations { get { return Probe(4); } }
        internal static bool CombatGods { get { return Probe(5); } }
        internal static bool Worldfall { get { return Probe(6); } }
        /// <summary>钢铁图志：纯显示层模组（HOI4 风格地图 + 浮动国名 + 战争线），地图类一律让它。</summary>
        internal static bool SteelAtlas { get { return Probe(7); } }

        private static bool Probe(int pIndex)
        {
            try
            {
                if (_hit[pIndex]) return true;

                // 【2026-12-05 代码审查·Critical】热路径快返回：
                //   `IsCivilizedActor()` 每个单位每帧都会问 `ModFlags.CombatGods`，
                //   而下面那句 `AppDomain.GetAssemblies()` **每次都会分配一个数组** ——
                //   放在热路径上就是每帧上千次小分配（GC 压力）。
                //   已得出结论且未到重扫窗口时，直接返回，不碰 GetAssemblies。
                float nowSec = UnityEngine.Time.unscaledTime;
                if (_scannedIndex[pIndex] && nowSec < _nextRescan) return false;

                var asms = AppDomain.CurrentDomain.GetAssemblies();
                if (asms.Length != _assemblyCount)
                {
                    _assemblyCount = asms.Length;
                    for (int r = 0; r < _scannedIndex.Length; r++) _scannedIndex[r] = false;   // 程序集数量变了，全部重扫
                }
                if (_scannedIndex[pIndex]) return false;
                _scannedIndex[pIndex] = true;
                _nextRescan = nowSec + 2f;   // 本轮扫完，2 秒内不再重复扫

                // 证据一：程序集名子串
                var tokens = Tokens[pIndex];
                for (int i = 0; i < asms.Length; i++)
                {
                    string n = null;
                    try { n = asms[i].GetName().Name; } catch (Exception) { }
                    if (string.IsNullOrEmpty(n)) continue;
                    for (int k = 0; k < tokens.Length; k++)
                    {
                        if (n.IndexOf(tokens[k], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _hit[pIndex] = true;
                            _evidence[pIndex] = "asm:" + n;
                            return true;
                        }
                    }
                }

                // 证据二：招牌类型（更可靠；能避开程序集改名/中文 DLL 名）
                var types = ProbeTypes[pIndex];
                for (int i = 0; i < asms.Length; i++)
                {
                    for (int k = 0; k < types.Length; k++)
                    {
                        Type t = null;
                        try { t = asms[i].GetType(types[k], false); } catch (Exception) { }
                        if (t != null)
                        {
                            _hit[pIndex] = true;
                            try { _evidence[pIndex] = "type:" + types[k] + "@" + asms[i].GetName().Name; }
                            catch (Exception) { _evidence[pIndex] = "type:" + types[k]; }
                            return true;
                        }
                    }
                }
                return false;
            }
            catch (Exception) { return false; }
        }

        /// <summary>一行诊断：`AW3=0 帝盒=0 外交=0 近代=0 Civ=1 CG=1 WF=1`。</summary>
        internal static string Line()
        {
            // 【2026-12-05 审查·L-1】改 StringBuilder：原来是字符串 += 拼接（非热路径，但每次调用都会产生一堆临时串）。
            var sb = new System.Text.StringBuilder(96);
            for (int i = 0; i < Names.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(Names[i]).Append('=').Append(Probe(i) ? '1' : '0');
            }
            return sb.ToString();
        }

        /// <summary>
        /// 玩家可读的「当前接入了什么」摘要（设置面板与启动日志共用）。
        /// 只列在场的；都不在场时返回「无外部模组」。
        /// </summary>
        internal static string Adapted()
        {
            string s = "";

            if (Aw3) s += (s.Length > 0 ? "、" : "") + "春秋(税源桥)";
            if (Empirecraft) s += (s.Length > 0 ? "、" : "") + "帝盒(国库只读+市场/军饷让渡)";
            if (Diplomacy) s += (s.Length > 0 ? "、" : "") + "外交大修(账本对照+F5让位)";
            if (ModernWar) s += (s.Length > 0 ? "、" : "") + "近代战争(装备发行让位)";
            if (Civilizations) s += (s.Length > 0 ? "、" : "") + "Civilizations(只读桥+面板)";
            if (CombatGods) s += (s.Length > 0 ? "、" : "") + "CombatGods(召唤兽过滤)";
            if (Worldfall) s += (s.Length > 0 ? "、" : "") + "Worldfall(3D面板·暂停)";
            return s.Length == 0 ? "无外部模组" : s;
        }

        /// <summary>
        /// 【2026-12-06 用户拍板】会**重排/重画原版国家窗口**的大型模组是否在场。
        ///
        /// 这四家（春秋 AW3 / 帝国盒子 / 近代战争 / 外交大修）都会改写 KingdomWindow 的行与页签，
        /// 我们的「王国面板」是**寄宿**在原版窗口里重排内容的，两边同时改同一块界面必然互相踩。
        /// 用户口径：这种时候**整个停用我们的王国面板**，用原版面板 + 我们的附加面板（内阁/侧栏）。
        /// </summary>
        internal static bool BigModReworksKingdomWindow
        {
            // 【2026-12-06 用户追加】Civilizations 也计入：它虽然不改国家窗口行结构，
            //   但加时代/政体/建筑/科技一大片，叠在我们重排后的面板上易互相遮挡；用户要求一并停用。
            // 【2026-12-07 用户纠正一】外交大修也计入：它接管了原版外交面板（KingdomWindow 的外交页签），
            //   我们再往同一个窗口里塞自己的外交界面 = 两套外交 UI 并存。与上面三家同样处置：
            //   停用我们的王国面板，只留原版窗口 + 我们的附加面板（内阁/侧栏）。
            get { return Aw3 || Empirecraft || ModernWar || Civilizations || Diplomacy; }
        }

        /// <summary>未在场的模组名（设置面板用；都不缺时返回空串）。</summary>
        internal static string Absent()
        {
            string s = "";
            if (!Aw3) s += (s.Length > 0 ? " " : "") + "春秋";
            if (!Empirecraft) s += (s.Length > 0 ? " " : "") + "帝盒";
            if (!Diplomacy) s += (s.Length > 0 ? " " : "") + "外交";
            if (!ModernWar) s += (s.Length > 0 ? " " : "") + "近代";
            if (!Civilizations) s += (s.Length > 0 ? " " : "") + "Civ";
            if (!CombatGods) s += (s.Length > 0 ? " " : "") + "CG";
            if (!Worldfall) s += (s.Length > 0 ? " " : "") + "WF";
            return s;
        }

        /// <summary>证据明细（启动打一次）：命中的靠什么证据、没命中的说明两条都没找到。</summary>
        internal static string Evidence()
        {
            string s = "";
            for (int i = 0; i < Names.Length; i++)
            {
                if (i > 0) s += " · ";
                s += Names[i] + "=" + (Probe(i) ? (_evidence[i] ?? "命中") : "未命中");
            }
            return s;
        }
    }
}