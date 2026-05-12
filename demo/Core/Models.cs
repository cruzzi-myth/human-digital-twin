// Core/Models.cs — All domain types for the Human Digital Twin platform

namespace HumanDigitalTwin.Core;

// ── BIOMETRIC TELEMETRY ──────────────────────────────────────────────────────

public record BiometricPoint
{
    public Guid      Id          { get; init; } = Guid.NewGuid();
    public string    UserId      { get; init; } = "demo-user";
    public DateTime  Time        { get; init; } = DateTime.UtcNow;
    public MetricType MetricType { get; init; }
    public double    RawValue    { get; init; }   // before privacy noise
    public double    Value       { get; init; }   // after Laplace noise applied
}

public enum MetricType
{
    HeartRate,          // BPM  — normal range: 50–100
    HRV,                // ms   — higher = healthier / less stressed
    Glucose,            // mg/dL — normal fasting: 70–100
    SleepScore,         // 0–100 composite
    RespirationRate     // breaths/min
}

// ── DIGITAL WORK EVENTS ──────────────────────────────────────────────────────

public record DigitalEvent
{
    public Guid       Id        { get; init; } = Guid.NewGuid();
    public string     UserId    { get; init; } = "demo-user";
    public DateTime   Time      { get; init; } = DateTime.UtcNow;
    public EventType  EventType { get; init; }
    public string     Metadata  { get; init; } = "{}"; // JSON blob
}

public enum EventType
{
    GitCommit,         // code work — positive deep-work signal
    MeetingStart,      // calendar event — interruption cost
    MeetingEnd,
    ScreenTimeBlock,   // tracked active screen session
    DeepWorkSession    // 25+ min uninterrupted focus
}

// ── CORRELATION RESULT ───────────────────────────────────────────────────────

public record CorrelationWindow
{
    public DateTime WindowStart   { get; init; }
    public DateTime WindowEnd     { get; init; }
    public EventType TriggerEvent { get; init; }
    public double   AvgHR         { get; init; }
    public double   AvgHRV        { get; init; }
    public double   HRVDrop       { get; init; }  // % drop vs 1h baseline
    public int      DataPoints    { get; init; }
    public string   Insight       { get; init; } = "";
}

// ── BURNOUT SCORE ────────────────────────────────────────────────────────────

public record BurnoutAssessment
{
    public string   UserId          { get; init; } = "demo-user";
    public DateTime AssessedAt      { get; init; } = DateTime.UtcNow;
    public double   Score           { get; init; }  // 0–100 (higher = more burned out)
    public string   RiskLevel       { get; init; } = "";
    public double   HrvTrendScore   { get; init; }  // 0–40 pts
    public double   MeetingScore    { get; init; }  // 0–30 pts
    public double   SleepScore      { get; init; }  // 0–30 pts
    public string[] Signals         { get; init; } = [];
    public bool     PrivacyVerified { get; init; } = true; // processed locally
}

// ── IN-MEMORY STORE ──────────────────────────────────────────────────────────
// Demo uses in-memory lists. Production uses TimescaleDB hypertables.

public class TelemetryStore
{
    private readonly List<BiometricPoint> _biometrics = new();
    private readonly List<DigitalEvent>   _events     = new();
    private readonly object               _lock        = new();

    public void AddBiometric(BiometricPoint point)
    {
        lock (_lock) { _biometrics.Add(point); }
    }

    public void AddEvent(DigitalEvent evt)
    {
        lock (_lock) { _events.Add(evt); }
    }

    public IReadOnlyList<BiometricPoint> GetBiometrics(string userId, DateTime? since = null)
    {
        lock (_lock)
        {
            var q = _biometrics.Where(b => b.UserId == userId);
            if (since.HasValue) q = q.Where(b => b.Time >= since.Value);
            return q.OrderBy(b => b.Time).ToList();
        }
    }

    public IReadOnlyList<DigitalEvent> GetEvents(string userId, DateTime? since = null)
    {
        lock (_lock)
        {
            var q = _events.Where(e => e.UserId == userId);
            if (since.HasValue) q = q.Where(e => e.Time >= since.Value);
            return q.OrderBy(e => e.Time).ToList();
        }
    }

    public int BiometricCount  { get { lock (_lock) return _biometrics.Count; } }
    public int EventCount      { get { lock (_lock) return _events.Count; } }
}
