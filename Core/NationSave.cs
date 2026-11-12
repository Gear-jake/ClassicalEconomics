using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EconomyMod.Core.Treasury;
using EconomyMod.Services;
using HarmonyLib;

namespace EconomyMod.Core
{
    /// <summary>
    /// 中央银行家存档持久化（v1.3.0）：把认领国状态（金库/认领/政策槽/建筑记录/政绩/
    /// 外交协定与好感）与 GDP 折线历史写入王国 data（rb_nat_* / rb_hist 键），
    /// 经 MapBox.saveSave（前缀写盘）与 loadSave（后缀读回）手动 Harmony 补丁——
    /// 与 LawSave 同机制（注解补丁对预编译 DLL 不可靠，首帧手动 Patch）。
    /// 任一环节异常则回退本局记忆（日志警告一次，不阻塞游戏）。
    /// </summary>
    public static class NationSave
    {
        private const string HarmonyId = "com.classicaleconomics.nationsave";
        private const int MaxSlotKeys = 5;   // 与 NationEngine.MaxSlots 一致（避免读档跨版本爆键）
        private static bool _installed;
        private static bool _loadWarned;

        /// <summary>
        /// 幂等安装；由 EconomyTickRunner 首帧调用。
        /// </summary>
        public static void TryInstall()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                // WorldBox 0.51.2 真实存档 API：保存=SaveManager.saveWorldToDirectory(public static)，
                // 读档=SaveManager.loadWorld()（无参实例方法，手动/自动/工坊读档的唯一入口）。
                // 注意：loadWorld 的 postfix 时机太早——loadData 只把任务塞进 SmoothLoader 队列就
                // 返回（分帧异步加载），postfix 时 map_stats/kingdoms 尚未恢复。所以读档恢复
                // 必须挂在 MapBox.finishingUpLoading()（SmoothLoader 最后一帧"Finishing up..."，
                // 读档与新世界两条路径都会走到，与 ActorHistory 同款锚点）。
                var save = AccessTools.Method(typeof(SaveManager), "saveWorldToDirectory");
                var worldReady = AccessTools.Method(typeof(MapBox), "finishingUpLoading");
                if (save == null || worldReady == null)
                {
                    UnityEngine.Debug.LogWarning("[ClassicalEconomics] 中央银行家存档：SaveManager.saveWorldToDirectory/MapBox.finishingUpLoading 未找到，回退本局记忆");
                    return;
                }
                var harmony = new Harmony(HarmonyId);
                harmony.Patch(save, prefix: new HarmonyMethod(typeof(NationSave), nameof(SavePrefix)));
                harmony.Patch(save, postfix: new HarmonyMethod(typeof(NationSave), nameof(SavePostfixSidecar)));
                harmony.Patch(worldReady, postfix: new HarmonyMethod(typeof(NationSave), nameof(LoadWorldReady)));
                UnityEngine.Debug.Log("[ClassicalEconomics] 中央银行家存档补丁已安装（saveWorldToDirectory + finishingUpLoading）");
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 中央银行家存档补丁安装失败: " + e.Message);
            }
        }

        /// <summary>写盘前把内存状态同步进认领国 data（未认领则跳过）。</summary>
        private static void SavePrefix()
        {
            try
            {
                if (World.world == null) return;

                // 世界 ID 必须在原版序列化 MapStats 之前写入（v2.1.14）：postfix 执行时原版已
                // 序列化完毕，写键不会进档。双通道落盘（custom_data + 王国 data 键）见 WorldIdentity。
                try
                {
                    string wid = WorldIdentity.GetOrCreateWorldId();
                    WorldIdentity.WriteWorldId(wid);
                }
                catch (System.Exception) { }

                long nationId = NationEngine._nationKingdomId;
                var nation = GameHelpers.FindKingdom(nationId);

                // GDP 历史：全局数据，挂认领国（若有）否则第一个王国；无王国则不存
                Kingdom histHost = nation;
                if (histHost == null)
                {
                    var snapshot = GameHelpers.KingdomSnapshot();
                    if (snapshot != null && snapshot.Count > 0) histHost = snapshot[0];
                }
                if (histHost != null && histHost.data != null)
                {
                    try { histHost.data.set(SaveSchema.History, HistoryService.Serialize()); }
                    catch (System.Exception) { }
                    // 事件流（时间线）：与历史同宿主，读档按时间正序恢复（普通+重大+类型计数）
                    try { histHost.data.set(SaveSchema.EventStream, EventStreamService.Serialize()); }
                    catch (System.Exception) { }
                }

                // 【2-D】逐城税率落盘：**放在认领国守卫之前** —— 税率属于城市、跟着城市走，
                //   未认领国的城（以及刚被玩家丢掉的城市）也必须能存，否则"设过又换国"会丢设置。
                //   写策略见 CityTreasury 文件头：只写非默认值，等于全局默认的城删键。
                SaveAllCityTax();

                if (nation == null || nation.data == null || nationId == 0) return;

                try { nation.data.set(SaveSchema.NationKingdom, nationId.ToString(CultureInfo.InvariantCulture)); }
                catch (System.Exception) { }
                // 【1-B 国库并轨】`rb_nat_treasury` 不再承载"玩家国库"的新语义（键已废弃，见 SaveSchema）。
                //   保留写侧只为 **1-A 的 econ-off 旧钱包兜底**（NationEngine.AddTreasury 在总开关关闭时
                //   仍写 `_treasury`）：已迁移的档这里写 0，未迁移的档写的是旧钱包余额（读档侧会再尝试迁移）。
                try { nation.data.set(SaveSchema.NationTreasury, NationEngine._treasury.ToString(CultureInfo.InvariantCulture)); }
                catch (System.Exception) { }
                // 【1-B】换国冷却基准年：与认领国同宿主，读档还原（0-B 的冷却依赖它，此前从未持久化）
                try { nation.data.set(SaveSchema.NationSwitchYear, (long)NationEngine._lastSwitchYear); }
                catch (System.Exception) { }
                // 【W3.2】存档结构版本：纯追加键，旧版本读到会忽略；读档侧缺键 = 0（legacy）
                try { nation.data.set(SaveSchema.SchemaVersion, SaveSchema.Version.ToString(CultureInfo.InvariantCulture)); }
                catch (System.Exception) { }
                // 【1-B】退役键清扫：国债/皇店下线后残留的键（含按前缀堆积的单城持债键）在存盘时删掉。
                //   顺带让这 4 个"废弃但仍冻结"的常量保持**有代码引用**（Test-SaveSchema 的 const-never-used 契约），
                //   即使 1-D 把对应引擎文件删干净也不会变红。
                CleanupRetiredKeys(nation);

                // 政策槽：固定写满 MaxSlotKeys 个键——空槽写空串覆盖盘上旧值，
                // 防止"删除槽位后再存档，读档时旧键复活已删槽位"
                for (int i = 0; i < MaxSlotKeys; i++)
                {
                    string v = "";
                    if (i < NationEngine._slots.Count)
                    {
                        var s = NationEngine._slots[i];
                        v = string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3}",
                            (int)s.Kind, s.Tier, s.StartYear, s.TotalSpent);
                    }
                    try { nation.data.set(SaveSchema.NationSlot(i), v); }
                    catch (System.Exception) { }
                }

                // 建筑记录（cityId:kind;...）
                if (NationEngine._cityBuildings.Count > 0)
                {
                    var sb = new StringBuilder(256);
                    foreach (var kv in NationEngine._cityBuildings)
                        sb.Append(kv.Key).Append(':').Append(kv.Value).Append(';');
                    try { nation.data.set(SaveSchema.NationBuildings, sb.ToString()); }
                    catch (System.Exception) { }
                }

                // 政绩记录（环形按时间正序：year|key|amount|giniB|avgB|giniA|avgA|closed;...）
                // 注：v1.6.2 及以前为含 priceB/priceA 的 10 槽位，读档兼容，写盘不再含价格。
                int rc = NationEngine._recordCount;
                if (rc > 0)
                {
                    var sb = new StringBuilder(512);
                    int head = NationEngine._recordHead;
                    int start = (head - rc + NationEngine.RecordCapacity) % NationEngine.RecordCapacity;
                    var inv = CultureInfo.InvariantCulture;
                    for (int i = 0; i < rc; i++)
                    {
                        var r = NationEngine._records[(start + i) % NationEngine.RecordCapacity];
                        if (r == null) continue;
                        sb.Append(r.Year).Append('|')
                          .Append(r.Key ?? "").Append('|')
                          .Append(r.Amount).Append('|')
                          .Append(r.GiniBefore.ToString("F4", inv)).Append('|')
                          .Append(r.AvgBefore.ToString("F2", inv)).Append('|')
                          .Append(r.GiniAfter.ToString("F4", inv)).Append('|')
                          .Append(r.AvgAfter.ToString("F2", inv)).Append('|')
                          .Append(r.Closed ? '1' : '0').Append(';');
                    }
                    try { nation.data.set(SaveSchema.NationRecords, sb.ToString()); }
                    catch (System.Exception) { }
                }

                // 外交协定与好感
                if (NationDiplomacy._pacts.Count > 0)
                {
                    var sb = new StringBuilder(64);
                    foreach (var kv in NationDiplomacy._pacts)
                        sb.Append(kv.Key).Append(':').Append(kv.Value).Append(';');
                    try { nation.data.set(SaveSchema.NationPacts, sb.ToString()); }
                    catch (System.Exception) { }
                }
                if (NationDiplomacy._goodwill.Count > 0)
                {
                    var sb = new StringBuilder(64);
                    foreach (var kv in NationDiplomacy._goodwill)
                        sb.Append(kv.Key).Append(':').Append(kv.Value).Append(';');
                    try { nation.data.set(SaveSchema.NationGoodwill, sb.ToString()); }
                    catch (System.Exception) { }
                }

                // 抉择事件：挂起/冷却/全局冷却（rb_ev_*，挂认领国 data）
                DecisionEvents.Serialize((key, value) =>
                {
                    try { nation.data.set(key, value ?? ""); }
                    catch (System.Exception) { }
                });

                // 银行：三要素/商业政策/城市账本/AI 池（rb_bank_*）
                BankEngine.Serialize((key, value) =>
                {
                    try { nation.data.set(key, value ?? ""); }
                    catch (System.Exception) { }
                });
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 保存后把历史/事件流写入世界 ID 历史库（fixed persistentDataPath，不随存档目录漂移——
        /// autosaves 目录是 epoch 秒命名、手动槽是 saves/saveN，目录漂移正是"打开其他世界再回档
        /// 找不到历史"的根源，故不再写存档目录旁挂副本）。postfix 在原版写盘完成后执行，
        /// 只做外部文件写入，绝不阻断原版保存。
        /// </summary>
        private static void SavePostfixSidecar(string pFolder, SavedMap __result)
        {
            if (__result == null) return;
            try
            {
                // 主写：世界 ID 历史库（ID 随存档持久，读档按它恢复）
                string worldId = WorldIdentity.GetOrCreateWorldId();
                if (!string.IsNullOrEmpty(worldId))
                {
                    HistoryService.SaveToWorldStore(worldId);
                    EventStreamService.SaveToWorldStore(worldId);
                }
                UnityEngine.Debug.Log("[ClassicalEconomics] 世界库写入 worldId=" + worldId
                    + " events=" + EventStreamService.Count
                    + " major=" + EventStreamService.MajorCount);
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 世界就绪恢复（唯一锚点：MapBox.finishingUpLoading postfix，SmoothLoader 最后一帧
        /// "Finishing up..."——读档与新世界两条路径都会走到，且此时 World.world / map_stats /
        /// kingdoms / cities / units 全部就绪，相机已恢复）。
        /// 判定：custom_data 有 ce_world_id 键 = 读档（ID 随存档反序列化回来）；
        ///       无键 = 新世界（generateNewMap 里 new MapStats）或旧版存档首次进入。
        /// 历史统一先清空再恢复：读档 → 按 ID 开世界库（缺文件回退王国 data 键）；
        /// 新世界 → 从零记录（引擎全部重置；旧档升级时王国 data 键仍兜底恢复）。
        /// </summary>
        private static void LoadWorldReady()
        {
            try
            {
                if (World.world == null) return;
                UnityEngine.Debug.Log("[ClassicalEconomics] 世界就绪锚点触发（finishingUpLoading）");

                // 【2026-10-18】军队命名（城市名+军，数量由面板统计）：读档/新世界立刻生效（不必等第一次年度结算）。
                // 幂等 + 受 EconReworkEnabled && NationPlayEnabled 门控 ⇒ 关掉时一个写调用都不做。
                try
                {
                    int renamed = Core.Military.ArmyRegistry.RunYear();
                    UnityEngine.Debug.Log("[ClassicalEconomics] 军队命名就绪（改名 " + renamed + " 支）");
                }
                catch (System.Exception) { }

                // 【2026-10-18】控制力地图：**必须挂在这个锚点**（而不是 Initialize）——
                //   Initialize 跑在模组加载时，那时 World.world 还是 null，覆盖层建不出来；
                //   而 RefreshOverview 要等年度周期结束才调（默认配置下可能很久）。
                //   这里世界/城市/地图尺寸都就绪，按 ui_prefs.json 恢复"上次是开着的"状态并立刻着色。
                try { ControlMapMode.RestoreFromPrefs(); }
                catch (System.Exception e) { UnityEngine.Debug.LogWarning("[ClassicalEconomics] 控制力地图恢复失败: " + e.Message); }

                // 世界已切换：强制重建王国快照/索引（缓存判定含 MapStats 对象引用，这里再显式
                // 失效一道），确保后面的王国 data 键恢复读到的必须是本世界的王国，而不是上一局。
                GameHelpers.InvalidateKingdomSnapshot();
                GameHelpers.RefreshKingdomIndex();

                string worldId = null;
                bool freshWorld = false;
                HistoryService.ClearHistory();
                EventStreamService.Clear();
                try
                {
                    worldId = WorldIdentity.PeekWorldId();
                    freshWorld = string.IsNullOrEmpty(worldId);
                    if (freshWorld)
                    {
                        WorldIdentity.ResetSession(); // 防会话缓存残留上一局 ID
                        WorldIdentity.WriteWorldId(WorldIdentity.GetOrCreateWorldId()); // 生成 + 双通道写入（保存时落盘）
                        EconomyModMain.ResetAllEngines(); // 新世界：引擎/历史/事件流从零开始
                        // 旧档升级兼容：旧版没有世界 ID 键但王国 data 里有历史 → 兜底恢复
                        RestoreHistAndStreamFallback(true, true);
                        UnityEngine.Debug.Log("[ClassicalEconomics] 新世界/旧档升级进入 worldId="
                            + WorldIdentity.PeekWorldId() + "（引擎已重置，记录从零开始）");
                    }
                    else
                    {
                        bool histOk = HistoryService.LoadFromWorldStore(worldId);
                        bool eventsOk = EventStreamService.LoadFromWorldStore(worldId);
                        if (!histOk || !eventsOk)
                            RestoreHistAndStreamFallback(!histOk, !eventsOk);
                        InheritanceEngine.Reset(); // 读档：清旧世界对象引用（扫描索引下周期自愈重建）
                        UnityEngine.Debug.Log("[ClassicalEconomics] 读档世界库恢复 worldId=" + worldId
                            + " hist=" + HistoryService.GetRecent(1).Count + "/" + histOk
                            + " events=" + EventStreamService.Count + "/" + eventsOk);
                    }
                }
                catch (System.Exception e)
                {
                    UnityEngine.Debug.LogWarning("[ClassicalEconomics] 世界库恢复异常: " + e.Message);
                }

                // 历史/事件流第二通道：写盘时挂认领国或第一个王国（任意王国 data 键）
                RestoreHistAndStreamFallback(
                    HistoryService.GetRecent(1).Count == 0,
                    EventStreamService.Count == 0);

                // 【2-D】逐城税率读回。时机必须在这里：**在 freshWorld 分支的 ResetAllEngines()
                //   之后** —— 那条路径会走 AnnualEconomy.Reset() → CityEconomy.Clear() 整表换新，
                //   若在此之前读回，值会被随后的清表抹掉。
                //   老档没有 rb_city_tax_* 键 ⇒ 全部回退全局默认（零迁移成本，行为等同第 1 波之前）。
                LoadAllCityTax();

                // 抉择事件状态（挂认领国 data，与写盘同键位）
                string evPending = ReadAnyKingdomKey(SaveSchema.EventPending);
                string evCooldown = ReadAnyKingdomKey(SaveSchema.EventCooldown);
                string evLastGlobal = ReadAnyKingdomKey(SaveSchema.EventLastGlobal);
                string evChains = ReadAnyKingdomKey(SaveSchema.EventChains);
                if (evPending != null || evCooldown != null || evChains != null)
                    DecisionEvents.Restore(evPending, evCooldown, evLastGlobal, evChains);

                // 银行状态（与写盘同键位）
                string bankSet = ReadAnyKingdomKey(SaveSchema.BankSettings);
                string bankLedger = ReadAnyKingdomKey(SaveSchema.BankLedger);
                string bankAi = ReadAnyKingdomKey(SaveSchema.BankAi);
                if (bankSet != null || bankLedger != null || bankAi != null)
                    BankEngine.Restore(bankSet, bankLedger, bankAi);

                // 认领国状态：遍历王国找到写有 rb_nat_kingdom 键的数据
                var snapshot = GameHelpers.KingdomSnapshot();
                if (snapshot != null)
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        var k = snapshot[i];
                        if (k == null || k.data == null) continue;
                        string kingIdStr = null;
                        try { k.data.get(SaveSchema.NationKingdom, out kingIdStr); }
                        catch (System.Exception) { }
                        if (string.IsNullOrEmpty(kingIdStr)) continue;

                        RestoreNation(k);
                        break; // 只有一个认领国
                    }
                }

                // 恢复/清空完成后主动刷新 UI：数据已在内存，但可能已打开的窗口缓存了旧版本
                // （不主动触发则显示空白，需等年度边界或用户操作才重建）。
                try { EconomyMod.UI.EconomyUI.RefreshOverview(refreshCabinet: true); }
                catch (System.Exception) { }
                try { EconomyMod.UI.EventWindow.Instance?.InvalidateContent(); }
                catch (System.Exception) { }
                try { EconomyMod.UI.EventChoiceWindow.Instance?.OnYearBoundary(); }
                catch (System.Exception) { }

                // 读档恢复完成后触发年份基线对齐：防止 Tick 把读档年份误判为"新地图"
                // 而触发 ResetAllEngines 清掉刚恢复的历史/事件流/法典。
                var loaded = EconomyModMain.OnSaveLoaded;
                if (loaded != null)
                {
                    try { loaded(); } catch (System.Exception) { }
                }
            }
            catch (System.Exception)
            {
                if (!_loadWarned)
                {
                    _loadWarned = true;
                    UnityEngine.Debug.LogWarning("[ClassicalEconomics] 中央银行家存档恢复失败，本局按默认状态运行");
                }
            }
        }

        /// <summary>按需从王国 data 键兜底恢复历史/事件流（世界库缺失、旧档升级或恢复失败时）。</summary>
        private static void RestoreHistAndStreamFallback(bool tryHist, bool tryStream)
        {
            if (tryHist)
            {
                string hist = ReadAnyKingdomKey(SaveSchema.History);
                if (hist != null)
                {
                    HistoryService.Restore(hist);
                    UnityEngine.Debug.Log("[ClassicalEconomics] 历史由王国 data 键恢复（worldstore 兜底）");
                }
            }
            if (tryStream)
            {
                string evStream = ReadAnyKingdomKey(SaveSchema.EventStream);
                if (evStream != null)
                {
                    EventStreamService.Restore(evStream);
                    UnityEngine.Debug.Log("[ClassicalEconomics] 事件流由王国 data 键恢复（worldstore 兜底）");
                }
            }
        }

        private static void RestoreNation(Kingdom nation)
        {
            var data = nation.data;
            string v = null;

            // 认领国 + 金库
            try { data.get(SaveSchema.NationKingdom, out v); } catch (System.Exception) { }
            long kid = 0;
            if (v != null && long.TryParse(v, out kid) && GameHelpers.FindKingdom(kid) != null)
            {
                NationEngine._nationKingdomId = kid;
                NationEngine._nationName = GameHelpers.SafeKingdomName(GameHelpers.FindKingdom(kid));
                // 【1-B】档里存在认领国 ⇒ "曾经认领过"为真。0-B 的换国冷却判据是
                // `_hasEverClaimed && (currentYear - _lastSwitchYear) < SwitchCooldownYears`，
                // 而 _hasEverClaimed 只活在内存里（Unbind 不清、读档即丢）⇒ 不在这里补回，
                // 光持久化 _lastSwitchYear 也拦不住"读档后立刻重置换国"。
                NationEngine._hasEverClaimed = true;
            }
            else
            {
                NationEngine._nationKingdomId = 0;
                NationEngine._nationName = null;
            }
            // W1 旧国库：**先按旧语义还原**（1-A 的 econ-off 旧钱包兜底路径要用它，不能回归），
            // 再尝试一次性并入 W2；并入成功后旧键与旧钱包一起清零，钱只留在 W2 一处。
            long legacyTreasury = 0L;
            try { data.get(SaveSchema.NationTreasury, out v); } catch (System.Exception) { }
            if (v != null && long.TryParse(v, out legacyTreasury)) NationEngine._treasury = legacyTreasury;
            MigrateLegacyTreasury(nation, legacyTreasury);
            // 【1-B】换国冷却基准年（此前从未持久化 ⇒ 读档即可重置换国冷却）
            RestoreSwitchYear(nation);

            // 【W3.2】存档结构版本：缺键 = 旧档（0），当前无迁移动作，仅记录以便日后迁移
            int schemaVersion = 0;
            try
            {
                string verStr = null;
                data.get(SaveSchema.SchemaVersion, out verStr);
                if (!string.IsNullOrEmpty(verStr)) int.TryParse(verStr, out schemaVersion);
            }
            catch (System.Exception) { }

            // 政策槽
            NationEngine._slots.Clear();
            for (int i = 0; i < MaxSlotKeys; i++)
            {
                try { data.get(SaveSchema.NationSlot(i), out v); } catch (System.Exception) { v = null; }
                if (string.IsNullOrEmpty(v)) continue;
                string[] f = v.Split(':');
                if (f.Length < 4) continue;
                int kind, tier, startYear;
                long spent;
                if (!int.TryParse(f[0], out kind) || !int.TryParse(f[1], out tier)
                    || !int.TryParse(f[2], out startYear) || !long.TryParse(f[3], out spent)) continue;
                if (kind < 0 || kind > (int)NationEngine.PolicyKind.Tariff) continue;
                if (tier < 0 || tier >= NationEngine.TierCount) continue;
                NationEngine._slots.Add(new NationEngine.PolicySlot
                {
                    Kind = (NationEngine.PolicyKind)kind,
                    Tier = tier,
                    StartYear = startYear,
                    TotalSpent = spent
                });
            }

            // 建筑记录
            NationEngine._cityBuildings.Clear();
            try { data.get(SaveSchema.NationBuildings, out v); } catch (System.Exception) { v = null; }
            if (!string.IsNullOrEmpty(v))
            {
                foreach (var pair in v.Split(';'))
                {
                    if (string.IsNullOrEmpty(pair)) continue;
                    string[] f = pair.Split(':');
                    long cid;
                    int kind;
                    if (f.Length >= 2 && long.TryParse(f[0], out cid) && int.TryParse(f[1], out kind))
                        NationEngine._cityBuildings[cid] = kind;
                }
            }

            // 政绩记录
            NationEngine._recordHead = 0;
            NationEngine._recordCount = 0;
            for (int i = 0; i < NationEngine._records.Length; i++) NationEngine._records[i] = null;
            try { data.get(SaveSchema.NationRecords, out v); } catch (System.Exception) { v = null; }
            if (!string.IsNullOrEmpty(v))
            {
                var inv = CultureInfo.InvariantCulture;
                foreach (var entry in v.Split(';'))
                {
                    if (string.IsNullOrEmpty(entry)) continue;
                    string[] f = entry.Split('|');
                    // 兼容两种格式：
                    // - 新（v1.6.3+）：year|key|amount|giniB|avgB|giniA|avgA|closed（8 槽）
                    // - 旧（≤v1.6.2）：year|key|amount|giniB|avgB|priceB|giniA|avgA|priceA|closed（10 槽，price 忽略）
                    if (f.Length < 8) continue;
                    int year;
                    long amount;
                    float gb, ab, ga, aa;
                    if (!int.TryParse(f[0], out year) || !long.TryParse(f[2], out amount)) continue;
                    if (!float.TryParse(f[3], NumberStyles.Float, inv, out gb)) gb = 0f;
                    if (!float.TryParse(f[4], NumberStyles.Float, inv, out ab)) ab = 0f;
                    if (f.Length >= 10)
                    {
                        // 旧格式：priceB 在 5、priceA 在 8，忽略；giniA/avgA 在 6/7
                        if (!float.TryParse(f[6], NumberStyles.Float, inv, out ga)) ga = 0f;
                        if (!float.TryParse(f[7], NumberStyles.Float, inv, out aa)) aa = 0f;
                    }
                    else
                    {
                        if (!float.TryParse(f[5], NumberStyles.Float, inv, out ga)) ga = 0f;
                        if (!float.TryParse(f[6], NumberStyles.Float, inv, out aa)) aa = 0f;
                    }
                    var r = new NationEngine.NationRecord
                    {
                        Year = year,
                        Key = f[1],
                        Amount = amount,
                        GiniBefore = gb, AvgBefore = ab,
                        GiniAfter = ga, AvgAfter = aa,
                        Closed = f.Length >= 10 ? f[9] == "1" : f[7] == "1"
                    };
                    NationEngine._records[NationEngine._recordHead] = r;
                    NationEngine._recordHead = (NationEngine._recordHead + 1) % NationEngine._records.Length;
                    if (NationEngine._recordCount < NationEngine._records.Length) NationEngine._recordCount++;
                }
            }

            // 外交协定与好感
            NationDiplomacy._pacts.Clear();
            try { data.get(SaveSchema.NationPacts, out v); } catch (System.Exception) { v = null; }
            if (!string.IsNullOrEmpty(v))
            {
                foreach (var pair in v.Split(';'))
                {
                    if (string.IsNullOrEmpty(pair)) continue;
                    string[] f = pair.Split(':');
                    long pid;
                    int tier;
                    if (f.Length >= 2 && long.TryParse(f[0], out pid) && int.TryParse(f[1], out tier)
                        && tier >= 0 && tier < NationEngine.TierCount)
                        NationDiplomacy._pacts[pid] = tier;
                }
            }
            NationDiplomacy._goodwill.Clear();
            try { data.get(SaveSchema.NationGoodwill, out v); } catch (System.Exception) { v = null; }
            if (!string.IsNullOrEmpty(v))
            {
                foreach (var pair in v.Split(';'))
                {
                    if (string.IsNullOrEmpty(pair)) continue;
                    string[] f = pair.Split(':');
                    long pid;
                    int val;
                    if (f.Length >= 2 && long.TryParse(f[0], out pid) && int.TryParse(f[1], out val))
                        NationDiplomacy._goodwill[pid] = val;
                }
            }

            UnityEngine.Debug.Log($"[ClassicalEconomics] 中央银行家存档已恢复：schema=v{schemaVersion} 金库(W2)={KingdomTreasury.Get(nation)} 旧钱包(W1)={NationEngine._treasury} 政策={NationEngine._slots.Count} 建筑={NationEngine._cityBuildings.Count} 政绩={NationEngine._recordCount} 协定={NationDiplomacy._pacts.Count}");
        }

        // ===== 【1-B】旧档迁移 / 退役键清扫 / 换国冷却 =====

        /// <summary>
        /// 【1-B 国库并轨】把 W1 旧国库（<see cref="SaveSchema.NationTreasury"/>，字符串存的 long）
        /// **一次性并入** W2 王国金库（<see cref="SaveSchema.KingTreasury"/>，由 <see cref="KingdomTreasury"/> 托管）。
        ///
        /// <para><b>幂等三件套</b>（缺一不可）：</para>
        /// <list type="number">
        /// <item><b>显式标记</b> <see cref="SaveSchema.W1TreasuryMigrated"/>（与旧键同宿主）：== 1 直接返回，
        ///   旧键即便还有残留值也一律忽略（绝不再加一次钱）。</item>
        /// <item><b>写入后复核增量</b>：只观测 W2（<c>KingdomTreasury.Get</c>）的前后差。
        ///   总开关关闭时 <c>KingdomTreasury.Deposit</c> 按镜像承诺冻结为只读 ⇒ 增量为 0 ⇒
        ///   <b>不写标记、不清零</b>，旧键与旧钱包原封不动，下次读档再试（宁可晚迁，不可重复加钱）。</item>
        /// <item><b>清零与标记紧挨着</b>：复核通过后依次「旧键写 0 → 写标记 → 旧钱包清零」，
        ///   中间没有任何再入点；即使这里之后抛异常，最坏是"标记没写上、下次再迁一次"，
        ///   而那时旧键已是 0 ⇒ 再迁金额为 0，仍然安全。</item>
        /// </list>
        ///
        /// <para><b>口径</b>：并入走 <c>KingdomTreasury.Deposit(…, FlowKind.Tribute, …)</c> —— W2 的公开入口，
        /// 不绕过模块边界直写 <c>custom_data_long</c>。副作用：<c>MoneyFlow</c> 会记一条
        /// <c>FromId=0</c> 的流入（"外部注入"），这一次读档的"本年流入"因此包含迁移额
        /// （内帑 F6 基数会多看一笔）。这是**一次性**代价，换取"钱不丢 + 不重复"。</para>
        /// </summary>
        private static void MigrateLegacyTreasury(Kingdom nation, long legacy)
        {
            if (nation == null || nation.data == null) return;
            // 无认领国的档：键不存在（SavePrefix 只在认领时写）或为 0 ⇒ 直接跳过，不写标记
            if (legacy <= 0L) return;
            try
            {
                long migrated = 0L;
                try { nation.data.get(SaveSchema.W1TreasuryMigrated, out migrated); } catch (System.Exception) { }
                if (migrated == 1L) return;   // 已迁移：旧键残留值不再采信

                // 入账目标 = **当前认领国**（键所在的宿主可能与认领国不同：换国后旧宿主仍留着
                // rb_nat_kingdom/rb_nat_treasury 的残留键）。取不到认领国才退回宿主，保证钱不丢。
                Kingdom dest = nation;
                try
                {
                    var claimed = GameHelpers.FindKingdom(NationEngine._nationKingdomId);
                    if (claimed != null) dest = claimed;
                }
                catch (System.Exception) { }

                long before = KingdomTreasury.Get(dest);
                long after = before;
                try
                {
                    KingdomTreasury.Deposit(dest, legacy, FlowKind.Tribute, "旧档迁移:W1→W2");
                }
                catch (System.Exception) { }
                after = KingdomTreasury.Get(dest);

                if (after <= before)
                {
                    // 迁移被挡（总开关关闭 ⇒ W2 拒写；或写入被夹断）：不认账，保留旧键待下次读档重试
                    UnityEngine.Debug.LogWarning("[ClassicalEconomics] 旧档国库迁移未生效（W2 冻结或未增加）：W1="
                        + legacy + "，W2=" + before + "→" + after + "；保留旧键，下次读档重试");
                    return;
                }

                long credited = after - before;
                try { nation.data.set(SaveSchema.NationTreasury, 0L); } catch (System.Exception) { }
                try { nation.data.set(SaveSchema.W1TreasuryMigrated, 1L); } catch (System.Exception) { }
                // 旧钱包不再保留副本：钱只留在 W2 一处，避免"迁移后又关掉总开关"时出现两份
                try { NationEngine._treasury = 0L; } catch (System.Exception) { }
                UnityEngine.Debug.Log("[ClassicalEconomics] 旧档国库迁移完成：W1 " + legacy
                    + " → W2（实并入 " + credited + "，迁移后 W2 余额 " + after + "），旧键已清零并退役");
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 旧档国库迁移异常（下次读档重试）: " + e.Message);
            }
        }

        /// <summary>
        /// 【1-B】还原换国冷却基准年（0-B 的 `_lastSwitchYear`）。哨兵 <c>int.MinValue</c> = 从未认领：
        /// 键缺失时保持哨兵，与老档语义一致。坏档防御：超出 int 范围一律按哨兵处理。
        /// </summary>
        private static void RestoreSwitchYear(Kingdom nation)
        {
            if (nation == null || nation.data == null) return;
            try
            {
                long raw = long.MinValue;
                try { nation.data.get(SaveSchema.NationSwitchYear, out raw, long.MinValue); } catch (System.Exception) { }
                if (raw < int.MinValue || raw > int.MaxValue) raw = int.MinValue;
                NationEngine._lastSwitchYear = (int)raw;
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 换国冷却基准年恢复失败（按从未认领处理）: " + e.Message);
                try { NationEngine._lastSwitchYear = int.MinValue; } catch (System.Exception) { }
            }
        }

        /// <summary>退役键清扫的复用缓冲（每次存盘最多一批，不为此分配）。</summary>
        private static readonly List<string> _retiredKeyScratch = new List<string>(16);

        // ===== 【2-D】逐城 4 阶层税率的存/读时机 =====

        /// <summary>
        /// 存盘前把**所有城市**的 4 阶层税率落盘（只写非默认值，见 <see cref="CityTreasury.SaveCityTax"/>）。
        /// 遍历"全王国的城市"而不只是认领国：税率挂在城市上 —— 换国、丢城、或者这个王国
        /// 从来不是玩家的，设置都不该丢。复杂度 O(城市数 × 4) 次字典操作，无 I/O。
        /// </summary>
        private static void SaveAllCityTax()
        {
            try
            {
                var kingdoms = GameHelpers.KingdomSnapshot();
                if (kingdoms == null) return;
                for (int ki = 0; ki < kingdoms.Count; ki++)
                {
                    var k = kingdoms[ki];
                    if (k == null || k.cities == null) continue;
                    for (int ci = 0; ci < k.cities.Count; ci++)
                    {
                        var city = k.cities[ci];
                        if (city == null || city.data == null) continue;
                        try { CityTreasury.SaveCityTax(city); } catch (System.Exception) { }
                    }
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 逐城税率落盘异常（不影响存档本体）: " + e.Message);
            }
        }

        /// <summary>
        /// 世界就绪后把所有城市的税率从存档读回（缺键 ⇒ 内存 -1 ⇒ 回退全局默认）。
        /// 必须排在 freshWorld 分支的 <c>ResetAllEngines()</c>（内含 <c>CityEconomy.Clear()</c> 整表换新）**之后**。
        /// </summary>
        private static void LoadAllCityTax()
        {
            try
            {
                var kingdoms = GameHelpers.KingdomSnapshot();
                if (kingdoms == null) return;
                int cities = 0;
                for (int ki = 0; ki < kingdoms.Count; ki++)
                {
                    var k = kingdoms[ki];
                    if (k == null || k.cities == null) continue;
                    for (int ci = 0; ci < k.cities.Count; ci++)
                    {
                        var city = k.cities[ci];
                        if (city == null || city.data == null) continue;
                        try { CityTreasury.LoadCityTax(city); cities++; } catch (System.Exception) { }
                    }
                }
                if (cities > 0)
                {
                    try { UnityEngine.Debug.Log("[ClassicalEconomics] 逐城税率已读回：城市 " + cities + " 座（缺键即全局默认）"); }
                    catch (System.Exception) { }
                }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 逐城税率读回异常（按全局默认处理）: " + e.Message);
            }
        }

        /// <summary>
        /// 【1-B】删掉 1-D 下线的国债/皇店存档键（4 个固定键 + 1 个参数化前缀）。
        /// <list type="bullet">
        /// <item>只删**我们自己的**键，绝不碰原版数据；</item>
        /// <item>每一步各自 try/catch —— 存盘绝不能因为清理失败而中断（宁可留垃圾键，不可丢档）；</item>
        /// <item>参数化键 <c>rb_nat_debt_city_&lt;城市id&gt;</c> 会随"城市 id 单调递增"无限堆积
        ///   （还债只写 0 不删键），这里按前缀**整批**清掉：先收集再删，避免边遍历边改集合。</item>
        /// </list>
        /// </summary>
        private static void CleanupRetiredKeys(Kingdom nation)
        {
            if (nation == null || nation.data == null) return;

            try { nation.data.removeLong(SaveSchema.NationDebt); } catch (System.Exception) { }
            try { nation.data.removeLong(SaveSchema.NationDebtArrears); } catch (System.Exception) { }
            try { nation.data.removeLong(SaveSchema.NationRoyalStock); } catch (System.Exception) { }
            try { nation.data.removeLong(SaveSchema.NationRoyalGood); } catch (System.Exception) { }

            try
            {
                var container = nation.data.custom_data_long;
                if (container == null) return;
                _retiredKeyScratch.Clear();
                foreach (string key in container.Keys)
                {
                    if (string.IsNullOrEmpty(key)) continue;
                    if (key.StartsWith(SaveSchema.NationDebtCityPrefix, System.StringComparison.Ordinal))
                        _retiredKeyScratch.Add(key);
                }
                for (int i = 0; i < _retiredKeyScratch.Count; i++)
                {
                    try { nation.data.removeLong(_retiredKeyScratch[i]); } catch (System.Exception) { }
                }
                if (_retiredKeyScratch.Count > 0)
                {
                    try
                    {
                        UnityEngine.Debug.Log("[ClassicalEconomics] 退役键清扫：删除 " + _retiredKeyScratch.Count
                            + " 个单城持债键（" + SaveSchema.NationDebtCityPrefix + "*）");
                    }
                    catch (System.Exception) { }
                }
                _retiredKeyScratch.Clear();
            }
            catch (System.Exception) { }
        }

        /// <summary>遍历王国 data 读取某键（用于挂载王国不确定的全局键）。</summary>
        private static string ReadAnyKingdomKey(string key)
        {
            var snapshot = GameHelpers.KingdomSnapshot();
            if (snapshot == null) return null;
            for (int i = 0; i < snapshot.Count; i++)
            {
                var k = snapshot[i];
                if (k == null || k.data == null) continue;
                string v = null;
                try { k.data.get(key, out v); } catch (System.Exception) { }
                if (!string.IsNullOrEmpty(v)) return v;
            }
            return null;
        }
    }
}
