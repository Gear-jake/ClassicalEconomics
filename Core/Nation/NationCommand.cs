using System;
using EconomyMod.Models;
using EconomyMod.Services;

namespace EconomyMod.Core.Nation
{
    /// <summary>治理动作枚举（统一命令门的唯一动作表；新增动作请在此追加，不要在 UI 里直调引擎）。</summary>
    internal enum NationAction
    {
        Claim = 0,          // 认领 / 换国
        LawLevel,           // 法律升/降档
        PolicyLevel,        // 国策档位（法典页）
        PolicyEnable,       // 持续政策启用（政策页）
        PolicyDisable,      // 持续政策取消
        DecreeRelief,       // 紧急救济
        DecreeFestival,     // 国庆庆典
        BuildMarket,        // 兴建市场
        BuildGranary,       // 兴建粮仓
        BeginNativePlacement, // 进入原版建筑放置模式
        BankRateTier,       // 银行·基准利率档
        BankQuotaTier,      // 银行·放贷额度档
        BankReserveTier,    // 银行·准备金率档
        BankPreset,         // 银行·预设通道（刺激/中性/抑制）
        BankFranchise,      // 商业政策·特许经营权
        BankFairPrice,      // 商业政策·低价法案
        DipDeclareWar,      // 外交·宣战
        DipSueForPeace,     // 外交·求和
        DipFormAlliance,    // 外交·结盟
        DipSignPact,        // 外交·经济协定
        DipGiveGift,        // 外交·赠礼
        DecisionChoose,     // 抉择事件定案
        ManualCollect,      // 手动采集
        CyclePhase,         // 手动切换经济阶段
        ClearHistory,       // 清空历史
        ResetHudLayout,     // 重置 HUD 布局
    }

    /// <summary>动作参数（按动作取用对应字段；未用到的留 null/0）。</summary>
    internal sealed class NationCommandArgs
    {
        // 全部字段显式初始化：本仓约定用显式初值消 CS0649（未用字段不应产生噪音告警）
        internal Kingdom Kingdom = null;       // Claim：目标国；LawLevel/PolicyLevel：所属国
        internal string LawKey = null;         // 法典/国策键
        internal int Level = 0;                // 目标档位
        internal NationEngine.PolicyKind PolicyKind = default(NationEngine.PolicyKind);
        internal int Tier = 0;                 // 持续政策目标档
        internal Kingdom Target = null;        // 外交目标国
        internal int PactTier = 0;             // 经济协定目标档
        internal City City = null;             // 建筑所在城
        internal string AssetId = null;        // 原版建筑 id
        internal string DisplayName = null;    // 原版建筑显示名（提示用）
        internal int Index = 0;                // 银行档位下标 / 预设通道号
        internal DecisionEvents.PendingEvent Pending = null;  // 抉择事件（必须传当前渲染的那一件）
        internal int Option = 0;               // 抉择选项下标
    }

    /// <summary>
    /// 一次治理动作的回执：<see cref="Ok"/> + 失败原因键 + 花费 + 效果描述（+ 完整回执文本）。
    /// 契约（0-E）：
    ///   · <see cref="ReasonKey"/> 非空 = 本类**已经**把原因提示给玩家了（<see cref="Reported"/> 为真）；
    ///   · 引擎自己会弹横幅的动作（政策/建筑/救济/庆典/认领/放置/外交），成功侧不重复弹；
    ///   · <see cref="ReceiptText"/> 是给窗口状态行用的完整一句（已本地化）。
    /// </summary>
    internal struct NationCommandResult
    {
        internal bool Ok;
        /// <summary>失败原因（既有 locale 键）；null = 无需提示或引擎已提示。</summary>
        internal string ReasonKey;
        /// <summary>原因键的格式参数（如 settings_compat 的 {0}）。</summary>
        internal object ReasonArg;
        /// <summary>本次花费（金币；0 = 无花费或引擎内部计价）。</summary>
        internal long Cost;
        /// <summary>"得到什么"（已本地化短句，可为 null）。</summary>
        internal string EffectSummary;
        /// <summary>已经给过玩家提示（本类或引擎内部）。</summary>
        internal bool Reported;
        /// <summary>完整回执（已本地化），供内阁状态行显示。</summary>
        internal string ReceiptText;
    }

    /// <summary>
    /// 【0-E】内阁治理动作的**唯一入口**（统一命令门 + 回执）。
    ///
    /// ## 为什么要有它
    /// 旧实现里 UI 直接调 8 个引擎的 22 个写入点，且：
    ///   · **点了没反应**：引擎在"玩法未启用 / 未认领 / 年度结算在途 / 冷却中 / 同档位重复"时
    ///     直接 `return false` 而不发任何提示（NationEngine 里这类分支有 11 处以上），UI 又不看返回值；
    ///   · **假成功**：银行三个档位/预设、商业政策两条、兼容模式下的外交三动作与手动切阶段，
    ///     都会在"实际没生效"的情况下给出（或至少不否认）成功反馈；
    ///   · **规则不一致**：侧栏只禁自己两项（`SideBar.cs` 的 collect/phase 特判），内阁按钮全不查结算期。
    ///
    /// ## 纪律
    ///   · 门控**先于**引擎调用：能静默失败的成因全部在这里拦下并给本地化原因；
    ///   · 一个动作 = 恰好一条玩家可见回执（引擎已弹的则不再弹）；
    ///   · 不写任何游戏状态、不加存档键、不新增 locale 键（原因/回执全部复用既有键）；
    ///   · 不改引擎行为：本类只是"先判门 → 再调引擎 → 出回执"。
    ///
    /// ## 结算期 / 后台统计的取舍（重要，见交付说明）
    /// `AnnualPipeline.IsSettling` 对**所有**动作都是硬门（分帧收尾在途时抢状态会污染周期）。
    /// `TradeSimulationWorker.IsBusy()` 只对**手动采集 / 手动切阶段**是硬门：后台每几秒就会为
    /// "实时刷新"提交一次周期，把 IsBusy 当所有按钮的门会让玩家随机点到"被拒"，
    /// 而对认领/法典/政策/建筑这些动作并没有并发收益（下一次统计自然会反映新状态）。
    /// </summary>
    internal static class NationCommand
    {
        // ───────────────────────── 复用的 locale 键（本轮不新增键） ─────────────────────────
        private const string KeyPlayDisabled = "cabinet_disabled";        // 中央银行家玩法已在设置中关闭
        private const string KeyNoNation     = "cabinet_no_nation";       // 你尚未认领国家
        private const string KeySettling     = "settling_marker";         // 结算中…
        private const string KeyPoorTreasury = "toast_nation_poor_treasury";
        private const string KeyCooldown     = "toast_nation_cooldown";
        private const string KeyClaimCool    = "nation_pick_cooldown";    // [内阁] 换国冷却中（每 {0} 年一次）
        private const string KeyNoSlot       = "toast_nation_no_slot";
        private const string KeyBuiltAlready = "toast_nation_built_already";
        private const string KeyNoBuilding   = "toast_nation_build_unavailable";
        private const string KeyBankOff      = "bank_disabled_note";      // （银行系统已在设置中关闭…）
        private const string KeyCompat       = "settings_compat";         // 兼容模式：{0}
        private const string KeyBankApplied  = "bank_preset_applied";     // 银行通道已调整。
        private const string KeyTreasury     = "cabinet_treasury";        // 王室金库：{0} 金币
        private const string KeyCycleIndex   = "overview_cycle";          // 周期 #{0}
        private const string KeyChoiceNext   = "event_choice_next";       // 还有 {0} 件待决 →
        private const string KeyChoiceNone   = "event_choice_none";       // 当前没有待决事件。

        /// <summary>上一次动作的完整回执（供内阁状态行渲染；空 = 无）。</summary>
        internal static string LastReceiptText { get; private set; }

        /// <summary>上一次动作是否成功（决定状态行配色）。</summary>
        internal static bool LastReceiptOk { get; private set; }

        /// <summary>上一次动作的花费（金币；0 = 无花费/引擎内部计价）。窗口状态行据此显示"花了多少"。</summary>
        internal static long LastReceiptCost { get; private set; }

        /// <summary>清空回执（世界卸载 / 打开面板时可选调用）。</summary>
        internal static void ClearReceipt()
        {
            LastReceiptText = null;
            LastReceiptOk = false;
            LastReceiptCost = 0L;
        }

        // ───────────────────────── 唯一入口 ─────────────────────────

        /// <summary>
        /// 执行一个治理动作：门控 → 引擎调用 → 回执。
        /// 永不抛异常（内部 try/catch）；调用方只需看 <see cref="NationCommandResult.Ok"/> 决定是否刷新界面。
        /// </summary>
        internal static NationCommandResult Try(NationAction pAction, NationCommandArgs pArgs = null)
        {
            try
            {
                var a = pArgs ?? EmptyArgs;
                switch (pAction)
                {
                    case NationAction.Claim:              return DoClaim(a);
                    case NationAction.LawLevel:           return DoLawLevel(a, false);
                    case NationAction.PolicyLevel:        return DoLawLevel(a, true);
                    case NationAction.PolicyEnable:       return DoPolicyEnable(a);
                    case NationAction.PolicyDisable:      return DoPolicyDisable(a);
                    case NationAction.DecreeRelief:       return DoDecree(a, true);
                    case NationAction.DecreeFestival:     return DoDecree(a, false);
                    case NationAction.BuildMarket:        return DoBuild(a, NationEngine.BuildingKind.Market);
                    case NationAction.BuildGranary:       return DoBuild(a, NationEngine.BuildingKind.Granary);
                    case NationAction.BeginNativePlacement: return DoNativePlacement(a);
                    case NationAction.BankRateTier:       return DoBankTier(pAction, 0, a.Index);
                    case NationAction.BankQuotaTier:      return DoBankTier(pAction, 1, a.Index);
                    case NationAction.BankReserveTier:    return DoBankTier(pAction, 2, a.Index);
                    case NationAction.BankPreset:         return DoBankPreset(a.Index);
                    case NationAction.BankFranchise:      return DoBankCommercePolicy(true);
                    case NationAction.BankFairPrice:      return DoBankCommercePolicy(false);
                    case NationAction.DipDeclareWar:      return DoDiplomacy(pAction, a.Target);
                    case NationAction.DipSueForPeace:     return DoDiplomacy(pAction, a.Target);
                    case NationAction.DipFormAlliance:    return DoDiplomacy(pAction, a.Target);
                    case NationAction.DipSignPact:        return DoDiplomacy(pAction, a.Target);
                    case NationAction.DipGiveGift:        return DoDiplomacy(pAction, a.Target);
                    case NationAction.DecisionChoose:     return DoDecisionChoose(a);
                    case NationAction.ManualCollect:      return DoManualCollect();
                    case NationAction.CyclePhase:         return DoCyclePhase();
                    case NationAction.ClearHistory:       return DoClearHistory();
                    case NationAction.ResetHudLayout:     return DoResetHudLayout();
                    default:                              return Reject(pAction, KeyPlayDisabled);
                }
            }
            catch (Exception e)
            {
                // 命令门自身绝不把异常抛给 UI（按钮回调里抛一次等于按键永久失灵）
                try { DebugLog("[ClassicalEconomics] 治理动作异常(" + pAction + "): " + e.Message); } catch (Exception) { }
                return Reject(pAction, KeyPlayDisabled);
            }
        }

        // ───────────────────────── 门控 ─────────────────────────

        /// <summary>通用门：玩法开关 → 是否已认领 → 年度结算在途 →（可选）后台统计在途。</summary>
        private static bool PassGate(NationAction pAction, bool pNeedPlayEnabled, bool pNeedNation,
            bool pNeedWorkerIdle, out NationCommandResult pFail)
        {
            pFail = default(NationCommandResult);

            var cfg = UnrestConfig.Instance;
            if (cfg == null) { pFail = Reject(pAction, KeyPlayDisabled); return false; }
            // 只有"扮演层"动作才要求 nation_play_enabled；采集/切阶段/清历史属于全局工具，不受它约束。
            if (pNeedPlayEnabled && !cfg.NationPlayEnabled) { pFail = Reject(pAction, KeyPlayDisabled); return false; }
            if (pNeedNation && NationEngine.NationKingdomId == 0L) { pFail = Reject(pAction, KeyNoNation); return false; }

            // 年度分帧收尾在途：任何治理动作都不许挤进管线（会污染周期状态）
            if (AnnualPipeline.IsSettling) { pFail = Reject(pAction, KeySettling); return false; }

            if (pNeedWorkerIdle && TradeSimulationWorker.IsBusy())
            {
                // 后台统计在途：与"结算中"同一句话（都在算账）；理想文案见交付说明的建议新键
                pFail = Reject(pAction, KeySettling);
                return false;
            }
            return true;
        }

        /// <summary>兼容模式硬门：帝盒/外交大修已让位，本类动作在兼容模式下没有落点。</summary>
        private static bool PassCompat(NationAction pAction, out NationCommandResult pFail)
        {
            pFail = default(NationCommandResult);
            if (!Compat.CompatMode.Active) return true;
            string state = "";
            try { state = LocalizationService.Get(Compat.CompatMode.StateKey()); } catch (Exception) { }
            pFail = Reject(pAction, KeyCompat, state);
            return false;
        }

        // ───────────────────────── 动作实现 ─────────────────────────

        /// <summary>认领 / 换国。冷却判据与 <c>NationEngine.Claim</c> 完全一致（B3：曾认领过就受冷却约束）。</summary>
        private static NationCommandResult DoClaim(NationCommandArgs pArgs)
        {
            var k = pArgs.Kingdom;
            NationCommandResult fail;
            if (!PassGate(NationAction.Claim, true, false, false, out fail)) return fail;
            if (k == null || k.data == null) return Reject(NationAction.Claim, KeyNoNation);
            if (k.data.id == NationEngine.NationKingdomId) return Reject(NationAction.Claim, KeyNoNation);

            int year = CurrentYear();
            // 与引擎同一判据（引擎在该分支静默 return false，所以必须在这里先拦）
            if (NationEngine._hasEverClaimed
                && (long)year - NationEngine.LastSwitchYear < NationEngine.SwitchCooldownYears)
            {
                return Reject(NationAction.Claim, KeyClaimCool, NationEngine.SwitchCooldownYears);
            }

            string noteKey;
            bool ok = NationEngine.Claim(k, year, out noteKey);
            if (!ok)
            {
                // 走到这里只剩"引擎内部其它原因"（国家已亡/已被认领等）——仍然给一句原因，不静默
                return Reject(NationAction.Claim, string.IsNullOrEmpty(noteKey) ? KeyNoNation : noteKey);
            }
            // 引擎内部已弹 toast_nation_claim（含国名与金库），命令门只补窗口状态行
            return Succeed(NationAction.Claim, 0,
                Lf("cabinet_nation", GameHelpers.SafeKingdomName(k)), true);
        }

        /// <summary>法典升/降档（<paramref name="pPolicy"/> = true 时是国策档位）。</summary>
        private static NationCommandResult DoLawLevel(NationCommandArgs pArgs, bool pPolicy)
        {
            var action = pPolicy ? NationAction.PolicyLevel : NationAction.LawLevel;
            NationCommandResult fail;
            if (!PassGate(action, true, true, false, out fail)) return fail;

            var k = pArgs.Kingdom;
            string key = pArgs.LawKey;
            int level = pArgs.Level;
            if (k == null || k.data == null || string.IsNullOrEmpty(key)) return Reject(action, KeyNoNation);

            // 同档位重复点击：引擎静默 return false（旧实现=点了没反应），这里给明确回执
            int cur = pPolicy ? LawEngine.GetPolicyLevel(k.data.id, key) : LawEngine.GetLawLevel(k.data.id, key);
            if (cur == level)
            {
                return Succeed(action, 0, LawLevelLabel(key, level), false);
            }

            // 升档花费预览（引擎内部同一函数扣费，此处只用于回执；降档免费）
            long cost = 0L;
            if (level > cur)
            {
                try { cost = (long)(pPolicy ? LawEngine.PolicyUpgradeCost(k, level) : LawEngine.LawUpgradeCost(k, level)); }
                catch (Exception) { cost = 0L; }
            }

            string msgKey;
            bool ok = pPolicy
                ? LawEngine.SetPolicyLevel(k, key, level, out msgKey)
                : LawEngine.SetLawLevel(k, key, level, out msgKey);

            if (!ok)
            {
                // 引擎在 noteKey 里给了原因（金库不足 / AI 国财政不足）；为空时按金库不足处理
                return Reject(action, string.IsNullOrEmpty(msgKey) ? KeyPoorTreasury : msgKey);
            }
            // 法典引擎自己**不弹**横幅（只回 noteKey），所以回执由命令门发
            return Succeed(action, cost, LawLevelLabel(key, level), false);
        }

        private static NationCommandResult DoPolicyEnable(NationCommandArgs pArgs)
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.PolicyEnable, true, true, false, out fail)) return fail;

            var kind = pArgs.PolicyKind;
            int tier = pArgs.Tier;
            int cur = NationEngine.GetPolicyTier(kind);
            if (cur == tier) return Succeed(NationAction.PolicyEnable, 0, PolicyCaption(kind, tier), false);

            int year = CurrentYear();
            var cfg = UnrestConfig.Instance;
            if (cur < 0 && cfg != null && NationEngine.SlotCount >= cfg.PolicySlots)
            {
                // 槽位已满（引擎会 toast，但那是在它的静默分支之外；先拦可以给出同一条原因）
                return Reject(NationAction.PolicyEnable, KeyNoSlot, cfg.PolicySlots);
            }

            // 费用预览（引擎内部同源）
            long cost = 0L;
            try { cost = (long)NationEngine.PolicyAnnualCost(kind, tier); } catch (Exception) { cost = 0L; }

            if (!NationEngine.EnablePolicy(kind, tier, year))
            {
                // 引擎在这条路径上已经弹过（金库不足 / 槽位满）；不再重复弹
                return Fail(NationAction.PolicyEnable, KeyPoorTreasury, true);
            }
            return Succeed(NationAction.PolicyEnable, cost, PolicyCaption(kind, tier), true);
        }

        private static NationCommandResult DoPolicyDisable(NationCommandArgs pArgs)
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.PolicyDisable, true, true, false, out fail)) return fail;

            var kind = pArgs.PolicyKind;
            if (NationEngine.GetPolicyTier(kind) < 0) return Succeed(NationAction.PolicyDisable, 0, null, false);

            if (!NationEngine.DisablePolicy(kind))
            {
                // 引擎静默 return false 的唯一分支：本就没有启用；上面已提前判掉，这里兜底仍给回执
                return Succeed(NationAction.PolicyDisable, 0, null, false);
            }
            return Succeed(NationAction.PolicyDisable, 0, PolicyCaption(kind, -1), true);
        }

        /// <summary>法令（紧急救济 / 国庆庆典）。</summary>
        private static NationCommandResult DoDecree(NationCommandArgs pArgs, bool pRelief)
        {
            var action = pRelief ? NationAction.DecreeRelief : NationAction.DecreeFestival;
            NationCommandResult fail;
            if (!PassGate(action, true, true, false, out fail)) return fail;

            int year = CurrentYear();
            int ready = pRelief ? NationEngine.ReliefReadyYear : NationEngine.FestivalReadyYear;
            if (year < ready)
            {
                // 引擎会弹 toast_nation_cooldown；命令门先拦，理由与它一致
                return Reject(action, KeyCooldown);
            }

            bool ok = pRelief ? NationEngine.TryEmergencyRelief(year) : NationEngine.TryFestival(year);
            if (!ok)
            {
                // 金库不足：引擎已弹 toast_nation_poor_treasury（不再重复）
                return Fail(action, KeyPoorTreasury, true);
            }
            // 成功横幅由引擎发（含金额）
            return Succeed(action, 0, null, true);
        }

        /// <summary>兴建市场 / 粮仓。</summary>
        private static NationCommandResult DoBuild(NationCommandArgs pArgs, NationEngine.BuildingKind pKind)
        {
            var action = pKind == NationEngine.BuildingKind.Market ? NationAction.BuildMarket : NationAction.BuildGranary;
            NationCommandResult fail;
            if (!PassGate(action, true, true, false, out fail)) return fail;

            var k = GameHelpers.FindKingdom(NationEngine.NationKingdomId);
            var city = pArgs.City;
            if (k == null || city == null) return Reject(action, KeyNoNation);

            long cityId;
            try { cityId = city.id; } catch (Exception) { return Reject(action, KeyNoNation); }
            if (NationEngine.IsMarketCity(cityId) || NationEngine.IsGranaryCity(cityId))
            {
                return Reject(action, KeyBuiltAlready);
            }
            // 【0-B B5】本版可能根本没有对应建筑资产（粮仓就没有）：先判，避免"先扣钱再退回"
            bool available = pKind == NationEngine.BuildingKind.Market
                ? NationEngine.MarketBuildAvailable
                : NationEngine.GranaryBuildAvailable;
            if (!available) return Reject(action, KeyNoBuilding);

            if (!NationEngine.TryBuild(k, city, pKind, CurrentYear()))
            {
                return Fail(action, KeyPoorTreasury, true);
            }
            string label = LocalizationService.Get(pKind == NationEngine.BuildingKind.Market
                ? "nation_build_market" : "nation_build_granary");
            return Succeed(action, 0, Lf("cabinet_city_hdr", GameHelpers.SafeCityName(city)) + " · " + label, true);
        }

        private static NationCommandResult DoNativePlacement(NationCommandArgs pArgs)
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.BeginNativePlacement, true, true, false, out fail)) return fail;
            if (string.IsNullOrEmpty(pArgs.AssetId)) return Reject(NationAction.BeginNativePlacement, KeyNoBuilding);

            // 资产不存在时引擎会弹 toast_nation_build_unavailable；命令门先判同一条原因
            bool exists = false;
            try { exists = AssetManager.buildings.get(pArgs.AssetId) != null; } catch (Exception) { exists = false; }
            if (!exists) return Reject(NationAction.BeginNativePlacement, KeyNoBuilding);

            string display = string.IsNullOrEmpty(pArgs.DisplayName) ? pArgs.AssetId : pArgs.DisplayName;
            if (!NationEngine.BeginNativePlacement(pArgs.AssetId, display))
            {
                return Fail(NationAction.BeginNativePlacement, KeyNoBuilding, true);
            }
            return Succeed(NationAction.BeginNativePlacement, 0, display, true);
        }

        /// <summary>银行三要素档位（0=利率 1=额度 2=准备金）。</summary>
        private static NationCommandResult DoBankTier(NationAction pAction, int pWhich, int pTier)
        {
            NationCommandResult fail;
            if (!PassGate(pAction, true, true, false, out fail)) return fail;
            if (!PassCompat(pAction, out fail)) return fail;

            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.BankEnabled) return Reject(pAction, KeyBankOff);
            if (pTier < 0 || pTier > 2) return Reject(pAction, KeyBankOff);

            int cur = pWhich == 0 ? BankEngine.RateTier : (pWhich == 1 ? BankEngine.QuotaTier : BankEngine.ReserveTier);
            if (cur == pTier) return Succeed(pAction, 0, BankTierLabel(pWhich, pTier), false);

            if (pWhich == 0) BankEngine.RateTier = pTier;
            else if (pWhich == 1) BankEngine.QuotaTier = pTier;
            else BankEngine.ReserveTier = pTier;

            return Succeed(pAction, 0, BankTierLabel(pWhich, pTier), false);
        }

        private static NationCommandResult DoBankPreset(int pChannel)
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.BankPreset, true, true, false, out fail)) return fail;
            if (!PassCompat(NationAction.BankPreset, out fail)) return fail;

            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.BankEnabled) return Reject(NationAction.BankPreset, KeyBankOff);
            if (pChannel < 0 || pChannel > 2) return Reject(NationAction.BankPreset, KeyBankOff);

            BankEngine.ApplyChannel(pChannel);
            // 旧实现无条件弹 bank_preset_applied（银行业务被关掉时=假成功）；命令门已先判门
            return Succeed(NationAction.BankPreset, 0, BankPresetLabel(pChannel), false);
        }

        /// <summary>商业政策两条（特许经营权 / 低价法案，互斥）。</summary>
        private static NationCommandResult DoBankCommercePolicy(bool pFranchise)
        {
            var action = pFranchise ? NationAction.BankFranchise : NationAction.BankFairPrice;
            NationCommandResult fail;
            if (!PassGate(action, true, true, false, out fail)) return fail;
            if (!PassCompat(action, out fail)) return fail;

            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.BankEnabled) return Reject(action, KeyBankOff);

            bool now = pFranchise ? BankEngine.FranchiseOn : BankEngine.FairPriceOn;
            bool next = !now;
            if (pFranchise) BankEngine.SetFranchise(next);
            else BankEngine.SetFairPrice(next);

            // 互斥会被引擎顺手关掉另一条（SetFranchise(on) 会清 FairPrice），回执里说清当前状态
            string detail = Lf(pFranchise ? "bank_policy_franchise" : "bank_policy_fairprice",
                LocalizationService.Get(next ? "bank_policy_on" : "bank_policy_off"));
            return Succeed(action, 0, detail, false);
        }

        /// <summary>外交五动作。</summary>
        private static NationCommandResult DoDiplomacy(NationAction pAction, Kingdom pTarget)
        {
            NationCommandResult fail;
            if (!PassGate(pAction, true, true, false, out fail)) return fail;
            // 【假成功修】NationDiplomacy 在兼容模式下先写 ok 键再 return false（UI 会报"宣战成功"）
            if (!PassCompat(pAction, out fail)) return fail;
            if (pTarget == null || pTarget.data == null) return Reject(pAction, "toast_dip_no_nation");

            string msgKey;
            bool ok;
            switch (pAction)
            {
                case NationAction.DipDeclareWar:   ok = NationDiplomacy.DeclareWar(pTarget, out msgKey); break;
                case NationAction.DipSueForPeace:  ok = NationDiplomacy.SueForPeace(pTarget, out msgKey); break;
                case NationAction.DipFormAlliance: ok = NationDiplomacy.FormAlliance(pTarget, out msgKey); break;
                case NationAction.DipSignPact:
                    {
                        int tier = NationDiplomacy.PactTier(NationEngine.NationKingdomId);
                        ok = NationDiplomacy.SignPact(pTarget, tier >= 0 ? tier + 1 : 0, out msgKey);
                        break;
                    }
                default:                           ok = NationDiplomacy.GiveGift(pTarget, out msgKey); break;
            }

            string name = GameHelpers.SafeKingdomName(pTarget);
            if (!ok)
            {
                // 外交引擎每条失败分支都写了 msgKey（含"金库不足/已处于战争/对方拒绝"），照它弹
                return Reject(pAction, string.IsNullOrEmpty(msgKey) ? "toast_dip_failed" : msgKey, name);
            }
            // 成功横幅由命令门发（外交引擎只回 msgKey）
            return SucceedWithKey(pAction, msgKey, name);
        }

        private static NationCommandResult DoDecisionChoose(NationCommandArgs pArgs)
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.DecisionChoose, true, false, false, out fail)) return fail;
            if (pArgs.Pending == null) return Reject(NationAction.DecisionChoose, KeyChoiceNone);

            bool settled = DecisionEvents.Choose(pArgs.Pending, pArgs.Option);
            if (!settled)
            {
                // 【0-A】Choose 已经会弹具体原因（找不到/不合法），这里只补状态行、不重复弹
                return Fail(NationAction.DecisionChoose, KeyChoiceNone, true);
            }
            int left = DecisionEvents.PendingCount;
            return Succeed(NationAction.DecisionChoose, 0,
                left > 0 ? Lf(KeyChoiceNext, left) : L(KeyChoiceNone), false);
        }

        private static NationCommandResult DoManualCollect()
        {
            // 采集不需要"已认领国家"（全世界统计），但必须在结算/后台统计之外
            NationCommandResult fail;
            if (!PassGate(NationAction.ManualCollect, false, false, true, out fail)) return fail;

            EconomyModMain.ManualCollect();

            string detail = Lf(KeyTreasury, NationEngine.FormatGold(NationEngine.Treasury))
                            + " · " + Lf(KeyCycleIndex, EconomyEngine.CycleIndex);
            return Succeed(NationAction.ManualCollect, 0, detail, false);
        }

        private static NationCommandResult DoCyclePhase()
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.CyclePhase, false, false, true, out fail)) return fail;
            // 【假成功修】兼容模式下 SetPhaseManual 只切显示标签、一分钱不动（旧实现=假成功）
            if (!PassCompat(NationAction.CyclePhase, out fail)) return fail;

            EconomyPhase next;
            switch (EconomyCycleModulator.CurrentPhase)
            {
                case EconomyPhase.Boom:       next = EconomyPhase.Recession; break;
                case EconomyPhase.Recession:  next = EconomyPhase.Depression; break;
                case EconomyPhase.Depression: next = EconomyPhase.Recovery; break;
                default:                                            next = EconomyPhase.Boom; break;
            }
            EconomyCycleModulator.SetPhaseManual(next);
            return Succeed(NationAction.CyclePhase, 0, PhaseLabel(next), false);
        }

        private static NationCommandResult DoClearHistory()
        {
            NationCommandResult fail;
            if (!PassGate(NationAction.ClearHistory, false, false, false, out fail)) return fail;
            HistoryService.ClearHistory();
            return Succeed(NationAction.ClearHistory, 0, null, false);
        }

        private static NationCommandResult DoResetHudLayout()
        {
            var hud = EconomyMod.UI.EconomyHUD.Instance;
            if (hud == null) return Reject(NationAction.ResetHudLayout, KeyNoNation);
            hud.ResetLayout();
            return Succeed(NationAction.ResetHudLayout, 0, null, false);
        }

        // ───────────────────────── 回执构造 ─────────────────────────

        private static readonly NationCommandArgs EmptyArgs = new NationCommandArgs();

        /// <summary>成功回执。<paramref name="pAlreadyToasted"/> = 引擎内部已经弹过横幅（不重复弹）。</summary>
        private static NationCommandResult Succeed(NationAction pAction, long pCost, string pDetail, bool pAlreadyToasted)
        {
            var r = new NationCommandResult
            {
                Ok = true,
                Cost = pCost,
                EffectSummary = pDetail,
                ReceiptText = Compose(Label(pAction), pDetail)
            };
            if (!pAlreadyToasted) Report(r.ReceiptText);
            r.Reported = true;
            Publish(r);
            return r;
        }

        /// <summary>成功回执（文案直接来自某个既有 locale 键 + 参数，例如外交的 toast_dip_*_ok）。</summary>
        private static NationCommandResult SucceedWithKey(NationAction pAction, string pKey, object pArg)
        {
            var r = new NationCommandResult
            {
                Ok = true,
                EffectSummary = pArg != null ? SafeFormat(L(pKey), pArg) : L(pKey),
                ReceiptText = Compose(Label(pAction), pArg != null ? SafeFormat(L(pKey), pArg) : L(pKey))
            };
            Report(r.ReceiptText);
            r.Reported = true;
            Publish(r);
            return r;
        }

        /// <summary>
        /// 失败回执。<paramref name="pAlreadyReported"/> = 引擎内部已经弹过（本部只补状态行，不再弹）。
        /// </summary>
        private static NationCommandResult Fail(NationAction pAction, string pReasonKey, bool pAlreadyReported)
        {
            var r = new NationCommandResult
            {
                Ok = false,
                ReasonKey = pReasonKey,
                ReceiptText = Compose(Label(pAction), LocalizationService.Get(pReasonKey))
            };
            if (!pAlreadyReported) Report(r.ReceiptText);
            r.Reported = true;
            Publish(r);
            return r;
        }

        private static NationCommandResult Reject(NationAction pAction, string pReasonKey, object pReasonArg = null)
        {
            var reason = pReasonArg != null ? SafeFormat(L(pReasonKey), pReasonArg) : L(pReasonKey);
            var r = new NationCommandResult
            {
                Ok = false,
                ReasonKey = pReasonKey,
                ReasonArg = pReasonArg,
                ReceiptText = Compose(Label(pAction), reason)
            };
            Report(r.ReceiptText);
            r.Reported = true;
            Publish(r);
            return r;
        }

        private static void Publish(NationCommandResult pResult)
        {
            LastReceiptText = pResult.ReceiptText;
            LastReceiptOk = pResult.Ok;
            LastReceiptCost = pResult.Cost;
        }

        /// <summary>唯一的玩家可见出口（禁止在其它地方拼 CJK 文案）。</summary>
        private static void Report(string pText)
        {
            if (string.IsNullOrEmpty(pText)) return;
            try { GameHelpers.Notify(pText); } catch (Exception) { }
        }

        private static string Compose(string pLabel, string pDetail)
        {
            if (string.IsNullOrEmpty(pDetail)) return pLabel;
            if (string.IsNullOrEmpty(pLabel)) return pDetail;
            return pLabel + " — " + pDetail;   // ASCII 分隔符：不进 locale（不新增键）
        }

        /// <summary>动作名（全部取既有键；缺键时回落该键名本身，不会崩）。</summary>
        private static string Label(NationAction pAction)
        {
            switch (pAction)
            {
                case NationAction.Claim:                return L("sidebar_nation");
                case NationAction.LawLevel:             return L("cabinet_tab_codex");
                case NationAction.PolicyLevel:          return L("cabinet_tab_policy");
                case NationAction.PolicyEnable:         return L("cabinet_policies");
                case NationAction.PolicyDisable:        return L("cabinet_policies");
                case NationAction.DecreeRelief:         return L("nation_decree_relief");
                case NationAction.DecreeFestival:       return L("nation_decree_festival");
                case NationAction.BuildMarket:          return L("nation_build_market");
                case NationAction.BuildGranary:         return L("nation_build_granary");
                case NationAction.BeginNativePlacement: return L("cabinet_place_mode");
                case NationAction.BankRateTier:         return L("bank_rate_label");
                case NationAction.BankQuotaTier:        return L("bank_quota_label");
                case NationAction.BankReserveTier:      return L("bank_reserve_label");
                case NationAction.BankPreset:           return L("cabinet_tab_bank");
                case NationAction.BankFranchise:        return L("bank_policy_franchise");
                case NationAction.BankFairPrice:        return L("bank_policy_fairprice");
                case NationAction.DipDeclareWar:        return L("cabinet_dip_war");
                case NationAction.DipSueForPeace:       return L("cabinet_dip_peace");
                case NationAction.DipFormAlliance:      return L("cabinet_dip_alliance");
                case NationAction.DipSignPact:          return L("cabinet_dip_pact");
                case NationAction.DipGiveGift:          return L("cabinet_dip_gift");
                case NationAction.DecisionChoose:       return L("cabinet_pending_open");
                case NationAction.ManualCollect:        return L("sidebar_collect");
                case NationAction.CyclePhase:           return L("sidebar_phase");
                case NationAction.ClearHistory:         return L("sidebar_clear");
                case NationAction.ResetHudLayout:       return L("sidebar_reset");
                default:                                return "";
            }
        }

        /// <summary>法律/国策档位名（`key_lvN` 优先，缺失回落 `law_lvN`，与法典页显示口径一致）。</summary>
        private static string LawLevelLabel(string pKey, int pLevel)
        {
            string k = pKey + "_lv" + pLevel;
            string v = L(k);
            if (v == k) v = L("law_lv" + pLevel);
            return v;
        }

        private static string PolicyCaption(NationEngine.PolicyKind pKind, int pTier)
        {
            string name = NationEngine.PolicyName(pKind);
            if (pTier < 0) return name;
            return name + " " + (pTier + 1).ToString();
        }

        private static string BankTierLabel(int pWhich, int pTier)
        {
            string key = (pWhich == 0 ? "bank_rate_" : pWhich == 1 ? "bank_quota_" : "bank_reserve_")
                         + (pTier <= 0 ? "high" : pTier == 1 ? "mid" : "low");
            string v = L(key);
            return v == key ? pTier.ToString() : v;
        }

        private static string BankPresetLabel(int pChannel)
        {
            string key = pChannel == 0 ? "bank_preset_stimulus" : pChannel == 1 ? "bank_preset_neutral" : "bank_preset_suppress";
            string v = L(key);
            return v == key ? L(KeyBankApplied) : v;
        }

        private static string PhaseLabel(EconomyPhase pPhase)
        {
            string key;
            switch (pPhase)
            {
                case EconomyPhase.Boom:       key = "cycle_phase_boom"; break;
                case EconomyPhase.Recession:  key = "cycle_phase_recession"; break;
                case EconomyPhase.Depression: key = "cycle_phase_depression"; break;
                default:                                            key = "cycle_phase_recovery"; break;
            }
            return L(key);
        }

        private static int CurrentYear()
        {
            try { return EconomyModMain.GetCurrentGameYear(); } catch (Exception) { return 0; }
        }

        private static string L(string pKey) => LocalizationService.Get(pKey);

        private static string Lf(string pKey, params object[] pArgs)
        {
            try { return string.Format(L(pKey), pArgs); } catch (Exception) { return L(pKey); }
        }

        private static string SafeFormat(string pFormat, object pArg)
        {
            try { return string.Format(pFormat, pArg); } catch (Exception) { return pFormat; }
        }

        private static void DebugLog(string pMsg)
        {
            try { UnityEngine.Debug.LogWarning(pMsg); } catch (Exception) { }
        }
    }
}
