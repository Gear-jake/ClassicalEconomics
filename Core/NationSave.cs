using System.Collections.Generic;
using System.Globalization;
using System.Text;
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

                if (nation == null || nation.data == null || nationId == 0) return;

                try { nation.data.set(SaveSchema.NationKingdom, nationId.ToString(CultureInfo.InvariantCulture)); }
                catch (System.Exception) { }
                try { nation.data.set(SaveSchema.NationTreasury, NationEngine._treasury.ToString(CultureInfo.InvariantCulture)); }
                catch (System.Exception) { }
                // 【W3.2】存档结构版本：纯追加键，旧版本读到会忽略；读档侧缺键 = 0（legacy）
                try { nation.data.set(SaveSchema.SchemaVersion, SaveSchema.Version.ToString(CultureInfo.InvariantCulture)); }
                catch (System.Exception) { }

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
                try { UI.ControlMapOverlay.RestoreFromPrefs(); }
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
            }
            else
            {
                NationEngine._nationKingdomId = 0;
                NationEngine._nationName = null;
            }
            try { data.get(SaveSchema.NationTreasury, out v); } catch (System.Exception) { }
            long treasury = 0;
            if (v != null && long.TryParse(v, out treasury)) NationEngine._treasury = treasury;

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

            UnityEngine.Debug.Log($"[ClassicalEconomics] 中央银行家存档已恢复：schema=v{schemaVersion} 金库={NationEngine._treasury} 政策={NationEngine._slots.Count} 建筑={NationEngine._cityBuildings.Count} 政绩={NationEngine._recordCount} 协定={NationDiplomacy._pacts.Count}");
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
