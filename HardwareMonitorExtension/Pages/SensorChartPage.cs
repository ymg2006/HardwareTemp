// Copyright (c) HardwareMonitor. MIT license.
// Render trends with the MIT-licensed asciichart-sharp library, a C# port of kroitor/asciichart.
// Use box-drawing characters to produce a text chart.

using System.Text;
using System.Globalization;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Pages;

internal sealed partial class SensorChartPage : ContentPage
{
    private readonly SensorHub _hub;
    private readonly string _sensorId;
    private bool _hooked;
    private DateTimeOffset _lastRefresh = DateTimeOffset.MinValue;

    public SensorChartPage(SensorHub hub, string sensorId)
    {
        _hub = hub;
        _sensorId = sensorId;
        Icon = new IconInfo("📈");
        Title = "Sensor details";
        Name = "View";
        Commands =
        [
            new CommandContextItem(new OpenDashboardCommand())
            {
                Title = "Open live dashboard",
                Icon = new IconInfo("🌐"),
            },
        ];
        EnsureHubHook();
    }

    private void EnsureHubHook()
    {
        if (_hooked) return;
        _hooked = true;
        _hub.SnapshotUpdated += (_, _) =>
        {
            try
            {
                if (DateTimeOffset.UtcNow - _lastRefresh < TimeSpan.FromSeconds(2))
                    return;
                RaiseItemsChanged();
            }
            catch
            {
                // ignore
            }
        };
    }

    public override IContent[] GetContent()
    {
        EnsureHubHook();
        _lastRefresh = DateTimeOffset.UtcNow;

        var snap = _hub.Snapshot;
        var sensor = snap.Find(_sensorId);
        if (sensor is null)
            return [new MarkdownContent($"# Sensor not found\n\n`{_sensorId}` is not in the current snapshot.")];

        var series = _hub.History.Snapshot(_sensorId);

        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.CurrentCulture, $"# {sensor.ShortLabel}  {sensor.DisplayValue}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.CurrentCulture, $"{sensor.Name}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.CurrentCulture, $"- Source: `{sensor.Source}`");
        sb.AppendLine(CultureInfo.CurrentCulture, $"- Hardware: {sensor.HardwareName} · Group: {sensor.Group}");
        sb.AppendLine(CultureInfo.CurrentCulture, $"- History points: {series.Count}/180");
        sb.AppendLine();

        if (series.Count < 2)
        {
            sb.AppendLine("_Collecting samples; the trend will appear shortly…_");
            return [new MarkdownContent(sb.ToString())];
        }

        // Downsample while retaining timestamps for the X axis.
        var maxPoints = 48;
        var step = Math.Max(1, series.Count / maxPoints);
        var picked = series.Where((_, i) => i % step == 0).ToList();
        if (picked.Count >= 2 && picked[^1].Ts != series[^1].Ts)
            picked.Add(series[^1]);

        var sampled = picked.Select(p => p.Value).ToArray();
        var isTemp = sensor.Kind == SensorKind.Temperature;

        // The Y-axis envelope expands to include observed extrema and never shrinks.
        var sticky = StickyYRanges.Default.Expand(_sensorId, sampled);
        var options = new AsciiChart.Sharp.Options
        {
            Height = 10,
            AxisLabelLeftMargin = 3,
            AxisLabelRightMargin = 0,
            AxisLabelFormat = isTemp ? "0.0" : "0.##",
            LowerBound = sticky?.Lower,
            UpperBound = sticky?.Upper,
        };

        string chart;
        try
        {
            chart = AsciiChart.Sharp.AsciiChart.Plot(sampled, options);
            chart = System.Text.RegularExpressions.Regex.Replace(chart, "\x1b\\[[0-9;]*m", string.Empty);
        }
        catch
        {
            chart = string.Join(" ", sampled.Select(v => v.ToString("0.#", CultureInfo.CurrentCulture)));
        }

        // Append a time axis below the chart; asciichart-sharp has no X-axis API.
        var timeAxis = BuildTimeAxis(picked);

        sb.AppendLine("## Trend (asciichart · text chart)");
        sb.AppendLine();
        sb.AppendLine("```");
        sb.AppendLine(chart);
        sb.AppendLine(timeAxis);
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.CurrentCulture, $"Current **{sensor.DisplayValue}** · Unit `{sensor.Unit}` · Approximately 3-minute window · Points {sampled.Length}/{series.Count}");

        if (isTemp)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.CurrentCulture, $"Thresholds: Warm {ThresholdPolicy.WarmC:0}° · Hot {ThresholdPolicy.HotC:0}° · Critical {ThresholdPolicy.CriticalC:0}°");
        }

        sb.AppendLine();
        sb.AppendLine("## Recent samples");
        sb.AppendLine();
        sb.AppendLine("| Time | Value |");
        sb.AppendLine("| --- | --- |");
        foreach (var (ts, v) in series.TakeLast(8).Reverse())
        {
            var text = isTemp ? $"{v:0}°C" : $"{v:0.#}{sensor.Unit}";
            sb.AppendLine(CultureInfo.CurrentCulture, $"| {ts.ToLocalTime():HH:mm:ss} | {text} |");
        }

        return [new MarkdownContent(sb.ToString())];
    }

    /// <summary>
    /// Generate an X-axis label row with the same width as the chart using its first and last timestamps.
    /// Leave about eight characters on the left to align with the Y-axis labels.
    /// </summary>
    private static string BuildTimeAxis(
        List<(DateTimeOffset Ts, double Value)> points)
    {
        if (points.Count < 2) return string.Empty;

        var t0 = points[0].Ts.ToLocalTime();
        var t1 = points[^1].Ts.ToLocalTime();
        var mid = points[points.Count / 2].Ts.ToLocalTime();

        // Align with the asciichart left edge: Offset(3) plus the label column width.
        const string pad = "        "; // 8 spaces
        var left = t0.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        var center = mid.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        var right = t1.ToString("HH:mm:ss", CultureInfo.CurrentCulture);

        // Place three timestamps evenly along one baseline.
        var span = 56; // Approximate chart width.
        var line = new char[span];
        for (var i = 0; i < span; i++) line[i] = ' ';

        void Place(string text, int col)
        {
            if (col < 0) col = 0;
            for (var i = 0; i < text.Length && col + i < span; i++)
                line[col + i] = text[i];
        }

        Place(left, 0);
        Place(center, Math.Max(left.Length + 2, (span - center.Length) / 2));
        Place(right, Math.Max(0, span - right.Length));

        return pad + new string(line).TrimEnd();
    }
}
