// Copyright (c) HardwareMonitor. MIT license.
using HardwareMonitorExtension.Pages;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Dock;

/// <summary>Native PowerToys value/subtitle layout, with one temperature per physical device.</summary>
internal sealed partial class TemperatureDockBand : WrappedDockItem, IDisposable
{
    private readonly SensorHub _hub;
    private readonly SensorsListPage _page;
    private readonly Dictionary<string, ListItem> _items = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private bool _disposed;

    internal TemperatureDockBand(SensorHub hub, SensorsListPage page)
        : base([], "hardwaremonitor.temperatures", "CPU, GPU and HDD temperatures")
    {
        _hub = hub;
        _page = page;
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
            var devices = _hub.Snapshot.Devices;
            var next = new List<ListItem>();
            var keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (var category in Categories)
            {
                var count = 0;
                foreach (var device in devices) if (device.Category == category) count++;
                if (count == 0) Set($"unavailable:{category}", "--°C", category.ToString(), category);
                var index = 0;
                foreach (var device in devices)
                    if (device.Category == category)
                        Set(device.HardwareId, device.DisplayValue, TemperaturePolicy.Label(category, index++, count), category);
            }
            foreach (var key in _items.Keys.Where(k => !keep.Contains(k)).ToArray()) _items.Remove(key);
            // Value updates notify through existing items; replace the collection only on topology changes.
            if (Items.Length != next.Count || Items.Where((item, i) => !ReferenceEquals(item, next[i])).Any()) Items = [.. next];

            void Set(string id, string value, string label, TemperatureCategory category)
            {
                keep.Add(id);
                if (!_items.TryGetValue(id, out var item))
                {
                    item = new ListItem(_page) { Icon = TemperatureIcons.For(category) };
                    _items[id] = item;
                }
                item.Title = value;
                item.Subtitle = label;
                next.Add(item);
            }
        }
    }

    private static readonly TemperatureCategory[] Categories = Enum.GetValues<TemperatureCategory>();

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _hub.SnapshotUpdated -= OnSnapshot;
        }
    }
}
