// Copyright (c) HardwareMonitor. MIT license.

using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// CPU Tctl source: prefer the SYSTEM TempHelperServer named pipe, which needs no disk writes;
/// fall back to the ProgramData file. Scheduled-task registration and restarts are also managed here.
/// </summary>
public static class ElevatedTempHelper
{
    public const string TaskName = "HardwareMonitorTempHelper";
    public const string PipeName = "HardwareMonitorTemp";
    private static DateTimeOffset _lastRestart = DateTimeOffset.MinValue;

    public static bool IsTaskInstalled()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/query /tn {TaskName}",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            });
            proc?.WaitForExit(3000);
            return proc?.ExitCode == 0;
        }
        catch { return false; }
    }

    public static bool EnsureAutoStart()
    {
        var script = Path.Combine(Path.GetTempPath(), "hwmon-install-temp-task.ps1");
        // The previous task referenced a missing h.exe in the settings directory and had no pipe server.
        // Reuse the packaged executable in -TempHelper mode; see TempHelperServer.
        var exe = Path.Combine(AppContext.BaseDirectory, "HardwareMonitorExtension.exe").Replace("'", "''");
        File.WriteAllText(script, $"""
            $action = New-ScheduledTaskAction -Execute '{exe}' -Argument '-TempHelper'
            $trigger = New-ScheduledTaskTrigger -AtStartup
            $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -RunLevel Highest
            $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -RestartCount 5 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero)
            Register-ScheduledTask -TaskName '{TaskName}' -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
            Start-ScheduledTask -TaskName '{TaskName}' | Out-Null
            """);
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }
        catch { return false; }
    }

    public static void TryRestartHelper()
    {
        if (DateTimeOffset.UtcNow - _lastRestart < TimeSpan.FromSeconds(30))
            return;
        _lastRestart = DateTimeOffset.UtcNow;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/run /tn {TaskName}",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }
        catch { }
    }

    /// <summary>Read 16 bytes from the pipe: temperature as double, then ticks as long. Fall back to the file on timeout or failure.</summary>
    public static double? TryReadCpuTemperature()
    {
        var t = ReadFromPipe();
        if (t is > 1 and < 150) return t;
        return ReadFromFile();
    }

    private static double? ReadFromPipe()
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".", PipeName, PipeDirection.In, PipeOptions.Asynchronous);
            client.Connect(300);
            var buf = new byte[16];
            var n = 0;
            while (n < buf.Length)
            {
                var r = client.Read(buf, n, buf.Length - n);
                if (r <= 0) break;
                n += r;
            }

            if (n >= 8)
            {
                var temp = BitConverter.ToDouble(buf, 0);
                if (!double.IsFinite(temp) || temp <= 1 || temp >= 150)
                    return null;
                // Validate timestamp freshness; the server responds after each sampling cycle.
                if (n >= 16)
                {
                    var ticks = BitConverter.ToInt64(buf, 8);
                    if (ticks <= 0 || DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) > TimeSpan.FromMinutes(5))
                        return null;
                }
                return temp;
            }
        }
        catch
        {
            TryRestartHelper();
        }

        return null;
    }

    private static double? ReadFromFile()
    {
        try
        {
            var file = @"C:\ProgramData\HardwareMonitorTemp\cpu-temp.bin";
            if (!File.Exists(file)) return null;
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length < 16) return null;
            var t = BitConverter.ToDouble(bytes, 0);
            var ticks = BitConverter.ToInt64(bytes, 8);
            if (!double.IsFinite(t) || t < 1 || t > 150 || ticks <= 0) return null;
            if (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) > TimeSpan.FromMinutes(5))
                return null;
            return t;
        }
        catch
        {
            return null;
        }
    }
}
