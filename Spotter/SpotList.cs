using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>
/// The people in the window. While it is locked nobody is added, removed or moved: whoever leaves stays as a faded line
/// and works again when they are back. Otherwise whoever targets you comes first, unless <see cref="TargetingFirst"/> is off.
/// </summary>
public sealed class SpotList
{
    private List<SpotEntry> _entries = [];

    /// <summary>What <see cref="Matching"/> gave last, and for which list and text: it is asked every frame.</summary>
    private (List<SpotEntry> From, string Search, IReadOnlyList<SpotEntry> Found)? _matching;

    public SpotSort Sort { get; private set; }

    /// <summary>Whoever targets you is at the top, whatever the sorting. Counts from the next time it is sorted.</summary>
    public bool TargetingFirst { get; set; } = true;

    public bool Locked { get; private set; }

    public IReadOnlyList<SpotEntry> Entries => _entries;

    public void Lock(bool locked) => Locked = locked;

    /// <summary>Sorting is something you ask for, so it also works on a locked list.</summary>
    public void SetSort(SpotSort sort)
    {
        Sort = sort;
        _entries = Sorted(_entries);
    }

    public void Update(IReadOnlyCollection<SpotEntry> around)
    {
        if (!Locked)
        {
            _entries = Sorted(around);
            return;
        }

        var now = new Dictionary<string, SpotEntry>(StringComparer.Ordinal);
        foreach (var entry in around)
            now[entry.Key] = entry;
        _entries = _entries.Select(e => now.TryGetValue(e.Key, out var seen) ? seen : e with { Gone = true, Sync = null, Slappy = null, Targeting = false }).ToList();
    }

    public void Clear()
    {
        _entries = [];
        Locked = false;
    }

    /// <summary>Lets go of everything that belongs to another plugin, for while nobody looks at the list.</summary>
    public void DropPairs()
    {
        _entries = _entries.Select(e => e with { Sync = null }).ToList();
        _matching = null;
    }

    /// <summary>The lines whose name or world has the text in it.</summary>
    public IReadOnlyList<SpotEntry> Matching(string search)
    {
        if (_matching is { } last && ReferenceEquals(last.From, _entries) && last.Search == search)
            return last.Found;

        IReadOnlyList<SpotEntry> found = string.IsNullOrWhiteSpace(search) ? _entries : _entries.Where(e => Matches(e, search)).ToList();
        _matching = (_entries, search, found);
        return found;
    }

    public static bool Matches(SpotEntry entry, string search)
        => entry.Label.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);

    private List<SpotEntry> Sorted(IEnumerable<SpotEntry> entries)
    {
        var byName = StringComparer.OrdinalIgnoreCase;
        var targetingFirst = entries.OrderBy(e => TargetingFirst && !e.Targeting);
        var ordered = Sort switch
        {
            SpotSort.Distance => targetingFirst.ThenBy(e => e.Gone).ThenBy(e => e.Distance).ThenBy(e => e.Name, byName),
            SpotSort.Category => targetingFirst.ThenBy(e => e.Kind).ThenBy(e => e.Name, byName),
            SpotSort.Profile => targetingFirst.ThenBy(e => !e.HasProfile).ThenBy(e => e.Name, byName),
            SpotSort.Vram => targetingFirst.ThenByDescending(e => e.Vram).ThenBy(e => e.Name, byName),
            SpotSort.Triangles => targetingFirst.ThenByDescending(e => e.Triangles).ThenBy(e => e.Name, byName),
            // Of those who play one now, whoever began last.
            SpotSort.Sound => targetingFirst.ThenBy(e => e.Sound is not { Playing: true })
                .ThenByDescending(e => e.Sound is { Playing: true } playing ? playing.Started : e.Sound?.Last ?? DateTime.MinValue).ThenBy(e => e.Name, byName),
            _ => targetingFirst.ThenBy(e => e.Name, byName)
        };
        return ordered.ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
    }
}
