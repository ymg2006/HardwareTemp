// Copyright (c) HardwareMonitor. MIT license.
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Pages;

internal sealed partial class SensorsListPage : ListPage, IDisposable
{
    private readonly SensorHub _hub;
    private readonly TemperatureCategory? _category;

    internal SensorsListPage(SensorHub hub, TemperatureCategory? category = null)
    {
        _hub = hub;
        _category = category;
        Title = category is { } value ? $"{value} temperatures" : "Hardware temperatures";
        Name = "Open";
        Icon = category is { } kind ? TemperatureIcons.For(kind) : TemperatureIcons.CPU;
        _hub.SnapshotUpdated += OnSnapshot;
    }

    private void OnSnapshot(object? sender, EventArgs args) => RaiseItemsChanged();

    public override IListItem[] GetItems()
    {
        var devices = _hub.Snapshot.Devices.Where(d => _category is null || d.Category == _category).ToArray();
        if (devices.Length == 0)
            return [new ListItem(new NoOpCommand()) { Title = "No temperature data available", Icon = Icon }];
        return devices.Select(d => new ListItem(new NoOpCommand())
        {
            Title = d.DisplayValue,
            Subtitle = $"{d.Category} · {d.HardwareName}",
            Icon = TemperatureIcons.For(d.Category),
        }).ToArray();
    }

    public void Dispose() => _hub.SnapshotUpdated -= OnSnapshot;
}
