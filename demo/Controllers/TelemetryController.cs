// Controllers/TelemetryController.cs

using HumanDigitalTwin.Core;
using HumanDigitalTwin.Infrastructure.Privacy;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Channels;

namespace HumanDigitalTwin.Controllers;

[ApiController]
[Route("api/telemetry")]
public class TelemetryController : ControllerBase
{
    private readonly Channel<BiometricPoint> _channel;
    private readonly TelemetryStore          _store;

    public TelemetryController(Channel<BiometricPoint> channel, TelemetryStore store)
    {
        _channel = channel;
        _store   = store;
    }

    /// <summary>
    /// Ingest a single biometric reading. Returns 202 immediately —
    /// the channel handles persistence asynchronously.
    /// </summary>
    [HttpPost("ingest")]
    public async Task<IActionResult> Ingest([FromBody] IngestRequest req)
    {
        var metricType = Enum.Parse<MetricType>(req.MetricType, ignoreCase: true);

        if (!DifferentialPrivacy.IsPlausible(req.Value, req.MetricType))
            return BadRequest(new { error = "Value outside plausible clinical range — rejected" });

        var obfuscated = DifferentialPrivacy.Obfuscate(req.Value, req.MetricType);

        var point = new BiometricPoint
        {
            UserId     = req.UserId,
            Time       = DateTime.UtcNow,
            MetricType = metricType,
            RawValue   = req.Value,
            Value      = obfuscated
        };

        await _channel.Writer.WriteAsync(point);
        return Accepted(new { messageId = point.Id, privacyApplied = true, obfuscatedValue = obfuscated });
    }

    /// <summary>Returns recent biometric readings for a user.</summary>
    [HttpGet("{userId}")]
    public IActionResult GetReadings(string userId, [FromQuery] int lastMinutes = 30, [FromQuery] string? metric = null)
    {
        var since   = DateTime.UtcNow.AddMinutes(-lastMinutes);
        var points  = _store.GetBiometrics(userId, since);

        if (!string.IsNullOrEmpty(metric) && Enum.TryParse<MetricType>(metric, true, out var mt))
            points = points.Where(p => p.MetricType == mt).ToList();

        return Ok(new
        {
            userId,
            lastMinutes,
            count  = points.Count,
            points = points.Select(p => new
            {
                time       = p.Time,
                metricType = p.MetricType.ToString(),
                value      = p.Value,
                privacy    = "laplace-noise-applied"
            })
        });
    }

    /// <summary>Returns aggregate stats — what the server "knows" after privacy protection.</summary>
    [HttpGet("{userId}/summary")]
    public IActionResult GetSummary(string userId)
    {
        var since  = DateTime.UtcNow.AddHours(-1);
        var points = _store.GetBiometrics(userId, since).ToList();

        var summary = points
            .GroupBy(p => p.MetricType)
            .Select(g => new
            {
                metric  = g.Key.ToString(),
                avg     = Math.Round(g.Average(p => p.Value), 1),
                min     = Math.Round(g.Min(p => p.Value),     1),
                max     = Math.Round(g.Max(p => p.Value),     1),
                count   = g.Count()
            });

        return Ok(new { userId, windowHours = 1, metrics = summary });
    }

    /// <summary>System-wide ingestion stats.</summary>
    [HttpGet("stats")]
    public IActionResult Stats() => Ok(new
    {
        totalBiometricPoints = _store.BiometricCount,
        totalDigitalEvents   = _store.EventCount,
        privacyMode          = "differential-privacy-laplace",
        storageMode          = "in-memory (demo) / TimescaleDB (production)"
    });
}

public record IngestRequest(string UserId, string MetricType, double Value);
