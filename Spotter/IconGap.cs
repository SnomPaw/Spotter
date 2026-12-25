using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Spotter;

/// <summary>
/// PlayerSync keeps a place free between the pause button and the speaker (modded sound) when somebody has no icon for their
/// permissions. This puts the speaker into that place. PlayerSync still thinks it is where it drew it, so while the mouse is
/// on the speaker, it is told that the mouse is there: then the tooltip and the click work.
/// </summary>
/// <param name="From">Where the speaker was drawn, as the distance from the right end of the line.</param>
/// <param name="To">The same for its right side.</param>
/// <param name="By">How far it was moved to the right.</param>
public readonly record struct IconGap(float From, float To, float By)
{
    /// <summary>Where the mouse is for PlayerSync.</summary>
    /// <param name="mouse">Across the screen, like the end of the line.</param>
    /// <param name="around">An icon can be clicked a bit beside what it shows.</param>
    public float Mouse(float mouse, float lineEnd, float around)
    {
        var left = lineEnd - From - around;
        var right = lineEnd - To + around;
        // Where the speaker is now, and then where it was, so nothing happens in the empty place.
        return mouse >= left + By && mouse < right + By ? mouse - By
            : mouse >= left && mouse < right ? mouse + By
            : mouse;
    }

    /// <summary>Makes every icon left of there vanish.</summary>
    public static void Hide(Span<ImDrawVert> drawn, float left)
    {
        for (var i = 0; i < drawn.Length; i++)
        {
            if (!IconCentering.IsIcon(drawn[i..]))
                continue;

            var icon = drawn.Slice(i, 4);
            var at = icon[0].Pos;
            if (icon[2].Pos.X <= left)
                foreach (ref var corner in icon)
                    corner.Pos = at;
            i += 3;
        }
    }

    /// <summary>
    /// Moves the leftmost icon next to what is right of it, when there is room for another one in between.
    /// </summary>
    /// <param name="drawn">Everything of the buttons of one line.</param>
    /// <param name="iconWidth">Of the icon that is missing.</param>
    /// <param name="next">Where the left side of what is right of it is.</param>
    /// <returns>What was moved, or null when there was no such place.</returns>
    public static IconGap? Close(Span<ImDrawVert> drawn, float lineEnd, float spacing, float iconWidth, out float next)
    {
        next = float.MaxValue;
        var speaker = -1;
        for (var i = 0; i < drawn.Length; i++)
        {
            if (IconCentering.IsIcon(drawn[i..]))
            {
                if (speaker < 0 || drawn[i].Pos.X < drawn[speaker].Pos.X)
                    speaker = i;
                i += 3;
            }
        }

        if (speaker < 0)
            return null;

        float from = drawn[speaker].Pos.X, to = drawn[speaker + 2].Pos.X;
        for (var i = 0; i < drawn.Length; i++)
        {
            if (i >= speaker && i < speaker + 4)
                continue;

            // An icon on a button has the button around it, and is not moved.
            if (drawn[i].Pos.X < to)
                return null;

            next = Math.Min(next, drawn[i].Pos.X);
        }

        if (next == float.MaxValue || next - to < spacing * 1.5f + iconWidth / 2f)
            return null;

        // In the middle of the place, and by whole pixels, or it gets blurry.
        var by = MathF.Floor(next - spacing - iconWidth / 2f - (from + to) / 2f + 0.5f);
        foreach (ref var corner in drawn.Slice(speaker, 4))
            corner.Pos.X += by;
        return new IconGap(lineEnd - from, lineEnd - to, by);
    }
}
