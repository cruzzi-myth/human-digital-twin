// Program.cs — Human Digital Twin Observability Platform

using HumanDigitalTwin.Core;
using HumanDigitalTwin.Infrastructure.Correlation;
using HumanDigitalTwin.Infrastructure.Ingestion;
using HumanDigitalTwin.Infrastructure.ML;
using HumanDigitalTwin.Infrastructure.Simulation;
using System.Threading.Channels;

var builder = WebApplication.CreateBuilder(args);

// ── CHANNELS (non-blocking ingestion pipe) ───────────────────────────────────
// Unbounded channels so wearables never see backpressure from DB writes.
// Production: use BoundedChannel with DropWrite overflow strategy + dead-letter.
builder.Services.AddSingleton(Channel.CreateUnbounded<BiometricPoint>());
builder.Services.AddSingleton(Channel.CreateUnbounded<DigitalEvent>());

// ── CORE SERVICES ────────────────────────────────────────────────────────────
builder.Services.AddSingleton<TelemetryStore>();
builder.Services.AddSingleton<BiometricSimulator>();
builder.Services.AddSingleton<CorrelationEngine>();
builder.Services.AddSingleton<BurnoutScorer>();

// ── BACKGROUND WORKERS ───────────────────────────────────────────────────────
builder.Services.AddHostedService<TelemetryWorker>();     // drains channels → store
builder.Services.AddHostedService<DataStreamService>();   // synthetic data generator

// ── API ──────────────────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title       = "Human Digital Twin — Observability Platform",
        Version     = "v1",
        Description = "Real-time biometric correlation engine. Ingests HR, HRV, and glucose telemetry. " +
                      "Correlates physiological signals with digital work events (commits, meetings). " +
                      "Applies differential privacy (Laplace noise) before storage. " +
                      "Burnout prediction score computed locally — server only receives the score."
    });
});

builder.WebHost.UseUrls("http://localhost:5001");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Human Digital Twin v1");
    c.RoutePrefix = "swagger";
    c.DocumentTitle = "Human Digital Twin";
});

app.MapControllers();

// ── STARTUP BANNER ──────────────────────────────────────────────────────────
Console.WriteLine();
Console.WriteLine("[36m╔══════════════════════════════════════════════════════════════╗[0m");
Console.WriteLine("[36m║  Human Digital Twin — Observability Platform                ║[0m");
Console.WriteLine("[36m║  Real-Time Biometric Correlation · Privacy-First Design      ║[0m");
Console.WriteLine("[36m╚══════════════════════════════════════════════════════════════╝[0m");
Console.WriteLine();
Console.WriteLine("[32m  Swagger UI:   [0mhttp://localhost:5001/swagger");
Console.WriteLine("[32m  Ingest:       [0mPOST /api/telemetry/ingest");
Console.WriteLine("[32m  Readings:     [0mGET  /api/telemetry/{userId}");
Console.WriteLine("[32m  Timeline:     [0mGET  /api/correlation/{userId}/timeline");
Console.WriteLine("[32m  Correlation:  [0mGET  /api/correlation/{userId}/summary");
Console.WriteLine("[32m  Burnout:      [0mGET  /api/burnout/{userId}/assess");
Console.WriteLine("[32m  Risk:         [0mGET  /api/burnout/{userId}/risk");
Console.WriteLine();
Console.WriteLine("[33m  Demo users:   [0malice, bob, carol");
Console.WriteLine("[33m  Privacy:      [0mDifferential privacy (Laplace noise) applied on ingest");
Console.WriteLine("[33m  Data stream:  [0mSynthetic biometrics auto-generating every 800ms");
Console.WriteLine();

app.Run();
