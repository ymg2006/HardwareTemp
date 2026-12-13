using System.Text.Json;
using HardwareMonitorExtension.Services;

var root = Path.Combine(Path.GetTempPath(), "HardwareMonitorVisibilityChecks", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
Microsoft.CommandPalette.Extensions.Toolkit.Utilities.PathForTests = root;
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
    Console.WriteLine($"PASS {name}");
}
SensorReading Reading(string id, HardwareCategory category, SensorKind kind = SensorKind.Temperature) =>
    new(id, "Translated group", "Translated sensor", "Test", kind, 42, "°C", "Device", "Metric")
    { Category = category, HardwareId = id[..id.LastIndexOf('/')] };

try
{
    var path = Path.Combine(root, "sensor-visibility.json");
    var store = new SensorVisibilityStore(path);
    var sensors = new[] { Reading("/gpu/0/temp", HardwareCategory.GPU), Reading("/gpu/1/temp", HardwareCategory.GPU),
        Reading("/cpu/0/load", HardwareCategory.CPU, SensorKind.Load), Reading("/disk/0/rate", HardwareCategory.Storage, SensorKind.Throughput) };
    store.Discover(sensors);
    foreach (var view in Enum.GetValues<SensorView>())
        Check(ReferenceEquals(store.Filter(view, sensors), sensors), $"{view}: default returns original unfiltered snapshot");
    Check(!File.Exists(path), "Discovery and default filtering do not write preferences");

    var events = 0;
    store.Changed += (_, _) => events++;
    store.Set(SensorView.CommandPalette, [(SensorVisibilityStore.SensorKey(sensors[0].Id), false)]);
    Check(events == 1 && store.Filter(SensorView.CommandPalette, sensors).Count == 3, "Individual change applies synchronously");
    Check(store.Filter(SensorView.Dock, sensors).Count == 4 && store.Filter(SensorView.WebDashboard, sensors).Count == 4, "Three views are independent");
    Check(store.IsVisible(SensorView.CommandPalette, sensors[1]), "Second GPU remains visible");
    Check(!store.IsVisible(SensorView.CommandPalette, sensors[0] with { Name = "Renamed", Group = "English", HardwareName = "Renamed GPU" }), "Display names do not affect preferences");
    store.Set(SensorView.Dock, [(SensorVisibilityStore.CategoryKey(HardwareCategory.GPU), false)]);
    store.Set(SensorView.WebDashboard, [(SensorVisibilityStore.TypeKey(VisibilitySensorType.DataTransferRate), false)]);
    Check(store.Filter(SensorView.Dock, sensors).Count == 2, "Dock category filter");
    Check(store.Filter(SensorView.WebDashboard, sensors).Count == 3, "Dashboard type filter");

    var saved = File.ReadAllText(path);
    var writeTime = File.GetLastWriteTimeUtc(path);
    var cached = store.Filter(SensorView.CommandPalette, sensors);
    for (var i = 0; i < 100; i++) store.Discover(sensors);
    store.Set(SensorView.CommandPalette, [(sensors[0].Id, false)]);
    Check(ReferenceEquals(cached, store.Filter(SensorView.CommandPalette, sensors)), "Repeated filtering reuses cached output");
    Check(File.ReadAllText(path) == saved && File.GetLastWriteTimeUtc(path) == writeTime && events == 3, "Repeated discovery and unchanged rules do not write or notify");

    var reloaded = new SensorVisibilityStore(path);
    Check(!reloaded.IsVisible(SensorView.WebDashboard, sensors[3]), "Sensor type preferences survive reload");
    reloaded.Discover([]);
    Check(!reloaded.IsVisible(SensorView.Dock, sensors[0].Id), "Disconnected device retains its category rule and metadata after reload");
    reloaded.Discover(sensors);
    Check(!reloaded.IsVisible(SensorView.CommandPalette, sensors[0]), "Reconnected sensor retains individual preference");
    var newGpu = Reading("/gpu/2/temp", HardwareCategory.GPU);
    reloaded.Discover([newGpu]);
    Check(reloaded.IsVisible(SensorView.CommandPalette, newGpu) && !reloaded.IsVisible(SensorView.Dock, newGpu), "New GPU is visible by default and respects disabled categories");
    Check(!reloaded.IsVisible(SensorView.CommandPalette, sensors[0]), "Discovery preserves existing rules");

    foreach (var category in Enum.GetValues<HardwareCategory>())
    {
        var r = Reading($"/test/{category}/value", category);
        reloaded.Set(SensorView.WebDashboard, [(SensorVisibilityStore.CategoryKey(category), false)]);
        Check(!reloaded.IsVisible(SensorView.WebDashboard, r), $"Category {category}");
        reloaded.RestoreDefaults(SensorView.WebDashboard);
    }
    foreach (var kind in Enum.GetValues<SensorKind>())
    {
        var r = Reading("/test/type/value", HardwareCategory.Other, kind);
        var type = SensorVisibilityStore.TypeOf(kind);
        reloaded.Set(SensorView.WebDashboard, [(SensorVisibilityStore.TypeKey(type), false)]);
        Check(!reloaded.IsVisible(SensorView.WebDashboard, r), $"Type {kind} mapped to {type}");
        reloaded.RestoreDefaults(SensorView.WebDashboard);
    }

    reloaded.DeselectAll(SensorView.CommandPalette);
    var unchangedTime = File.GetLastWriteTimeUtc(path);
    reloaded.DeselectAll(SensorView.CommandPalette);
    Check(File.GetLastWriteTimeUtc(path) == unchangedTime, "Repeated Deselect All does not rewrite preferences");
    Check(reloaded.Filter(SensorView.CommandPalette, sensors).Count == 0 && !reloaded.IsVisible(SensorView.CommandPalette, newGpu), "Deselect All includes future sensors");
    reloaded.SelectAll(SensorView.CommandPalette);
    Check(ReferenceEquals(reloaded.Filter(SensorView.CommandPalette, sensors), sensors), "Select All clears every exclusion");
    reloaded.DeselectAll(SensorView.CommandPalette);
    reloaded.RestoreDefaults(SensorView.CommandPalette);
    Check(new SensorVisibilityStore(path).Filter(SensorView.CommandPalette, sensors).Count == 4, "Restore Defaults persists original behavior");
    Check(!reloaded.IsVisible(SensorView.Dock, sensors[0]), "Restoring one view preserves another view");

    var pins = new PinnedSensorStore(Path.Combine(root, "pins.json"));
    pins.Set(sensors.Select(s => s.Id));
    reloaded.DeselectAll(SensorView.Dock);
    Check(pins.Ids.Count == 4, "Visibility does not remove Dock pins");
    reloaded.RestoreDefaults(SensorView.Dock);
    Check(pins.Ids.All(id => reloaded.IsVisible(SensorView.Dock, id)), "Restoring Dock shows existing pins");
    var merged = sensors[0] with { MergedLoadText = "25%", MergedLoadSensorId = "/gpu/0/load" };
    reloaded.Set(SensorView.Dock, [(SensorVisibilityStore.TypeKey(VisibilitySensorType.Load), false)]);
    Check(!reloaded.CanShowMergedLoad(SensorView.Dock, merged), "Hidden Load type is excluded from merged temperature widgets");
    Check(reloaded.CanShowMergedLoad(SensorView.CommandPalette, merged), "Merged load visibility is independent between views");
    reloaded.RestoreDefaults(SensorView.Dock);
    reloaded.Set(SensorView.Dock, [(merged.MergedLoadSensorId, false)]);
    Check(!reloaded.CanShowMergedLoad(SensorView.Dock, merged), "Individually hidden load is excluded from merged temperature widgets");

    var history = new HistoryStore();
    foreach (var s in sensors) history.Push(s.Id, DateTimeOffset.UtcNow, s.Value);
    var snapshot = new SensorSnapshot(DateTimeOffset.UtcNow, sensors, false);
    reloaded.DeselectAll(SensorView.WebDashboard);
    LiveSnapshotWriter.Write(snapshot, history, reloaded, force: true);
    Check(!File.Exists(LiveSnapshotWriter.LiveDataPath), "Inactive dashboard does not write");
    LiveSnapshotWriter.NotifyDashboardOpen();
    LiveSnapshotWriter.Write(snapshot, history, reloaded, force: true);
    using (var json = ReadLive()) Check(json.RootElement.GetProperty("sensors").GetArrayLength() == 0, "Dashboard receives valid empty snapshot");
    Check(snapshot.Sensors.Count == 4 && history.Count(sensors[0].Id) == 1, "Filtering retains underlying snapshot and history");
    reloaded.RestoreDefaults(SensorView.WebDashboard);
    LiveSnapshotWriter.Write(snapshot, history, reloaded, force: true);
    using (var json = ReadLive()) Check(json.RootElement.GetProperty("sensors").GetArrayLength() == 4, "Dashboard immediately receives restored sensors");

    var invalid = Path.Combine(root, "invalid.json");
    File.WriteAllText(invalid, "{broken");
    var recovery = new SensorVisibilityStore(invalid);
    Check(recovery.LoadError is not null && recovery.IsVisible(SensorView.Dock, sensors[0]), "Damaged settings retain default display and expose load error");
    recovery.DeselectAll(SensorView.Dock);
    Check(File.ReadAllText(invalid + ".invalid-backup") == "{broken", "Damaged preferences are backed up before saving");
    // Chart formatting must retain the user's culture after making providers explicit.
    var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
    try
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        double[] values = [1.5, 2.5];
        var englishChart = AsciiChart.Sharp.AsciiChart.Plot(values);
        Check(englishChart.Contains("2.50", StringComparison.Ordinal), "Default chart options retain decimal labels");
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        var frenchChart = AsciiChart.Sharp.AsciiChart.Plot(values, new() { Height = 2 });
        Check(frenchChart.Contains("2,50", StringComparison.Ordinal), "Chart labels follow the current culture");
        double[][] coloredSeries = [[1.0, 2.0], [2.0, 1.0]];
        var coloredChart = AsciiChart.Sharp.AsciiChart.Plot(coloredSeries,
            new() { Height = 2, SeriesColors = [AsciiChart.Sharp.AnsiColor.Cyan, AsciiChart.Sharp.AnsiColor.Red] });
        Check(coloredChart.Contains("\x1b[96m", StringComparison.Ordinal) && coloredChart.Contains("\x1b[91m", StringComparison.Ordinal),
            "Multiple chart series retain their ANSI color codes");
    }
    finally { System.Globalization.CultureInfo.CurrentCulture = originalCulture; }
    Console.WriteLine($"{checks} checks passed.");

    JsonDocument ReadLive()
    {
        var js = File.ReadAllText(LiveSnapshotWriter.LiveDataPath);
        return JsonDocument.Parse(js["window.__HW_LIVE__ = ".Length..].Trim().TrimEnd(';'));
    }
}
finally { Directory.Delete(root, recursive: true); }

namespace Microsoft.CommandPalette.Extensions.Toolkit
{
    // Test adapter for the native Toolkit's settings-directory lookup; production filtering/writing code is linked above.
    public static class Utilities
    {
        public static string PathForTests { get; set; } = string.Empty;
        public static string BaseSettingsPath(string _) => PathForTests;
    }
}
