// Copyright (c) HardwareMonitor. MIT license.

using System.Collections.Concurrent;

namespace HardwareMonitorExtension.Services;

/// <summary>
/// Independent Y-axis envelope for each sensor.
/// Rules:
/// - Expand a boundary when the series crosses it.
/// - Otherwise preserve the bounds; never shrink or repeatedly add padding.
/// </summary>
public sealed class StickyYRange
{
    private readonly ConcurrentDictionary<string, (double Min, double Max)> _map = new();
    private readonly double _padRatio;
    private readonly double _minSpan;

    public StickyYRange(double padRatio = 0.04, double minSpan = 1.0)
    {
        _padRatio = padRatio;
        _minSpan = minSpan;
    }

    public (double Lower, double Upper)? Expand(string key, IReadOnlyList<double> values)
    {
        if (values is null || values.Count == 0) return null;
        var finite = values.Where(double.IsFinite).ToList();
        if (finite.Count == 0) return null;

        var dataMin = finite.Min();
        var dataMax = finite.Max();
        if (dataMax - dataMin < 1e-9)
        {
            dataMin -= 0.5;
            dataMax += 0.5;
        }

        var range = _map.AddOrUpdate(
            key,
            _ => WithInitialPad(dataMin, dataMax),
            (_, old) => ExpandOnlyIfTouched(old, dataMin, dataMax));

        return range;
    }

    private (double, double) ExpandOnlyIfTouched(
        (double Min, double Max) old,
        double dataMin,
        double dataMax)
    {
        var lo = old.Min;
        var hi = old.Max;
        var expanded = false;

        // Expand only when data crosses the current boundary; otherwise leave it unchanged.
        if (dataMin < lo)
        {
            lo = dataMin;
            expanded = true;
        }

        if (dataMax > hi)
        {
            hi = dataMax;
            expanded = true;
        }

        if (!expanded)
            return old; // No boundary was crossed; preserve the range without shrinking or expanding.

        // Expand to new extrema and enforce only the minimum span, without accumulating percentage padding.
        if (hi - lo < _minSpan)
        {
            var mid = (lo + hi) / 2.0;
            lo = mid - _minSpan / 2.0;
            hi = mid + _minSpan / 2.0;
        }

        return (lo, hi);
    }

    /// <summary>Add visual padding only on the first observation of a series.</summary>
    private (double, double) WithInitialPad(double min, double max)
    {
        var span = Math.Max(max - min, _minSpan);
        var pad = span * _padRatio;
        var lo = min - pad;
        var hi = max + pad;
        if (hi - lo < _minSpan)
        {
            var mid = (lo + hi) / 2.0;
            lo = mid - _minSpan / 2.0;
            hi = mid + _minSpan / 2.0;
        }

        return (lo, hi);
    }

    public bool TryGet(string key, out (double Min, double Max) range) =>
        _map.TryGetValue(key, out range);

    public void Reset(string key) => _map.TryRemove(key, out _);

    public void Clear() => _map.Clear();
}

/// <summary>Process-wide expanding envelopes shared by list and detail pages.</summary>
public static class StickyYRanges
{
    public static readonly StickyYRange Default = new();
}
