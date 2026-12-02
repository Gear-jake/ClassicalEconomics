using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EconomyMod.Core.Compat;

namespace EconomyMod.Core
{
    /// <summary>
    /// 【2026-10-26 · 财政走势】把**外交大修**的十类钱流折叠成四条曲线，**每年每国采样一次**存进我们自己的历史。
    ///
    /// ## 为什么必须我们自己记
    /// 外交大修（Diplomacy Overhaul 0.11.0）的账本只存「今年 / 去年」两格（`Ledger.ThisYear` /
    /// `Ledger.LastYear`），**没有跨年历史**；而用户要的是一张能看走势的曲线（「点哪个国家就画哪个」
    /// 「固定四条线」）。所以曲线数据只能由我们在每个年界采样并落盘。
    ///
    /// ## 四条线的口径（净值；照用户 2026-10-26 拍板的映射，不要自己发明）
    /// 它的 `Ledger.Flow` 序号：0 Tax / 1 Tribute / 2 Reparations / 3 King / 4 Overlord /
    /// 5 Guard / 6 Arms / 7 Plots / 8 ReparationsPaid / 9 Works。
    /// <code>
    ///   税收        = Tax(0) - King(3)                                   // King 是 Tax 里归国王的那一份
    ///   贡赋与赔款  = Tribute(1) - Overlord(4) + Reparations(2) - ReparationsPaid(8)
    ///   军饷        = Guard(5) + Arms(6)
    ///   其它        = Plots(7) + Works(9)
    /// </code>
    /// 减项不能省：King 与 Overlord 都是**同一笔钱**的另一侧，不减就是重复计。
    ///
    /// ## 已核实的第三方源码事实（`第三方源码\外交大修\Code\`，2026-10-25 逐行读过）
    /// · `Economy/Ledger.cs:10-22` —— `Flow` 就是上面这十项、就是这个顺序（我的常量和它逐项对齐）；
    /// · `Economy/Ledger.cs:56-66` —— **`LastYear` 带 `Mathf.Max(0, v)` 钳制**，`ThisYear` 返回原值；
    ///   而各类 `Record(...)` 在调用点几乎全是**正数金额**（`Treasury.cs:71-72/262`、`Guard.cs:394`、
    ///   `Works.cs:330`、`PeaceTalks.cs:378/388`），唯一的负数来自 `Armory.cs:99` 的退械
    ///   ⇒ 我们**减** King/Overlord/ReparationsPaid 这些"另一侧"，方向与它记账的方向一致；
    /// · `Economy/Ledger.cs:50-60` —— 第一次 `CloseYear` 之前**没有去年那格**（`KeyClosed` 未置位），
    ///   直接读 `LastYear` 会拿到一整年 0 ⇒ 采样前必须先问 `HasLastYear`（见 `SampleYear`）；
    /// · `Core/Clock.cs:24-40` —— 它的年账在 `KingdomManager.update` postfix 按世界时间 60s/年跑，
    ///   顺序是 …Tribute → Treasury → **Ledger.CloseYear** → Armory → Buildings → Works ⇒
    ///   `LastYear` 是一本**完整**年账（含当年军饷），而 `Arms`/`Works` 落在下一年那格。
    ///
    /// ## 纪律
    /// · **只走 <see cref="DujMetrics.TryLedger"/>**（反射层，不可直连第三方类型、不 `Assembly.Load`）；
    /// · **每月/每帧都不采**：只挂在年度收尾钩子上，且用**年份**做幂等键（`_lastSampleYear`）；
    /// · 同一国同一年**绝不覆盖**（跨读档幂等：旧档里已有该年，重进游戏不会把历史改写）；
    /// · 逐国 fail-soft：它的账本还没就绪 ⇒ 这一国今年不记，**不写 0 冒充**；
    /// · 环形保留 <see cref="MaxYears"/> 年；每国一个存档键（<see cref="SaveSchema.FlowTrend"/>），写穿式，
    ///   不需要额外 Harmony：键就在 `kingdom.data` 里，随原版存档一起序列化。
    /// </summary>
    internal static class FlowTrendService
    {
        /// <summary>环形保留年数：120 年 × 约 20 字节 ≈ 2.4KB/国（够看趋势又不撑存档）。</summary>
        internal const int MaxYears = 120;

        // ── 它的 Ledger.Flow 序号（0.11.0 实测十类；改名/扩容 ⇒ 这里会先失败，不会静默错位）──
        private const int FlowTax = 0;
        private const int FlowTribute = 1;
        private const int FlowReparations = 2;
        private const int FlowKing = 3;
        private const int FlowOverlord = 4;
        private const int FlowGuard = 5;
        private const int FlowArms = 6;
        private const int FlowPlots = 7;
        private const int FlowReparationsPaid = 8;
        private const int FlowWorks = 9;

        /// <summary>一条采样：年份 + 四条**净值**。</summary>
        internal struct Sample
        {
            public int Year;
            public int Tax;       // Tax(0) - King(3)
            public int Tribute;   // Tribute(1) - Overlord(4) + Reparations(2) - ReparationsPaid(8)
            public int Army;      // Guard(5) + Arms(6)
            public int Other;     // Plots(7) + Works(9)

            /// <summary>
            /// 四条**一起**的和 = 全年净进账（窗首行「去年 M」用它）。
            /// ⚠️ `Army` / `Other` 是**支出**，而它的账本把支出也记成正数金额
            /// （`Guard.cs` 记 `paid`、`Armory.cs` 记 `Treasury.Take(...)`、`Works.cs` 记 `paid`，全是正数），
            /// 所以净额必须**减**这两条，否则「去年净额」会把花出去的钱当成收入加起来。
            /// 门禁 tools/Test-FlowTrend.ps1 断言这条减法（变异：改成全加 ⇒ 红）。
            /// </summary>
            public int Net { get { return Tax + Tribute - Army - Other; } }
        }

        // 每国一条历史（内存权威；落盘走每国的 SaveSchema.FlowTrend 键，采样后写穿）
        private static readonly Dictionary<long, List<Sample>> _byKingdom = new Dictionary<long, List<Sample>>(32);
        // 采样/序列化复用的 StringBuilder（每年几十国 × 一条，不为此分配）
        private static readonly StringBuilder _sb = new StringBuilder(4096);
        // 年份幂等键：一个游戏年**只采一次**（-1 = 本局还没采过）
        private static int _lastSampleYear = -1;
        private static int _sampled = 0;      // 诊断：上次采到几个国
        private static int _diagYear = -1;

        /// <summary>上次采样的年份（-1 = 本局还没采过）。</summary>
        internal static int LastSampleYear { get { return _lastSampleYear; } }

        /// <summary>上次采样成功记了多少个国家（诊断用）。</summary>
        internal static int LastSampleCount { get { return _sampled; } }

        /// <summary>用哪一格的账本：`false` = **去年**（`Ledger.LastYear`，一个**完整**年度）。</summary>
        private const bool UseLastYear = false;

        // ───────────────────────── 采样 ─────────────────────────

        /// <summary>
        /// 年度采样入口：由年度收尾钩子（<see cref="EconomyModMain.WriteCycleSnapshot"/>）调用，
        /// **一个游戏年只做一次**（年份幂等键），绝不每帧扫。
        /// </summary>
        internal static void SampleYear(int year)
        {
            try
            {
                if (year < 0) return;
                if (year == _lastSampleYear) return;    // 年份幂等：同年重复进入直接早退
                _lastSampleYear = year;
                _sampled = 0;
                _diagYear = year;

                List<Kingdom> kingdoms = GameHelpers.KingdomSnapshot();
                if (kingdoms == null || kingdoms.Count == 0) return;
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    Kingdom k = kingdoms[i];
                    if (k == null || k.data == null) continue;
                    // 【2026-10-25 · 已核实第三方源码】`Ledger.LastYear` 在第一次 `CloseYear` 之前**全是 0**
                    //   （`Code/Economy/Ledger.cs:50-60`：先看 `KeyClosed` 才写去年那格；`LastYear` 读不到时返回 0）。
                    //   不先问 `HasLastYear` 就会把「还没结过年账」记成一整年 0 ⇒ 曲线上多一个假的零点。
                    if (!Core.Compat.Capabilities.Ledger.TryReady(k)) continue;
                    Sample s;
                    // 逐国 fail-soft：它的账本还没就绪（或没有外交大修）⇒ 这一国今年不记，不写 0 冒充
                    if (!TryMap(k, out s)) continue;
                    // 【2026-10-25】读的是 `Ledger.LastYear`（一个**完整**年度）= **上一年**的账。
                    //   所以年份要记成 year-1，否则整条曲线相对真实财政年度平移一年
                    //   （玩家拿它和国库窗口「账簿」里的年份对不上）。
                    s.Year = year > 0 ? year - 1 : 0;
                    List<Sample> hist = History(k);
                    if (!Append(hist, s)) continue;      // 同一年已存在 ⇒ 不覆盖
                    WriteThrough(k, hist);               // 写穿到该国存档键
                    _sampled++;
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 把它的十类账本折叠成我们四条**净值**。任一类读不到 ⇒ false（调用方不记该年，不写 0）。
        /// </summary>
        internal static bool TryMap(Kingdom pKingdom, out Sample pSample)
        {
            pSample = new Sample();
            if (pKingdom == null) return false;
            // 0.11.0 才有 Works（第 10 类）；类别数不够 ⇒ 宁可这一国不画，也不按旧口径错位
            if (Core.Compat.Capabilities.Ledger.FlowCount < FlowWorks + 1) return false;

            int tax, tribute, reparations, king, overlord, guard, arms, plots, paid, works;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowTax, UseLastYear, out tax)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowTribute, UseLastYear, out tribute)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowReparations, UseLastYear, out reparations)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowKing, UseLastYear, out king)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowOverlord, UseLastYear, out overlord)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowGuard, UseLastYear, out guard)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowArms, UseLastYear, out arms)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowPlots, UseLastYear, out plots)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowReparationsPaid, UseLastYear, out paid)) return false;
            if (!Core.Compat.Capabilities.Ledger.TryFlow(pKingdom, FlowWorks, UseLastYear, out works)) return false;

            // 四条净值（减项见文件头映射表；不要自己发明新公式）
            pSample.Tax = tax - king;
            pSample.Tribute = tribute - overlord + reparations - paid;
            pSample.Army = guard + arms;
            pSample.Other = plots + works;
            return true;
        }

        // ───────────────────────── 历史存取 ─────────────────────────

        /// <summary>该国的历史（懒加载：内存没有就从它的存档键读回来）。</summary>
        private static List<Sample> History(Kingdom pKingdom)
        {
            long kid = pKingdom.data.id;
            List<Sample> list;
            if (_byKingdom.TryGetValue(kid, out list) && list != null) return list;
            list = new List<Sample>(MaxYears);
            string raw = null;
            try { pKingdom.data.get(SaveSchema.FlowTrend, out raw); } catch (Exception) { }
            Parse(raw, list);
            _byKingdom[kid] = list;
            return list;
        }

        /// <summary>追加一条（同一年已存在则**不覆盖**；超出环形上限丢掉最老的）。返回是否真的追加了。</summary>
        private static bool Append(List<Sample> pHist, Sample pSample)
        {
            if (pHist == null) return false;
            if (pHist.Count > 0 && pHist[pHist.Count - 1].Year >= pSample.Year) return false;
            pHist.Add(pSample);
            if (pHist.Count > MaxYears) pHist.RemoveRange(0, pHist.Count - MaxYears);
            return true;
        }

        /// <summary>写穿到该国存档键（键定义在 SaveSchema；调用点不许出现 rb_ 字面量）。</summary>
        private static void WriteThrough(Kingdom pKingdom, List<Sample> pHist)
        {
            try
            {
                if (pKingdom == null || pKingdom.data == null || pHist == null) return;
                pKingdom.data.set(SaveSchema.FlowTrend, Serialize(pHist));
            }
            catch (Exception) { }
        }

        /// <summary>紧凑序列化：`年:税,贡,饷,它;年:...`（分隔符全 ASCII，跨语言存档无歧义）。</summary>
        internal static string Serialize(List<Sample> pHist)
        {
            _sb.Length = 0;
            if (pHist == null) return string.Empty;
            for (int i = 0; i < pHist.Count; i++)
            {
                Sample s = pHist[i];
                if (_sb.Length > 0) _sb.Append(';');
                _sb.Append(s.Year.ToString(CultureInfo.InvariantCulture)).Append(':')
                   .Append(s.Tax.ToString(CultureInfo.InvariantCulture)).Append(',')
                   .Append(s.Tribute.ToString(CultureInfo.InvariantCulture)).Append(',')
                   .Append(s.Army.ToString(CultureInfo.InvariantCulture)).Append(',')
                   .Append(s.Other.ToString(CultureInfo.InvariantCulture));
            }
            return _sb.ToString();
        }

        /// <summary>反序列化（坏条目逐条跳过，绝不抛）。</summary>
        internal static void Parse(string pRaw, List<Sample> into)
        {
            if (into == null || string.IsNullOrEmpty(pRaw)) return;
            try
            {
                string[] chunks = pRaw.Split(';');
                for (int i = 0; i < chunks.Length; i++)
                {
                    string chunk = chunks[i];
                    if (string.IsNullOrEmpty(chunk)) continue;
                    int colon = chunk.IndexOf(':');
                    if (colon <= 0 || colon >= chunk.Length - 1) continue;
                    int year;
                    if (!int.TryParse(chunk.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out year)) continue;
                    string[] parts = chunk.Substring(colon + 1).Split(',');
                    if (parts.Length < 4) continue;
                    Sample s = new Sample();
                    s.Year = year;
                    if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Tax)) continue;
                    if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Tribute)) continue;
                    if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Army)) continue;
                    if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out s.Other)) continue;
                    Append(into, s);
                }
            }
            catch (Exception) { }
        }

        /// <summary>只读拷贝该国历史（UI 用；最多 <see cref="MaxYears"/> 条）。拿不到 ⇒ false。</summary>
        internal static bool TryHistory(Kingdom pKingdom, List<Sample> into)
        {
            if (pKingdom == null || pKingdom.data == null || into == null) return false;
            try
            {
                into.Clear();
                List<Sample> hist = History(pKingdom);
                if (hist == null || hist.Count == 0) return false;
                into.AddRange(hist);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 四条曲线的数组（给 <see cref="UI.ChartMeshGraphic"/>）：
        /// `into[0..3]` 依次是 税收 / 贡赋与赔款 / 军饷 / 其它，长度 = 年数；
        /// `pLastNet` = 最后一年的四条净额之和（窗首行「去年 M」直接用它的数，不再另算一套）。
        /// 历史不足 2 年 ⇒ false（画不出线，调用方显示提示）。
        /// </summary>
        /// <summary>【2026-10-26】X 轴刻度用：取该国历史的首尾年份（历史不足 2 条返回 false）。
        /// 只回区间不回整条，避免给 UI 分配数组。</summary>
        internal static bool TryYearRange(Kingdom pKingdom, out int pFirst, out int pLast)
        {
            pFirst = 0;
            pLast = 0;
            if (pKingdom == null) return false;
            try
            {
                List<Sample> hist = History(pKingdom);
                if (hist == null || hist.Count < 2) return false;
                pFirst = hist[0].Year;
                pLast = hist[hist.Count - 1].Year;
                return pLast > pFirst;
            }
            catch (Exception) { return false; }
        }
        internal static bool TrySeries(Kingdom pKingdom, float[][] into, out int pYears, out int pLastNet)
        {
            pYears = 0;
            pLastNet = 0;
            if (into == null || into.Length < 4 || pKingdom == null) return false;
            try
            {
                List<Sample> hist = History(pKingdom);
                if (hist == null || hist.Count < 2) return false;
                int n = hist.Count;
                // 每次给**正好 n 个点**的新数组：复用旧数组会把上一国的尾巴留在曲线上
                for (int s = 0; s < 4; s++) into[s] = new float[n];
                for (int i = 0; i < n; i++)
                {
                    Sample sm = hist[i];
                    into[0][i] = sm.Tax;
                    into[1][i] = sm.Tribute;
                    into[2][i] = sm.Army;
                    into[3][i] = sm.Other;
                }
                pLastNet = hist[n - 1].Net;
                pYears = n;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>诊断一行（排障用：不猜"为什么没线"）。</summary>
        internal static string Describe()
        {
            return "年=" + _diagYear + " 上次采到国=" + _sampled + " 缓存国=" + _byKingdom.Count
                 + " 账本=" + (Core.Compat.Capabilities.Ledger.FlowCount > 0 ? ("OK(" + Core.Compat.Capabilities.Ledger.FlowCount + " 类)") : "缺");
        }

        /// <summary>世界切换 / 读档：清掉对旧世界的全部引用（历史从各自存档键懒加载回来）。</summary>
        public static void ClearWorldReferences()
        {
            _byKingdom.Clear();
            _lastSampleYear = -1;
            _sampled = 0;
            _diagYear = -1;
            _sb.Length = 0;
        }
    }
}
