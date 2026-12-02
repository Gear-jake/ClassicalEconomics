using EconomyMod.Core.Compat;
using EconomyMod.Core.Treasury;

namespace EconomyMod.Core.Integration
{
    /// <summary>
    /// 【兼容架构 · 注册表】按"当前装载了谁"挑出各端口的适配器。
    ///
    /// 接一个新模组的完整流程（本层存在的唯一目的）：
    ///   1. 新建 `Core/Integration/XxxTreasuryPort.cs`，实现 <see cref="ITreasuryPort"/>；
    ///   2. 在本文件的适配器字段与 <see cref="Treasury"/> 选择处加一行；
    ///   3. `tools/Test-CompatMode.ps1` 的 $AllowedActiveReaders 加这个新文件（它要读 CompatMode）；
    ///   4. `tools/Test-IntegrationPorts.ps1` 的适配器清单加一行。
    ///   业务代码（NationEngine / 内阁 / 外交 / 科技线）**一行都不用改**。
    /// </summary>
    internal static class Integration
    {
        private static readonly ITreasuryPort Native = new NativeTreasuryPort();
        private static readonly ITreasuryPort EmpireCraft = new EmpireCraftTreasuryPort();
        private static readonly ITreasuryPort Diplomacy = new DiplomacyTreasuryPort();

        private static bool _logged;

        /// <summary>当前生效的国库端口（每次取值都按最新兼容状态判定，玩家可运行时切换兼容模式）。</summary>
        internal static ITreasuryPort Treasury
        {
            get
            {
                try
                {
                    if (CompatMode.Active && CompatMode.EcDetected) return EmpireCraft;
                    if (CompatMode.Active) return Diplomacy;
                }
                catch (System.Exception)
                {
                }
                return Native;
            }
        }

        /// <summary>诊断一行（首帧/切换兼容模式后调用一次）。</summary>
        internal static string Describe()
        {
            var p = Treasury;
            return "端口[" + p.Id + "] 外部=" + (p.External ? "是" : "否")
                + " 帝盒=" + (CompatMode.EcDetected ? "在场" : "无")
                + " 外交大修=" + (CompatMode.DujDetected ? "在场" : "无");
        }

        /// <summary>首次装配/状态变化后的日志（幂等；失败静默）。</summary>
        internal static void Refresh()
        {
            try
            {
                if (_logged) return;
                _logged = true;
                UnityEngine.Debug.Log("[ClassicalEconomics] 兼容端口：" + Describe());
            }
            catch (System.Exception)
            {
            }
        }
    }

    /// <summary>我们自己那本账（默认端口）：W2 王国金库。</summary>
    internal sealed class NativeTreasuryPort : ITreasuryPort
    {
        public string Id { get { return "native"; } }
        public bool External { get { return false; } }

        public bool TryRead(Kingdom kingdom, out long value)
        {
            value = KingdomTreasury.Get(kingdom);
            return true;
        }

        public bool TrySpend(Kingdom kingdom, long amount, out long after)
        {
            long paid = KingdomTreasury.Withdraw(kingdom, amount, FlowKind.Salary, "port_spend");
            after = KingdomTreasury.Get(kingdom);
            return paid >= amount && amount > 0L;
        }

        public bool TryAdd(Kingdom kingdom, long amount, out long after)
        {
            after = KingdomTreasury.Deposit(kingdom, amount, FlowKind.Tax, "port_add");
            return amount > 0L;
        }
    }

    /// <summary>帝国盒子（EmpireCraft）：钱在它的国库里，读写走它的反射桥。</summary>
    internal sealed class EmpireCraftTreasuryPort : ITreasuryPort
    {
        public string Id { get { return "empirecraft"; } }
        public bool External { get { return true; } }

        public bool TryRead(Kingdom kingdom, out long value)
        {
            value = 0L;
            try
            {
                string name;
                int members;
                return CompatMetrics.TryKingdomEmpire(kingdom, out name, out value, out members);
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        public bool TrySpend(Kingdom kingdom, long amount, out long after)
        {
            after = 0L;
            if (amount <= 0L) return false;
            try { return CompatMetrics.TrySpendKingdomTreasury(kingdom, amount, out after); }
            catch (System.Exception) { return false; }
        }

        public bool TryAdd(Kingdom kingdom, long amount, out long after)
        {
            after = 0L;
            if (amount <= 0L) return false;
            try { return CompatMetrics.TryAddKingdomTreasury(kingdom, amount, out after); }
            catch (System.Exception) { return false; }
        }
    }

    /// <summary>外交大修（Duj）：国库同样由它接管，语义与帝盒一致，独立成类便于将来分化。</summary>
    internal sealed class DiplomacyTreasuryPort : ITreasuryPort
    {
        public string Id { get { return "diplomacy"; } }
        public bool External { get { return true; } }

        public bool TryRead(Kingdom kingdom, out long value)
        {
            value = 0L;
            try
            {
                string name;
                int members;
                return CompatMetrics.TryKingdomEmpire(kingdom, out name, out value, out members);
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        public bool TrySpend(Kingdom kingdom, long amount, out long after)
        {
            after = 0L;
            if (amount <= 0L) return false;
            try { return CompatMetrics.TrySpendKingdomTreasury(kingdom, amount, out after); }
            catch (System.Exception) { return false; }
        }

        public bool TryAdd(Kingdom kingdom, long amount, out long after)
        {
            after = 0L;
            if (amount <= 0L) return false;
            try { return CompatMetrics.TryAddKingdomTreasury(kingdom, amount, out after); }
            catch (System.Exception) { return false; }
        }
    }
}
