using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>What the small window needs from Spotter.</summary>
/// <param name="Refresh">Reads who is around again when it is time to.</param>
/// <param name="Visits">Who targeted you, those who do it now first.</param>
/// <param name="Closed">Called after the window was closed.</param>
public sealed record TargetWindowSource(SpotPointer Pointer, Action Refresh, Func<IReadOnlyList<TargetVisit>> Visits, Action Clear, Action Closed);

/// <summary>
/// Who targeted you and when, in a window of its own that can be made small and put anywhere. A name works like the eye in
/// Spotter: the arrow is on them while the mouse is, a click keeps it there and a Shift-click targets them.
/// </summary>
public sealed class TargetWindow : Window
{
    /// <summary>The list is a pane of its own, a bit lighter than what shows through around it.</summary>
    private static readonly Vector4 PaneColor = new(1f, 1f, 1f, 0.07f);

    private static readonly Vector4 Grey = new(0.72f, 0.72f, 0.76f, 1f);
    private static readonly Vector4 White = new(1f, 1f, 1f, 1f);

    private readonly SpotterHost _host;
    private readonly TargetWindowSource _source;
    private readonly SpotLook _look;

    public WindowFinder Finder { get; }

    public TargetWindow(SpotterHost host, TargetWindowSource source) : base("Targeting you###SpotterTargets")
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        _source = source;
        Finder = new WindowFinder(this, "Targeting you", host.Login, host.Log);

        Size = new Vector2(260, 160);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(150, 70),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Trash,
            IconOffset = new Vector2(2f, 1.5f),
            Click = _ =>
            {
                if (ImGui.GetIO().KeyShift)
                    _source.Clear();
            },
            Priority = 1,
            ShowTooltip = () => ImGui.SetTooltip("Shift-click to clear the list")
        });
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        _source.Pointer.Frame(ImGui.GetFrameCount());
        _look.Begin(this, _host.Settings.TargetsBackground, _host.Settings.TargetsOpacity, true, new Vector2(6f, 6f),
            new SpotFading(_host.Settings.TargetsFadeOut, _host.Settings.TargetsFadedOpacity, SpotterSettingsUi.PreviewTargetsFade));
    }

    public override void PostDraw() => _look.End();

    public override void OnClose() => _source.Closed();

    public override void Draw()
    {
        _look.MouseOver = SpotDraw.MouseOverWindow();
        _source.Refresh();

        using var color = ImRaii.PushColor(ImGuiCol.ChildBg, PaneColor);
        using var pane = ImRaii.Child("visits", Vector2.Zero, false, ImGuiWindowFlags.AlwaysUseWindowPadding);
        if (!pane)
            return;

        var visits = _source.Visits();
        SpotDraw.Lines(visits.Count, ImGui.GetTextLineHeight(), i => DrawVisit(visits[i]));

        if (visits.Count == 0)
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped(_host.Settings.TrackTargeting
                    ? "Nobody has targeted you yet."
                    : "This is turned off: tick \"Show who targets me\" behind Spotter's cog.");
    }

    private void DrawVisit(TargetVisit visit)
    {
        var person = visit.Person;
        using var id = ImRaii.PushId(person.Key);
        var size = new Vector2(Math.Max(1f, ImGui.GetContentRegionAvail().X), ImGui.GetTextLineHeight());
        var min = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("person", size);
        var rightClicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        var hovered = ImGui.IsItemHovered();
        var locked = _source.Pointer.IsLocked(person);

        var draw = ImGui.GetWindowDrawList();

        // Only who targets you right now stands out; the sync plugin does not matter here.
        var color = person.Targeting ? White : Grey;
        if (locked || hovered)
            draw.AddRectFilled(min, min + size, ImGui.GetColorU32(White with { W = locked ? 0.25f : 0.1f }), ImGui.GetStyle().FrameRounding);
        if (person.Gone)
            color.W *= 0.6f;

        var time = visit.Now ? "now" : visit.Last.ToString("h:mm tt", CultureInfo.InvariantCulture);
        var timeWidth = ImGui.CalcTextSize(time).X;
        SpotDraw.EdgedText(new Vector2(MathF.Floor(min.X + size.X - timeWidth), min.Y), Grey, time);

        // The name ends where the time begins, with a bit of room around it for the glow.
        var around = new Vector2(4f, 4f) * ImGuiHelpers.GlobalScale;
        var name = SpotDraw.Name(_host, person);
        ImGui.PushClipRect(min - around, min + new Vector2(size.X - timeWidth - around.X, size.Y + around.Y), true);
        if (person.Targeting)
            SpotDraw.Glow(min, name, _host.Settings.GlowColor);
        SpotDraw.EdgedText(min, color, name);
        ImGui.PopClipRect();

        if (hovered)
        {
            var often = visit.Times == 1 ? "Targeted you once" : $"Targeted you {visit.Times} times";
            ImGui.SetTooltip($"{person.Label}\n{often}\n\n{(person.Gone ? "Not around right now." : SpotClicks.Help(_host.Settings, locked))}".TrimEnd());
            if (person.Gone)
                _source.Pointer.Hold();
            else
                _source.Pointer.Hover(person.Id);
        }

        if (!person.Gone)
            PersonClick.Do(_host, _source.Pointer, person.Id, pressed, rightClicked);
    }
}
