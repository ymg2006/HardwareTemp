// Copyright (c) HardwareMonitor. MIT license.
using System.Text.Json;

namespace HardwareMonitorExtension.Services;

/// <summary>One request-driven sampler. Slow hardware access never blocks the read-only pipe responder.</summary>
internal sealed class TemperatureSnapshotPump(Func<TemperatureSnapshot> sample) : IDisposable
{
    private Task<TemperatureMessage>? _pending;
    private byte[]? _payload;
    private DateTimeOffset _sampledAt;
    private DateTimeOffset _lastRequested;

    // Called serially by the pipe responder. The sampling task publishes only through its result.
    internal byte[] Read(DateTimeOffset now)
    {
        if (_pending is { IsCompleted: true })
        {
            try
            {
                var result = _pending.GetAwaiter().GetResult();
                _sampledAt = result.SampledAt;
                _payload = JsonSerializer.SerializeToUtf8Bytes(result);
            }
            catch { _payload = null; }
            _pending = null;
        }
        if (_pending is null && now - _lastRequested >= TimeSpan.FromSeconds(1))
        {
            _lastRequested = now;
            _pending = Task.Run(() =>
            {
                var snapshot = sample();
                return new TemperatureMessage(DateTimeOffset.UtcNow, [.. snapshot.Devices], [.. snapshot.Sensors]);
            });
        }
        // Never relabel an old hardware measurement with a newer timestamp.
        return _payload is not null && now - _sampledAt <= TimeSpan.FromSeconds(10) ? _payload :
            JsonSerializer.SerializeToUtf8Bytes(new TemperatureMessage(now, [], []));
    }

    public void Dispose()
    {
        // Finish the only in-flight read before disposing its hardware handles.
        try { _pending?.GetAwaiter().GetResult(); } catch { }
    }
}
