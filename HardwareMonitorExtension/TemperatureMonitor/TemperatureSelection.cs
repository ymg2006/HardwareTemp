// Copyright (c) HardwareMonitor. MIT license.
using System.Text.Json;

namespace HardwareMonitorExtension.Services;

public sealed record TemperaturePreferences
{
    public string Mode { get; init; } = "summary";
    public string[] SelectedSensorIds { get; init; } = [];
    public string[] HiddenSensorIds { get; init; } = [];
    public Dictionary<string, string> SensorLabels { get; init; } = new(StringComparer.Ordinal);
    public bool Fahrenheit { get; init; }
    public double HotC { get; init; } = 80;
    public double CriticalC { get; init; } = 90;
}

/// <summary>One visibility policy for every view. Missing devices never mutate saved choices.</summary>
public static class TemperatureSelection
{
    public static readonly string[] Modes = ["summary", "highest_core", "average_core", "all_cores", "package", "gpu", "board", "custom"];
    public static string ModeLabel(string mode) => mode switch
    {
        "summary" => "Device temperatures", "highest_core" => "Highest CPU core", "average_core" => "Average CPU core",
        "all_cores" => "All CPU cores", "package" => "CPU package / Tctl / Tdie", "gpu" => "GPU temperatures",
        "board" => "Motherboard and storage", "custom" => "Custom sensors", _ => mode,
    };

    public static IReadOnlyList<ThermalSensor> Catalog(TemperatureSnapshot snapshot) => snapshot.Sensors.Count > 0 ? snapshot.Sensors :
        snapshot.Devices.Where(d => d.Celsius is not null).Select(d => new ThermalSensor(
            string.IsNullOrEmpty(d.SensorId) ? d.HardwareId + "/temperature" : d.SensorId,
            d.HardwareName + ": " + d.SensorName, d.Category switch { TemperatureCategory.CPU => "package", TemperatureCategory.GPU => "gpu", _ => "storage" }, d.Celsius!.Value)).ToArray();

    // Label fallback is safe only when both the old identifier is absent and the label is unique.
    public static bool Matches(string id, IReadOnlyList<ThermalSensor> catalog, IEnumerable<string> savedIds, IReadOnlyDictionary<string, string> labels)
    {
        var current = catalog.FirstOrDefault(s => s.Id == id);
        if (current is null) return savedIds.Contains(id, StringComparer.Ordinal);
        foreach (var saved in savedIds)
        {
            if (saved == id) return true;
            if (!catalog.Any(s => s.Id == saved) && labels.TryGetValue(saved, out var label) && label == current.Label && catalog.Count(s => s.Label == label) == 1) return true;
        }
        return false;
    }

    public static string[] AvailableModes(TemperatureSnapshot snapshot)
    {
        var catalog = Catalog(snapshot);
        var groups = catalog.Select(s => s.Group).ToHashSet(StringComparer.Ordinal);
        return Modes.Where(mode => mode switch
        {
            "summary" => snapshot.Devices.Any(d => d.Celsius is not null),
            "highest_core" or "average_core" or "all_cores" => groups.Contains("core"),
            "package" => groups.Contains("package"), "gpu" => groups.Contains("gpu"),
            "board" => groups.Contains("board") || groups.Contains("storage"), "custom" => catalog.Count > 0, _ => false,
        }).ToArray();
    }

    public static IReadOnlyList<ThermalSensor> Candidates(TemperatureSnapshot snapshot, TemperaturePreferences preferences)
    {
        var sensors = Catalog(snapshot);
        var cores = preferences.Mode is "highest_core" or "average_core" or "all_cores" ? sensors.Where(s => s.Group == "core").ToArray() : [];
        return preferences.Mode switch
        {
            "summary" => snapshot.Devices.Where(d => d.Celsius is not null).Select(d => new ThermalSensor(
                string.IsNullOrEmpty(d.SensorId) ? d.HardwareId + "/temperature" : d.SensorId,
                d.Category + ": " + d.HardwareName, d.Category switch { TemperatureCategory.CPU => "package", TemperatureCategory.GPU => "gpu", _ => "storage" }, d.Celsius!.Value)).ToArray(),
            "highest_core" => cores.Length == 0 ? [] : [cores.MaxBy(s => s.Celsius)!],
            "average_core" => cores.Length == 0 ? [] : [new("derived:average_core", "Average CPU core", "core", cores.Average(s => s.Celsius))],
            "all_cores" => cores,
            "package" => sensors.Where(s => s.Group == "package").ToArray(),
            "gpu" => sensors.Where(s => s.Group == "gpu").ToArray(),
            "board" => sensors.Where(s => s.Group is "board" or "storage").ToArray(),
            "custom" => sensors.Where(s => Matches(s.Id, sensors, preferences.SelectedSensorIds, preferences.SensorLabels)).ToArray(),
            _ => [],
        };
    }

    public static IReadOnlyList<ThermalSensor> Resolve(TemperatureSnapshot snapshot, TemperaturePreferences preferences)
    {
        var result = Candidates(snapshot, preferences);
        if (result.Count > 0) return result;
        foreach (var fallback in new[] { "package", "highest_core", "gpu", "board" })
        {
            result = Candidates(snapshot, preferences with { Mode = fallback });
            if (result.Count > 0) return result;
        }
        return Catalog(snapshot);
    }

    public static IReadOnlyList<ThermalSensor> Visible(TemperatureSnapshot snapshot, TemperaturePreferences preferences) =>
        Resolve(snapshot, preferences).Where(s => !Matches(s.Id, Catalog(snapshot), preferences.HiddenSensorIds, preferences.SensorLabels)).ToArray();
    public static IReadOnlyList<ThermalSensor> Restorable(TemperatureSnapshot snapshot) =>
        [.. Catalog(snapshot), .. Candidates(snapshot, new() { Mode = "average_core" })];
    public static string Format(double value, TemperaturePreferences preferences) => $"{Math.Round(preferences.Fahrenheit ? value * 9 / 5 + 32 : value)}°{(preferences.Fahrenheit ? "F" : "C")}";
    public static string Color(double value, TemperaturePreferences preferences) => value >= preferences.CriticalC ? "Attention" : value >= preferences.HotC ? "Warning" : "Default";
}

/// <summary>Atomic, user-action-only writes in the extension's existing settings directory.</summary>
internal sealed class TemperaturePreferencesStore
{
    private readonly string? _path;
    private readonly Lock _gate = new();
    private TemperaturePreferences _value = new();
    public TemperaturePreferences Value => Volatile.Read(ref _value);
    public event EventHandler? Changed;
    public TemperaturePreferencesStore(string? path = null)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        try
        {
            var value = JsonSerializer.Deserialize<TemperaturePreferences>(File.ReadAllText(path));
            if (value is not null && value.SelectedSensorIds is not null && value.HiddenSensorIds is not null && value.SensorLabels is not null &&
                value.SelectedSensorIds.All(id => !string.IsNullOrEmpty(id)) && value.HiddenSensorIds.All(id => !string.IsNullOrEmpty(id)) &&
                value.SensorLabels.All(pair => !string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value)) &&
                TemperatureSelection.Modes.Contains(value.Mode) && double.IsFinite(value.HotC) && double.IsFinite(value.CriticalC) &&
                value.HotC >= 0 && value.CriticalC >= value.HotC && value.CriticalC <= 150) _value = value;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
    }
    public void Update(TemperaturePreferences value)
    {
        lock (_gate)
        {
            var json = JsonSerializer.Serialize(value);
            if (json == JsonSerializer.Serialize(_value)) return;
            if (_path is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                File.WriteAllText(_path + ".tmp", json);
                File.Move(_path + ".tmp", _path, true);
            }
            Volatile.Write(ref _value, value);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
    public void SetHidden(ThermalSensor sensor, bool hidden, IReadOnlyList<ThermalSensor> catalog) => Set(sensor, hidden, catalog, false);
    public void SetSelected(ThermalSensor sensor, bool selected, IReadOnlyList<ThermalSensor> catalog) => Set(sensor, selected, catalog, true);
    private void Set(ThermalSensor sensor, bool enabled, IReadOnlyList<ThermalSensor> catalog, bool selection)
    {
        sensor = catalog.FirstOrDefault(current => current.Id == sensor.Id) ?? sensor;
        var value = Value;
        var ids = (selection ? value.SelectedSensorIds : value.HiddenSensorIds).Where(id =>
            id != sensor.Id && !(value.SensorLabels.TryGetValue(id, out var label) && label == sensor.Label && !catalog.Any(s => s.Id == id) && catalog.Count(s => s.Label == label) == 1)).ToList();
        if (enabled) ids.Add(sensor.Id);
        var labels = new Dictionary<string, string>(value.SensorLabels, StringComparer.Ordinal) { [sensor.Id] = sensor.Label };
        Update(selection ? value with { SelectedSensorIds = [.. ids], SensorLabels = labels } : value with { HiddenSensorIds = [.. ids], SensorLabels = labels });
    }
    public void RestoreDefaults() => Update(new());
}

/// <summary>Bounded session-only history; no sampling or retained data when the graph is closed.</summary>
internal sealed class TemperatureGraphSession
{
    private readonly Dictionary<string, Queue<double>> _values = new(StringComparer.Ordinal);
    public bool Active { get; private set; }
    public void Open() { _values.Clear(); Active = true; }
    public void Close() { Active = false; _values.Clear(); }
    public void Sample(IEnumerable<ThermalSensor> sensors)
    {
        if (!Active) return;
        var keep = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sensor in sensors)
        {
            keep.Add(sensor.Id);
            if (!_values.TryGetValue(sensor.Id, out var values)) _values[sensor.Id] = values = new();
            values.Enqueue(sensor.Celsius);
            if (values.Count > 60) values.Dequeue();
        }
        foreach (var id in _values.Keys.Where(id => !keep.Contains(id)).ToArray()) _values.Remove(id);
    }
    public double[] Values(string id) => _values.TryGetValue(id, out var values) ? values.ToArray() : [];
}
