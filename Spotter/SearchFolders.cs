using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>A folder in the player search. Who is in it is in <see cref="WatchedPlayer.Folder"/>.</summary>
public sealed class WatchedFolder
{
    /// <summary>From 1, since 0 is for the names that are in none.</summary>
    public int Id { get; set; }

    public string Name { get; set; } = SearchFolders.NewName;

    /// <summary>Its names are not shown.</summary>
    public bool Closed { get; set; }

    /// <summary>The sound for everybody in it who has none of their own, or null for the one of the list.</summary>
    public int? Sound { get; set; }

    /// <summary>No sound at all for anybody in it.</summary>
    public bool Silent { get; set; }
}

/// <summary>One line of the player search: a folder or a name.</summary>
public readonly record struct SearchLine(WatchedFolder? Folder, WatchedPlayer? Player);

/// <summary>
/// The folders of the player search. They come first, and then the names that are in none. The list of names has the order
/// they are shown in, or dragging one from folder to folder would not know what is above and below. Only
/// <see cref="NearFirst"/> shows them otherwise, so a name is dragged in a copy with that order (<see cref="Settle"/>).
/// </summary>
public static class SearchFolders
{
    public const string NewName = "New folder";
    public const int LongestName = 30;

    /// <summary>Brings the names in the order they are shown in.</summary>
    public static void Arrange(List<WatchedPlayer> players, List<WatchedFolder> folders)
    {
        foreach (var player in players.Where(p => !folders.Exists(f => f.Id == p.Folder)))
            player.Folder = 0;

        var arranged = players.OrderBy(p => p.Folder == 0 ? int.MaxValue : folders.FindIndex(f => f.Id == p.Folder)).ToList();
        players.Clear();
        players.AddRange(arranged);
    }

    public static List<SearchLine> Lines(IReadOnlyCollection<WatchedPlayer> players, IEnumerable<WatchedFolder> folders)
    {
        var lines = new List<SearchLine>();
        foreach (var folder in folders)
        {
            lines.Add(new SearchLine(folder, null));
            if (!folder.Closed)
                lines.AddRange(players.Where(p => p.Folder == folder.Id).Select(p => new SearchLine(null, p)));
        }

        lines.AddRange(players.Where(p => p.Folder == 0).Select(p => new SearchLine(null, p)));
        return lines;
    }

    /// <summary>A new one is the first, so it can be seen right away.</summary>
    public static WatchedFolder Add(List<WatchedFolder> folders)
    {
        var folder = new WatchedFolder { Id = folders.Select(f => f.Id).DefaultIfEmpty().Max() + 1 };
        folders.Insert(0, folder);
        return folder;
    }

    /// <summary>The names in it stay in the list.</summary>
    public static void Remove(List<WatchedPlayer> players, List<WatchedFolder> folders, WatchedFolder folder)
    {
        folders.Remove(folder);
        Arrange(players, folders);
    }

    /// <summary>One place up or down among the folders, with everyone in it.</summary>
    public static bool Shift(List<WatchedPlayer> players, List<WatchedFolder> folders, WatchedFolder folder, int by)
    {
        var to = folders.IndexOf(folder) + by;
        if (to < 0 || to >= folders.Count)
            return false;

        SpotButtons.Move(folders, folder, folders[to]);
        Arrange(players, folders);
        return true;
    }

    /// <summary>
    /// The name that is held goes where the mouse is. Over an open folder that is the first place in it, and over the one it is
    /// in already it goes on to the last place of the open one above. A closed one takes it only when it is let go there
    /// (<see cref="PutIn"/>), or nobody could be dragged past it.
    /// </summary>
    /// <param name="upper">
    /// The mouse is on the upper half of that line. A name moves past another one in the middle of it, so from another folder
    /// there is a place for it on both sides, also above the first and below the last.
    /// </param>
    /// <param name="over">The line the mouse is on, or null when it is below the last one.</param>
    /// <returns>Whether that changed anything.</returns>
    public static bool Drag(List<WatchedPlayer> players, List<WatchedFolder> folders, WatchedPlayer held, SearchLine? over, bool upper)
    {
        switch (over)
        {
            case { Player: { } other }:
                if (other == held)
                    return false;

                var before = players.IndexOf(held);
                players.RemoveAt(before);
                var place = players.IndexOf(other) + (upper ? 0 : 1);
                players.Insert(place, held);
                // Next to it on that side already.
                if (place == before && held.Folder == other.Folder)
                    return false;

                held.Folder = other.Folder;
                return true;

            case { Folder: { } folder }:
                if (folder.Closed)
                    return false;

                if (folder.Id == held.Folder)
                {
                    if (folders.IndexOf(folder) is not (> 0 and var number) || folders[number - 1].Closed)
                        return false;

                    PutIn(players, folders, held, folders[number - 1]);
                    return true;
                }

                held.Folder = folder.Id;
                players.Remove(held);
                players.Insert(0, held);
                Arrange(players, folders);
                return true;

            default:
                if (held.Folder == 0 && players[^1] == held)
                    return false;

                PutIn(players, folders, held, null);
                return true;
        }
    }

    /// <summary>As the last one in the folder, or of those that are in none.</summary>
    public static void PutIn(List<WatchedPlayer> players, List<WatchedFolder> folders, WatchedPlayer player, WatchedFolder? folder)
    {
        player.Folder = folder?.Id ?? 0;
        players.Remove(player);
        players.Add(player);
        Arrange(players, folders);
    }

    /// <summary>
    /// Saves where a name was dragged to. Among those who are up because they are near, a place means nothing, so what counts
    /// is where it is among the others.
    /// </summary>
    /// <param name="shown">The order after dragging, with those who are near above the others.</param>
    /// <param name="from">The folder it was in before.</param>
    /// <param name="near">Whether somebody is up for that reason.</param>
    public static void Settle(List<WatchedPlayer> players, List<WatchedFolder> folders, IReadOnlyCollection<WatchedPlayer> shown, WatchedPlayer held,
        int from, Func<WatchedPlayer, bool> near)
    {
        bool Counts(WatchedPlayer p) => p.Folder == held.Folder && (p == held || !near(p));
        var wanted = shown.Where(Counts).ToList();
        var place = wanted.IndexOf(held);
        if (place < 0 || !players.Contains(held))
            return;

        // Not moved, or somebody who is near was only moved among the others who are.
        if (from == held.Folder && (players.Where(Counts).SequenceEqual(wanted) || near(held) && place == 0))
            return;

        players.Remove(held);
        if (place + 1 < wanted.Count && players.IndexOf(wanted[place + 1]) is >= 0 and var below)
            players.Insert(below, held);
        else if (place > 0 && players.IndexOf(wanted[place - 1]) is >= 0 and var above)
            players.Insert(above + 1, held);
        else
            players.Add(held);
        Arrange(players, folders);
    }

    /// <summary>
    /// How fast to scroll while something is dragged, from -2 to 2: nothing in the middle, 1 at the very edge, and more
    /// beyond that.
    /// </summary>
    /// <param name="edge">How far from the top and the bottom it begins.</param>
    public static float Scroll(float mouse, float top, float bottom, float edge)
    {
        // In a very low window the two would meet.
        edge = Math.Min(edge, (bottom - top) / 4f);
        if (edge <= 0f)
            return 0f;

        return mouse < top + edge ? -Math.Min(2f, (top + edge - mouse) / edge)
            : mouse > bottom - edge ? Math.Min(2f, (mouse - bottom + edge) / edge)
            : 0f;
    }
}
