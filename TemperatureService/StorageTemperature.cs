// Copyright (c) HardwareMonitor. MIT license.
using System.Buffers.Binary;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HardwareMonitorExtension.Services;

/// <summary>Service-only, read-only Windows storage queries for drives missing from LibreHardwareMonitor.</summary>
internal static partial class StorageTemperature
{
    internal sealed record Drive(int Index, TemperatureReading Reading);

    internal static IReadOnlyList<Drive> Read()
    {
        var readings = new List<Drive>();
        using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk");
        using var disks = search.Get();
        foreach (ManagementObject disk in disks)
        using (disk)
        {
            if (Convert.ToUInt16(disk["BusType"], CultureInfo.InvariantCulture) == 15 ||
                !int.TryParse(disk["DeviceId"]?.ToString(), out var index)) continue;
            var id = disk["UniqueId"]?.ToString();
            if (string.IsNullOrWhiteSpace(id)) id = disk.Path.RelativePath;
            var name = disk["FriendlyName"]?.ToString() ?? $"Drive {index}";
            double? value = null;
            try
            {
                using var counters = disk.GetRelated("MSFT_StorageReliabilityCounter");
                foreach (ManagementObject counter in counters)
                using (counter)
                    if (counter["Temperature"] is { } raw &&
                        TemperaturePolicy.IsValid(TemperatureCategory.HDD, Convert.ToDouble(raw, CultureInfo.InvariantCulture)))
                        value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException) { }
            value ??= ReadDevice(index);
            readings.Add(new(index, new("storage:" + id, TemperatureCategory.HDD, name,
                "storage:" + id + "/temperature", "Drive temperature", value)));
        }
        return readings;
    }

    internal static double? ReadDevice(int index)
    {
        using var handle = CreateFile($@"\\.\PhysicalDrive{index}", 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid) return null;
        // Microsoft winioctl.h: STORAGE_PROPERTY_QUERY, temperature descriptor, NVMe SMART log.
        // https://learn.microsoft.com/windows/win32/fileio/working-with-nvme-devices
        var query = new byte[560];
        var response = new byte[4096];
        foreach (var property in new[] { 52, 51 })
        {
            BinaryPrimitives.WriteInt32LittleEndian(query, property);
            if (QueryProperty(handle, 0x2D1400, query, 12, response, response.Length, out var length, 0) &&
                ParseTemperature(response.AsSpan(0, length)) is { } temperature) return temperature;
        }
        foreach (var property in new[] { 50, 49 })
        {
            Array.Clear(query);
            BinaryPrimitives.WriteInt32LittleEndian(query, property);
            BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(8), 3);
            BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(12), 2);
            BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(16), 2);
            BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(24), 40);
            BinaryPrimitives.WriteInt32LittleEndian(query.AsSpan(28), 512);
            if (QueryProperty(handle, 0x2D1400, query, query.Length, response, response.Length, out var length, 0) &&
                ParseNvme(response.AsSpan(0, length)) is { } temperature) return temperature;
        }
        return null;
    }

    internal static double? ParseTemperature(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24) return null;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(data[12..]);
        double? highest = null;
        for (var i = 0; i < count && 24 + (i + 1) * 16 <= data.Length; i++)
        {
            var entry = data[(24 + i * 16)..];
            var value = BinaryPrimitives.ReadInt16LittleEndian(entry[2..]);
            if (!TemperaturePolicy.IsValid(TemperatureCategory.HDD, value)) continue;
            if (BinaryPrimitives.ReadUInt16LittleEndian(entry) == 0) return value;
            if (highest is null || value > highest) highest = value;
        }
        return highest;
    }

    internal static double? ParseNvme(ReadOnlySpan<byte> data)
    {
        if (data.Length < 48 || BinaryPrimitives.ReadInt32LittleEndian(data[8..]) != 3 ||
            BinaryPrimitives.ReadInt32LittleEndian(data[12..]) != 2) return null;
        var offset = BinaryPrimitives.ReadInt32LittleEndian(data[24..]);
        var length = BinaryPrimitives.ReadInt32LittleEndian(data[28..]);
        if (offset < 40 || offset > data.Length - 11 || length < 3 || length > data.Length - 8 - offset) return null;
        var value = BinaryPrimitives.ReadUInt16LittleEndian(data[(8 + offset + 1)..]) - 273.15;
        return TemperaturePolicy.IsValid(TemperatureCategory.HDD, value) ? value : null;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);
    [LibraryImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryProperty(SafeFileHandle device, uint code, byte[] input, int inputLength,
        [Out] byte[] output, int outputLength, out int returned, nint overlapped);
}
