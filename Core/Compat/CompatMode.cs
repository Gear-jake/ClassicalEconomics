using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-10-22 · 兼容模式 P0】与「帝盒 EMPIRECRAFT / 外交大修 / 近代战争」共存时的模式位与检测。
    ///
    /// ## 用户口径（2026-10-22 五轮，原话见 docs/兼容-功能覆盖矩阵与处置.md §5）
    /// 「他们干涉了我们相似的部分则禁用，没有则由我们替代」+「只保留显示层和事件层」
    /// +「扮演能力保留」+「信贷不做」+「帝盒自己有控制力，我们只显示颜色」。
    ///
    /// ## P0 只做三件事，**不改任何经济行为**
    /// 1. 模式位：`UiPrefs.CompatMode`（0=自动 / 1=强制开 / 2=强制关，默认 0 自动）；
    /// 2. 检测：**判据只有一条 —— 目录下有 `mod.json`**（NML 的启用约定；停用会改名 `mod.json.close`），
    ///    扫 `<game>\Mods\` 与 `<game>\worldbox_Data\StreamingAssets\mods\` 两个根；
    /// 3. 自证：启动时日志一行，写清「当前模式 + 依据」。
    ///
    /// ## 纪律（门禁 tools/Test-CompatMode.ps1 断言）
    /// · **不改行为**：P0 里 <see cref="Active"/> 只允许被「启动日志」与「设置窗口」读，
    ///   不许出现在任何引擎/补丁里（那属于 P1，必须与阶段禁用一起改）；
    /// · **不碰第三方程序集**：不 `Assembly.Load`、不 `Type.GetType("第三方类型")`、不以 `xxx.dll` 当启用判据
    ///   （Frontiers 那次已经踩过"装了但禁用却判成启用"）；
    /// · **会话内缓存**：只在第一次访问时探一次盘，之后常数级；设置窗口可 <see cref="Probe"/> 强制重探；
    /// · **不抛异常**：任何异常一律当"未检测到"，绝不因为别人的目录结构把我们的模组搞崩。
    /// </summary>
    internal static class CompatMode
    {
        /// <summary>模式位三态（数值与 UiPrefs.CompatMode 一一对应，**不要改序**）。</summary>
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
        private static bool _detected;
        private static string _evidence = "";
        private static string _ecVersion = null;   // 【2026-10-24】探测到的帝盒版本（mod.json 的 version）
        /// <summary>本模组**实测过**的帝盒版本；与之不同 ⇒ 探针/设置窗口提示"未验证"。</summary>
        internal const string EcVerifiedVersion = "0.4.7Beta2";   // 本机实测并整夜长跑验证过的版本

        private static bool _logged;

        /// <summary>当前模式位（夹到 0..2；读不到偏好 ⇒ 自动）。</summary>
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

        /// <summary>是否**检测到**任一第三方（自动模式下的判据；会话内缓存）。</summary>
        internal static bool Detected
        {
            get { Probe(false); return _detected; }
        }

        /// <summary>
        /// 兼容模式是否生效：强制开/关优先，自动则看检测结果。
        /// ⚠️ P0 阶段此值**只用于日志与设置窗口显示**，不得被任何引擎读取（门禁白名单断言）。
        /// </summary>
        internal static bool Active
        {
            get
            {
                State s = Current;
                if (s == State.ForceOn) return true;
                if (s == State.ForceOff) return false;
                return Detected;
            }
        }

        /// <summary>检测依据（给人看的）：命中哪些、看的哪两个根；未命中写"未检测到"。</summary>
        internal static string Evidence
        {
            get { Probe(false); return _evidence; }
        }

        /// <summary>把模式位写回偏好并落盘（设置窗口用）。</summary>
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

        /// <summary>三态循环：自动 → 强制开 → 强制关 → 自动（设置窗口按钮用）。</summary>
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

        /// <summary>
        /// 探测（默认只在会话内第一次真正探盘）。`pForce=true` 供设置窗口"我改了/我想看现在"时强制重探。
        /// 判据 = `<root>\<模组目录>\mod.json` 存在（存在即启用；`.close` 即停用，不算）。
        /// </summary>
        internal static void Probe(bool pForce)
        {
            if (_probed && !pForce) return;
            _probed = true;
            _detected = false;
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
                            // ★ 唯一启用判据：mod.json 存在（`.close` 不算）
                            string marker = Path.Combine(dir, "mod.json");
                            if (!File.Exists(marker)) continue;
                            string dirName = Path.GetFileName(dir) ?? "";
                            string body = "";
                            try { body = File.ReadAllText(marker); } catch (Exception) { body = ""; }
                            string haystack = (dirName + "\n" + body).ToLowerInvariant();
                            // 顺手抓帝盒版本（mod.json 里的 "version": "x.y.z"）
                            try
                            {
                                if (body != null && body.IndexOf("empirecraft", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    var mv = System.Text.RegularExpressions.Regex.Match(body, @"""version""\s*:\s*""([^""]+)""");
                                    if (mv.Success) _ecVersion = mv.Groups[1].Value;
                                }
                            }
                            catch (Exception) { }
                            for (int k = 0; k < Known.Length; k++)
                            {
                                Signature sig = Known[k];
                                if (hits.Contains(sig.Label)) continue;
                                for (int m = 0; m < sig.Tokens.Length; m++)
                                {
                                    if (haystack.Contains(sig.Tokens[m].ToLowerInvariant())) { hits.Add(sig.Label); break; }
                                }
                            }
                        }
                        catch (Exception) { }
                    }
                }
                _detected = hits.Count > 0;
                _evidence = _detected
                    ? ("检测到 " + string.Join("、", hits.ToArray()) + "（判据：Mods 目录下 mod.json 存在）")
                    : "未检测到帝盒/外交大修/近代战争（判据：Mods 目录下 mod.json 存在）";
            }
            catch (Exception e)
            {
                _detected = false;
                _evidence = "检测异常，按未检测到处理：" + e.GetType().Name;
            }
        }

        /// <summary>两个待扫根：`&lt;game&gt;\Mods\` 与 `&lt;game&gt;\worldbox_Data\StreamingAssets\mods\`。</summary>
        private static string[] Roots()
        {
            try
            {
                // Application.dataPath = <game>\worldbox_Data ⇒ 上一级就是游戏根
                string data = Application.dataPath;
                string game = string.IsNullOrEmpty(data) ? null : Path.GetDirectoryName(data);
                if (string.IsNullOrEmpty(game)) return new string[0];
                return new[]
                {
                    Path.Combine(game, "Mods"),
                    Path.Combine(Path.Combine(Path.Combine(game, "worldbox_Data"), "StreamingAssets"), "mods"),
                };
            }
            catch (Exception) { return new string[0]; }
        }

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

        /// <summary>一行自证文本：模式 + 检测依据 + 反射解析结果（日志、探针文件、设置窗口三处共用）。</summary>
        internal static string BuildLine()
        {
            try
            {
                State s = Current;
                bool active = Active;
                string stateText = s == State.Auto ? "自动" : (s == State.ForceOn ? "强制开" : "强制关");
                return "兼容模式：" + (active ? "**开启**" : "关闭")
                    + "（模式=" + stateText + "；" + Evidence + "）"
                    + "｜帝盒版本=" + (string.IsNullOrEmpty(_ecVersion) ? "未知" : _ecVersion)
                    + (_ecVersion == EcVerifiedVersion ? "" : "（未验证版本）")
                    + "｜反射：" + CompatMetrics.Describe();
            }
            catch (Exception) { return "兼容模式：状态未知"; }
        }

        /// <summary>
        /// 落盘探针：`&lt;mod 目录&gt;\compat_probe.txt`（覆盖写）。
        /// 为什么需要：本机拿不到 Player.log（owl 配置下 Player.log 可能是 0 字节），排障必须有个能直接读的文件。
        /// 启动时写一次；**设置窗口每次重建也会刷新一次** —— 那时帝盒程序集早已加载，反射结果才可信。
        /// </summary>
        /// <summary>探测到的帝盒版本（未探测到返回 null）。</summary>
        internal static string EcVersion { get { return _ecVersion; } }

        /// <summary>帝盒版本是否为我们实测过的版本（未探测到也算 false）。</summary>
        internal static bool EcVersionVerified { get { return _ecVersion == EcVerifiedVersion; } }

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
