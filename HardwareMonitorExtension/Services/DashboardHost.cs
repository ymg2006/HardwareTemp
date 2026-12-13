// Copyright (c) HardwareMonitor. MIT license.

using System.Diagnostics;
using System.IO;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// Extract the packaged index.html into a user-writable directory and open it through file://
/// so the dashboard works with one click and needs no additional hosting environment.
/// </summary>
public static class DashboardHost
{
    public const string FileName = "index.html";

    public static string EnsureDashboardFile()
    {
        var dir = Utilities.BaseSettingsPath("HardwareMonitorExtension");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, FileName);

        // Prefer the packaged dashboard and its CSS/JavaScript assets.
        var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        var packaged = Path.Combine(assets, FileName);
        if (File.Exists(packaged))
        {
            try
            {
                File.Copy(packaged, dest, overwrite: true);
                foreach (var extra in new[] { "styles.css", "app.js", "live-data.js" })
                {
                    var src = Path.Combine(assets, extra);
                    if (File.Exists(src))
                        File.Copy(src, Path.Combine(dir, extra), overwrite: true);
                }
            }
            catch
            {
                // Reuse the existing files if they are currently locked.
            }

            return dest;
        }

        if (!File.Exists(dest))
            File.WriteAllText(dest, FallbackHtml);

        return dest;
    }

    public static void OpenDashboard()
    {
        var path = EnsureDashboardFile();
        // Start a live-data.js write window when opening; later reads can extend activity through file access times.
        LiveSnapshotWriter.NotifyDashboardOpen();
        var uri = new Uri(path).AbsoluteUri;
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
    }

    public static OpenUrlCommand CreateOpenCommand()
    {
        var path = EnsureDashboardFile();
        return new OpenUrlCommand(new Uri(path).AbsoluteUri);
    }

    private const string FallbackHtml =
        """
        <!DOCTYPE html>
        <html lang="en-US"><head><meta charset="utf-8"><title>Hardware Monitor</title>
        <style>body{font:14px/1.5 Segoe UI,sans-serif;background:#0b0d10;color:#e8eef7;padding:24px}
        </style></head><body>
        <h1>Hardware Monitor</h1>
        <p>The full dashboard was not included in this package. Copy the project's <code>index.html</code> into this directory.</p>
        </body></html>
        """;
}
