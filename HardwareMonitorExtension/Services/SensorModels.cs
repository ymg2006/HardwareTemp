// Copyright (c) HardwareMonitor. MIT license.

namespace HardwareMonitorExtension.Services;

public enum HeatLevel
{
    Normal,
    Warm,
    Hot,
    Critical,
}

public enum SensorKind
{
    Temperature,
    Load,
    Clock,
    Power,
    Fan,
    Data,
    Voltage,
    Level,
    Flow,
    Control,
    Factor,
    Energy,
    Noise,
    TimeSpan,
    Other,
    Current,
    Throughput,
}

/// <summary>Shared reading model. LHM identifiers keep pinned readings stable across refreshes.</summary>
public sealed record SensorReading(
    string Id,
    string Group,
    string Name,
    string Source,
    SensorKind Kind,
    double Value,
    string Unit,
    string HardwareName,
    string ShortLabel,
    string? MergedLoadText = null)
{
    public HardwareCategory Category { get; init; } = Id.StartsWith("acpi:", StringComparison.Ordinal)
        ? HardwareCategory.Motherboard
        : Id is "perf:cpu-total" or "helper:cpu-tctl" or "est:cpu-ppt" ? HardwareCategory.CPU : HardwareCategory.Other;
    public string HardwareId { get; init; } = Id.StartsWith("acpi:", StringComparison.Ordinal) ? Id
        : Id is "perf:cpu-total" or "helper:cpu-tctl" or "est:cpu-ppt" ? "system:cpu" : Id;
    public string? MergedLoadSensorId { get; init; }
    public double? TemperatureC => Kind == SensorKind.Temperature ? Value : null;
    public double? LoadPercent => Kind == SensorKind.Load ? Value : null;

    public string DisplayValue => Kind switch
    {
        SensorKind.Temperature => $"{Math.Round(Value)}°",
        SensorKind.Load => $"{Math.Round(Value)}%",
        SensorKind.Clock => $"{Math.Round(Value)}M",
        SensorKind.Power => Value >= 100 ? $"{Math.Round(Value)}W" : $"{Value:0.#}W",
        SensorKind.Fan => $"{Math.Round(Value)}R",
        SensorKind.Data => $"{Value:0.#}",
        SensorKind.Voltage => $"{Value:0.##}V",
        SensorKind.Current => $"{Value:0.##}A",
        SensorKind.Throughput => $"{Value:0.#}B/s",
        SensorKind.Level => $"{Math.Round(Value)}%",
        SensorKind.Flow => $"{Value:0.#}L",
        SensorKind.Control => $"{Math.Round(Value)}%",
        SensorKind.Factor => $"{Value:0.##}",
        SensorKind.Energy => $"{Value:0.#}mWh",
        SensorKind.Noise => $"{Value:0.#}dBA",
        SensorKind.TimeSpan => $"{Value:0.#}s",
        _ => $"{Value:0.##}",
    };

    /// <summary>List title: a short value; show the sensor name in the subtitle.</summary>
    public string FormatListTitle()
    {
        var marker = Kind == SensorKind.Temperature
            ? ThresholdPolicy.Marker(ThresholdPolicy.Classify(Value))
            : string.Empty;
        return $"{DisplayValue}{marker}";
    }

    /// <summary>Dock title: keep the value and optional load percentage short to avoid truncation.</summary>
    public string FormatDockTitle(bool mergeLoad)
    {
        var marker = Kind == SensorKind.Temperature
            ? ThresholdPolicy.Marker(ThresholdPolicy.Classify(Value))
            : string.Empty;
        var load = mergeLoad && !string.IsNullOrEmpty(MergedLoadText) ? $" {MergedLoadText}" : string.Empty;
        return $"{DisplayValue}{load}{marker}";
    }

    /// <summary>Add a short group prefix when Dock Compact hides the subtitle.</summary>
    public string FormatDockCompactTitle(bool mergeLoad)
    {
        var prefix = Group switch
        {
            "CPU" => "C",
            "GPU" => "G",
            "Storage" => "S",
            "Motherboard" => "M",
            "Memory" => "R",
            "Battery" => "B",
            _ => "#",
        };
        return $"{prefix} {FormatDockTitle(mergeLoad)}";
    }

    public string FormatTitle(bool mergeLoad) => FormatDockTitle(mergeLoad);
}

public sealed record SensorSnapshot(
    DateTimeOffset Timestamp,
    IReadOnlyList<SensorReading> Sensors,
    bool IsStale)
{
    public SensorReading? Find(string id) => Sensors.FirstOrDefault(s => s.Id == id);

    public double PeakTemperatureC =>
        Sensors.Where(s => s.Kind == SensorKind.Temperature && s.Value is >= -50 and <= 200)
               .Select(s => s.Value)
               .DefaultIfEmpty(0)
               .Max();
}

public static class ThresholdPolicy
{
    public static double WarmC { get; set; } = 70;
    public static double HotC { get; set; } = 80;
    public static double CriticalC { get; set; } = 90;

    public static HeatLevel Classify(double? temperatureC)
    {
        if (temperatureC is null or <= 0 or > 150) return HeatLevel.Normal;
        var t = temperatureC.Value;
        if (t >= CriticalC) return HeatLevel.Critical;
        if (t >= HotC) return HeatLevel.Hot;
        if (t >= WarmC) return HeatLevel.Warm;
        return HeatLevel.Normal;
    }

    public static string Marker(HeatLevel level) => level switch
    {
        HeatLevel.Critical => " ⚠",
        HeatLevel.Hot => " ▲",
        HeatLevel.Warm => " ·",
        _ => string.Empty,
    };

    public static bool IsAlert(HeatLevel level) => level is HeatLevel.Hot or HeatLevel.Critical;
}

/// <summary>In-memory history ring buffers keyed by sensor ID; never written to disk.</summary>
public sealed class HistoryStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Queue<(long Ticks, double Value)>> _series = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _capacity;

    public HistoryStore(int capacity = 180) => _capacity = capacity;

    public void Push(string id, DateTimeOffset ts, double value)
    {
        if (string.IsNullOrEmpty(id) || !double.IsFinite(value)) return;
        lock (_gate)
        {
            if (!_series.TryGetValue(id, out var q))
            {
                q = new Queue<(long, double)>(_capacity);
                _series[id] = q;
            }

            q.Enqueue((ts.UtcTicks, value));
            while (q.Count > _capacity)
                q.Dequeue();
        }
    }

    public IReadOnlyList<(DateTimeOffset Ts, double Value)> Snapshot(string id)
    {
        lock (_gate)
        {
            if (!_series.TryGetValue(id, out var q) || q.Count == 0)
                return [];
            return q.Select(p => (new DateTimeOffset(p.Ticks, TimeSpan.Zero), p.Value)).ToList();
        }
    }

    public int Count(string id)
    {
        lock (_gate)
            return _series.TryGetValue(id, out var q) ? q.Count : 0;
    }
}
