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
using var band = new TemperatureDockBand(hub, page);
Check(band.Items.Length == 3 && ((ListItem)band.Items[0]).Title == "--°C", "Missing hardware shows three unavailable values in one widget");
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
Check(cpuItem.Title == "--°C", "Failed reading clears a previously valid temperature");
Check(band.Items.Length == 3 && ((ListItem)band.Items[1]).Title == "--°C", "Disconnected GPUs clear old values");
Check(((ListItem)band.Items[2]).Subtitle == "HDD", "Drive disconnection restores the short single-drive label");
Check(page.ItemChanges > 0, "List receives live update notifications");
Check(page.GetItems().Length == 2, "List contains only discovered temperature devices");
Check(((ListItem)page.GetItems()[1]).Subtitle.Contains("Device /hdd/0", StringComparison.Ordinal), "List identifies the physical drive");
hub.Publish(cpu, gpu, disk);
Check(((ListItem)band.Items[1]).Title == "50°C", "Reconnected GPU readings return");
using var provider = new HardwareMonitorCommandsProvider();
Check(provider.TopLevelCommands().Length == 1, "Only one temperature command remains");
Check(provider.GetDockBands().Length == 1, "Exactly one combined native Dock band is exposed");
Check(band.Id == "hardwaremonitor.temperatures", "The combined widget has a stable identifier");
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
Console.WriteLine($"{checks} temperature checks passed.");
