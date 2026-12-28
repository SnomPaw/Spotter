using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>
/// Decides when a sound is due: when someone starts to target you, or somebody you look for comes near. Not again for
/// someone who did so a moment ago, so a clicky person does not turn it into an alarm. Different people can follow each other
/// as fast as they come, unless there is a pause.
/// </summary>
/// <param name="samePersonSeconds">See <see cref="SamePersonSeconds"/>.</param>
/// <param name="pauseSeconds">How long there is no other sound after one.</param>
/// <param name="together">Everyone new makes that pause start again, so a group that comes one after the other is one sound.</param>
public sealed class TargetChime(double samePersonSeconds = 30, double pauseSeconds = 0, bool together = false)
{
    /// <summary>What can be picked for <see cref="SamePersonSeconds"/>: in small steps first, then in bigger ones.</summary>
    public static readonly int[] Steps =
    [
        ..Enumerable.Range(0, 11), ..Enumerable.Range(3, 10).Select(i => i * 5), ..Enumerable.Range(5, 16).Select(i => i * 15)
    ];

    /// <summary>Which of the steps is the closest to it.</summary>
    public static int StepOf(int seconds) => Enumerable.Range(0, Steps.Length).MinBy(i => Math.Abs(Steps[i] - seconds));

    /// <summary>How long somebody has to be away before they count again.</summary>
    public double SamePersonSeconds { get; set; } = samePersonSeconds;

    private readonly TimeSpan _pause = TimeSpan.FromSeconds(pauseSeconds);

    private readonly Dictionary<string, DateTime> _last = new(StringComparer.Ordinal);
    private DateTime _pauseSince = DateTime.MinValue;
    private DateTime _before = DateTime.MinValue;

    /// <summary>Who was there the last time and still is did not stop in between, unless that was longer ago than this.</summary>
    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(10);

    /// <summary>To be called with everyone it is about, also while the sound is off, so turning it on stays quiet.</summary>
    public bool Due(IReadOnlyCollection<SpotEntry> people, DateTime now)
    {
        if (Newcomers(people, now).Count == 0)
            return false;

        var due = now - _pauseSince >= _pause;
        if (due || together)
            _pauseSince = now;
        return due;
    }

    /// <summary>Who is new among them. Instead of <see cref="Due"/>, not together with it.</summary>
    public List<SpotEntry> Newcomers(IReadOnlyCollection<SpotEntry> people, DateTime now)
    {
        var samePerson = TimeSpan.FromSeconds(SamePersonSeconds);
        foreach (var old in _last.Where(p => now - p.Value > samePerson && !(p.Value == _before && now - p.Value < LongestLook)).Select(p => p.Key).ToList())
            _last.Remove(old);

        var newcomers = people.Where(p => !_last.ContainsKey(p.Key)).ToList();
        foreach (var person in people)
            _last[person.Key] = now;
        _before = now;
        return newcomers;
    }

    /// <summary>A time in words, for the options.</summary>
    public static string Label(int seconds)
        => seconds <= 0 ? "Every time"
            : seconds == 1 ? "1 second"
            : seconds < 60 ? $"{seconds} seconds"
            : seconds % 60 == 0 ? seconds == 60 ? "1 minute" : $"{seconds / 60} minutes"
            : $"{seconds / 60} min {seconds % 60} s";
}
