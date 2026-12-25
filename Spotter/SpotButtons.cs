using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>The buttons of Spotter. They are saved as numbers, so new ones go at the end.</summary>
public enum SpotButton
{
    Players,
    Npcs,
    Lock,
    History,
    Paused,
    Search,
    Words,
    Dot
}

/// <summary>The order of those buttons, which can be changed by dragging one.</summary>
public static class SpotButtons
{
    private static readonly SpotButton[] All = Enum.GetValues<SpotButton>();

    /// <summary>It is about the list and at the top of it. The others are at the bottom, each with a window of its own.</summary>
    public static bool ForList(SpotButton button) => button is SpotButton.Players or SpotButton.Npcs or SpotButton.Lock;

    /// <summary>What is under the icon of a big one, or null for those about the list.</summary>
    public static string? Word(SpotButton button)
        => button switch
        {
            SpotButton.History => "Targeting",
            SpotButton.Paused => "Paused",
            SpotButton.Search => "Search",
            SpotButton.Words => "Words",
            SpotButton.Dot => "Dot",
            _ => null
        };

    /// <summary>How wide each is, so that there is the same room around every word, however long they are.</summary>
    /// <param name="words">How wide the words are.</param>
    /// <param name="room">For all of them.</param>
    public static float[] Widths(IReadOnlyList<float> words, float room, float gap)
    {
        var around = Math.Max(0f, (room - words.Sum() - gap * (words.Count - 1)) / words.Count);
        var widths = new float[words.Count];
        var end = 0f;
        for (var i = 0; i < widths.Length; i++)
        {
            // Whole pixels, but the last one still ends where the room does.
            var start = end;
            end += words[i] + around;
            widths[i] = Math.Max(1f, MathF.Floor(end + 0.01f) - MathF.Floor(start + 0.01f));
        }

        return widths;
    }

    /// <summary>
    /// Whether a button that is held belongs where another one is. Not before the mouse would be on it there, or two of
    /// different widths would change places in every frame.
    /// </summary>
    public static bool Passed((float Left, float Right) held, (float Left, float Right) other, float mouse)
        => other.Left > held.Left ? mouse >= other.Right - (held.Right - held.Left) : mouse < other.Left + (held.Right - held.Left);

    /// <summary>All buttons in the saved order. One that is not in there, because it is newer, comes last.</summary>
    public static List<SpotButton> Order(IEnumerable<SpotButton> saved) => saved.Where(b => All.Contains(b)).Concat(All).Distinct().ToList();

    /// <summary>Puts something where another one is, and those in between move up. For every list that can be sorted by dragging.</summary>
    public static void Move<T>(List<T> order, T moved, T to)
    {
        var place = order.IndexOf(to);
        if (place < 0 || !order.Remove(moved))
            return;

        order.Insert(place, moved);
    }
}
