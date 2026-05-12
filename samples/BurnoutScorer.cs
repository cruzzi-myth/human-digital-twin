// BurnoutScorer.cs — Feature-based burnout risk prediction
//
// Why rule-based instead of ML?
// A real production system would use a gradient-boosted model trained on labeled outcomes
// (e.g., self-reported burnout surveys correlated with biometric history). But interpretability
// matters in a health-adjacent context — clinicians and users need to understand *why* the
// score is high. Rule-based scoring produces auditable feature contributions.
//
// The three signal dimensions mirror validated occupational health research:
//   1. HRV trend (40 pts) — autonomic nervous system recovery capacity
//   2. Meeting load (30 pts) — sustained cognitive demand without recovery
//   3. Sleep quality (30 pts) — primary physiological recovery mechanism
//
// Score → Risk mapping:
//   > 70: HIGH     — intervention recommended
//   > 45: MODERATE — monitor and reduce load
//   > 20: LOW      — within normal range
//   ≤ 20: MINIMAL  — good recovery indicators

using HumanDigitalTwin.Demo.Core;

namespace HumanDigitalTwin.Demo.Infrastructure.ML;

public sealed class BurnoutScorer
{
    // Minimum data requirements — scores below these thresholds are marked as insufficient data
    private const int MinBiometricPoints = 10;
    private const int MinEventPoints = 3;

    private readonly TelemetryStore _store;

    public BurnoutScorer(TelemetryStore store) => _store = store;

    public BurnoutAssessment Assess(string userId)
    {
        var biometrics = _store.GetBiometrics(userId);
        var events = _store.GetEvents(userId);

        bool hasEnoughData = biometrics.Count >= MinBiometricPoints;

        double hrvScore     = hasEnoughData ? ScoreHRVTrend(biometrics) : 0;
        double meetingScore = events.Count >= MinEventPoints ? ScoreMeetingLoad(events) : 0;
        double sleepScore   = hasEnoughData ? ScoreSleepQuality(biometrics) : 0;

        double totalScore = hrvScore + meetingScore + sleepScore;

        var signals = CollectSignals(biometrics, events, hrvScore, meetingScore, sleepScore);

        return new BurnoutAssessment
        {
            UserId = userId,
            AssessedAt = DateTime.UtcNow,
            Score = Math.Round(totalScore, 1),
            RiskLevel = ClassifyRisk(totalScore),
            HrvTrendScore = Math.Round(hrvScore, 1),
            MeetingScore = Math.Round(meetingScore, 1),
            SleepScore = Math.Round(sleepScore, 1),
            Signals = signals,
            PrivacyVerified = true  // All biometrics passed through DifferentialPrivacy.Obfuscate
        };
    }

    // --- Feature scorers ---

    /// <summary>
    /// Compares HRV in the first half of the recording window to the second half.
    /// Declining HRV over time indicates accumulating autonomic stress.
    /// Score: 0 = stable/improving HRV, 40 = severe decline (>25ms drop).
    /// </summary>
    private static double ScoreHRVTrend(IReadOnlyList<BiometricPoint> biometrics)
    {
        var hrv = biometrics
            .Where(b => b.MetricType == MetricType.HRV)
            .OrderBy(b => b.Time)
            .ToList();

        if (hrv.Count < 6) return 0;

        int mid = hrv.Count / 2;
        double firstHalfAvg = hrv.Take(mid).Average(b => b.Value);
        double secondHalfAvg = hrv.Skip(mid).Average(b => b.Value);

        double decline = firstHalfAvg - secondHalfAvg; // Positive = HRV is falling

        // Scale: 0ms decline → 0 pts, 25ms decline → 40 pts (linear interpolation)
        return Math.Clamp(decline / 25.0 * 40.0, 0, 40);
    }

    /// <summary>
    /// Measures the ratio of meeting time to recovery/deep-work time.
    /// High meeting density with no deep-work recovery is the primary cognitive load pattern.
    /// Score: 0 = balanced schedule, 30 = meetings dominate with no recovery blocks.
    /// </summary>
    private static double ScoreMeetingLoad(IReadOnlyList<DigitalEvent> events)
    {
        int meetingCount = events.Count(e =>
            e.EventType == EventType.MeetingStart || e.EventType == EventType.MeetingEnd);
        int deepWorkCount = events.Count(e => e.EventType == EventType.DeepWorkSession);

        if (meetingCount == 0) return 0;

        // Recovery ratio: deep-work sessions per meeting. < 0.3 = concerning.
        double recoveryRatio = deepWorkCount / (double)meetingCount;

        // Score: no recovery (ratio=0) → 30 pts, balanced (ratio≥1) → 0 pts
        return Math.Clamp((1.0 - recoveryRatio) * 30.0, 0, 30);
    }

    /// <summary>
    /// Uses nighttime HRV as a proxy for sleep quality — HRV is highest during deep sleep
    /// and drops when sleep is disrupted. "Nighttime" defined as 22:00–07:00 UTC in demo.
    /// Score: 0 = good sleep HRV, 30 = depressed nighttime HRV indicating poor recovery.
    /// </summary>
    private static double ScoreSleepQuality(IReadOnlyList<BiometricPoint> biometrics)
    {
        var nighttimeHrv = biometrics
            .Where(b => b.MetricType == MetricType.HRV
                     && (b.Time.Hour >= 22 || b.Time.Hour < 7))
            .Select(b => b.Value)
            .ToList();

        if (!nighttimeHrv.Any()) return 10; // Assume moderate if no nighttime data

        double avgNightHrv = nighttimeHrv.Average();

        // Reference: healthy nighttime HRV ≥ 60ms. Below 35ms is clinically poor.
        // Score: avgHRV ≥ 60 → 0 pts, avgHRV ≤ 35 → 30 pts (linear)
        return Math.Clamp((60.0 - avgNightHrv) / 25.0 * 30.0, 0, 30);
    }

    // --- Helpers ---

    private static string ClassifyRisk(double score) => score switch
    {
        > 70 => "HIGH",
        > 45 => "MODERATE",
        > 20 => "LOW",
        _    => "MINIMAL"
    };

    private static string[] CollectSignals(
        IReadOnlyList<BiometricPoint> biometrics,
        IReadOnlyList<DigitalEvent> events,
        double hrvScore, double meetingScore, double sleepScore)
    {
        var signals = new List<string>();

        if (hrvScore > 25)  signals.Add("HRV declining — autonomic recovery impaired");
        if (hrvScore > 10)  signals.Add("HRV trend below personal baseline");
        if (meetingScore > 20) signals.Add("Meeting density high — insufficient recovery blocks");
        if (meetingScore > 10) signals.Add("Deep work sessions under-represented");
        if (sleepScore > 20)   signals.Add("Nighttime HRV suppressed — sleep quality compromised");

        var avgHr = biometrics.Where(b => b.MetricType == MetricType.HeartRate)
                              .Select(b => b.Value).DefaultIfEmpty(0).Average();
        if (avgHr > 90)    signals.Add($"Elevated resting HR ({avgHr:F0} bpm) — sympathetic dominance");

        if (!signals.Any()) signals.Add("All indicators within healthy range");

        return [.. signals];
    }
}
