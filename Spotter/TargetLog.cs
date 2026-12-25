using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>Someone who targeted you.</summary>
/// <param name="Last">When they last did, or now while <paramref name="Now"/>.</param>
/// <param name="Times">How often they started to.</param>
public sealed record TargetVisit(SpotEntry Person, DateTime Last, int Times, bool Now);

/// <summary>Who targets you and who did. Only kept in memory: <see cref="TargetMemory"/> has it while Spotter is loaded again.</summary>
public sealed class TargetLog
{
    private const int MostPeople = 100;

    /// <summary>Clicking away and back this quickly counts as one time.</summary>
    private static readonly TimeSpan SameTime = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, TargetVisit> _visits = new(StringComparer.Ordinal);

    public bool Knows(string key) => _visits.ContainsKey(key);

    public bool IsTargeting(string key) => _visits.TryGetValue(key, out var visit) && visit.Now;

    /// <summary>Those who do it now, then the others, the latest first.</summary>
    public IReadOnlyList<TargetVisit> Visits { get; private set; } = [];

    public void Update(IReadOnlyCollection<SpotEntry> targeting, DateTime now)
    {
        var seen = targeting.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var ended = _visits.Values.Where(v => v.Now && !seen.Contains(v.Person.Key)).ToList();
        if (targeting.Count == 0 && ended.Count == 0)
            return;

        foreach (var visit in ended)
            _visits[visit.Person.Key] = visit with { Now = false };

        foreach (var person in targeting)
        {
            if (!_visits.TryGetValue(person.Key, out var visit))
                _visits[person.Key] = new TargetVisit(person, now, 1, true);
            else
                _visits[person.Key] = visit with
                {
                    // It is another one after they logged out and in again.
                    Person = visit.Person with { Id = person.Id },
                    Last = now, Now = true, Times = visit.Now || now - visit.Last < SameTime ? visit.Times : visit.Times + 1
                };
        }

        Sort();
        foreach (var old in Visits.Skip(MostPeople))
            _visits.Remove(old.Person.Key);
        if (Visits.Count > MostPeople)
            Sort();
    }

    /// <summary>Goes on from what is left of before. Those who did it then are taken to have gone on, until the next update.</summary>
    public void Restore(IEnumerable<TargetVisit> visits)
    {
        foreach (var visit in visits)
            _visits.TryAdd(visit.Person.Key, visit);
        Sort();
    }

    public void Clear()
    {
        _visits.Clear();
        Visits = [];
    }

    private void Sort()
        => Visits = _visits.Values.OrderBy(v => !v.Now).ThenByDescending(v => v.Last)
            .ThenBy(v => v.Person.Key, StringComparer.Ordinal).ToList();
}
