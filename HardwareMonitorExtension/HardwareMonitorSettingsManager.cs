// Copyright (c) HardwareMonitor. MIT license.
// Follow the official Helpers/SettingsManager.cs pattern.

using System.IO;
using HardwareMonitorExtension.Services;
using HardwareMonitorExtension.Pages;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Windows.Foundation;

namespace HardwareMonitorExtension;

internal sealed partial class HardwareMonitorSettingsManager : JsonSettingsManager
{
    private readonly SensorHub _hub;
    private readonly List<(SensorView View, string Key, ToggleSetting Toggle)> _visibilityToggles = [];
    private bool _syncingVisibility;
    private (string?, string?, string?, bool, bool) _savedGeneral;
    private (string?, string?, string?, bool, bool) GeneralValues =>
        (_refreshMs.Value, _hotC.Value, _critC.Value, _compactDefault.Value, _mergeLoad.Value);

    private static readonly string Namespace = "HardwareMonitorExtension";

    private static string Namespaced(string propertyName) => $"{Namespace}.{propertyName}";

    private readonly TextSetting _refreshMs = new(
        Namespaced(nameof(RefreshMs)),
        "内容页刷新间隔 (ms)",
        "500–3000，页面可见时生效",
        "1000");

    private readonly TextSetting _hotC = new(
        Namespaced(nameof(HotC)),
        "过热阈值 (°C)",
        "达到该温度显示橙色",
        "80");

    private readonly TextSetting _critC = new(
        Namespaced(nameof(CriticalC)),
        "危险阈值 (°C)",
        "达到该温度显示红色并预警",
        "90");

    private readonly ToggleSetting _compactDefault = new(
        Namespaced(nameof(CompactByDefault)),
        "默认紧凑布局",
        "打开列表时隐藏次要字段（Compact）",
        false);

    private readonly ToggleSetting _mergeLoad = new(
        Namespaced(nameof(MergeLoadInDock)),
        "快捷栏合并显示占用",
        "温度读数后附加同硬件占用百分比，节省空间",
        true);

    public int RefreshMs => ParseInt(_refreshMs.Value, 1000, 500, 3000);
    public double HotC => ParseDouble(_hotC.Value, 80);
    public double CriticalC => ParseDouble(_critC.Value, 90);
    public bool CompactByDefault => _compactDefault.Value;
    public bool MergeLoadInDock => _mergeLoad.Value;

    internal static string SettingsJsonPath()
    {
        var directory = Utilities.BaseSettingsPath("HardwareMonitorExtension");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "settings.json");
    }

    internal static string PinsJsonPath()
    {
        var directory = Utilities.BaseSettingsPath("HardwareMonitorExtension");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "pinned-sensors.json");
    }

    internal static string VisibilityJsonPath() => Path.Combine(
        Path.GetDirectoryName(SettingsJsonPath())!, "sensor-visibility.json");

    public HardwareMonitorSettingsManager(SensorHub hub)
    {
        _hub = hub;
        FilePath = SettingsJsonPath();

        Settings.Add(_refreshMs);
        Settings.Add(_hotC);
        Settings.Add(_critC);
        Settings.Add(_compactDefault);
        Settings.Add(_mergeLoad);

        LoadSettings();
        _savedGeneral = GeneralValues;

        foreach (var view in Enum.GetValues<SensorView>())
        {
            foreach (var category in Enum.GetValues<HardwareCategory>())
                AddVisibilityToggle(view, SensorVisibilityStore.CategoryKey(category), category.ToString());
            foreach (var type in Enum.GetValues<VisibilitySensorType>())
                AddVisibilityToggle(view, SensorVisibilityStore.TypeKey(type), SensorVisibilityPage.TypeName(type));
        }
        _hub.Visibility.Changed += (_, _) =>
        {
            _syncingVisibility = true;
            try
            {
                foreach (var (view, key, toggle) in _visibilityToggles)
                    toggle.Value = _hub.Visibility.Enabled(view, key);
            }
            finally { _syncingVisibility = false; }
        };

        Settings.SettingsChanged += OnSettingsChanged;
        ApplyToHub();
    }

    private void OnSettingsChanged(object sender, Settings e)
    {
        if (_syncingVisibility) return;
        var changes = _visibilityToggles.GroupBy(t => t.View)
            .Select(g => (View: g.Key, Values: g.Select(t => (t.Key, t.Toggle.Value)).ToArray())).ToArray();
        foreach (var (view, values) in changes) _hub.Visibility.Set(view, values);
        if (_savedGeneral != GeneralValues)
        {
            SaveSettings();
            _savedGeneral = GeneralValues;
        }
        ApplyToHub();
    }

    private void AddVisibilityToggle(SensorView view, string key, string label)
    {
        var toggle = new ToggleSetting(Namespaced($"Visibility.{view}.{key}"),
            $"{SensorVisibilityPage.ViewName(view)}: {label}",
            "Visibility only. For individual sensors and Select All, Deselect All or Restore Defaults, open the Sensor visibility command.",
            _hub.Visibility.Enabled(view, key));
        _visibilityToggles.Add((view, key, toggle));
        Settings.Add(toggle);
    }

    private void ApplyToHub()
    {
        ThresholdPolicy.HotC = HotC;
        ThresholdPolicy.CriticalC = CriticalC;
        _hub.SetIntervalMs(RefreshMs);
        _hub.MergeLoadInDock = MergeLoadInDock;
    }

    private static int ParseInt(string? raw, int fallback, int min, int max)
    {
        if (!int.TryParse(raw, out var v)) return fallback;
        return Math.Clamp(v, min, max);
    }

    private static double ParseDouble(string? raw, double fallback)
    {
        if (!double.TryParse(raw, out var v)) return fallback;
        return v;
    }
}
