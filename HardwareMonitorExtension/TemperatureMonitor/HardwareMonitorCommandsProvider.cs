// Copyright (c) HardwareMonitor. MIT license.
using HardwareMonitorExtension.Dock;
using HardwareMonitorExtension.Pages;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension;

public partial class HardwareMonitorCommandsProvider : CommandProvider
{
    private readonly SensorHub _hub = new();
    private readonly SensorsListPage _page;
    private readonly SensorsListPage _custom;
    private readonly SensorsListPage _hidden;
    private readonly TemperatureGraphPage _graph;
    private readonly TemperatureSettings _settings;
    private readonly TemperatureDockBand[] _bands;
    private readonly ICommandItem[] _commands;

    public HardwareMonitorCommandsProvider()
    {
        DisplayName = "Temperatures";
        Icon = TemperatureIcons.CPU;
        _hub.ConfigurePreferences(Path.Combine(Utilities.BaseSettingsPath("HardwareMonitorExtension"), "temperature-preferences.json"));
        _settings = new TemperatureSettings(_hub);
        Settings = _settings.Settings;
        _page = new SensorsListPage(_hub);
        _custom = new SensorsListPage(_hub, "custom");
        _hidden = new SensorsListPage(_hub, "hidden");
        _graph = new TemperatureGraphPage(_hub, _page, _custom, _hidden);
        _bands = [new TemperatureDockBand(_hub, _graph, _hidden)];
        _commands = [new CommandItem(_graph) { Title = DisplayName, Subtitle = "Live temperatures and sensor controls", MoreCommands = [.. _graph.Commands, new CommandContextItem(Settings.SettingsPage)] }];
        _hub.Start();
    }

    public override ICommandItem[] TopLevelCommands() => _commands;
    public override ICommandItem[] GetDockBands() => _bands;

    public override void Dispose()
    {
        foreach (var band in _bands) band.Dispose();
        _page.Dispose();
        _custom.Dispose();
        _hidden.Dispose();
        _graph.Dispose();
        _settings.Dispose();
        _hub.Dispose();
        GC.SuppressFinalize(this);
        base.Dispose();
    }
}
