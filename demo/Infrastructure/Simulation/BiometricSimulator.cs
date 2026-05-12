// Infrastructure/Simulation/BiometricSimulator.cs
// Generates realistic synthetic biometric and digital event streams.
// Simulates a developer's workday: meetings, deep-work sessions, and
// the measurable physiological impact on heart rate and HRV.

using HumanDigitalTwin.Core;
using HumanDigitalTwin.Infrastructure.Privacy;

namespace HumanDigitalTwin.Infrastructure.Simulation;

public class BiometricSimulator
{
    private readonly Random _rng = new();
    private double _baselineHR  = 65;
    private double _baselineHRV = 55;
    private bool   _inMeeting   = false;
    private int    _consecutiveMeetings = 0;

    /// <summary>
    /// Generates one biometric reading, simulating realistic stress patterns.
    /// Meetings raise HR and lower HRV. Deep work restores them.
    /// </summary>
    public BiometricPoint GeneratePulse(string userId, MetricType type)
    {
        var raw = type switch
        {
            MetricType.HeartRate      => GenerateHeartRate(),
            MetricType.HRV            => GenerateHRV(),
            MetricType.Glucose        => 85 + _rng.NextDouble() * 20 - 5,
            MetricType.SleepScore     => 60 + _rng.NextDouble() * 30,
            MetricType.RespirationRate => 14 + _rng.NextDouble() * 4 - 1,
            _                          => 0
        };

        var obfuscated = DifferentialPrivacy.Obfuscate(raw, type.ToString());

        return new BiometricPoint
        {
            UserId     = userId,
            Time       = DateTime.UtcNow,
            MetricType = type,
            RawValue   = Math.Round(raw, 2),
            Value      = obfuscated
        };
    }

    /// <summary>Simulates a digital work event (commit, meeting, focus block).</summary>
    public DigitalEvent GenerateEvent(string userId)
    {
        // Weighted random: commits most common during deep work
        var roll = _rng.NextDouble();
        EventType type;

        if (_inMeeting)
        {
            // 70% chance meeting ends
            if (roll < 0.70) { type = EventType.MeetingEnd; _inMeeting = false; }
            else              { type = EventType.MeetingStart; _consecutiveMeetings++; }
        }
        else if (roll < 0.45) { type = EventType.GitCommit; }
        else if (roll < 0.60) { type = EventType.MeetingStart; _inMeeting = true; _consecutiveMeetings++; }
        else if (roll < 0.80) { type = EventType.DeepWorkSession; _consecutiveMeetings = 0; }
        else                  { type = EventType.ScreenTimeBlock; }

        return new DigitalEvent
        {
            UserId    = userId,
            Time      = DateTime.UtcNow,
            EventType = type,
            Metadata  = BuildMetadata(type)
        };
    }

    public void EnterMeeting()  { _inMeeting = true;  _consecutiveMeetings++; }
    public void ExitMeeting()   { _inMeeting = false; }

    // ── Private helpers ──────────────────────────────────────────────────────

    private double GenerateHeartRate()
    {
        // Meetings drive HR up. Recovery takes time after.
        var stress = _inMeeting ? 18 : (_consecutiveMeetings * 3);
        var target = _baselineHR + stress + (_rng.NextDouble() * 8 - 4);
        _baselineHR = Lerp(_baselineHR, target, 0.15); // gradual drift
        return Math.Clamp(_baselineHR, 50, 130);
    }

    private double GenerateHRV()
    {
        // HRV inversely tracks stress — drops during meetings, recovers during deep work
        var stressFactor = _inMeeting ? -15 : (_consecutiveMeetings > 2 ? -8 : 3);
        var target = _baselineHRV + stressFactor + (_rng.NextDouble() * 10 - 5);
        _baselineHRV = Lerp(_baselineHRV, target, 0.12);
        return Math.Clamp(_baselineHRV, 15, 100);
    }

    private string BuildMetadata(EventType type) => type switch
    {
        EventType.GitCommit       => $"{{\"repo\":\"api-service\",\"files\":{_rng.Next(1, 12)}}}",
        EventType.MeetingStart    => $"{{\"title\":\"Sprint Review\",\"attendees\":{_rng.Next(3, 12)}}}",
        EventType.DeepWorkSession => $"{{\"duration_min\":{_rng.Next(25, 90)},\"interruptions\":0}}",
        EventType.ScreenTimeBlock => $"{{\"app\":\"VS Code\",\"duration_min\":{_rng.Next(5, 45)}}}",
        _                          => "{}"
    };

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
