using System.Text.Json;

namespace HardwareMonitorExtension.Services;

public enum SensorView { CommandPalette, Dock, WebDashboard }
public enum HardwareCategory { CPU, GPU, Storage, Motherboard, Memory, Battery, Network, Other }
public enum VisibilitySensorType { Temperature, Load, Power, Voltage, Current, ClockSpeed, FanSpeed, DataTransferRate, Other }

public sealed record SensorDescriptor(string Id, string HardwareId, HardwareCategory Category,
    VisibilitySensorType Type, string Name, string HardwareName);

/// <summary>Presentation-only rules. Missing rules always mean visible; discovery never changes rules.</summary>
public sealed class SensorVisibilityStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private State _state;
    private readonly Dictionary<SensorView, (IReadOnlyList<SensorReading> Input, IReadOnlyList<SensorReading> Output)> _filtered = new();
    private static readonly string[] CategoryKeys = Enum.GetValues<HardwareCategory>().Select(c => $"category:{c}").ToArray();
    private static readonly string[] TypeKeys = Enum.GetValues<VisibilitySensorType>().Select(t => $"type:{t}").ToArray();
    public string? LoadError { get; private set; }
    public event EventHandler? Changed;
    public event EventHandler? CatalogChanged;

    public SensorVisibilityStore(string path)
    {
        _path = path;
        _state = new State();
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<State>(File.ReadAllText(path));
                if (loaded is null || loaded.Hidden is null || loaded.Catalog is null ||
                    loaded.Hidden.Values.Any(v => v is null) || loaded.Catalog.Values.Any(v => v is null ||
                        !Enum.IsDefined(v.Category) || !Enum.IsDefined(v.Type) || string.IsNullOrEmpty(v.Id)))
                    throw new JsonException("Invalid visibility preferences.");
                _state = loaded;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LoadError = "Visibility preferences could not be loaded. All sensors are shown until you save new preferences. The original file will be backed up.";
        }
    }

    public SensorDescriptor[] Catalog
    {
        get { lock (_gate) return _state.Catalog.Values.ToArray(); }
    }

    public static VisibilitySensorType TypeOf(SensorKind kind) => kind switch
    {
        SensorKind.Temperature => VisibilitySensorType.Temperature,
        SensorKind.Load => VisibilitySensorType.Load,
        SensorKind.Power => VisibilitySensorType.Power,
        SensorKind.Voltage => VisibilitySensorType.Voltage,
        SensorKind.Current => VisibilitySensorType.Current,
        SensorKind.Clock => VisibilitySensorType.ClockSpeed,
        SensorKind.Fan => VisibilitySensorType.FanSpeed,
        SensorKind.Throughput => VisibilitySensorType.DataTransferRate,
        _ => VisibilitySensorType.Other,
    };

    public static SensorDescriptor Describe(SensorReading s) =>
        new(s.Id, s.HardwareId, s.Category, TypeOf(s.Kind), s.Name, s.HardwareName);

    public void Discover(IReadOnlyList<SensorReading> sensors)
    {
        var changed = false;
        lock (_gate)
        {
            foreach (var s in sensors)
            {
                if (_state.Catalog.TryGetValue(s.Id, out var existing) && existing.HardwareId == s.HardwareId &&
                    existing.Category == s.Category && existing.Type == TypeOf(s.Kind) &&
                    existing.Name == s.Name && existing.HardwareName == s.HardwareName) continue;
                _state.Catalog[s.Id] = Describe(s);
                changed = true;
            }
            // Catalog changes are persisted only when a preference is edited. Sampling never writes preferences.
        }
        if (changed) CatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Enabled(SensorView view, string key)
    {
        lock (_gate) return !_state.Hidden.TryGetValue(view, out var hidden) || !hidden.Contains(key);
    }

    public static string CategoryKey(HardwareCategory category) => CategoryKeys[(int)category];
    public static string TypeKey(VisibilitySensorType type) => TypeKeys[(int)type];
    public static string SensorKey(string id) => id;

    private bool Visible(SensorView view, HardwareCategory category, VisibilitySensorType type, string id) =>
        !_state.Hidden.TryGetValue(view, out var hidden) ||
        (!hidden.Contains(CategoryKey(category)) && !hidden.Contains(TypeKey(type)) && !hidden.Contains(SensorKey(id)));

    public bool IsVisible(SensorView view, SensorReading sensor)
    {
        lock (_gate)
            return Visible(view, sensor.Category, TypeOf(sensor.Kind), sensor.Id);
    }

    public bool IsVisible(SensorView view, string id)
    {
        lock (_gate) return _state.Catalog.TryGetValue(id, out var s)
            ? Visible(view, s.Category, s.Type, s.Id) : Enabled(view, SensorKey(id));
    }

    public bool CanShowMergedLoad(SensorView view, SensorReading sensor)
    {
        lock (_gate)
            return Visible(view, sensor.Category, VisibilitySensorType.Load, sensor.MergedLoadSensorId ?? string.Empty);
    }

    public IReadOnlyList<SensorReading> Filter(SensorView view, IReadOnlyList<SensorReading> sensors)
    {
        lock (_gate)
        {
            if (!_state.Hidden.TryGetValue(view, out var rules) || rules.Count == 0) return sensors;
            if (_filtered.TryGetValue(view, out var cached) && ReferenceEquals(cached.Input, sensors)) return cached.Output;
            List<SensorReading>? result = null;
            for (var i = 0; i < sensors.Count; i++)
            {
                if (Visible(view, sensors[i].Category, TypeOf(sensors[i].Kind), sensors[i].Id)) result?.Add(sensors[i]);
                else if (result is null)
                {
                    result = new List<SensorReading>(sensors.Count);
                    for (var j = 0; j < i; j++) result.Add(sensors[j]);
                }
            }
            IReadOnlyList<SensorReading> output = result is null ? sensors : result;
            _filtered[view] = (sensors, output);
            return output;
        }
    }

    public void Set(SensorView view, IEnumerable<(string Key, bool Enabled)> changes)
    {
        lock (_gate)
        {
            var hidden = _state.Hidden.TryGetValue(view, out var previous)
                ? new HashSet<string>(previous, StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, enabled) in changes)
                if (enabled) hidden.Remove(key); else hidden.Add(key);
            if (previous is null ? hidden.Count == 0 : previous.SetEquals(hidden)) return;
            Commit(view, hidden);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SelectAll(SensorView view) => Reset(view);
    public void RestoreDefaults(SensorView view) => Reset(view);
    public void DeselectAll(SensorView view)
    {
        lock (_gate)
        {
            var hidden = CategoryKeys.ToHashSet(StringComparer.Ordinal);
            if (_state.Hidden.TryGetValue(view, out var previous) && previous.SetEquals(hidden)) return;
            Commit(view, hidden);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Reset(SensorView view)
    {
        lock (_gate)
        {
            if (!_state.Hidden.TryGetValue(view, out var hidden) || hidden.Count == 0) return;
            Commit(view, []);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Commit(SensorView view, HashSet<string> hidden)
    {
        var next = new State
        {
            Catalog = _state.Catalog,
            Hidden = new Dictionary<SensorView, HashSet<string>>(_state.Hidden) { [view] = hidden },
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(next));
        if (LoadError is not null && File.Exists(_path))
            File.Copy(_path, _path + ".invalid-backup", overwrite: false);
        File.Move(temporary, _path, overwrite: true);
        _state = next;
        LoadError = null;
        _filtered.Clear();
    }

    public sealed class State
    {
        public int Version { get; set; } = 1;
        public Dictionary<SensorView, HashSet<string>> Hidden { get; set; } = new();
        public Dictionary<string, SensorDescriptor> Catalog { get; set; } = new(StringComparer.Ordinal);
    }
}
