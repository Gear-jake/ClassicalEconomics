param([string]$Root = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'

# Contract checks for the two Harmony death hooks and one non-kill settlement.
$patch = [IO.File]::ReadAllText((Join-Path $Root 'Core/Patches/PatchInheritance.cs'))
$engine = [IO.File]::ReadAllText((Join-Path $Root 'Core/InheritanceEngine.cs'))
foreach ($entry in @(
    @{ Name = 'hook-die'; Source = $patch; Required = 'AccessTools.Method(typeof(Actor), "die",' }
    @{ Name = 'hook-kill'; Source = $patch; Required = 'AccessTools.Method(typeof(Actor), "newKillAction",' }
    @{ Name = 'no-false-death'; Source = $patch; Required = 'if (__instance.isAlive()) return;' }
    @{ Name = 'no-duplicate-kill-award'; Source = $patch; Required = 'if (pDeadUnit.money != 0 || pDeadUnit.loot != 0) return;' }
    @{ Name = 'only-overflow'; Source = $patch; Required = 'long overflow = __state.Estate - looted;' }
    @{ Name = 'city-snapshot'; Source = $patch; Required = '__state.City = __instance.city;' }
    @{ Name = 'king-snapshot'; Source = $patch; Required = '__state.WasKing = __instance.isKing();' }
    @{ Name = 'family-snapshot'; Source = $patch; Required = '__state.Heirs = InheritanceEngine.FindFamilyHeirs(__instance);' }
    @{ Name = 'real-estate'; Source = $patch; Required = '(long)__instance.giveAllMoney() + __instance.giveAllLoot()' }
    @{ Name = 'configured-share'; Source = $patch; Required = 'UnrestConfig.Instance.InheritFamilyRate' }
    @{ Name = 'complement'; Source = $patch; Required = 'long toTreasury = estate - toFamily;' }
    @{ Name = 'king-treasury'; Source = $patch; Required = 'KingdomTreasury.Deposit(' }
    @{ Name = 'city-treasury'; Source = $patch; Required = 'CityTreasury.Deposit(' }
    @{ Name = 'legacy-leader'; Source = $patch; Required = 'var leader = __state.City?.leader;' }
    @{ Name = 'parent'; Source = $engine; Required = 'foreach (var parent in deceased.getParents()) AddHeir(heirs, deceased, parent);' }
    @{ Name = 'spouse'; Source = $engine; Required = 'AddHeir(heirs, deceased, deceased.lover);' }
    @{ Name = 'child'; Source = $engine; Required = 'foreach (var child in deceased.getChildren(false)) AddHeir(heirs, deceased, child);' }
    @{ Name = 'no-self-or-dead'; Source = $engine; Required = 'candidate == deceased || !candidate.isAlive()' }
    @{ Name = 'unique'; Source = $engine; Required = 'if (!heirs.Contains(candidate))' }
    @{ Name = 'integer-split'; Source = $engine; Required = 'pool / count + (index < pool % count ? 1L : 0L)' }
)) {
    if (-not $entry.Source.Contains($entry.Required)) {
        Write-Host "INHERITANCE_RED: $($entry.Name)"
        exit 1
    }
}
# Compile the real policy file with actor/config stubs. No Unity session or game install writes.
$imports = 'using System; using System.Collections.Generic; using EconomyMod.Models; using UnityEngine;'
$body = $engine -replace '(?m)^\s*using [^;]+;\s*', ([string][char]10)
$stubs = @'
public class Actor {
    public long id;
    public bool alive = true;
    public Actor lover;
    public Actor[] Parents = new Actor[0], Children = new Actor[0];
    public bool isAlive() { return alive; }
    public IEnumerable<Actor> getParents() { return Parents; }
    public IEnumerable<Actor> getChildren(bool currentFamilyOnly) {
        if (currentFamilyOnly) throw new Exception("must include children living in a different family");
        return Children;
    }
}
namespace EconomyMod.Models {
    public class UnrestConfig {
        public static UnrestConfig Instance;
        public bool LogToWorldLog;
    }
}
namespace UnityEngine {
    public static class Debug { public static void Log(string text) {} }
    public static class Mathf { public static int RoundToInt(float f) { return (int)Math.Round(f); } }
}
public static class EstatePolicyTest {
    static void Check(bool pass, string test) { if (!pass) throw new Exception(test); }
    public static void Run() {
        var parent = new Actor { id = 3 };
        var spouse = new Actor { id = 1 };
        var child = new Actor { id = 2 };
        var dead = new Actor { id = 4, alive = false };
        var victim = new Actor { id = 5, lover = spouse };
        victim.Parents = new[] { parent, dead, victim };
        victim.Children = new[] { child, parent };
        var heirs = EconomyMod.Core.InheritanceEngine.FindFamilyHeirs(victim);
        Check(heirs.Length == 3 && heirs[0] == spouse && heirs[1] == child && heirs[2] == parent,
            "three classes merged and sorted, duplicate/dead/self excluded");
        var family = EconomyMod.Core.InheritanceEngine.FamilyPortion(101, 3, 0.7f, true);
        Check(family == 70 && 101 - family == 31, "existing configured treasury proportion");
        Check(EconomyMod.Core.InheritanceEngine.FamilyPortion(101, 0, 0.7f, true) == 0, "no heir");
        Check(EconomyMod.Core.InheritanceEngine.FamilyPortion(101, 3, 0.7f, false) == 40, "legacy rate");
        Check(EconomyMod.Core.InheritanceEngine.FamilyPortion(101, 3, 1.5f, true) == 101, "upper clamp");
        Check(EconomyMod.Core.InheritanceEngine.FamilyPortion(101, 3, -0.5f, true) == 0, "lower clamp");
        for (int n = 1; n <= 16; n++) {
            for (long pool = 0; pool <= 200; pool++) {
                long sum = 0;
                for (int i = 0; i < n; i++) {
                    long share = EconomyMod.Core.InheritanceEngine.EqualShare(pool, n, i);
                    Check(share >= pool / n && share <= pool / n + 1, "each share is equal within one coin");
                    sum += share;
                }
                Check(sum == pool, "integer shares must sum to pool");
            }
        }
    }
}
'@
. (Join-Path $PSScriptRoot 'Resolve-Csc.ps1')
$run = Join-Path ([IO.Path]::GetTempPath()) ('InheritancePolicy-' + [guid]::NewGuid().ToString('N'))
$source = $run + '.cs'
$assembly = $run + '.dll'
try {
    [IO.File]::WriteAllText($source, $imports + [char]10 + $body + [char]10 + $stubs)
    & $csc @cscPre /nologo /target:library "/out:$assembly" $source
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($assembly)) | Out-Null
    [EstatePolicyTest]::Run()
} finally {
    Remove-Item -LiteralPath $source, $assembly -ErrorAction SilentlyContinue
}
Write-Host 'INHERITANCE_GREEN: 20 death/settlement contract checks and 3216 executable equal-split cases, with family merge and rate checks'
