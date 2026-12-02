using System;
using System.IO;
using System.Collections.Generic;
using EconomyMod.Core;
using EconomyMod.Core.Telemetry;
using EconomyMod.Core.Treasury;

namespace UnityEngine {
    public static class Time { public static int frameCount; }
    public static class Debug { public static List<string> Lines = new List<string>(); public static void Log(string value) => Lines.Add(value); public static void LogWarning(string value) {} }
}
class Speed { public float multiplier; }
static class Config { public static Speed time_scale_asset = new Speed(); }
namespace EconomyMod.Models { class UnrestConfig { public static UnrestConfig Instance = new UnrestConfig(); public bool LogVerbose = true; public bool PerfDiagnosticsEnabled = true; } }
class Actor { public object data = new object(); public int money; }
class City { public object data = new object(); }
class Kingdom { public object data = new object(); }
class Units { public List<Actor> units_only_alive = new List<Actor>(); }
class World { public static World world = new World(); public Units units = new Units(); public List<City> cities = new List<City>(); public List<Kingdom> kingdoms = new List<Kingdom>(); }
namespace EconomyMod.Core {
    static class PerfSwitches { public static bool Enabled = true; public static bool? Verbose; public static bool On(string key, bool fallback) => key == "log_verbose" ? Verbose ?? fallback : Enabled; }
    static class RuntimeLog { public static List<string> Lines = new List<string>(); public static void Log(string line) => Lines.Add(line); }
    static class NationEngine { public static long Treasury = 3; }
}
namespace EconomyMod.Core.Treasury {
    enum LedgerAccount { External, Actor, City, Kingdom }
    enum FlowKind { Trade }
    static class CityTreasury { public static int Get(City city) => 7; }
    static class KingdomTreasury { public static long Get(Kingdom kingdom) => 11; }
}
static class ObservationInvariantTest
{
    static void Require(bool ok, string label) { if (!ok) throw new Exception(label); }
    static void Row(string root, string id, int year, float now) => AnnualTelemetry.Record(root, id, year, 1, "A,\"B\"\nC", 2, 3, 4, 1.5, .25, 5, 6, "Boom", 1, now);
    static int Main(string[] args)
    {
        try { Run(args); }
        catch (Exception ex) { Fail(ex); return 1; }
        Console.WriteLine("ECONOMY_OBSERVATION_OK: audit, CSV and log speed behavior verified");
        return 0;
    }
    static void Fail(Exception ex)
    {
        string type, msg, stack;
        try { type = ex.GetType().FullName; } catch (Exception) { type = "?type"; }
        try { msg = ex.Message; } catch (Exception) { msg = "?message"; }
        try { stack = ex.StackTrace; } catch (Exception) { stack = "?stack"; }
        Console.Error.WriteLine("EX: " + type + " | " + msg + " | " + stack);
        for (int i = 0; i < RuntimeLog.Lines.Count; i++)
            Console.Error.WriteLine("AUDIT[" + i + "] " + RuntimeLog.Lines[i]);
        for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
        {
            string itype, imsg;
            try { itype = inner.GetType().FullName; } catch (Exception) { itype = "?type"; }
            try { imsg = inner.Message; } catch (Exception) { imsg = "?message"; }
            Console.Error.WriteLine("INNER: " + (itype ?? "?") + " | " + imsg);
        }
    }
    static void Run(string[] args)
    {
        var actor = new Actor { money = 100 };
        World.world.units.units_only_alive.Add(actor);
        World.world.cities.Add(new City());
        World.world.kingdoms.Add(new Kingdom());
        // 【2026-12-01 口径变更】AnnualAudit 改为「基线只记一行、之后仅差额非 0 才记」。
        // 本夹具随实现更新：正常年份静默、异常年份报出精确差额、跨年断档重记基线。
        AnnualAudit.Observe(1);
        Require(RuntimeLog.Lines.Count == 1 && RuntimeLog.Lines[0].Contains("=121"), "initial baseline");
        AnnualAudit.ExternalTransfer(LedgerAccount.External, LedgerAccount.Actor, 10, FlowKind.Trade);
        AnnualAudit.ExternalTransfer(LedgerAccount.Actor, LedgerAccount.External, 3, FlowKind.Trade);
        AnnualAudit.ExternalTransfer(LedgerAccount.Actor, LedgerAccount.City, 80, FlowKind.Trade);
        // 已记外部净额 = 铸币 10 - 销毁 3 = 7；钱包实际多出 14，多出的 7 是本年未记入的铸币，
        // 实现应当把差额精确报出（差额非 0 才写「[审计·异常]」，且外部净额非空时补一行明细）。
        actor.money += 14;
        AnnualAudit.Observe(2);
        Require(RuntimeLog.Lines.Count == 3, "anomaly logs the audit line plus one detail line");
        Require(RuntimeLog.Lines[1].Contains("差额=7"), "unrecorded mint is reported with its exact amount");
        Require(RuntimeLog.Lines[2].Contains("审计明细") && RuntimeLog.Lines[2].Contains("Trade=7"), "external detail is attached to the anomaly");
        AnnualAudit.Observe(2);
        Require(RuntimeLog.Lines.Count == 3, "duplicate year is silent");
        actor.money += 4;
        AnnualAudit.Observe(3);
        Require(RuntimeLog.Lines.Count == 4 && RuntimeLog.Lines[3].Contains("差额=4"), "consecutive year reports only the new residual");
        AnnualAudit.Observe(5);
        Require(RuntimeLog.Lines.Count == 5 && RuntimeLog.Lines[4].Contains("基线="), "year gap starts a fresh baseline");

        string root = args[0], first = Path.Combine(root, "saves", "telemetry_alpha.csv");
        Row(root, "alpha", 1, 0);
        AnnualTelemetry.Tick(4);
        Require(!File.Exists(first), "wait before flush");
        AnnualTelemetry.Tick(5);
        byte[] bytes = File.ReadAllBytes(first);
        Require(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "CSV BOM");
        string csv = File.ReadAllText(first);
        Require(csv.Split('\n')[0].Split(',').Length == 12 && csv.Contains("\"A,\"\"B\"\"\nC\""), "CSV column count and escaping");
        AnnualTelemetry.Reset();
        Row(root, "alpha", 1, 6);
        AnnualTelemetry.Reset();
        Require(File.ReadAllText(first) == csv, "dedup after restart");
        Row(root, "alpha", 2, 7);
        Row(root, "beta", 1, 7);
        AnnualTelemetry.Reset();
        Require(File.ReadAllText(first).Contains("\r\n2,1,") && File.Exists(Path.Combine(root, "saves", "telemetry_beta.csv")), "switch flushes and separates worlds");
        Config.time_scale_asset.multiplier = 4.99f;
        Require(!LogGate.HighSpeed && LogGate.Verbose, "normal speed honors legacy verbose");
        LogGate.V("normal");
        Config.time_scale_asset.multiplier = 5f;
        UnityEngine.Time.frameCount++;
        Require(LogGate.HighSpeed && !LogGate.Verbose, "at threshold verbose is suppressed");
        LogGate.V("suppressed");
        LogGate.A("summary");
        LogGate.OnYear(5);
        Require(UnityEngine.Debug.Lines.Count == 3 && UnityEngine.Debug.Lines[1] == "summary" && UnityEngine.Debug.Lines[2].Contains("emitted=1 suppressed=1"), "summary and measurement");
        PerfSwitches.Verbose = true;
        UnityEngine.Time.frameCount++;
        Require(LogGate.Verbose, "explicit override restores verbose");
    }
}
