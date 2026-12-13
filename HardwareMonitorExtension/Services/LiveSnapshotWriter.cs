// Copyright (c) HardwareMonitor. MIT license.

using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// Write sampling snapshots to live-data.js for index.html to load through a script tag in the same directory.
/// Write only while the dashboard is active to avoid continuous disk activity when it is closed.
/// </summary>
public static class LiveSnapshotWriter
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Keep writing briefly after the dashboard opens even when file access timestamps are unreliable.</summary>
    private static readonly TimeSpan OpenGrace = TimeSpan.FromSeconds(90);

    /// <summary>How long a read of live-data.js keeps the dashboard active.</summary>
    private static readonly TimeSpan AccessTtl = TimeSpan.FromSeconds(15);

    private static DateTimeOffset _lastWrite = DateTimeOffset.MinValue;
    private static DateTimeOffset _lastWriteUtc = DateTimeOffset.MinValue;
    private static DateTimeOffset _dashboardOpenUntil = DateTimeOffset.MinValue;

    public static string DashboardDir =>
        Utilities.BaseSettingsPath("HardwareMonitorExtension");

    public static string LiveDataPath => Path.Combine(DashboardDir, "live-data.js");

    /// <summary>Start the write window when the user opens the dashboard through the extension.</summary>
    public static void NotifyDashboardOpen()
    {
        _dashboardOpenUntil = DateTimeOffset.UtcNow + OpenGrace;
    }

    /// <summary>
    /// The dashboard is active when:
    /// 1) It was recently opened through an extension command; or
    /// 2) live-data.js was read after the last write; script refreshes may update its access time.
    /// </summary>
    public static bool IsDashboardActive()
    {
        var now = DateTimeOffset.UtcNow;
        if (now < _dashboardOpenUntil)
            return true;

        try
        {
            var path = LiveDataPath;
            if (!File.Exists(path))
                return false;

            var access = File.GetLastAccessTimeUtc(path);
            // Writing may also update access time; require a read clearly later than the previous write.
            if (_lastWriteUtc > DateTimeOffset.MinValue &&
                access <= _lastWriteUtc.AddSeconds(1))
            {
                return false;
            }

            return now - access < AccessTtl;
        }
        catch
        {
            return false;
        }
    }

    public static void Write(SensorSnapshot snap, HistoryStore history, SensorVisibilityStore visibility, int maxHistory = 90, bool force = false)
    {
        // Settings changes and sampling can publish concurrently; serialize the whole payload and write.
        lock (Gate) WriteCore(snap, history, visibility, maxHistory, force);
    }

    private static void WriteCore(SensorSnapshot snap, HistoryStore history, SensorVisibilityStore visibility, int maxHistory, bool force)
    {
        if (!IsDashboardActive())
            return;

        var now = DateTimeOffset.UtcNow;
        if (!force && now - _lastWrite < TimeSpan.FromMilliseconds(900))
            return;
        _lastWrite = now;

        try
        {
            var sensors = visibility.Filter(SensorView.WebDashboard, snap.Sensors).Select(s =>
            {
                var series = history.Snapshot(s.Id)
                    .TakeLast(maxHistory)
                    .Select(p => Math.Round(p.Value, 2))
                    .ToArray();
                return new
                {
                    id = s.Id,
                    group = s.Group,
                    name = s.Name,
                    @short = s.ShortLabel,
                    kind = s.Kind.ToString().ToLowerInvariant(),
                    unit = s.Unit,
                    value = Math.Round(s.Value, 2),
                    source = s.Source,
                    history = series,
                };
            }).ToArray();

            var payload = new
            {
                timestamp = snap.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                stale = snap.IsStale,
                backend = "LHM+PawnIO",
                sensors,
            };

            var json = JsonSerializer.Serialize(payload, Json);
            var js = "window.__HW_LIVE__ = " + json + ";\n";

            var path = LiveDataPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, js, new UTF8Encoding(false));

            _lastWriteUtc = DateTimeOffset.UtcNow;
        }
        catch
        {
            // A failed dashboard write must not interrupt sampling.
        }
    }
}
