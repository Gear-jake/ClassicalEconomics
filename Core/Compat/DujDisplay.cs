using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-10 · 三家只读口径】外交大修 / 近代战争 / 春秋 AW3 的**展示取数层**，与
    /// <see cref="EmpirecraftDisplay"/> 同一规格、同一纪律：外部类型**全反射 + 逐项 try/catch**，
    /// 任何一步失败只打一行 `[外交] / [近代] / [AW3] xxx 读取失败，回退自算：原因` 并返回 false，
    /// UI 收到 false 就退回现有口径，**绝不用 0 冒充"取不到"**（0 是个合法读数，冒充会让"真没税"和"读错了"长得一样）。
    ///
    /// ## 为什么三家挤在一个文件里
    /// 它们的共同点不是"都是第三方"，而是**都只读、都只服务展示、都只有一个消费者（内阁纸本页 / 信息栏 / 军队页）**。
    /// 分成三个文件就要三份几乎一样的反射脚手架（FindType / 逐项 try / 单点日志 / 3 秒重试），
    /// 而它们的取数语义在 UI 上是被同一张表并列比较的（见 docs/兼容/其余模组数据接口.md）。
    /// 来源优先级不在这里判 —— 那是 <see cref="LedgerPriority"/> 的活，本类只回答"这一家现在读得到什么"。
    ///
    /// ## 逐条核过的对方接口（源码行号是对方仓库里的，不是我们的）
    /// · 外交 `Economy/Ledger.cs`：`Flow` 枚举 11 类（Tax/Tribute/Reparations/King/Overlord/Guard/Arms/Plots/
    ///   ReparationsPaid/Works/Lost）；`LastYear(Kingdom, Flow)` 与 `ThisYear(Kingdom, Flow)` 都是
    ///   `kingdom.data` 里的 int 键（`vd_ledger_last_<i>` / `vd_ledger_<i>`）；`HasLastYear` = "它结过一次年账"；
    ///   `Entries(Kingdom)` 返回最近 20 条一次性事件账簿（`Entry{year,key,name,amount}`）。
    /// · 近代战争 `Economy/NationalMarket.cs`：`Quote(Kingdom,string)` / `Stock(Kingdom,string)`（internal static）；
    ///   `Economy/TreasuryBudget.cs`：`Stock(Kingdom,string)` = **首都仓**里的实物量；
    ///   商品清单在 `Economy/InternationalTradeSystem.cs` 的 `Goods`（string[]）。
    /// · 春秋 `core/lineage/SyntheticMobilizationLedgerService.cs`：`Records` 是
    ///   `Dictionary<string, SyntheticMobilizationRecord>`（private static），记录里有 `KingdomId` / `Quota` /
    ///   `Phase` / `LiveSynthetic` / `PopulationSnapshot`。它**没有**给外部留 per-kingdom 读口，
    ///   所以只能反射那张私有表 —— 这是本文件唯一一处读 private 成员，理由写在 <see cref="TryWageBasis"/> 里。
    ///
    /// ## 已知边界（不粉饰）
    /// · 外交没有"12 期流水"：它只有**去年 / 今年**两个桶 × 11 类。所以财政折线在它名下画的是
    ///   「类别 × 两年」的收支结构，不是月度序列（月度序列是帝盒 MonthlyFlows 的东西）。
    /// · 近代战争的商品 id 是它自己的（`InternationalTradeSystem.Goods`），与我们的 8 种特产不同名、不同本币，
    ///   所以只并列展示价格与存量，不做任何换算。
    /// · AW3 的 `Phase` 是生命周期枚举（Mobilizing/Active/Demobilizing/Complete），**不是系数**：
    ///   拿它乘兵额只会得到 0 或 nonsense，所以本层把"兵额"与"阶段"分开给，由 UI 并列显示。
    /// </summary>
    internal static class DujDisplay
    {
        /// <summary>"读不到"的统一占位。与帝盒层同一个字符，屏幕上不会出现两种破折号。</summary>
        internal const string Dash = "—";

        /// <summary>解析失败的重试间隔（毫秒）：对方的程序集可能晚于我们加载。</summary>
        private const int RetryMs = 3000;

        /// <summary>账簿最多取几条（对方的 LogMax 是 20，全取会顶掉别的内容）。</summary>
        private const int MaxEntries = 20;

        /// <summary>商品最多列几种（近代战争的 Goods 是可扩的，列表必须封顶）。</summary>
        private const int MaxGoods = 24;

        // ── 类型全名（三个模组各自的命名空间；simple name 兜底它们改命名空间的情况）──
        private const string TTypeDujLedger   = "DiplomacyOverhaul.Ledger";
        private const string TTypeModernMarket = "Early_Modern.NationalMarket";
        private const string TTypeModernTrade  = "Early_Modern.InternationalTradeSystem";
        private const string TTypeModernBudget = "Early_Modern.TreasuryBudget";
        private const string TTypeAw3Service   = "AncientWarfare3.core.lineage.SyntheticMobilizationLedgerService";

        // ── 外交大修 ────────────────────────────────────────────────────────
        private static bool _dujResolved;
        private static int _dujNextAt;
        private static Type _tDujLedger;
        private static Type _tDujFlow;
        private static string[] _dujFlowNames = new string[0];
        private static MethodInfo _mDujEntries;

        // ── 近代战争 ────────────────────────────────────────────────────────
        private static bool _modernResolved;
        private static int _modernNextAt;
        private static MethodInfo _mModernQuote;
        private static MethodInfo _mModernStock;
        private static MethodInfo _mModernTreasury;
        private static FieldInfo _fModernGoods;
        private static int _modernTotal;

        // ── 春秋 AW3 ────────────────────────────────────────────────────────
        private static bool _aw3Resolved;
        private static int _aw3NextAt;
        private static FieldInfo _fAw3Records;

        /// <summary>同一原因只打一次日志（换因才再打），避免每帧刷屏。</summary>
        private static readonly Dictionary<string, string> _lastWhy = new Dictionary<string, string>();

        // ══════════════════════════════════════════════════════════════════
        // 外交大修（Diplomacy Overhaul）· 收支结构与账簿
        // ══════════════════════════════════════════════════════════════════

        /// <summary>外交大修是否在场：口径只认 <see cref="ModFlags.Diplomacy"/>，本类不另造探测。</summary>
        internal static bool Present
        {
            get { try { return ModFlags.Diplomacy; } catch (Exception) { return false; } }
        }

        /// <summary>它的一条年度流量（一类的两年读数）。</summary>
        internal struct DujFlow
        {
            /// <summary>它在 `Ledger.Flow` 里的序号（0 起，顺序 = 对方源码声明顺序）。</summary>
            internal int Index;
            /// <summary>`Ledger.Flow` 的枚举名（Tax / Guard / Works …），不自造翻译。</summary>
            internal string Name;
            /// <summary>true = 进国库的一侧；false = 从国库出去 / 被扣掉的一侧。</summary>
            internal bool Inflow;
            /// <summary>false = 这一类不在我们的分侧表里（对方新增过类型）：只列不合计，绝不猜它是收还是支。</summary>
            internal bool Known;
            /// <summary>去年（它结过年账之后才有值）。</summary>
            internal long Last;
            /// <summary>今年累计（年底结账前会归零）。</summary>
            internal long This;
        }

        /// <summary>它账簿里的一条一次性事件（赔款 / 密谋 / 禁军欠饷 / 称臣或离去）。</summary>
        internal struct DujEntry
        {
            internal int Year;
            internal string Key;
            internal string Name;
            internal int Amount;
        }

        /// <summary>它今年是否已经结过年账（有"去年"可看）。没结过时只显示今年的在记数。</summary>
        internal static bool ClosedYear(Kingdom pKingdom)
        {
            if (!Present || pKingdom == null) return false;
            try { return DujMetrics.TryLedgerReady(pKingdom); }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 它的 11 类年度流量（去年 + 今年各一份）。返回 true = 至少有一条读到了。
        ///
        /// 分侧口径**逐条照抄它自己的国库页**（`UI/TreasuryWindow.cs` 的 `Account.Of`），不是我方编的：
        ///   进：Tax（城主上缴的全额）/ Tribute（附庸贡赋）/ Reparations（战胜赔款）；
        ///   出：Lost（行政效率低、路上丢掉的）/ King（上缴里分给统治者的份，不进国库）/ Guard（禁军军饷）/
        ///       Arms（禁军军械，含退回冲正）/ Plots（密谋）/ ReparationsPaid（战败赔出）/ Works（营建）/
        ///       Overlord（自己是附庸时交出去的贡赋）。
        ///   它自己的结余 = 进 - Lost - King - 出，所以这里把 Lost / King 也记在"出"侧，两个数才对得上。
        /// </summary>
        internal static bool TryFlows(Kingdom pKingdom, out List<DujFlow> pFlows)
        {
            pFlows = new List<DujFlow>();
            if (!Present) return false;
            if (pKingdom == null) { NoteDuj("流水", "王国为空"); return false; }
            EnsureDuj();
            if (_dujFlowNames.Length <= 0 || DujMetrics.FlowCount <= 0)
            {
                NoteDuj("流水", "Ledger.Flow / LastYear / ThisYear 读不到");
                return false;
            }

            bool any = false;
            bool anyNonZero = false;
            int n = _dujFlowNames.Length;
            for (int i = 0; i < n; i++)
            {
                // 逐类独立：一类读不到只丢这一类，不让整块消失
                int last = 0, now = 0;
                bool okLast = false, okNow = false;
                try { okLast = DujMetrics.TryLedger(pKingdom, i, false, out last); } catch (Exception) { okLast = false; }
                try { okNow = DujMetrics.TryLedger(pKingdom, i, true, out now); } catch (Exception) { okNow = false; }
                if (!okLast && !okNow) continue;
                any = true;
                var row = new DujFlow();
                row.Index = i;
                row.Name = _dujFlowNames[i];
                int side = SideOf(row.Name);
                row.Inflow = side > 0;
                row.Known = side != 0;
                row.Last = last > 0 ? last : 0L;
                row.This = now > 0 ? now : 0L;
                if (row.Last != 0L || row.This != 0L) anyNonZero = true;
                pFlows.Add(row);
            }

            if (!any) { NoteDuj("流水", "Ledger.LastYear / ThisYear 调用失败"); return false; }
            // "一条都没读到非零" 有两种可能：真没经济活动，或它还没跑过任何一次结算。
            // 后者在开局第一年是常态 —— 这时按"读不到"处理，让 UI 回退自算，而不是给玩家满屏 0。
            if (!anyNonZero && !ClosedYear(pKingdom))
            {
                NoteDuj("流水", "它还没结过一次年账，11 类流量全为 0");
                return false;
            }
            return true;
        }

        /// <summary>
        /// 它的收入合计：进侧（Tax + Tribute + Reparations）。
        /// 有去年（已封账）就取去年的，否则取今年在记数 —— 与 <see cref="ClosedYear"/> 同一判据，
        /// 这样"收入"和"明细"永远是同一年，不会出现"合计是去年、明细是今年"的错位。
        /// </summary>
        internal static bool TryIncome(Kingdom pKingdom, out long pValue)
        {
            return TrySide(pKingdom, true, out pValue);
        }

        /// <summary>它的支出合计：出侧（Lost + King + Guard + Arms + Plots + ReparationsPaid + Works + Overlord）。</summary>
        internal static bool TryExpense(Kingdom pKingdom, out long pValue)
        {
            return TrySide(pKingdom, false, out pValue);
        }

        private static bool TrySide(Kingdom pKingdom, bool pInflow, out long pValue)
        {
            pValue = 0L;
            List<DujFlow> flows;
            if (!TryFlows(pKingdom, out flows)) return false;
            if (flows == null || flows.Count == 0) return false;
            bool closed = ClosedYear(pKingdom);
            long sum = 0L;
            for (int i = 0; i < flows.Count; i++)
            {
                DujFlow row = flows[i];
                if (!row.Known) continue;
                if (row.Inflow != pInflow) continue;
                sum += closed ? row.Last : row.This;
            }
            pValue = sum;
            return true;
        }

        /// <summary>
        /// 它的账簿（`Ledger.Entries`，最近 20 条一次性事件，最新在前）。
        /// 这是唯一能解释"为什么去年净额跳了一大截"的东西（赔款 / 密谋 / 称臣），所以单独给。
        /// </summary>
        internal static bool TryEntries(Kingdom pKingdom, out List<DujEntry> pEntries)
        {
            pEntries = new List<DujEntry>();
            if (!Present) return false;
            if (pKingdom == null) return false;
            EnsureDuj();
            if (_mDujEntries == null) { NoteDuj("账簿", "Ledger.Entries 读不到"); return false; }
            try
            {
                object raw = _mDujEntries.Invoke(null, new object[] { pKingdom });
                IList list = raw as IList;
                if (list == null) return false;
                for (int i = 0; i < list.Count && pEntries.Count < MaxEntries; i++)
                {
                    object e = list[i];
                    if (e == null) continue;
                    var row = new DujEntry();
                    row.Year = (int)ToLong(ReadObj(e, "year"));
                    row.Key = ReadObj(e, "key") as string;
                    row.Name = ReadObj(e, "name") as string;
                    row.Amount = (int)ToLong(ReadObj(e, "amount"));
                    pEntries.Add(row);
                }
                return true;
            }
            catch (Exception)
            {
                NoteDuj("账簿", "Ledger.Entries 调用失败");
                return false;
            }
        }

        /// <summary>
        /// 一类的分侧归属。返回 1 = 进国库，-1 = 出国库/被扣，0 = 不认识（对方新增过类型时不要猜）。
        /// 名字比序号稳：对方的 `Flow` 是枚举，将来插一类会把序号整体后移，按名字认就不会错档。
        /// </summary>
        private static int SideOf(string pName)
        {
            if (string.IsNullOrEmpty(pName)) return 0;
            switch (pName)
            {
                case "Tax": return 1;
                case "Tribute": return 1;
                case "Reparations": return 1;
                case "Lost": return -1;
                case "King": return -1;
                case "Guard": return -1;
                case "Arms": return -1;
                case "Plots": return -1;
                case "ReparationsPaid": return -1;
                case "Works": return -1;
                case "Overlord": return -1;
                default: return 0;
            }
        }

        private static void EnsureDuj()
        {
            if (_dujResolved) return;
            int now = Environment.TickCount;
            if (_dujNextAt != 0 && now - _dujNextAt < 0) return;
            _dujNextAt = now + RetryMs;
            try
            {
                _tDujLedger = FindType(TTypeDujLedger, "Ledger", "diplomacy");
                if (_tDujLedger != null)
                {
                    if (_tDujFlow == null) _tDujFlow = _tDujLedger.GetNestedType("Flow", BindingFlags.Public | BindingFlags.NonPublic);
                    if (_mDujEntries == null)
                        _mDujEntries = _tDujLedger.GetMethod("Entries", StaticAll, null, new[] { typeof(Kingdom) }, null);
                    if (_tDujFlow != null && _dujFlowNames.Length == 0)
                    {
                        try { _dujFlowNames = Enum.GetNames(_tDujFlow); }
                        catch (Exception) { _dujFlowNames = new string[0]; }
                    }
                }
                _dujResolved = _tDujLedger != null && _dujFlowNames.Length > 0;
            }
            catch (Exception) { _dujResolved = false; }
        }

        // ══════════════════════════════════════════════════════════════════
        // 近代战争（Re-EarlyMordenWar）· 商品价与国库实物
        // ══════════════════════════════════════════════════════════════════

        /// <summary>近代战争是否在场：口径只认 <see cref="ModFlags.ModernWar"/>。</summary>
        internal static bool ModernPresent
        {
            get { try { return ModFlags.ModernWar; } catch (Exception) { return false; } }
        }

        /// <summary>
        /// 它的一种商品：国别现价 + 全国存量 + 国库（首都仓）实物。
        /// **不用元组**：本工程跑在 Unity 的老 Mono 上，`ValueTuple` 不保证在，用结构体最稳。
        /// </summary>
        internal struct ModernGood
        {
            /// <summary>它自己的商品 id（`InternationalTradeSystem.Goods` 里的字符串）。</summary>
            internal string Id;
            /// <summary>`NationalMarket.Quote(kingdom, good)`：国别现价（季度定价，未定价时是档位锚价）。</summary>
            internal float Price;
            /// <summary>`NationalMarket.Stock(kingdom, good)`：全国（含属地/关税同盟）实际持有量。</summary>
            internal long Stock;
            /// <summary>`TreasuryBudget.Stock(kingdom, good)`：**首都仓**里的实物量（它的"国库实物"就是这个）。</summary>
            internal int Treasury;
        }

        /// <summary>它的商品总数（列表封顶后用来显示"另 N 种未列出"）。</summary>
        internal static int LastGoodsTotal { get { return _modernTotal; } }

        /// <summary>
        /// 它的商品表：价格走 `NationalMarket.Quote`、全国存量走 `Stock`、国库实物走 `TreasuryBudget.Stock`。
        /// 返回 true = 商品表读到了（即使为空）：此时我们的 8 种特产一律不显示，避免又出现两套商品。
        /// 全零不算失败（开局没定价、仓库空都是正常状态）—— 这里的"读不到"只指类型/句柄拿不到。
        /// </summary>
        internal static bool TryGoods(Kingdom pKingdom, out List<ModernGood> pGoods)
        {
            pGoods = new List<ModernGood>();
            _modernTotal = 0;
            if (!ModernPresent) return false;
            if (pKingdom == null) { NoteModern("商品", "王国为空"); return false; }
            EnsureModern();
            if (_fModernGoods == null) { NoteModern("商品", "InternationalTradeSystem.Goods 读不到"); return false; }
            if (_mModernQuote == null && _mModernStock == null)
            {
                NoteModern("商品", "NationalMarket.Quote / Stock 读不到");
                return false;
            }
            try
            {
                object raw = _fModernGoods.GetValue(null);
                string[] ids = raw as string[];
                if (ids == null) { NoteModern("商品", "Goods 不是 string[]"); return false; }
                _modernTotal = ids.Length;
                for (int i = 0; i < ids.Length && pGoods.Count < MaxGoods; i++)
                {
                    string id = ids[i];
                    if (string.IsNullOrEmpty(id)) continue;
                    var row = new ModernGood();
                    row.Id = id;
                    // 逐项独立：某一种读炸了只丢这一种（它的 Quote 会碰 Kingdom.data 与季度缓存）
                    try
                    {
                        if (_mModernQuote != null)
                        {
                            object v = _mModernQuote.Invoke(null, new object[] { pKingdom, id });
                            if (v != null) row.Price = Convert.ToSingle(v);
                        }
                    }
                    catch (Exception) { }
                    try
                    {
                        if (_mModernStock != null)
                        {
                            object v = _mModernStock.Invoke(null, new object[] { pKingdom, id });
                            if (v != null) row.Stock = Convert.ToInt64(v);
                        }
                    }
                    catch (Exception) { }
                    try
                    {
                        if (_mModernTreasury != null)
                        {
                            object v = _mModernTreasury.Invoke(null, new object[] { pKingdom, id });
                            if (v != null) row.Treasury = Convert.ToInt32(v);
                        }
                    }
                    catch (Exception) { }
                    pGoods.Add(row);
                }
                return true;
            }
            catch (Exception)
            {
                NoteModern("商品", "商品表读取失败");
                return false;
            }
        }

        private static void EnsureModern()
        {
            if (_modernResolved) return;
            int now = Environment.TickCount;
            if (_modernNextAt != 0 && now - _modernNextAt < 0) return;
            _modernNextAt = now + RetryMs;
            try
            {
                Type tMarket = FindType(TTypeModernMarket, "NationalMarket", "early");
                Type tTrade = FindType(TTypeModernTrade, "InternationalTradeSystem", "early");
                Type tBudget = FindType(TTypeModernBudget, "TreasuryBudget", "early");

                if (tMarket != null)
                {
                    if (_mModernQuote == null)
                        _mModernQuote = tMarket.GetMethod("Quote", StaticAll, null,
                            new[] { typeof(Kingdom), typeof(string) }, null);
                    if (_mModernStock == null)
                        _mModernStock = tMarket.GetMethod("Stock", StaticAll, null,
                            new[] { typeof(Kingdom), typeof(string) }, null);
                }
                if (tBudget != null && _mModernTreasury == null)
                    _mModernTreasury = tBudget.GetMethod("Stock", StaticAll, null,
                        new[] { typeof(Kingdom), typeof(string) }, null);
                if (tTrade != null && _fModernGoods == null)
                    _fModernGoods = tTrade.GetField("Goods", StaticAll);

                _modernResolved = _fModernGoods != null && (_mModernQuote != null || _mModernStock != null);
            }
            catch (Exception) { _modernResolved = false; }
        }

        // ══════════════════════════════════════════════════════════════════
        // 春秋 AW3 · 军饷基数（只读；钱仍走我方 LedgerTransfer）
        // ══════════════════════════════════════════════════════════════════

        /// <summary>春秋是否在场：口径只认 <see cref="ModFlags.Aw3"/>。</summary>
        internal static bool Aw3Present
        {
            get { try { return ModFlags.Aw3; } catch (Exception) { return false; } }
        }

        /// <summary>
        /// 它的合成兵员配额（多场战争 / 多座城合并后的该国合计）。
        /// `Phase` 是**生命周期阶段**，不是系数：拿它乘兵额只会得到 0，所以两个数分开给。
        /// </summary>
        internal struct Aw3Wage
        {
            /// <summary>兵额基数合计（Σ 记录的 `Quota`，只算未结束的记录）。</summary>
            internal long Quota;
            /// <summary>已实编的合成兵合计（Σ `LiveSynthetic`）。</summary>
            internal long Live;
            /// <summary>主阶段序号（0 Mobilizing / 1 Active / 2 Demobilizing / 3 Complete）；-1 = 多期并存。</summary>
            internal int Phase;
            /// <summary>主阶段名（对方枚举名原样，或 "mixed"）。</summary>
            internal string PhaseName;
            /// <summary>参与合计的记录条数。</summary>
            internal int Records;
            /// <summary>配额算基准的人口快照合计（对方记录里的 `PopulationSnapshot`）。</summary>
            internal long PopulationSnapshot;
        }

        /// <summary>
        /// 该国的军饷基数：遍历 `SyntheticMobilizationLedgerService.Records` 里 `KingdomId` 命中的记录，
        /// 把 `Quota` / `LiveSynthetic` / `PopulationSnapshot` 合计，`Phase` 取多数档（并存时给 -1 + "mixed"）。
        /// 返回 false 的两种情况都**不是错误**：该国没有正在动员的仗（常态）、或它整个机制没开。
        ///
        /// 为什么必须读 private 的 `Records`：AW3 对这个账本只给了 `LiveSyntheticForCity(long)` 与
        /// `AvailableReplacement(warId, cityId)` 两个**按城/按战**的口，没有按国的出口；而军饷基数天生是国级的
        /// （`ArmyRegistry` 也按国管编成）。退而求其次的路有两条被否掉：
        ///   ① 用 `SyntheticMobilizationRules.Quota(pop, known, lawPercent)` 自己算 —— 那是**我们的**输入算出来
        ///      的数，不是它维护的配额，正好会再造一对"两套数"；
        ///   ② 解析 `GetDiagnostics()` 的字符串 —— 那是给人看的文本，改一个空格就断。
        /// 读私有表的最坏情况是拿不到（返回 false → UI 回退自算），不会写坏它的状态。
        /// </summary>
        internal static bool TryWageBasis(Kingdom pKingdom, out Aw3Wage pOut)
        {
            pOut = new Aw3Wage();
            pOut.Phase = -1;
            if (!Aw3Present) return false;
            if (pKingdom == null) { NoteAw3("军饷基数", "王国为空"); return false; }
            EnsureAw3();
            if (_fAw3Records == null)
            {
                NoteAw3("军饷基数", "SyntheticMobilizationLedgerService.Records 读不到");
                return false;
            }
            try
            {
                object raw = _fAw3Records.GetValue(null);
                IDictionary records = raw as IDictionary;
                if (records == null) { NoteAw3("军饷基数", "Records 不是字典"); return false; }

                long kid = pKingdom.id;
                long quota = 0L, live = 0L, pop = 0L;
                int count = 0;
                int[] phaseHit = new int[4];
                string[] phaseName = new string[4];

                foreach (DictionaryEntry de in records)
                {
                    object rec = de.Value;
                    if (rec == null) continue;
                    try
                    {
                        long owner = ToLong(ReadObj(rec, "KingdomId"));
                        if (owner != kid) continue;
                        int phase = (int)ToLong(ReadObj(rec, "Phase"));
                        if (phase < 0 || phase > 3) phase = 3;
                        if (phase == 3) continue;   // Complete：这仗已经结清，不再算进"正在动员的基数"
                        quota += ToLong(ReadObj(rec, "Quota"));
                        live += ToLong(ReadObj(rec, "LiveSynthetic"));
                        pop += ToLong(ReadObj(rec, "PopulationSnapshot"));
                        count++;
                        phaseHit[phase]++;
                        if (phaseName[phase] == null)
                        {
                            object pv = ReadObj(rec, "Phase");
                            phaseName[phase] = pv != null ? pv.ToString() : ("phase_" + phase);
                        }
                    }
                    catch (Exception) { }   // 单条坏记录只跳过它
                }

                if (count <= 0)
                {
                    NoteAw3("军饷基数", "该国没有未结束的合成动员记录（AW3 未为它记配额）");
                    return false;
                }

                int best = -1, bestHit = 0;
                for (int i = 0; i < phaseHit.Length; i++)
                {
                    if (phaseHit[i] > bestHit) { bestHit = phaseHit[i]; best = i; }
                }
                bool mixed = false;
                for (int i = 0; i < phaseHit.Length; i++)
                    if (i != best && phaseHit[i] > 0) mixed = true;

                pOut.Quota = quota;
                pOut.Live = live;
                pOut.PopulationSnapshot = pop;
                pOut.Records = count;
                pOut.Phase = mixed ? -1 : best;
                pOut.PhaseName = mixed ? "mixed" : (phaseName[best] != null ? phaseName[best] : ("phase_" + best));
                return true;
            }
            catch (Exception)
            {
                NoteAw3("军饷基数", "Records 遍历失败");
                return false;
            }
        }

        private static void EnsureAw3()
        {
            if (_aw3Resolved) return;
            int now = Environment.TickCount;
            if (_aw3NextAt != 0 && now - _aw3NextAt < 0) return;
            _aw3NextAt = now + RetryMs;
            try
            {
                Type t = FindType(TTypeAw3Service, "SyntheticMobilizationLedgerService", "ancientwarfare");
                if (t != null && _fAw3Records == null)
                    _fAw3Records = t.GetField("Records", StaticAll);
                _aw3Resolved = _fAw3Records != null;
            }
            catch (Exception) { _aw3Resolved = false; }
        }

        // ══════════════════════════════════════════════════════════════════
        // 反射脚手架（三家共用；与帝国盒子层同一套写法）
        // ══════════════════════════════════════════════════════════════════

        /// <summary>静态成员（含 internal：近代战争与 AW3 全是 internal，只给 Public 一个都读不到）。</summary>
        private const BindingFlags StaticAll =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;

        /// <summary>
        /// 类型解析：先按全名扫一遍已加载程序集，失败再按 simple name 扫一趟类型表。
        /// 为什么允许用中/长全名：这是**只读字符串匹配**，不 `Assembly.Load`、不 `Type.GetType(第三方)`，
        /// 门禁 `Test-DujYield` / `Test-CompatYield` 锁的就是那两条（会真的去加载对方的程序集）。
        /// </summary>
        /// <param name="pAsmToken">simple name 兜底时要求的程序集名子串（防止把别家的同名类型认成目标）。</param>
        private static Type FindType(string pFullName, string pSimpleName, string pAsmToken)
        {
            Assembly[] asms = null;
            try { asms = AppDomain.CurrentDomain.GetAssemblies(); }
            catch (Exception) { return null; }
            if (asms == null) return null;

            for (int i = 0; i < asms.Length; i++)
            {
                Assembly asm = asms[i];
                if (asm == null || asm.IsDynamic) continue;
                try
                {
                    Type t = asm.GetType(pFullName, false);
                    if (t != null) return t;
                }
                catch (Exception) { }
            }

            if (string.IsNullOrEmpty(pSimpleName)) return null;
            for (int i = 0; i < asms.Length; i++)
            {
                Assembly asm = asms[i];
                if (asm == null || asm.IsDynamic) continue;
                if (!AsmMatches(asm, pAsmToken)) continue;   // 同名类型只在该模组自己的程序集里认
                Type[] types = null;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch (Exception) { continue; }
                if (types == null) continue;
                for (int k = 0; k < types.Length; k++)
                {
                    Type t = types[k];
                    if (t == null) continue;
                    try { if (t.Name == pSimpleName) return t; }
                    catch (Exception) { }
                }
            }
            return null;
        }

        /// <summary>程序集名是否含指定子串（token 为空 = 不过滤）。读名失败按"不匹配"处理。</summary>
        private static bool AsmMatches(Assembly pAsm, string pToken)
        {
            if (string.IsNullOrEmpty(pToken)) return true;
            try
            {
                string name = pAsm.GetName().Name;
                return !string.IsNullOrEmpty(name)
                    && name.IndexOf(pToken, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>读字段（先公开，再非公开），读不到再读同名属性；都没有返回 null。</summary>
        private static object ReadObj(object pObj, string pName)
        {
            if (pObj == null || string.IsNullOrEmpty(pName)) return null;
            try
            {
                Type t = pObj.GetType();
                FieldInfo f = t.GetField(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(pObj);
                PropertyInfo p = t.GetProperty(pName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (p != null) return p.GetValue(pObj, null);
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>把反射拿到的数字（int/long/枚举）转成 long；null 或读炸一律 0。</summary>
        private static long ToLong(object pValue)
        {
            if (pValue == null) return 0L;
            try { return Convert.ToInt64(pValue); }
            catch (Exception) { return 0L; }
        }

        /// <summary>日志：同一原因只打一次（换因才再打）。前缀分家，实机 grep 一眼能分出是谁在报。</summary>
        private static void NoteDuj(string pWhat, string pWhy) { Note("[外交]", pWhat, pWhy); }
        private static void NoteModern(string pWhat, string pWhy) { Note("[近代]", pWhat, pWhy); }
        private static void NoteAw3(string pWhat, string pWhy) { Note("[AW3]", pWhat, pWhy); }

        private static void Note(string pTag, string pWhat, string pWhy)
        {
            try
            {
                if (string.IsNullOrEmpty(pWhy)) return;
                string key = pTag + pWhat;
                string prev;
                if (_lastWhy.TryGetValue(key, out prev) && prev == pWhy) return;
                _lastWhy[key] = pWhy;
                RuntimeLog.Log(pTag + " " + pWhat + " 读取失败，回退自算：" + pWhy);
            }
            catch (Exception) { }
        }

        /// <summary>会话/读档切换时重置解析状态（类型句柄可留，解析结论重来）。</summary>
        internal static void Reset()
        {
            _dujResolved = false; _dujNextAt = 0;
            _modernResolved = false; _modernNextAt = 0;
            _aw3Resolved = false; _aw3NextAt = 0;
            _lastWhy.Clear();
        }
    }
}
