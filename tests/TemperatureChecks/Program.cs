using HardwareMonitorExtension;
using HardwareMonitorExtension.Dock;
using HardwareMonitorExtension.Pages;
using HardwareMonitorExtension.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

var checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    checks++;
    Console.WriteLine($"PASS {description}");
}
Check(Enum.GetValues<TemperatureCategory>().Length == 3, "Only CPU, GPU and HDD categories exist");
foreach (var category in Enum.GetValues<TemperatureCategory>())
{
    foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -51, 201 })
        Check(!TemperaturePolicy.IsValid(category, invalid), $"{category} rejects invalid temperature {invalid}");
    Check(TemperaturePolicy.IsValid(category, 42), $"{category} accepts a measured temperature");
    Check(TemperaturePolicy.Label(category, 0, 1) == category.ToString(), $"{category} has a short single-device label");
    Check(TemperaturePolicy.Label(category, 1, 2) == $"{category} 2", $"{category} distinguishes multiple devices");
}
Check(!TemperaturePolicy.IsValid(TemperatureCategory.CPU, 0), "Zero driver CPU reading is unavailable");
Check(TemperaturePolicy.Priority(TemperatureCategory.CPU, "CPU Package") < TemperaturePolicy.Priority(TemperatureCategory.CPU, "CPU Core #1"), "CPU package is preferred to an individual core");
Check(TemperaturePolicy.Priority(TemperatureCategory.CPU, "CPU (Tctl/Tdie)") == 0, "CPU Tctl/Tdie is preferred");
Check(TemperaturePolicy.Priority(TemperatureCategory.GPU, "GPU Core") < TemperaturePolicy.Priority(TemperatureCategory.GPU, "GPU Hot Spot"), "GPU core is preferred to hot spot");
Check(TemperaturePolicy.Priority(TemperatureCategory.GPU, "GPU Core") < TemperaturePolicy.Priority(TemperatureCategory.GPU, "GPU Memory"), "GPU core is preferred to memory");
Check(TemperaturePolicy.Priority(TemperatureCategory.HDD, "Composite") < TemperaturePolicy.Priority(TemperatureCategory.HDD, "Temperature #2"), "Drive composite temperature is preferred");
Check(TemperaturePolicy.Priority(TemperatureCategory.CPU, "cpu package") == 0, "Sensor priority is case insensitive");
TemperatureReading Reading(string id, TemperatureCategory category, double? value) => new(id, category, "Device " + id, id + "/temperature/0", "Temperature", value);
var cpu = Reading("/cpu/0", TemperatureCategory.CPU, 45.4);
var gpu = Reading("/gpu/0", TemperatureCategory.GPU, 50);
var gpu2 = Reading("/gpu/1", TemperatureCategory.GPU, 55);
var disk = Reading("/hdd/0", TemperatureCategory.HDD, 34);
var disk2 = Reading("/hdd/1", TemperatureCategory.HDD, 36);
using var hub = new SensorHub();
using var page = new SensorsListPage(hub);
using var custom = new SensorsListPage(hub, "custom");
using var hiddenPage = new SensorsListPage(hub, "hidden");
using var graph = new TemperatureGraphPage(hub, page, custom, hiddenPage);
using var band = new TemperatureDockBand(hub, graph, hiddenPage);
Check(band.Items.Length == 1 && ((ListItem)band.Items[0]).Subtitle == "Collector unavailable", "Missing collector shows a clickable diagnostic state");
hub.Publish(cpu, gpu, gpu2, disk, disk2);
Check(band.Items.Length == 5, "All physical GPUs and drives appear in the same widget");
var cpuItem = (ListItem)band.Items[0];
Check(cpuItem.Title == "45°C" && cpuItem.Subtitle == "CPU", "Native CPU tile has temperature above its short label");
Check(((ListItem)band.Items[2]).Subtitle == "GPU 2", "Second GPU has a distinct label");
Check(((ListItem)band.Items[4]).Subtitle == "HDD 2", "Second drive has a distinct label");
Check(cpuItem.Icon?.Glyph == "\uE9D9", "CPU uses the official PowerToys glyph");
Check(((ListItem)band.Items[1]).Icon?.Glyph == "\uE950", "GPU uses the official PowerToys glyph");
Check(((ListItem)band.Items[3]).Icon?.Glyph == "\uEDA2", "HDD uses the official PowerToys hard-drive glyph");
var cpuItems = band.Items;
hub.Publish(cpu with { Celsius = 46 }, gpu, gpu2, disk, disk2);
Check(ReferenceEquals(band.Items, cpuItems) && ReferenceEquals(cpuItem, band.Items[0]), "Sampling updates reuse native items and collections");
Check(cpuItem.Title == "46°C", "Temperatures update immediately");
hub.Publish(cpu with { Celsius = null }, disk);
Check(!band.Items.Contains(cpuItem), "Failed reading removes a previously valid temperature");
Check(band.Items.Length == 1 && ((ListItem)band.Items[0]).Title == "34°C", "Disconnected GPUs clear old values");
Check(((ListItem)band.Items[0]).Subtitle == "HDD", "Drive disconnection restores the short single-drive label");
Check(page.ItemChanges > 0, "List receives live update notifications");
Check(page.GetItems().Length == 4, "Picker exposes only modes supported by discovered drive");
Check(custom.GetItems().Any(item => ((ListItem)item).Title.Contains("Device /hdd/0", StringComparison.Ordinal)), "Custom picker identifies the physical drive");
hub.Publish(cpu, gpu, disk);
Check(((ListItem)band.Items[1]).Title == "50°C", "Reconnected GPU readings return");
using var provider = new HardwareMonitorCommandsProvider();
Check(provider.TopLevelCommands().Length == 1, "Only one temperature command remains");
Check(provider.GetDockBands().Length == 1, "Exactly one combined native Dock band is exposed");
Check(band.Id == "hardwaremonitor.temperatures", "The combined widget has a stable identifier");
Check(band.DisplayTitle == "Temperatures", "Add Widget title is Temperatures");
Check(TemperaturePolicy.IsMeasurement("Composite Temperature"), "Actual NVMe composite measurements are accepted");
foreach (var name in new[] { "Warning Temperature", "Critical Temperature", "Over Threshold", "Distance to TjMax" })
    Check(!TemperaturePolicy.IsMeasurement(name), $"{name} cannot masquerade as a live reading");
Check(!TemperaturePolicy.IsValid(TemperatureCategory.HDD, 0), "Unsupported zero SMART data is unavailable");
var descriptor = new byte[56];
System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(12), 2);
System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(descriptor.AsSpan(26), 32);
System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(40), 1);
System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(descriptor.AsSpan(42), 60);
Check(StorageTemperature.ParseTemperature(descriptor) == 32, "Windows composite reading wins over a secondary sensor");
Check(StorageTemperature.ParseTemperature(descriptor.AsSpan(0, 30)) is null, "Truncated storage descriptors are rejected");
System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(descriptor.AsSpan(26), short.MinValue);
Check(StorageTemperature.ParseTemperature(descriptor) == 60, "Unsupported composite sentinel falls back to a real sensor");
Array.Clear(descriptor);
Check(StorageTemperature.ParseTemperature(descriptor) is null, "Empty storage descriptors never produce zero degrees");
var nvme = new byte[560];
void Dword(int offset, int value) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(nvme.AsSpan(offset), value);
Dword(8, 3); Dword(12, 2); Dword(24, 40); Dword(28, 512);
System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(nvme.AsSpan(49), 310);
Check(Math.Abs(StorageTemperature.ParseNvme(nvme)!.Value - 36.85) < 0.001, "NVMe SMART Kelvin data converts to Celsius");
Dword(24, int.MaxValue);
Check(StorageTemperature.ParseNvme(nvme) is null, "Overflowing protocol offsets are rejected");
Dword(24, 40); Dword(28, 513);
Check(StorageTemperature.ParseNvme(nvme) is null, "Truncated protocol payloads are rejected");
Dword(28, 512); Dword(8, 1);
Check(StorageTemperature.ParseNvme(nvme) is null, "Non-NVMe protocol responses are rejected");
var now = DateTimeOffset.UtcNow;
byte[] Message(DateTimeOffset date, params TemperatureReading[] devices) =>
    System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new TemperatureMessage(date, devices));
Check(TemperaturePipe.Decode(Message(now, cpu, gpu, disk), now)?.Devices.Count == 3, "Fresh service snapshots are accepted");
Check(TemperaturePipe.Decode(Message(now.AddMinutes(-1), cpu), now) is null, "Stale service snapshots are rejected");
Check(TemperaturePipe.Decode(Message(now.AddMinutes(1), cpu), now) is null, "Future service timestamps are rejected");
Check(TemperaturePipe.Decode(Message(now, cpu, cpu), now) is null, "Duplicate hardware identifiers are rejected");
Check(TemperaturePipe.Decode(Message(now, cpu with { Celsius = 0 }), now) is null, "Invalid service readings are rejected");
Check(TemperaturePipe.Decode(Message(now, cpu with { Category = (TemperatureCategory)99 }), now) is null, "Unexpected service categories are rejected");
Check(TemperaturePipe.Decode(new byte[TemperaturePipe.MaximumBytes + 1], now) is null, "Oversized service payloads are rejected");
var thermal = new ThermalSensor[]
{
    new("core:1", "CPU Core #1", "core", 40), new("core:2", "CPU Core #2", "core", 60),
    new("package:0", "CPU Package", "package", 55), new("gpu:0", "GPU 1 Core", "gpu", 45),
    new("gpu:1", "GPU 2 Hot Spot", "gpu", 65), new("board:0", "VRM", "board", 50),
    new("storage:0", "Drive 1", "storage", 35), new("other:0", "DIMM", "other", 38),
};
var all = new TemperatureSnapshot([cpu, gpu, disk]) { Sensors = thermal };
var defaults = new TemperaturePreferences();
Check(TemperatureSelection.AvailableModes(all).Length == 8, "All modes are available when their sources exist");
Check(TemperatureSelection.AvailableModes(TemperatureSnapshot.Empty).Length == 0, "No dead modes are advertised");
Check(TemperatureSelection.Visible(all, defaults).Count == 3, "Default mode preserves per-device temperatures");
IReadOnlyList<ThermalSensor> Mode(string mode) => TemperatureSelection.Resolve(all, defaults with { Mode = mode });
Check(Mode("highest_core").Single().Label == "CPU Core #2", "Highest core is labeled with the actual hottest core");
Check(Mode("average_core").Single().Celsius == 50, "Average mode computes the mean of individual cores only");
Check(Mode("all_cores").Count == 2, "All cores mode includes every individual core");
Check(Mode("package").Single().Id == "package:0", "Package mode selects the CPU package");
Check(Mode("gpu").Count == 2, "GPU mode includes multiple GPUs and hotspot measurements");
Check(Mode("board").Count == 2 && Mode("board")[0].Group == "board" && Mode("board")[1].Group == "storage", "Board mode includes VRM and storage");
Check(TemperatureSelection.Resolve(all, defaults with { Mode = "custom", SelectedSensorIds = ["gpu:1", "other:0"] }).Count == 2, "Custom mode accepts sensors across groups");
var absent = all with { Sensors = thermal.Where(s => s.Group != "core").ToArray() };
Check(TemperatureSelection.Resolve(absent, defaults with { Mode = "all_cores" }).Single().Group == "package", "Unavailable cores fall back to package");
Check(!TemperatureSelection.AvailableModes(absent).Contains("all_cores"), "Unavailable core modes are omitted");
Check(TemperatureSelection.Resolve(all, defaults with { Mode = "custom", SelectedSensorIds = ["disconnected"] }).Single().Group == "package", "Disconnected custom selection falls back without changing preferences");
var labels = new Dictionary<string, string>(StringComparer.Ordinal) { ["old:core"] = "CPU Core #1" };
Check(TemperatureSelection.Matches("core:1", thermal, ["old:core"], labels), "Unique label fallback survives shifted enumeration indexes");
Check(!TemperatureSelection.Matches("core:1", thermal.Append(new("core:3", "CPU Core #1", "core", 42)).ToArray(), ["old:core"], labels), "Ambiguous labels cannot select the wrong device");
Check(!TemperatureSelection.Matches("core:1", thermal.Append(new("old:core", "Different", "core", 42)).ToArray(), ["old:core"], labels), "Existing saved IDs take precedence over label matches");
Check(ThermalGroups.Classify("Cpu", "CPU Core #12") == "core", "Numbered CPU cores are classified dynamically");
Check(ThermalGroups.Classify("Cpu", "CPU Core Max") != "core", "Aggregate core measurements cannot skew the mean");
Check(ThermalGroups.Classify("Cpu", "CPU (Tctl/Tdie)") == "package", "Tctl and Tdie are CPU package sources");
Check(ThermalGroups.Classify("SuperIO", "VRM") == "board", "Motherboard child sensors are board sources");
Check(TemperatureSelection.Format(40, defaults with { Fahrenheit = true }) == "104°F", "Fahrenheit conversion preserves Celsius measurements");
Check(TemperatureSelection.Color(80, defaults) == "Warning" && TemperatureSelection.Color(90, defaults) == "Attention", "Warning and critical thresholds retain 80/90 Celsius defaults");
var preferencePath = Path.Combine(Path.GetTempPath(), "temperature-checks-" + Guid.NewGuid().ToString("N"), "preferences.json");
try
{
    var store = new TemperaturePreferencesStore(preferencePath);
    Check(!File.Exists(preferencePath), "Defaults never write a settings file");
    store.Update(store.Value with { Mode = "all_cores" });
    store.SetHidden(thermal[0], true, thermal);
    Check(TemperatureSelection.Visible(all, store.Value).Single().Id == "core:2", "Hiding one core leaves the other visible");
    store.SetHidden(thermal[1], true, thermal);
    Check(TemperatureSelection.Visible(all, store.Value).Count == 0, "Hiding the last item yields an explicit all-hidden state");
    var reloaded = new TemperaturePreferencesStore(preferencePath);
    Check(reloaded.Value.Mode == "all_cores" && reloaded.Value.HiddenSensorIds.Length == 2, "Mode and hidden choices persist across store recreation");
    reloaded.SetHidden(thermal[0], false, thermal);
    Check(TemperatureSelection.Visible(all, reloaded.Value).Single().Id == "core:1", "One-click restore shows exactly the restored sensor");
    reloaded.SetSelected(thermal[3], true, thermal);
    reloaded.SetSelected(thermal[4], true, thermal);
    reloaded.Update(reloaded.Value with { Mode = "custom" });
    var saved = new TemperaturePreferencesStore(preferencePath);
    Check(saved.Value.SelectedSensorIds.Length == 2 && TemperatureSelection.Visible(all, saved.Value).Count == 2, "Custom IDs and labels survive reload");
    var before = File.GetLastWriteTimeUtc(preferencePath);
    _ = TemperatureSelection.Visible(absent, saved.Value);
    Check(File.GetLastWriteTimeUtc(preferencePath) == before && saved.Value.SelectedSensorIds.Length == 2, "Discovery and fallback never rewrite saved preferences");
    saved.SetSelected(thermal[3], false, thermal);
    Check(saved.Value.SelectedSensorIds.SequenceEqual(new[] { "gpu:1" }), "Individual custom sensors can be deselected");
    saved.RestoreDefaults();
    Check(TemperatureSelection.Visible(all, saved.Value).Count == 3 && saved.Value.HiddenSensorIds.Length == 0 && saved.Value.Mode == "summary", "Restore defaults returns the original display behavior");
    Check(new TemperaturePreferencesStore(preferencePath).Value.Mode == "summary", "Restored defaults persist");
    var canonical = new TemperatureSnapshot([cpu]) { Sensors = [new(cpu.SensorId, "Canonical CPU package", "package", 45)] };
    store.SetHidden(TemperatureSelection.Candidates(canonical, defaults)[0], true, TemperatureSelection.Catalog(canonical));
    Check(store.Value.SensorLabels[cpu.SensorId] == "Canonical CPU package", "Summary hide actions store the canonical provider label");
    File.WriteAllText(preferencePath, "{\"Mode\":\"custom\",\"SelectedSensorIds\":[null]}");
    Check(new TemperaturePreferencesStore(preferencePath).Value.Mode == "summary", "Invalid persisted IDs recover to defaults");
    File.WriteAllText(preferencePath, "{");
    Check(new TemperaturePreferencesStore(preferencePath).Value.Mode == "summary", "Corrupt settings recover without breaking the widget");
}
finally { if (Directory.Exists(Path.GetDirectoryName(preferencePath))) Directory.Delete(Path.GetDirectoryName(preferencePath)!, true); }
var session = new TemperatureGraphSession();
session.Sample(thermal);
Check(session.Values("core:1").Length == 0, "Closed graph collects no history");
session.Open();
for (var index = 0; index < 70; index++) session.Sample(thermal);
Check(session.Values("core:1").Length == 60, "Graph history is bounded to 60 session samples");
session.Close();
Check(session.Values("core:1").Length == 0, "Closing the card discards all graph history");
session.Open();
Check(session.Values("core:1").Length == 0, "Reopening starts with a fresh graph");
session.Close();
hub.PublishSnapshot(all);
hub.Preferences.Update(defaults with { Mode = "all_cores" });
Check(band.Items.Length == 2, "Mode changes immediately update the Dock without restarting");
var hideCommand = (TemperatureAction)((CommandContextItem)((ListItem)band.Items[0]).MoreCommands[0]).Command!;
hideCommand.Invoke();
Check(band.Items.Length == 2 && ((ListItem)band.Items[1]).Title == "+ Hidden (1)", "Dock hide action adds the compact Hidden pill");
var restoreCommand = (TemperatureAction)((ListItem)hiddenPage.GetItems()[0]).Command!;
restoreCommand.Invoke();
Check(band.Items.Length == 2 && ((ListItem)band.Items[0]).Subtitle == "CPU Core #1", "Hidden picker restores one sensor immediately");
Windows.Foundation.TypedEventHandler<object, Microsoft.CommandPalette.Extensions.IItemsChangedEventArgs> listener = (_, _) => { };
graph.ItemsChanged += listener;
var form = (TemperatureForm)graph.GetContent()[0];
var card = System.Text.Json.Nodes.JsonNode.Parse(form.DataJson)!;
Check(card["graphUrl"]!.GetValue<string>().StartsWith("data:image/svg+xml", StringComparison.Ordinal), "Single-click card uses the installed PowerToys native SVG graph pattern");
form.SubmitForm("{}", "{\"action\":\"hide\",\"id\":\"core:1\"}");
form.SubmitForm("{}", "{\"action\":\"hide\",\"id\":\"core:2\"}");
Check(System.Text.Json.Nodes.JsonNode.Parse(form.DataJson)!["status"]!.GetValue<string>().Contains("All sensors hidden", StringComparison.Ordinal), "All-hidden card retains a clear Restore control");
form.SubmitForm("{}", "{\"action\":\"show\",\"id\":\"core:1\"}");
Check(TemperatureSelection.Visible(all, hub.Preferences.Value).Single().Id == "core:1", "Card restores hidden sensors one by one");
graph.ItemsChanged -= listener;
Check(System.Text.Json.Nodes.JsonNode.Parse(form.DataJson) is not null, "Unloading retains valid template data while discarding session history");
Check(graph.Commands.Length == 6, "Native context includes previous, next, source, custom, hidden and Task Manager commands");
using var settings = new TemperatureSettings(hub);
var fahrenheit = settings.Settings.Entries.OfType<ToggleSetting>().Single();
var hotSetting = settings.Settings.Entries.OfType<TextSetting>().Single(setting => setting.Key == "temperature.hot");
var criticalSetting = settings.Settings.Entries.OfType<TextSetting>().Single(setting => setting.Key == "temperature.critical");
fahrenheit.Value = true; hotSetting.Value = "85"; criticalSetting.Value = "95";
settings.Settings.Notify();
Check(hub.Preferences.Value.Fahrenheit && hub.Preferences.Value.HotC == 85 && hub.Preferences.Value.CriticalC == 95, "Native settings save units and Celsius thresholds through the shared store");
Check(hub.Preferences.Value.Mode == "all_cores", "Changing units preserves the selected source mode");
criticalSetting.Value = "invalid";
settings.Settings.Notify();
Check(hub.Preferences.Value.CriticalC == 95, "Invalid threshold input cannot corrupt preferences");
var enriched = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new TemperatureMessage(now, [cpu], thermal));
Check(TemperaturePipe.Decode(enriched, now)?.Sensors.Count == 8, "Pipe preserves the complete normalized thermal catalog");
var invalidSensor = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new TemperatureMessage(now, [cpu], [thermal[0] with { Group = "invalid" }]));
Check(TemperaturePipe.Decode(invalidSensor, now) is null, "Unknown normalized sensor groups are rejected");
using (var release = new ManualResetEventSlim(false))
{
    var calls = 0;
    using var pump = new TemperatureSnapshotPump(() =>
    {
        Interlocked.Increment(ref calls);
        release.Wait();
        return all;
    });
    try
    {
        var pumpNow = DateTimeOffset.UtcNow;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        Check(TemperaturePipe.Decode(pump.Read(pumpNow), pumpNow)?.Devices.Count == 0 && timer.Elapsed < TimeSpan.FromSeconds(1), "Slow sampling returns a warming snapshot without blocking the pipe");
        Check(SpinWait.SpinUntil(() => Volatile.Read(ref calls) == 1, 2000), "The request starts one sampling worker");
        for (var index = 0; index < 20; index++) _ = pump.Read(pumpNow.AddSeconds(2));
        Check(Volatile.Read(ref calls) == 1, "Concurrent client demand cannot overlap slow hardware reads");
        release.Set();
        Check(SpinWait.SpinUntil(() => TemperaturePipe.Decode(pump.Read(pumpNow), DateTimeOffset.UtcNow)?.Sensors.Count == 8, 2000), "Completed sampling publishes a fresh full snapshot");
        Check(TemperaturePipe.Decode(pump.Read(pumpNow.AddSeconds(30)), pumpNow.AddSeconds(30))?.Devices.Count == 0, "Expired cached samples are never relabeled as fresh data");
    }
    finally { release.Set(); }
}
Console.WriteLine($"{checks} temperature checks passed.");
