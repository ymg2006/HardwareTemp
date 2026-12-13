// Copyright (c) HardwareMonitor. MIT license.

namespace HardwareMonitorExtension.Services;

/// <summary>Sensor IDs pinned to the Dock, persisted as JSON.</summary>
public sealed class PinnedSensorStore
{
    /// <summary>
    /// Version of the default pin selection. Increasing it reapplies updated defaults on the next launch
    /// for installations still using an older selection, keeping the limited Dock space useful.
    /// </summary>
    public const int CurrentDefaultVersion = 2;

    private readonly object _gate = new();
    private readonly string _path;
    private List<string> _ids;
    private int _version;

    public event EventHandler? Changed;

    public PinnedSensorStore(string path)
    {
        _path = path;
        (_ids, _version) = Load(path);
    }

    /// <summary>Whether the saved pins still use an older default selection.</summary>
    public bool NeedsDefaultRefresh => _version < CurrentDefaultVersion;

    public IReadOnlyList<string> Ids
    {
        get
        {
            lock (_gate) return _ids.ToList();
        }
    }

    public bool IsPinned(string id)
    {
        lock (_gate) return _ids.Contains(id, StringComparer.OrdinalIgnoreCase);
    }

    public void Pin(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        lock (_gate)
        {
            if (_ids.Contains(id, StringComparer.OrdinalIgnoreCase)) return;
            _ids.Add(id);
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Unpin(string id)
    {
        lock (_gate)
        {
            var before = _ids.Count;
            _ids.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
            if (_ids.Count == before) return;
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Toggle(string id)
    {
        if (IsPinned(id)) Unpin(id);
        else Pin(id);
    }

    public void Set(IEnumerable<string> ids)
    {
        lock (_gate)
        {
            _ids = ids.Where(x => !string.IsNullOrWhiteSpace(x))
                      .Distinct(StringComparer.OrdinalIgnoreCase)
                      .ToList();
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Default pin selection v2 keeps four readings:
    /// CPU package temperature, CPU load, GPU temperature and GPU load.
    /// Other readings remain available in the full list without occupying Dock space.
    /// </summary>
    public void EnsureDefaults(IEnumerable<SensorReading> sensors)
    {
        lock (_gate)
        {
            if (_ids.Count > 0 && !NeedsDefaultRefresh) return;

            var list = sensors.ToList();
            var picks = new List<string>();

            void AddPreferred(IEnumerable<SensorReading> q, int n)
            {
                foreach (var s in q.Take(n))
                {
                    if (!picks.Contains(s.Id, StringComparer.OrdinalIgnoreCase))
                        picks.Add(s.Id);
                }
            }

            // Prefer CPU package temperature and the first GPU temperature.
            AddPreferred(list.Where(s => s.Group == "CPU" && s.Kind == SensorKind.Temperature)
                .OrderByDescending(s => s.ShortLabel.Contains("Package", StringComparison.OrdinalIgnoreCase)), 1);
            AddPreferred(list.Where(s => s.Group == "CPU" && s.Kind == SensorKind.Load), 1);
            AddPreferred(list.Where(s => s.Group == "GPU" && s.Kind == SensorKind.Temperature), 1);
            AddPreferred(list.Where(s => s.Group == "GPU" && s.Kind == SensorKind.Load), 1);

            // Fall back to temperature/load readings when a GPU or preferred readings are unavailable.
            if (picks.Count < 2)
            {
                picks = list.Where(s => s.Kind == SensorKind.Temperature || s.Kind == SensorKind.Load)
                            .Take(4).Select(s => s.Id).ToList();
            }

            _ids = picks;
            _version = CurrentDefaultVersion;
            Save();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static (List<string> Ids, int Version) Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return ([], 0);
            var json = File.ReadAllText(path);
            // Version 2 stores {"version":2,"ids":[...]}; version 1 used a plain array.
            try
            {
                var obj = System.Text.Json.JsonSerializer.Deserialize<Stored>(json);
                if (obj?.Ids is not null) return (obj.Ids, obj.Version);
            }
            catch (System.Text.Json.JsonException)
            {
                var ids = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? [];
                return (ids, 0);
            }

            return ([], 0);
        }
        catch
        {
            return ([], 0);
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, System.Text.Json.JsonSerializer.Serialize(
                new Stored(_version, _ids)));
        }
        catch
        {
            // ignore
        }
    }

    private sealed record Stored(int Version, List<string> Ids);
}
