using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace Spotter;

/// <summary>What Spotter's windows draw the same way.</summary>
public static class SpotDraw
{
    /// <summary>For what is over a limit.</summary>
    public static readonly Vector4 Warning = new(1f, 0.8f, 0.2f, 1f);

    /// <summary>
    /// For a button without a box around it until the mouse is on it. Not all the way invisible: ImGui leaves that out, and
    /// <see cref="IconCentering"/> finds the buttons of the sync plugins by their boxes.
    /// </summary>
    public static readonly Vector4 NoBox = new(0f, 0f, 0f, 0.01f);

    /// <summary>As it is in the style. <see cref="StyleColor"/> also has what is turned off fainter.</summary>
    public static Vector4 Plain(ImGuiCol color) => ImGui.GetStyle().Colors[(int)color];

    /// <summary>For an icon that is off.</summary>
    public static Vector4 Dim => Plain(ImGuiCol.Text) with { W = 0.55f };

    /// <summary>Text in whole pixels, with an edge where the game shows through.</summary>
    public static void Text(Vector2 at, Vector4 color, string text, bool edge)
    {
        at = new Vector2(MathF.Floor(at.X), MathF.Floor(at.Y));
        if (edge)
            Edge(at, color.W, text);
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(color), text);
    }

    /// <summary>An icon in the middle of its place, by what can be seen of it: the font says that some are wider than they are.</summary>
    public static void Icon(Vector2 min, Vector2 size, Vector4 color, string icon)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        var mark = IconCentering.Mark();
        ImGui.GetWindowDrawList().AddText(min + (size - ImGui.CalcTextSize(icon)) / 2f, ImGui.GetColorU32(color), icon);
        IconCentering.Center(mark, min, size);
    }

    public static Vector4 StyleColor(ImGuiCol color) => ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(color));

    /// <summary>Also while a menu of it is open or something in it is held.</summary>
    public static bool MouseOverWindow()
        => ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByPopup | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);

    /// <summary>
    /// Draws the lines of a list that are on the screen, and leaves room for the others so the scroll bar is right.
    /// </summary>
    /// <param name="also">One to draw in any case, since what is held with the mouse is let go when it is not drawn. Or -1.</param>
    /// <returns>How many were drawn.</returns>
    public static int Lines(int count, float height, Action<int> draw, int also = -1)
    {
        if (count == 0)
            return 0;

        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var step = MathF.Ceiling(height + spacing);
        var top = ImGui.GetCursorPosY();
        // An open menu closes when its line is not drawn, and the line can move while it is open.
        var (first, end) = ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopup)
            ? (0, count)
            : VisibleLines.Of(count, step, ImGui.GetScrollY() - top, ImGui.GetWindowHeight());
        for (var i = first; i < end; i++)
            DrawLine(i);
        if (also >= 0 && also < count && (also < first || also >= end))
            DrawLine(also);

        ImGui.SetCursorPosY(top + count * step - spacing);
        ImGui.Dummy(Vector2.Zero);
        return end - first;

        void DrawLine(int i)
        {
            ImGui.SetCursorPosY(top + i * step);
            draw(i);
        }
    }

    /// <summary>Text with a dark edge, for where the game may show through behind it.</summary>
    public static void EdgedText(Vector2 at, Vector4 color, string text)
    {
        Edge(at, color.W, text);
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(color), text);
    }

    /// <summary>Only the dark edge of a text that is drawn next.</summary>
    public static void Edge(Vector2 at, float solid, string text)
    {
        var draw = ImGui.GetWindowDrawList();
        var edge = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.75f * solid));
        var step = MathF.Max(1f, MathF.Round(ImGuiHelpers.GlobalScale));
        draw.AddText(at + new Vector2(-step, 0f), edge, text);
        draw.AddText(at + new Vector2(step, 0f), edge, text);
        draw.AddText(at + new Vector2(0f, -step), edge, text);
        draw.AddText(at + new Vector2(0f, step), edge, text);
    }

    /// <summary>The text with dots at its end when there is no room for all of it.</summary>
    public static string Fit(string text, float room)
    {
        const string dots = "...";
        if (ImGui.CalcTextSize(text).X <= room)
            return text;

        var length = text.Length;
        while (length > 0 && ImGui.CalcTextSize(text[..length].TrimEnd() + dots).X > room)
            length--;
        return text[..length].TrimEnd() + dots;
    }

    /// <summary>The name as it goes in a list, with the world only if that is wanted.</summary>
    public static string Name(SpotterHost host, SpotEntry entry) => host.Settings.ShowWorld ? entry.Label : entry.Name;

    /// <summary>A soft, slowly breathing light behind a text.</summary>
    public static void Glow(Vector2 at, string text, Vector4 color)
    {
        var breath = 0.75f + 0.25f * MathF.Sin(Environment.TickCount64 % 3000 / 3000f * MathF.Tau);
        var draw = ImGui.GetWindowDrawList();
        for (var ring = 3; ring >= 1; ring--)
        {
            var faint = ImGui.GetColorU32(color with { W = color.W * breath * 0.3f / ring });
            for (var step = 0; step < 8; step++)
            {
                var (sin, cos) = MathF.SinCos(step * MathF.Tau / 8f);
                draw.AddText(at + new Vector2(cos, sin) * ring * ImGuiHelpers.GlobalScale, faint, text);
            }
        }
    }
}
