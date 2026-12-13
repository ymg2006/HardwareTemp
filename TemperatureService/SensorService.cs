// Copyright (c) HardwareMonitor. MIT license.
using System.Management;
using LibreHardwareMonitor.Hardware;

namespace HardwareMonitorExtension.Services;

/// <summary>Collect CPU, GPU and drive temperatures on the hub's single sampling worker.</summary>
internal sealed class SensorService : IDisposable
{
    private IReadOnlyList<StorageTemperature.Drive> _storage = [];
    private readonly HashSet<string> _supportedDrives = new(StringComparer.Ordinal);
    private DateTimeOffset _lastStorage;
    private bool _missingCpu;
    private bool _watcherAttempted;
    private Computer? _computer;
    private ManagementEventWatcher? _watcher;
    private int _topologyChanged;
    private DateTimeOffset _lastOpen;

    public void Initialize()
    {
        OpenHardware();
        StartWatcher();
    }

    private void StartWatcher()
    {
        if (_watcherAttempted) return;
        _watcherAttempted = true;
        var watcher = new ManagementEventWatcher(new WqlEventQuery(
            "SELECT * FROM Win32_DeviceChangeEvent WHERE EventType = 2 OR EventType = 3"));
        try
        {
            watcher.EventArrived += (_, _) => Interlocked.Exchange(ref _topologyChanged, 1);
            watcher.Start();
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            watcher.Dispose();
        }
    }

    private void OpenHardware()
    {
        _lastOpen = DateTimeOffset.UtcNow;
        try { _computer?.Close(); } catch { }
        _computer = new Computer
        {
            IsCpuEnabled = true, IsGpuEnabled = true, IsStorageEnabled = true,
            IsMotherboardEnabled = true, IsMemoryEnabled = true,
            IsNetworkEnabled = false, IsBatteryEnabled = false,
        };
        try { _computer.Open(); }
        catch
        {
            try { _computer.Close(); } catch { }
            _computer = null;
        }
    }

    public TemperatureSnapshot Sample()
    {
        StartWatcher();
        if (Interlocked.Exchange(ref _topologyChanged, 0) != 0 ||
            ((_computer is null || _missingCpu) && DateTimeOffset.UtcNow - _lastOpen > TimeSpan.FromSeconds(30)))
        {
            OpenHardware();
            _lastStorage = DateTimeOffset.MinValue;
        }
        var devices = new List<TemperatureReading>();
        var thermal = new List<ThermalSensor>();
        if (_computer is not null)
        {
            foreach (var hardware in Enumerate(_computer.Hardware))
            {
                var category = CategoryOf(hardware.HardwareType);
                ISensor? selected = null;
                var priority = int.MaxValue;
                double? temperature = null;
                var firstThermal = thermal.Count;
                try
                {
                    hardware.Update();
                    foreach (var sensor in hardware.Sensors)
                    {
                        if (sensor.SensorType != SensorType.Temperature || !TemperaturePolicy.IsMeasurement(sensor.Name) || sensor.Value is not { } value ||
                            !TemperaturePolicy.IsValid(category ?? TemperatureCategory.CPU, value)) continue;
                        thermal.Add(new(sensor.Identifier.ToString(), $"{hardware.Name}: {sensor.Name}",
                            ThermalGroups.Classify(hardware.HardwareType.ToString(), sensor.Name), value));
                        if (category is null) continue;
                        var candidate = TemperaturePolicy.Priority(category.Value, sensor.Name);
                        if (candidate > priority || (candidate == priority && selected is not null &&
                            string.CompareOrdinal(sensor.Identifier.ToString(), selected.Identifier.ToString()) >= 0)) continue;
                        selected = sensor;
                        priority = candidate;
                        temperature = value;
                    }
                }
                catch
                {
                    // A driver failure shows unavailable, never an old or fabricated value.
                    selected = null;
                    temperature = null;
                    thermal.RemoveRange(firstThermal, thermal.Count - firstThermal);
                }
                if (category is not null) devices.Add(new(hardware.Identifier.ToString(), category.Value, hardware.Name,
                    selected?.Identifier.ToString() ?? string.Empty, selected?.Name ?? string.Empty, temperature));
            }
        }
        _missingCpu = !devices.Any(d => d.Category == TemperatureCategory.CPU && d.Celsius is not null);
        // Keep slower storage queries separate from the one-second CPU/GPU sampling cadence.
        {
            if (DateTimeOffset.UtcNow - _lastStorage >= TimeSpan.FromSeconds(10))
            {
                _lastStorage = DateTimeOffset.UtcNow;
                try { _storage = StorageTemperature.Read(); }
                catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
                { _storage = []; }
            }
            foreach (var disk in _storage)
            {
                var existing = devices.FindIndex(d => d.Category == TemperatureCategory.HDD &&
                    int.TryParse(d.HardwareId.AsSpan(d.HardwareId.LastIndexOf('/') + 1), out var index) && index == disk.Index);
                if (existing < 0) devices.Add(disk.Reading);
                else if (devices[existing].Celsius is null) devices[existing] = disk.Reading;
                else continue;
                if (disk.Reading.Celsius is { } value)
                    thermal.Add(new(disk.Reading.HardwareId + "/temperature", disk.Reading.HardwareName + ": Temperature", "storage", value));
            }
        }
        foreach (var device in devices)
            if (device.Category == TemperatureCategory.HDD && device.Celsius is not null) _supportedDrives.Add(device.HardwareId);
        // Unsupported USB bridges and virtual disks must not advertise temperatures they cannot read.
        devices.RemoveAll(d => d.Category == TemperatureCategory.HDD && d.Celsius is null && !_supportedDrives.Contains(d.HardwareId));
        _supportedDrives.RemoveWhere(id => !devices.Any(d => d.HardwareId == id));
        devices.Sort(static (a, b) => a.Category != b.Category
            ? a.Category.CompareTo(b.Category) : string.CompareOrdinal(a.HardwareId, b.HardwareId));
        return new(devices) { Sensors = thermal.OrderBy(s => s.Group, StringComparer.Ordinal).ThenBy(s => s.Id, StringComparer.Ordinal).ToArray() };
    }

    private static TemperatureCategory? CategoryOf(HardwareType type) => type switch
    {
        HardwareType.Cpu => TemperatureCategory.CPU,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => TemperatureCategory.GPU,
        HardwareType.Storage => TemperatureCategory.HDD,
        _ => null,
    };

    private static IEnumerable<IHardware> Enumerate(IEnumerable<IHardware> hardware)
    {
        foreach (var device in hardware)
        {
            yield return device;
            foreach (var child in Enumerate(device.SubHardware)) yield return child;
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        try { _computer?.Close(); } catch { }
    }
}
