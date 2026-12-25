using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>
/// Keeps who targeted you while Spotter itself is loaded again, for example after a build. It stays in the memory of the
/// game and never goes to the disk, so it is gone once the game is closed.
/// </summary>
public static class TargetMemory
{
    private const string Place = "Spotter.WhoTargetedYou";

    /// <summary>Leaves them for the next Spotter. Only plain values: anything of Spotter's own would keep the old one loaded.</summary>
    public static void Keep(IEnumerable<TargetVisit> visits)
        => AppDomain.CurrentDomain.SetData(Place, visits
            .Select(v => (v.Person.Key, v.Person.Id, v.Person.Name, v.Person.World, Kind: (int)v.Person.Kind, v.Last, (v.Times, v.Now)))
            .ToArray());

    /// <summary>What the Spotter before this one left, or nothing.</summary>
    public static IReadOnlyList<TargetVisit> Take()
    {
        var kept = AppDomain.CurrentDomain.GetData(Place) as (string Key, ulong Id, string Name, string World, int Kind, DateTime Last, (int Times, bool Now) How)[];
        AppDomain.CurrentDomain.SetData(Place, null);
        return kept?.Select(k => new TargetVisit(new SpotEntry(k.Key, k.Id, k.Name, k.World, (SpotKind)k.Kind, 0f), k.Last, k.How.Times, k.How.Now)).ToList() ?? [];
    }
}
