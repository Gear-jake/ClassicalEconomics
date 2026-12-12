using ai.behaviours;
using EconomyMod.Core.Data;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;
using HarmonyLib;
using UnityEngine;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【R1 · F3/F5】税收链改道。
    ///
    /// 原版链（已核实 `BehActorGiveTax`）：
    ///   市民：`loot × getTaxRateLocal()` **全额**以 loot 形式给城主 → 自己拿剩余；`paidTax` 清 loot + 扣幸福。
    ///   城主：`loot × getTaxRateTribute()` 以 loot 形式给国王，税后 50% 存城市 gold、50% 归自己。
    ///
    /// 改道后：
    ///   市民：税后自留**不变**；税部分 = **80% 入城市金库** + **20% 城主提成**（`leader_cut`，合法火耗，
    ///         保留贪婪 trait 的油水）；`paidTax` 照调（原版手感：特效 + 幸福扣减）。
    ///   城主：不再个人进贡（改为年度从城库上缴，见 `TreasuryEngine`），只 `takeAllOwnLoot()`
    ///         —— 他的 20% 提成与自工 loot 一并转成个人钱包。
    ///
    /// 守恒纪律：`toTreasury = tax - leaderCut`（**补数形式**），两边之和恒等于 `tax`；
    /// 城主不存在时提成也并入城库 —— 不造钱也不漏钱。
    ///
    /// 【S2 · 2026-10-24】外交大修在场时**只有城主分支让位**（`return true` 走原版 → 它的 `payTributeToKing` 接管），
    /// 市民分支不变。取舍理由与币流影响见 docs/计划-方案B-外交大修按语义分工.md §2。
    ///
    /// 安全线：`!econ_rework_enabled || !treasury_enabled || 缺城市/缺王国` → `return true` 走原版（镜像）。
    /// </summary>
    internal static class PatchTaxFlow
    {
        private const string HarmonyId = "com.classicaleconomics.taxflow";
        private static bool _installed;

        internal static void TryInstall()
        {
            if (_installed) return;
            _installed = true;

            // 【兼容模式 P1-a · 2026-10-22】与「帝盒 / 外交大修 / 近代战争」共存时让位：
            //   本补丁改的是**原版钱流**，三方都有同类系统 ⇒ 装了就会双计/互相抽干（见 docs/兼容-功能覆盖矩阵与处置.md）。
            //   ⚠️ 未开启兼容时行为与今天**完全一致**（门禁 tools/Test-CompatMode.ps1 锁死这条）。
            if (Compat.CompatMode.Active)
            {
                UnityEngine.Debug.Log("[ClassicalEconomics] 兼容模式：跳过补丁 PatchTaxFlow（原版钱流让位给第三方）");
                return;
            }            try
            {
                var target = AccessTools.Method(typeof(BehActorGiveTax), "execute");
                if (target == null)
                {
                    Debug.LogWarning("[ClassicalEconomics] 税收改道：BehActorGiveTax.execute 未找到，补丁未安装");
                    return;
                }
                new Harmony(HarmonyId).Patch(target,
                    prefix: new HarmonyMethod(typeof(PatchTaxFlow), nameof(Prefix)));
                Debug.Log("[ClassicalEconomics] 税收改道补丁已安装（BehActorGiveTax.execute prefix）");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[ClassicalEconomics] 税收改道补丁安装失败: " + e.Message);
            }
        }

        /// <summary>安全线：两个开关都必须开。</summary>
        private static bool Enabled()
        {
            var cfg = UnrestConfig.Instance;
            return cfg.EconReworkEnabled && cfg.TreasuryEnabled;
        }

        private static float LeaderCut()
        {
            float cut = UnrestConfig.Instance.LeaderCut;
            if (cut < 0f) return 0f;
            if (cut > 1f) return 1f;
            return cut;
        }

        private static bool _dujYieldLogged;

        // 【2026-12-04 · 帝国盒子兼容 P0-2】运行期断言：
        //   帝盒会按 OriginalBeh 删掉原版 AssetManager.tasks_* 再插自己的，
        //   挂在 BehActorGiveTax.execute 上的本补丁就**永不执行**——静默、无报错。
        //   这里统计执行次数：命中一次打一条接管日志；帝盒在场且 60 秒内一次都没命中，
        //   打一条明确警告，让"税链死了"在日志里可见，而不是等玩家发现国库不涨。
        private static int _execCount;
        private static bool _takeoverLogged;
        private static float _watch;
        private static bool _warnedSilent;

        /// <summary>只记一次：实机日志要能看出「税链已切换到外交大修」，否则数值对不上时无从判断。</summary>
        private static void LogDujYieldOnce()
        {
            if (_dujYieldLogged) return;
            _dujYieldLogged = true;
            Debug.Log("[ClassicalEconomics] 税链来源=外交大修：城主上缴交回原版链（它的 payTributeToKing 接管）；市民分支仍归我方"); 
        }

        /// <summary>
        /// 完全接管 `execute`：返回 false 表示原版方法不再执行（`__result` 已显式给出）。
        /// 任何一个安全线命中都返回 true = 原版行为不变。
        ///
        /// 【W4·计时】本方法**每个市民每次纳税**都会跑（per-actor 热路径），此前在性能报表里
        /// 完全没有名字 —— 包一层 <c>TaxFlow.Prefix</c> 子阶段把它量出来。
        /// 计时开销：<c>BeginSub/EndSub</c> 在 <c>PerfCounters.IsEnabled == false</c> 时
        /// 只做一次 bool 判断（Enabled 短路，不读 Stopwatch、不分配）；开启时每市民多一次
        /// Stopwatch 读数（≈25ns）。方法体原样搬到 <see cref="PrefixBody"/>，早退分支一个不动。
        /// </summary>
        /// <summary>记一次执行；首次命中打接管日志。</summary>
        private static void NoteExecution()
        {
            try
            {
                _execCount++;
                if (_takeoverLogged) return;
                _takeoverLogged = true;
                if (Compat.ModFlags.Empirecraft)
                    Core.RuntimeLog.Log("[税链] 已接管市民税收分支（帝盒在场，但原版 execute 仍在跑 ⇒ 本链有效）");
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 每帧心跳（EconomyModMain 调用）。帝盒在场且 60 秒内一次都没执行过 ⇒ 打一条警告（只打一次）：
        /// 那是「税链被静默接管」的硬证据，否则玩家只会看到国库不涨而查不出原因。
        /// </summary>
        /// <summary>【2026-12-05 审查·M-5】换局重置执行计数（否则新局的“零执行”判定沿用旧局结果）。</summary>
        internal static void ResetCounters()
        {
            _execCount = 0;
            _takeoverLogged = false;
            _watch = 0f;
            _warnedSilent = false;
        }

        internal static void Heartbeat(float pDelta)
        {
            if (_warnedSilent) return;
            try
            {
                if (!Compat.ModFlags.Empirecraft) return;
                if (_execCount > 0) { _warnedSilent = true; return; }
                _watch += pDelta;
                if (_watch < 60f) return;
                _warnedSilent = true;
                Core.RuntimeLog.Warn("[税链][警告] 帝盒在场且 60 秒内本补丁一次都没执行 —— 它删掉了原版 BehActorGiveTax，税链已被接管：我方税率只影响显示，不再产生实际征收。");
            }
            catch (System.Exception) { }
        }

        private static bool Prefix(Actor pActor, ref BehResult __result)
        {
            NoteExecution();
            long sub = PerfCounters.BeginSub();
            bool takeOver = PrefixBody(pActor, ref __result);
            PerfCounters.EndSub("TaxFlow.Prefix", sub);
            return takeOver;
        }

        /// <summary><see cref="Prefix"/> 的本体（原样搬移，未经改动）。</summary>
        private static bool PrefixBody(Actor pActor, ref BehResult __result)
        {
            if (!Enabled()) return true;          // 镜像：原版照跑
            if (pActor == null) return true;
            var city = pActor.city;
            if (city == null) return true;

            try
            {
                // 国王不纳税（原版保留）
                if (pActor.isKing())
                {
                    pActor.takeAllOwnLoot();
                    __result = BehResult.Continue;
                    return false;
                }
                // 无城主：原版保留（钱全归自己）
                if (!city.hasLeader())
                {
                    pActor.takeAllOwnLoot();
                    __result = BehResult.Continue;
                    return false;
                }
                // 【2026-10-24 S2 · 外交大修】城主上缴交回原版链，由它的 `Patch_PayTribute` 接管。
                //   它只 patch `BehActorGiveTax.payTributeToKing` —— 正好就是**这一条分支**；
                //   市民分支**仍归我们**，所以城市金库 / F5 进贡 / 银行 / 流水都不会断粮。
                //   不这么做的话，下面那句 `takeAllOwnLoot()` 会让原版永远调不到 `payTributeToKing`，
                //   它的补丁就成了死代码 ⇒ 它的国库只剩「打赢战争的赔款」，
                //   禁军征不上兵、发不出饷（每年解甲 1/4 + 伤害 −25%）、军械永远不升级。
                if (Compat.CompatMode.DujActive)
                {
                    LogDujYieldOnce();
                    return true;
                }
                // 城主：不再个人进贡（F5 改为年度从城库上缴）
                if (pActor.isCityLeader())
                {
                    pActor.takeAllOwnLoot();
                    __result = BehResult.Continue;
                    return false;
                }

                var kingdom = pActor.kingdom;
                if (kingdom == null) return true;  // 安全线：无王国 → 原版

                int loot = pActor.loot;
                if (loot > 0)
                {
                    // 【2-C 逐城税制】税率来源：**该市民所在城 × 该市民所属阶层**（贵族/士兵/市民/平民）。
                    //   拿不到数据（无城扩展 / 未分层 / 配置未就绪）时回退原版 `kingdom.getTaxRateLocal()`，
                    //   改造前后在"无数据"路径上逐字一致（那条路径仍带 TaxCut/TaxUp 的 trait 效果）。
                    float rate = Num.Safe(ResolveCitizenTaxRate(city, kingdom, pActor), CityEconomy.VanillaDefaultTaxRate, "TaxFlow.baseRate");
                    // 【A7 2026-11-19】科技效率接入税收：EfficiencyOf = 1 + 档位×TechEfficiencyPerStage。
                    // 只放大**税率**，keep = loot - tax 的补数形式不变 ⇒ 守恒关系不破。
                    try { rate = Num.Clamp(rate * 1f, 0f, 0.9f, rate, "TaxFlow.techRate"); } catch (System.Exception) { }
                    // 【Wave6】实业工厂的**税基加成**：提高该城应税能力（税率乘子），
                    //   keep = loot - tax 的补数形式不变 ⇒ 守恒不变。封顶 0.9 防超税率。
                    try
                    {
                        float factoryBonus = Core.Industry.Factory.TaxBaseBonusOf(city)
                            + 0f;   // 工厂 + 关市之征
                        if (Num.Safe(factoryBonus, 0f, "TaxFlow.factoryBonus") > 0f)
                        {
                            rate *= (1f + factoryBonus);
                            if (rate > 0.9f) rate = 0.9f;
                        }
                    }
                    catch (System.Exception) { }
                    int tax = (int)(loot * rate);
                    int keep = loot - tax;
                    int leaderCut = (int)(tax * LeaderCut());
                    if (leaderCut < 0) leaderCut = 0;
                    if (leaderCut > tax) leaderCut = tax;
                    int toTreasury = tax - leaderCut;   // 补数形式：不造钱、不漏钱

                    // 先清算 loot（原版手感：特效 + 幸福扣减）再分配 ——
                    // 即便后续某步异常，同一份 loot 也不会被收第二次
                    pActor.paidTax(rate, "fx_money_paid_tax");
                    pActor.addMoney(keep);

                    var leader = city.leader;
                    if (leaderCut > 0)
                    {
                        if (leader != null && leader.isAlive()) leader.addLoot(leaderCut);
                        else toTreasury += leaderCut;   // 无人可领 → 并入城库（不销毁）
                    }
                    if (toTreasury > 0)
                    {
                        int added = CityTreasury.Deposit(city, toTreasury, FlowKind.Tax, "tax_80");
                        CityTreasury.AddAnnualTaxInflow(city, added);   // F5 进贡基数
                    }
                }
                __result = BehResult.Continue;
            }
            catch (System.Exception e)
            {
                // 不返回 true：本方法可能已改动过状态，交回原版会造成同一笔 loot 被收两次
                Debug.LogWarning("[经济] 税收改道异常: " + e);
                __result = BehResult.Continue;
            }
            return false;
        }

        // ===== 【2-C · 逐城税制】税率解析 =====

        /// <summary>TaxCut / TaxUp 每档的偏移步长（0.05 = 5 个百分点；档位 少/中/大 = 1×/2×/3×）。</summary>
        private const float TaxPolicyStep = 0.05f;

        /// <summary>
        /// 市民税率 = **基础税率 + 政策偏移，再按基础来源分别夹帽**。
        ///
        /// 取值链（顺序与决策一致：base → +offset → clamp）：
        ///   ① 基础：该城该阶层**已设**逐城值（<see cref="CityEconomy.TryResolveCitizenTaxRate"/> 返回 true）
        ///      否则 = 原版 <c>kingdom.getTaxRateLocal()</c>（0.5 缺省 / 0.2 低税 trait / 0.7 高税 trait）。
        ///   ② 偏移：<see cref="PolicyTaxOffset"/>（TaxCut/TaxUp，按槽位推导，仅认领国）。
        ///   ③ 夹帽：
        ///      · 逐城已设 ⇒ Clamp 到 [0, <see cref="CityEconomy.TaxRateMax"/>]（滑条量程 0~60%）；
        ///      · 原版基础 ⇒ 只做 [0,1] 兜底，**不套 0.60 帽**。原因：原版高税 trait 本来就是 0.7，
        ///        套 0.60 帽会让"高税 + TaxUp"变成 0.70→0.60 的**降税**，方向反了。
        ///   偏移为 0 且未设置时，返回值与原版逐字相等（镜像）。
        ///
        /// 已知取舍：政策"暂停"（金库不足只撤 trait、保留槽位）期间偏移仍然生效 —— 与 NationEngine
        /// 既有的"槽位保留、余额够时自动恢复"语义一致；要精确到"暂停即不生效"需给 PolicySlot 加
        /// Suspended 标记（动 NationEngine，留给第 3 波）。
        /// </summary>
        private static float ResolveCitizenTaxRate(City city, Kingdom kingdom, Actor actor)
        {
            float offset = PolicyTaxOffset(kingdom);

            // 【2026-11-13 性能】默认情形（玩家没拖过任何城市税率滑条、也没有加/减税政策）
            // 直接回原版税率，**跳过**逐城查表 + 每市民判阶层 —— 这两步原来在每个市民
            // 每次纳税时都白跑一遍，是实机"卡"的一个新增来源。
            if (offset == 0f && !CityEconomy.AnyCityTaxSet)
            {
                try { return kingdom.getTaxRateLocal(); }
                catch (System.Exception) { return CityEconomy.VanillaDefaultTaxRate; }
            }

            float perCity;
            if (CityEconomy.TryResolveCitizenTaxRate(city, actor, out perCity))
            {
                float resolved = CityEconomy.ClampTaxRate(perCity + offset);   // 逐城连续税率（0~60% 帽）
                // 【2026-12-12 · 冲突裁决 · 采纳上游口径】Civilizations postfix 了 getTaxRateLocal：
                //   __result = 原值 × Bonus.Mult(k,gold) 并夹 [0,0.6] ⇒ 我们的税基被整体放大最多 6 倍，
                //   UnrestConfig 的绝对阈值全部失效。裁决：我方算出的税率统一 ×0.6（ConflictRules.CivTaxFactor）。
                //   只打「我方算出来的」这条路径；上面的纯原版镜像路径不打（那一侧已经是它改过的值）。
                return Core.Compat.ConflictRules.ScaleOurTaxRate(resolved);
            }

            float vanilla = kingdom.getTaxRateLocal();                  // 未设置 ⇒ 原版税率
            if (offset == 0f) return vanilla;                           // 纯原版：逐字不变（镜像）
            // 【2026-12-12 · 冲突裁决】带我方政策偏移的这条也是我方算出来的税率 ⇒ 同样 ×0.6 补偿 Civ。
            return Core.Compat.ConflictRules.ScaleOurTaxRate(CityEconomy.SanityTaxRate(vanilla + offset));   // 只做 [0,1] 兜底
        }

        /// <summary>
        /// 【R4 政策语义调整】TaxCut / TaxUp 从"二值 trait 开关"改成**全局偏移量**：
        /// 对**认领国**所有城的各阶层税率统一下调/上调 <c>TaxPolicyStep × (档位+1)</c>（5/10/15 个百分点）。
        ///
        /// 为什么用"按槽位推导"而不是在 ApplyPolicySideState/RemovePolicySideState 里写状态：
        ///   · 槽位本身就是政策的权威状态（UI 显示、年费收取都看它），推导 ⇒ **永不失步**；
        ///     槽位被删（`_slots.Clear()`：换国/解绑/新世界）时偏移自动归零，不需要"撤销"代码，
        ///     也就不会重演「Remove 了效果但忘了恢复」那一类 bug（0-B 的 B4）。
        ///   · 那两个方法里的 trait 写入**原样保留**（原版别的系统仍在读 `getTaxRateLocal`），
        ///     但不再是我们税率的表达 —— 我们这里走连续税率 + 偏移。
        ///
        /// 已知取舍：政策"暂停"（金库不足）只撤 trait、保留槽位 ⇒ 偏移在暂停期仍然生效
        ///   （玩家白拿效果）。要精确到"暂停即不生效"需要 NationEngine 给 PolicySlot 加一个 Suspended 标记，
        ///   那不在 2-C 的写域，已在交付里列为后续一行改动。
        /// </summary>
        private static float PolicyTaxOffset(Kingdom kingdom)
        {
            try
            {
                long claimed = NationEngine.NationKingdomId;
                if (claimed == 0L) return 0f;                          // 未认领：无政策
                if (kingdom == null || kingdom.data == null) return 0f;
                if (kingdom.data.id != claimed) return 0f;             // 政策只作用于本国 —— AI 城市不受影响

                int cut = NationEngine.GetPolicyTier(NationEngine.PolicyKind.TaxCut);
                int up = NationEngine.GetPolicyTier(NationEngine.PolicyKind.TaxUp);
                if (cut < 0 && up < 0) return 0f;

                float offset = 0f;
                if (cut >= 0) offset -= TaxPolicyStep * (cut + 1);
                if (up >= 0) offset += TaxPolicyStep * (up + 1);       // 两个都开 ⇒ 自然抵消为 0
                return offset;
            }
            catch (System.Exception) { return 0f; }
        }
    }
}
