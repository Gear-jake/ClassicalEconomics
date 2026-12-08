using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【W3 结构收敛】补丁安装总入口。
    ///
    /// 为什么需要它：本模组的 Harmony 补丁原先散落在多个文件、
    /// 由 EconomyTickRunner 首帧依次手工调用，各自的 try/catch 与日志格式也不统一
    /// —— 想回答"到底装了哪些补丁、有没有装失败"需要翻 4 个文件。
    ///
    /// 现在：**一处登记、一处安装、一处报告**。
    /// 每个补丁的目标方法/类型/用途与风险，见 docs/patches.md。
    ///
    /// 约定：
    ///   · 新增补丁 → 在 Registry 追加一行，并在 docs/patches.md 补对应条目
    ///     （tools/Test-PatchesManifest.ps1 会校验两处一致）；
    ///   · 单个补丁失败**不得**影响其余补丁（补丁是可选增强，不能因它挂掉整个模组）。
    ///
    /// 【P6 补丁覆盖】Registry 只装"按类聚在 Core/Patches 里的补丁"；另有 4 处诊断/兼容补丁
    /// （性能探针 3 处 + 国库窗口跟随）原先在首帧直接手写 harmony.Patch，启动日志里完全看不见。
    /// 现在起它们登记在下面的 External 表里，并一并计入 `[补丁] ok=x fail=y skip=z`：
    ///   · FrameStallProbe / FrameScriptProbe / LoadFrameBudget：perf.txt 的 fpslog /
    ///     framecompare / scripttrace / loadbudget_test 决定是否真打补丁（**默认关**，行为不变）；
    ///   · DujTreasuryHook：CompatMode.DujState 决定是否挂到外交大修的国库窗口（默认开）。
    /// 门控关 ⇒ 记为"跳过"而不是"失败"。带 [HarmonyPatch] 特性却不在登记表里的类型，
    /// 启动时会打 `[补丁] 未登记: 类型全名`（只告警，见 Core/Patches/PatchCoverage.cs）。
    /// </summary>
    internal static class PatchInstaller
    {
        private static bool _installed;

        /// <summary>补丁登记表：(标识, 用途, 安装委托)。</summary>
        private static readonly (string Id, string Purpose, System.Action Install)[] Registry =
        {
            ("OptimeCompatibility",       "Optime 程序集防御层（Transpiler + Finalizer 兜底）", () => Services.OptimeCompatibility.TryInstall()),
            ("KingdomWindowIntegration",  "原版国家窗口注入内阁入口（Postfix StatsWindow.create）", () => KingdomWindowIntegration.TryInstall()),
            ("DujLedgerBridge",           "【兼容】外交大修账本桥（读 vd_treasury + 每年账本对照 + F5 让位）", () => Compat.DujLedgerBridge.TryInstall()),
            ("EmpirecraftAdapter",        "【兼容】帝盒国库只读适配器（反射读 KingdomExtension.Money，只读不写）", () => Compat.EmpirecraftAdapter.TryInstall()),
            ("Aw3Adapter",                "【兼容】春秋 AW3 税源桥（CityEconomyService.GetTaxContribution / TryGetLatestCachedTaxContribution 的 postfix，把它的腐败/贡金/宗藩三条链接到我方税源）", () => Compat.Aw3Adapter.TryInstall()),
            ("NationSave",                "中央银行家数据随存档持久化（含 Sidecar 兜底）",         () => NationSave.TryInstall()),
            ("PatchAnnualEconomy",        "经济重构年度钩子（只读镜像：MapBox.updateObjectAge postfix）", () => Patches.PatchAnnualEconomy.TryInstall()),
            ("PatchTaxFlow",              "【R1】税收改道：市民税 80% 入城库 / 20% 城主提成（BehActorGiveTax prefix）", () => Patches.PatchTaxFlow.TryInstall()),
            ("PatchFoodPayment",          "【R1】消费回补：买食物/修装备/打造/烟花款回流城市金库（4 处）", () => Patches.PatchFoodPayment.TryInstall()),
            ("PatchInheritance",          "【遗产】击杀与非击杀分流（Actor.newKillAction / Actor.die prefix+postfix）", () => Patches.PatchInheritance.TryInstall()),
            ("PatchControlMapMode",       "【控制力地图】原版地图模式接管（Zones.getCurrentMapBorderMode / MetaTypeAsset.getZoneOptionState 前缀）", () => Patches.PatchControlMapMode.TryInstall()),
            ("PatchArmyLabel",            "【军队】地图上显示军队名称+数量（DebugConfig.isOn 门槛 + QuantumSpriteLibrary.drawArmies Transpiler）", () => Patches.PatchArmyLabel.TryInstall()),
            ("PatchNameplateGdp",         "【名牌 GDP】国家/城市铭牌追加 GDP（NameplateText.setText 前缀，随原版显示条件；外交大修在场时让位）", () => Patches.PatchNameplateGdp.TryInstall()),
            ("PatchLocalizedTextRefresh",  "【本地化】切语言同一帧重注入我们的键 + 让 LocalizedText 重读（LocalizedTextManager.setLanguage Postfix）", () => Patches.PatchLocalizedTextRefresh.TryInstall()),
            ("PatchProjectileGuard",       "【兜底】抛射物更新 NRE 抑制（Projectile.updateVelocity finalizer；Worldfall 3D 切换后触发）", () => Patches.PatchProjectileGuard.TryInstall()),
            ("PatchItemRenderGuard",       "【兜底】手持物渲染空贴图抑制（ItemRendering.getItemMainSpriteFrame 前缀；拉近镜头卡死）", () => Patches.PatchItemRenderGuard.TryInstall()),
            ("PatchClanSortGuard",         "【兜底】氏族换族长排序空 Actor 崩溃（ListSorters.sortUnitByAgeOldFirst 前缀）", () => Patches.PatchClanSortGuard.Install()),
            ("PatchDeadCheckGuard",        "【兜底】批处理死亡检查 ArgumentNullException 抑制（BatchActors.u4_deadCheck finalizer）", () => Patches.PatchDeadCheckGuard.TryInstall()),
            ("ImportantPersonGuard",       "【兜底】每帧 NRE 抑制：kingdom/data 为空的单位短路 Actor.isImportantPerson（前缀返回 false，不吞其它异常）", () => Patches.PatchImportantPersonGuard.TryInstall()),
            ("SmoothBorderMap",            "【平滑边境】城市与王国地图钩子（门控后的 CityBorderMap 类型限定安装）", () => Map.SmoothBorderMapInstaller.TryInstall()),
            // 【2026-11-30 架构②】商队四件套并入同一张表（原来在 EconomyModMain 里单独装）
            ("CaravanHeadless",            "【商队】头部隐藏（ActorAnimationLoader.generateFrameData postfix）", () => Trade.PatchCaravanHeadless.TryInstall()),
            ("CaravanAiGuard",             "【商队】禁止平民 AI 接管驮夫（setCitizenJob/checkCitizenJob/makeJob + City.makeWarrior）", () => Patches.PatchCaravanAiGuard.TryInstall()),
            ("CaravanStateSkin",           "【商队】载货/空载换贴图（ActorTextureSubAsset.getUnitTexturePath postfix）", () => Patches.PatchCaravanStateSkin.TryInstall()),
            ("CapitalNameplateGold",       "【铭牌】首都名字金色描边（NameplateText.showTextCity postfix）", () => Patches.PatchCapitalNameplateGold.TryInstall()),
        };

        /// <summary>【P6】表外补丁点（标识 / 目标类型成员 / 用途 / 是否默认启用 / 门控 / 执行 / 未生效原因）。
        /// 4 处原先绕过 Registry 直接手写 harmony.Patch，启动日志里完全看不见。</summary>
        private sealed class ExternalPoint
        {
            /// <summary>登记标识（进健康表，与表内 22 条同口径）。</summary>
            internal string Id;
            /// <summary>目标类型成员 + 默认启用 + 门控说明（PatchRegistry.Entry.Target 的原文）。</summary>
            internal string Target;
            /// <summary>用途一句话（启动日志里打出来，回答"这条是干什么的"）。</summary>
            internal string Purpose;
            /// <summary>是否默认启用（false = 要 perf.txt 打开才真打补丁）。</summary>
            internal bool DefaultOn;
            /// <summary>门控：返回 false ⇒ 不装（记为跳过，与改造前一致）。</summary>
            internal System.Func<bool> Gate;
            /// <summary>执行：返回 true = 已生效（不是"没抛异常"）。</summary>
            internal System.Func<bool> Install;
            /// <summary>门控放行但没生效时的原因说明。</summary>
            internal string FailReason;
            /// <summary>true = 没生效记"跳过"而不是"失败"（外部模组不在场属正常，别让 fail 计数虚高）。</summary>
            internal bool SoftMiss;
        }

        /// <summary>顺序固定：<b>FrameStallProbe 必须排最前</b> —— FrameScriptProbe 与 LoadFrameBudget 是在
        /// 它内部（framecompare=1 且各自开关）被调用的，由它托管安装；这两条只核对"宿主这轮跑没跑"，
        /// **不重复安装**（重复 Patch 会把同一个 Update 打两遍补丁，直接掉帧）。
        /// 门控关 ⇒ 记为跳过：这 4 处本来就是性能/兼容诊断，发行默认关。</summary>
        private static readonly ExternalPoint[] External =
        {
            new ExternalPoint
            {
                Id = "FrameStallProbe",
                Target = "【性能探针·默认关】低帧与启动回调探针：MapBox.Update/LateUpdate/renderStuff/checkMainSimulationUpdate/updateObjectAge 等 12 个方法（prefix）+ DiscordTracker.Start 等 11 个启动回调（postfix）；门控 perf.txt fpslog=1（启动回调那批还要 framecompare=1）",
                Purpose = "低帧定位：MapBox 各段耗时 + 启动回调耗时",
                DefaultOn = false,
                Gate = () => PerfSwitches.On("fpslog", false),
                Install = () =>
                {
                    FrameStallProbe.InstallNativeProbe();
                    _probeHostRan = true;
                    return true;
                },
                FailReason = "宿主探针未执行",
            },
            new ExternalPoint
            {
                Id = "FrameScriptProbe",
                Target = "【性能探针·默认关】全程序集 MonoBehaviour.Update/LateUpdate 计时（反射扫描后 prefix+postfix）；由 FrameStallProbe 托管安装，门控 fpslog=1 且 framecompare=1 且 scripttrace=1",
                Purpose = "脚本回调热点定位（谁在每帧烧时间）",
                DefaultOn = false,
                Gate = () => PerfSwitches.On("fpslog", false) && PerfSwitches.On("framecompare", false) && PerfSwitches.On("scripttrace", false),
                Install = () => _probeHostRan,
                FailReason = "未能随 FrameStallProbe 托管安装",
            },
            new ExternalPoint
            {
                Id = "LoadFrameBudget",
                Target = "【性能探针·默认关】加载帧预算：SmoothLoader.update（prefix+finalizer）/ SmoothLoader.doActions（postfix 置 _skip_frame）；由 FrameStallProbe 托管安装，门控 fpslog=1 且 framecompare=1 且 loadbudget_test=1",
                Purpose = "加载期每帧 8ms 预算实验（首屏不卡顿验证）",
                DefaultOn = false,
                Gate = () => PerfSwitches.On("fpslog", false) && PerfSwitches.On("framecompare", false) && PerfSwitches.On("loadbudget_test", false),
                Install = () => _probeHostRan,
                FailReason = "未能随 FrameStallProbe 托管安装",
            },
            new ExternalPoint
            {
                Id = "DujTreasuryHook",
                Target = "【兼容·默认开】财政走势跟随外交大修的国库窗口：DiplomacyOverhaul.TreasuryWindow.Open(Kingdom) postfix（反射定位，不写死第三方类型）；门控 CompatMode.DujState（ForceOff 或帝盒在场则跳过）",
                Purpose = "国库窗口打开即跟随、关闭即收起",
                DefaultOn = true,
                Gate = () => Compat.CompatMode.DujState != Compat.CompatMode.State.ForceOff &&
                      (Compat.CompatMode.DujState == Compat.CompatMode.State.ForceOn || !Compat.CompatMode.EcAssemblyPresent()),
                Install = () =>
                {
                    Compat.DujTreasuryHook.TryBind();
                    return Compat.DujTreasuryHook.Bound;
                },
                FailReason = "未绑定（外交大修不在场，或它那个版本没有国库窗口）",
                SoftMiss = true,
            },
        };

        /// <summary>FrameStallProbe 这一轮是否真的执行了安装（FrameScriptProbe/LoadFrameBudget 的托管核对依据）。</summary>
        private static bool _probeHostRan;

        /// <summary>已尝试安装（幂等标志）。</summary>
        public static bool Installed => _installed;

        /// <summary>补丁数量（供门禁/诊断；口径仍是**表内**条数）。</summary>
        public static int Count => Registry.Length;

        /// <summary>【P6】表内 + 表外合计条数 = 启动日志健康表应有的条目数。</summary>
        public static int CoveredCount => Registry.Length + External.Length;

        /// <summary>补丁标识清单（供诊断/文档一致性校验）。</summary>
        public static string[] Ids()
        {
            var ids = new string[Registry.Length];
            for (int i = 0; i < Registry.Length; i++) ids[i] = Registry[i].Id;
            return ids;
        }

        /// <summary>【诊断·2026-10-14】可选补丁掩码：游戏根目录放 ce_diag_mask.txt（内容为整数 n），
        /// 则只安装下标 i 满足 (n &amp; (1&lt;&lt;i)) != 0 的补丁；文件不存在 ⇒ 全部安装（发行行为不变）。
        /// 【P6】下标口径扩到 26：0..21 = Registry（表内），22..25 = External（表外 4 处，顺序见该数组）。</summary>
        private static int ReadDiagMask()
        {
            try
            {
                string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "..", "ce_diag_mask.txt");
                if (!System.IO.File.Exists(path)) return -1;
                string s = System.IO.File.ReadAllText(path).Trim();
                int m;
                if (int.TryParse(s, out m))
                {
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < CoveredCount; i++)
                        sb.Append(((m & (1 << i)) != 0 ? "[装]" : "[跳]") + i + ":" + IdAt(i) + " ");
                    Debug.Log("[ClassicalEconomics] 诊断掩码=" + m + " => " + sb);
                    return m;
                }
            }
            catch (System.Exception) { }
            return -1;
        }
        /// <summary>安装全部补丁（幂等；单点失败不影响其余）。</summary>
        public static void InstallAll()
        {
            if (_installed) return;
            _installed = true;
            var startup = new StartupSteps("PatchInstaller");
            int diagMask = ReadDiagMask();
            // 【P6】表外 4 处先并进同一张健康表：形状不变（Id / Target + Installed / Skipped / Error）。
            // 交付给 PatchRegistry 的委托只为保持既有登记形状（PatchRegistry.InstallAll 现在是死代码，
            // 真正安装由下面的循环按门控驱动）。
            for (int j = 0; j < External.Length; j++)
            {
                var point = External[j];
                Patches.PatchRegistry.Add(point.Id, point.Target, () => { point.Install(); });
            }
            RuntimeLog.Log("[补丁] 表外补丁点：" + ExternalLine());
            for (int i = 0; i < Registry.Length; i++)
            {
                var patch = Registry[i];
                if (diagMask >= 0 && (diagMask & (1 << i)) == 0)
                {
                    startup.Skip(patch.Id);
                    Patches.PatchRegistry.RecordSkipped(patch.Id);
                }
                else
                {
                    bool ok = startup.Step(patch.Id, patch.Install);
                    Patches.PatchRegistry.Record(patch.Id, ok, ok ? null : "install threw");
                }
            }
            // 【P6】表外补丁点：仍然由各自门控决定"是否真的打补丁"（与改造前完全一致）。
            for (int j = 0; j < External.Length; j++)
            {
                var point = External[j];
                int bit = Registry.Length + j;
                bool skipped = (diagMask >= 0 && (diagMask & (1 << bit)) == 0) || !point.Gate();
                if (skipped)
                {
                    startup.Skip(point.Id);
                    Patches.PatchRegistry.RecordSkipped(point.Id);
                    continue;
                }
                bool installed = false;
                bool ok = startup.Step(point.Id, () => { installed = point.Install(); });
                if (!ok) Patches.PatchRegistry.Record(point.Id, false, "install threw");
                else if (installed) Patches.PatchRegistry.Record(point.Id, true, null);
                else if (point.SoftMiss)
                {
                    // 外部模组不在场属正常（不是我们装坏了）：记"跳过"，原因单独打一行，避免 fail 计数虚高
                    Patches.PatchRegistry.RecordSkipped(point.Id);
                    RuntimeLog.Log("[补丁] " + point.Id + " 跳过：" + point.FailReason);
                }
                else Patches.PatchRegistry.Record(point.Id, false, point.FailReason);
            }
            startup.Report();
            ReportCoverage();
            Patches.PatchCoverage.VerifyRegistered();
        }

        /// <summary>【P6】表外补丁点一行摘要：标识(默认开关)=用途（门控写在各自 Target 里）。</summary>
        private static string ExternalLine()
        {
            var sb = new System.Text.StringBuilder();
            for (int j = 0; j < External.Length; j++)
            {
                var point = External[j];
                if (j > 0) sb.Append("；");
                sb.Append(point.Id).Append('(').Append(point.DefaultOn ? "默认开" : "默认关").Append(")=").Append(point.Purpose);
            }
            sb.Append("；门控关时记为跳过，是否真打补丁与登记前一致");
            return sb.ToString();
        }

        /// <summary>【P6】"一条都不许漏"：登记条数必须等于健康表条数，缺哪条就点名。</summary>
        private static void ReportCoverage()
        {
            try
            {
                int expected = CoveredCount;
                int actual = Patches.PatchRegistry.Count;
                string line = "[补丁] 覆盖：表内=" + Registry.Length + " 表外=" + External.Length +
                    " 合计=" + expected + " 健康表=" + actual;
                RuntimeLog.Log(line);
                Debug.Log("[ClassicalEconomics] " + line);
                if (actual == expected) return;
                for (int i = 0; i < expected; i++)
                {
                    string id = IdAt(i);
                    if (Patches.PatchRegistry.Has(id)) continue;
                    RuntimeLog.Warn("[补丁] 健康表缺项: " + id);
                    Debug.LogWarning("[ClassicalEconomics] [补丁] 健康表缺项: " + id);
                }
            }
            catch (Exception) { }
        }

        /// <summary>掩码下标 → 标识（0..Registry.Length-1 = 表内，其余 = 表外 4 处）。</summary>
        private static string IdAt(int pIndex)
        {
            if (pIndex < 0) return "?";
            if (pIndex < Registry.Length) return Registry[pIndex].Id;
            int j = pIndex - Registry.Length;
            return j < External.Length ? External[j].Id : "?";
        }
    }

    /// <summary>隔离独立启动步骤。正常返回只表示步骤完成，调用方内部可能因配置跳过安装。</summary>
    internal sealed class StartupSteps
    {
        private readonly string _scope;
        private readonly List<string> _failed = new List<string>();
        private readonly List<string> _skipped = new List<string>();
        private int _completed;

        internal StartupSteps(string scope) => _scope = scope;

        internal bool Step(string id, Action action)
        {
            try
            {
                action();
                _completed++;
                return true;
            }
            catch (Exception e)
            {
                _failed.Add(id);
                string message = "启动 [" + _scope + "/" + id + "] 失败: " + e;
                RuntimeLog.Error(message);
                Debug.LogError("[ClassicalEconomics] " + message);
                return false;
            }
        }

        internal void Skip(string id) => _skipped.Add(id);

        internal void Report()
        {
            string summary = "启动 [" + _scope + "] 完成 " + _completed +
                " / 失败 " + _failed.Count + " / 跳过 " + _skipped.Count;
            if (_failed.Count != 0) summary += "，失败步骤: " + string.Join(", ", _failed);
            if (_skipped.Count != 0) summary += "，跳过步骤: " + string.Join(", ", _skipped);
            RuntimeLog.Log(summary);
            Debug.Log("[ClassicalEconomics] " + summary);
        }
    }
}
