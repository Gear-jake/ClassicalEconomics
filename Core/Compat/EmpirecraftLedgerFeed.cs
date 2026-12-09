using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using EconomyMod.Core.Treasury;
using UnityEngine;

namespace EconomyMod.Core.Compat
{
    /// <summary>
    /// 【2026-12-10 · 帝盒账本回灌】把本模组年度国库收支按**语义**喂回帝国盒子的月度账本
    /// （<c>TreasurySystem.Record(Kingdom, long, TreasuryCategory)</c>，修为逐行核过：
    /// `Mods/EMPIRECRAFT(帝国盒子)/Scripts/GeneralSystems/TreasurySystem.cs:126`，public static）。
    ///
    /// 为什么必须回灌（根因，侦察已确认）：
    ///   帝盒的 <c>TreasuryData.periods</c> 只在 <c>KingdomExtension.AddMoney/SubMoney</c>、
    ///   <c>CityExtension.AddMoney/SubMoney</c> 里被喂账（KingdomExtension.cs:2061/2069）。
    ///   我们在 <c>Core/Patches/PatchTaxFlow.cs</c> 把征税接管了（让位规则反过来：帝盒在场时我们仍接管税收），
    ///   于是它的 <c>AddMoney</c> 不再被调用 ⇒ periods 恒空 ⇒ <c>TreasuryRules.Report</c> 在
    ///   <c>data.started &lt; 0</c>（TreasuryRules.cs:167 一带）处合法早退 ⇒ 面板读到的 income / months 恒 0。
    ///   **净收入 0 是我们自己让位方式造成的，不是帝盒没数据。**
    ///
    /// 纪律（不可破）：
    ///   ① 只写它的**分类账**，不动它的钱：<c>Record</c> 内部只碰 <c>TreasuryData.periods</c>
    ///     （以及 <c>cached_essential_expense</c> 置 -1），**不改** <c>KingdomExtension.Money</c>；
    ///     绝不调用 AddMoney/SubMoney（那才是动钱）。
    ///   ② 不碰帝盒的结算逻辑：我们只在年界前补账，让它自己的 Report/MonthlyFlows/面板照旧读它自己的账。
    ///   ③ 外部类型全反射 + 逐项 try/catch，任一步失败只降级成一行日志。
    ///   ④ 幂等：同一年只喂一次（<see cref="FeedYear"/> 内置年戳）。
    ///
    /// 数据源：<see cref="MoneyFlow.Aggregate"/>（我方年度流水按 <c>FlowKind</c> 分桶）。
    /// 为什么用它而不是 NationEngine.LastIncome/LastExpense：后者只有一个总闸，分不出税/军费/商队，
    /// 也就映射不到 <c>TreasuryCategory</c>；而 MoneyFlow 的每个 FlowKind 都带明确语义。
    /// 另一个关键性质：只有走**我方账本**（KingdomTreasury / CityTreasury / LedgerTransfer）的钱才进 MoneyFlow，
    /// 走兼容桥直接进帝盒国库的钱（NationEngine.AddTreasury 的 External 分支）**不进** ——
    /// 于是「回灌」天然只补我们接管的那部分，不会与帝盒自己已经记过的账重复计算。
    ///
    /// 来源标记：帝盒的 <c>Record</c> **没有 reason 参数**（签名只有 Kingdom / change / category），
    /// 所以 <c>ce:</c> 前缀落不进它的账本，只能落在**我们这一侧的年度日志**里
    /// （形如 <c>[帝盒] 已喂账 7 笔（收入 … / 支出 …），账本 months=8 · ce:ResidentTax=… Military=…</c>）。
    /// 这是签名决定的硬限制，不是省事。
    /// </summary>
    internal static class EmpirecraftLedgerFeed
    {
        /// <summary>帝盒财政系统类型全名（TreasurySystem.cs 的命名空间）。</summary>
        private const string TypeTreasurySystem = "EmpireCraft.Scripts.GeneralSystems.TreasurySystem";

        /// <summary>帝盒收支科目枚举全名（TreasuryRules.cs:8-31，36 个值）。</summary>
        private const string TypeTreasuryCategory = "EmpireCraft.Scripts.GeneralSystems.TreasuryCategory";

        private static bool _resolved;          // 类型/成员已定位（命中即永久缓存）
        private static float _nextResolveAt;    // 定位失败的重试节流（秒）：我们可能先于帝盒加载
        private static Type _catType;           // TreasuryCategory
        private static MethodInfo _mRecord;     // Record(Kingdom, long, TreasuryCategory)
        private static MethodInfo _mEnabled;    // Enabled(Kingdom)（可缺；缺了靠 Record 内部自己那道闸）
        private static string _diag = "未探测";  // 最近一次定位结论（诊断用）
        private static string _lastDiag = "";    // 已报过的不可用原因（同因不重复报）

        private static object _lastWorld;       // 换局检测：世界对象变了就把年戳清掉
        private static int _fedYear = int.MinValue;

        /// <summary>科目枚举值缓存（名字 → 装箱的枚举值），一次反射、永久复用。</summary>
        private static readonly Dictionary<string, object> _catCache = new Dictionary<string, object>(8);

        // ── 语义映射表（**语义最接近，不是帝盒原生口径**）────────────────────────────
        // 说明：帝盒自己的记账点是它的收税/发饷/贸易管道，分类是那套管道的语义；
        // 我们这边的 FlowKind 只有 12 类，所以只能「取最接近的科目」，不声称等价。
        // 收入侧：
        //   Tax           → ResidentTax     （我方税负/居民税，与帝盒居民税同义）
        //   Tribute       → Tribute         （进贡，同义）
        //   Inheritance   → RecoveredFunds  （遗产充公/没收所得，帝盒归「追回款」）
        //   Trade         → PublicTrade     （贸易所得，帝盒的「公营贸易」）
        //                    注意：MoneyFlow 把 SeaTrade 也计进 TradeIn，此处不重复列一次
        //   Specialty     → PublicEnterprise（特产专营 = 公营企业收益）
        //   Debt(入)      → Borrowing       （国债发行所得）
        //   Monopoly      → PublicEnterprise（专营令改道的那一份）
        //   RoyalVenture  → PublicEnterprise（王室专营/皇店）
        // 支出侧：
        //   Salary        → Military        （我方 Salary 桶=国库流出，主要是军饷与城主工资）
        //   PrivyPurse    → Palace          （国王内帑 = 宫廷开支）
        //   Consumption   → Administration  （行政/机构运转支出）
        //   Debt(出)      → DebtInterest    （付息）
        private static readonly FlowKind[] InKinds = {
            FlowKind.Tax, FlowKind.Tribute, FlowKind.Inheritance, FlowKind.Trade,
            FlowKind.Specialty, FlowKind.Debt, FlowKind.Monopoly, FlowKind.RoyalVenture };
        private static readonly string[] InCats = {
            "ResidentTax", "Tribute", "RecoveredFunds", "PublicTrade",
            "PublicEnterprise", "Borrowing", "PublicEnterprise", "PublicEnterprise" };

        private static readonly FlowKind[] OutKinds = {
            FlowKind.Salary, FlowKind.PrivyPurse, FlowKind.Consumption, FlowKind.Debt };
        private static readonly string[] OutCats = {
            "Military", "Palace", "Administration", "DebtInterest" };

        /// <summary>回灌是否可用（帝盒在场 + Record 已定位）。UI 侧据此决定标「（帝盒）」还是「（本模组）」，只读。</summary>
        internal static bool Available
        {
            get
            {
                try { return ModFlags.Empirecraft && Resolve(); }
                catch (Exception) { return false; }
            }
        }

        /// <summary>最近一次定位结论（面板/日志诊断用）。</summary>
        internal static string Diag { get { return _diag; } }

        /// <summary>
        /// 年度回灌入口。由 <see cref="AnnualEconomy.RunYearFinish"/> 在
        /// <c>MoneyFlow.OnYearBoundary()</c> **之前**调用（那时本年流水还在，年界一滚就没了）。
        /// 整个方法不抛：任何异常都收敛成一行日志，绝不影响年度结算。
        /// </summary>
        internal static void FeedYear(int pYear)
        {
            try
            {
                var cfg = Models.UnrestConfig.Instance;
                if (cfg == null || !cfg.FeedEmpirecraftLedger) return;   // 开关：关掉 = 回到「不喂」的旧行为
                if (!ModFlags.Empirecraft) return;                       // 帝盒不在场，无需喂也无人可喂

                ResetIfNewWorld();
                if (!Resolve()) { Unavailable(); return; }

                var world = World.world;
                if (world == null || world.kingdoms == null) return;
                var list = world.kingdoms.list;
                if (list == null || list.Count == 0) return;

                if (_fedYear == pYear) return;   // 幂等：同一年只喂一次
                _fedYear = pYear;

                long sumIn = 0L;
                long sumOut = 0L;
                int entries = 0;
                int months = 0;
                string monthsKeeper = "";
                var detail = new Dictionary<string, long>(8);

                for (int i = 0; i < list.Count; i++)
                {
                    Kingdom k = null;
                    try { k = list[i]; } catch (Exception) { continue; }
                    if (k == null || k.data == null) continue;
                    if (!EnabledOf(k)) continue;   // 帝盒自己那道闸：账本没启用就别往里写

                    KingdomFlowYear agg;
                    try { agg = MoneyFlow.Aggregate(k); } catch (Exception) { continue; }
                    if (agg.EntryCount == 0) continue;   // 本年该国没有走我方账本的流水

                    int n = FeedOne(k, agg, ref sumIn, ref sumOut, detail);
                    if (n <= 0) continue;
                    entries += n;

                    // 用帝盒自己的报表确认月份窗口（顺带把它的原始值打进 runtime.log，实机可对账）
                    long ri, re;
                    int rm;
                    if (EmpirecraftDisplay.TryTreasuryReport(k, out ri, out re, out rm, null, null))
                    {
                        if (rm > months) { months = rm; monthsKeeper = SafeName(k); }
                    }
                }

                if (entries <= 0) return;   // 本年无料可喂：一行都不打，免得每年刷噪音

                var sb = new StringBuilder(96);
                sb.Append("[帝盒] 已喂账 ").Append(entries)
                  .Append(" 笔（收入 ").Append(sumIn)
                  .Append(" / 支出 ").Append(sumOut)
                  .Append("），账本 months=").Append(months);
                if (monthsKeeper.Length > 0) sb.Append("（").Append(monthsKeeper).Append("）");
                AppendDetail(sb, detail);
                Report(sb.ToString());
            }
            catch (Exception e)
            {
                try { Report("[帝盒] 喂账异常（已跳过，不影响年度结算）：" + e.GetType().Name); } catch (Exception) { }
            }
        }

        /// <summary>逐科目喂一个国家；返回成功写入的条数。</summary>
        private static int FeedOne(Kingdom pKing, KingdomFlowYear pAgg, ref long pSumIn, ref long pSumOut,
            Dictionary<string, long> pDetail)
        {
            int n = 0;
            for (int i = 0; i < InKinds.Length; i++)
            {
                long amount = InAmount(pAgg, InKinds[i]);
                if (amount <= 0L) continue;
                if (!Post(pKing, amount, InCats[i])) continue;
                pSumIn += amount;
                n++;
                Tag(pDetail, InCats[i], amount);
            }
            for (int i = 0; i < OutKinds.Length; i++)
            {
                long amount = OutAmount(pAgg, OutKinds[i]);
                if (amount <= 0L) continue;
                if (!Post(pKing, -amount, OutCats[i])) continue;
                pSumOut += amount;
                n++;
                Tag(pDetail, OutCats[i], -amount);
            }
            return n;
        }

        /// <summary>把一笔（正=收入 / 负=支出）写进帝盒的分类账。失败静默返回 false。</summary>
        private static bool Post(Kingdom pKing, long pChange, string pCategory)
        {
            if (pChange == 0L) return false;
            object cat = Category(pCategory);
            if (cat == null) return false;
            try
            {
                _mRecord.Invoke(null, new object[] { pKing, pChange, cat });
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>按名字取科目枚举值（反射一次后缓存）。帝盒改版删了某个科目 ⇒ 该项跳过，其它照旧。</summary>
        private static object Category(string pName)
        {
            object cached;
            if (_catCache.TryGetValue(pName, out cached)) return cached;
            if (_catType == null) return null;
            try
            {
                object v = Enum.Parse(_catType, pName);
                _catCache[pName] = v;
                return v;
            }
            catch (Exception) { return null; }
        }

        /// <summary>本年流入按 FlowKind 取值（TradeIn 同时含 SeaTrade，故 SeaTrade 不另列）。</summary>
        private static long InAmount(KingdomFlowYear pAgg, FlowKind pKind)
        {
            switch (pKind)
            {
                case FlowKind.Tax: return pAgg.TaxIn;
                case FlowKind.Tribute: return pAgg.TributeIn;
                case FlowKind.Inheritance: return pAgg.InheritanceIn;
                case FlowKind.Trade: return pAgg.TradeIn;
                case FlowKind.Specialty: return pAgg.SpecialtyIn;
                case FlowKind.Debt: return pAgg.DebtIn;
                case FlowKind.Monopoly: return pAgg.MonopolyIn;
                case FlowKind.RoyalVenture: return pAgg.RoyalIn;
            }
            return 0L;
        }

        /// <summary>本年流出按 FlowKind 取值。</summary>
        private static long OutAmount(KingdomFlowYear pAgg, FlowKind pKind)
        {
            switch (pKind)
            {
                case FlowKind.Salary: return pAgg.SalaryOut;
                case FlowKind.PrivyPurse: return pAgg.PrivyPurseOut;
                case FlowKind.Consumption: return pAgg.ConsumptionOut;
                case FlowKind.Debt: return pAgg.DebtOut;
            }
            return 0L;
        }

        /// <summary>帝盒 <c>Enabled(Kingdom)</c>：账本没启用（灭世 / 荒原 / 近代战争托管）时不喂。缺该方法时放行（Record 内部还有一道）。</summary>
        private static bool EnabledOf(Kingdom pKing)
        {
            if (_mEnabled == null) return true;
            try
            {
                object v = _mEnabled.Invoke(null, new object[] { pKing });
                if (v == null || v.GetType() != typeof(bool)) return true;
                return (bool)v;
            }
            catch (Exception) { return true; }   // 调用失败时交给 Record 自己判，不因为探测失败就不记账
        }

        /// <summary>定位帝盒的 TreasurySystem / TreasuryCategory / Record / Enabled。失败按 2 秒节流重试（不永久缓存）。</summary>
        private static bool Resolve()
        {
            if (_resolved) return true;
            try
            {
                float now = Time.unscaledTime;
                if (now < _nextResolveAt) return false;
                _nextResolveAt = now + 2f;

                Type ts = FindType(TypeTreasurySystem, "TreasurySystem");
                if (ts == null) { _diag = "找不到 " + TypeTreasurySystem; return false; }
                Type cat = FindType(TypeTreasuryCategory, "TreasuryCategory");
                if (cat == null) { _diag = "找不到 " + TypeTreasuryCategory; return false; }

                if (_mRecord == null)
                {
                    try
                    {
                        _mRecord = ts.GetMethod("Record", BindingFlags.Public | BindingFlags.Static,
                            null, new[] { typeof(Kingdom), typeof(long), cat }, null);
                    }
                    catch (Exception) { _mRecord = null; }
                }
                if (_mRecord == null)
                {
                    _diag = "找不到 TreasurySystem.Record(Kingdom,long,TreasuryCategory)（帝盒改版）";
                    return false;
                }

                if (_mEnabled == null)
                {
                    try
                    {
                        _mEnabled = ts.GetMethod("Enabled", BindingFlags.Public | BindingFlags.Static,
                            null, new[] { typeof(Kingdom) }, null);
                    }
                    catch (Exception) { _mEnabled = null; }
                }

                _catType = cat;
                _catCache.Clear();
                _resolved = true;
                _diag = "OK";
                return true;
            }
            catch (Exception e)
            {
                _diag = "定位异常（" + e.Message + "）";
                return false;
            }
        }

        /// <summary>换局 / 新地图：清年戳，让新世界的第一年能重新喂。</summary>
        private static void ResetIfNewWorld()
        {
            try
            {
                object w = World.world;
                if (!ReferenceEquals(w, _lastWorld))
                {
                    _lastWorld = w;
                    _fedYear = int.MinValue;
                }
            }
            catch (Exception) { }
        }

        /// <summary>按全名找类型（只遍历已加载程序集，不 Load、不抛）；找不到再按简单名扫一遍。</summary>
        private static Type FindType(string pFullName, string pSimpleName)
        {
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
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
                // 兜底：帝盒改过命名空间/拼写时仍能命中（只看类型名，不扫成员）
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (asm == null || asm.IsDynamic) continue;
                    Type[] all;
                    try { all = asm.GetTypes(); } catch (Exception) { continue; }
                    for (int j = 0; j < all.Length; j++)
                    {
                        Type t = all[j];
                        if (t != null && t.Name == pSimpleName) return t;
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>把科目合计并进诊断字典（同名科目跨金库合并）。</summary>
        private static void Tag(Dictionary<string, long> pDetail, string pCategory, long pSigned)
        {
            long old;
            pDetail.TryGetValue(pCategory, out old);
            pDetail[pCategory] = old + pSigned;
        }

        /// <summary>把科目明细拼成 <c>ce:科目=金额 科目=金额</c>（按绝对额降序，最多 8 项）。</summary>
        private static void AppendDetail(StringBuilder pSb, Dictionary<string, long> pDetail)
        {
            if (pDetail == null || pDetail.Count == 0) return;
            var items = new List<KeyValuePair<string, long>>(pDetail);
            items.Sort(delegate (KeyValuePair<string, long> a, KeyValuePair<string, long> b)
            {
                long aa = a.Value < 0L ? -a.Value : a.Value;
                long bb = b.Value < 0L ? -b.Value : b.Value;
                return bb.CompareTo(aa);
            });
            pSb.Append(" · ce:");
            int shown = 0;
            for (int i = 0; i < items.Count && shown < 8; i++)
            {
                if (shown > 0) pSb.Append(' ');
                pSb.Append(items[i].Key).Append('=').Append(items[i].Value);
                shown++;
            }
        }

        /// <summary>国家名安全读取（Kingdom.name 可能为空）。</summary>
        private static string SafeName(Kingdom pKing)
        {
            try
            {
                if (pKing == null) return "";
                string n = pKing.name;
                if (!string.IsNullOrEmpty(n)) return n;
                return pKing.data != null ? (pKing.data.name ?? "") : "";
            }
            catch (Exception) { return ""; }
        }

        /// <summary>不可用只在**原因变化时**报一次（每年重复提醒没有信息量）。</summary>
        private static void Unavailable()
        {
            string key = _diag == null ? "未知" : _diag;
            if (key == _lastDiag) return;
            _lastDiag = key;
            Report("[帝盒] 账本喂账不可用，净收入回退本模组口径 · " + key);
        }

        /// <summary>同一条结论同时写 runtime.log 与 Unity 日志（验收读前者，其它兼容 hook 走后者）。</summary>
        private static void Report(string pLine)
        {
            try { RuntimeLog.Log(pLine); } catch (Exception) { }
            try { Debug.Log(pLine); } catch (Exception) { }
        }
    }
}
