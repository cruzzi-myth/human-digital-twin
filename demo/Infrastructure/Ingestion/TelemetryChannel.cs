// Infrastructure/Ingestion/TelemetryChannel.cs
// Non-blocking ingestion pipe using System.Threading.Channels.
//
// Why Channels?
// A wearable device sends thousands of heartbeats per minute.
// Writing directly to a database on each request creates back-pressure
// that causes the device to drop readings.
//
// The Channel decouples ingestion (fast, 202 Accepted immediately)
// from persistence (async, background worker). The API never blocks
// waiting for a DB write — the producer writes to the channel and returns
// in microseconds. The consumer drains it at its own pace.

using HumanDigitalTwin.Core;
using System.Threading.Channels;

namespace HumanDigitalTwin.Infrastructure.Ingestion;

public class TelemetryWorker : BackgroundService
{
    private readonly Channel<BiometricPoint> _biometricChannel;
    private readonly Channel<DigitalEvent>   _eventChannel;
    private readonly TelemetryStore          _store;
    private readonly ILogger<TelemetryWorker> _log;

    // Running counters for the dashboard
    public long TotalIngested  { get; private set; }
    public long TotalEvents    { get; private set; }
    public long DroppedPoints  { get; private set; }

    public TelemetryWorker(
        Channel<BiometricPoint>   biometricChannel,
        Channel<DigitalEvent>     eventChannel,
        TelemetryStore            store,
        ILogger<TelemetryWorker>  log)
    {
        _biometricChannel = biometricChannel;
        _eventChannel     = eventChannel;
        _store            = store;
        _log              = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        Console.WriteLine("[36m[Channel] [0mTelemetry worker started — draining ingestion pipe...");

        // Run both consumers concurrently
        await Task.WhenAll(
            DrainBiometricsAsync(ct),
            DrainEventsAsync(ct)
        );
    }

    private async Task DrainBiometricsAsync(CancellationToken ct)
    {
        await foreach (var point in _biometricChannel.Reader.ReadAllAsync(ct))
        {
            _store.AddBiometric(point);
            TotalIngested++;

            if (TotalIngested % 50 == 0)
                Console.WriteLine($"[36m[Channel] [0m📡 {TotalIngested} biometric points ingested | HR:{point.Value:F1} ({point.MetricType})");
        }
    }

    private async Task DrainEventsAsync(CancellationToken ct)
    {
        await foreach (var evt in _eventChannel.Reader.ReadAllAsync(ct))
        {
            _store.AddEvent(evt);
            TotalEvents++;
            Console.WriteLine($"[35m[Event]   [0m🔔 {evt.EventType} — {evt.Metadata}");
        }
    }
}
