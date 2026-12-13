// Copyright (c) HardwareMonitor. MIT license.

using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Pages;

/// <summary>Switch between Compact and Default density from the list context menu.</summary>
internal sealed partial class ToggleCompactCommand : InvokableCommand
{
    private readonly SensorsListPage _page;

    public ToggleCompactCommand(SensorsListPage page)
    {
        _page = page;
        Name = "切换紧凑布局";
        Icon = new IconInfo("☰");
    }

    public override CommandResult Invoke()
    {
        _page.ToggleCompact();
        return CommandResult.KeepOpen();
    }
}

/// <summary>Toggle whether a sensor is pinned to the Dock.</summary>
internal sealed partial class TogglePinSensorCommand : InvokableCommand
{
    private readonly SensorHub _hub;
    private readonly string _sensorId;

    public TogglePinSensorCommand(SensorHub hub, string sensorId)
    {
        _hub = hub;
        _sensorId = sensorId;
        Name = "固定到快捷栏 / 取消固定";
        Icon = new IconInfo("📌");
    }

    public override CommandResult Invoke()
    {
        _hub.Pinned?.Toggle(_sensorId);
        return CommandResult.KeepOpen();
    }
}

/// <summary>Open the standalone index.html dashboard in the browser.</summary>
internal sealed partial class OpenDashboardCommand : InvokableCommand
{
    public OpenDashboardCommand()
    {
        Name = "打开实时图表看板";
        Icon = new IconInfo("🌐");
    }

    public override CommandResult Invoke()
    {
        DashboardHost.OpenDashboard();
        return CommandResult.KeepOpen();
    }
}

/// <summary>Install a logon sampling task so later starts do not need another UAC prompt.</summary>
internal sealed partial class StartElevatedTempHelperCommand : InvokableCommand
{
    public StartElevatedTempHelperCommand()
    {
        Name = "安装 CPU 温度开机采样（一次）";
        Icon = new IconInfo("🔐");
    }

    public override CommandResult Invoke()
    {
        ElevatedTempHelper.EnsureAutoStart();
        return CommandResult.KeepOpen();
    }
}
