using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Common.Math;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Vector2 = System.Numerics.Vector2;

namespace Spotter;

/// <summary>
/// Where the game's own windows are. What a plugin draws always comes on top of the game's interface, so of what should
/// be under a window, the covered part has to be left out.
/// </summary>
public sealed class GameWindows(Action<string> log)
{
    /// <summary>These cover things too, but have no window frame to recognize them by.</summary>
    private static readonly HashSet<string> Frameless = new(StringComparer.Ordinal)
    {
        "ContextMenu", "ContextIconMenu", "AddonContextSub", "ItemDetail", "ItemDetailCompare", "ActionDetail", "Tooltip", "Talk"
    };

    /// <summary>
    /// The game's bounds of a window are this much bigger than the frame that can be seen, before the window is scaled.
    /// Measured on screenshots at a scale of 1.5: 4 pixels at the top, 5 at the left. The right is taken to be like the left,
    /// and the bottom is not measured yet.
    /// </summary>
    private const float AboveFrame = 3f;
    private const float BesideFrame = 3.5f;

    private readonly List<(Vector2 Min, Vector2 Max)> _open = [];
    private int _frame = -1;
    private bool _failed;

    /// <summary>
    /// Draws something as if it was under the game's windows: only the parts that no window covers. The area is on the screen,
    /// as ImGui counts, and has to be big enough for everything that is drawn.
    /// </summary>
    public void DrawUnder(ImDrawListPtr list, Vector2 min, Vector2 max, Action draw)
    {
        if (_frame != ImGui.GetFrameCount())
        {
            _frame = ImGui.GetFrameCount();
            Look();
        }

        foreach (var part in Uncovered(_open, min, max))
        {
            list.PushClipRect(part.Min, part.Max, true);
            draw();
            list.PopClipRect();
        }
    }

    /// <summary>What is left of an area when all these windows are cut out of it. The parts do not overlap.</summary>
    public static List<(Vector2 Min, Vector2 Max)> Uncovered(IReadOnlyList<(Vector2 Min, Vector2 Max)> open, Vector2 min, Vector2 max)
    {
        List<(Vector2 Min, Vector2 Max)> parts = [(min, max)];
        foreach (var window in open)
        {
            if (min.X >= window.Max.X || max.X <= window.Min.X || min.Y >= window.Max.Y || max.Y <= window.Min.Y)
                continue;

            var left = new List<(Vector2 Min, Vector2 Max)>();
            foreach (var part in parts)
            {
                var from = Vector2.Clamp(window.Min, part.Min, part.Max);
                var to = Vector2.Clamp(window.Max, part.Min, part.Max);
                if (to.X <= from.X || to.Y <= from.Y)
                {
                    left.Add(part);
                    continue;
                }

                // Above and below it over the whole width, then what is beside it.
                if (from.Y > part.Min.Y)
                    left.Add((part.Min, new Vector2(part.Max.X, from.Y)));
                if (to.Y < part.Max.Y)
                    left.Add((new Vector2(part.Min.X, to.Y), part.Max));
                if (from.X > part.Min.X)
                    left.Add((new Vector2(part.Min.X, from.Y), new Vector2(from.X, to.Y)));
                if (to.X < part.Max.X)
                    left.Add((new Vector2(to.X, from.Y), new Vector2(part.Max.X, to.Y)));
            }

            parts = left;
        }

        return parts;
    }

    /// <summary>In whole pixels, so nothing shines through at the edge of a window.</summary>
    private unsafe void Look()
    {
        _open.Clear();
        if (_failed)
            return;

        try
        {
            var units = RaptureAtkUnitManager.Instance();
            if (units == null)
                return;

            var origin = ImGui.GetMainViewport().Pos;
            ref var loaded = ref units->AtkUnitManager.AllLoadedUnitsList;
            var count = Math.Min((int)loaded.Count, loaded.Entries.Length);
            for (var i = 0; i < count; i++)
            {
                var unit = loaded.Entries[i].Value;
                if (unit == null || !unit->IsVisible || unit->RootNode == null || !unit->RootNode->IsVisible() ||
                    (unit->WindowNode == null && !Frameless.Contains(unit->NameString)))
                    continue;

                Bounds bounds;
                unit->GetWindowBounds(&bounds);
                var scale = unit->WindowNode == null ? 0f : unit->Scale;
                var min = new Vector2(bounds.Pos1.X + BesideFrame * scale, bounds.Pos1.Y + AboveFrame * scale);
                var max = new Vector2(bounds.Pos2.X - BesideFrame * scale, bounds.Pos2.Y);
                if (max.X > min.X && max.Y > min.Y)
                    _open.Add((origin + new Vector2(MathF.Floor(min.X), MathF.Floor(min.Y)),
                        origin + new Vector2(MathF.Ceiling(max.X), MathF.Ceiling(max.Y))));
            }
        }
        catch (Exception ex)
        {
            _failed = true;
            _open.Clear();
            log($"Where the game's windows are could not be read, so the eye in the bar and the dots stay on top of them: {ex.Message}");
        }
    }
}
