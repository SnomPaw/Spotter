using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>Whether a window fades out while it is not in use, and how solid it still is then.</summary>
/// <param name="Preview">It shows that now, even though it is in use.</param>
public readonly record struct SpotFading(bool On, float To, bool Preview);

/// <summary>
/// How one of Spotter's windows looks around its content: Spotter's theme, the corners of the Dalamud style
/// (as the sync plugins have them), and how much of the game shows through.
/// </summary>
public sealed class SpotLook(SpotterSettings settings)
{
    private readonly SpotFade _fade = new();
    private bool _theme;
    private int _vars;
    private int _colors;

    /// <summary>The mouse was over the window in the last frame. Set while it draws.</summary>
    public bool MouseOver { get; set; }

    /// <summary>The game shows through, or the background is so light, that text is hard to read without an edge.</summary>
    public bool NeedsEdge { get; private set; }

    /// <summary>Before the window is drawn.</summary>
    /// <param name="color">Of the background. Black is what the theme says.</param>
    /// <param name="normal">How solid the background is while the window is in use.</param>
    /// <param name="solidTitle">The title bar only fades when the window is not in use.</param>
    /// <param name="padding">Room around the content, or null for what the theme says.</param>
    /// <param name="fade">Leave it out for a window that never fades.</param>
    public void Begin(Window window, Vector3 color, float normal, bool solidTitle, Vector2? padding = null, SpotFading fade = default)
    {
        End();

        // Before the theme is on, this is the style every other plugin has.
        var style = ImGui.GetStyle();
        float windowCorner = style.WindowRounding, childCorner = style.ChildRounding, popupCorner = style.PopupRounding,
              frameCorner = style.FrameRounding, scrollbarCorner = style.ScrollbarRounding, grabCorner = style.GrabRounding;

        SpotTheme.Push();
        _theme = true;
        Push(ImGuiStyleVar.WindowRounding, windowCorner);
        Push(ImGuiStyleVar.ChildRounding, childCorner);
        Push(ImGuiStyleVar.PopupRounding, popupCorner);
        Push(ImGuiStyleVar.FrameRounding, frameCorner);
        Push(ImGuiStyleVar.ScrollbarRounding, scrollbarCorner);
        Push(ImGuiStyleVar.GrabRounding, grabCorner);
        if (padding is { } around)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, around * ImGuiHelpers.GlobalScale);
            _vars++;
        }

        var inUse = !fade.Preview && (!fade.On || window.IsFocused || MouseOver || SpotterSettingsUi.WindowsShownInUse);
        MouseOver = false;
        _fade.Step(inUse, ImGui.GetIO().DeltaTime);
        var solid = _fade.Now(normal, fade.To);
        var title = solidTitle ? _fade.Now(1f, fade.To) : solid;

        NeedsEdge = solid < 0.9f || Vector3.Dot(color, new Vector3(0.3f, 0.6f, 0.1f)) > 0.35f;
        if (color != Vector3.Zero)
        {
            // The title bar is a bit lighter than the rest, and lighter still while the window has the focus.
            Push(ImGuiCol.WindowBg, new Vector4(color, ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg].W));
            Push(ImGuiCol.TitleBg, new Vector4(Vector3.Lerp(color, Vector3.One, 0.05f), 1f));
            Push(ImGuiCol.TitleBgActive, new Vector4(Vector3.Lerp(color, Vector3.One, 0.1f), 1f));
            Push(ImGuiCol.TitleBgCollapsed, new Vector4(Vector3.Lerp(color, Vector3.One, 0.05f), 1f));
        }

        window.BgAlpha = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg].W * solid;
        Fade(ImGuiCol.TitleBg, title);
        Fade(ImGuiCol.TitleBgActive, title);
        Fade(ImGuiCol.TitleBgCollapsed, title);
        Fade(ImGuiCol.Border, title);
        // The buttons and the lines between the parts have one color, and only its lighter shades besides that.
        Push(ImGuiCol.Button, Lighter(0f));
        Push(ImGuiCol.ButtonHovered, Lighter(0.13f));
        Push(ImGuiCol.ButtonActive, Lighter(0.24f));
        Push(ImGuiCol.Separator, Lighter(0.08f));
    }

    /// <summary>After the window was drawn.</summary>
    public void End()
    {
        if (_colors > 0)
            ImGui.PopStyleColor(_colors);
        if (_vars > 0)
            ImGui.PopStyleVar(_vars);
        _colors = 0;
        _vars = 0;
        if (_theme)
            SpotTheme.Pop();
        _theme = false;
    }

    private Vector4 Lighter(float much) => new(Vector3.Lerp(settings.ButtonColor, Vector3.One, much), 1f);

    private void Push(ImGuiStyleVar which, float value)
    {
        ImGui.PushStyleVar(which, value);
        _vars++;
    }

    private void Push(ImGuiCol which, Vector4 color)
    {
        ImGui.PushStyleColor(which, color);
        _colors++;
    }

    private void Fade(ImGuiCol which, float solid)
    {
        var color = ImGui.GetStyle().Colors[(int)which];
        Push(which, color with { W = color.W * solid });
    }
}
