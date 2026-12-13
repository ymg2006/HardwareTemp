// Copyright (c) HardwareMonitor. MIT license.
using HardwareMonitorExtension.Services;

namespace HardwareMonitorExtension;

/// <summary>One read-only service client shared by the temperature list and combined native Dock widget.</summary>
public sealed partial class SensorHub : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private TemperatureSnapshot _snapshot = TemperatureSnapshot.Empty;
    private Task? _loop;
    private readonly Lock _gate = new();
    private bool _disposed;
    public event EventHandler? SnapshotUpdated;
    public TemperatureSnapshot Snapshot => Volatile.Read(ref _snapshot);
    public void Start()
    {
        lock (_gate)
        {
            if (!_disposed) _loop ??= Task.Run(RunAsync);
        }
    }

    private async Task RunAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                TemperatureSnapshot snapshot;
                try { snapshot = TemperaturePipe.Read() ?? new(Snapshot.Devices.Select(d => d with { Celsius = null }).ToArray()); }
                catch { snapshot = new(Snapshot.Devices.Select(d => d with { Celsius = null }).ToArray()); }
                Volatile.Write(ref _snapshot, snapshot);
                try { SnapshotUpdated?.Invoke(this, EventArgs.Empty); } catch { }
                await Task.Delay(1000, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        finally
        {
            lock (_gate) _stop.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _stop.Cancel();
            if (_loop is null) _stop.Dispose();
        }
    }
}
