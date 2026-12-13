// Copyright (c) HardwareMonitor. MIT license.
using System.IO.Pipes;
using System.Text.Json;

namespace HardwareMonitorExtension.Services;

internal sealed record TemperatureMessage(DateTimeOffset SampledAt, TemperatureReading[] Devices);

/// <summary>Read-only IPC with bounded waits, payload size and sample age.</summary>
internal static class TemperaturePipe
{
    internal const string Name = "HardwareMonitor.Temperatures.v1";
    internal const string ServiceName = "HardwareMonitorTemperatures";
    internal const int MaximumBytes = 65536;

    internal static TemperatureSnapshot? Read()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.In, PipeOptions.Asynchronous,
                System.Security.Principal.TokenImpersonationLevel.Anonymous);
            pipe.ConnectAsync(100, timeout.Token).GetAwaiter().GetResult();
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            int length;
            while ((length = pipe.ReadAsync(chunk, timeout.Token).AsTask().GetAwaiter().GetResult()) != 0)
            {
                if (buffer.Length + length > MaximumBytes) return null;
                buffer.Write(chunk, 0, length);
            }
            return Decode(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or JsonException)
        { return null; }
    }

    internal static TemperatureSnapshot? Decode(ReadOnlySpan<byte> bytes, DateTimeOffset now)
    {
        if (bytes.Length > MaximumBytes) return null;
        var message = JsonSerializer.Deserialize<TemperatureMessage>(bytes);
        if (message is null || message.Devices is null || message.SampledAt > now.AddSeconds(2) ||
            now - message.SampledAt > TimeSpan.FromSeconds(10)) return null;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var device in message.Devices)
            if (device is null || string.IsNullOrEmpty(device.HardwareId) || !ids.Add(device.HardwareId) ||
                !Enum.IsDefined(device.Category) ||
                (device.Celsius is { } value && !TemperaturePolicy.IsValid(device.Category, value))) return null;
        return new(message.Devices);
    }
}
