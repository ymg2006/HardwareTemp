// Copyright (c) HardwareMonitor. MIT license.
using HardwareMonitorExtension.Pages;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Dock;

internal sealed partial class TemperatureDockBand : WrappedDockItem, IDisposable
{
    private readonly SensorHub _hub;
    private readonly TemperatureGraphPage _page;
    private readonly SensorsListPage _hidden;
    private readonly Dictionary<string, ListItem> _items = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private bool _disposed;
    internal TemperatureDockBand(SensorHub hub, TemperatureGraphPage page, SensorsListPage hidden)
        : base([], "hardwaremonitor.temperatures", "Temperatures")
    {
        _hub = hub; _page = page; _hidden = hidden;
        Icon = TemperatureIcons.CPU;
        _hub.SnapshotUpdated += OnSnapshot;
        Update();
    }
    private void OnSnapshot(object? sender, EventArgs args) => Update();
    private void Update()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var preferences = _hub.Preferences.Value;
            var snapshot = _hub.Snapshot;
            var catalog = TemperatureSelection.Catalog(snapshot);
            var sensors = TemperatureSelection.Visible(snapshot, preferences);
            var next = new List<ListItem>();
            var keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sensor in sensors)
            {
                var category = sensor.Group switch { "gpu" => TemperatureCategory.GPU, "storage" => TemperatureCategory.HDD, _ => TemperatureCategory.CPU };
                var label = preferences.Mode == "summary" ? TemperaturePolicy.Label(category,
                    sensors.Where(s => s.Group == sensor.Group).ToList().FindIndex(s => s.Id == sensor.Id), sensors.Count(s => s.Group == sensor.Group)) : sensor.Label;
                if (preferences.Mode != "summary" && sensor.Group is "core" or "package" && label.LastIndexOf(": ", StringComparison.Ordinal) is var separator && separator >= 0)
                    label = label[(separator + 2)..];
                Set(sensor.Id, TemperatureSelection.Format(sensor.Celsius, preferences), label, TemperatureIcons.For(category), sensor);
            }
            var hidden = TemperatureSelection.Restorable(snapshot).Count(s => TemperatureSelection.Matches(s.Id, catalog, preferences.HiddenSensorIds, preferences.SensorLabels));
            if (sensors.Count == 0)
                Set("state", catalog.Count == 0 ? "--" : "Restore", catalog.Count == 0 ? "Collector unavailable" : "All sensors hidden", TemperatureIcons.CPU);
            if (hidden > 0) Set("hidden", $"+ Hidden ({hidden})", "Show sensors", new IconInfo("\uE710"));
            foreach (var id in _items.Keys.Where(id => !keep.Contains(id)).ToArray()) _items.Remove(id);
            if (Items.Length != next.Count || Items.Where((item, index) => !ReferenceEquals(item, next[index])).Any()) Items = [.. next];

            void Set(string id, string value, string label, IconInfo icon, ThermalSensor? sensor = null)
            {
                keep.Add(id);
                if (!_items.TryGetValue(id, out var item))
                {
                    item = new ListItem(id == "hidden" ? _hidden : _page) { Icon = icon };
                    item.MoreCommands = sensor is null ? _page.Commands :
                    [new CommandContextItem(new TemperatureAction("Hide this sensor", () => _hub.Preferences.SetHidden(sensor, true, TemperatureSelection.Catalog(_hub.Snapshot)))), .. _page.Commands];
                    _items[id] = item;
                }
                item.Title = value; item.Subtitle = label;
                next.Add(item);
            }
        }
    }
    public void Dispose()
    {
        lock (_gate) { _disposed = true; _hub.SnapshotUpdated -= OnSnapshot; }
    }
}
