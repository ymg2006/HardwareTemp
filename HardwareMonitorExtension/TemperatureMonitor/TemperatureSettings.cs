// Copyright (c) HardwareMonitor. MIT license.
using System.Globalization;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension;

internal sealed partial class TemperatureSettings : JsonSettingsManager, IDisposable
{
    private readonly SensorHub _hub;
    private readonly ToggleSetting _fahrenheit;
    private readonly TextSetting _hot;
    private readonly TextSetting _critical;
    private bool _sync;
    internal TemperatureSettings(SensorHub hub)
    {
        _hub = hub;
        var value = hub.Preferences.Value;
        _fahrenheit = new("temperature.fahrenheit", "Use Fahrenheit", "Thresholds are configured in Celsius", value.Fahrenheit);
        _hot = new("temperature.hot", "Warning threshold (°C)", "Show orange at or above this temperature", value.HotC.ToString(CultureInfo.InvariantCulture));
        _critical = new("temperature.critical", "Critical threshold (°C)", "Show red at or above this temperature", value.CriticalC.ToString(CultureInfo.InvariantCulture));
        Settings.Add(_fahrenheit); Settings.Add(_hot); Settings.Add(_critical);
        // The shared preference store owns persistence, including actions invoked outside settings.
        Settings.SettingsChanged += (_, _) => Save();
        hub.Preferences.Changed += OnSnapshot;
        Refresh();
    }
    private void Save()
    {
        if (_sync) return;
        var value = _hub.Preferences.Value;
        if (!double.TryParse(_hot.Value, CultureInfo.InvariantCulture, out var hot) || !double.IsFinite(hot) || hot is < 0 or > 150 ||
            !double.TryParse(_critical.Value, CultureInfo.InvariantCulture, out var critical) || !double.IsFinite(critical) || critical < hot || critical > 150) { Refresh(); return; }
        _hub.Preferences.Update(value with { Fahrenheit = _fahrenheit.Value, HotC = hot, CriticalC = critical });
    }
    private void OnSnapshot(object? sender, EventArgs args) => Refresh();
    private void Refresh()
    {
        _sync = true;
        try
        {
            var value = _hub.Preferences.Value;
            _fahrenheit.Value = value.Fahrenheit; _hot.Value = value.HotC.ToString(CultureInfo.InvariantCulture); _critical.Value = value.CriticalC.ToString(CultureInfo.InvariantCulture);
        }
        finally { _sync = false; }
    }
    public void Dispose() => _hub.Preferences.Changed -= OnSnapshot;
}
