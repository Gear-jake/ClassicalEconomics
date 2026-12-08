using System;
using UnityEngine;
using EconomyMod.Core.Treasury;
using EconomyMod.Models;

namespace EconomyMod.Core.Military
{
    /// <summary>
    /// 【2026-12-07 · 王国面板「军事」页】军队动员。
    ///
    /// 一句话：把本国平民**临时**编入军队，代价 = 一次性国库支出（募兵安家费）+ 动员期内**年度军饷上浮 30%**。
    ///
    /// 口径（用户定，不要自行改）：
    ///   · 只动**军队编制**，不动人口统计（不碰 getPopulationPeople 口径）—— 征兵只走原版
    ///     <c>City.makeWarrior</c>，不新增任何"人口"字段；
    ///   · 钱只走账本 API：一次性安家费 = <see cref="KingdomTreasury.Withdraw"/>（不足返回 0、不部分扣款）
    ///     + <see cref="LedgerTransfer.RecordSink"/> 记「钱真实流出流通」；年度上浮 = Kingdom → 军队统领
    ///     （Resident，军人代领，钱不蒸发）。失败一分不扣：先按「最多能征多少」预检，
    ///     实际没征到的人按人头**原额退回**（<see cref="KingdomTreasury.Deposit"/>）；
    ///   · 持续期用**游戏年**（默认 2 年），到期状态自动清空 ⇒ <see cref="SalaryMultiplier"/> 回到 1.0
    ///     （"军饷系数复原"）。**不强制解散**已经编入的人：那是玩家正在用的兵团，拆掉比"多发了点饷"更糟；
    ///   · 状态落盘在王国扩展数据 <see cref="SaveSchema.MilitaryMobilization"/>（"起始年;结束年;上浮已结年;征集数"），
    ///     读档后能恢复，也能在到期时把系数复原。
    ///
    /// 帧驱动：本类自带一个 0.5s 的心跳（<see cref="EnsureTicker"/>），由面板/下令时懒创建；
    /// 读档后第一次打开军事页（或下一次下令）会立刻补跑一次年界检查。
    /// </summary>
    internal static class ArmyMobilization
    {
        /// <summary>动员持续年数（游戏年）。</summary>
        internal const int DurationYears = 2;

        /// <summary>一次性募兵安家费（每人，金）。</summary>
        internal const int BountyPerHead = 6;

        /// <summary>军人年饷基数（每人每年，金）——"上浮 30%" 就是在这个基数上算，不改既有的城主秩禄。</summary>
        internal const int AnnualPayPerHead = 10;

        /// <summary>
        /// 动员期军饷**上浮比例**（= 倍率 − 1）。
        ///
        /// 【2026-12-08 · 并回 NML 模组设置】原先是 const 0.30f，现改为由
        /// <see cref="UnrestConfig.MobilizeSalaryMultiplier"/>（NML 高级设置 mobilize_salary_mult，默认 1.3 倍）派生：
        /// 设置面写「1.3 倍」比写「上浮 30%」更不容易被当成绝对金额。
        /// 1.0 倍 ⇒ 上浮 0（动员不再加钱）；配置读不到 ⇒ 回落原来的 30%。
        /// </summary>
        internal static float UpliftRate
        {
            get
            {
                try
                {
                    var c = UnrestConfig.Instance;
                    if (c == null) return 0.30f;
                    float mult = c.MobilizeSalaryMultiplier;
                    if (float.IsNaN(mult) || float.IsInfinity(mult)) return 0.30f;
                    if (mult <= 1f) return 0f;
                    return mult - 1f;
                }
                catch (System.Exception) { return 0.30f; }
            }
        }

        internal enum Result
        {
            Ok = 0,
            AlreadyActive,   // 已经在动员中
            NoTreasury,      // 金库未启用
            NothingToRaise,  // 没有可征的平民（各城都到上限了）
            Poor,            // 国库不够一次性支出（**一分未扣**）
            Failed,
        }

        /// <summary>动员状态（值类型；读一次解析一次，不常驻对象）。</summary>
        internal struct State
        {
            internal bool Present;
            internal int StartYear;
            internal int EndYear;
            internal int LastChargeYear;
            internal int Conscripts;

            /// <summary>按游戏年判断是否仍在动员期内。</summary>
            internal bool ActiveAt(int year)
            {
                return Present && StartYear > 0 && year > 0 && year <= EndYear;
            }
        }

        private static Ticker _ticker;
        private static bool _expireLogged;
        /// <summary>上一次做过年界维护的游戏年（0 = 还没跑过）。同一年重复进 Tick 直接返回：
        /// 本类要做的全是「每年一次」的事，按年去重能省掉 0.5s 一次的全王国防列表扫描。</summary>
        private static int _lastTickYear;

        // ===== 对外查询 =====

        internal static State Read(Kingdom k)
        {
            var s = new State();
            if (k == null || k.data == null) return s;
            try
            {
                string raw = string.Empty;
                k.data.get(SaveSchema.MilitaryMobilization, out raw);
                if (string.IsNullOrEmpty(raw)) return s;
                string[] parts = raw.Split(';');
                if (parts.Length < 4) return s;
                int start, end, last, count;
                if (!int.TryParse(parts[0], out start)) return s;
                if (!int.TryParse(parts[1], out end)) return s;
                if (!int.TryParse(parts[2], out last)) return s;
                if (!int.TryParse(parts[3], out count)) return s;
                s.Present = true;
                s.StartYear = start;
                s.EndYear = end;
                s.LastChargeYear = last;
                s.Conscripts = count;
            }
            catch (Exception) { }
            return s;
        }

        private static void Write(Kingdom k, State s)
        {
            if (k == null || k.data == null) return;
            try
            {
                string raw = s.Present
                    ? string.Join(";", new string[]
                      {
                          s.StartYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
                          s.EndYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
                          s.LastChargeYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
                          s.Conscripts.ToString(System.Globalization.CultureInfo.InvariantCulture),
                      })
                    : string.Empty;
                k.data.set(SaveSchema.MilitaryMobilization, raw);
            }
            catch (Exception) { }
        }

        /// <summary>是否在动员期内（动员中 <see cref="SalaryMultiplier"/> 返回 1.3，到期后回到 1.0）。</summary>
        internal static bool IsActive(Kingdom k)
        {
            var s = Read(k);
            return s.ActiveAt(YearNow());
        }

        /// <summary>动员期军饷系数（供任何军饷结算点读取；未动员恒 1.0）。</summary>
        internal static float SalaryMultiplier(Kingdom k)
        {
            try { return IsActive(k) ? 1f + UpliftRate : 1f; }
            catch (Exception) { return 1f; }
        }

        // ===== 主入口 =====

        /// <summary>发起动员：先按"最多能征多少"预检国库，再付款、再真征、再按实征人数退差额。</summary>
        internal static Result Start(Kingdom k, out int conscripts, out long spent, out int endYear)
        {
            conscripts = 0;
            spent = 0L;
            endYear = 0;
            if (k == null || k.data == null) return Result.Failed;
            try
            {
                int year = YearNow();
                if (year <= 0) return Result.Failed;
                var st = Read(k);
                if (st.ActiveAt(year)) { endYear = st.EndYear; return Result.AlreadyActive; }
                if (!LedgerTransfer.Ready) return Result.NoTreasury;

                int potential = CountConscriptable(k);
                if (potential <= 0) return Result.NothingToRaise;

                long need = (long)potential * BountyPerHead;
                if (KingdomTreasury.Get(k) < need) return Result.Poor;

                long paid = KingdomTreasury.Withdraw(k, need, FlowKind.Salary, "mobilize_bounty");
                if (paid < need)
                {
                    Refund(k, paid);
                    return Result.Failed;
                }
                // 审计的销毁侧在最后按**净支出**补记（见下），这里不记，避免把退回的那部分也记成流出

                int raised = 0;
                try { raised = ArmyCommands.ConscriptAll(k, out _); } catch (Exception) { raised = 0; }

                long refund = (long)Math.Max(0, potential - raised) * BountyPerHead;
                if (refund > 0L) Refund(k, refund);
                spent = need - refund;
                // 真正退出流通的是净支出：补记审计的销毁侧（只记审计，不再动钱包）
                if (spent > 0L) LedgerTransfer.RecordSink(k, spent, "mobilize_bounty");

                if (raised <= 0)
                {
                    // 一分没花出去（钱已全退），状态不写：面板会显示"没有可征的平民"
                    return Result.NothingToRaise;
                }

                var next = new State();
                next.Present = true;
                next.StartYear = year;
                next.EndYear = year + DurationYears - 1;
                next.LastChargeYear = year;
                next.Conscripts = raised;
                Write(k, next);
                endYear = next.EndYear;
                conscripts = raised;
                _expireLogged = false;
                EnsureTicker();
                try
                {
                    RuntimeLog.Log("[军事] 动员令 王国=" + GameHelpers.SafeKingdomName(k) + " 征集=" + raised
                        + " 实付安家费=" + spent + " 期限=" + year + "-" + next.EndYear);
                }
                catch (Exception) { }
                return Result.Ok;
            }
            catch (Exception e)
            {
                try { RuntimeLog.Error("[军事] 动员异常：" + e.Message); } catch (Exception) { }
                return Result.Failed;
            }
        }

        /// <summary>提前解除动员（清状态 ⇒ 军饷系数立刻复原；不拆已编入的兵团）。</summary>
        internal static void Cancel(Kingdom k)
        {
            try
            {
                if (k == null || k.data == null) return;
                var st = Read(k);
                if (!st.Present) return;
                Write(k, new State());
                try { RuntimeLog.Log("[军事] 动员提前解除 王国=" + GameHelpers.SafeKingdomName(k) + "（军饷系数复原）"); }
                catch (Exception) { }
            }
            catch (Exception) { }
        }

        // ===== 年界维护（心跳驱动）=====

        /// <summary>
        /// 每年一次的心跳：① 到期 ⇒ 清状态（系数复原）；② 未到期且本年还没结 ⇒ 收年度军饷上浮。
        /// 多个国家各自独立；整段不抛异常。
        /// </summary>
        internal static void Tick()
        {
            try
            {
                var world = World.world;
                if (world == null || world.kingdoms == null) return;
                int year = YearNow();
                if (year <= 0) return;
                if (year == _lastTickYear) return;   // 每年只做一次（见 _lastTickYear 注释）
                _lastTickYear = year;
                var list = world.kingdoms.list;
                if (list == null) return;
                for (int i = 0; i < list.Count; i++)
                {
                    var k = list[i];
                    if (k == null || k.data == null || k.isRekt()) continue;
                    var st = Read(k);
                    if (!st.Present) continue;

                    if (year > st.EndYear)
                    {
                        Write(k, new State());
                        if (!_expireLogged)
                        {
                            _expireLogged = true;
                            try { RuntimeLog.Log("[军事] 动员令到期：军饷系数复原（不强制解散已编入的兵团）"); }
                            catch (Exception) { }
                        }
                        continue;
                    }

                    if (year <= st.LastChargeYear) continue;
                    ChargeUplift(k, year);
                    st = Read(k);
                    st.LastChargeYear = year;
                    Write(k, st);
                }
            }
            catch (Exception) { }
        }

        /// <summary>收本年的 30% 上浮：按军团拆，统领代领（军人为收款人，钱不蒸发）。</summary>
        private static void ChargeUplift(Kingdom k, int year)
        {
            try
            {
                var world = World.world;
                if (world == null || world.armies == null) return;
                var armies = world.armies.list;
                if (armies == null) return;
                long total = 0L;
                for (int i = 0; i < armies.Count; i++)
                {
                    var army = armies[i];
                    if (army == null || army.isRekt()) continue;
                    Kingdom owner = null;
                    try { owner = army.getKingdom(); } catch (Exception) { owner = null; }
                    if (owner == null || !ReferenceEquals(owner, k)) continue;
                    Actor captain = null;
                    try { captain = army.getCaptain(); } catch (Exception) { captain = null; }
                    if (captain == null || !captain.isAlive()) continue;
                    int men = 0;
                    try { men = ArmyRegistry.StrengthOf(army); } catch (Exception) { men = 0; }
                    if (men <= 0) continue;
                    long amount = (long)Math.Ceiling(men * (double)AnnualPayPerHead * UpliftRate);
                    if (amount <= 0L) continue;
                    long paid = LedgerTransfer.Transfer(LedgerKind.Kingdom, k, LedgerKind.Resident, captain,
                        amount, FlowKind.Salary, "mobilize_pay");
                    total += paid;
                }
                if (total > 0L)
                {
                    try { RuntimeLog.Debug("[军事] 动员期军饷上浮 " + year + " 年：实付 " + total + " 金 王国=" + GameHelpers.SafeKingdomName(k)); }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        /// <summary>原额退回国库（Deposit 冲正）；类别沿用扣款那一类，让年账净额自洽。</summary>
        private static void Refund(Kingdom k, long amount)
        {
            if (amount <= 0L) return;
            try { KingdomTreasury.Deposit(k, amount, FlowKind.Salary, "mobilize_refund"); }
            catch (Exception) { }
        }

        // ===== 内部：可征人数（只读，只用来预检国库；与实际征兵同口径）=====

        private static int CountConscriptable(Kingdom k)
        {
            int total = 0;
            try
            {
                var cities = k.getCities();
                if (cities == null) return 0;
                foreach (var city in cities)
                {
                    if (city == null || city.isRekt()) continue;
                    int cap = 0, cur = 0;
                    try { cap = city.getMaxWarriors(); } catch (Exception) { cap = 0; }
                    if (cap <= 0) continue;   // 读不到上限 ⇒ 当"不可征"（同 ArmyCommands 的纪律）
                    try { cur = city.countWarriors(); } catch (Exception) { cur = 0; }
                    int room = cap - cur;
                    if (room <= 0) continue;
                    int n = 0;
                    try
                    {
                        var units = city.units;
                        if (units == null) continue;
                        for (int i = 0; i < units.Count && n < room; i++)
                        {
                            var a = units[i];
                            if (a == null || !a.isAlive()) continue;
                            try { if (!a.isAdult()) continue; } catch (Exception) { continue; }
                            bool warrior = false;
                            try { warrior = a.isWarrior(); } catch (Exception) { warrior = false; }
                            if (warrior) continue;
                            if (Trade.CaravanUnits.IsCaravan(a)) continue;
                            n++;
                        }
                    }
                    catch (Exception) { }
                    total += n;
                }
            }
            catch (Exception) { }
            return total;
        }

        // ===== 心跳 =====

        /// <summary>懒创建心跳（面板/下令时调用；重复调用无副作用）。</summary>
        internal static void EnsureTicker()
        {
            if (_ticker != null) return;
            try
            {
                var go = new GameObject("CeMilitaryTick");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _ticker = go.AddComponent<Ticker>();
            }
            catch (Exception) { }
        }

        /// <summary>0.5 秒心跳：跑动员年界维护 + 行军指令的滞回重发（两件事都只在有活干时才开销）。</summary>
        private sealed class Ticker : MonoBehaviour
        {
            private float _next;

            private void Update()
            {
                try
                {
                    float now = Time.unscaledTime;
                    if (now < _next) return;
                    _next = now + 0.5f;
                    if (Config.worldLoading) return;   // 读档/加载中不跑（此时读年份与王国列表都不稳）
                    Tick();
                    MarchOrders.Tick();
                }
                catch (Exception) { }
            }
        }

        private static int YearNow()
        {
            try { return Date.getCurrentYear(); } catch (Exception) { return -1; }
        }
    }
}
