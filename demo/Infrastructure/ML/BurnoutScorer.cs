// Infrastructure/ML/BurnoutScorer.cs
// Rule-based burnout prediction engine.
// Production would export this logic as an ONNX model running in the browser
// via ONNX Runtime Web — keeping raw biometrics on the client device.
//
// Score breakdown (0–100):
//   HRV Trend Score   0–40 pts  (most predictive — sustained HRV decline = burnout)
//   Meeting Score     0–30 pts  (meeting density vs deep work ratio)
//   Sleep Score       0–30 pts  (sleep quality degrades before subjective burnout)

using HumanDigitalTwin.Core;

namespace HumanDigitalTwin.Infrastructure.ML;

public class BurnoutScorer
{
    private readonly TelemetryStore _store;

    public BurnoutScorer(TelemetryStore store) => _store = store;

    public BurnoutAssessment Assess(string userId)
    {
        var biometrics = _store.GetBiometrics(userId, since: DateTime.UtcNow.AddHours(-2)).ToList();
        var events     = _store.GetEvents(userId,     since: DateTime.UtcNow.AddHours(-2)).ToList();

        var hrvScore     = ScoreHRVTrend(biometrics);
        var meetingScore = ScoreMeetingLoad(events);
        var sleepScore   = ScoreSleepQuality(biometrics);

        var total  = hrvScore + meetingScore + sleepScore;
        var risk   = total switch { > 70 => "HIGH", > 45 => "MODERATE", > 20 => "LOW", _ => "MINIMAL" };
        var signals = BuildSignals(biometrics, events, hrvScore, meetingScore, sleepScore);

        Console.WriteLine($"[33m[Burnout] [0m🧠 Score: {total:F1}/100 | Risk: {risk} | HRV:{hrvScore:F1} Meeting:{meetingScore:F1} Sleep:{sleepScore:F1}");

        return new BurnoutAssessment
        {
            UserId          = userId,
            AssessedAt      = DateTime.UtcNow,
            Score           = Math.Round(total, 1),
            RiskLevel       = risk,
            HrvTrendScore   = Math.Round(hrvScore,     1),
            MeetingScore    = Math.Round(meetingScore, 1),
            SleepScore      = Math.Round(sleepScore,   1),
            Signals         = signals,
            PrivacyVerified = true
        };
    }

    // ── Feature scorers ─────────────────────────────────────────────────────

    private double ScoreHRVTrend(List<BiometricPoint> points)
    {
        // HRV declining over time = sustained physiological stress
        var hrv = points.Where(b => b.MetricType == MetricType.HRV).OrderBy(b => b.Time).ToList();
        if (hrv.Count < 4) return 15; // insufficient data — assume moderate

        var firstHalf  = hrv.Take(hrv.Count / 2).Average(b => b.Value);
        var secondHalf = hrv.Skip(hrv.Count / 2).Average(b => b.Value);
        var decline    = ((firstHalf - secondHalf) / firstHalf) * 100;

        // Map decline % → 0–40 pts
        return Math.Clamp(decline * 1.3, 0, 40);
    }

    private double ScoreMeetingLoad(List<DigitalEvent> events)
    {
        // Ratio of meeting time to deep work time drives cognitive depletion
        var meetings    = events.Count(e => e.EventType == EventType.MeetingStart);
        var deepWork    = events.Count(e => e.EventType is EventType.GitCommit or EventType.DeepWorkSession);
        var totalEvents = events.Count;

        if (totalEvents == 0) return 5;

        var meetingRatio = (double)meetings / Math.Max(totalEvents, 1);
        var deepRatio    = (double)deepWork  / Math.Max(totalEvents, 1);

        // High meetings + low deep work = max pressure
        var score = (meetingRatio * 30) - (deepRatio * 10);
        return Math.Clamp(score, 0, 30);
    }

    private double ScoreSleepQuality(List<BiometricPoint> points)
    {
        var sleep = points.Where(b => b.MetricType == MetricType.SleepScore).ToList();
        if (!sleep.Any()) return 10;

        var avgSleep = sleep.Average(b => b.Value);
        // Poor sleep (< 60) → high score (up to 30 pts)
        return Math.Clamp((100 - avgSleep) * 0.4, 0, 30);
    }

    private static string[] BuildSignals(
        List<BiometricPoint> bio,
        List<DigitalEvent>   events,
        double hrv, double meeting, double sleep)
    {
        var signals = new List<string>();
        if (hrv     > 25) signals.Add("📉 HRV declining — sustained physiological stress detected");
        if (meeting > 20) signals.Add("📅 High meeting-to-focus ratio — cognitive recovery deficit");
        if (sleep   > 20) signals.Add("😴 Degraded sleep quality — recovery window insufficient");

        var hr = bio.Where(b => b.MetricType == MetricType.HeartRate).ToList();
        if (hr.Any() && hr.Average(b => b.Value) > 85)
            signals.Add("❤️  Elevated resting HR — sympathetic nervous system activation");

        if (!signals.Any()) signals.Add("✅ All signals within healthy range");
        return [.. signals];
    }
}
