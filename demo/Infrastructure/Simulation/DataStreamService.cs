// Infrastructure/Simulation/DataStreamService.cs
// Background service that continuously generates synthetic biometric data
// and digital events, simulating a developer's workday in accelerated time.
// Makes the demo self-running — no manual data entry needed.

using HumanDigitalTwin.Core;
using System.Threading.Channels;

namespace HumanDigitalTwin.Infrastructure.Simulation;

public class DataStreamService : BackgroundService
{
    private readonly Channel<BiometricPoint> _biometricChannel;
    private readonly Channel<DigitalEvent>   _eventChannel;
    private readonly BiometricSimulator      _sim;
    private readonly ILogger<DataStreamService> _log;

    private static readonly string[] Users    = ["alice", "bob", "carol"];
    private static readonly MetricType[] Types = [MetricType.HeartRate, MetricType.HRV, MetricType.Glucose];

    // Timing (accelerated for demo — production would match real sensor intervals)
    private static readonly TimeSpan BiometricInterval = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan EventInterval     = TimeSpan.FromSeconds(4);

    public DataStreamService(
        Channel<BiometricPoint>    biometricChannel,
        Channel<DigitalEvent>      eventChannel,
        BiometricSimulator         sim,
        ILogger<DataStreamService> log)
    {
        _biometricChannel = biometricChannel;
        _eventChannel     = eventChannel;
        _sim              = sim;
        _log              = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        Console.WriteLine("[36m[Stream]  [0mSynthetic data stream started — simulating 3 users...");

        // Fire both loops concurrently
        await Task.WhenAll(
            StreamBiometricsAsync(ct),
            StreamEventsAsync(ct)
        );
    }

    private async Task StreamBiometricsAsync(CancellationToken ct)
    {
        var rng = new Random();
        while (!ct.IsCancellationRequested)
        {
            foreach (var user in Users)
            {
                var type  = Types[rng.Next(Types.Length)];
                var point = _sim.GeneratePulse(user, type);
                await _biometricChannel.Writer.WriteAsync(point, ct);
            }
            await Task.Delay(BiometricInterval, ct);
        }
    }

    private async Task StreamEventsAsync(CancellationToken ct)
    {
        var rng = new Random();
        while (!ct.IsCancellationRequested)
        {
            // Only one event per interval — work events are less frequent than heartbeats
            var user = Users[rng.Next(Users.Length)];
            var evt  = _sim.GenerateEvent(user);
            await _eventChannel.Writer.WriteAsync(evt, ct);
            await Task.Delay(EventInterval, ct);
        }
    }
}
