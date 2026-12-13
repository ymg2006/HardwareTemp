// Copyright (c) HardwareMonitor. MIT license.

using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Pages;

/// <summary>
/// Main sensor list.
/// Update Title, Subtitle and Icon in place on each timer tick; raise item changes only for structural updates
/// to preserve context menus and the scroll position.
/// </summary>
internal sealed partial class SensorsListPage : ListPage
{
    private readonly SensorHub _hub;
    private readonly HardwareMonitorSettingsManager _settings;
    private readonly Dictionary<string, ListItem> _itemsBySensor = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _lastTitle = new(StringComparer.OrdinalIgnoreCase);
    private readonly ListItem _footerItem = new(new NoOpCommand());
    private IListItem[] _cachedItems = [];
    private bool _compact;
    private bool _hooked;
    private bool _structureDirty = true;

    internal SensorsListPage(SensorHub hub, HardwareMonitorSettingsManager settings)
    {
        _hub = hub;
        _settings = settings;
        _compact = settings.CompactByDefault;
        Icon = new IconInfo("🌡");
        Title = "Hardware Monitor";
        Name = "Open";
        PlaceholderText = "Filter sensors…";
        EnsureHubHook();
    }

    private void EnsureHubHook()
    {
        if (_hooked) return;
        _hooked = true;
        _hub.Visibility.Changed += (_, _) =>
        {
            _structureDirty = true;
            RaiseItemsChanged();
        };
        _hub.SnapshotUpdated += (_, _) =>
        {
            try
            {
                // Rebuild only when the sensor set, layout or pin count changes.
                if (_structureDirty)
                {
                    _structureDirty = false;
                    RaiseItemsChanged();
                    return;
                }

                MutateInPlace(_hub.Snapshot);
            }
            catch
            {
                // ignore
            }
        };

        if (_hub.Pinned is not null)
            _hub.Pinned.Changed += (_, _) => _structureDirty = true;
    }

    public override IListItem[] GetItems()
    {
        EnsureHubHook();
        var snap = _hub.Snapshot;
        var sensors = FilterForLayout(_hub.Visibility.Filter(SensorView.CommandPalette, snap.Sensors), _compact).ToList();
        var list = new List<IListItem>(sensors.Count + 1);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sensor in sensors)
        {
            seen.Add(sensor.Id);
            var item = GetOrCreateItem(sensor.Id);
            ApplyItem(item, sensor, snap.IsStale);
            list.Add(item);
        }

        // Remove items for sensors that are no longer displayed.
        foreach (var key in _itemsBySensor.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _itemsBySensor.Remove(key);
            _lastTitle.Remove(key);
        }

        UpdateFooter(snap);
        list.Add(_footerItem);
        _cachedItems = [.. list];
        _structureDirty = false;
        return _cachedItems;
    }

    private void MutateInPlace(SensorSnapshot snap)
    {
        var visible = _hub.Visibility.Filter(SensorView.CommandPalette, snap.Sensors);
        if (visible.Count != _itemsBySensor.Count)
        {
            _structureDirty = true;
            RaiseItemsChanged();
            return;
        }
        foreach (var sensor in visible)
        {
            if (!_itemsBySensor.TryGetValue(sensor.Id, out var item))
            {
                _structureDirty = true;
                RaiseItemsChanged();
                return;
            }

            ApplyItem(item, sensor, snap.IsStale);
        }

        UpdateFooter(snap);
    }

    private static IEnumerable<SensorReading> FilterForLayout(
        IReadOnlyList<SensorReading> sensors,
        bool compact)
    {
        if (!compact)
            return sensors;

        // Compact prioritizes up to three temperatures, load and power per group, then includes every remaining visible metric.
        var result = new List<SensorReading>();
        foreach (var g in new[] { "CPU", "GPU", "Storage", "Motherboard", "Memory", "Battery", "Network", "Other" })
        {
            var temps = sensors.Where(s => s.Group == g && s.Kind == SensorKind.Temperature).ToList();
            result.AddRange(temps.Count <= 3 ? temps : temps.Take(3));
            var load = sensors.FirstOrDefault(s => s.Group == g && s.Kind == SensorKind.Load);
            if (load is not null) result.Add(load);
            var power = sensors.FirstOrDefault(s => s.Group == g && s.Kind == SensorKind.Power);
            if (power is not null) result.Add(power);
        }

        // If no CPU temperature was selected, include every visible CPU temperature.
        if (!result.Any(s => s.Group == "CPU" && s.Kind == SensorKind.Temperature))
            result.InsertRange(0, sensors.Where(s => s.Group == "CPU" && s.Kind == SensorKind.Temperature));

        // Append remaining visible sensors, including Other and fan readings.
        foreach (var s in sensors)
        {
            if (!result.Exists(r => r.Id == s.Id))
                result.Add(s);
        }

        return result.Count > 0 ? result : sensors;
    }

    private ListItem GetOrCreateItem(string id)
    {
        if (_itemsBySensor.TryGetValue(id, out var existing))
            return existing;

        // Attach MoreCommands only when creating an item to preserve context menu position across updates.
        var item = new ListItem(new SensorChartPage(_hub, id))
        {
            MoreCommands = BuildMoreCommands(id),
        };
        _itemsBySensor[id] = item;
        return item;
    }

    private void ApplyItem(ListItem item, SensorReading sensor, bool stale)
    {
        // Show the short value in Title and the name in Subtitle so long identifiers cannot crowd out readings.
        item.Title = sensor.FormatListTitle();
        item.Subtitle = stale
            ? $"{sensor.ShortLabel} · {sensor.Name} · May be stale"
            : $"{sensor.ShortLabel} · {sensor.Name}";

        var nextIcon = IconKey(sensor);
        if (_lastTitle.TryGetValue(sensor.Id, out var prev) && prev == nextIcon)
        {
            // Avoid assigning an unchanged icon to reduce property notifications.
        }
        else
        {
            item.Icon = IconFor(sensor);
            _lastTitle[sensor.Id] = nextIcon;
        }
    }

    private static string IconKey(SensorReading sensor) =>
        $"{sensor.Kind}:{(sensor.Kind == SensorKind.Temperature ? (int)ThresholdPolicy.Classify(sensor.Value) : 0)}";

    private static IconInfo IconFor(SensorReading sensor)
    {
        if (sensor.Kind != SensorKind.Temperature)
            return sensor.Kind switch
            {
                SensorKind.Load => new IconInfo("📊"),
                SensorKind.Fan => new IconInfo("🌀"),
                SensorKind.Power => new IconInfo("⚡"),
                _ => new IconInfo("•"),
            };

        return ThresholdPolicy.Classify(sensor.Value) switch
        {
            HeatLevel.Critical => new IconInfo("🔥"),
            HeatLevel.Hot => new IconInfo("⚠"),
            _ => new IconInfo("🌡"),
        };
    }

    private IContextItem[] BuildMoreCommands(string sensorId)
    {
        return
        [
            new CommandContextItem(new TogglePinSensorCommand(_hub, sensorId))
            {
                Title = "Pin to Dock / Unpin",
                Icon = new IconInfo("📌"),
            },
            new CommandContextItem(new SensorChartPage(_hub, sensorId))
            {
                Title = "View trend chart",
                Icon = new IconInfo("📈"),
            },
        ];
    }

    private void UpdateFooter(SensorSnapshot snap)
    {
        var visible = _hub.Visibility.Filter(SensorView.CommandPalette, snap.Sensors);
        var peak = visible.Where(s => s.Kind == SensorKind.Temperature).Select(s => s.Value).DefaultIfEmpty(0).Max();
        var level = ThresholdPolicy.Classify(peak);
        var pinCount = _hub.Pinned?.Ids.Count ?? 0;
        var tempCount = visible.Count(s => s.Kind == SensorKind.Temperature);

        _footerItem.Title = $"{visible.Count} sensors · Temperatures {tempCount} · Pinned {pinCount} · Peak {Math.Round(peak)}°C{ThresholdPolicy.Marker(level)}";
        _footerItem.Subtitle = $"{_hub.BackendLabel} · {snap.Timestamp:HH:mm:ss}";
        _footerItem.Icon = new IconInfo("↻");
    }

    public void ToggleCompact()
    {
        _compact = !_compact;
        _structureDirty = true;
        RaiseItemsChanged();
    }

    public bool IsCompact => _compact;
}
