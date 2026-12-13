// Copyright (c) HardwareMonitor. MIT license.

using HardwareMonitorExtension.Dock;
using HardwareMonitorExtension.Pages;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension;

/// <summary>
/// Top-level command provider.
/// </summary>
public partial class HardwareMonitorCommandsProvider : CommandProvider
{
    private readonly SensorHub _hub = new();
    private readonly HardwareMonitorSettingsManager _settingsManager;
    private readonly PinnedSensorsDockBand _dockBand;
    private readonly ICommandItem[] _commands;
    private readonly ICommandItem[] _bands;

    public HardwareMonitorCommandsProvider()
    {
        DisplayName = "Hardware Monitor";
        Icon = IconHelpers.FromRelativePath("Assets\\StoreLogo.png");
        _hub.ConfigureVisibility(HardwareMonitorSettingsManager.VisibilityJsonPath());
        _settingsManager = new HardwareMonitorSettingsManager(_hub);
        _hub.ConfigurePins(HardwareMonitorSettingsManager.PinsJsonPath());
        _dockBand = new PinnedSensorsDockBand(_hub);

        var listPage = new SensorsListPage(_hub, _settingsManager);
        _commands =
        [
            new CommandItem(new SensorVisibilityPage(_hub.Visibility))
            {
                Title = "Sensor visibility",
                Subtitle = "Settings for Command Palette, Dock widgets and web dashboard",
            },
            new CommandItem(listPage)
            {
                Title = DisplayName,
                Subtitle = "All sensors · Pin readings to the Dock",
                MoreCommands = [
                    new CommandContextItem(new OpenDashboardCommand())
                    {
                        Title = "Open live dashboard",
                        Icon = new IconInfo("🌐"),
                    },
                    new CommandContextItem(new ToggleCompactCommand(listPage)),
                    new CommandContextItem(_settingsManager.Settings.SettingsPage),
                ],
            },
            new CommandItem(new OpenDashboardCommand())
            {
                Title = "Live dashboard",
                Subtitle = "Offline dashboard with a btop-style layout",
                Icon = new IconInfo("🌐"),
            },
            new CommandItem(new StartElevatedTempHelperCommand())
            {
                Title = "Enable CPU temperature sampling at startup",
                Subtitle = "One-time setup; starts automatically at boot when normal-user access cannot read CPU Tctl",
                Icon = new IconInfo("🔐"),
            },
        ];

        _bands = [_dockBand];

        Settings = _settingsManager.Settings;
        _ = _hub.StartAsync();
    }

    public override ICommandItem[] TopLevelCommands() => _commands;

    public override ICommandItem[] GetDockBands() => _bands;

    public override void Dispose()
    {
        _dockBand.Dispose();
        _hub.Dispose();
        GC.SuppressFinalize(this);
        base.Dispose();
    }
}
