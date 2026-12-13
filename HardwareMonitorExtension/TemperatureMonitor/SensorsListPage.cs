// Copyright (c) HardwareMonitor. MIT license.
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Pages;

internal sealed partial class TemperatureAction : InvokableCommand
{
    private readonly Action _action;
    internal TemperatureAction(string name, Action action) { Name = name; _action = action; }
    public override ICommandResult Invoke() { _action(); return CommandResult.KeepOpen(); }
}

/// <summary>Native, shallow picker for modes, custom selection and restoring individual hidden sensors.</summary>
internal sealed partial class SensorsListPage : ListPage, IDisposable
{
    private readonly SensorHub _hub;
    private readonly string _kind;
    internal SensorsListPage(SensorHub hub, string kind = "modes")
    {
        _hub = hub; _kind = kind;
        Title = kind switch { "hidden" => "Hidden temperatures", "custom" => "Choose temperature sensors", _ => "Temperature sources" };
        Name = Title; Icon = TemperatureIcons.CPU;
        _hub.SnapshotUpdated += OnSnapshot;
    }
    private void OnSnapshot(object? sender, EventArgs args) => RaiseItemsChanged();
    public override IListItem[] GetItems()
    {
        var preferences = _hub.Preferences.Value;
        var catalog = TemperatureSelection.Catalog(_hub.Snapshot);
        var result = new List<IListItem>();
        if (_kind == "modes")
        {
            foreach (var mode in TemperatureSelection.AvailableModes(_hub.Snapshot))
                result.Add(new ListItem(new TemperatureAction("Use mode", () => _hub.Preferences.Update(_hub.Preferences.Value with { Mode = mode })))
                { Title = TemperatureSelection.ModeLabel(mode), Subtitle = preferences.Mode == mode ? "Selected" : "Select source mode", Icon = Icon });
        }
        else
        {
            foreach (var sensor in _kind == "hidden" ? TemperatureSelection.Restorable(_hub.Snapshot) : catalog)
            {
                var hidden = TemperatureSelection.Matches(sensor.Id, catalog, preferences.HiddenSensorIds, preferences.SensorLabels);
                if (_kind == "hidden" && !hidden) continue;
                var selected = TemperatureSelection.Matches(sensor.Id, catalog, preferences.SelectedSensorIds, preferences.SensorLabels);
                result.Add(new ListItem(new TemperatureAction(_kind == "hidden" ? "Show sensor" : "Toggle selection", () =>
                {
                    if (_kind == "hidden") _hub.Preferences.SetHidden(sensor, false, TemperatureSelection.Catalog(_hub.Snapshot));
                    else _hub.Preferences.SetSelected(sensor, !TemperatureSelection.Matches(sensor.Id, TemperatureSelection.Catalog(_hub.Snapshot), _hub.Preferences.Value.SelectedSensorIds, _hub.Preferences.Value.SensorLabels), TemperatureSelection.Catalog(_hub.Snapshot));
                })) { Title = sensor.Label, Subtitle = _kind == "hidden" ? "Click to show" : selected ? "Selected" : "Not selected", Icon = Icon });
            }
            if (_kind == "custom")
            {
                result.Add(Action("Select all", () => _hub.Preferences.Update(_hub.Preferences.Value with
                {
                    SelectedSensorIds = _hub.Preferences.Value.SelectedSensorIds.Union(catalog.Select(s => s.Id), StringComparer.Ordinal).ToArray(),
                    SensorLabels = _hub.Preferences.Value.SensorLabels.Concat(catalog.Select(s => new KeyValuePair<string, string>(s.Id, s.Label))).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Last().Value),
                })));
                result.Add(Action("Deselect all", () => _hub.Preferences.Update(_hub.Preferences.Value with { SelectedSensorIds = [] })));
            }
        }
        if (result.Count == 0) result.Add(new ListItem(new NoOpCommand()) { Title = _kind == "hidden" ? "No available sensors are hidden" : _hub.Status });
        result.Add(Action("Restore defaults", _hub.Preferences.RestoreDefaults));
        return [.. result];
    }
    private static ListItem Action(string label, Action action) => new(new TemperatureAction(label, action)) { Title = label };
    public void Dispose() => _hub.SnapshotUpdated -= OnSnapshot;
}
