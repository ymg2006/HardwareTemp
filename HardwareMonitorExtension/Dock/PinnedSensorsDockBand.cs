// Copyright (c) HardwareMonitor. MIT license.

using HardwareMonitorExtension.Pages;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Dock;

/// <summary>
/// Pinned sensor readings for the Dock.
/// Update Title and Icon in place instead of generating PNG sparklines every second.
/// Keep values in the short Title and names in Subtitle to prevent important readings from being truncated.
/// </summary>
public sealed partial class PinnedSensorsDockBand : WrappedDockItem, IDisposable
{
    private readonly SensorHub _hub;
    private readonly Lock _updateLock = new();
    private readonly Dictionary<string, ListItem> _items = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;
    private bool _hooked;

    public PinnedSensorsDockBand(SensorHub hub)
        : base([], "hardwaremonitor.pinned_band", "Hardware readings")
    {
        _hub = hub;
        Icon = new IconInfo("🌡");
        EnsureHubHook();
        _hub.Pinned.Changed += (_, _) => RebuildItems();
        _hub.Visibility.Changed += OnVisibilityChanged;
        _hub.Visibility.CatalogChanged += OnVisibilityChanged;
        RebuildItems();
    }

    private void EnsureHubHook()
    {
        if (_hooked) return;
        _hooked = true;
        _hub.SnapshotUpdated += (_, _) => ApplyFromSnapshot(_hub.Snapshot);
    }

    private void RebuildItems()
    {
        lock (_updateLock)
        {
            if (_disposed || _hub.Pinned is null) return;
            var snap = _hub.Snapshot;
            var list = new List<ListItem>();
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in _hub.Pinned.Ids)
            {
                if (!_hub.Visibility.IsVisible(SensorView.Dock, id)) continue;
                keep.Add(id);
                if (!_items.TryGetValue(id, out var item))
                {
                    item = new ListItem(new SensorChartPage(_hub, id));
                    _items[id] = item;
                }

                ApplyItem(item, id, snap);
                list.Add(item);
            }

            foreach (var key in _items.Keys.Where(k => !keep.Contains(k)).ToList())
                _items.Remove(key);

            Items = [.. list];
        }
    }

    private void OnVisibilityChanged(object? sender, EventArgs args) => RebuildItems();

    private void ApplyFromSnapshot(SensorSnapshot snap)
    {
        lock (_updateLock)
        {
            if (_disposed) return;
            foreach (var (id, item) in _items)
                ApplyItem(item, id, snap);
        }
    }

    private void ApplyItem(ListItem item, string id, SensorSnapshot snap)
    {
        var sensor = snap.Find(id);
        if (sensor is null)
        {
            item.Title = "--";
            item.Subtitle = "No data available";
            item.Icon = new IconInfo("🌡");
            return;
        }

        // Keep the value in Title and the name in Subtitle; Dock Compact hides the subtitle.
        item.Title = sensor.FormatDockTitle(_hub.MergeLoadInDock && _hub.Visibility.CanShowMergedLoad(SensorView.Dock, sensor));
        item.Subtitle = $"{sensor.ShortLabel} · {sensor.Name}";
        item.Icon = IconFor(sensor);
    }

    private static IconInfo IconFor(SensorReading sensor)
    {
        if (sensor.Kind != SensorKind.Temperature)
            return new IconInfo("📈");
        var level = ThresholdPolicy.Classify(sensor.Value);
        return level switch
        {
            HeatLevel.Critical => new IconInfo("🔥"),
            HeatLevel.Hot => new IconInfo("⚠"),
            _ => new IconInfo("🌡"),
        };
    }

    public void Dispose()
    {
        lock (_updateLock)
        {
            if (_disposed) return;
            _disposed = true;
            _hub.Visibility.Changed -= OnVisibilityChanged;
            _hub.Visibility.CatalogChanged -= OnVisibilityChanged;
        }
    }
}
