using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>Why a sync plugin paused somebody by itself.</summary>
public enum PauseReason
{
    Vram,
    Triangles,
    Height,

    /// <summary>Not paused: only their mods are left out, which is an option in PlayerSync.</summary>
    Filtered
}

/// <summary>What is known about an automatic pause.</summary>
/// <param name="Load">What was measured before it, as far as the plugin still knows that.</param>
public sealed record AutoPause(PauseReason Reason, ModLoad? Load);

/// <summary>Somebody around you whose mods are held back because of your limits.</summary>
/// <param name="Vram">Bytes, or -1 when it was not measured.</param>
/// <param name="Triangles">The same.</param>
public sealed record PausedPerson(SpotEntry Entry, SyncedPair Pair, PauseReason Reason, long Vram, long Triangles);

/// <summary>What the settings keep about somebody who was paused automatically.</summary>
public sealed class SavedPause
{
    public SpotKind Plugin { get; set; }
    public string Uid { get; set; } = string.Empty;

    /// <summary>The <see cref="SpotEntry.Key"/> of their character.</summary>
    public string Person { get; set; } = string.Empty;
    public long Vram { get; set; } = -1;
    public long Triangles { get; set; } = -1;
    public DateTime When { get; set; }
}

/// <summary>
/// Remembers which character was paused automatically and how heavy their mods were. A sync plugin knows a paused pair only
/// by their id, and forgets the numbers when it connects again.
/// </summary>
public sealed class AutoPauses(SpotterSettings settings, Action save)
{
    private static readonly TimeSpan TooOld = TimeSpan.FromDays(90);

    /// <summary>How heavy those were who are playing, because Lightless forgets that when it pauses them.</summary>
    private readonly Dictionary<string, (long Vram, long Triangles)> _playing = new(StringComparer.Ordinal);

    /// <summary>Everyone who is remembered from before.</summary>
    public IEnumerable<SavedPause> Known => settings.AutoPaused.Values;

    /// <summary>Everyone around you, each time that was read.</summary>
    public void Seen(IEnumerable<SpotEntry> players, DateTime now)
    {
        var changed = false;
        foreach (var player in players)
        {
            if (player.Sync is not { Uid.Length: > 0 } pair)
                continue;

            if (pair.Load is { } load)
                _playing[Key(pair)] = (load.Vram, load.TrianglesInUse);
            if (pair is not { Paused: true, Auto: { } auto })
            {
                // Playing again, or paused by hand since.
                changed |= settings.AutoPaused.Remove(Key(pair));
                continue;
            }

            var before = settings.AutoPaused.GetValueOrDefault(Key(pair));
            var (vram, triangles) = Numbers(auto, before);
            if (_playing.TryGetValue(Key(pair), out var last))
                (vram, triangles) = (vram < 0 ? last.Vram : vram, triangles < 0 ? last.Triangles : triangles);
            if (before != null && before.Person == player.Key && before.Vram == vram && before.Triangles == triangles)
                continue;

            settings.AutoPaused[Key(pair)] = new SavedPause
            {
                Plugin = pair.Plugin, Uid = pair.Uid, Person = player.Key, Vram = vram, Triangles = triangles, When = before?.When ?? now
            };
            changed = true;
        }

        if (!changed)
            return;

        foreach (var (key, _) in settings.AutoPaused.Where(p => now - p.Value.When >= TooOld).ToList())
            settings.AutoPaused.Remove(key);
        save();
    }

    /// <summary>Those of them whose mods are held back because of your limits.</summary>
    public List<PausedPerson> Among(IEnumerable<SpotEntry> players)
    {
        var found = new List<PausedPerson>();
        foreach (var player in players)
        {
            if (player.Sync is not { Auto: { } auto } pair)
                continue;

            var (vram, triangles) = Numbers(auto, settings.AutoPaused.GetValueOrDefault(Key(pair)));
            found.Add(new PausedPerson(player, pair, auto.Reason, vram, triangles));
        }

        return found;
    }

    /// <summary>The highest number first, or the names from A to Z. Whoever has no number is always last.</summary>
    public static List<PausedPerson> Sorted(IEnumerable<PausedPerson> people, PausedSort sort, bool reversed)
    {
        long Number(PausedPerson person) => sort == PausedSort.Triangles ? person.Triangles : person.Vram;

        var byName = StringComparer.OrdinalIgnoreCase;
        var sorted = sort == PausedSort.Name
            ? reversed ? people.OrderByDescending(p => p.Entry.Name, byName) : people.OrderBy(p => p.Entry.Name, byName)
            : reversed
                ? people.OrderBy(p => Number(p) < 0).ThenBy(Number)
                : people.OrderByDescending(Number);
        return sorted.ThenBy(p => p.Entry.Name, byName).ThenBy(p => p.Entry.Key, StringComparer.Ordinal).ToList();
    }

    private static string Key(SyncedPair pair) => $"{pair.Plugin}:{pair.Uid}";

    private static (long Vram, long Triangles) Numbers(AutoPause auto, SavedPause? before)
        => (auto.Load is { Vram: >= 0 } vram ? vram.Vram : before?.Vram ?? -1,
            auto.Load is { Triangles: >= 0 } triangles ? triangles.TrianglesInUse : before?.Triangles ?? -1);
}
