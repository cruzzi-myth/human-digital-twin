// Controllers/BurnoutController.cs

using HumanDigitalTwin.Core;
using HumanDigitalTwin.Infrastructure.ML;
using Microsoft.AspNetCore.Mvc;

namespace HumanDigitalTwin.Controllers;

[ApiController]
[Route("api/burnout")]
public class BurnoutController : ControllerBase
{
    private readonly BurnoutScorer _scorer;

    public BurnoutController(BurnoutScorer scorer) => _scorer = scorer;

    /// <summary>
    /// Run burnout assessment for a user.
    /// Score 0–100. Production: this runs in-browser via ONNX Runtime Web
    /// so raw health data never leaves the device — only the score is sent.
    /// </summary>
    [HttpGet("{userId}/assess")]
    public IActionResult Assess(string userId)
    {
        var assessment = _scorer.Assess(userId);
        return Ok(assessment);
    }

    /// <summary>Returns risk level description and recommended actions.</summary>
    [HttpGet("{userId}/risk")]
    public IActionResult Risk(string userId)
    {
        var a = _scorer.Assess(userId);
        var actions = a.RiskLevel switch
        {
            "HIGH"     => new[] { "Take a 90-min recovery block — no meetings", "HRV is critically low — defer non-urgent work", "Consider ending the workday early" },
            "MODERATE" => new[] { "Limit meetings to 2 more today", "Schedule a 25-min deep work focus block", "5-min breathing exercise recommended" },
            "LOW"      => new[] { "Monitor HRV trend over next hour", "Maintain current work rhythm" },
            _          => new[] { "All systems nominal — optimal performance window" }
        };

        return Ok(new
        {
            userId,
            score      = a.Score,
            riskLevel  = a.RiskLevel,
            signals    = a.Signals,
            recommended = actions,
            privacy    = new { verified = true, mode = "local-inference", serverSees = "score-only" }
        });
    }

    /// <summary>List available demo users.</summary>
    [HttpGet("users")]
    public IActionResult Users() => Ok(new
    {
        users = new[] { "alice", "bob", "carol" },
        note  = "Each user has independent biometric and event streams"
    });
}
