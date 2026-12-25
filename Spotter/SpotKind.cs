using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>What someone is to you. The order is the one used for sorting, and for people who are paired in two sync plugins.</summary>
public enum SpotKind
{
    PlayerSync,
    Lightless,
    Snowcloak,
    Laci,

    /// <summary>Wears synced files that none of the four above claims, so most likely another sync plugin.</summary>
    OtherSync,
    Player,
    Npc
}

public enum SpotSort
{
    Name,
    Distance,
    Category,

    /// <summary>Those with a profile to open first.</summary>
    Profile,

    /// <summary>The heaviest mods first.</summary>
    Vram,

    /// <summary>The same by their triangles.</summary>
    Triangles,

    /// <summary>Whose mods make a sound right now first, then who did last.</summary>
    Sound
}

/// <summary>The ways to sort that are in the menu.</summary>
public static class SpotSorts
{
    public static readonly SpotSort[] All = Enum.GetValues<SpotSort>();

    public static string Label(SpotSort sort)
        => sort switch
        {
            SpotSort.Distance => "By distance",
            SpotSort.Category => "By category",
            SpotSort.Profile => "By profile",
            SpotSort.Vram => "By VRAM",
            SpotSort.Triangles => "By triangles",
            SpotSort.Sound => "By sound",
            _ => "By name"
        };

    /// <summary>For where there is little room.</summary>
    public static string ShortLabel(SpotSort sort)
    {
        var label = Label(sort)["By ".Length..];
        return char.ToUpperInvariant(label[0]) + label[1..];
    }

    /// <summary>Without the hidden ones, but always with the one that is in use.</summary>
    public static IEnumerable<SpotSort> Shown(IReadOnlyCollection<SpotSort> hidden, SpotSort used) => All.Where(s => s == used || !hidden.Contains(s));

    /// <summary>It is about how heavy the mods are, which the sync plugins can warn about.</summary>
    public static bool IsLoad(SpotSort sort) => sort is SpotSort.Vram or SpotSort.Triangles;

    public static bool HasNumber(SpotSort sort) => IsLoad(sort) || sort == SpotSort.Sound;

    /// <summary>What somebody is sorted by, when that is a number and it is known: of their mods, or how long ago their last sound was.</summary>
    public static string? Number(SpotSort sort, SpotEntry entry)
        => sort switch
        {
            SpotSort.Vram when entry.Vram >= 0 => ModLoad.ShortSize(entry.Vram),
            SpotSort.Triangles when entry.Triangles >= 0 => ModLoad.Count(entry.Triangles),
            SpotSort.Sound => entry.Sound?.Ago(DateTime.UtcNow),
            _ => null
        };

    /// <summary>One has to stay in the menu.</summary>
    public static bool CanHide(IReadOnlyCollection<SpotSort> hidden, SpotSort sort) => All.Any(s => s != sort && !hidden.Contains(s));
}

/// <summary>What the auto-paused people are sorted by.</summary>
public enum PausedSort
{
    Vram,
    Triangles,
    Name
}

public static class SpotKinds
{
    public static string Label(SpotKind kind)
        => kind switch
        {
            SpotKind.PlayerSync => "PlayerSync",
            SpotKind.Lightless => "Lightless Sync",
            SpotKind.Snowcloak => "Snowcloak",
            SpotKind.Laci => "Laci Synchroni",
            SpotKind.OtherSync => "Another sync plugin",
            SpotKind.Player => "Other players",
            _ => "NPCs"
        };
}
