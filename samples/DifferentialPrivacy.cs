// DifferentialPrivacy.cs — Laplace mechanism for biometric data obfuscation
//
// Problem: storing raw biometric readings creates a re-identification risk —
// an attacker with access to the time-series database could reconstruct an individual's
// health profile. Even aggregate queries can leak individual data through differencing attacks.
//
// Solution: Differential privacy with the Laplace mechanism.
// For each reading, we add calibrated random noise drawn from a Laplace distribution
// parameterized by sensitivity / epsilon. The noise is large enough to provide a
// mathematical privacy guarantee, small enough to preserve clinical utility.
//
// Privacy guarantee: for any two neighboring datasets D and D' differing by one record,
//   P[M(D) ∈ S] ≤ exp(ε) × P[M(D') ∈ S]
// This bounds the information leaked about any individual's contribution.
//
// Epsilon values chosen per metric:
//   - Heart Rate: ε = 0.5 (moderate privacy, ~±10 bpm noise)
//   - HRV: ε = 0.3 (stronger privacy — HRV is more sensitive health indicator)
//   - Glucose: ε = 0.2 (strongest privacy — clinical diagnostic sensitivity)
//   - Sleep: ε = 0.5 (moderate — score-based, less granular)

namespace HumanDigitalTwin.Demo.Infrastructure.Privacy;

public static class DifferentialPrivacy
{
    // Per-metric configuration: sensitivity (max single-record impact) and epsilon (privacy budget)
    private static readonly Dictionary<string, (double Sensitivity, double Epsilon)> _config = new()
    {
        ["HeartRate"]       = (Sensitivity: 5.0,  Epsilon: 0.5),  // Scale b = 5.0/0.5 = 10.0
        ["HRV"]             = (Sensitivity: 10.0, Epsilon: 0.3),  // Scale b = 33.3
        ["Glucose"]         = (Sensitivity: 8.0,  Epsilon: 0.2),  // Scale b = 40.0
        ["SleepScore"]      = (Sensitivity: 5.0,  Epsilon: 0.5),  // Scale b = 10.0
        ["RespirationRate"] = (Sensitivity: 2.0,  Epsilon: 0.5),  // Scale b = 4.0
    };

    // Plausibility bounds per metric type — reject readings outside clinical range
    // to filter out simulator artifacts or sensor errors before noise is applied
    private static readonly Dictionary<string, (double Min, double Max)> _clinicalBounds = new()
    {
        ["HeartRate"]       = (30, 220),
        ["HRV"]             = (10, 200),
        ["Glucose"]         = (40, 400),
        ["SleepScore"]      = (0, 100),
        ["RespirationRate"] = (6, 40),
    };

    private static readonly Random _rng = new();
    private static readonly object _rngLock = new(); // Random is not thread-safe

    /// <summary>
    /// Applies Laplace noise to <paramref name="rawValue"/> and returns the obfuscated value.
    /// The raw value should never be persisted after this call.
    /// </summary>
    public static double Obfuscate(double rawValue, string metricType)
    {
        if (!_config.TryGetValue(metricType, out var cfg))
            return rawValue; // Unknown metric — pass through unchanged; log in production

        double scale = cfg.Sensitivity / cfg.Epsilon;  // Laplace scale parameter b
        double noise = SampleLaplace(scale);
        double obfuscated = rawValue + noise;

        // Clamp to clinical bounds — noise could push values out of physiologically valid range
        if (_clinicalBounds.TryGetValue(metricType, out var bounds))
            obfuscated = Math.Clamp(obfuscated, bounds.Min, bounds.Max);

        return Math.Round(obfuscated, 1);
    }

    /// <summary>
    /// Sanity-checks a raw reading against clinical bounds before it enters the pipeline.
    /// Returns false for readings that are clearly sensor errors.
    /// </summary>
    public static bool IsPlausible(double value, string metricType) =>
        _clinicalBounds.TryGetValue(metricType, out var bounds)
        && value >= bounds.Min && value <= bounds.Max;

    /// <summary>
    /// Returns the Laplace scale parameter (b = sensitivity / epsilon) for a given metric.
    /// Useful for logging privacy budget consumption in production.
    /// </summary>
    public static double GetNoiseScale(string metricType) =>
        _config.TryGetValue(metricType, out var cfg) ? cfg.Sensitivity / cfg.Epsilon : 0;

    // --- Laplace sampling via inverse CDF ---
    //
    // Laplace CDF: F(x) = 0.5 + 0.5 * sign(x) * (1 - exp(-|x|/b))
    // Inverse:     x = -b * sign(u - 0.5) * ln(1 - 2|u - 0.5|)   where u ~ Uniform(0,1)
    //
    // This is the standard closed-form quantile function approach.
    // Avoids rejection sampling and box-muller approximations.
    private static double SampleLaplace(double scale)
    {
        double u;
        lock (_rngLock)
            u = _rng.NextDouble() - 0.5;  // u ∈ (-0.5, 0.5)

        // Guard against log(0) at the tails
        if (Math.Abs(u) >= 0.5 - 1e-10)
            u = Math.Sign(u) * (0.5 - 1e-10);

        return -scale * Math.Sign(u) * Math.Log(1.0 - 2.0 * Math.Abs(u));
    }
}
