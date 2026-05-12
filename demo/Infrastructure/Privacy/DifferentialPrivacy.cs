// Infrastructure/Privacy/DifferentialPrivacy.cs
// Laplace Mechanism — adds calibrated noise to biometric values before storage.
// The server never sees raw heartbeats; only privacy-protected aggregates.
//
// Epsilon (ε) controls the privacy-utility tradeoff:
//   Low ε  (0.01) → strong privacy, more noise, trends still visible
//   High ε (1.0)  → weaker privacy, less noise, better precision
//
// Production Note: In a real deployment this runs on the CLIENT device
// (browser WASM or mobile SDK) so raw values never leave the device.

namespace HumanDigitalTwin.Infrastructure.Privacy;

public static class DifferentialPrivacy
{
    private static readonly Random _rng = new();

    // Per-metric sensitivity and epsilon calibrated to preserve clinical trends
    private static readonly Dictionary<string, (double sensitivity, double epsilon)> _config = new()
    {
        { "HeartRate",       (sensitivity: 5.0,  epsilon: 0.5) },  // ±few BPM noise ok
        { "HRV",             (sensitivity: 10.0, epsilon: 0.3) },  // HRV needs tighter protection
        { "Glucose",         (sensitivity: 5.0,  epsilon: 0.4) },
        { "SleepScore",      (sensitivity: 3.0,  epsilon: 0.6) },
        { "RespirationRate", (sensitivity: 2.0,  epsilon: 0.5) },
    };

    /// <summary>
    /// Applies Laplace noise to a biometric value.
    /// Returns the obfuscated value safe for server storage.
    /// </summary>
    public static double Obfuscate(double rawValue, string metricType)
    {
        if (!_config.TryGetValue(metricType, out var cfg))
            cfg = (sensitivity: 5.0, epsilon: 0.5); // safe default

        var noise = SampleLaplace(scale: cfg.sensitivity / cfg.epsilon);
        return Math.Round(rawValue + noise, 2);
    }

    /// <summary>
    /// Samples from a Laplace distribution using the inverse CDF method.
    /// </summary>
    private static double SampleLaplace(double scale)
    {
        // u ∈ (-0.5, 0.5), excluding 0
        double u = _rng.NextDouble() - 0.5;
        while (u == 0) u = _rng.NextDouble() - 0.5;
        return -scale * Math.Sign(u) * Math.Log(1 - 2 * Math.Abs(u));
    }

    /// <summary>
    /// Verifies that a reported metric falls within clinically plausible bounds
    /// after noise addition. Rejects implausible outliers.
    /// </summary>
    public static bool IsPlausible(double value, string metricType) => metricType switch
    {
        "HeartRate"       => value is >= 30 and <= 220,
        "HRV"             => value is >= 5  and <= 300,
        "Glucose"         => value is >= 40 and <= 400,
        "SleepScore"      => value is >= 0  and <= 100,
        "RespirationRate" => value is >= 4  and <= 60,
        _                 => true
    };
}
