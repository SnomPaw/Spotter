using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>
/// Which sounds are due because somebody from the player search came near. A group that comes one after the other is one
/// sound, but only for those who have the same one, so nobody with a sound of their own is missed.
/// </summary>
public sealed class Arrivals
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    private readonly TargetChime _people = new(60);
    private readonly Dictionary<int, DateTime> _last = new();

    /// <summary>To be called each time it was read who is around. Gives the sounds, with 0 for somebody who has none.</summary>
    /// <param name="soundOf">What plays for them.</param>
    public List<int> Due(IReadOnlyCollection<SpotEntry> near, Func<SpotEntry, int> soundOf, DateTime now)
    {
        var due = new List<int>();
        foreach (var sound in _people.Newcomers(near, now).Select(soundOf).Distinct())
        {
            if (!_last.TryGetValue(sound, out var last) || now - last >= Pause)
                due.Add(sound);
            _last[sound] = now;
        }

        return due;
    }
}
