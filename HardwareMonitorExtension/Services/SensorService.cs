// Copyright (c) HardwareMonitor. MIT license.

using System.Diagnostics;
using System.Management;
using LibreHardwareMonitor.Hardware;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// Enumerate all LibreHardwareMonitor sensors, including CPU, GPU, storage and motherboard metrics.
/// PawnIO device ACLs can deny normal-user access with 0x80070005.
/// The SYSTEM TempHelperServer supplies CPU temperatures in that case; see MergeElevatedCpuTemp.
/// </summary>
public sealed partial class SensorService : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _lhmReady;
    private Computer? _computer;
    private string _backendLabel = "Initializing";
    private bool _disposed;
    private int _sampleFailures;
    private ManagementEventWatcher? _deviceWatcher;
    private int _topologyChanged;

    public string BackendLabel => _backendLabel;
    public HistoryStore History { get; } = new(180);

    public async Task InitializeAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            _lhmReady = TryOpenLibreHardwareMonitor();
            _backendLabel = BuildBackendLabel(_lhmReady);
            StartDeviceNotifications();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void StartDeviceNotifications()
    {
        if (_deviceWatcher is not null) return;
        var watcher = new ManagementEventWatcher(new WqlEventQuery(
            "SELECT * FROM Win32_DeviceChangeEvent WHERE EventType = 2 OR EventType = 3"));
        try
        {
            // Coalesce arrival/removal bursts; reopen on the existing sampling loop, under its gate.
            watcher.EventArrived += (_, _) => Interlocked.Exchange(ref _topologyChanged, 1);
            watcher.Start();
            _deviceWatcher = watcher;
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            watcher.Dispose();
            // LHM still discovers sensors through its normal hardware collections.
        }
    }

    private static string BuildBackendLabel(bool lhm)
    {
        var pawn = PawnIoLocator.FindInstallDirectory();
        if (!lhm)
            return pawn is null ? "LHM initialization failed · PawnIO not installed" : "LHM initialization failed · PawnIO installed";
        return pawn is null
            ? "LibreHardwareMonitor (PawnIO not installed)"
            : "LibreHardwareMonitor + PawnIO installed";
    }

    private bool TryOpenLibreHardwareMonitor()
    {
        try
        {
            _computer?.Close();
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsStorageEnabled = true,
                IsMotherboardEnabled = true,
                IsMemoryEnabled = true,
                IsNetworkEnabled = true,
                IsBatteryEnabled = true,
            };
            _computer.Open();
            return true;
        }
        catch
        {
            _computer = null;
            return false;
        }
    }

    public async Task<SensorSnapshot> SampleAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<SensorReading> readings;
            var stale = false;
            if (Interlocked.Exchange(ref _topologyChanged, 0) != 0)
            {
                _lhmReady = TryOpenLibreHardwareMonitor();
                _backendLabel = BuildBackendLabel(_lhmReady);
            }

            if (_lhmReady && _computer is not null)
            {
                try
                {
                    readings = SampleFromLibreHardwareMonitor();
                    _sampleFailures = 0;
                }
                catch
                {
                    _sampleFailures++;
                    if (_sampleFailures >= 3)
                    {
                        // Reopen the hardware backend after repeated driver failures.
                        _lhmReady = TryOpenLibreHardwareMonitor();
                        _sampleFailures = 0;
                    }
                    readings = SampleFallback();
                    stale = true;
                }

                if (readings.Count == 0)
                {
                    readings = SampleFallback();
                    stale = true;
                }
            }
            else
            {
                readings = SampleFallback();
                stale = true;
            }

            PushHistory(readings);
            return new SensorSnapshot(DateTimeOffset.Now, readings, stale);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void PushHistory(IReadOnlyList<SensorReading> readings)
    {
        foreach (var r in readings)
        {
            if (double.IsFinite(r.Value))
                History.Push(r.Id, DateTimeOffset.UtcNow, r.Value);
        }
    }

    private List<SensorReading> SampleFromLibreHardwareMonitor()
    {
        var list = new List<SensorReading>();
        if (_computer is null) return list;

        foreach (var hardware in EnumerateHardware(_computer))
        {
            // Many power/current sensors need a second Update to obtain differential MSR samples.
            hardware.Update();
            foreach (var sub in hardware.SubHardware)
                sub.Update();
            hardware.Update();

            var loads = CollectLoads(hardware);
            foreach (var sensor in hardware.Sensors)
            {
                if (!sensor.Value.HasValue) continue;
                var v = sensor.Value.Value;
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;

                var kind = MapKind(sensor.SensorType);
                // Keep all finite readings, including Other; reject only clearly invalid temperatures.
                if (kind == SensorKind.Temperature && (v < -50 || v > 200))
                    continue;

                var group = MapGroup(hardware);
                var shortLabel = ShortLabel(hardware, sensor);
                string? mergedLoad = null;
                if (kind == SensorKind.Temperature && loads is { } total)
                    mergedLoad = $"{Math.Round(total.Value)}%";

                list.Add(new SensorReading(
                    Id: sensor.Identifier.ToString(),
                    Group: group,
                    Name: $"{hardware.Name} · {sensor.Name}",
                    Source: $"{hardware.HardwareType} / {sensor.SensorType}",
                    Kind: kind,
                    Value: v,
                    Unit: UnitOf(kind, sensor),
                    HardwareName: hardware.Name,
                    ShortLabel: shortLabel,
                    MergedLoadText: mergedLoad)
                {
                    HardwareId = hardware.Identifier.ToString(),
                    Category = MapCategory(hardware),
                    MergedLoadSensorId = kind == SensorKind.Temperature ? loads?.Id : null,
                });
            }
        }

        // Provide CPU load through the performance counter when LHM has no reading.
        if (!list.Any(s => s.Kind == SensorKind.Load && s.Group == "CPU"))
        {
            var cpuLoad = TryReadCpuCounter();
            if (cpuLoad is not null)
            {
                list.Add(new SensorReading(
                    "perf:cpu-total",
                    "CPU",
                    "CPU load",
                    "PerformanceCounter",
                    SensorKind.Load,
                    cpuLoad.Value,
                    "%",
                    "CPU",
                    "CPU",
                    null));
            }
        }

        // Estimate CPU power from load and TDP when the driver supplies no usable power reading.
        FixupCpuPower(list);
        // Merge the helper CPU Tctl reading when normal-user LHM/PawnIO cannot supply it.
        MergeElevatedCpuTemp(list);

        return Sort(list);
    }

    private static void MergeElevatedCpuTemp(List<SensorReading> list)
    {
        var elevated = ElevatedTempHelper.TryReadCpuTemperature();

        if (elevated is null or < 1 or > 150)
        {
            // Without helper data, normal-user AMD temperature readings can be zero because SMN access needs a kernel driver.
            // Discard those invalid readings to avoid displaying a misleading 0 degrees Celsius.
            list.RemoveAll(s =>
                s.Kind == SensorKind.Temperature &&
                s.Group == "CPU" &&
                s.Value <= 0);
            return;
        }

        // Prefer Package/Tctl/Tdie, then the first CPU temperature, otherwise add a new reading.
        var idx = list.FindIndex(s =>
            s.Kind == SensorKind.Temperature && s.Group == "CPU" &&
            (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
             s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
             s.Name.Contains("Tdie", StringComparison.OrdinalIgnoreCase)));
        if (idx < 0)
            idx = list.FindIndex(s =>
                s.Kind == SensorKind.Temperature && s.Group == "CPU");

        if (idx >= 0)
        {
            list[idx] = list[idx] with
            {
                Value = elevated.Value,
                Source = list[idx].Source + " · admin-helper",
            };
        }
        else
        {
            list.Add(new SensorReading(
                "helper:cpu-tctl",
                "CPU",
                "CPU package temperature (Tctl)",
                "Elevated helper · LHM",
                SensorKind.Temperature,
                elevated.Value,
                "°C",
                "CPU",
                "CPU package",
                null));
        }
    }

    private static void FixupCpuPower(List<SensorReading> list)
    {
        var load = list.FirstOrDefault(s => s.Kind == SensorKind.Load && s.Group == "CPU")?.Value ?? 15.0;
        var cpuPower = list
            .Where(s => s.Kind == SensorKind.Power && s.Group == "CPU")
            .ToList();

        var hasReal = cpuPower.Any(p => p.Value > 0.5);
        if (hasReal) return;

        const double tdp = 65.0;
        const double idle = 12.0;
        var est = Math.Round(idle + tdp * (load / 100.0) * 0.92, 1);

        if (cpuPower.Count > 0)
        {
            // Replace unusable zero power readings with the estimate.
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].Kind == SensorKind.Power && list[i].Group == "CPU" && list[i].Value <= 0.5)
                {
                    list[i] = list[i] with
                    {
                        Value = est,
                        Unit = "W",
                        Source = list[i].Source + " · est(load×TDP)",
                        Name = list[i].Name.Contains("estimated") ? list[i].Name : list[i].Name + " (estimated)",
                    };
                }
            }
        }
        else
        {
            list.Add(new SensorReading(
                "est:cpu-ppt",
                "CPU",
                "CPU package power (estimated)",
                "Estimated · load×TDP65",
                SensorKind.Power,
                est,
                "W",
                "CPU",
                "CPU power",
                null));
        }
    }

    private static IEnumerable<IHardware> EnumerateHardware(Computer computer)
    {
        foreach (var hw in computer.Hardware)
        {
            yield return hw;
            foreach (var sub in hw.SubHardware)
                yield return sub;
        }
    }

    private static (double Value, string Id)? CollectLoads(IHardware hardware)
    {
        (double Value, string Id)? total = null;
        foreach (var s in hardware.Sensors)
        {
            if (s.SensorType != SensorType.Load || !s.Value.HasValue || !float.IsFinite(s.Value.Value))
                continue;
            var name = s.Name;
            if (name.Contains("Total", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("GPU", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Memory", StringComparison.OrdinalIgnoreCase))
            {
                total = (s.Value.Value, s.Identifier.ToString());
            }
        }

        return total;
    }

    private static SensorKind MapKind(SensorType type) => type switch
    {
        SensorType.Temperature => SensorKind.Temperature,
        SensorType.Load => SensorKind.Load,
        SensorType.Clock => SensorKind.Clock,
        SensorType.Power => SensorKind.Power,
        SensorType.Fan => SensorKind.Fan,
        SensorType.Throughput => SensorKind.Throughput,
        SensorType.Data or SensorType.SmallData => SensorKind.Data,
        SensorType.Current => SensorKind.Current,
        SensorType.Voltage => SensorKind.Voltage,
        SensorType.Level => SensorKind.Level,
        SensorType.Flow => SensorKind.Flow,
        SensorType.Control => SensorKind.Control,
        SensorType.Factor => SensorKind.Factor,
        SensorType.Energy => SensorKind.Energy,
        SensorType.Noise => SensorKind.Noise,
        SensorType.TimeSpan => SensorKind.TimeSpan,
        _ => SensorKind.Other,
    };

    private static string UnitOf(SensorKind kind, ISensor? sensor = null) => kind switch
    {
        SensorKind.Temperature => "°C",
        SensorKind.Load => "%",
        SensorKind.Clock => "MHz",
        SensorKind.Power => "W",
        SensorKind.Fan => "RPM",
        SensorKind.Data => sensor?.Name.Contains("Total", StringComparison.OrdinalIgnoreCase) == true ? "MB" : "MB/s",
        SensorKind.Voltage => "V",
        SensorKind.Current => "A",
        SensorKind.Throughput => "B/s",
        SensorKind.Level => "%",
        SensorKind.Flow => "L/h",
        SensorKind.Control => "%",
        SensorKind.Factor => string.Empty,
        SensorKind.Energy => "mWh",
        SensorKind.Noise => "dBA",
        SensorKind.TimeSpan => "s",
        _ => string.Empty,
    };

    private static HardwareCategory MapCategory(IHardware hardware) => hardware.HardwareType switch
    {
        HardwareType.Cpu => HardwareCategory.CPU,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => HardwareCategory.GPU,
        HardwareType.Storage => HardwareCategory.Storage,
        HardwareType.Motherboard or HardwareType.SuperIO => HardwareCategory.Motherboard,
        HardwareType.Memory => HardwareCategory.Memory,
        HardwareType.Battery => HardwareCategory.Battery,
        HardwareType.Network => HardwareCategory.Network,
        _ => hardware.Parent is null ? HardwareCategory.Other : MapCategory(hardware.Parent),
    };

    private static string MapGroup(IHardware hardware) => hardware.HardwareType switch
    {
        HardwareType.Cpu => "CPU",
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "GPU",
        HardwareType.Storage => "Storage",
        HardwareType.Motherboard => "Motherboard",
        HardwareType.Memory => "Memory",
        HardwareType.Battery => "Battery",
        HardwareType.Network => "Network",
        _ => hardware.HardwareType.ToString(),
    };

    private static string ShortLabel(IHardware hardware, ISensor sensor)
    {
        var prefix = hardware.HardwareType switch
        {
            HardwareType.Cpu => "CPU",
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "GPU",
            HardwareType.Storage => "SSD",
            HardwareType.Motherboard => "MB",
            HardwareType.Memory => "RAM",
            HardwareType.Battery => "BAT",
            _ => "HW",
        };

        var n = sensor.Name;
        if (n.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("Tdie", StringComparison.OrdinalIgnoreCase))
            return $"{prefix} Package";
        if (n.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("Junction", StringComparison.OrdinalIgnoreCase))
            return $"{prefix} Hot spot";
        if (n.Equals("Total", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("CPU Total", StringComparison.OrdinalIgnoreCase) ||
            n.Equals("Core", StringComparison.OrdinalIgnoreCase) && hardware.HardwareType == HardwareType.Cpu)
            return prefix;
        if (n.Contains("Temperature", StringComparison.OrdinalIgnoreCase) && hardware.HardwareType == HardwareType.Storage)
            return $"{prefix} Temperature";

        return $"{prefix} {Truncate(n, 18)}";
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..(max - 1)] + "…";

    private static double? TryReadCpuCounter()
    {
        try
        {
            using var cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            cpu.NextValue();
            Thread.Sleep(50);
            return Math.Clamp(cpu.NextValue(), 0, 100);
        }
        catch
        {
            return null;
        }
    }

    private static List<SensorReading> SampleFallback()
    {
        var list = new List<SensorReading>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\WMI",
                "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            foreach (ManagementObject obj in searcher.Get())
            {
                var raw = Convert.ToDouble(obj["CurrentTemperature"], System.Globalization.CultureInfo.InvariantCulture);
                var c = raw / 10.0 - 273.15;
                if (c is < -50 or > 200) continue;
                var name = obj["InstanceName"]?.ToString() ?? "ACPI";
                list.Add(new SensorReading(
                    $"acpi:{name}",
                    "Motherboard",
                    $"ACPI thermal zone {name}",
                    "WMI · MSAcpi_ThermalZoneTemperature",
                    SensorKind.Temperature,
                    c,
                    "°C",
                    name,
                    "ACPI",
                    null));
            }
        }
        catch
        {
            // ignore
        }

        var load = TryReadCpuCounter();
        if (load is not null)
        {
            list.Add(new SensorReading(
                "perf:cpu-total",
                "CPU",
                "CPU load",
                "PerformanceCounter",
                SensorKind.Load,
                load.Value,
                "%",
                "CPU",
                "CPU",
                null));
        }

        if (list.Count == 0)
        {
            list.Add(new SensorReading(
                "status:none",
                "Status",
                "Unable to read sensors",
                "Check PawnIO installation / administrator permissions",
                SensorKind.Other,
                0,
                string.Empty,
                "—",
                "No data",
                null));
        }

        return list;
    }

    /// <summary>Sort by temperature, load, then hardware group and name.</summary>
    private static List<SensorReading> Sort(List<SensorReading> list)
    {
        static int KindRank(SensorKind k) => k switch
        {
            SensorKind.Temperature => 0,
            SensorKind.Load => 1,
            SensorKind.Power => 2,
            SensorKind.Fan => 3,
            SensorKind.Clock => 4,
            _ => 5,
        };

        static int GroupRank(string g) => g switch
        {
            "CPU" => 0,
            "GPU" => 1,
            "Storage" => 2,
            "Motherboard" => 3,
            "Memory" => 4,
            _ => 9,
        };

        return list
            .OrderBy(s => KindRank(s.Kind))
            .ThenBy(s => GroupRank(s.Group))
            .ThenBy(s => s.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _deviceWatcher?.Dispose();
        try
        {
            _computer?.Close();
        }
        catch
        {
            // ignore
        }

        _gate.Dispose();
    }
}
