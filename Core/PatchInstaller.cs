using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【W3 结构收敛】补丁安装总入口。
    ///
    /// 为什么需要它：本模组有 5 处 Harmony 补丁，原先散落在 4 个文件、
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
    /// </summary>
    internal static class PatchInstaller
    {
        private static bool _installed;

        /// <summary>补丁登记表：(标识, 用途, 安装委托)。</summary>
        private static readonly (string Id, string Purpose, System.Action Install)[] Registry =
        {
            ("OptimeCompatibility",       "Optime 程序集防御层（Transpiler + Finalizer 兜底）", () => Services.OptimeCompatibility.TryInstall()),
            ("KingdomWindowIntegration",  "原版国家窗口注入内阁入口（Postfix StatsWindow.create）", () => KingdomWindowIntegration.TryInstall()),
            ("LawSave",                   "法典数据随存档持久化（SaveManager 存 / MapBox 读）",     () => LawSave.TryInstall()),
            ("NationSave",                "中央银行家数据随存档持久化（含 Sidecar 兜底）",         () => NationSave.TryInstall()),
            ("PatchAnnualEconomy",        "经济重构年度钩子（只读镜像：MapBox.updateObjectAge postfix）", () => Patches.PatchAnnualEconomy.TryInstall()),
            ("PatchTaxFlow",              "【R1】税收改道：市民税 80% 入城库 / 20% 城主提成（BehActorGiveTax prefix）", () => Patches.PatchTaxFlow.TryInstall()),
            ("PatchFoodPayment",          "【R1】消费回补：买食物/修装备/打造/烟花款回流城市金库（4 处）", () => Patches.PatchFoodPayment.TryInstall()),
            ("PatchStatsRows",            "【R4】城市窗口统计行：特产/控制力（纯 Postfix；禁止容器重排与激活切换）", () => Patches.PatchStatsRows.TryInstall()),
            ("PatchInheritance",          "【R1】自然死亡遗产：家人 70% + 金库 30%（Actor.die prefix+postfix）", () => Patches.PatchInheritance.TryInstall()),
            ("PatchControlMapMode",       "【控制力地图】原版地图模式接管（Zones.getCurrentMapBorderMode / MetaTypeAsset.getZoneOptionState 前缀）", () => Patches.PatchControlMapMode.TryInstall()),
            ("PatchArmyLabel",            "【军队】地图上显示军队名称+数量（DebugConfig.isOn 门槛 + QuantumSpriteLibrary.drawArmies Transpiler）", () => Patches.PatchArmyLabel.TryInstall()),
            ("PatchNameplateGdp",         "【名牌 GDP】国家/城市铭牌追加 GDP（NameplateText.setText 前缀，随原版显示条件）", () => Patches.PatchNameplateGdp.TryInstall()),
            ("PatchLocalizedTextRefresh",  "【本地化】切语言同一帧重注入我们的键 + 让 LocalizedText 重读（LocalizedTextManager.setLanguage Postfix）", () => Patches.PatchLocalizedTextRefresh.TryInstall()),
        };

        /// <summary>已尝试安装（幂等标志）。</summary>
        public static bool Installed => _installed;

        /// <summary>补丁数量（供门禁/诊断）。</summary>
        public static int Count => Registry.Length;

        /// <summary>补丁标识清单（供诊断/文档一致性校验）。</summary>
        public static string[] Ids()
        {
            var ids = new string[Registry.Length];
            for (int i = 0; i < Registry.Length; i++) ids[i] = Registry[i].Id;
            return ids;
        }

        /// <summary>【诊断·2026-10-14】可选补丁掩码：游戏根目录放 ce_diag_mask.txt（内容为整数 n），
        /// 则只安装下标 i 满足 (n &amp; (1&lt;&lt;i)) != 0 的补丁；文件不存在 ⇒ 全部安装（发行行为不变）。</summary>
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
                    for (int i = 0; i < Registry.Length; i++)
                        sb.Append(((m & (1 << i)) != 0 ? "[装]" : "[跳]") + i + ":" + Registry[i].Id + " ");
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
            int ok = 0, fail = 0;
            int diagMask = ReadDiagMask();
            for (int i = 0; i < Registry.Length; i++)
            {
                var p = Registry[i];
                if (diagMask >= 0 && (diagMask & (1 << i)) == 0) continue;   // 诊断：本组不安装
                try
                {
                    p.Install();
                    ok++;
                }
                catch (System.Exception e)
                {
                    fail++;
                    Debug.LogError("[ClassicalEconomics] 补丁安装失败 [" + p.Id + "] " + p.Purpose + " :: " + e.Message);
                }
            }
            Debug.Log("[ClassicalEconomics] 补丁安装完成: 成功 " + ok + " / 失败 " + fail + " / 共 " + Registry.Length);
        }
    }
}
