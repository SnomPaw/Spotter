using System;
using System.Diagnostics;
using System.Globalization;

namespace Spotter;

/// <summary>How long Spotter takes to draw, for one line in the log when it is closed or the log is asked for.</summary>
public sealed class SpotTimer
{
    /// <summary>Less says nothing: the first frames are always slower.</summary>
    private const int EnoughFrames = 200;

    private long _frames;
    private long _drawing;
    private long _scans;
    private long _scanning;
    private long _longestScan;
    private long _buttons;
    private long _lines;
    private long _started;

    public static long Now => Stopwatch.GetTimestamp();

    public void StartFrame() => _started = Now;

    public void EndFrame(int lines)
    {
        _frames++;
        _lines += lines;
        _drawing += Now - _started;
    }

    public void Scanned(long since)
    {
        var took = Now - since;
        _scans++;
        _scanning += took;
        _longestScan = Math.Max(_longestScan, took);
    }

    public void DrewButtons(long since) => _buttons += Now - since;

    /// <summary>What was measured since the last time, or null when that is too little. Starts anew.</summary>
    public string? Take()
    {
        var text = _frames < EnoughFrames
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"drew {_frames} frames in {Ms(_drawing) / _frames:0.000} ms each: {Ms(_scanning) / _frames:0.000} for reading who is around " +
                $"({_scans} times, {(_scans == 0 ? 0 : Ms(_scanning) / _scans):0.00} ms each, {Ms(_longestScan):0.00} at most), " +
                $"{Ms(_buttons) / _frames:0.000} for the sync plugins' buttons, with {(double)_lines / _frames:0.0} lines on the screen.");
        _frames = _drawing = _scans = _scanning = _longestScan = _buttons = _lines = 0;
        return text;
    }

    private static double Ms(long ticks) => ticks * 1000d / Stopwatch.Frequency;
}
