// Copyright (c) HardwareMonitor. MIT license.
namespace HardwareMonitorExtension.Services;

public enum TemperatureCategory { CPU, GPU, HDD }

public sealed record TemperatureReading(string HardwareId, TemperatureCategory Category,
    string HardwareName, string SensorId, string SensorName, double? Celsius)
{
    public string DisplayValue => Celsius is { } value ? $"{Math.Round(value)}°C" : "--°C";
}

public sealed record TemperatureSnapshot(IReadOnlyList<TemperatureReading> Devices)
{
    public static TemperatureSnapshot Empty { get; } = new([]);
    public IReadOnlyList<ThermalSensor> Sensors { get; init; } = [];
}

/// <summary>Stable provider identifier and Celsius measurement; labels are never identifiers.</summary>
public sealed record ThermalSensor(string Id, string Label, string Group, double Celsius);

public static class ThermalGroups
{
    public static bool IsValid(string group) => group is "core" or "package" or "gpu" or "board" or "storage" or "other";
    public static string Classify(string hardwareType, string name)
    {
        if (hardwareType == "Cpu")
        {
            if (name.Contains("Package", StringComparison.OrdinalIgnoreCase) || name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) || name.Contains("Tdie", StringComparison.OrdinalIgnoreCase)) return "package";
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"\bCore\s*#?\s*\d+", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return "core";
        }
        if (hardwareType.StartsWith("Gpu", StringComparison.Ordinal)) return "gpu";
        return hardwareType switch { "Storage" => "storage", "Motherboard" or "SuperIO" or "EmbeddedController" => "board", _ => "other" };
    }
}

/// <summary>Device temperature selection, independent of sensor enumeration order.</summary>
public static class TemperaturePolicy
{
    public static bool IsValid(TemperatureCategory category, double value) =>
        double.IsFinite(value) && value > 0 && value <= 150;

    public static bool IsMeasurement(string name) =>
        !name.Contains("Distance", StringComparison.OrdinalIgnoreCase) &&
        !name.Contains("Warning", StringComparison.OrdinalIgnoreCase) &&
        !name.Contains("Critical", StringComparison.OrdinalIgnoreCase) &&
        !name.Contains("Threshold", StringComparison.OrdinalIgnoreCase);

    public static int Priority(TemperatureCategory category, string name)
    {
        bool Has(string text) => name.Contains(text, StringComparison.OrdinalIgnoreCase);
        return category switch
        {
            TemperatureCategory.CPU when Has("Package") || Has("Tctl") || Has("Tdie") => 0,
            TemperatureCategory.CPU when Has("Core Max") || Has("Core Average") => 10,
            TemperatureCategory.GPU when Has("Hot Spot") || Has("Junction") => 20,
            TemperatureCategory.GPU when Has("Memory") => 30,
            TemperatureCategory.GPU when Has("Core") || name.Equals("GPU", StringComparison.OrdinalIgnoreCase) => 0,
            TemperatureCategory.HDD when name.Equals("Temperature", StringComparison.OrdinalIgnoreCase) || Has("Composite") => 0,
            _ => 15,
        };
    }

    public static string Label(TemperatureCategory category, int index, int count) =>
        count > 1 ? $"{category} {index + 1}" : category.ToString();
}
