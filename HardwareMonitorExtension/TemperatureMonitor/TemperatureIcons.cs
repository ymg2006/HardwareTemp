// Copyright (c) HardwareMonitor. MIT license.
// Glyphs follow Microsoft PowerToys' PerformanceMonitor/Icons.cs (MIT licensed):
// https://github.com/microsoft/PowerToys/blob/main/src/modules/cmdpal/ext/Microsoft.CmdPal.Ext.PerformanceMonitor/Icons.cs
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension;

internal static class TemperatureIcons
{
    internal static readonly IconInfo CPU = new("\uE9D9");
    internal static readonly IconInfo GPU = new("\uE950");
    internal static readonly IconInfo HDD = new("\uEDA2");
    internal static IconInfo For(TemperatureCategory category) => category switch
    {
        TemperatureCategory.CPU => CPU,
        TemperatureCategory.GPU => GPU,
        _ => HDD,
    };
}
