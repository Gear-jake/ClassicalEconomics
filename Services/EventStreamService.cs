using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EconomyMod.Services
{
    /// <summary>
    /// 经济事件流（Phase 6.5）：各引擎（动荡/社会危机）记录饥荒、掠夺、革命、动荡等事件，
    /// 供 HUD「事件」标签页按类型统计（类似主页人口/死亡数据行）+ 时间线展示。
    /// v0.8.3 双环改造：低频重大事件（革命/起义/泡沫破裂/灾害/银行危机/时代/崩溃/改革失败/王位/掠夺）
    /// 走独立「史书级」环形缓冲（MajorCapacity=100，防覆盖）；高频消费类事件
    /// （建造投资/军械/批发/动荡/政策等）走普通环形缓冲（Capacity=60）。
    /// 解决 v0.8.2 问题：SpendingEngine 每年几十条高频事件把革命这类低频大事件挤出窗口。
    /// 内存环形数组缓冲（固定 ≤ 容量），随游戏进程存在，不落盘；新地图/新游戏时清空。
    /// 算法优化：用环形数组替代 List.RemoveAt(0)，追加 O(1)（原 O(N) 搬移）。
    /// </summary>
    public static class EventStreamService
    {
        /// <summary>普通事件容量（高频消费类）。v1.4.0：60→90，AI 抉择事件入史书级后仍扩大普通缓冲防冲刷。</summary>
        public const int Capacity = 90;

        /// <summary>重大事件容量（史书级，防覆盖）。</summary>
        public const int MajorCapacity = 100;

        // ===== 事件类型本地化键 =====
        public const string TypeUnrest     = "ev_unrest";      // 自动触发的社会动荡
        public const string TypeIncite     = "ev_incite";      // 手动煽动
        public const string TypeSuppress   = "ev_suppress";    // 手动镇压
        public const string TypePlunder    = "ev_plunder";     // 战争掠夺
        public const string TypeRevolution = "ev_revolution";  // 革命爆发
        public const string TypeUprising   = "ev_uprising";    // 街头起义（政权崩塌）
        public const string TypeBuildInv     = "ev_build_inv";      // 建造投资
        public const string TypeCraftArsenal = "ev_craft_arsenal";  // 打造军械
        public const string TypeWholesale    = "ev_wholesale";      // 武器批发
        public const string TypeEraGolden    = "ev_era_golden";     // 盛世
        public const string TypeEraRevival   = "ev_era_revival";    // 复兴
        public const string TypeEraFlourish  = "ev_era_flourish";   // 强盛期
        public const string TypeCollapse     = "ev_collapse";       // 经济崩溃
        public const string TypePolicy       = "ev_policy";         // 国家政策（降基尼）
        public const string TypeUnrestPeace  = "ev_unrest_peace";   // 暴动和谈
        public const string TypeUnrestResolved = "ev_unrest_resolved"; // 暴动平定（城市收回）
        public const string TypePolicyFail   = "ev_policy_fail";    // 改革失败（1=退位 2=驾崩）
        public const string TypeKingInherit  = "ev_king_inherit";   // 王位继承（新王即位）
        public const string TypeDisaster     = "ev_disaster";       // 灾害经济冲击（P2）
        public const string TypeBanking      = "ev_banking";        // 银行信贷违约/危机传染（P2）
        public const string TypeBubbleBurst  = "ev_bubble_burst";   // 经济泡沫破裂（P1）
        public const string TypeNationClaim    = "ev_nation_claim";    // 中央银行家：认领国家
        public const string TypeNationPolicy   = "ev_nation_policy";   // 中央银行家：持续政策启用/取消
        public const string TypeNationRelief   = "ev_nation_relief";   // 中央银行家：紧急救济
        public const string TypeNationFestival = "ev_nation_festival"; // 中央银行家：国庆庆典
        public const string TypeNationBuild    = "ev_nation_build";    // 中央银行家：兴建建筑
        public const string TypeNationDiplomacy = "ev_nation_diplomacy"; // 中央银行家：外交动作（1宣战2求和3结盟4赠礼5协定6解约）
        public const string TypeLawReform = "ev_law_reform"; // 法典：AI 国家变法（1一般 2重大互斥）
        public const string TypeDecision = "ev_decision";   // 抉择事件（玩家选择/AI 决策结果，值=选项序号+1）

        // 【2026-11-30 用户要求】世界大事也要进新闻，但**不产生玩家抉择**：
        // 灭国 / 城陷 / 国王去世，只记录（史书级）。
        public const string TypeKingdomFallen = "ev_kingdom_fallen"; // 国家灭亡（值=残余城数，恒 0）
        public const string TypeCityFallen    = "ev_city_fallen";    // 城市陷落/易主（值=1 攻陷 2 废弃）
        public const string TypeKingDeath     = "ev_king_death";     // 国王去世（值=在位年数）

        /// <summary>
        /// 是否为重大事件（史书级）：低频高价值，走独立环形缓冲防被高频事件覆盖。
        /// </summary>
        public static bool IsMajorType(string typeKey)
        {
            switch (typeKey)
            {
                case TypeRevolution:
                case TypeUprising:
                case TypeBubbleBurst:
                case TypeDisaster:
                case TypeBanking:
                case TypeEraGolden:
                case TypeEraRevival:
                case TypeEraFlourish:
                case TypeCollapse:
                case TypePolicyFail:
                case TypeKingInherit:
                case TypePlunder:
                case TypeDecision:
                case TypeKingdomFallen:
                case TypeCityFallen:
                case TypeKingDeath:
                    return true;
                default:
                    return false;
            }
        }

        public class EventEntry
        {
            public int GameYear;
            public string TypeKey;
            public string KingdomName; // 可为空（如全球性饥荒）
            public long Value;
            public string Detail;      // 可选：渲染用本地化键（抉择事件结果键）；空 = 走 TypeKey 常规描述
        }

        // 普通事件环形数组缓冲：_head 指向下一个写入位置，_count 为当前条数（≤Capacity）
        private static readonly EventEntry[] _events = new EventEntry[Capacity];
        private static int _head;
        private static int _count;

        // 重大事件环形数组缓冲（史书级，防覆盖）：_majorHead/_majorCount
        private static readonly EventEntry[] _majorEvents = new EventEntry[MajorCapacity];
        private static int _majorHead;
        private static int _majorCount;

        // 类型累计计数（历史总数，环形覆盖不减——保持原语义：UI 显示"累计发生 X 次"）
        private static readonly Dictionary<string, int> _typeCounts = new Dictionary<string, int>();

        // 复用的 GetMinorRecent / GetMajorRecent 输出缓冲（调用方立即消费，不跨周期持有）
        private static readonly List<EventEntry> _recentPool = new List<EventEntry>(Capacity);
        private static readonly List<EventEntry> _majorRecentPool = new List<EventEntry>(MajorCapacity);

        // 事件条目对象池：Clear() 后供下一世界复用；环满后直接原位改写槽位对象。
        private static readonly List<EventEntry> _entryPool = new List<EventEntry>(Capacity + MajorCapacity);

        /// <summary>事件流变更版本，供 UI 跳过无变化的重复重建。</summary>
        public static int Version { get; private set; }

        /// <summary>记录一条事件：按类型分流到重大/普通环形缓冲。</summary>
        public static void Record(string typeKey, string kingdomName, long value, string detail = null)
        {
            if (!IsKnownType(typeKey)) return;

            bool major = IsMajorType(typeKey);
            int slot = major ? _majorHead : _head;
            var entry = major ? _majorEvents[slot] : _events[slot];
            if (entry == null) entry = RentEntry();
            entry.GameYear = EconomyModMain.GetCurrentGameYear();
            entry.TypeKey = typeKey;
            entry.KingdomName = string.IsNullOrEmpty(kingdomName) ? "" : kingdomName;
            entry.Value = value;
            entry.Detail = detail;
            // 环形写入：满环直接复用被覆盖槽位的对象，稳定期零 EventEntry 分配。
            if (major)
            {
                _majorEvents[slot] = entry;
                _majorHead = (_majorHead + 1) % MajorCapacity;
                if (_majorCount < MajorCapacity) _majorCount++;
            }
            else
            {
                _events[slot] = entry;
                _head = (_head + 1) % Capacity;
                if (_count < Capacity) _count++;
            }

            _typeCounts.TryGetValue(typeKey, out int c);
            _typeCounts[typeKey] = c < int.MaxValue ? c + 1 : int.MaxValue;
            unchecked { Version++; }
        }

        private static bool IsKnownType(string typeKey)
        {
            switch (typeKey)
            {
                case TypeUnrest: case TypeIncite: case TypeSuppress: case TypePlunder:
                case TypeRevolution: case TypeUprising: case TypeBuildInv: case TypeCraftArsenal:
                case TypeWholesale: case TypeEraGolden: case TypeEraRevival: case TypeEraFlourish:
                case TypeCollapse: case TypePolicy: case TypeUnrestPeace: case TypeUnrestResolved:
                case TypePolicyFail: case TypeKingInherit: case TypeDisaster: case TypeBanking:
                case TypeBubbleBurst:
                case TypeNationClaim: case TypeNationPolicy: case TypeNationRelief:
                case TypeNationFestival: case TypeNationBuild: case TypeNationDiplomacy:
                case TypeLawReform: case TypeDecision:
                    return true;
                default:
                    return false;
            }
        }

        private static EventEntry RentEntry()
        {
            if (_entryPool.Count > 0)
            {
                var e = _entryPool[_entryPool.Count - 1];
                _entryPool.RemoveAt(_entryPool.Count - 1);
                return e;
            }
            return new EventEntry();
        }

        /// <summary>取最近 count 条普通事件（时间正序）。返回复用缓冲，调用方不可跨周期持有引用。</summary>
        public static List<EventEntry> GetMinorRecent(int count)
        {
            var result = _recentPool;
            result.Clear();
            int take = count > _count ? _count : count;
            if (take <= 0) return result;

            int start = (_head - take + Capacity) % Capacity;
            for (int i = 0; i < take; i++)
            {
                int idx = (start + i) % Capacity;
                result.Add(_events[idx]);
            }
            return result;
        }

        /// <summary>取最近 count 条重大事件（时间正序）。返回复用缓冲，调用方不可跨周期持有引用。</summary>
        public static List<EventEntry> GetMajorRecent(int count)
        {
            var result = _majorRecentPool;
            result.Clear();
            int take = count > _majorCount ? _majorCount : count;
            if (take <= 0) return result;

            int start = (_majorHead - take + MajorCapacity) % MajorCapacity;
            for (int i = 0; i < take; i++)
            {
                int idx = (start + i) % MajorCapacity;
                result.Add(_majorEvents[idx]);
            }
            return result;
        }

        /// <summary>
        /// 序列化事件流（普通+重大环形 + 类型计数）为字符串，随存档 rb_ev_stream 落盘；
        /// 格式：头=类型计数（type:count;...），主体=major:year|type|kingdom|value|detail;...
        /// （major=1/0；kingdom/detail 用 '~' 转义与分隔符冲突字符，'~'本身转义为 '~~'）。
        /// 空流返回空串（读档时 Restore 空串=清空）。
        /// </summary>
        public static string Serialize()
        {
            var sb = new StringBuilder(2048);
            var inv = CultureInfo.InvariantCulture;
            foreach (var kv in _typeCounts)
                sb.Append(kv.Key).Append(':').Append(kv.Value).Append(';');
            sb.Append('|');
            int minorStart = (_head - _count + Capacity) % Capacity;
            for (int i = 0; i < _count; i++)
            {
                var e = _events[(minorStart + i) % Capacity];
                if (e == null) continue;
                AppendEntry(sb, e, 0, inv);
            }
            int majorStart = (_majorHead - _majorCount + MajorCapacity) % MajorCapacity;
            for (int i = 0; i < _majorCount; i++)
            {
                var e = _majorEvents[(majorStart + i) % MajorCapacity];
                if (e == null) continue;
                AppendEntry(sb, e, 1, inv);
            }
            return sb.ToString();
        }

        private static void AppendEntry(StringBuilder sb, EventEntry e, int major, CultureInfo inv)
        {
            sb.Append(major).Append(':')
              .Append(e.GameYear).Append('|')
              .Append(e.TypeKey ?? "").Append('|')
              .Append(Escape(e.KingdomName)).Append('|')
              .Append(e.Value.ToString(inv)).Append('|')
              .Append(Escape(e.Detail)).Append(';');
        }

        /// <summary>字段转义：'~' → '~~'、';' → '~s'、'|' → '~p'（防破坏分隔符）。</summary>
        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("~", "~~").Replace(";", "~s").Replace("|", "~p");
        }

        /// <summary>与 Escape 互逆。</summary>
        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("~p", "|").Replace("~s", ";").Replace("~~", "~");
        }

        /// <summary>从 Serialize 字符串恢复事件流（非法条目跳过；空串=清空）。</summary>
        public static void Restore(string data)
        {
            Clear();
            if (string.IsNullOrEmpty(data)) return;
            var inv = CultureInfo.InvariantCulture;
            try
            {
                int sep = data.IndexOf('|');
                if (sep < 0) return;
                if (sep > 0)
                {
                    foreach (var pair in data.Substring(0, sep).Split(';'))
                    {
                        if (string.IsNullOrEmpty(pair)) continue;
                        string[] f = pair.Split(':');
                        if (f.Length < 2) continue;
                        if (!int.TryParse(f[1], out int c)) continue;
                        _typeCounts[f[0]] = c;
                    }
                }
                string[] entries = data.Substring(sep + 1).Split(';');
                for (int i = 0; i < entries.Length; i++)
                {
                    if (string.IsNullOrEmpty(entries[i])) continue;
                    string[] f = entries[i].Split('|');
                    // 5 字段：major:year | type | kingdom | value | detail（major 与 year 用 ':' 连接）
                    if (f.Length < 5) continue;
                    string[] head = f[0].Split(':');
                    if (head.Length < 2) continue;
                    if (!int.TryParse(head[0], out int major)) continue;
                    if (!int.TryParse(head[1], out int year)) continue;
                    if (!IsKnownType(f[1])) continue; // f[1]=type（v2.1.1 修复：此前误校验 f[2]=王国名，全部条目被跳过）
                    if (!long.TryParse(f[3], NumberStyles.Integer, inv, out long val)) continue;
                    var e = RentEntry();
                    e.GameYear = year;
                    e.TypeKey = f[1];
                    e.KingdomName = Unescape(f[2]);
                    e.Value = val;
                    e.Detail = Unescape(f[4]);
                    if (major == 1)
                    {
                        _majorEvents[_majorHead] = e;
                        _majorHead = (_majorHead + 1) % MajorCapacity;
                        if (_majorCount < MajorCapacity) _majorCount++;
                    }
                    else
                    {
                        _events[_head] = e;
                        _head = (_head + 1) % Capacity;
                        if (_count < Capacity) _count++;
                    }
                }
                unchecked { Version++; }
            }
            catch (System.Exception e)
            {
                // 恢复解析失败不能静默：数据存在但恢复为空是"历史不显示"的常见原因
                UnityEngine.Debug.LogWarning("[ClassicalEconomics] 旁挂事件流恢复解析失败: " + e.Message
                    + " (bytes=" + (data != null ? data.Length : 0) + ")");
            }
        }

        /// <summary>某类型累计发生次数（历史总数，环形覆盖不减）。</summary>
        public static int GetTypeCount(string typeKey)
        {
            return _typeCounts.TryGetValue(typeKey, out int c) ? c : 0;
        }

        /// <summary>事件总次数（重大 + 普通）。</summary>
        public static int TotalCount
        {
            get
            {
                int t = 0;
                foreach (var v in _typeCounts.Values) t += v;
                return t;
            }
        }

        /// <summary>普通事件当前条数。</summary>
        public static int Count => _count;

        /// <summary>重大事件当前条数。</summary>
        public static int MajorCount => _majorCount;

        /// <summary>清空事件流（新地图/新游戏时调用）。</summary>
        public static void Clear()
        {
            // 回收普通缓冲条目
            int start = (_head - _count + Capacity) % Capacity;
            for (int i = 0; i < _count; i++)
            {
                int idx = (start + i) % Capacity;
                var e = _events[idx];
                _events[idx] = null;
                ReturnEntry(e);
            }
            _head = 0;
            _count = 0;

            // 回收重大缓冲条目
            int mstart = (_majorHead - _majorCount + MajorCapacity) % MajorCapacity;
            for (int i = 0; i < _majorCount; i++)
            {
                int idx = (mstart + i) % MajorCapacity;
                var e = _majorEvents[idx];
                _majorEvents[idx] = null;
                ReturnEntry(e);
            }
            _majorHead = 0;
            _majorCount = 0;

            _typeCounts.Clear();
            _recentPool.Clear();
            _majorRecentPool.Clear();
            unchecked { Version++; }
        }

        private static void ReturnEntry(EventEntry entry)
        {
            if (entry == null) return;
            entry.GameYear = 0;
            entry.TypeKey = null;
            entry.KingdomName = null;
            entry.Value = 0L;
            entry.Detail = null;
            if (_entryPool.Count < Capacity + MajorCapacity) _entryPool.Add(entry);
        }

        // ===== v2.1.13 世界 ID 历史库（键=存档持久 ID，见 WorldIdentity / custom_data）=====
        //   <persistentDataPath>\ClassicalEconomicsWorlds\events_<worldId>.txt
        // 读档先清面板→按当前世界 ID 打开文件→有载入/无从零；保存→按 ID 覆写。
        // ID 随存档持久（同局读档恒同、新世界必新），不依赖目录、不撞增计数器。

        /// <summary>历史库目录名（与 saves/autosaves 平级的独立资源目录）。</summary>
        public const string WorldStoreDirName = "ClassicalEconomicsWorlds";

        /// <summary>事件文件前缀（实际文件 events_&lt;worldId&gt;.txt）。</summary>
        public const string WorldStoreFilePrefix = "events_";

        /// <summary>事件文件后缀。</summary>
        public const string WorldStoreFileSuffix = ".txt";

        private static string WorldStoreDir()
        {
            return System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, WorldStoreDirName);
        }

        /// <summary>按世界 ID 写事件库（IO 失败静默）。</summary>
        public static void SaveToWorldStore(string worldId)
        {
            try
            {
                if (string.IsNullOrEmpty(worldId)) return;
                string dir = WorldStoreDir();
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(dir, WorldStoreFilePrefix + worldId + WorldStoreFileSuffix),
                    Serialize());
            }
            catch (System.Exception) { }
        }

        /// <summary>按世界 ID 读事件库；文件缺失返回 false（调用方按新世界从零处理）。</summary>
        public static bool LoadFromWorldStore(string worldId)
        {
            try
            {
                if (string.IsNullOrEmpty(worldId)) return false;
                string path = System.IO.Path.Combine(
                    WorldStoreDir(), WorldStoreFilePrefix + worldId + WorldStoreFileSuffix);
                if (!System.IO.File.Exists(path)) return false;
                Restore(System.IO.File.ReadAllText(path));
                return true;
            }
            catch (System.Exception) { return false; }
        }

        // ===== 旧旁挂（保留：v2.1.12 前存档目录内 txt 仍可读，新逻辑不再写）=====

        /// <summary>旁挂文件名（存档目录下，旧方案）。</summary>
        public const string SidecarFileName = "ClassicalEconomics_events.txt";

        /// <summary>旁挂世界身份头（首行）：`#CE_SEED <seed>`——恢复时校验世界种子，防跨档串数据。</summary>
        private const string SidecarSeedPrefix = "#CE_SEED ";

        /// <summary>把当前事件流写进存档目录（IO 失败静默）。</summary>
        public static void SaveToFile(string saveDir)
        {
            try
            {
                if (string.IsNullOrEmpty(saveDir)) return;
                System.IO.Directory.CreateDirectory(saveDir);
                string data = Serialize();
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(saveDir, SidecarFileName),
                    SidecarSeedPrefix + EconomyMod.Core.GameHelpers.ReadWorldSeed() + "\n" + data);
                UnityEngine.Debug.Log("[ClassicalEconomics] 旁挂写入 dir=" + saveDir
                    + " bytes=" + data.Length
                    + " count=" + _count + " major=" + _majorCount);
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 从存档目录读旁挂事件流：校验世界种子（`#CE_SEED <n>` 首行）与当前世界一致才恢复；
        /// 文件缺失/种子不符/旧格式（无头）静默跳过，保留内存现状——防跨档串数据（v2.1.3）。
        /// </summary>
        public static void LoadFromFile(string saveDir)
        {
            try
            {
                if (string.IsNullOrEmpty(saveDir)) return;
                string path = System.IO.Path.Combine(saveDir, SidecarFileName);
                if (!System.IO.File.Exists(path)) return;
                string content = System.IO.File.ReadAllText(path);
                int nl = content.IndexOf('\n');
                string head = nl >= 0 ? content.Substring(0, nl) : content;
                if (!head.StartsWith(SidecarSeedPrefix, System.StringComparison.Ordinal)) return; // 旧格式无头
                int seed;
                if (!int.TryParse(head.Substring(SidecarSeedPrefix.Length), out seed)) return;
                if (seed != EconomyMod.Core.GameHelpers.ReadWorldSeed()) return; // 世界不符：拒绝恢复
                string body = nl >= 0 ? content.Substring(nl + 1) : "";
                Restore(body);
                UnityEngine.Debug.Log("[ClassicalEconomics] 旁挂恢复 dir=" + saveDir
                    + " bytes=" + body.Length
                    + " count=" + _count + " major=" + _majorCount);
            }
            catch (System.Exception) { }
        }
    }
}
