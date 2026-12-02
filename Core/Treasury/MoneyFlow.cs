namespace EconomyMod.Core.Treasury
{
    /// <summary>
    /// 【R0 · 数据层】点对点流动的类别。8 类对应设计文档里的货币循环：
    /// 税收 / 进贡（流入金库）· 工资 / 内帑 / 消费（流出金库）· 遗产 · 贸易 · 特产。
    /// </summary>
    internal enum FlowKind
    {
        Tax,
        Tribute,
        Salary,
        PrivyPurse,
        Consumption,
        Inheritance,
        Trade,
        Specialty,
        Debt,       // 【R5.1】国债：国库 ↔ 本国城市金库（发行/付息，两侧同额对搬）
        Monopoly,   // 【R5.2】专营令：城际成交额中改道国库的那一份（拆同一笔钱，非新造）
        RoyalVenture, // 【R5.4】王室专营：国库 ↔ 城库的皇庄收购 / 买方城 → 国库的皇店售出
        SeaTrade,   // 【M2】海运贸易：外部 → 王国金库（新造钱，逐条航线计）
    }

    /// <summary>
    /// 单个王国"本年"的流动聚合（值类型：聚合路径零分配）。
    /// R0 只读镜像用；R1 起作为税收改道/工资/内帑的结算输入。
    /// </summary>
    internal struct KingdomFlowYear
    {
        /// <summary>流入该王国的合计。</summary>
        internal long Inflow;

        /// <summary>从该王国流出的合计。</summary>
        internal long Outflow;

        internal long TaxIn;
        internal long TributeIn;
        internal long SalaryOut;
        internal long PrivyPurseOut;
        internal long ConsumptionOut;
        internal long InheritanceIn;
        internal long TradeIn;
        internal long SpecialtyIn;
        /// <summary>【R5.1】国债类流入（发行所得 + 收到的利息）。</summary>
        internal long DebtIn;
        /// <summary>【R5.2】本年经专营令改道进国库的成交额（拆账，不是新钱）。</summary>
        internal long MonopolyIn;
        /// <summary>【R5.4】本年经王室专营（皇庄收购/皇店售出）的金额。</summary>
        internal long RoyalIn;
        /// <summary>【R5.1】国债类流出（付息支出）。</summary>
        internal long DebtOut;

        /// <summary>参与聚合的流水条数（诊断用：判断环形缓冲是否溢出）。</summary>
        internal int EntryCount;

        /// <summary>净流入（流入 - 流出）。</summary>
        internal long Net
        {
            get { return Inflow - Outflow; }
        }
    }

    /// <summary>
    /// 【R0 · 数据层】点对点货币流动流水。
    ///
    /// 定位（**重要**）：这是**有界的内存缓存**，不是账本 ——
    ///   · 环形缓冲固定 <see cref="RingSize"/> 条，写满覆盖最旧，永不增长（无 GC 压力）；
    ///   · 权威数据是**金库字段本身**（`kingdom.data.custom_data_long`），流水只用于
    ///     "本年发生了什么"的聚合查询；丢了流水不会丢钱；
    ///   · 年界（<see cref="OnYearBoundary"/>）后上一年的流水作废 —— 聚合只在年界之间有意义。
    ///
    /// R0 纪律：没有任何生产代码调用 <see cref="Record"/>（只读镜像里程碑），
    /// 写路径要到 R1 的税收/工资接管时才接线。
    /// </summary>
    internal static class MoneyFlow
    {
        /// <summary>环形缓冲容量（固定；溢出不报错，只丢最旧条目）。</summary>
        private const int RingSize = 512;

        /// <summary>一条流水（结构体数组，避免每条流水一次堆分配）。</summary>
        private struct FlowEntry
        {
            internal long FromId;   // 0 = 外部（造钱/销钱口，如原版消费销毁点）
            internal long ToId;     // 0 = 外部
            internal long Amount;
            internal FlowKind Kind;
            internal string Note;   // 只存活到被覆盖为止；不参与持久化
        }

        private static readonly FlowEntry[] _ring = new FlowEntry[RingSize];
        private static int _head;    // 下一个写入槽
        private static int _count;   // 已写入条数（≤ RingSize）

        /// <summary>当前缓冲内的流水条数（诊断/门禁用）。</summary>
        internal static int Count
        {
            get { return _count; }
        }

        /// <summary>
        /// 记一条流动。参数类型是 <see cref="NanoObject"/> 而非 BaseSimObject：
        /// 本工程要同时接收 Actor（BaseSimObject）与 Kingdom / City（MetaObject → NanoObject），
        /// 三者的公共基类只有 NanoObject。id = 0 表示"外部"（造钱/销钱）。
        /// </summary>
        internal static void Record(NanoObject from, NanoObject to, long amount, FlowKind kind, string note)
        {
            if (amount <= 0) return;   // 零/负额不入流水（守恒铁律：流水只表达真实发生的正额转移）
            // 镜像纪律：总开关关闭 = 纯原版 —— 一条流水都不记（等价于"Record 调用数 = 0"）
            if (!Models.UnrestConfig.Instance.EconReworkEnabled) return;

            int slot = _head;
            _ring[slot].FromId = from != null ? from.id : 0L;
            _ring[slot].ToId = to != null ? to.id : 0L;
            _ring[slot].Amount = amount;
            _ring[slot].Kind = kind;
            _ring[slot].Note = note;

            _head = slot + 1;
            if (_head >= RingSize) _head = 0;
            if (_count < RingSize) _count++;
        }

        /// <summary>
        /// 聚合某王国"本年"的流入/流出（O(缓冲内条数)，无分配）。
        /// 只统计与该王国 id 相关的条目；王国 id 为 0（未初始化）时返回空聚合。
        /// </summary>
        internal static KingdomFlowYear Aggregate(Kingdom k)
        {
            var result = new KingdomFlowYear();
            if (k == null) return result;
            long kid = k.id;
            if (kid == 0L) return result;

            for (int i = 0; i < _count; i++)
            {
                ref FlowEntry e = ref _ring[i];
                bool inbound = e.ToId == kid;
                bool outbound = e.FromId == kid;
                if (!inbound && !outbound) continue;

                result.EntryCount++;
                if (inbound)
                {
                    result.Inflow += e.Amount;
                    switch (e.Kind)
                    {
                        case FlowKind.Tax: result.TaxIn += e.Amount; break;
                        case FlowKind.Tribute: result.TributeIn += e.Amount; break;
                        case FlowKind.Inheritance: result.InheritanceIn += e.Amount; break;
                        case FlowKind.Trade: result.TradeIn += e.Amount; break;
                        case FlowKind.Specialty: result.SpecialtyIn += e.Amount; break;
                        case FlowKind.Debt: result.DebtIn += e.Amount; break;
                        case FlowKind.Monopoly: result.MonopolyIn += e.Amount; break;
                        case FlowKind.RoyalVenture: result.RoyalIn += e.Amount; break;
                        case FlowKind.SeaTrade: result.TradeIn += e.Amount; break;
                    }
                }
                else
                {
                    result.Outflow += e.Amount;
                    switch (e.Kind)
                    {
                        case FlowKind.Salary: result.SalaryOut += e.Amount; break;
                        case FlowKind.PrivyPurse: result.PrivyPurseOut += e.Amount; break;
                        case FlowKind.Consumption: result.ConsumptionOut += e.Amount; break;
                        case FlowKind.Debt: result.DebtOut += e.Amount; break;
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// 【R1】聚合"本年"**全世界**的流水（不分王国，O(缓冲内条数)，无分配）。
        /// 存在的理由：消费回补（F7/F8）的收款方是**城市**而不是王国 —— 按王国 id 匹配的
        /// <see cref="Aggregate"/> 永远统计不到它。年度 verbose 汇总行用它，
        /// 这样"税 / 消费 / 遗产 / 进贡 / 工资 / 内帑"六条流动在实机日志里都能被直接看到。
        /// </summary>
        internal static KingdomFlowYear AggregateWorld()
        {
            var result = new KingdomFlowYear();
            for (int i = 0; i < _count; i++)
            {
                ref FlowEntry e = ref _ring[i];
                result.EntryCount++;
                switch (e.Kind)
                {
                    case FlowKind.Tax: result.TaxIn += e.Amount; break;
                    case FlowKind.Tribute: result.TributeIn += e.Amount; break;
                    case FlowKind.Inheritance: result.InheritanceIn += e.Amount; break;
                    case FlowKind.Trade: result.TradeIn += e.Amount; break;
                    case FlowKind.Specialty: result.SpecialtyIn += e.Amount; break;
                    case FlowKind.Debt: result.DebtIn += e.Amount; break;
                    case FlowKind.Monopoly: result.MonopolyIn += e.Amount; break;   // 【R5.2】全世界聚合也要算专营
                    case FlowKind.RoyalVenture: result.RoyalIn += e.Amount; break;  // 【R5.4】全世界聚合也算皇店
                    case FlowKind.SeaTrade: result.TradeIn += e.Amount; break;      // 【M2】海运贸易计入贸易流入
                    case FlowKind.Salary: result.SalaryOut += e.Amount; break;
                    case FlowKind.PrivyPurse: result.PrivyPurseOut += e.Amount; break;
                    case FlowKind.Consumption: result.ConsumptionOut += e.Amount; break;
                }
                if (e.ToId != 0L) result.Inflow += e.Amount;
                if (e.FromId != 0L) result.Outflow += e.Amount;
            }
            return result;
        }

        /// <summary>
        /// 年界滚动：调用时机是"本年度聚合已读完、下一年度尚未开始"。
        /// 上一年的流水到此作废（有界缓存的语义，不是账本）。
        /// </summary>
        internal static void OnYearBoundary()
        {
            for (int i = 0; i < _count; i++)
            {
                _ring[i].Note = null;   // 先断引用再清计数，避免把旧世界的字符串钉在静态数组里
            }
            _head = 0;
            _count = 0;
        }

        /// <summary>世界卸载 / 新地图：清空缓存（同上，断引用）。</summary>
        internal static void Clear()
        {
            OnYearBoundary();
        }
    }
}
