// Copyright (c) HardwareMonitor. MIT license.
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using HardwareMonitorExtension.Services;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;

if (args is ["--diagnose"])
{
    using var sensors = new SensorService();
    sensors.Initialize();
    using var identity = WindowsIdentity.GetCurrent();
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        IsSystem = identity.User?.IsWellKnown(WellKnownSidType.LocalSystemSid),
        IsElevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator),
        PawnIOVersion = PawnIo.Version?.ToString(),
        LibraryVersion = typeof(Computer).Assembly.GetName().Version?.ToString(),
        Snapshot = sensors.Sample(),
    }, new JsonSerializerOptions { WriteIndented = true }));
    return;
}
if (args is ["--pipe-probe"])
{
    Console.WriteLine(JsonSerializer.Serialize(TemperaturePipe.Read(), new JsonSerializerOptions { WriteIndented = true }));
    return;
}
if (args is ["--pipe-diagnose"])
{
    var started = System.Diagnostics.Stopwatch.StartNew();
    var snapshot = TemperaturePipe.Read(out var error);
    Console.WriteLine(JsonSerializer.Serialize(new { Error = error, ElapsedMilliseconds = started.ElapsedMilliseconds, Snapshot = snapshot }, new JsonSerializerOptions { WriteIndented = true }));
    return;
}
if (args is ["--serve-once"])
{
    TemperatureService.Serve(CancellationToken.None, once: true).GetAwaiter().GetResult();
    return;
}
ServiceBase.Run(new TemperatureService());

internal sealed class TemperatureService : ServiceBase
{
    private CancellationTokenSource? _stop;
    private Task? _worker;
    public TemperatureService() => ServiceName = TemperaturePipe.ServiceName;

    protected override void OnStart(string[] args)
    {
        _stop = new CancellationTokenSource();
        _worker = Task.Run(() => Serve(_stop.Token));
    }

    internal static async Task Serve(CancellationToken stop, bool once = false)
    {
        using var sensors = new SensorService();
        var initialized = false;
        using var snapshots = new TemperatureSnapshotPump(() =>
        {
            if (!initialized) { sensors.Initialize(); initialized = true; }
            return sensors.Sample();
        });
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.Read, AccessControlType.Allow));
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = NamedPipeServerStreamAcl.Create(TemperaturePipe.Name, PipeDirection.Out, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
                    4096, 4096, security);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                // Idle service waits in the kernel; slow hardware cannot hold the pipe open.
                var payload = snapshots.Read(DateTimeOffset.UtcNow);
                using var writeTimeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                writeTimeout.CancelAfter(TimeSpan.FromSeconds(2));
                await pipe.WriteAsync(payload, writeTimeout.Token).ConfigureAwait(false);
                if (once) return;
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                if (stop.IsCancellationRequested) break;
                await Task.Delay(250, stop).ConfigureAwait(false);
            }
        }
    }

    protected override void OnStop()
    {
        _stop?.Cancel();
        try { _worker?.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        _stop?.Dispose();
    }
}
