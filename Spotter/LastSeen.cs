using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>
/// When and where somebody from the player search was near you last, for when they are not anymore. Only the last time and
/// only until you log out: never on the disk, in the log, or a list of times, since that would be a record of what other
/// people do.
/// </summary>
public sealed class LastSeen
{
    /// <summary>While a zone changes, people from the one before can still be there for a moment.</summary>
    private static readonly TimeSpan SettleTakes = TimeSpan.FromSeconds(2);

    private readonly Dictionary<WatchedPlayer, Sight> _last = new();
    private uint _zone;
    private DateTime _zoneSince;

    /// <param name="Name">What was looked for then: with another name or world in that line, it is about somebody else.</param>
    private sealed record Sight(string Name, string From, DateTime When, string Place, string World);

    /// <summary>Everyone from the player search who is near you, each time that was read.</summary>
    /// <param name="list">The names in the player search.</param>
    /// <param name="world">The one you are on.</param>
    public void See(IReadOnlyCollection<SpotEntry> near, List<WatchedPlayer> list, uint zone, Func<string> place, string world, DateTime now)
    {
        if (_last.Count > 0)
            foreach (var gone in _last.Keys.Where(w => !list.Contains(w)).ToList())
                _last.Remove(gone);

        if (zone != _zone)
        {
            _zone = zone;
            _zoneSince = now;
        }

        if (near.Count == 0 || now - _zoneSince < SettleTakes)
            return;

        foreach (var watched in list)
            if (near.Any(watched.Is))
                _last[watched] = new Sight(watched.Name, watched.World, now, place(), world);
    }

    /// <summary>One line about it, or null when they were not seen.</summary>
    /// <param name="world">The one you are on now. Another one is named.</param>
    /// <param name="brief">For where there is little room.</param>
    public string? Text(WatchedPlayer watched, string world, DateTime now, bool brief = false)
    {
        if (!_last.TryGetValue(watched, out var last) || last.Name != watched.Name || last.From != watched.World)
            return null;

        var where = last.World.Length == 0 || last.World == world ? last.Place
            : last.Place.Length == 0 ? last.World : $"{last.Place} ({last.World})";
        if (brief)
            return $"Seen {Brief(now - last.When)}{(where.Length > 0 ? $": {where}" : string.Empty)}";

        return $"Last seen {Ago(now - last.When)}{(where.Length > 0 ? $", {where}" : string.Empty)}";
    }

    /// <summary>How many of them were seen.</summary>
    public int Count => _last.Count;

    public void Forget() => _last.Clear();

    private static string Brief(TimeSpan time)
        => time < TimeSpan.FromMinutes(1) ? "just now" : time < TimeSpan.FromHours(1) ? $"{time.Minutes} min ago" : $"{(int)time.TotalHours} h {time.Minutes} min ago";

    private static string Ago(TimeSpan time)
    {
        if (time < TimeSpan.FromMinutes(1))
            return "a moment ago";

        var hours = (int)time.TotalHours;
        var minutes = Some(time.Minutes, "minute");
        return (hours == 0 ? minutes : time.Minutes == 0 ? Some(hours, "hour") : $"{Some(hours, "hour")} and {minutes}") + " ago";
    }

    private static string Some(int number, string what) => $"{number} {what}{(number == 1 ? string.Empty : "s")}";
}
