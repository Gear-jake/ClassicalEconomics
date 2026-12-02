using UnityEngine;

namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【Wave5 · 接缝冻结】三层钱包的账户类别。
    /// 个人钱包 = 原版 <c>Actor.money</c>；城市金库 = 城市 <c>gold</c> 资源；王国金库 = <c>rb_king_treasury</c>。
    /// <see cref="External"/> 是原版"造钱/销钱"口：当付款方 = 铸币，当收款方 = 销毁（原版整体语义）。
    /// </summary>
    internal enum LedgerAccount
    {
        External = 0,
        Kingdom = 1,
        City = 2,
        Actor = 3,
    }

    /// <summary>【Wave5 · 接缝冻结】交接文档约定的账户类别（Transfer 的 from/to 参数）。</summary>
    internal enum LedgerKind
    {
        Resident = 0,
        City = 1,
        Kingdom = 2,
        Player = 3,
    }

    /// <summary>
    /// 【Wave5 · 接缝冻结】一个过账端点（三层钱包之一，或外部）。
    /// 值类型：过账路径零分配；<see cref="IsBound"/> 为假表示端点指向空的实体（过账直接拒绝，绝不半途写入）。
    /// </summary>
    internal struct LedgerRef
    {
        internal LedgerAccount Kind;
        internal Kingdom KingdomRef;
        internal City CityRef;
        internal Actor ActorRef;

        internal static LedgerRef Of(Kingdom k)
        {
            LedgerRef r = new LedgerRef();
            r.Kind = LedgerAccount.Kingdom;
            r.KingdomRef = k;
            return r;
        }

        internal static LedgerRef Of(City c)
        {
            LedgerRef r = new LedgerRef();
            r.Kind = LedgerAccount.City;
            r.CityRef = c;
            return r;
        }

        internal static LedgerRef Of(Actor a)
        {
            LedgerRef r = new LedgerRef();
            r.Kind = LedgerAccount.Actor;
            r.ActorRef = a;
            return r;
        }

        /// <summary>外部端点：付款方 = 铸币（钱从无到有），收款方 = 销毁（钱就此消失）。</summary>
        internal static LedgerRef Outside
        {
            get { return new LedgerRef(); }
        }

        /// <summary>端点是否绑定到一个真实存在的钱包（外部端点恒为真）。</summary>
        internal bool IsBound
        {
            get
            {
                switch (Kind)
                {
                    case LedgerAccount.Kingdom: return KingdomRef != null;
                    case LedgerAccount.City: return CityRef != null;
                    case LedgerAccount.Actor: return ActorRef != null;
                    case LedgerAccount.External: return true;
                    default: return false;
                }
            }
        }
    }

    /// <summary>
    /// 【Wave5 · 接缝冻结】点对点过账的唯一入口（五条线共用，**接缝的核心**）。
    ///
    /// 为什么要它：既有两层金库封装（<see cref="KingdomTreasury"/> / <see cref="CityTreasury"/>）
    /// 各自是"单侧"API —— 一次跨钱包转移要手写"先 Withdraw 再 Deposit + 处理缺口"，
    /// 五条线各写一遍就一定会有人在某处漏掉缺口处理 ⇒ 钱静默蒸发或凭空多出。
    /// 本类把这件事收成**一个**调用，守恒由构造保证：
    ///
    ///   1. **两腿都用"前后差值"计量**（原版仓库有上限、可能只收下一部分）——
    ///      记的钱永远等于真正动过的钱；
    ///   2. **收款端装不下的部分退回付款端**（<see cref="AnnualShortfall"/> 记账、<see cref="AnnualBounces"/> 计数），
    ///      **绝不蒸发、绝不多造**；
    ///   3. **不重复记账**：金库两侧的 <see cref="MoneyFlow"/> 流水仍由两层金库封装各自写（一条流动一个记账点）；
    ///      只有 <see cref="LedgerAccount.Actor"/> 腿的流水在这里写；
    ///   4. **镜像纪律**：总开关 or 金库开关关闭 ⇒ 第一行返回 0，一步都不进入（开关关 ≡ 纯原版）；
    ///   5. **异常绝不外泄**：任何异常都只返回 0（返回 0 = 没有任何钱动过，调用方按"本笔未成交"处理）。
    ///
    /// 契约（五条线开工必须守住）：
    ///   · 跨钱包转账**只许**走 <see cref="Move"/>；不许在业务代码里自己拼 Withdraw+Deposit；
    ///   · 单侧写入仍可用两层金库封装（如"税收入城库"本身没有对立面）；
    ///   · 新增 <see cref="FlowKind"/> 必须同步 <see cref="MoneyFlow"/> 的三处聚合 switch（Plan 纪律 7）。
    ///
    /// 年度审计：<see cref="AnnualMoved"/> / <see cref="AnnualTransfers"/> / <see cref="AnnualShortfall"/>
    /// 由 <see cref="Core.NewSystems.AnnualDispatcher.RunYear"/> 在每个年度模块开跑前 <see cref="ResetAnnual"/> 归零，
    /// 语义是"本年**经本类**过账的量"（不是全国流量，全国流量看 MoneyFlow）。
    /// </summary>
    internal static class LedgerTransfer
    {
        /// <summary>本年经本类过账成功的总额（两腿实际都动过的量）。</summary>
        internal static long AnnualMoved { get; private set; }

        /// <summary>本年成功过账笔数。</summary>
        internal static int AnnualTransfers { get; private set; }

        /// <summary>本年收款端装不下、已退回付款端的缺口合计（诊断用：>0 说明上游算多了）。</summary>
        internal static long AnnualShortfall { get; private set; }

        /// <summary>本年发生"收款端装不下"的笔数。</summary>
        internal static int AnnualBounces { get; private set; }

        /// <summary>本年经 <see cref="RecordSink"/> 落账的「真实流出」（钱退出流通）合计。</summary>
        internal static long AnnualSunk { get; private set; }

        /// <summary>本年补记的真实流出笔数。</summary>
        internal static int AnnualSinkEntries { get; private set; }

        /// <summary>本年因拿不到王国上下文而只累加、未落账的流出合计（&gt;0 = 审计仍会差这么多）。</summary>
        internal static long AnnualSinkUnposted { get; private set; }

        /// <summary>年界归零（由 <see cref="Core.NewSystems.AnnualDispatcher"/> 每年调用一次）。</summary>
        internal static void ResetAnnual()
        {
            AnnualMoved = 0L;
            AnnualTransfers = 0;
            AnnualShortfall = 0L;
            AnnualBounces = 0;
            AnnualSunk = 0L;
            AnnualSinkEntries = 0;
            AnnualSinkUnposted = 0L;
        }

        /// <summary>过账前置条件：总开关 + 金库开关（镜像承诺的两个门）。</summary>
        internal static bool Ready
        {
            get
            {
                var cfg = Models.UnrestConfig.Instance;
                return cfg != null && cfg.EconReworkEnabled && cfg.TreasuryEnabled;
            }
        }

        /// <summary>
        /// 把至多 <paramref name="amount"/> 从 <paramref name="from"/> 转到 <paramref name="to"/>，返回**实际过账额**。
        ///
        /// 返回 0 = 什么都没动（端点为空 / 付款端无钱 / 开关关闭 / 同账户 / 异常）。
        /// 返回值 &lt; amount = 付款端钱不够或收款端装不下（此时缺口已退回付款端，付款端实际只少了返回值那么多）。
        /// </summary>
        internal static long Move(LedgerRef from, LedgerRef to, long amount, FlowKind kind, string reason)
        {
            if (amount <= 0L) return 0L;
            if (!Ready) return 0L;
            if (!from.IsBound || !to.IsBound) return 0L;
            if (SameWallet(from, to)) return 0L;   // 同一账户转给自己：记两次账 = 假流水

            try
            {
                long debited = Debit(from, amount, kind, reason);
                if (debited <= 0L) return 0L;

                long credited = Credit(to, debited, kind, reason);
                if (credited < debited)
                {
                    // 收款端装不下（仓库上限 / 钱包上限）⇒ 缺口退回付款端：钱只许转移，不许消失
                    long back = debited - credited;
                    AnnualShortfall += back;
                    AnnualBounces++;
                    Credit(from, back, kind, reason);
                    debited = credited;
                }
                if (debited <= 0L) return 0L;

                AnnualAudit.ExternalTransfer(from.Kind, to.Kind, debited, kind);
                AnnualMoved += debited;
                AnnualTransfers++;
                return debited;
            }
            catch (System.Exception)
            {
                // 返回 0 = 本笔未成交（调用方按"没动钱"处理）；异常绝不许把年度结算带下去
                return 0L;
            }
        }

        // ===== 对外主入口（交接文档 §3① 的签名，五条线照这个调用）=====

        /// <summary>
        /// 点对点过账：把至多 <paramref name="amount"/> 从 <paramref name="from"/> 转到 <paramref name="to"/>，
        /// 返回**实际过账额**（余额不足时 &lt; amount；失败返回 0）。
        /// 守恒铁律：调用前后两侧合计不变，本方法不造钱、不销钱。
        /// 未指定流水类别时按 <see cref="FlowKind.Trade"/> 记账 —— 需要精确类别请用带 FlowKind 的重载。
        /// </summary>
        internal static long Transfer(LedgerKind from, object fromRef, LedgerKind to, object toRef, long amount, string reason)
        {
            return Transfer(from, fromRef, to, toRef, amount, FlowKind.Trade, reason);
        }

        /// <summary>带流水类别的重载（推荐：让 MoneyFlow 的年度聚合可读）。</summary>
        internal static long Transfer(LedgerKind from, object fromRef, LedgerKind to, object toRef, long amount, FlowKind kind, string reason)
        {
            if (amount <= 0L) return 0L;
            if (!Ready) return 0L;
            try
            {
                // 玩家国库是单一账户（不是 NanoObject、没有 id）⇒ 单独一条腿，记账由 NationEngine 内部完成
                if (from == LedgerKind.Player) return FromPlayer(to, toRef, amount, kind, reason);
                if (to == LedgerKind.Player) return ToPlayer(from, fromRef, amount, kind, reason);
                return Move(Resolve(from, fromRef), Resolve(to, toRef), amount, kind, reason);
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        /// <summary>把 (LedgerKind, object) 解析成过账端点（类型不符 = 空端点 ⇒ Move 直接拒绝）。</summary>
        private static LedgerRef Resolve(LedgerKind kind, object reference)
        {
            switch (kind)
            {
                case LedgerKind.City: return LedgerRef.Of(reference as City);
                case LedgerKind.Kingdom: return LedgerRef.Of(reference as Kingdom);
                case LedgerKind.Resident: return LedgerRef.Of(reference as Actor);
                default: return LedgerRef.Outside;
            }
        }

        /// <summary>付款方 = 玩家国库（NationEngine.TrySpend；余额不足即整笔不成交，不部分扣款）。</summary>
        private static long FromPlayer(LedgerKind to, object toRef, long amount, FlowKind kind, string reason)
        {
            long before = NationEngine.Treasury;
            if (before <= 0L) return 0L;
            long want = amount > before ? before : amount;
            if (want <= 0L) return 0L;
            if (!NationEngine.TrySpend(want)) return 0L;

            long debited = before - NationEngine.Treasury;
            if (debited <= 0L) return 0L;

            long credited = Credit(Resolve(to, toRef), debited, kind, reason);
            if (credited < debited)
            {
                long back = debited - credited;
                AnnualShortfall += back;
                AnnualBounces++;
                NationEngine.AddTreasury(back);   // 收款端装不下 ⇒ 退回玩家国库，绝不蒸发
                debited = credited;
            }
            if (debited <= 0L) return 0L;

            AnnualMoved += debited;
            AnnualTransfers++;
            return debited;
        }

        /// <summary>收款方 = 玩家国库（NationEngine.AddTreasury；装不下的差额退回付款端）。</summary>
        private static long ToPlayer(LedgerKind from, object fromRef, long amount, FlowKind kind, string reason)
        {
            long debited = Debit(Resolve(from, fromRef), amount, kind, reason);
            if (debited <= 0L) return 0L;

            long before = NationEngine.Treasury;
            NationEngine.AddTreasury(debited);
            long added = NationEngine.Treasury - before;
            if (added < debited)
            {
                long back = debited - added;
                AnnualShortfall += back;
                AnnualBounces++;
                Credit(Resolve(from, fromRef), back, kind, reason);
                debited = added;
            }
            if (debited <= 0L) return 0L;

            AnnualMoved += debited;
            AnnualTransfers++;
            return debited;
        }

        // ===== 【补账 2026-11-30】"真实流出"（钱退出流通）的落账口 =====

        /// <summary>
        /// 审计明细里 sink 这一类别的标签。
        /// 为什么不是 <c>FlowKind.Sink</c>：<see cref="FlowKind"/> 定义在 MoneyFlow.cs，而接缝契约要求
        /// 「新增 FlowKind 必须同步 MoneyFlow 三处聚合 switch」——那三处聚合的是**账户之间的流动**，
        /// 而 sink 是钱**退出系统**、根本没有收款账户，本不该进那些桶（进去反而会污染 Tax/Trade 的合计）。
        /// 取一个既有类别之外的数值：既不碰 MoneyFlow.cs，也不会把灾害/通缩混进既有桶；AnnualAudit 只用它
        /// 给明细分组，铸/销总额与它无关。等 FlowKind.Sink 正式落地，把这一行换成 <c>FlowKind.Sink</c> 即可，其余不用改。
        /// </summary>
        internal const FlowKind SinkFlowKind = (FlowKind)64;

        /// <summary>「拿不到王国上下文」的告警是否已打过（只打一次，避免每个采集周期刷屏）。</summary>
        private static bool _sinkContextWarned;

        /// <summary>补账自身出错的告警是否已打过。</summary>
        private static bool _sinkFailWarned;

        /// <summary>
        /// 补记一笔**已经发生**的「真实流出」：钱离开了钱包，但没有接收方（灾害蒸发 / 通缩抽水 / 泡沫破裂）。
        ///
        /// 为什么要它：<see cref="AnnualAudit"/> 的等式是「期末 = 期初 + 铸币 − 销毁」，而这类蒸发走的是原版
        /// <c>City.takeResource</c> / <c>Actor.addMoney(-n)</c>，**根本不经过本类** ⇒ 销毁侧永远是 0，
        /// 于是每年审计都正好差出「蒸发了多少」那一截。本方法只把那笔已发生的流出登记进审计的销毁侧，
        /// **一分钱都不碰钱包**，因此不改变任何既有守恒语义。
        ///
        /// 调用纪律：必须**在钱真的动过之后**调用，且金额 = 实际动过的量（不是意图额），否则就是重复计账/假账。
        /// 不检查 <see cref="Ready"/>：审计对的是钱包真实总额，开关关掉时钱照样被抽走，漏记只会让差额歪掉。
        /// </summary>
        /// <returns>实际落账额（0 = 没落账：金额非正 / 记账过程抛异常）。</returns>
        internal static long RecordSink(long amount, string reason)
        {
            if (amount <= 0L) return 0L;
            try
            {
                // 付款腿只用来让审计判定方向（to = External 即「销毁」）；AnnualAudit 不按账户分桶，这里取城市金库口径
                AnnualAudit.ExternalTransfer(LedgerAccount.City, LedgerAccount.External, amount, SinkFlowKind);
                AnnualSunk += amount;
                AnnualSinkEntries++;
                return amount;
            }
            catch (System.Exception e)
            {
                // 钱已经动了，这里只是少一条审计依据：绝不把业务带下去（模组纪律）
                if (!_sinkFailWarned)
                {
                    _sinkFailWarned = true;
                    try { RuntimeLog.Log("[LedgerTransfer] 补账失败（" + reason + "）：" + e.Message); }
                    catch (System.Exception) { }
                }
                return 0L;
            }
        }

        /// <summary>
        /// 带王国上下文的重载：<paramref name="kingdom"/> 为 null（调用方拿不到王国）⇒ **只累加、不落账**，并只告警一次。
        /// 为什么不硬记：拿不到归属时硬塞一笔「无主销毁」，等于给审计造一笔假账；宁可少记（差额会把这里指出来），
        /// 也不制造假账。
        /// </summary>
        internal static long RecordSink(Kingdom kingdom, long amount, string reason)
        {
            if (amount <= 0L) return 0L;
            if (kingdom == null)
            {
                AnnualSinkUnposted += amount;
                if (!_sinkContextWarned)
                {
                    _sinkContextWarned = true;
                    try { RuntimeLog.Log("[LedgerTransfer] 补账跳过：拿不到王国上下文（" + reason + "，" + amount + " 金只累加不落账）"); }
                    catch (System.Exception) { }
                }
                return 0L;
            }
            return RecordSink(amount, reason);
        }

        // ===== 内部：两腿 =====

        /// <summary>付款腿：返回真正从该端点拿走的金额（≤ want）。</summary>
        private static long Debit(LedgerRef from, long want, FlowKind kind, string reason)
        {
            switch (from.Kind)
            {
                case LedgerAccount.Kingdom:
                    return KingdomTreasury.Withdraw(from.KingdomRef, want, kind, reason);
                case LedgerAccount.City:
                    return CityTreasury.Withdraw(from.CityRef, want, kind, reason);
                case LedgerAccount.Actor:
                    return DebitActor(from.ActorRef, want, kind, reason);
                case LedgerAccount.External:
                    return want;   // 铸币：外部无上限（是否允许铸币由调用方决定，本类不做价值判断）
                default:
                    return 0L;
            }
        }

        /// <summary>收款腿：返回真正进入该端点的金额（≤ amount）。</summary>
        private static long Credit(LedgerRef to, long amount, FlowKind kind, string reason)
        {
            switch (to.Kind)
            {
                case LedgerAccount.Kingdom:
                    {
                        long before = KingdomTreasury.Get(to.KingdomRef);
                        KingdomTreasury.Deposit(to.KingdomRef, amount, kind, reason);
                        long after = KingdomTreasury.Get(to.KingdomRef);
                        return after > before ? after - before : 0L;
                    }
                case LedgerAccount.City:
                    {
                        int ask = amount > int.MaxValue ? int.MaxValue : (int)amount;
                        return CityTreasury.Deposit(to.CityRef, ask, kind, reason);
                    }
                case LedgerAccount.Actor:
                    return CreditActor(to.ActorRef, amount, kind, reason);
                case LedgerAccount.External:
                    return amount;   // 销毁：原版 spendMoney 语义（钱没有接收方）
                default:
                    return 0L;
            }
        }

        /// <summary>个人钱包付款腿（<c>Actor.money</c> 是原版个人钱包，不是 loot）。</summary>
        private static long DebitActor(Actor a, long want, FlowKind kind, string reason)
        {
            if (a == null) return 0L;
            try
            {
                int before = ActorMoney(a);
                if (before <= 0) return 0L;
                int take = want > before ? before : (int)want;
                if (take <= 0) return 0L;

                a.addMoney(-take);
                int after = ActorMoney(a);
                long paid = before - after;
                if (paid <= 0L) return 0L;

                MoneyFlow.Record(a, null, paid, kind, reason);
                return paid;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        /// <summary>个人钱包收款腿（钱有上限时按前后差值计量）。</summary>
        private static long CreditActor(Actor a, long amount, FlowKind kind, string reason)
        {
            if (a == null || amount <= 0L) return 0L;
            try
            {
                int before = ActorMoney(a);
                GameHelpers.AddPositiveMoney(a, amount);
                int after = ActorMoney(a);
                long added = after > before ? after - before : 0L;
                if (added <= 0L) return 0L;

                MoneyFlow.Record(null, a, added, kind, reason);
                return added;
            }
            catch (System.Exception)
            {
                return 0L;
            }
        }

        /// <summary>读个人钱包（与 GameHelpers/EconomyCycleModulator 同款口径：RoundToInt 且非负）。</summary>
        private static int ActorMoney(Actor a)
        {
            return Mathf.Max(0, Mathf.RoundToInt(a.money));
        }

        /// <summary>是不是同一本钱包（自己转给自己会让流水凭空多两条）。</summary>
        private static bool SameWallet(LedgerRef a, LedgerRef b)
        {
            if (a.Kind != b.Kind) return false;
            switch (a.Kind)
            {
                case LedgerAccount.Kingdom: return ReferenceEquals(a.KingdomRef, b.KingdomRef);
                case LedgerAccount.City: return ReferenceEquals(a.CityRef, b.CityRef);
                case LedgerAccount.Actor: return ReferenceEquals(a.ActorRef, b.ActorRef);
                default: return true;   // 两个外部端点
            }
        }
    }
}
