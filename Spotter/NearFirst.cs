using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>
/// Shows the names of who is near you above the others, the closest first. The saved order is not touched, so they are back
/// at their place when they left.
/// </summary>
public sealed class NearFirst
{
    /// <summary>People walk around all the time, so not at every step.</summary>
    public const long EveryMs = 1000;

    /// <summary>Who leaves stays up for a moment: somebody at the edge of what the game shows comes and goes.</summary>
    public const long LeavesAfterMs = 5000;

    private readonly Dictionary<WatchedPlayer, long> _seen = new();
    private List<WatchedPlayer> _near = [];
    private long? _next;

    /// <param name="hold">Nothing may move now, since you are about to click something.</param>
    public void Update(long now, IReadOnlyDictionary<WatchedPlayer, SpotEntry> here, bool hold)
    {
        foreach (var player in here.Keys)
            _seen[player] = now;
        if (_next is { } next && (hold || now < next))
            return;

        _next = now + EveryMs;
        foreach (var (player, at) in _seen.ToList())
            if (now - at >= LeavesAfterMs)
                _seen.Remove(player);

        // Who left a moment ago keeps the order among each other, below those who are here.
        _near = _seen.Keys.OrderBy(p => here.TryGetValue(p, out var person) ? person.Distance : float.MaxValue).ThenBy(p => Place(_near, p)).ToList();
    }

    public void Forget()
    {
        _seen.Clear();
        _near = [];
        _next = null;
    }

    public bool Has(WatchedPlayer player) => _near.Contains(player);

    /// <summary>The names in the order to show them in.</summary>
    public List<WatchedPlayer> Order(IEnumerable<WatchedPlayer> saved, List<WatchedFolder> folders)
    {
        var order = saved.OrderBy(p => Place(_near, p)).ToList();
        SearchFolders.Arrange(order, folders);
        return order;
    }

    private static int Place(List<WatchedPlayer> near, WatchedPlayer player) => near.IndexOf(player) is >= 0 and var place ? place : int.MaxValue;
}
