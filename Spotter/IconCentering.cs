using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Spotter;

/// <summary>
/// Puts icons in the middle of their buttons after another plugin drew them. The sync plugins count on an icon being as wide as
/// the icon font says, and with some font sizes it is not, so it sits too far to the left.
/// </summary>
public static class IconCentering
{
    /// <summary>What is wider than this many times its height is not the button of a single icon.</summary>
    private const float WidestButton = 2f;

    /// <summary>How much is drawn in the current window so far, to be given to <see cref="Since"/>.</summary>
    public static int Mark() => ImGui.GetWindowDrawList().VtxBuffer.Size;

    /// <summary>Centers every icon that was drawn on a button since then.</summary>
    /// <param name="buttons">The left side of the leftmost of those buttons, or the highest number when there are none.</param>
    /// <returns>Everything that was drawn since then.</returns>
    public static unsafe Span<ImDrawVert> Since(int mark, out float buttons)
    {
        buttons = float.MaxValue;
        var all = ImGui.GetWindowDrawList().VtxBuffer;
        if (mark < 0 || all.Size <= mark)
            return [];

        var drawn = new Span<ImDrawVert>(all.Data + mark, all.Size - mark);
        buttons = Center(drawn);
        return drawn;
    }

    /// <summary>
    /// A button is its shape followed by its icon. An icon is four corners that each show another place of the font texture,
    /// and the shape is all that came since the icon before. Icons without a button have nothing before them and stay.
    /// </summary>
    /// <returns>The left side of the leftmost button.</returns>
    public static float Center(Span<ImDrawVert> drawn)
    {
        var buttons = float.MaxValue;
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        for (var i = 0; i < drawn.Length; i++)
        {
            if (!IsIcon(drawn[i..]))
            {
                min = Vector2.Min(min, drawn[i].Pos);
                max = Vector2.Max(max, drawn[i].Pos);
                continue;
            }

            var icon = drawn.Slice(i, 4);
            Vector2 from = icon[0].Pos, to = icon[2].Pos, box = max - min;
            if (from.X >= min.X && from.Y >= min.Y && to.X <= max.X && to.Y <= max.Y && box.X <= box.Y * WidestButton)
            {
                // Whole pixels, or the icon gets blurry.
                var by = (min + max - from - to) / 2f;
                by = new Vector2(MathF.Floor(by.X + 0.5f), MathF.Floor(by.Y + 0.5f));
                foreach (ref var corner in icon)
                    corner.Pos += by;
                buttons = Math.Min(buttons, min.X);
            }

            min = new Vector2(float.MaxValue);
            max = new Vector2(float.MinValue);
            i += 3;
        }

        return buttons;
    }

    /// <summary>Puts a single icon that was just drawn in the middle of its place.</summary>
    public static unsafe void Center(int mark, Vector2 min, Vector2 size)
    {
        var all = ImGui.GetWindowDrawList().VtxBuffer;
        if (mark >= 0 && all.Size > mark)
            Center(new Span<ImDrawVert>(all.Data + mark, all.Size - mark), min, size);
    }

    public static void Center(Span<ImDrawVert> icon, Vector2 min, Vector2 size)
    {
        // Nothing was drawn when it is outside of the window.
        if (icon.Length != 4 || !IsIcon(icon))
            return;

        var by = min + (size - icon[0].Pos - icon[2].Pos) / 2f;
        by = new Vector2(MathF.Floor(by.X + 0.5f), MathF.Floor(by.Y + 0.5f));
        foreach (ref var corner in icon)
            corner.Pos += by;
    }

    public static bool IsIcon(ReadOnlySpan<ImDrawVert> at)
        => at.Length >= 4 && IsBox(at[0].Pos, at[1].Pos, at[2].Pos, at[3].Pos) && IsBox(at[0].Uv, at[1].Uv, at[2].Uv, at[3].Uv);

    /// <summary>Top left, top right, bottom right, bottom left, and not flat.</summary>
    private static bool IsBox(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        => a.X < b.X && a.Y < d.Y && a.X == d.X && b.X == c.X && a.Y == b.Y && c.Y == d.Y;
}
