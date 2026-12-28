using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>A name in the player search.</summary>
public sealed class WatchedPlayer
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Their home world, or empty for anybody with this name.</summary>
    public string World { get; set; } = string.Empty;

    /// <summary>The <see cref="WatchedFolder.Id"/> of the folder they are in, or 0.</summary>
    public int Folder { get; set; }

    /// <summary>A sound only for them (0 for none), or null for that of the folder or of everybody. See <see cref="OwnSounds.For(SpotterSettings, WatchedPlayer)"/>.</summary>
    public int? Sound { get; set; }

    public bool Is(SpotEntry person) => Is(person.Name, person.World);

    public bool Is(string name, string world)
        => name.Equals(Name, StringComparison.OrdinalIgnoreCase) &&
           (World.Length == 0 || world.Equals(World, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The name the way the game writes it, or null when no character can have it: they all have a first and a last name, of
    /// 2 to 15 letters, apostrophes and hyphens.
    /// </summary>
    public static string? Clean(string typed)
        => typed.Replace('\u2019', '\'').Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is [var first, var last] &&
           Fits(first) && Fits(last)
            ? $"{Written(first)} {Written(last)}"
            : null;

    private static bool Fits(string word)
        => word.Length is >= 2 and <= 15 && char.IsAsciiLetter(word[0]) && word.All(c => char.IsAsciiLetter(c) || c is '\'' or '-');

    /// <summary>A capital first and then small letters. Behind an apostrophe or a hyphen there are both, so that stays as typed.</summary>
    private static string Written(string word)
        => string.Concat(word.Select((c, i) => i == 0 ? char.ToUpperInvariant(c) : word[i - 1] is '\'' or '-' ? c : char.ToLowerInvariant(c)));

    /// <summary>False when they are in there already.</summary>
    public static bool Add(List<WatchedPlayer> list, string name, string world)
    {
        if (list.Exists(w => Same(w, name, world)))
            return false;

        list.Add(new WatchedPlayer { Name = name, World = world });
        return true;
    }

    /// <summary>False when that is somebody else in the list already, or nothing would change.</summary>
    public static bool Change(List<WatchedPlayer> list, WatchedPlayer watched, string name, string world)
    {
        if (watched.Name == name && watched.World == world || list.Exists(w => w != watched && Same(w, name, world)))
            return false;

        watched.Name = name;
        watched.World = world;
        return true;
    }

    private static bool Same(WatchedPlayer watched, string name, string world)
        => watched.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && watched.World.Equals(world, StringComparison.OrdinalIgnoreCase);
}
