using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>
/// Brings a window back that is closed, minimized or behind others, and writes to the log what becomes of it.
/// </summary>
public sealed class WindowFinder(Window window, string name, LoginWatch login, Action<string> log)
{
    private enum State
    {
        Closed,
        Minimized,
        Open
    }

    /// <summary>Often enough for the log, and a window that opens has its place by then.</summary>
    private const long LookEveryMs = 500;

    private enum Wish
    {
        None,
        Find,
        Switch,
        Show
    }

    /// <summary>From this much of the window under another one it does not count as seen.</summary>
    private const float TooMuchCovered = 0.1f;

    /// <summary>Not in the way: parts of other windows, and layers that plugins draw over the whole screen.</summary>
    private const ImGuiWindowFlags NotInTheWay = ImGuiWindowFlags.ChildWindow | ImGuiWindowFlags.Tooltip | ImGuiWindowFlags.Popup |
                                                 ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMouseInputs;

    private Wish _wish;
    private bool _expand;
    private bool _minimized;

    /// <summary>It was asked for where it is hidden, so it shows there until it is closed or you are somewhere else.</summary>
    private bool _anyway;
    private State _state = State.Closed;
    private Vector2 _at;
    private Vector2 _size;
    private long _nextLook;

    /// <summary>For <see cref="Window.DrawConditions"/>: windows that were left open are hidden in the main menu and in group pose.</summary>
    public bool Shows => !Hidden || _anyway;

    private bool Hidden => !login.InGame || login.Posing;

    /// <summary>Open and not minimized. It can still be behind others.</summary>
    public bool InView => window.IsOpen && !_minimized && Shows;

    /// <summary>For the log: what it was a moment ago, and where.</summary>
    public string Where => _state == State.Closed
        ? $"{name} closed"
        : FormattableString.Invariant($"{name} {(_state == State.Open ? "open" : "minimized")} at {_at.X:0}, {_at.Y:0}, size {_size.X:0} x {_size.Y:0}");

    /// <summary>For a command: opens it, unfolds it or brings it to the front. Only when it is in plain view it closes.</summary>
    public void Find() => _wish = Wish.Find;

    /// <summary>For a button in another window, which may well be on top of it: opens or unfolds it, else it closes.</summary>
    public void Switch() => _wish = Wish.Switch;

    /// <summary>Like <see cref="Find"/>, but never closes it.</summary>
    public void Show() => _wish = Wish.Show;

    /// <summary>In <see cref="Window.PreOpenCheck"/>, which also runs while the window is closed.</summary>
    public void Check()
    {
        var drawn = ImGuiP.FindWindowByName(window.WindowName);
        _minimized = !drawn.IsNull && drawn.Collapsed;
        Look(drawn);
        if (!Hidden || !window.IsOpen)
            _anyway = false;

        var wish = _wish;
        _wish = Wish.None;
        if (wish == Wish.None)
            return;

        var why = !window.IsOpen ? "it was closed"
            : !Shows ? $"it was hidden in {(login.InGame ? "group pose" : "the main menu")}"
            : drawn.IsNull || drawn.Hidden ? "it was not drawn yet"
            : _minimized ? "it was minimized"
            : wish == Wish.Find ? Covered(drawn)
            : null;
        if (why == null && wish != Wish.Show)
        {
            log($"{name} was asked for and closes: it was in plain view.");
            window.IsOpen = false;
            return;
        }

        log($"{name} was asked for and comes to the front: {why ?? "it was open"}.");
        window.IsOpen = true;
        _anyway = Hidden;
        window.RequestFocus = true;
        _expand = true;
    }

    /// <summary>In <see cref="Window.PreDraw"/>.</summary>
    public void BeforeDraw()
    {
        if (!_expand)
            return;

        _expand = false;
        ImGui.SetNextWindowCollapsed(false, ImGuiCond.Always);
    }

    /// <summary>A line in the log when it opens, closes or is minimized, but not while it is only moved.</summary>
    private void Look(ImGuiWindowPtr drawn)
    {
        var now = Environment.TickCount64;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEveryMs;
        // Its first frame is still to come.
        if (window.IsOpen && drawn.IsNull)
            return;

        if (!drawn.IsNull)
        {
            _at = drawn.Pos;
            _size = drawn.SizeFull;
        }

        var state = !window.IsOpen ? State.Closed : _minimized ? State.Minimized : State.Open;
        if (state == _state)
            return;

        var before = Where;
        _state = state;
        log(state == State.Closed ? $"{Where}, was {before}." : $"{Where}.");
    }

    /// <summary>What is on top of it, or null when it is in plain view. The other window's name could be somebody's, so it is left out.</summary>
    private static string? Covered(ImGuiWindowPtr drawn)
    {
        var area = drawn.Size.X * drawn.Size.Y;
        if (area <= 0f)
            return "it had no size";

        // They are in the order they are drawn, so the later ones are on top.
        var above = false;
        ref var windows = ref ImGui.GetCurrentContext().Windows;
        for (var i = 0; i < windows.Size; i++)
        {
            var other = windows[i];
            if (other.ID == drawn.ID)
            {
                above = true;
                continue;
            }

            if (!above || !other.WasActive || other.Hidden || (other.Flags & NotInTheWay) != 0)
                continue;

            var both = Vector2.Min(drawn.Pos + drawn.Size, other.Pos + other.Size) - Vector2.Max(drawn.Pos, other.Pos);
            if (both.X > 0f && both.Y > 0f && both.X * both.Y > area * TooMuchCovered)
                return FormattableString.Invariant(
                    $"{both.X * both.Y / area:0%} of it was under another window (size {other.Size.X:0} x {other.Size.Y:0}, {other.Flags})");
        }

        return null;
    }
}
