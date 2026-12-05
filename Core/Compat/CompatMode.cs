using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-10-22 建；2026-10-24 拆成三家】与「帝盒 EMPIRECRAFT / 外交大修 / 近代战争」共存时的模式位与检测。
    ///
    /// ## 用户口径（2026-10-22 五轮 + 2026-10-24 定稿，原话见 docs/兼容-功能覆盖矩阵与处置.md §5）
    /// 「他们干涉了我们相似的部分则禁用，没有则由我们替代」+「只保留显示层和事件层」
    /// +「扮演能力保留」+「信贷不做」+「帝盒自己有控制力，我们只显示颜色」
    /// +「权能是权能，功能是功能」+「我们的外交面板内的东西不要动」+「法典按外交大修的法律显示可调节的东西」
    /// +「帝盒和外交大修冲突，只考虑有外交大修的情况」。
    ///
    /// ## 三个场景互斥（2026-10-24 定稿）
    /// · S0 只有我们      → `!Active && !DujActive` → 完全现状
    /// · S1 有帝盒        → `Active`                → 完全现状（已实现的那一整套让位）
    /// · S2 有外交大修    → `DujActive`             → 税链城主分支让渡 + 法典页换它的政策
    ///
    /// ⚠️ **2026-10-24 P0**：`Active` 原先在自动模式下直接等于 `Detected`（三家任一命中），
    /// 于是「只装了外交大修」也会被判成帝盒兼容模式 ⇒ `AnnualPipeline.SkipInCompat` 停掉 8 个年度阶段
    /// （财富税/消费/灾害/银行/银行信贷/周期/人口/经济重算），**而外交大修根本没接管这些** ——
    /// 等于我们把自己整套经济关掉、没人接手。所以 `Active` 现在**只认帝盒**。
    ///
    /// ## 判据（2026-10-24 实机修正）
    /// 1. **文件**：`&lt;root&gt;\&lt;模组目录&gt;\mod.json` 存在（NML 的启用约定；`.close` 算停用）。
    ///    扫**三个根**：`&lt;game&gt;\Mods`、`&lt;game&gt;\worldbox_Data\StreamingAssets\mods`、
    ///    `&lt;steamapps&gt;\workshop\content\1206560`。
    ///    ⚠️ 第三个根是 2026-10-24 加上的：实测 `Player.log` 有
    ///    `017: Load Resources From Mod 外交大修 Diplomacy Overhaul`，
    ///    即 **NML 会自动加载 Steam 创意工坊模组**，而工坊目录名是数字 ID（`3817246294`），
    ///    只扫 `Mods\` 会漏 —— 实测现象就是「它一直在跑，我们却报未检测到」。
    /// 2. **程序集（主判据）**：`AppDomain.CurrentDomain.GetAssemblies()` 里能找到它的类型。
    ///    这是**运行时真加载**的硬证据，且免疫目录改名/换安装位置。
    ///    ⚠️ 绝不能用「DLL 文件存在」当判据：`CompiledMods\` 里帝盒的 DLL 在禁用后**仍留盘**
    ///    （`长明火_CHM_EMPIRECRAFT_帝国盒子_.dll`），文件判据会假阳。
    ///
    /// ## 纪律（门禁 tools/Test-CompatMode.ps1 / Test-DujYield.ps1 断言）
    /// · **不碰第三方程序集**：不 `Assembly.Load`、不 `Type.GetType("第三方类型")`、不以 `xxx.dll` 当启用判据；
    /// · **会话内缓存**：程序集命中一次就永久缓存（程序集不会卸载）；未命中每 2 秒才重扫一次，避免掉帧；
    /// · **不抛异常**：任何异常一律当"未检测到"，绝不因为别人的目录结构把我们的模组搞崩；
    /// · **帝盒优先**：两家同时命中时 `DujActive` 恒 false，因为这两个模组本身互不兼容。
    /// </summary>
    internal static class CompatMode
    {
        /// <summary>模式位三态（数值与 UiPrefs.CompatMode / UiPrefs.DujMode 一一对应，**不要改序**）。</summary>
        internal enum State
        {
            Auto = 0,
            ForceOn = 1,
            ForceOff = 2,
        }

        /// <summary>一个第三方模组的识别签名：`Tokens` 任意命中（文本或目录名，忽略大小写）就算它。</summary>
        private sealed class Signature
        {
            internal string Label;
            internal string[] Tokens;
        }

        /// <summary>`Known` 的下标常量（顺序必须与 <see cref="Known"/> 一致）。</summary>
        private const int SigEc = 0;
        private const int SigDuj = 1;
        private const int SigEmw = 2;

        /// <summary>WorldBox 的 Steam appid（创意工坊目录 `&lt;steamapps&gt;\workshop\content\1206560`）。</summary>
        private const string WorldBoxAppId = "1206560";

        /// <summary>程序集未命中后的重扫间隔（秒）。命中一次后永久缓存。</summary>
        private const float AsmRetrySeconds = 2f;

        /// <summary>
        /// 三家签名。⚠️ 帝盒的 `mod.json` **没有 GUID 字段**（只有 name/author/version/RepoUrl），
        /// 所以不能只按 GUID 认；这里用「文本包含 + 目录名包含」双保险。
        /// </summary>
        private static readonly Signature[] Known =
        {
            new Signature { Label = "帝盒 EMPIRECRAFT",              Tokens = new[] { "empirecraft", "帝国盒子" } },
            new Signature { Label = "外交大修 Diplomacy Overhaul",    Tokens = new[] { "diplomacy_overhaul", "diplomacy overhaul", "外交大修" } },
            new Signature { Label = "近代战争 Re-EarlyMordenWar",     Tokens = new[] { "early_modern_war", "earlymordenwar", "re-earlymordenwar", "近代战争" } },
        };

        private static bool _probed;
        private static bool _detected;                                   // 任一命中（只给 UI/探针用，**不得用于闸门**）
        private static readonly bool[] _hit = new bool[Known.Length];     // 逐家命中（文件判据）
        private static string _evidence = "";
        private static string _ecVersion = null;                         // 探测到的帝盒版本（mod.json 的 version）
        private static string _dujVersion = null;                        // 探测到的外交大修版本
        /// <summary>本模组**实测过**的帝盒版本；与之不同 ⇒ 探针/设置窗口提示"未验证"。</summary>
        internal const string EcVerifiedVersion = "0.4.7Beta2";   // 本机实测并整夜长跑验证过的版本

        // 程序集判据的会话缓存：0=未探 / 1=在 / -1=不在（-1 的才需要按 AsmRetrySeconds 重扫）
        private static int _ecAsm;
        private static int _dujAsm;
        private static float _ecAsmNextAt;
        private static float _dujAsmNextAt;

        private static bool _logged;

        // ───────────────────────── 模式位 ─────────────────────────

        /// <summary>帝盒模式位（夹到 0..2；读不到偏好 ⇒ 自动）。</summary>
        internal static State Current
        {
            get
            {
                int v;
                try { Services.UiPrefs.Load(); v = Services.UiPrefs.CompatMode; }
                catch (Exception) { return State.Auto; }
                if (v <= 0) return State.Auto;
                if (v == 1) return State.ForceOn;
                return State.ForceOff;
            }
        }

        /// <summary>外交大修模式位（夹到 0..2；读不到偏好 ⇒ 自动）。</summary>
        internal static State DujState
        {
            get
            {
                int v;
                try { Services.UiPrefs.Load(); v = Services.UiPrefs.DujMode; }
                catch (Exception) { return State.Auto; }
                if (v <= 0) return State.Auto;
                if (v == 1) return State.ForceOn;
                return State.ForceOff;
            }
        }

        // ───────────────────────── 检测 ─────────────────────────

        /// <summary>是否**检测到任一家**（自动模式下的粗判据，仅供日志/设置窗口用；**不得用于闸门**）。</summary>
        internal static bool Detected
        {
            get { Probe(false); return _detected; }
        }

        /// <summary>帝盒是否在场（文件命中 **或** 运行时程序集命中）。</summary>
        internal static bool EcDetected
        {
            get { Probe(false); return _hit[SigEc] || EcAssemblyPresent(); }
        }

        /// <summary>外交大修是否在场（文件命中 **或** 运行时程序集命中）。**不含**帝盒优先判定。</summary>
        private static bool DujPresent
        {
            // 【2026-11-16 实机修】只认**运行时程序集**：文件命中会被我们自己的源码注释误伤
            // （我们部署的 Source\ 里到处写着“外交大修”，文件扫描把它当成了在场证据 ⇒
            //   税链被让渡给一个根本没启用的模组，王国金库永远 0）。
            get { Probe(false); return DujAssemblyPresent(); }
        }

        /// <summary>外交大修是否生效 —— 与帝盒冲突时恒 false（两个模组本身互不兼容，帝盒优先）。</summary>
        internal static bool DujDetected
        {
            get { return DujPresent && !EcDetected; }
        }

        /// <summary>近代战争是否在场（只做文件判据；未做程序集兜底，见计划 §10 风险表）。</summary>
        internal static bool EmwDetected
        {
            get { Probe(false); return _hit[SigEmw]; }
        }

        /// <summary>
        /// 帝盒兼容模式是否生效：强制开/关优先，自动则看**帝盒**检测结果。
        /// ⚠️ 只认帝盒：外交大修**不接管**税制重算/消费/灾害/银行/人口，判成兼容模式会把我们经济关掉（P0）。
        /// </summary>
        internal static bool Active
        {
            get
            {
                State s = Current;
                if (s == State.ForceOn) return true;
                if (s == State.ForceOff) return false;
                return EcDetected;
            }
        }

        /// <summary>
        /// 外交大修模式是否生效：强制开/关优先，自动则看外交大修检测结果（且帝盒不在场）。
        /// S2 场景下只影响两件事：`PatchTaxFlow` 城主分支让渡 + 法典页换它的政策。
        /// </summary>
        internal static bool DujActive
        {
            get
            {
                State s = DujState;
                if (s == State.ForceOn) return true;
                if (s == State.ForceOff) return false;
                return DujDetected;
            }
        }

        /// <summary>检测依据（给人看的）：命中哪些、看的哪些根；未命中写"未检测到"。</summary>
        internal static string Evidence
        {
            get { Probe(false); return _evidence; }
        }

        // ───────────────────────── 模式位写入 ─────────────────────────

        /// <summary>把帝盒模式位写回偏好并落盘（设置窗口用）。</summary>
        internal static void SetState(State pState)
        {
            try
            {
                Services.UiPrefs.Load();
                Services.UiPrefs.CompatMode = (int)pState;
                Services.UiPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>把外交大修模式位写回偏好并落盘（设置窗口用）。</summary>
        internal static void SetDujState(State pState)
        {
            try
            {
                Services.UiPrefs.Load();
                Services.UiPrefs.DujMode = (int)pState;
                Services.UiPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>帝盒三态循环：自动 → 强制开 → 强制关 → 自动（设置窗口按钮用）。</summary>
        internal static State Cycle()
        {
            State next;
            switch (Current)
            {
                case State.Auto: next = State.ForceOn; break;
                case State.ForceOn: next = State.ForceOff; break;
                default: next = State.Auto; break;
            }
            SetState(next);
            return next;
        }

        /// <summary>外交大修三态循环（设置窗口按钮用）。</summary>
        internal static State CycleDuj()
        {
            State next;
            switch (DujState)
            {
                case State.Auto: next = State.ForceOn; break;
                case State.ForceOn: next = State.ForceOff; break;
                default: next = State.Auto; break;
            }
            SetDujState(next);
            return next;
        }

        /// <summary>模式位的展示文本键与参数（六语）：自动 / 开 / 关。</summary>
        internal static string StateKey()
        {
            switch (Current)
            {
                case State.ForceOn: return "cab_econ_on";
                case State.ForceOff: return "cab_econ_off";
                default: return "compat_state_auto";
            }
        }

        /// <summary>外交大修模式位的展示文本键（复用三态那三个词条）。</summary>
        internal static string DujStateKey()
        {
            switch (DujState)
            {
                case State.ForceOn: return "cab_econ_on";
                case State.ForceOff: return "cab_econ_off";
                default: return "compat_state_auto";
            }
        }

        // ───────────────────────── 探测 ─────────────────────────

        /// <summary>
        /// 探测（默认只在会话内第一次真正探盘）。`pForce=true` 供设置窗口"我改了/我想看现在"时强制重探。
        /// 判据 = `&lt;root&gt;\&lt;模组目录&gt;\mod.json` 存在（存在即启用；`.close` 即停用，不算），**三个根都扫**。
        /// </summary>
        internal static void Probe(bool pForce)
        {
            if (_probed && !pForce) return;
            _probed = true;
            _detected = false;
            for (int i = 0; i < _hit.Length; i++) _hit[i] = false;
            try
            {
                string[] roots = Roots();
                var hits = new List<string>();
                for (int r = 0; r < roots.Length; r++)
                {
                    string root = roots[r];
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                    string[] dirs;
                    try { dirs = Directory.GetDirectories(root); }
                    catch (Exception) { continue; }
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        string dir = dirs[i];
                        try
                        {
                            // ★ 启用判据之一：mod.json 存在（`.close` 不算）
                            string marker = Path.Combine(dir, "mod.json");
                            if (!File.Exists(marker)) continue;
                            string dirName = Path.GetFileName(dir) ?? "";
                            string body = "";
                            try { body = File.ReadAllText(marker); } catch (Exception) { body = ""; }
                            string haystack = (dirName + "\n" + body).ToLowerInvariant();
                            // 顺手抓版本（mod.json 里的 "version": "x.y.z"）
                            string ver = null;
                            try
                            {
                                var mv = System.Text.RegularExpressions.Regex.Match(body, @"""version""\s*:\s*""([^""]+)""");
                                if (mv.Success) ver = mv.Groups[1].Value;
                            }
                            catch (Exception) { }
                            for (int k = 0; k < Known.Length; k++)
                            {
                                Signature sig = Known[k];
                                if (_hit[k]) continue;
                                for (int m = 0; m < sig.Tokens.Length; m++)
                                {
                                    if (!haystack.Contains(sig.Tokens[m].ToLowerInvariant())) continue;
                                    _hit[k] = true;
                                    if (!hits.Contains(sig.Label)) hits.Add(sig.Label);
                                    if (k == SigEc && _ecVersion == null) _ecVersion = ver;
                                    if (k == SigDuj && _dujVersion == null) _dujVersion = ver;
                                    break;
                                }
                            }
                        }
                        catch (Exception) { }
                    }
                }
                _detected = hits.Count > 0;
                _evidence = _detected
                    ? ("检测到 " + string.Join("、", hits.ToArray()) + "（判据：Mods / StreamingAssets\\mods / 创意工坊 三处 mod.json 存在）")
                    : "未检测到帝盒/外交大修/近代战争（判据：Mods / StreamingAssets\\mods / 创意工坊 三处 mod.json 存在）";
                // 【2026-12-05】用户反馈「看不出现在在兼容谁」：把逐模组接入清单拼进同一段说明，
                //   设置面板与启动日志共用这一行，不再需要翻代码或猜。
                try { _evidence += "；当前接入：" + ModFlags.Adapted(); } catch (Exception) { }
            }
            catch (Exception e)
            {
                _detected = false;
                _evidence = "检测异常，按未检测到处理：" + e.GetType().Name;
                return;
            }

            // 【2026-10-24】程序集兜底：文件判据漏掉创意工坊/改过目录名时，运行时加载才是硬证据。
            //   反过来也成立：DLL 留盘 ≠ 启用（帝盒禁用的 DLL 仍在 CompiledMods 里），所以不能看文件。
            try
            {
                if (!_hit[SigEc] && EcAssemblyPresent())
                {
                    _hit[SigEc] = true;
                    _evidence = "检测到 帝盒 EMPIRECRAFT（程序集已在运行时加载）｜" + _evidence;
                    _detected = true;
                }
                if (!_hit[SigDuj] && DujAssemblyPresent())
                {
                    _hit[SigDuj] = true;
                    _evidence = "检测到 外交大修 Diplomacy Overhaul（程序集已在运行时加载）｜" + _evidence;
                    _detected = true;
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 三个待扫根：`&lt;game&gt;\Mods\`、`&lt;game&gt;\worldbox_Data\StreamingAssets\mods\`、
        /// 以及 **Steam 创意工坊** `&lt;steamapps&gt;\workshop\content\1206560\`。
        /// 第三个根是 2026-10-24 补的：NML 会自动加载创意工坊模组（Player.log 实证），
        /// 而工坊目录名是数字 ID，不扫它就永远报"未检测到"。
        /// </summary>
        private static string[] Roots()
        {
            try
            {
                // Application.dataPath = <game>\worldbox_Data ⇒ 上一级就是游戏根
                string data = Application.dataPath;
                string game = string.IsNullOrEmpty(data) ? null : Path.GetDirectoryName(data);
                if (string.IsNullOrEmpty(game)) return new string[0];
                var list = new List<string>(3)
                {
                    Path.Combine(game, "Mods"),
                    Path.Combine(Path.Combine(Path.Combine(game, "worldbox_Data"), "StreamingAssets"), "mods"),
                };
                try
                {
                    // <game> = <steamapps>\common\worldbox ⇒ 上两级就是 <steamapps>
                    string common = Path.GetDirectoryName(game);
                    string steamapps = string.IsNullOrEmpty(common) ? null : Path.GetDirectoryName(common);
                    if (!string.IsNullOrEmpty(steamapps))
                        list.Add(Path.Combine(Path.Combine(Path.Combine(steamapps, "workshop"), "content"), WorldBoxAppId));
                }
                catch (Exception) { }
                return list.ToArray();
            }
            catch (Exception) { return new string[0]; }
        }

        // ───────────────────────── 程序集判据 ─────────────────────────

        /// <summary>帝盒程序集是否已在运行时加载（命中一次永久缓存；未命中每 2 秒重扫）。</summary>
        internal static bool EcAssemblyPresent()
        {
            if (_ecAsm == 1) return true;
            if (_ecAsm == -1 && Time.realtimeSinceStartup < _ecAsmNextAt) return false;
            bool found;
            try { found = CompatMetrics.Present(); }
            catch (Exception) { found = false; }
            _ecAsm = found ? 1 : -1;
            if (!found) _ecAsmNextAt = Time.realtimeSinceStartup + AsmRetrySeconds;
            return found;
        }

        /// <summary>
        /// 外交大修程序集是否已在运行时加载。
        /// 实测时序（2026-10-24 Player.log）：`Load Resources`（程序集加载）早于任何 `OnLoad`，
        /// 我们在 016、外交大修在 017 ⇒ 我们 `OnModLoad` 时它已在 AppDomain 里；重试只是容错。
        /// </summary>
        private static bool DujAssemblyPresent()
        {
            if (_dujAsm == 1) return true;
            if (_dujAsm == -1 && Time.realtimeSinceStartup < _dujAsmNextAt) return false;
            bool found = ScanType("DiplomacyOverhaul.Core") || ScanType("DiplomacyOverhaul.Treasury");
            _dujAsm = found ? 1 : -1;
            if (!found) _dujAsmNextAt = Time.realtimeSinceStartup + AsmRetrySeconds;
            return found;
        }

        /// <summary>在已加载程序集里按**全名**找类型（不 Load、不走 `Type.GetType` 静态入口）。</summary>
        private static bool ScanType(string pFullName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    try { if (asm.GetType(pFullName, false) != null) return true; }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return false;
        }

        // ───────────────────────── 展示 ─────────────────────────

        /// <summary>【2026-10-24】排行榜口径标签（王国榜 / 帝国榜）。</summary>
        internal static string RankLabel()
        {
            try { Services.UiPrefs.Load(); return Services.UiPrefs.RankMode == 1 ? Services.LocalizationService.Get("overview_empires") : Services.LocalizationService.Get("overview_kingdoms"); }
            catch (Exception) { return "Rank"; }
        }

        /// <summary>切换排行榜口径并落盘。</summary>
        internal static void CycleRank()
        {
            try
            {
                Services.UiPrefs.Load();
                Services.UiPrefs.RankMode = Services.UiPrefs.RankMode == 1 ? 0 : 1;
                Services.UiPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 一行自证文本：模式 + 检测依据 + 反射解析结果（日志、探针文件、设置窗口三处共用）。
        /// 【2026-10-24 用户要求「没有帝国盒子就不要检测和显示帝盒相关的东西」】
        ///   ⇒ 帝盒那一段（版本 + 反射解析）**只在检测到帝盒、或玩家把帝盒模式位强制成开/关时才出现**；
        ///   外交大修那一段同理（检测到、或模式位不是自动才出现）。
        ///   两家都没有时这一行就只剩「模式 + 没检测到」。
        /// </summary>
        internal static string BuildLine()
        {
            try
            {
                State s = Current;
                bool active = Active;
                string stateText = s == State.Auto ? "自动" : (s == State.ForceOn ? "强制开" : "强制关");
                var sb = new System.Text.StringBuilder(160);
                sb.Append("兼容模式：").Append(active ? "**开启**" : "关闭")
                  .Append("（模式=").Append(stateText).Append('；').Append(Evidence).Append('）');

                // 帝盒段：没装且没被强制 ⇒ 一个字都不提
                if (EcDetected || s != State.Auto)
                {
                    sb.Append("｜帝盒版本=").Append(string.IsNullOrEmpty(_ecVersion) ? "未知" : _ecVersion);
                    if (_ecVersion != EcVerifiedVersion) sb.Append("（未验证版本）");
                    string refl = CompatMetrics.Describe();
                    if (!string.IsNullOrEmpty(refl)) sb.Append("｜反射：").Append(refl);
                }

                // 外交大修段：没装且没被强制 ⇒ 不提
                if (DujPresent || DujState != State.Auto) sb.Append('｜').Append(DujLine());

                return sb.ToString();
            }
            catch (Exception) { return "兼容模式：状态未知"; }
        }

        /// <summary>外交大修一行：模式 + 是否生效 + 版本；两家同时在场时明确报「按帝盒口径处理」。</summary>
        internal static string DujLine()
        {
            try
            {
                State s = DujState;
                string stateText = s == State.Auto ? "自动" : (s == State.ForceOn ? "强制开" : "强制关");
                if (EcDetected && DujPresent)
                    return "外交大修：已加载，但与帝盒冲突 ⇒ 按帝盒口径处理（不让位给它）";
                bool on = DujActive;
                return "外交大修=" + (on ? "**已启用**" : (DujPresent ? "已加载但未生效" : "未检测到"))
                    + "（模式=" + stateText
                    + (string.IsNullOrEmpty(_dujVersion) ? "" : "；版本=" + _dujVersion)
                    + "）"
                    + (on ? ("｜反射：" + DujMetrics.Describe()) : "");
            }
            catch (Exception) { return "外交大修=状态未知"; }
        }

        /// <summary>探测到的帝盒版本（未探测到返回 null）。</summary>
        internal static string EcVersion { get { return _ecVersion; } }

        /// <summary>探测到的外交大修版本（未探测到返回 null）。</summary>
        internal static string DujVersion { get { return _dujVersion; } }

        /// <summary>帝盒版本是否为我们实测过的版本（未探测到也算 false）。</summary>
        internal static bool EcVersionVerified { get { return _ecVersion == EcVerifiedVersion; } }

        /// <summary>
        /// 落盘探针：`&lt;mod 目录&gt;\compat_probe.txt`（覆盖写）。
        /// 为什么需要：本机拿不到 Player.log（owl 配置下 Player.log 可能是 0 字节），排障必须有个能直接读的文件。
        /// 启动时写一次；**设置窗口每次重建也会刷新一次** —— 那时帝盒程序集早已加载，反射结果才可信。
        /// </summary>
        internal static void WriteProbe()
        {
            try
            {
                var decl = EconomyModMain.Instance != null ? EconomyModMain.Instance.GetDeclaration() : null;
                string dir = decl != null ? decl.FolderPath : null;
                if (string.IsNullOrEmpty(dir)) return;
                File.WriteAllText(Path.Combine(dir, "compat_probe.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + BuildLine());
            }
            catch (Exception) { }
        }

        /// <summary>启动日志：一行写清「模式 + 依据」（用户排障只看得到画面，日志必须自证）。</summary>
        internal static void LogOnce()
        {
            if (_logged) return;
            _logged = true;
            try
            {
                Debug.Log("[ClassicalEconomics] " + BuildLine());
                WriteProbe();
                // 【2026-10-22 诊断】同时落一个纯文本探针（见 WriteProbe）：用户机器上拿不到 Player.log 时以它为准。
            }
            catch (Exception) { }
        }
    }
}
