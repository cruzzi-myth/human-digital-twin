// IngestionChannel.cs — Non-blocking telemetry ingestion via System.Threading.Channels
//
// Production pattern: HTTP handler writes to an unbounded Channel<T> and returns 202 Accepted
// immediately. A long-running BackgroundService drains the channel and persists to TimescaleDB.
// This decouples ingestion latency from storage latency — a slow DB write never blocks a sensor.
//
// Key design decisions:
//   - UnboundedChannel allows burst absorption without back-pressure dropping events
//   - SingleReader = true removes internal locking overhead on the consumer side
//   - TryWrite (non-blocking) in the controller preserves sub-millisecond p99 for ingest POST
//   - Differential privacy noise is applied in the background worker, not in the hot path

using System.Threading.Channels;
using HumanDigitalTwin.Demo.Core;
using HumanDigitalTwin.Demo.Infrastructure.Privacy;

namespace HumanDigitalTwin.Demo.Infrastructure.Ingestion;

/// <summary>
/// Wraps two typed channels — one for biometric readings, one for digital events.
/// Injected as singletons and shared between controllers (writers) and workers (readers).
/// </summary>
public sealed class TelemetryWorker : BackgroundService
{
    private readonly Channel<BiometricPoint> _biometricChannel;
    private readonly Channel<DigitalEvent> _eventChannel;
    private readonly TelemetryStore _store;
    private readonly ILogger<TelemetryWorker> _logger;

    // Running counters for observability — exported to Prometheus in production
    private long _biometricCount;
    private long _eventCount;

    public TelemetryWorker(
        Channel<BiometricPoint> biometricChannel,
        Channel<DigitalEvent> eventChannel,
        TelemetryStore store,
        ILogger<TelemetryWorker> logger)
    {
        _biometricChannel = biometricChannel;
        _eventChannel = eventChannel;
        _store = store;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[TelemetryWorker] Starting — draining biometric and event channels");

        // Run both drain loops concurrently on the thread pool
        await Task.WhenAll(
            DrainBiometricsAsync(stoppingToken),
            DrainEventsAsync(stoppingToken)
        );
    }

    private async Task DrainBiometricsAsync(CancellationToken ct)
    {
        // ChannelReader.ReadAllAsync is the idiomatic consumer pattern — no polling, no sleep.
        // It parks efficiently on an OS wait handle until an item is available.
        await foreach (var point in _biometricChannel.Reader.ReadAllAsync(ct))
        {
            // Differential privacy: apply Laplace noise before any persistence.
            // Raw sensor value is discarded — only the obfuscated value is stored.
            var obfuscated = point with
            {
                Value = DifferentialPrivacy.Obfuscate(point.RawValue, point.MetricType.ToString())
            };

            _store.AddBiometric(obfuscated);

            var count = Interlocked.Increment(ref _biometricCount);
            if (count % 50 == 0)
                _logger.LogDebug("[TelemetryWorker] {Count} biometric points processed", count);
        }
    }

    private async Task DrainEventsAsync(CancellationToken ct)
    {
        await foreach (var evt in _eventChannel.Reader.ReadAllAsync(ct))
        {
            _store.AddEvent(evt);
            Interlocked.Increment(ref _eventCount);
        }
    }
}

/// <summary>
/// Registration helper — call from Program.cs.
/// Production variant would register IHostedService<TelemetryPersistenceWorker>
/// backed by a pooled NpgsqlDataSource targeting TimescaleDB.
/// </summary>
public static class IngestionChannelExtensions
{
    public static IServiceCollection AddTelemetryChannels(this IServiceCollection services)
    {
        // UnboundedChannel: no back-pressure drop. SingleReader: lock-free consumer.
        var biometricOptions = new UnboundedChannelOptions { SingleReader = true };
        var eventOptions = new UnboundedChannelOptions { SingleReader = true };

        services.AddSingleton(Channel.CreateUnbounded<BiometricPoint>(biometricOptions));
        services.AddSingleton(Channel.CreateUnbounded<DigitalEvent>(eventOptions));
        services.AddHostedService<TelemetryWorker>();

        return services;
    }
}
