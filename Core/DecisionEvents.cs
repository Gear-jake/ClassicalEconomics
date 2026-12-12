using System.Collections.Generic;
using EconomyMod.Models;
using EconomyMod.Services;
using Newtonsoft.Json;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>
    /// 王国抉择事件系统（v1.4.0）：带选项与后果的王国事件，填补中央银行家的互动性空洞。
    /// - 数据：模组根 events.json（结构），文本在 Locales/*.json 四语键（ev_&lt;id&gt;_*），JsonConvert 类型化反序列化；
    ///   加载失败 fail-open（空池 + 警告一次），绝不拖垮经济模拟。
    /// - 触发：AnnualPipeline 的 Events 阶段每年调用 EvaluateYear——条件过滤 + 概率抽签；
    ///   每国每年最多 1 个；同事件按 cooldownYears 冷却；全局冷却 event_cooldown_years。
    /// - 呈现：玩家国事件进挂起池 → 弹非模态抉择小窗（EventChoiceWindow）+ 内阁待办区，
    ///   超时（timeoutYears）自动执行 fallback 选项；AI 国按国性权重（styleWeights）立即决策，结果只进事件流。
    /// - 后果（Q4-A 零新引擎字段，全部组合现有通道）：金库收支（GDP 比例）、居民征税、济贫分发、
    ///   全局外交好感、动荡（UnrestEngine.Incite）。金币全程守恒。
    /// - 存档：rb_ev_pending / rb_ev_cooldown / rb_ev_lastGlobal（由 NationSave 统一读写）。
    /// </summary>
    public static partial class DecisionEvents
    {
        public const string TypeDecision = "ev_decision"; // 抉择事件（AI 决策结果/玩家选择结果进事件流，史书级）

        // ===== 数据模型（events.json 直接反序列化目标）=====

        private class EventsFile
        {
            public List<EventDef> events = null;   // 【2026-10-18】JSON 反序列化目标：显式初始化消除 CS0649（语义不变）
        }

        public class EventDef
        {
            public string id;
            public string family;        // finance|disaster|court|military|civil|diplomacy
            public int minYear;          // 最早可触发年（0 = 无限制）
            public int timeoutYears;     // 挂起超时（年，1~3）
            public int fallback;         // 超时执行的选项序号
            public int cooldownYears;    // 同事件再触发冷却
            public float treasuryRatioMax = -1f; // 条件：金库/GDP ≤ 该值（-1 = 不检查；仅玩家国可判）
            public float giniMin = -1f;          // 条件：基尼 ≥
            public float giniMax = -1f;          // 条件：基尼 ≤
            public int atWar = -1;               // 条件：1=仅交战国 0=仅和平国 -1=不限
            public bool onlyPlayer;              // 条件：仅玩家认领国可触发（宫廷/权谋类）
            public int bankRiskMin = -1;         // 条件：挤兑风险档 ≥（0安全/1警戒/2危险；仅玩家国有意义）
            public int minPop = -1;              // 条件：人口 ≥
            public int maxPop = -1;              // 条件：人口 ≤
            public int phase = -1;               // 条件：经济阶段 0繁荣 1衰退 2萧条 3复苏（-1 不限）
            public float treasuryRatioMin = -1f; // 条件：金库/GDP ≥（仅玩家国可判）
            // 【人物条件 v2.4】把事件从"哪个国"推进到"哪个人"：下面六项全部缺省 = 不检查，
            // 老 events.json（不带这些键）保持缺省值 ⇒ 行为与改动前一致。
            public int kingAgeMin = -1;          // 条件：国王年龄 ≥（-1 不检查）
            public int kingAgeMax = -1;          // 条件：国王年龄 ≤（-1 不检查）
            public string kingTrait = null;      // 条件：国王拥有该特性 id 才触发（如 "ambitious"）；null 不检查
            public int captainLoyaltyMax = -1;   // 条件：首都城主忠诚 ≤（-1 不检查）
            public int nobleCountMin = -1;       // 条件：国内贵族数 ≥（-1 不检查）
            public int hasHeir = -1;             // 条件：1=有继承人 0=无继承人 -1=不检查
            public string variantGroup;           // 变体互斥组：同组事件每局仅部分启用（种子决定，同局稳定）
            public float rarityWeight = 1f;       // 稀有度权重（概率极小事件设 <1；抽样时乘入，下限 0.05，门禁约束）
            public string chainNext;             // 连锁：结算后触发的后续事件 id（null=无）
            public int chainDelay = 1;           // 连锁：后续事件延迟年数
            public int chainAfterOption = -1;    // 连锁：仅该选项序号触发（-1=任意选项）
            public List<EventOption> options;
        }

        public class EventOption
        {
            public string key;                   // 本地化键后缀（ev_<id>_<key>）
            public float treasuryGdpRatio;       // 金库变动（GDP 比例，负=支出）
            public float residentsTaxRatio;      // 向居民征税（财富比例 → 金库）
            public float poorReliefRatio;        // 金库 → 贫民分发（占金库比例）
            public int goodwillAll;              // 对所有其他王国外交好感增量
            public bool unrest;                  // 触发动荡（UnrestEngine.Incite）
            public int commercePenaltyYears;     // 商路断绝：商业税减半持续年数（0=无）
            public int declareWarTarget;         // 外交：对某王国宣战（-1=最强邻国 0=随机 1=最弱邻国 2=当前交战国；>=0 代表意图）
            public int formAllianceTarget;       // 外交：与某国结盟（-1=关系最好 0=随机 1=国力最强；>=0 代表意图）
            public bool moveCapital;             // 迁都（到第二大城市；无第二城不动）
            public int upgradeBuildings;         // 升级城市可升级建筑 N 座（逐城遍历 cap）
            public float citizenWealthRatio;     // 个体收益/损失（占人均财富比例：>0 发财 <0 破产扣钱）
            public bool worldWar;                // 世界大战（eventSpite：全世界攻事件国）
            public Dictionary<string, float> styleWeights; // AI 国性 → 权重（缺省 1）
        }

        /// <summary>挂起中的玩家国抉择（跨年等待玩家选择）。</summary>
        public class PendingEvent
        {
            public EventDef Def;
            public long KingdomId;
            public string KingdomName;
            public int ElapsedYears;
        }

        // ===== 运行时状态 =====

        private static List<EventDef> _defs = new List<EventDef>(16);
        // id 索引：与 _defs 同生同清（仅 Load() 填充/清异常；Reset 保留），FindDef O(1)。
        private static readonly Dictionary<string, EventDef> _defsById = new Dictionary<string, EventDef>(64);
        private static bool _loadWarned;
        private static readonly List<PendingEvent> _pending = new List<PendingEvent>(8);
        private const int MaxPending = 8;
        private static readonly Dictionary<string, int> _readyYear = new Dictionary<string, int>(16);
        private static int _lastGlobalYear = int.MinValue;
        private static bool _popupQueued;

        // ===== 季度抽签（v2.0.8）：一年 3/6/9/12 月四个触发点 =====
        // 每年最多额外 3 次（年度 EvaluateYear 已含一次；3 月边界跳过当年首次）
        private static int _lastQuarter = -1;      // 上次抽签的季度（1~4；0/未抽=待初始化）

        // ===== 每局事件池（v1.7.0 种子化）=====
        // 每局按世界种子（MapBox.current_world_seed_id）确定性筛池，同 seed 同池：
        // 链/变体组为整体启用，单事件保留率 68%，每族保底，onlyPlayer 保底。
        // 读档后世界种子不变 → 池不变，存档兼容零改动。
        private static readonly HashSet<string> _activeIds = new HashSet<string>(64);
        private static bool _poolBuilt;
        private static int _worldSeed = 1;                          // 失败降级 1（确定性优先）
        private static readonly Dictionary<string, float> _familyBias = new Dictionary<string, float>(8);
        private static readonly Dictionary<long, bool> _warCache = new Dictionary<long, bool>(32);
        private const float PoolRetainRatio = 0.68f;                // 单事件保留率
        private const float FamilyBiasMin = 0.65f, FamilyBiasMax = 1.4f;

        /// <summary>事件是否在本局事件池中（EvaluateYear 候选过滤用）。</summary>
        private static bool PoolActive(EventDef d)
        {
            return _activeIds.Contains(d.id);
        }

        /// <summary>族倾向权重（每局固定；池未建时回退 1）。</summary>
        private static float FamilyWeight(string family)
        {
            if (!_poolBuilt) return 1f;
            string fam = string.IsNullOrEmpty(family) ? "civil" : family;
            return _familyBias.TryGetValue(fam, out float w) ? w : 1f;
        }

        /// <summary>事件抽样权重 = 族倾向 × 稀有度（下限 0.05，门禁约束 rarityWeight ∈ [0.05,1]）。</summary>
        private static float OptionWeight(EventDef d)
        {
            float r = d.rarityWeight;
            if (r < 0.05f) r = 0.05f;
            else if (r > 1f) r = 1f;
            return FamilyWeight(d.family) * r;
        }

        // 加权抽样候选复用缓冲（EvaluateYear 主线程年度路径，不跨周期持有）
        private static readonly List<EventDef> _candidatePool = new List<EventDef>(32);

        /// <summary>连锁队列：到年限期直接生成（绕过概率/冷却），跨存档持久化。</summary>
        private class ChainSpawn
        {
            public string DefId;
            public long KingdomId;
            public int DueYear;
        }
        private static readonly List<ChainSpawn> _chains = new List<ChainSpawn>(8);

        /// <summary>挂起事件数（内阁待办区显示）。</summary>
        public static int PendingCount => _pending.Count;

        /// <summary>最早的挂起事件（抉择小窗/待办区消费；无则 null）。</summary>
        public static PendingEvent FirstPending => _pending.Count > 0 ? _pending[0] : null;

        /// <summary>挂起事件只读遍历（UI 待办列表；调用方不可修改）。</summary>
        public static IReadOnlyList<PendingEvent> Pending => _pending;

        /// <summary>弹窗排队标记（Events 阶段置位，快照尾消费——不在管线中途造 UI）。</summary>
        public static bool PopupQueued => _popupQueued;
        public static void ClearPopupQueued() { _popupQueued = false; }

        /// <summary>解析 events.json 候选路径：模组根（FolderPath）优先，其次 Locales 目录本身与其上级。</summary>
        private static string ResolveEventsPath()
        {
            var candidates = new List<string>(3);
            try
            {
                var main = EconomyModMain.Instance;
                var decl = main?.GetDeclaration();
                string folder = decl != null ? decl.FolderPath : null;
                if (!string.IsNullOrEmpty(folder))
                    candidates.Add(System.IO.Path.Combine(folder, "events.json"));
                string locDir = main != null && decl != null ? main.GetLocaleFilesDirectory(decl) : null;
                if (!string.IsNullOrEmpty(locDir))
                {
                    candidates.Add(System.IO.Path.Combine(locDir, "events.json"));
                    candidates.Add(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(locDir), "events.json"));
                }
            }
            catch (System.Exception) { }
            for (int i = 0; i < candidates.Count; i++)
                if (System.IO.File.Exists(candidates[i])) return candidates[i];
            return null;
        }

        /// <summary>模组加载时解析 events.json（一次）；失败 fail-open。</summary>
        public static void Load()
        {
            if (_defs.Count > 0 || _loadWarned) return;
            try
            {
                string path = ResolveEventsPath();
                if (path == null)
                {
                    WarnOnce("events.json 未找到（已尝试 模组根/Locales/上级），抉择事件系统以空池运行");
                    return;
                }
                Debug.Log("[ClassicalEconomics] 抉择事件：events.json 路径=" + path);
                var file = JsonConvert.DeserializeObject<EventsFile>(System.IO.File.ReadAllText(path));
                if (file == null || file.events == null)
                {
                    WarnOnce("events.json 解析结果为空，抉择事件系统以空池运行");
                    return;
                }
                foreach (var d in file.events)
                {
                    if (d == null || string.IsNullOrEmpty(d.id) || d.options == null || d.options.Count < 2) continue;
                    if (string.IsNullOrEmpty(d.family)) d.family = "civil";
                    if (d.timeoutYears < 1) d.timeoutYears = 1;
                    if (d.timeoutYears > 3) d.timeoutYears = 3;
                    if (d.fallback < 0 || d.fallback >= d.options.Count) d.fallback = 0;
                    if (d.cooldownYears < 0) d.cooldownYears = 0;
                    _defs.Add(d);
                    if (!_defsById.ContainsKey(d.id)) _defsById.Add(d.id, d); // 重复 id 取首个，与原线性扫描一致
                }
                Debug.Log($"[ClassicalEconomics] 抉择事件系统已加载 {_defs.Count} 个事件");
            }
            catch (System.Exception e)
            {
                _defs.Clear();
                _defsById.Clear();
                WarnOnce("events.json 加载失败（" + e.Message + "），抉择事件系统以空池运行");
            }
        }

        private static void WarnOnce(string msg)
        {
            if (_loadWarned) return;
            _loadWarned = true;
            Debug.LogWarning("[ClassicalEconomics] " + msg);
        }

        /// <summary>新地图/新游戏：清空运行时状态（事件定义保留，事件池待下届世界重建）。</summary>
        public static void Reset()
        {
            _pending.Clear();
            _readyYear.Clear();
            _chains.Clear();
            _lastGlobalYear = int.MinValue;
            _popupQueued = false;
            _lastQuarter = -1;
            _activeIds.Clear();
            _familyBias.Clear();
            _poolBuilt = false;
            _figureCache.Clear();
            _figureBlockLogged.Clear();
        }

        // ===== 每局事件池构建（种子确定性；首次 EvaluateYear 惰性执行）=====

        /// <summary>读世界种子：MapBox.current_world_seed_id（静态 int，新地图递增，读档同局不变）。</summary>
        private static int ReadWorldSeed()
        {
            try
            {
                var t = typeof(MapBox);
                var f = t.GetField("current_world_seed_id",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static
                    | System.Reflection.BindingFlags.NonPublic);
                if (f != null)
                {
                    int s = System.Convert.ToInt32(f.GetValue(null));
                    if (s != 0) return s; // 0=世界未就绪，保持降级
                }
            }
            catch (System.Exception) { }
            return 1;
        }

        /// <summary>FNV-1a 64→32 位字符串哈希（与种子混合，确定性，仅主线程构建时用）。</summary>
        private static uint HashMix(string s, int seed)
        {
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)seed) * 16777619u;
                for (int i = 0; i < s.Length; i++)
                {
                    h = (h ^ (uint)s[i]) * 16777619u;
                }
                return h;
            }
        }

        /// <summary>
        /// 惰性构建：首次 EvaluateYear 时执行一次（此时 World 已就绪、种子可读）。
        /// 规则：链整链启用/禁用；变体组整组启用、组内种子序取 ceil(n×0.6) 个；
        /// 单事件按保留率；每族保底 max(5, 族数×0.45)；onlyPlayer 保底 6。
        /// </summary>
        private static void BuildWorldPool()
        {
            if (_poolBuilt || _defs.Count == 0) return;
            _poolBuilt = true;
            _worldSeed = ReadWorldSeed();
            _activeIds.Clear();
            _familyBias.Clear();

            for (int i = 0; i < _defs.Count; i++)
            {
                var d = _defs[i];
                if (!string.IsNullOrEmpty(d.family) && !_familyBias.ContainsKey(d.family))
                {
                    // 族倾向：0.65~1.4 均匀映射，营造"此局天灾频仍、彼局宫廷喧哗"的氛围差
                    float t = HashMix("bias:" + d.family, _worldSeed) / 4294967295f;
                    _familyBias[d.family] = FamilyBiasMin + t * (FamilyBiasMax - FamilyBiasMin);
                }
            }

            // 单元化：链以"链尾"为单元 key（沿 chainNext 走到尽头），整链同生共死，
            // 防止链头启用而链尾被单抽漏掉（断链）；变体组以组为单元；其余单事件各自抽签。
            var chainIds = new HashSet<string>(32);          // 所有链上成员 id（含头/中/尾）
            foreach (var d in _defs)
            {
                if (string.IsNullOrEmpty(d.chainNext)) continue;
                chainIds.Add(d.id);
                chainIds.Add(d.chainNext);
            }

            var groups = new Dictionary<string, List<EventDef>>(8);
            var singles = new List<EventDef>(_defs.Count);
            foreach (var d in _defs)
            {
                if (string.IsNullOrEmpty(d.id)) continue;
                if (chainIds.Contains(d.id)) continue; // 链成员归链单元
                if (!string.IsNullOrEmpty(d.variantGroup))
                {
                    if (!groups.TryGetValue(d.variantGroup, out var g))
                    {
                        g = new List<EventDef>(4);
                        groups[d.variantGroup] = g;
                    }
                    g.Add(d);
                }
                else singles.Add(d);
            }

            // 1) 变体组：整组启用，组内按种子序取 ceil(n×0.6) 个（互斥：同组只出部分版本）
            foreach (var g in groups.Values)
            {
                g.Sort((a, b) => HashMix(a.id, _worldSeed + 7).CompareTo(HashMix(b.id, _worldSeed + 7)));
                int keep = System.Math.Max(1, (g.Count * 3 + 4) / 5);
                for (int i = 0; i < keep && i < g.Count; i++)
                    _activeIds.Add(g[i].id);
            }

            // 2) 链单元：以链尾为 key 归一化成员，链尾哈希抽签决定整链启用
            var chainTailOf = new Dictionary<string, string>(16); // 成员 id → 链尾 id
            foreach (var id in chainIds)
            {
                string cur = id;
                int guard = 0;
                while (guard++ < 16)
                {
                    var curDef = FindDef(cur);
                    if (curDef == null || string.IsNullOrEmpty(curDef.chainNext)) break;
                    cur = curDef.chainNext;
                }
                chainTailOf[id] = cur;
            }
            var tailActive = new HashSet<string>(8);
            foreach (var kv in chainTailOf)
            {
                if (tailActive.Contains(kv.Value)) continue;
                uint h = HashMix("chain:" + kv.Value, _worldSeed + 13);
                bool on = h / 4294967295f < PoolRetainRatio;
                if (on) tailActive.Add(kv.Value);
            }
            foreach (var kv in chainTailOf)
                if (tailActive.Contains(kv.Value)) _activeIds.Add(kv.Key);

            // 3) 单事件（不在链、不在组）：保留率
            for (int i = 0; i < singles.Count; i++)
            {
                var d = singles[i];
                uint h = HashMix(d.id, _worldSeed + 29);
                bool on = h / 4294967295f < PoolRetainRatio;
                if (on) _activeIds.Add(d.id);
            }

            // 5) 保底：每族至少 max(5, 族数×0.45)，onlyPlayer 至少 6（种子序补首）
            var familyCount = new Dictionary<string, int>(8);
            var familyActiveCount = new Dictionary<string, int>(8);
            int onlyPlayerTotal = 0, onlyPlayerActive = 0;
            for (int i = 0; i < _defs.Count; i++)
            {
                var d = _defs[i];
                if (string.IsNullOrEmpty(d.id)) continue;
                string fam = string.IsNullOrEmpty(d.family) ? "civil" : d.family;
                familyCount.TryGetValue(fam, out int c); familyCount[fam] = c + 1;
                if (_activeIds.Contains(d.id)) { familyActiveCount.TryGetValue(fam, out int a); familyActiveCount[fam] = a + 1; }
                if (d.onlyPlayer) { onlyPlayerTotal++; if (_activeIds.Contains(d.id)) onlyPlayerActive++; }
            }
            foreach (var kv in familyCount)
            {
                int min = System.Math.Max(5, (int)(kv.Value * 0.45f));
                familyActiveCount.TryGetValue(kv.Key, out int act);
                if (act >= min) continue;
                // 按种子序补足
                var candidates = new List<EventDef>(8);
                for (int i = 0; i < _defs.Count; i++)
                {
                    var d = _defs[i];
                    string fam = string.IsNullOrEmpty(d.family) ? "civil" : d.family;
                    if (fam != kv.Key || _activeIds.Contains(d.id)) continue;
                    candidates.Add(d);
                }
                candidates.Sort((a, b) => HashMix(a.id, _worldSeed + 41).CompareTo(HashMix(b.id, _worldSeed + 41)));
                for (int i = 0; i < candidates.Count && act < min; i++)
                {
                    _activeIds.Add(candidates[i].id);
                    act++;
                }
            }
            if (onlyPlayerTotal > 0 && onlyPlayerActive < 6)
            {
                var candidates = new List<EventDef>(8);
                for (int i = 0; i < _defs.Count; i++)
                {
                    var d = _defs[i];
                    if (!d.onlyPlayer || _activeIds.Contains(d.id)) continue;
                    candidates.Add(d);
                }
                candidates.Sort((a, b) => HashMix(a.id, _worldSeed + 53).CompareTo(HashMix(b.id, _worldSeed + 53)));
                for (int i = 0; i < candidates.Count && onlyPlayerActive < 6; i++)
                {
                    _activeIds.Add(candidates[i].id);
                    onlyPlayerActive++;
                }
            }

            Debug.Log($"[ClassicalEconomics] 每局事件池已构建（seed={_worldSeed}）：" +
                      $"启用 {_activeIds.Count}/{_defs.Count}，族倾向 " + string.Join(",", _familyBias.Keys));
        }

        // ===== 条件评估（纯数据 + 王国 API，主线程年度调用）=====

        private static bool IsAtWar(Kingdom k)
        {
            if (k == null) return false;
            long kingdomId = k.data != null ? k.data.id : 0L;
            if (kingdomId != 0L && _warCache.TryGetValue(kingdomId, out bool cached))
                return cached;

            bool atWar = false;
            try
            {
                var kingdoms = World.world != null ? World.world.kingdoms : null;
                if (kingdoms != null)
                {
                    foreach (var o in kingdoms)
                    {
                        if (o == null || o == k) continue;
                        if (k.isEnemy(o))
                        {
                            atWar = true;
                            break;
                        }
                    }
                }
            }
            catch (System.Exception) { }
            if (kingdomId != 0L) _warCache[kingdomId] = atWar;
            return atWar;
        }

        // ===== 人物条件（v2.4）：事件不只"哪个国"，还要"哪个人" =====
        // 设计纪律：任何一项读不到 ⇒ 视为「不检查」（放行），**绝不**当成「不触发」——
        // 否则一次原版 API 变动就会让所有带人物条件的事件集体变哑，且没有任何报错。

        /// <summary>单国人物上下文：一次评估内只读一遍（按 kingdom id 缓存），逐事件复用。</summary>
        private class FigureCtx
        {
            public Kingdom K;
            public Actor King;               // 在位国王（null = 无王 / 读不到）
            public int KingAge = -1;         // -1 = 读不到
            public int CaptainLoyalty = -1;  // 首都忠诚（0~100）；-1 = 读不到
            public int NobleCount = -1;      // 贵族数；-1 = 未读 / 读不到
            public int HeirState = -1;       // 1=有继承人 0=无 -1=读不到
        }

        private static readonly Dictionary<long, FigureCtx> _figureCache = new Dictionary<long, FigureCtx>(32);
        private static readonly HashSet<string> _figureBlockLogged = new HashSet<string>(32);

        /// <summary>取（并缓存）王国人物上下文；王国无效返回 null（调用方据此"全部不检查"）。</summary>
        private static FigureCtx FigureCtxOf(Kingdom k)
        {
            if (k == null || k.data == null) return null;
            long kid;
            try { kid = k.data.id; } catch (System.Exception) { return null; }
            FigureCtx c;
            if (_figureCache.TryGetValue(kid, out c)) return c;
            c = BuildFigureCtx(k);
            _figureCache[kid] = c;
            return c;
        }

        /// <summary>读齐一国的人物事实；每一项独立 try/catch，读不到一律留未知值（-1）。</summary>
        private static FigureCtx BuildFigureCtx(Kingdom k)
        {
            var c = new FigureCtx();
            c.K = k;
            try { c.King = k.king; } catch (System.Exception) { c.King = null; }
            if (c.King != null)
            {
                // 年龄：原版 Actor.getAge()（KingdomPanelWindow 的"年龄"行同源读法）
                try { c.KingAge = c.King.getAge(); } catch (System.Exception) { c.KingAge = -1; }
                // 继承人：原版**没有**王位继承人字段 ⇒ 用"国王的存活子女"当继承人
                try
                {
                    var kids = c.King.getChildren(false);
                    if (kids == null) c.HeirState = -1;
                    else
                    {
                        c.HeirState = 0;
                        foreach (var kid in kids)
                        {
                            if (kid == null) continue;
                            bool alive = false;
                            try { alive = kid.isAlive(); } catch (System.Exception) { alive = false; }
                            if (alive) { c.HeirState = 1; break; }
                        }
                    }
                }
                catch (System.Exception) { c.HeirState = -1; }
            }
            // 城主忠诚：原版忠诚是**城市**属性 City.getLoyalty(bool)，Actor 上没有 loyalty 字段
            try
            {
                if (k.capital != null)
                {
                    c.CaptainLoyalty = k.capital.getLoyalty(false);
                    if (c.CaptainLoyalty < 0) c.CaptainLoyalty = k.capital.getLoyalty(true);
                }
            }
            catch (System.Exception)
            {
                try { c.CaptainLoyalty = k.capital != null ? k.capital.getLoyalty(true) : -1; }
                catch (System.Exception) { c.CaptainLoyalty = -1; }
            }
            return c;
        }

        /// <summary>贵族数（懒读：只有事件真带 nobleCountMin 才遍历）。
        /// 0.51 的 UnitProfession 无独立贵族职业，口径同 EstateClassifier：贵族 = King | Leader。</summary>
        private static int NobleCountOf(FigureCtx c)
        {
            if (c == null || c.K == null) return -1;
            if (c.NobleCount >= 0) return c.NobleCount;
            int n = 0;
            try
            {
                var units = c.K.units;
                if (units == null) return -1;
                foreach (var a in units)
                {
                    if (a == null) continue;
                    bool noble = false;
                    try { noble = a.isKing() || a.isCityLeader(); } catch (System.Exception) { noble = false; }
                    if (noble) n++;
                }
            }
            catch (System.Exception) { return -1; }   // 遍历中途炸 ⇒ 按"读不到"放行
            c.NobleCount = n;
            return n;
        }

        /// <summary>国王特性三态：1=有 0=无 -1=读不到（无王也算读不到 ⇒ 不检查）。</summary>
        private static int KingTraitState(FigureCtx c, string traitId)
        {
            if (c == null || c.King == null || string.IsNullOrEmpty(traitId)) return -1;
            try { return c.King.hasTrait(traitId) ? 1 : 0; } catch (System.Exception) { return -1; }
        }

        /// <summary>人物条件判定：null = 通过；否则返回首个不满足项的"实际值"描述（供自证日志）。
        /// 六字段全缺省时零开销短路 —— 老 events.json 不付任何代价。</summary>
        private static string FigureBlockReason(EventDef d, Kingdom k)
        {
            if (d == null) return null;
            if (d.kingAgeMin < 0 && d.kingAgeMax < 0 && string.IsNullOrEmpty(d.kingTrait)
                && d.captainLoyaltyMax < 0 && d.nobleCountMin < 0 && d.hasHeir < 0) return null;

            FigureCtx c = FigureCtxOf(k);
            if (c == null) return null;           // 王国读不到 ⇒ 全部不检查

            if (d.kingAgeMin >= 0 && c.KingAge >= 0 && c.KingAge < d.kingAgeMin)
                return "kingAge=" + c.KingAge + "<" + d.kingAgeMin;
            if (d.kingAgeMax >= 0 && c.KingAge >= 0 && c.KingAge > d.kingAgeMax)
                return "kingAge=" + c.KingAge + ">" + d.kingAgeMax;

            if (!string.IsNullOrEmpty(d.kingTrait) && KingTraitState(c, d.kingTrait) == 0)
                return "trait=" + d.kingTrait + " 不在其身上";

            if (d.captainLoyaltyMax >= 0 && c.CaptainLoyalty >= 0 && c.CaptainLoyalty > d.captainLoyaltyMax)
                return "captainLoyalty=" + c.CaptainLoyalty + ">" + d.captainLoyaltyMax;

            if (d.nobleCountMin >= 0)
            {
                int nobles = NobleCountOf(c);
                if (nobles >= 0 && nobles < d.nobleCountMin)
                    return "nobleCount=" + nobles + "<" + d.nobleCountMin;
            }

            if (d.hasHeir >= 0 && c.HeirState >= 0 && c.HeirState != (d.hasHeir != 0 ? 1 : 0))
                return "hasHeir=" + c.HeirState + "≠" + d.hasHeir;
            return null;
        }

        /// <summary>自证日志：同一事件 id 只打一次（否则每年每国都刷，实机日志不可读）。</summary>
        private static void LogFigureBlocked(EventDef d, string reason)
        {
            if (d == null || string.IsNullOrEmpty(d.id)) return;
            if (!_figureBlockLogged.Add(d.id)) return;
            Debug.Log("[事件] " + d.id + " 被人物条件挡下（" + reason + "）");
        }

        private static bool ConditionsOk(EventDef d, Kingdom k, KingdomStats stats, int year, bool isPlayer)
        {
            if (d.minYear > 0 && year < d.minYear) return false;
            if (d.giniMin >= 0f && (stats == null || stats.GiniCoefficient < d.giniMin)) return false;
            if (d.giniMax >= 0f && (stats == null || stats.GiniCoefficient > d.giniMax)) return false;
            if (d.treasuryRatioMax >= 0f)
            {
                if (!isPlayer) return false; // AI 国无王室金库，金库类条件只对玩家国有意义
                float gdp = stats?.GDP ?? 0f;
                if (gdp <= 0f || (float)NationEngine.Treasury / gdp > d.treasuryRatioMax) return false;
            }
            if (d.treasuryRatioMin >= 0f)
            {
                if (!isPlayer) return false;
                float gdp = stats?.GDP ?? 0f;
                if (gdp <= 0f || (float)NationEngine.Treasury / gdp < d.treasuryRatioMin) return false;
            }
            if (d.minPop >= 0 && (stats == null || stats.Population < d.minPop)) return false;
            if (d.maxPop >= 0 && (stats != null && stats.Population > d.maxPop)) return false;
            if (d.phase >= 0 && (int)EconomyCycleModulator.CurrentPhase != d.phase) return false;
            // 【W3-A 2026-11-12】bankRiskMin 条件随银行系统整体删除：
            //   events.json 里该字段仍保留（JSON schema 被 Test-DecisionEvents 冻结——只校验类型不校验语义），
            //   运行时一律视为「条件满足」，不再读银行风险档。
            if (d.atWar >= 0)
            {
                bool war = IsAtWar(k);
                if (d.atWar == 1 && !war) return false;
                if (d.atWar == 0 && war) return false;
            }
            // 人物条件（v2.4）：读不到 ⇒ 不检查（放行）；被挡下时打一次性自证日志
            string figureBlock = FigureBlockReason(d, k);
            if (figureBlock != null) { LogFigureBlocked(d, figureBlock); return false; }
            return true;
        }

        private static int ReadyYearOf(EventDef d)
        {
            return _readyYear.TryGetValue(d.id, out int y) ? y : int.MinValue;
        }

        // ===== 年度评估（AnnualPipeline.Events 阶段调用，主线程）=====

        public static void EvaluateYear(int year)
        {
            if (_defs.Count == 0) return;
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled) return;

            _warCache.Clear();
            _figureCache.Clear();   // 人物事实（王/年龄/特性/忠诚/贵族数）每年重读一次，防王位更替后读到旧王

            // 0. 每局事件池惰性构建（世界种子此时已就绪；同 seed 跨读档稳定）
            BuildWorldPool();

            // 1. 到期结算：玩家国挂起事件超时 → fallback
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                p.ElapsedYears++;
                if (p.ElapsedYears < p.Def.timeoutYears) continue;
                _pending.RemoveAt(i);
                Execute(p.Def, GameHelpers.FindKingdom(p.KingdomId), p.Def.fallback, year, true);
            }

            // 1.5 连锁结算：到期的后续事件直接生成（绕过概率/冷却/条件——剧情既定）
            for (int i = _chains.Count - 1; i >= 0; i--)
            {
                var c = _chains[i];
                if (year < c.DueYear) continue;
                var def = FindDef(c.DefId);
                if (def == null) { _chains.RemoveAt(i); continue; }
                var chainKingdom = GameHelpers.FindKingdom(c.KingdomId);
                if (chainKingdom == null || chainKingdom.data == null) { _chains.RemoveAt(i); continue; }
                bool chainIsPlayer = c.KingdomId == NationEngine.NationKingdomId;
                if (chainIsPlayer && _pending.Count >= MaxPending) { c.DueYear = year + 1; continue; } // 满则顺延
                _chains.RemoveAt(i);
                SpawnFor(def, chainKingdom, chainIsPlayer, year, true);
            }

            // 2. 全局冷却只约束"玩家国弹窗事件"（AI 事件不弹窗，仅进事件流，另设年度上限）
            bool playerBlocked = _lastGlobalYear != int.MinValue
                && year - _lastGlobalYear < System.Math.Max(1, cfg.EventCooldownYears);

            var kingdomList = GameHelpers.KingdomSnapshot();
            if (kingdomList == null) return;
            long playerId = NationEngine.NationKingdomId;
            int aiSpawnedThisYear = 0;
            const int MaxAiEventsPerYear = 2; // 列国故事每年限量，防事件流刷屏

            // 3. 每国抽签：概率 → 候选（条件+冷却）→ 均匀取一
            for (int ki = 0; ki < kingdomList.Count; ki++)
            {
                var k = kingdomList[ki];
                if (k == null || k.data == null) continue;
                long kid = k.data.id;
                if (kid == 0) continue;
                bool isPlayer = kid == playerId;
                if (isPlayer && playerBlocked) continue;
                if (!isPlayer && aiSpawnedThisYear >= MaxAiEventsPerYear) continue;

                // 玩家国已有挂起未决 → 不再压入新事件
                if (isPlayer && _pending.Count > 0) continue;

                float chance = isPlayer ? cfg.EventChancePlayer : cfg.EventChanceAi;
                if (chance <= 0f) continue;
                if (Random.value > chance) continue;

                EconomyMod.Models.KingdomStats stats;
                EconomyEngine.KingdomStats.TryGetValue(kid, out stats);
                EventDef picked = null;
                float totalWeight = 0f;
                _candidatePool.Clear();
                for (int di = 0; di < _defs.Count; di++)
                {
                    var d = _defs[di];
                    if (!PoolActive(d)) continue; // 本局未启用（种子池）
                    if (d.onlyPlayer && !isPlayer) continue; // 宫廷/权谋剧情专属玩家国
                    if (year < ReadyYearOf(d)) continue;
                    if (!ConditionsOk(d, k, stats, year, isPlayer)) continue;
                    _candidatePool.Add(d);
                    totalWeight += OptionWeight(d);
                }
                if (totalWeight > 0f)
                {
                    // 加权抽样（族倾向 × 稀有度：此局天灾频仍、彼局宫廷喧哗；世界大战等稀有事件权重压低）
                    float roll = Random.value * totalWeight;
                    for (int ci = 0; ci < _candidatePool.Count; ci++)
                    {
                        roll -= OptionWeight(_candidatePool[ci]);
                        if (roll <= 0f) { picked = _candidatePool[ci]; break; }
                    }
                    if (picked == null && _candidatePool.Count > 0) picked = _candidatePool[_candidatePool.Count - 1];
                }
                if (picked == null) continue;
                SpawnFor(picked, k, isPlayer, year, false);
                if (isPlayer) _lastGlobalYear = year; // 只有玩家事件推进全局冷却
                else aiSpawnedThisYear++;
                _readyYear[picked.id] = year + System.Math.Max(0, picked.cooldownYears);
            }
        }

        /// <summary>跨年复位季度序号（年份切换时由季度检测调用）。</summary>
        public static void ResetQuarter() => _lastQuarter = -1;        /// <summary>
        /// 季度抽签（v2.0.8）：一年 2/5/8/11 月四个触发点——玩家国一年之内可以遇到
        /// 多个待决事件（每季度最多 1 件、挂起未决时该季度跳过；11 月后留足操作时间）。
        /// 只做抽签：挂起超时/连锁结算仍走年度 EvaluateYear（节奏不被季度拆散）。
        /// 季度概率 = 年概率 × 1/4；AI 国同此折减（列国故事不刷屏）。
        /// </summary>
        public static void EvaluateQuarter(int year, int quarter)
        {
            if (_defs.Count == 0) return;
            var cfg = UnrestConfig.Instance;
            if (cfg == null || !cfg.NationPlayEnabled) return;
            if (quarter < 1 || quarter > 4) return;
            if (quarter == _lastQuarter) return; // 本季度已抽过
            _lastQuarter = quarter;

            try
            {
                BuildWorldPool();
                _warCache.Clear();
                _figureCache.Clear();   // 同上：季度抽签也不允许用上一年的国王

                bool playerBlocked = _lastGlobalYear != int.MinValue
                    && year - _lastGlobalYear < System.Math.Max(1, cfg.EventCooldownYears);

                var kingdomList = GameHelpers.KingdomSnapshot();
                if (kingdomList == null) return;
                long playerId = NationEngine.NationKingdomId;
                int aiSpawnedThisQuarter = 0;
                const int MaxAiPerQuarter = 1; // 每季度 AI 列国最多 1 件（4 季度 ≈ 旧年度 2 件的上限感）

                for (int ki = 0; ki < kingdomList.Count; ki++)
                {
                    var k = kingdomList[ki];
                    if (k == null || k.data == null) continue;
                    long kid = k.data.id;
                    if (kid == 0) continue;
                    bool isPlayer = kid == playerId;
                    if (isPlayer && playerBlocked) continue;
                    if (!isPlayer && aiSpawnedThisQuarter >= MaxAiPerQuarter) continue;
                    // 玩家国本季度已有挂起未决 → 不再压入（防小窗堆积）；AI 国无挂起概念
                    if (isPlayer && _pending.Count > 0) continue;

                    float chance = (isPlayer ? cfg.EventChancePlayer : cfg.EventChanceAi) * 0.25f;
                    if (chance <= 0f) continue;
                    if (Random.value > chance) continue;

                    EconomyMod.Models.KingdomStats stats;
                    EconomyEngine.KingdomStats.TryGetValue(kid, out stats);
                    EventDef picked = null;
                    float totalWeight = 0f;
                    _candidatePool.Clear();
                    for (int di = 0; di < _defs.Count; di++)
                    {
                        var d = _defs[di];
                        if (!PoolActive(d)) continue;
                        if (d.onlyPlayer && !isPlayer) continue;
                        if (year < ReadyYearOf(d)) continue;
                        if (!ConditionsOk(d, k, stats, year, isPlayer)) continue;
                        _candidatePool.Add(d);
                        totalWeight += OptionWeight(d);
                    }
                    if (totalWeight > 0f)
                    {
                        float roll = Random.value * totalWeight;
                        for (int ci = 0; ci < _candidatePool.Count; ci++)
                        {
                            roll -= OptionWeight(_candidatePool[ci]);
                            if (roll <= 0f) { picked = _candidatePool[ci]; break; }
                        }
                        if (picked == null && _candidatePool.Count > 0) picked = _candidatePool[_candidatePool.Count - 1];
                    }
                    if (picked == null) continue;
                    SpawnFor(picked, k, isPlayer, year, false);
                    if (isPlayer) _lastGlobalYear = year;
                    else aiSpawnedThisQuarter++;
                    _readyYear[picked.id] = year + System.Math.Max(0, picked.cooldownYears);
                }
            }
            catch (System.Exception) { }
        }

        /// <summary>把事件送达目标国：玩家国入挂起池+弹窗排队，AI 国按国性立即决策。</summary>
        private static void SpawnFor(EventDef def, Kingdom k, bool isPlayer, int year, bool fromChain)
        {
            if (isPlayer)
            {
                if (_pending.Count >= MaxPending) return;
                _pending.Add(new PendingEvent
                {
                    Def = def,
                    KingdomId = k.data.id,
                    KingdomName = GameHelpers.SafeKingdomName(k),
                    ElapsedYears = 0
                });
                _popupQueued = true;
                GameHelpers.NotifyLocalized(fromChain ? "toast_event_chain" : "toast_event_pending");
            }
            else
            {
                int opt = AiChoose(def, k.data.id);
                Execute(def, k, opt, year, false);
            }
        }

        /// <summary>AI 决策：各选项按国性权重（缺省 1）加权随机。</summary>
        private static int AiChoose(EventDef d, long kingdomId)
        {
            var weights = new float[d.options.Count];
            float total = 0f;
            // 【W3-A 2026-11-12】法典国性格调（style）随法典系统删除 ⇒ style 恒 null，
            //   事件选项的 styleWeights 一律不生效（等价权重）。
            string style = null;
            for (int i = 0; i < d.options.Count; i++)
            {
                float w = 1f;
                var sw = d.options[i].styleWeights;
                if (sw != null && style != null && sw.TryGetValue(style, out float v) && v > 0f) w = v;
                w = System.Math.Max(0.05f, w + RulerEngine.OptionBias(kingdomId, d.options[i]));
                weights[i] = w;
                total += w;
            }
            float roll = Random.value * total;
            for (int i = 0; i < weights.Length; i++)
            {
                roll -= weights[i];
                if (roll <= 0f) return i;
            }
            return d.options.Count - 1;
        }

        // ===== 玩家选择入口（抉择小窗调用；optIndex 已由 UI 保证合法/可负担）=====

        public static bool CanAfford(EventDef def, int optIndex)
        {
            if (def == null || optIndex < 0 || optIndex >= def.options.Count) return false;
            float cost = -def.options[optIndex].treasuryGdpRatio; // 负收益 = 支出
            if (cost <= 0f) return true;
            var stats = NationEngine.NationStats();
            float gdp = stats?.GDP ?? 0f;
            return NationEngine.Treasury >= (long)(gdp * cost);
        }

        /// <summary>
        /// 【0-A 修正】玩家选择入口：**按目标挂起事件结算**，不再恒取第一件。
        ///
        /// 历史 bug（已修）：旧签名 <c>Choose(int)</c> 内部恒用 <see cref="FirstPending"/> 并
        /// <c>_pending.RemoveAt(0)</c>（恒移除第一件），而抉择小窗支持翻页、且用 <c>pending[_index]</c>
        /// 渲染（<c>UI/EventChoiceWindow.cs:163</c> 渲染、<c>:260</c> 翻页）⇒ 玩家翻到第 2 件点「接受」，
        /// 实际结算的是第 1 件，且无任何日志与回执。
        ///
        /// 定位方式（**不依赖下标**——下标会因并发移除（如 <see cref="EvaluateYear"/> 的超时结算
        /// <c>_pending.RemoveAt(i)</c>）而错位）：
        ///   1. 先按引用相等找（UI 持有 <see cref="Pending"/> 里的同一实例，正常路径必中）；
        ///   2. 引用不同则按 <c>Def.id + KingdomId</c> 唯一匹配兜底；**匹配到多件时拒绝猜测**。
        /// 找不到目标 ⇒ 返回 false + 顶部横幅 + 开发日志，**不静默**，也**绝不错结算别的条目**。
        /// </summary>
        /// <returns>true = 已按该条目结算并移除；false = 未结算（原因已提示）。</returns>
        public static bool Choose(PendingEvent target, int optIndex)
        {
            if (target == null) { NotifyChooseFailed(null, "target=null"); return false; }
            if (target.Def == null) { NotifyChooseFailed(target, "def=null"); return false; }
            if (optIndex < 0 || optIndex >= target.Def.options.Count)
            { NotifyChooseFailed(target, "optIndex=" + optIndex + " 越界"); return false; }

            int at = IndexOfPending(target);
            if (at < 0) { NotifyChooseFailed(target, "挂起池中找不到该事件（池大小=" + _pending.Count + "）"); return false; }
            if (!CanAfford(target.Def, optIndex))
            {
                GameHelpers.NotifyLocalized("toast_nation_poor_treasury");
                return false;
            }

            _pending.RemoveAt(at);   // 只移除命中的那一条（不是 RemoveAt(0)）
            Execute(target.Def, GameHelpers.FindKingdom(target.KingdomId), optIndex, SafeYear(), true);
            return true;
        }

        /// <summary>
        /// 旧签名（向后兼容）：结算**最早一件**挂起事件。
        /// 新代码请用 <see cref="Choose(PendingEvent,int)"/> —— 传选项下标不传事件，正是 0-A 那个 bug。
        /// </summary>
        public static bool Choose(int optIndex)
        {
            return Choose(FirstPending, optIndex);
        }

        /// <summary>
        /// 在挂起池里定位目标事件：引用优先，其次 (Def.id, KingdomId) 唯一匹配；多件同键返回 -1（拒绝猜）。
        /// </summary>
        private static int IndexOfPending(PendingEvent target)
        {
            if (target == null) return -1;
            for (int i = 0; i < _pending.Count; i++)
                if (ReferenceEquals(_pending[i], target)) return i;
            if (target.Def == null || string.IsNullOrEmpty(target.Def.id)) return -1;
            int found = -1;
            for (int i = 0; i < _pending.Count; i++)
            {
                var q = _pending[i];
                if (q == null || q.Def == null) continue;
                if (q.KingdomId != target.KingdomId) continue;
                if (!string.Equals(q.Def.id, target.Def.id, System.StringComparison.Ordinal)) continue;
                if (found >= 0) return -1;   // 两个同键条目：宁可提示，也不错结算
                found = i;
            }
            return found;
        }

        /// <summary>结算失败提示：横幅走**既有本地化键**（六语齐全），细节只进开发日志。**不允许静默。**</summary>
        private static void NotifyChooseFailed(PendingEvent target, string reason)
        {
            string what = target != null && target.Def != null ? target.Def.id : "?";
            long kid = target != null ? target.KingdomId : 0L;
            try
            {
                GameHelpers.Log("[抉择事件] 结算失败 事件=" + what + " 王国=" + kid + " 原因=" + reason);
            }
            catch (System.Exception) { }
            // 池已空 ⇒ "当前没有待决事件"；池非空但目标已失效 ⇒ "尚有待决事件，请重开面板"
            string key = _pending.Count == 0 ? "event_choice_none" : "toast_event_pending";
            try { GameHelpers.NotifyLocalized(key); } catch (System.Exception) { }
        }

        private static int SafeYear()
        {
            try { return EconomyModMain.GetCurrentGameYear(); }
            catch (System.Exception) { return 0; }
        }

        /// <summary>名字代入（抉择弹窗 / 事件流渲染用）：
        /// {king} 在位国王 · {kingdom} 本国 · {kingdom_b} 邻国 · {city} 首都 · {captain} 首都城主 ·
        /// {noble} 最显赫贵族 · {heir} 继承人 · {year} 当前游戏年。
        /// 取不到一律退安全值（国名/国王名/"?"），**绝不把占位符原文漏给玩家**。</summary>
        public static string Contextualize(string text, long kingdomId)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var k = GameHelpers.FindKingdom(kingdomId);
            if (k == null || k.data == null)
            {
                // 王国已消失（灭国/读档错位）：占位符仍要清干净，玩家绝不该看到 {city} 原文
                return text.Replace("{kingdom_b}", "?").Replace("{city}", "?")
                           .Replace("{captain}", "?").Replace("{noble}", "?")
                           .Replace("{heir}", "?").Replace("{kingdom}", "?")
                           .Replace("{king}", "?").Replace("{year}", SafeYear().ToString());
            }
            string kName = GameHelpers.SafeKingdomName(k);
            string king = SafeActorName(KingOf(k), kName);
            // 【2026-10-26 实机修】中文文案里 ev_royal_visit_desc 用了 {kingdom_b}（"邻国{kingdom_b}王室宣布来访"），
            // 但这里只替换 {king} / {kingdom} ⇒ 玩家直接在抉择窗看到占位符原文。
            // 现在按"另一个活着的国家"代入：优先首都最近的那个，取不到才退回本国名。
            if (text.IndexOf("{kingdom_b}", System.StringComparison.Ordinal) >= 0)
            {
                string other = OtherKingdomName(k, kingdomId);
                if (string.IsNullOrEmpty(other)) other = kName;
                text = text.Replace("{kingdom_b}", other);
            }
            // 【v2.4】人物占位符：取不到一律退安全值（国名/国王名），绝不把 {xxx} 原文漏给玩家
            text = text.Replace("{city}", CapitalNameOf(k, kName));
            text = text.Replace("{captain}", SafeActorName(CaptainOf(k), king));
            text = text.Replace("{noble}", NobleNameOf(k, king));
            text = text.Replace("{heir}", HeirNameOf(k, king));
            text = text.Replace("{year}", SafeYear().ToString());
            text = text.Replace("{kingdom}", kName);
            return text.Replace("{king}", king);
        }

        // ===== 人物取名的安全壳（全部 try/catch；取不到退 fallback，绝不抛）=====

        private static Actor KingOf(Kingdom k)
        {
            try { return k != null ? k.king : null; } catch (System.Exception) { return null; }
        }

        /// <summary>{captain}：首都城主。原版 City 没有 getCaptain（那是 Army 的方法），
        /// 城主的真实读法是 <c>City.leader</c>（CityPanelWindow「城主」行同源）。</summary>
        private static Actor CaptainOf(Kingdom k)
        {
            try { return k != null && k.capital != null ? k.capital.leader : null; }
            catch (System.Exception) { return null; }
        }

        /// <summary>读演员名；读不到（null / "?"）一律退回 fallback。</summary>
        private static string SafeActorName(Actor a, string fallback)
        {
            if (a == null) return fallback;
            string n = GameHelpers.SafeName(a);
            return string.IsNullOrEmpty(n) || n == "?" ? fallback : n;
        }

        /// <summary>{city}：首都名；无首都退本国名。</summary>
        private static string CapitalNameOf(Kingdom k, string fallback)
        {
            try
            {
                if (k != null && k.capital != null)
                {
                    string n = GameHelpers.SafeCityName(k.capital);
                    if (!string.IsNullOrEmpty(n) && n != "?") return n;
                }
            }
            catch (System.Exception) { }
            return fallback;
        }

        /// <summary>{noble}：本国最显赫的贵族——先按军衔（城主 &gt; 其他），同军衔按个人财富 money 取最富者，
        /// 财富相同再按 actor id 小者（确定性，刷新不会换人）。国王本人不算；无城无贵族退国王名。</summary>
        private static string NobleNameOf(Kingdom k, string fallback)
        {
            try
            {
                if (k == null) return fallback;
                Actor king = KingOf(k);
                var cities = k.cities;
                if (cities == null) return fallback;
                Actor best = null;
                int bestWealth = int.MinValue;
                long bestId = long.MaxValue;
                for (int i = 0; i < cities.Count; i++)
                {
                    City c = cities[i];
                    if (c == null) continue;
                    Actor leader = null;
                    try { leader = c.leader; } catch (System.Exception) { leader = null; }
                    if (leader == null) continue;
                    if (king != null && ReferenceEquals(leader, king)) continue;   // 国王不算贵族
                    int w = 0;
                    try { w = leader.money; } catch (System.Exception) { w = 0; }
                    long id = 0L;
                    try { id = leader.getID(); } catch (System.Exception) { id = 0L; }
                    if (w > bestWealth || (w == bestWealth && id < bestId))
                    {
                        best = leader; bestWealth = w; bestId = id;
                    }
                }
                return SafeActorName(best, fallback);
            }
            catch (System.Exception) { return fallback; }
        }

        /// <summary>{heir}：王位继承人。原版无继承人字段 ⇒ 取国王存活的**最年长子女**
        /// （同岁按 id 小者）；无子女退国王名。</summary>
        private static string HeirNameOf(Kingdom k, string fallback)
        {
            try
            {
                Actor king = KingOf(k);
                if (king == null) return fallback;
                var kids = king.getChildren(false);
                if (kids == null) return fallback;
                Actor best = null;
                int bestAge = int.MinValue;
                long bestId = long.MaxValue;
                foreach (var kid in kids)
                {
                    if (kid == null) continue;
                    bool alive = false;
                    try { alive = kid.isAlive(); } catch (System.Exception) { alive = false; }
                    if (!alive) continue;
                    int age = 0;
                    try { age = kid.getAge(); } catch (System.Exception) { age = 0; }
                    long id = 0L;
                    try { id = kid.getID(); } catch (System.Exception) { id = 0L; }
                    if (age > bestAge || (age == bestAge && id < bestId))
                    {
                        best = kid; bestAge = age; bestId = id;
                    }
                }
                return SafeActorName(best, fallback);
            }
            catch (System.Exception) { return fallback; }
        }

        /// <summary>【2026-10-26】{kingdom_b} 专用：另一个活着的国家名（首都最近者优先，同距取 id 小的）。
        /// 确定性选择 —— 每次刷新都得到同一个名字，不会闪。找不到返回 null。</summary>
        public static string OtherKingdomName(Kingdom pSelf, long pSelfId)
        {
            try
            {
                var list = GameHelpers.KingdomSnapshot();
                if (list == null) return null;
                Kingdom best = null;
                int bestDist = int.MaxValue;
                long bestId = long.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    Kingdom k = list[i];
                    if (k == null || k.data == null) continue;
                    if (k.data.id == pSelfId) continue;
                    if (!k.isAlive()) continue;
                    int dist = 0;
                    try
                    {
                        if (pSelf != null && pSelf.capital != null && k.capital != null)
                        {
                            WorldTile a = pSelf.capital.getTile();
                            WorldTile b = k.capital.getTile();
                            if (a != null && b != null)
                                dist = (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y);
                        }
                    }
                    catch (System.Exception) { dist = 0; }
                    if (dist < bestDist || (dist == bestDist && k.data.id < bestId))
                    {
                        best = k;
                        bestDist = dist;
                        bestId = k.data.id;
                    }
                }
                return best != null ? GameHelpers.SafeKingdomName(best) : null;
            }
            catch (System.Exception) { return null; }
        }
        private static EventDef FindDef(string id)
        {
            if (id == null) return null;
            EventDef d;
            return _defsById.TryGetValue(id, out d) ? d : null;
        }
    }
}
