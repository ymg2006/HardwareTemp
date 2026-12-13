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
    internal TemperaturePreferencesStore Preferences { get; private set; } = new();
    internal void ConfigurePreferences(string path)
    {
        Preferences = new(path);
        Preferences.Changed += (_, _) => SnapshotUpdated?.Invoke(Preferences, EventArgs.Empty);
    }
    public string Status { get; private set; } = "Connecting to temperature collector…";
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
                try
                {
                    var received = TemperaturePipe.Read();
                    Status = received is null ? "Waiting for temperature collector. If the service is missing, install or repair the complete setup (MSIX alone omits it). PawnIO alone cannot supply this widget." :
                        received.Sensors.Count == 0 && !received.Devices.Any(d => d.Celsius is not null) ? "Collector connected, but no thermal measurements were returned. Run the collector diagnostics." : "Temperature collector connected";
                    snapshot = received ?? TemperatureSnapshot.Empty;
                }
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
