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
    private readonly TemperatureDockBand[] _bands;
    private readonly ICommandItem[] _commands;

    public HardwareMonitorCommandsProvider()
    {
        DisplayName = "Hardware temperatures";
        Icon = TemperatureIcons.CPU;
        _page = new SensorsListPage(_hub);
        _bands = [new TemperatureDockBand(_hub, _page)];
        _commands = [new CommandItem(_page) { Title = DisplayName, Subtitle = "CPU, GPU and HDD temperatures" }];
        _hub.Start();
    }

    public override ICommandItem[] TopLevelCommands() => _commands;
    public override ICommandItem[] GetDockBands() => _bands;

    public override void Dispose()
    {
        foreach (var band in _bands) band.Dispose();
        _page.Dispose();
        _hub.Dispose();
        GC.SuppressFinalize(this);
        base.Dispose();
    }
}
