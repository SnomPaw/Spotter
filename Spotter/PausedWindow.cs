using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>What the window needs from Spotter.</summary>
/// <param name="Refresh">Reads who is around again when it is time to.</param>
/// <param name="Resume">Lets somebody play again and makes an exception of the limits for them. False when that did not work.</param>
/// <param name="Closed">Called after the window was closed.</param>
public sealed record PausedWindowSource(SpotPointer Pointer, Action Refresh, Func<IReadOnlyList<PausedPerson>> People,
    Func<PausedPerson, bool> Resume, Action Closed);

/// <summary>Who around you was paused automatically because of your limits, how heavy they are, and a button to let them play again.</summary>
public sealed class PausedWindow : Window
{
    /// <summary>Until the server has answered; they are gone from the list then.</summary>
    private const long ResumingMs = 10000;

    private static readonly Vector4 White = new(1f, 1f, 1f, 1f);
    private static readonly Vector4 Grey = new(0.72f, 0.72f, 0.76f, 1f);
    private static readonly string PlayIcon = FontAwesomeIcon.Play.ToIconString();
    private static readonly string WaitIcon = FontAwesomeIcon.HourglassHalf.ToIconString();

    private readonly SpotterHost _host;
    private readonly PausedWindowSource _source;
    private readonly SpotLook _look;
    private readonly Dictionary<string, long> _resuming = new(StringComparer.Ordinal);

    /// <summary>The people in their order, and what that was made from: it is asked for every frame.</summary>
    private (IReadOnlyList<PausedPerson> From, PausedSort Sort, bool Reversed, List<PausedPerson> People)? _sorted;

    public WindowFinder Finder { get; }

    public PausedWindow(SpotterHost host, PausedWindowSource source) : base("Auto-paused###SpotterPaused")
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        _source = source;
        Finder = new WindowFinder(this, "Auto-paused", host.Login, host.Log);
        Size = new Vector2(375, 200);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(280, 90),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        _source.Pointer.Frame(ImGui.GetFrameCount());
        var settings = _host.Settings;
        _look.Begin(this, settings.Background, settings.Opacity, false,
            fade: new SpotFading(settings.FadeOut, settings.FadedOpacity, SpotterSettingsUi.PreviewFade));
    }

    public override void PostDraw() => _look.End();

    public override void OnClose()
    {
        _resuming.Clear();
        _sorted = null;
        _source.Closed();
    }

    public override void Draw()
    {
        _look.MouseOver = SpotDraw.MouseOverWindow();
        _source.Refresh();

        var people = Sorted(_source.People());
        if (people.Count == 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped("Nobody around you is paused because of your limits.");
            return;
        }

        // The head has the same margins as the lines, also when those have a scroll bar.
        using var pane = ImRaii.Child("people", Vector2.Zero, false);
        if (!pane)
            return;

        var columns = Columns.Now();
        var head = ImGui.GetCursorScreenPos();
        DrawHead(head, 0f, PausedSort.Name, "Name", "Sort by name");
        DrawHead(head, columns.VramStart, PausedSort.Vram, "VRAM", "Sort by VRAM");
        DrawHead(head, columns.TrianglesStart, PausedSort.Triangles, "Triangles", "Sort by triangles");
        ImGui.SetCursorScreenPos(head);
        ImGui.Dummy(new Vector2(1f, ImGui.GetTextLineHeight()));
        SpotDraw.Lines(people.Count, ImGui.GetFrameHeight(), i => DrawPerson(people[i], columns));
    }

    private List<PausedPerson> Sorted(IReadOnlyList<PausedPerson> people)
    {
        var (sort, reversed) = (_host.Settings.PausedSort, _host.Settings.PausedReversed);
        if (_sorted is { } last && ReferenceEquals(last.From, people) && last.Sort == sort && last.Reversed == reversed)
            return last.People;

        var sorted = AutoPauses.Sorted(people, sort, reversed);
        _sorted = (people, sort, reversed, sorted);
        return sorted;
    }

    /// <summary>The head of a column. A click sorts by it, and another one turns that round.</summary>
    /// <param name="start">Where its column begins, from the left.</param>
    private void DrawHead(Vector2 line, float start, PausedSort sort, string text, string tip)
    {
        var settings = _host.Settings;
        var on = settings.PausedSort == sort;
        var size = ImGui.CalcTextSize(text);
        var at = new Vector2(MathF.Floor(line.X + start), line.Y);
        ImGui.SetCursorScreenPos(at);
        var pressed = ImGui.InvisibleButton(text, size + new Vector2(ArrowRoom, 0f));
        var hovered = ImGui.IsItemHovered();
        SpotDraw.EdgedText(at, on || hovered ? White : Grey, text);
        if (on)
            DrawArrow(new Vector2(at.X + size.X + ArrowRoom / 2f, at.Y + size.Y / 2f), settings.PausedReversed);
        if (hovered)
            ImGui.SetTooltip(on ? $"{tip}\nClick to turn it round" : tip);
        if (!pressed)
            return;

        settings.PausedReversed = on && !settings.PausedReversed;
        settings.PausedSort = sort;
        _host.Save();
    }

    private static float ArrowRoom => MathF.Ceiling(12f * ImGuiHelpers.GlobalScale);

    private static void DrawArrow(Vector2 middle, bool up)
    {
        var size = new Vector2(3.5f, up ? -2.5f : 2.5f) * ImGuiHelpers.GlobalScale;
        ImGui.GetWindowDrawList().AddTriangleFilled(middle - size, middle + new Vector2(size.X, -size.Y), middle + new Vector2(0f, size.Y), ImGui.GetColorU32(White));
    }

    /// <summary>Where things end in a line, from its left.</summary>
    /// <param name="TrianglesEnd">Where the numbers end. Behind them is room for the arrow of the head.</param>
    /// <param name="End">Where the line ends, before the button.</param>
    private readonly record struct Columns(float NameEnd, float VramStart, float VramEnd, float TrianglesStart, float TrianglesEnd, float End, float ButtonWidth)
    {
        public static Columns Now()
        {
            var gap = ImGui.GetStyle().ItemSpacing.X * 1.5f;
            var button = ImGui.GetFrameHeight() * 1.3f;
            var end = MathF.Floor(ImGui.GetContentRegionAvail().X - button - gap);
            var trianglesEnd = end - ArrowRoom;
            var triangles = MathF.Floor(trianglesEnd - ImGui.CalcTextSize("Triangles").X);
            var vramEnd = MathF.Floor(triangles - gap);
            var vram = MathF.Floor(vramEnd - ImGui.CalcTextSize("999.99 MiB").X);
            return new Columns(vram - gap, vram, vramEnd, triangles, trianglesEnd, end, button);
        }
    }

    private void DrawPerson(PausedPerson paused, Columns columns)
    {
        var person = paused.Entry;
        using var id = ImRaii.PushId(person.Key);
        var height = ImGui.GetFrameHeight();
        var min = ImGui.GetCursorScreenPos();
        var left = ImGui.GetCursorPosX();
        var size = new Vector2(Math.Max(1f, columns.End), height);
        var pressed = ImGui.InvisibleButton("person", size);
        var rightClicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        var hovered = ImGui.IsItemHovered();
        var locked = _source.Pointer.IsLocked(person);
        if (locked || hovered)
            ImGui.GetWindowDrawList().AddRectFilled(min, min + size, ImGui.GetColorU32(White with { W = locked ? 0.25f : 0.1f }), ImGui.GetStyle().FrameRounding);

        var down = (height - ImGui.GetTextLineHeight()) / 2f;
        ImGui.PushClipRect(min, min + new Vector2(Math.Max(1f, columns.NameEnd), height), true);
        SpotDraw.EdgedText(min + new Vector2(0f, down), _host.Settings.Color(paused.Pair.Plugin), SpotDraw.Name(_host, person));
        ImGui.PopClipRect();
        RightText(min, columns.VramEnd, down, paused.Reason == PauseReason.Vram ? SpotDraw.Warning : White, Number(paused.Vram, ModLoad.Size));
        RightText(min, columns.TrianglesEnd, down, paused.Reason == PauseReason.Triangles ? SpotDraw.Warning : White, Number(paused.Triangles, ModLoad.Count));

        if (hovered)
        {
            _source.Pointer.Hover(person.Id);
            ImGui.SetTooltip(($"{person.Label}\n{Why(paused)}\n" + (paused.Vram < 0 || paused.Triangles < 0 ? "A ? was not measured before the pause.\n" : string.Empty) +
                             $"\n{SpotClicks.Help(_host.Settings, locked)}").TrimEnd());
        }

        PersonClick.Do(_host, _source.Pointer, person.Id, pressed, rightClicked);

        ImGui.SameLine(left + columns.End, ImGui.GetStyle().ItemSpacing.X * 1.5f);
        DrawResume(paused, new Vector2(columns.ButtonWidth, height));
    }

    private void DrawResume(PausedPerson paused, Vector2 size)
    {
        var now = Environment.TickCount64;
        var waits = _resuming.TryGetValue(paused.Entry.Key, out var until) && now < until;
        using (ImRaii.Disabled(waits))
        {
            bool pressed;
            using (ImRaii.PushFont(UiBuilder.IconFont))
                pressed = ImGui.Button($"{(waits ? WaitIcon : PlayIcon)}##resume", size);
            if (pressed && _source.Resume(paused))
                _resuming[paused.Entry.Key] = now + ResumingMs;
        }

        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            return;

        _source.Pointer.Hold();
        var plugin = SpotKinds.Label(paused.Pair.Plugin);
        ImGui.SetTooltip(waits
            ? "Waiting for the server"
            : $"Resume\nPuts them on {plugin}'s whitelist, so your {(paused.Reason == PauseReason.Height ? "height limit does" : "VRAM and triangle limits do")} not count for them,\n" +
              "and syncs with them again.");
    }

    private static string Why(PausedPerson paused)
        => paused.Reason switch
        {
            PauseReason.Vram => "Auto-paused: over your VRAM limit",
            PauseReason.Triangles => "Auto-paused: over your triangle limit",
            PauseReason.Height => "Auto-paused: over your height limit",
            _ => "Over your limits: still paired, but without their mods"
        };

    private static string Number(long number, Func<long, string> text) => number < 0 ? "?" : text(number);

    private static void RightText(Vector2 line, float end, float down, Vector4 color, string text)
        => SpotDraw.EdgedText(new Vector2(MathF.Floor(line.X + end - ImGui.CalcTextSize(text).X), line.Y + down), color, text);
}
