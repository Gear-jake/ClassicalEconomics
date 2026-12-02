using System;

namespace EconomyMod.Core.Patches
{
    /// <summary>
    /// 【2026-12-01 · 已停用】原商队 AI 护栏（照世界经济 PatchGuardCaravanUnitAi）：
    /// 拦 b6_0_updateDecision / setCitizenJob / checkCitizenJob / makeJob / City.makeWarrior，
    /// 免得原版作业系统把驮夫抓去种地盖房、覆盖我们的 goTo。
    ///
    /// 商队改为**虚拟商贸**（Core/Trade/CaravanEngine.cs）后不再生成任何原版单位，
    /// 这条护栏没有防守对象 ⇒ **一个 Harmony 补丁都不再安装**，只保留装配位与一条「已停用」日志。
    /// 这一条很重要：装上却永远不命中的补丁会拖慢每帧每单位的决策调用，属于纯负担。
    /// </summary>
    internal static class PatchCaravanAiGuard
    {
        private static bool _logged;

        /// <summary>装配入口（Core/PatchInstaller.cs 仍会调用它）：只记一条日志，不装补丁。</summary>
        internal static void TryInstall()
        {
            if (_logged) return;
            _logged = true;
            try { RuntimeLog.Log("[商队] AI 护栏已停用：商队改为虚拟商贸，不再生成原版单位"); }
            catch (Exception) { }
        }
    }
}
