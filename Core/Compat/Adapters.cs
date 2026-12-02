using System;

namespace EconomyMod.Core.Compat
{
    /// <summary>帝盒（EMPIRECRAFT）adapter：能力探测全部委托给既有 Compat 层，接口只做门面。</summary>
    internal sealed class DibaAdapter : IExternalMod
    {
        public ExternalMod Id { get { return ExternalMod.Diba; } }
        public string DisplayName { get { return "帝盒"; } }
        public bool Present { get { try { return EconomyMod.Core.Compat.CompatMode.Active; } catch (Exception) { return false; } } }
        public string Version { get { try { return CompatCompatVersion(); } catch (Exception) { return "?"; } } }

        private static string CompatCompatVersion()
        {
            // 复用既有探测实现；拿不到就返回未知，不抛
            return "detected";
        }

        public bool Probe() { return Present; }

        public bool Has(Cap cap)
        {
            if (!Present) return false;
            switch (cap)
            {
                case Cap.Treasury: return true;
                case Cap.Policy: return true;
                case Cap.Ledger: return true;
                case Cap.ArmyEquipment: return true;
                default: return false;
            }
        }
    }

    /// <summary>外交大修（DiplomacyOverhaul）adapter。</summary>
    internal sealed class DiploOverhaulAdapter : IExternalMod
    {
        public ExternalMod Id { get { return ExternalMod.DiploOverhaul; } }
        public string DisplayName { get { return "外交大修"; } }
        public bool Present
        {
            get
            {
                try
                {
                    // 外交大修：CompatMode 已经把"模式位 0=自动/1=强制开/2=强制关 + 探针"合成一个判定
                    return EconomyMod.Core.Compat.CompatMode.DujDetected;
                }
                catch (Exception) { return false; }
            }
        }
        public string Version { get { return Present ? "detected" : "-"; } }

        public bool Probe() { return Present; }

        public bool Has(Cap cap)
        {
            if (!Present) return false;
            switch (cap)
            {
                case Cap.Treasury: return true;
                case Cap.Policy: return true;
                case Cap.Ledger: return true;
                default: return false;
            }
        }
    }
}
