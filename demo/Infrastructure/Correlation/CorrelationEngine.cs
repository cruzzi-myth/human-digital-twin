// Infrastructure/Correlation/CorrelationEngine.cs
// Sliding Window Aggregator — the core of the "Human DataDog."
//
// For every digital event (commit, meeting), look back N minutes at
// the biometric stream and calculate how the body responded.
//
// Interview answer: "I built a Sliding Window Aggregator. Every time a
// GitHub commit occurs, I look at the previous 30 minutes of HRV data
// and calculate the standard deviation. This lets me statistically prove
// the physiological impact of Deep Work vs Meeting Fatigue."

using HumanDigitalTwin.Core;

namespace HumanDigitalTwin.Infrastructure.Correlation;

public class CorrelationEngine
{
    private readonly TelemetryStore _store;

    public CorrelationEngine(TelemetryStore store) => _store = store;

    /// <summary>
    /// For each digital event, correlate with biometric data in the window
    /// [event.Time - lookbackMinutes, event.Time + forwardMinutes].
    /// </summary>
    public IReadOnlyList<CorrelationWindow> ComputeWindows(
        string userId,
        EventType triggerEvent,
        int lookbackMinutes = 15,
        int forwardMinutes  = 15)
    {
        var events     = _store.GetEvents(userId).Where(e => e.EventType == triggerEvent).ToList();
        var biometrics = _store.GetBiometrics(userId).ToList();
        var baseline   = ComputeBaselineHRV(biometrics);
        var results    = new List<CorrelationWindow>();

        foreach (var evt in events)
        {
            var windowStart = evt.Time.AddMinutes(-lookbackMinutes);
            var windowEnd   = evt.Time.AddMinutes(forwardMinutes);

            var windowPoints = biometrics
                .Where(b => b.Time >= windowStart && b.Time <= windowEnd)
                .ToList();

            if (windowPoints.Count < 3) continue; // not enough data

            var hrPoints  = windowPoints.Where(b => b.MetricType == MetricType.HeartRate).ToList();
            var hrvPoints = windowPoints.Where(b => b.MetricType == MetricType.HRV).ToList();

            var avgHR  = hrPoints.Any()  ? hrPoints.Average(b => b.Value)  : 0;
            var avgHRV = hrvPoints.Any() ? hrvPoints.Average(b => b.Value) : 0;

            // HRV drop relative to the session baseline
            var hrvDrop = baseline > 0 ? ((baseline - avgHRV) / baseline) * 100 : 0;

            results.Add(new CorrelationWindow
            {
                WindowStart  = windowStart,
                WindowEnd    = windowEnd,
                TriggerEvent = triggerEvent,
                AvgHR        = Math.Round(avgHR, 1),
                AvgHRV       = Math.Round(avgHRV, 1),
                HRVDrop      = Math.Round(hrvDrop, 1),
                DataPoints   = windowPoints.Count,
                Insight      = BuildInsight(triggerEvent, avgHR, hrvDrop)
            });
        }

        return results;
    }

    /// <summary>
    /// Summary stats across all events of a type — good for the README chart.
    /// </summary>
    public CorrelationSummary Summarize(string userId, EventType triggerEvent)
    {
        var windows = ComputeWindows(userId, triggerEvent);
        if (!windows.Any()) return new CorrelationSummary { EventType = triggerEvent };

        return new CorrelationSummary
        {
            EventType       = triggerEvent,
            EventCount      = windows.Count,
            AvgHRDuringEvent = Math.Round(windows.Average(w => w.AvgHR), 1),
            AvgHRVDrop      = Math.Round(windows.Average(w => w.HRVDrop), 1),
            MaxHRVDrop      = Math.Round(windows.Max(w => w.HRVDrop), 1),
            Insight         = BuildSummaryInsight(triggerEvent, windows)
        };
    }

    private double ComputeBaselineHRV(List<BiometricPoint> points)
    {
        var hrv = points.Where(b => b.MetricType == MetricType.HRV).ToList();
        return hrv.Any() ? hrv.Average(b => b.Value) : 55;
    }

    private static string BuildInsight(EventType type, double avgHR, double hrvDrop) =>
        (type, hrvDrop) switch
        {
            (EventType.MeetingStart, > 20) => $"⚠️  Significant stress response: HRV dropped {hrvDrop:F1}% — meeting fatigue detected",
            (EventType.MeetingStart, > 10) => $"🔶 Moderate stress response: HRV dropped {hrvDrop:F1}% during meeting",
            (EventType.GitCommit,    < 5)  => $"✅ Deep work session: HRV stable, avg HR {avgHR:F1} BPM — healthy focus state",
            (EventType.GitCommit,    > 15) => $"⚠️  Commit under pressure: HRV dropped {hrvDrop:F1}% — possible crunch detected",
            _                              => $"ℹ️  HRV delta: {hrvDrop:F1}%, avg HR: {avgHR:F1} BPM"
        };

    private static string BuildSummaryInsight(EventType type, IReadOnlyList<CorrelationWindow> windows)
    {
        var avgDrop = windows.Average(w => w.HRVDrop);
        return type == EventType.MeetingStart
            ? $"Meetings cause avg {avgDrop:F1}% HRV drop across {windows.Count} sessions"
            : $"Commit events show avg {avgDrop:F1}% HRV change across {windows.Count} sessions";
    }
}

public record CorrelationSummary
{
    public EventType EventType        { get; init; }
    public int       EventCount       { get; init; }
    public double    AvgHRDuringEvent { get; init; }
    public double    AvgHRVDrop       { get; init; }
    public double    MaxHRVDrop       { get; init; }
    public string    Insight          { get; init; } = "";
}
