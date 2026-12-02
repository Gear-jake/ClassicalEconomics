using System;
using System.Globalization;
using UnityEngine;

namespace EconomyMod.Core
{
    /// <summary>只读复核顶部横幅。限当前世界前六条，使用真实时间延迟一秒。</summary>
    internal static class TipDiagnostics
    {
        private const int MaxSamples = 6;
        private const float DelaySeconds = 1f;

        private struct Sample
        {
            internal string Text;
            internal float DueAt;
            internal string SendError;
        }

        private static Sample[] _samples;
        private static int _scheduled;
        private static int _next;

        internal static void Record(string text, Exception sendError)
        {
            if (_scheduled >= MaxSamples || !PerfSwitches.On("tip_diag", false)) return;
            long ticks = PerfCounters.BeginSub();
            try
            {
                if (_samples == null) _samples = new Sample[MaxSamples];
                _samples[_scheduled++] = new Sample
                {
                    Text = text,
                    DueAt = Time.unscaledTime + DelaySeconds,
                    SendError = sendError?.GetType().Name
                };
                PerfCounters.AddCount("TipDiagnostics.Scheduled", 1);
            }
            finally { PerfCounters.EndSub("TipDiagnostics.Record", ticks); }
        }

        /// <summary>每帧主线程调用一次。没有排队样本时直接返回。</summary>
        internal static void Tick()
        {
            if (_next >= _scheduled) return;
            float now = Time.unscaledTime;
            if (now < _samples[_next].DueAt) return;
            if (!PerfSwitches.On("tip_diag", false))
            {
                // 热关后丢弃待复核样本，但不返还本世界的采样额度。
                Array.Clear(_samples, _next, _scheduled - _next);
                _next = _scheduled;
                return;
            }

            while (_next < _scheduled && now >= _samples[_next].DueAt)
            {
                Sample sample = _samples[_next];
                _samples[_next++] = default(Sample);
                Check(sample);
            }
        }

        private static void Check(Sample sample)
        {
            long ticks = PerfCounters.BeginSub();
            try
            {
                WorldTip tip = WorldTip.instance;
                var label = tip != null ? tip.text : null;
                var group = tip != null ? tip.canvasGroup : null;
                var canvas = tip != null ? tip.canvas : null;
                string actual = label != null ? label.text : null;
                string status = tip != null ? tip.status.ToString() : "missing";
                float? alpha = group != null ? (float?)group.alpha : null;
                bool shown = tip != null && tip.isActiveAndEnabled && label != null
                    && label.isActiveAndEnabled && (canvas == null || canvas.isActiveAndEnabled)
                    && alpha.GetValueOrDefault() > 0f && label.color.a > 0f && !string.IsNullOrWhiteSpace(actual);
                bool matches = string.Equals(actual, sample.Text, StringComparison.Ordinal);
                string result = sample.SendError != null ? "send_failed"
                    : !shown ? "not_shown" : matches ? "shown" : "replaced";
                Debug.Log($"[提示] 复核 requested={Quote(sample.Text)} actual={Quote(actual)} "
                    + $"shown={shown} alpha={alpha?.ToString("0.0##", CultureInfo.InvariantCulture) ?? "missing"} "
                    + $"status={status} matches={matches} result={result} sendError={sample.SendError ?? "none"}");
                PerfCounters.AddCount("TipDiagnostics.Checked", 1);
            }
            catch (Exception e)
            {
                Debug.Log($"[提示] 复核 requested={Quote(sample.Text)} actual=<unavailable> shown=unknown "
                    + $"alpha=unknown status=unknown result=read_failed readError={e.GetType().Name} "
                    + $"sendError={sample.SendError ?? "none"}");
                PerfCounters.AddCount("TipDiagnostics.Failed", 1);
            }
            finally { PerfCounters.EndSub("TipDiagnostics.Check", ticks); }
        }

        private static string Quote(string text)
        {
            if (text == null) return "<null>";
            return "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
        }

        /// <summary>切换世界时清空旧样本并恢复六次额度。</summary>
        internal static void Reset()
        {
            if (_scheduled != 0) Array.Clear(_samples, 0, _scheduled);
            _scheduled = 0;
            _next = 0;
        }
    }
}
