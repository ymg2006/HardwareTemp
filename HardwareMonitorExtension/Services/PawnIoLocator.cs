// Copyright (c) HardwareMonitor. MIT license.

using Microsoft.Win32;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// Locate the local PawnIO installation for the backend status label.
/// PawnIO device ACLs can deny normal-user access with 0x80070005.
/// This locator does not read sensors; the SYSTEM helper supplies CPU temperatures. See TempHelperServer.
/// </summary>
public static class PawnIoLocator
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";

    public static string? FindInstallDirectory()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.OpenSubKey(UninstallKey);
                var loc = key?.GetValue("InstallLocation") as string;
                if (!string.IsNullOrWhiteSpace(loc) && Directory.Exists(loc))
                    return Path.GetFullPath(loc);
            }
            catch
            {
                // ignore
            }
        }

        var fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "PawnIO");
        return Directory.Exists(fallback) ? fallback : null;
    }
}
