using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>Whose profile you opened from Spotter, by their id in the sync plugin, for as many days as the settings say.</summary>
public static class OpenedProfiles
{
    /// <summary>What can be picked, in days. Nothing older than the last one is kept.</summary>
    public static readonly int[] Days = [1, 3, 7, 30];

    public static string Label(int days)
        => days switch
        {
            1 => "1 day",
            7 => "1 week",
            30 => "1 month",
            _ => $"{days} days"
        };

    public static bool Has(SpotterSettings settings, string uid, DateTime now)
        => settings.OpenedProfiles.TryGetValue(uid, out var when) && now - when < TimeSpan.FromDays(settings.OpenedProfileDays);

    /// <summary>Remembers this one from now on, and forgets the oldest. To be saved afterwards.</summary>
    public static void Add(SpotterSettings settings, string uid, DateTime now)
    {
        if (uid.Length == 0)
            return;

        var tooOld = TimeSpan.FromDays(Days[^1]);
        foreach (var (old, _) in settings.OpenedProfiles.Where(p => now - p.Value >= tooOld).ToList())
            settings.OpenedProfiles.Remove(old);
        settings.OpenedProfiles[uid] = now;
    }
}
