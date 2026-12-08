using System;
using System.Collections.Generic;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>可选性能对照：仅在前台、世界就绪且无跨帧年度任务时采样。
    /// 各阶段一次只改变一个视觉开关，避免诊断本身暂停经济管线。</summary>
    internal static class PerfAutoProbe
    {
        private const float PhaseSeconds = 6f;
        private const float SettleSeconds = 1.5f;

        private static bool _started;
        private static bool _done;
        private static int _phase = -1;
        private static float _phaseStart;
        private static object _probeWorld;
        private static float _acc;
        private static int _frames;
        private static readonly List<string> _results = new List<string>(8);

        private static readonly string[] Names = { "当前配置", "仅关闭平滑边框", "恢复当前配置" };

        internal static void Drive()
        {
            try
            {
                if (_done) return;
                var world = World.world;
                if (!PerfSwitches.On("auto", false) || !Application.isFocused || !Config.game_loaded ||
                    SmoothLoader.isLoading() || world?.map_stats == null || world.cities == null || world.cities.Count == 0 ||
                    AnnualPipeline.IsSettling || TradeSimulationWorker.IsBusy())
                {
                    Abort();
                    return;
                }
                if (_started && !ReferenceEquals(_probeWorld, world.map_stats)) Abort();

                float now = Time.unscaledTime;
                if (!_started)
                {
                    _started = true;
                    _probeWorld = world.map_stats;
                    _phase = 0;
                    _phaseStart = now;
                    EnterPhase(0);
                    return;
                }

                // 累计 FPS（跳过稳定期）
                if (now - _phaseStart > SettleSeconds && Time.unscaledDeltaTime > 0.0001f)
                {
                    _acc += Time.unscaledDeltaTime;
                    _frames++;
                }

                if (now - _phaseStart < PhaseSeconds) return;

                // 结算本阶段
                float fps = _frames > 0 ? _frames / Mathf.Max(0.0001f, _acc) : 0f;
                string line = "性能A/B：" + (_phase >= 0 && _phase < Names.Length ? Names[_phase] : ("阶段" + _phase))
                              + " FPS≈" + fps.ToString("F0") + "（" + _frames + " 帧）";
                _results.Add(line);
                RuntimeLog.Debug(line);

                _phase++;
                if (_phase >= Names.Length)
                {
                    _done = true;
                    PerfSwitches.ClearOverrides();
                    RuntimeLog.Log("性能A/B：体检结束，已恢复玩家配置。汇总 → " + string.Join(" | ", _results.ToArray()));
                    return;
                }
                _phaseStart = now;
                EnterPhase(_phase);
            }
            catch (Exception) { Abort(); }
        }

        private static void Abort()
        {
            if (!_started) return;
            _started = false;
            _probeWorld = null;
            _results.Clear();
            PerfSwitches.ClearOverrides();
        }

        private static void EnterPhase(int phase)
        {
            _acc = 0f;
            _frames = 0;
            PerfSwitches.ClearOverrides();
            if (phase == 1) PerfSwitches.SetOverride("enabled", false);
        }
    }
}
