// Copyright (c) HardwareMonitor. MIT license.
// Border, blue line and gradient follow PowerToys v0.102 DevHome/Helpers/ChartHelper.cs (MIT).
using System.Globalization;
using System.Text;

namespace HardwareMonitorExtension.Services;

internal static class TemperatureChart
{
    internal static string CreateImageUrl(IReadOnlyList<double> values)
    {
        var points = new StringBuilder();
        var count = Math.Min(60, values.Count);
        var start = 2 + (60 - count) * 264.0 / 59;
        var last = start;
        for (var index = 0; index < count; index++)
        {
            last = start + index * 264.0 / 59;
            points.Append(CultureInfo.InvariantCulture, $"{last:0.##},{85 - Math.Clamp(values[values.Count - count + index], 0, 150) / 150 * 84:0.##} ");
        }
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="268" height="86" viewBox="0 0 268 86">
              <defs><linearGradient id="temperature" x1="0%" x2="0%" y1="0%" y2="100%"><stop offset="0%" stop-color="rgb(92,158,250)" stop-opacity="0.4"/><stop offset="95%" stop-color="rgb(0,34,92)" stop-opacity="0.25"/></linearGradient></defs>
              <polyline points="{points}{last.ToString("0.##", CultureInfo.InvariantCulture)},85 {start.ToString("0.##", CultureInfo.InvariantCulture)},85" fill="url(#temperature)" stroke="transparent"/>
              <polyline points="{points}" fill="none" stroke="rgb(92,158,250)" stroke-width="1"/>
              <rect x="0.5" y="0.5" width="267" height="85" fill="none" stroke="lightgrey" stroke-width="1"/>
            </svg>
            """;
        return "data:image/svg+xml;utf8," + svg;
    }
}
