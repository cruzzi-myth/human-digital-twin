// Controllers/CorrelationController.cs

using HumanDigitalTwin.Core;
using HumanDigitalTwin.Infrastructure.Correlation;
using Microsoft.AspNetCore.Mvc;

namespace HumanDigitalTwin.Controllers;

[ApiController]
[Route("api/correlation")]
public class CorrelationController : ControllerBase
{
    private readonly CorrelationEngine _engine;
    private readonly TelemetryStore    _store;

    public CorrelationController(CorrelationEngine engine, TelemetryStore store)
    {
        _engine = engine;
        _store  = store;
    }

    /// <summary>
    /// Sliding window correlation: for each event of the given type,
    /// compute the average HR and HRV in the surrounding time window.
    /// This is the core "Human DataDog" insight engine.
    /// </summary>
    [HttpGet("{userId}/windows")]
    public IActionResult GetWindows(
        string userId,
        [FromQuery] string eventType     = "MeetingStart",
        [FromQuery] int    lookbackMins  = 15,
        [FromQuery] int    forwardMins   = 15)
    {
        if (!Enum.TryParse<EventType>(eventType, true, out var et))
            return BadRequest(new { error = $"Unknown event type: {eventType}" });

        var windows = _engine.ComputeWindows(userId, et, lookbackMins, forwardMins);
        return Ok(new { userId, eventType, lookbackMins, forwardMins, windows });
    }

    /// <summary>Summary correlation across all event types for a user.</summary>
    [HttpGet("{userId}/summary")]
    public IActionResult GetSummary(string userId)
    {
        var eventTypes = new[] { EventType.MeetingStart, EventType.GitCommit, EventType.DeepWorkSession };
        var summaries  = eventTypes.Select(et => _engine.Summarize(userId, et));

        return Ok(new
        {
            userId,
            note    = "HRV drop % relative to session baseline. Positive = stress, Negative = recovery.",
            results = summaries
        });
    }

    /// <summary>Timeline: biometrics and digital events interleaved, for charting.</summary>
    [HttpGet("{userId}/timeline")]
    public IActionResult GetTimeline(string userId, [FromQuery] int lastMinutes = 60)
    {
        var since      = DateTime.UtcNow.AddMinutes(-lastMinutes);
        var biometrics = _store.GetBiometrics(userId, since);
        var events     = _store.GetEvents(userId, since);

        return Ok(new
        {
            userId,
            lastMinutes,
            biometrics = biometrics.Select(b => new
            {
                time   = b.Time,
                type   = b.MetricType.ToString(),
                value  = b.Value
            }),
            events = events.Select(e => new
            {
                time      = e.Time,
                eventType = e.EventType.ToString(),
                metadata  = e.Metadata
            })
        });
    }
}
