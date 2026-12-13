// Copyright (c) HardwareMonitor. MIT license.

using System.IO.Pipes;
using LibreHardwareMonitor.Hardware;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// CPU temperature server; the SYSTEM scheduled task launches this executable with -TempHelper.
/// SYSTEM can load the LHM kernel driver to read AMD SMN / Intel MSR CPU temperatures.
/// The HardwareMonitorTemp named pipe returns 16 bytes: temperature as double, then ticks as long.
/// Also write a ProgramData fallback file for clients unable to use the pipe.
/// The previous task referenced a missing h.exe and had no pipe server, breaking the helper path.
/// </summary>
public static class TempHelperServer
{
    public static void Run()
    {
        using var mutex = new Mutex(true, @"Local\HardwareMonitorTempHelper", out var isNew);
        if (!isNew) return; // Another instance is already running.

        // Enable only CPU monitoring to minimize the resident SYSTEM process footprint.
        Computer? computer = null;
        try
        {
            computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = false,
                IsStorageEnabled = false,
                IsMotherboardEnabled = false,
                IsMemoryEnabled = false,
                IsNetworkEnabled = false,
                IsBatteryEnabled = false,
            };
            computer.Open();
        }
        catch
        {
            computer?.Close();
            computer = null;
        }

        try
        {
            RunLoop(computer);
        }
        finally
        {
            computer?.Close();
        }
    }

    private static void RunLoop(Computer? computer)
    {
        var lastTemp = 0d;
        var lastTicks = 0L;

        while (true)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // 1) Sample once per cycle, approximately matching the client refresh rate.
            try
            {
                var t = SampleCpuTemp(computer);
                if (t is > 1 and < 150)
                {
                    lastTemp = t.Value;
                    lastTicks = DateTime.UtcNow.Ticks;
                    WriteFallbackFile(lastTemp, lastTicks);
                }
            }
            catch
            {
                // Retain the previous value on failure; clients validate the fallback file timestamp.
            }

            // 2) Create a new pipe instance each cycle to avoid a busy loop after a broken connection.
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    ElevatedTempHelper.PipeName,
                    PipeDirection.Out,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                if (server.WaitForConnectionAsync().Wait(TimeSpan.FromSeconds(3)))
                {
                    var buf = new byte[16];
                    BitConverter.GetBytes(lastTemp).CopyTo(buf, 0);
                    BitConverter.GetBytes(lastTicks).CopyTo(buf, 8);
                    server.Write(buf, 0, buf.Length);
                    server.Flush();
                }
            }
            catch
            {
                // Discard a disconnected or timed-out client request and continue sampling.
            }
            finally
            {
                server?.Dispose();
            }

            // 3) Keep every cycle at least 500 ms long to prevent busy loops.
            var remain = 500 - (int)sw.ElapsedMilliseconds;
            if (remain > 0) Thread.Sleep(remain);
        }
    }

    /// <summary>Prefer CPU Package/Tctl/Tdie temperature; fall back to the highest valid core temperature.</summary>
    private static double? SampleCpuTemp(Computer? computer)
    {
        if (computer is null) return null;

        var cpu = computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        if (cpu is null) return null;

        cpu.Update();

        var temps = cpu.Sensors
            .Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue)
            .Select(s => (Name: s.Name, Value: (double)s.Value!.Value))
            .Where(s => s.Value > 0 && s.Value < 150)
            .ToList();

        if (temps.Count == 0) return null;

        var package = temps.FirstOrDefault(s =>
            s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
            s.Name.Contains("Tdie", StringComparison.OrdinalIgnoreCase) ||
            s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase));

        double? best = package.Name is not null ? package.Value : null;
        best ??= temps.Max(s => s.Value);
        return best;
    }

    private static void WriteFallbackFile(double temp, long ticks)
    {
        try
        {
            var dir = @"C:\ProgramData\HardwareMonitorTemp";
            Directory.CreateDirectory(dir);
            var buf = new byte[16];
            BitConverter.GetBytes(temp).CopyTo(buf, 0);
            BitConverter.GetBytes(ticks).CopyTo(buf, 8);
            File.WriteAllBytes(Path.Combine(dir, "cpu-temp.bin"), buf);
        }
        catch
        {
            // A failed fallback-file write must not interrupt the pipe service.
        }
    }
}
