$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# Compile the production helper with only its two log sinks stubbed out.
$code = Get-Content -LiteralPath (Join-Path $root 'Core\Num.cs') -Raw -Encoding UTF8
$code += @'
namespace UnityEngine {
    public static class Debug {
        public static int Warnings;
        public static void LogWarning(string value) { Warnings++; }
    }
}
namespace EconomyMod.Core {
    internal static class RuntimeLog {
        internal static int Warnings;
        internal static void Log(string value) { Warnings++; }
    }
    public static class NumInvariantTest {
        static void Require(bool condition, string description) {
            if (!condition) throw new System.Exception(description);
        }
        public static void Run() {
            Require(Num.Ok(42) && !Num.Ok(double.NaN) && !Num.Ok(double.PositiveInfinity)
                && !Num.Ok(double.NegativeInfinity), "finite predicate");
            Require(Num.Safe(0.3f, 0.7f, "tax") == 0.3f, "finite tax unchanged");
            Require(Num.Safe(float.NaN, 0.7f, "tax") == 0.7f, "invalid tax fallback");
            Require(Num.Safe(float.PositiveInfinity, 0.7f, "tax") == 0.7f, "infinite tax fallback");
            Require(UnityEngine.Debug.Warnings == 1 && RuntimeLog.Warnings == 1, "dedup per site");
            Require(Num.Clamp(float.NegativeInfinity, 0f, 0.9f, 0.5f, "tech") == 0.5f,
                "invalid product fallback");
            Require(Num.Clamp(0.92f, 0f, 0.9f, 0.5f, "tech") == 0.9f
                && Num.Clamp(-0.1f, 0f, 0.9f, 0.5f, "tech") == 0f, "finite clamp");
            Require(UnityEngine.Debug.Warnings == 2 && RuntimeLog.Warnings == 2, "separate sites");
            Require(Num.LongSafe(71.9d, 1L, "income") == 71L, "finite conversion truncates");
            Require(Num.LongSafe(long.MinValue, 1L, "income") == long.MinValue, "minimum long");
            Require(Num.LongSafe((double)long.MaxValue, 1L, "income") == 1L, "rounded upper bound");
            Require(Num.LongSafe(2147483648d, 1L, "income", int.MaxValue) == 1L, "narrow cast overflow");
            Require(Num.LongSafe(int.MaxValue, 1L, "income", int.MaxValue) == int.MaxValue, "int maximum");
        }
    }
}
'@
Add-Type -TypeDefinition $code
[EconomyMod.Core.NumInvariantTest]::Run()
Write-Host 'NUM_GREEN: finite values preserved, nonfinite fallback, site deduplication and safe integer bounds'
