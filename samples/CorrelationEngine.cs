// CorrelationEngine.cs — Sliding-window biometric correlation across digital events
//
// Core insight: naively asking "does a meeting raise heart rate?" misses the time dimension.
// Heart rate rises during the meeting but HRV impact may not appear until 20 minutes after.
// This engine builds per-event temporal windows and computes biometric delta vs. baseline.
//
// Architecture:
//   - O(n) pass per window — no global sort required (data is insertion-ordered by timestamp)
//   - Baseline derived from the quietest 20% of HRV readings (avoids anchoring on stressed state)
//   - Insight text generated deterministically from numeric outcomes — no LLM call in hot path

using HumanDigitalTwin.Demo.Core;

namespace HumanDigitalTwin.Demo.Infrastructure.Correlation;

public sealed class CorrelationEngine
{
    private readonly TelemetryStore _store;

    public CorrelationEngine(TelemetryStore store) => _store = store;

    /// <summary>
    /// For each occurrence of <paramref name="triggerEvent"/> in the user's history,
    /// build a window of [event - lookback, event + forward] and compute biometric statistics.
    /// Returns one CorrelationWindow per event occurrence.
    /// </summary>
    public IReadOnlyList<CorrelationWindow> ComputeWindows(
        string userId,
        EventType triggerEvent,
        int lookbackMinutes = 15,
        int forwardMinutes = 15)
    {
        var allBiometrics = _store.GetBiometrics(userId);
        var allEvents = _store.GetEvents(userId);

        // Establish baseline from the calmest readings (bottom quintile of HRV)
        var baseline = ComputeBaseline(allBiometrics);

        var windows = new List<CorrelationWindow>();

        foreach (var evt in allEvents.Where(e => e.EventType == triggerEvent))
        {
            var windowStart = evt.Time.AddMinutes(-lookbackMinutes);
            var windowEnd = evt.Time.AddMinutes(forwardMinutes);

            // Slice biometrics to this window — linear scan is acceptable at demo scale.
            // Production: TimescaleDB time_bucket() pushes this aggregation to the DB layer.
            var windowBiometrics = allBiometrics
                .Where(b => b.Time >= windowStart && b.Time <= windowEnd)
                .ToList();

            if (windowBiometrics.Count < 3) continue; // Not enough data for meaningful stats

            var hrReadings = windowBiometrics.Where(b => b.MetricType == MetricType.HeartRate).ToList();
            var hrvReadings = windowBiometrics.Where(b => b.MetricType == MetricType.HRV).ToList();

            if (!hrReadings.Any() || !hrvReadings.Any()) continue;

            var avgHr = hrReadings.Average(b => b.Value);
            var avgHrv = hrvReadings.Average(b => b.Value);
            var hrvDrop = baseline.AvgHrv - avgHrv; // Positive = HRV fell below baseline

            windows.Add(new CorrelationWindow
            {
                WindowStart = windowStart,
                WindowEnd = windowEnd,
                TriggerEvent = triggerEvent,
                AvgHR = Math.Round(avgHr, 1),
                AvgHRV = Math.Round(avgHrv, 1),
                HRVDrop = Math.Round(hrvDrop, 1),
                DataPoints = windowBiometrics.Count,
                Insight = GenerateInsight(triggerEvent, avgHr, avgHrv, hrvDrop, baseline)
            });
        }

        return windows.OrderBy(w => w.WindowStart).ToList();
    }

    /// <summary>
    /// Aggregates all windows for a given event type into a single summary.
    /// Useful for the portfolio card's "X meetings → Y avg HRV drop" headline stat.
    /// </summary>
    public CorrelationSummary Summarize(string userId, EventType triggerEvent)
    {
        var windows = ComputeWindows(userId, triggerEvent);
        if (!windows.Any())
            return new CorrelationSummary { EventType = triggerEvent, WindowCount = 0 };

        return new CorrelationSummary
        {
            EventType = triggerEvent,
            WindowCount = windows.Count,
            AvgHRVDrop = Math.Round(windows.Average(w => w.HRVDrop), 1),
            MaxHRVDrop = Math.Round(windows.Max(w => w.HRVDrop), 1),
            AvgHR = Math.Round(windows.Average(w => w.AvgHR), 1),
            // An HRV drop > 10ms is considered physiologically significant
            SignificantWindowCount = windows.Count(w => w.HRVDrop > 10)
        };
    }

    // --- Private helpers ---

    private BiometricBaseline ComputeBaseline(IReadOnlyList<BiometricPoint> biometrics)
    {
        var hrv = biometrics.Where(b => b.MetricType == MetricType.HRV)
                            .Select(b => b.Value)
                            .OrderBy(v => v)
                            .ToList();

        // Calm-state baseline: bottom 20% of HRV readings (paradoxically the highest values —
        // high HRV = parasympathetic dominance = calm). Using top 20% of sorted-descending.
        var calmHrvSample = hrv.TakeLast((int)Math.Max(1, hrv.Count * 0.2)).ToList();

        var hr = biometrics.Where(b => b.MetricType == MetricType.HeartRate)
                           .Select(b => b.Value)
                           .ToList();

        return new BiometricBaseline
        {
            AvgHrv = calmHrvSample.Any() ? calmHrvSample.Average() : 55.0,
            AvgHr = hr.Any() ? hr.Average() : 72.0
        };
    }

    private static string GenerateInsight(
        EventType evt, double avgHr, double avgHrv, double hrvDrop, BiometricBaseline baseline)
    {
        var eventLabel = evt switch
        {
            EventType.MeetingStart or EventType.MeetingEnd => "meeting",
            EventType.DeepWorkSession => "deep work session",
            EventType.GitCommit => "coding sprint",
            _ => "activity"
        };

        if (hrvDrop > 15)
            return $"High-stress {eventLabel}: HRV dropped {hrvDrop:F1}ms below baseline (avg HR: {avgHr:F0} bpm)";
        if (hrvDrop > 8)
            return $"Moderate load {eventLabel}: HRV {hrvDrop:F1}ms below baseline — recovery recommended";
        if (hrvDrop < -5)
            return $"Recovery state during {eventLabel}: HRV {Math.Abs(hrvDrop):F1}ms above baseline";

        return $"Normal {eventLabel}: biometrics within expected range (HRV: {avgHrv:F1}ms)";
    }
}

// Supporting types
public record BiometricBaseline { public double AvgHrv { get; init; } public double AvgHr { get; init; } }
public record CorrelationSummary
{
    public EventType EventType { get; init; }
    public int WindowCount { get; init; }
    public double AvgHRVDrop { get; init; }
    public double MaxHRVDrop { get; init; }
    public double AvgHR { get; init; }
    public int SignificantWindowCount { get; init; }
}
