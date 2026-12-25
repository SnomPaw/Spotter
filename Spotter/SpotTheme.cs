using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Spotter;

/// <summary>Spotter's colors and spacing: black surfaces, grey controls and one violet accent.</summary>
public static class SpotTheme
{
    private static readonly Vector4 Accent = Rgb(0x8B7CFF);
    private static readonly Vector4 Clear = Vector4.Zero;

    private static readonly (ImGuiCol Color, Vector4 Value)[] Colors =
    [
        (ImGuiCol.Text, Rgb(0xEDEDF2)),
        (ImGuiCol.TextDisabled, Rgb(0x5C5C69)),
        (ImGuiCol.TextSelectedBg, Accent with { W = 0.42f }),
        (ImGuiCol.WindowBg, Rgb(0x000000)),
        (ImGuiCol.ChildBg, Clear),
        (ImGuiCol.PopupBg, Rgb(0x0D0D12)),
        (ImGuiCol.Border, Rgb(0x25252F)),
        (ImGuiCol.BorderShadow, Clear),
        (ImGuiCol.TitleBg, Rgb(0x050507)),
        (ImGuiCol.TitleBgActive, Rgb(0x0B0B0F)),
        (ImGuiCol.FrameBg, Rgb(0x14141A)),
        (ImGuiCol.FrameBgHovered, Rgb(0x1D1D26)),
        (ImGuiCol.FrameBgActive, Rgb(0x272733)),
        (ImGuiCol.Header, Accent with { W = 0.16f }),
        (ImGuiCol.HeaderHovered, Accent with { W = 0.28f }),
        (ImGuiCol.HeaderActive, Accent with { W = 0.42f }),
        (ImGuiCol.Separator, Rgb(0x25252F)),
        (ImGuiCol.SeparatorHovered, Accent with { W = 0.6f }),
        (ImGuiCol.SeparatorActive, Accent),
        (ImGuiCol.ScrollbarBg, Clear),
        (ImGuiCol.ScrollbarGrab, Rgb(0x2C2C38)),
        (ImGuiCol.ScrollbarGrabHovered, Rgb(0x3B3B4B)),
        (ImGuiCol.ScrollbarGrabActive, Accent),
        (ImGuiCol.CheckMark, Accent),
        (ImGuiCol.SliderGrab, Accent),
        (ImGuiCol.SliderGrabActive, Rgb(0xA79CFF)),
        (ImGuiCol.ResizeGrip, Clear),
        (ImGuiCol.ResizeGripHovered, Accent with { W = 0.28f }),
        (ImGuiCol.ResizeGripActive, Accent)
    ];

    /// <summary>In pixels, before the scale of the interface. The corners are up to the Dalamud style, see <see cref="SpotLook"/>.</summary>
    private static readonly (ImGuiStyleVar Var, float Value)[] Numbers =
    [
        (ImGuiStyleVar.WindowBorderSize, 1f),
        (ImGuiStyleVar.ChildBorderSize, 1f),
        (ImGuiStyleVar.PopupBorderSize, 1f),
        (ImGuiStyleVar.FrameBorderSize, 0f),
        (ImGuiStyleVar.ScrollbarSize, 9f),
        (ImGuiStyleVar.GrabMinSize, 11f),
        (ImGuiStyleVar.IndentSpacing, 16f)
    ];

    private static readonly (ImGuiStyleVar Var, Vector2 Value)[] Pairs =
    [
        (ImGuiStyleVar.WindowPadding, new Vector2(12f, 10f)),
        (ImGuiStyleVar.FramePadding, new Vector2(7f, 4f)),
        (ImGuiStyleVar.ItemSpacing, new Vector2(8f, 5f)),
        (ImGuiStyleVar.ItemInnerSpacing, new Vector2(6f, 4f)),
        (ImGuiStyleVar.CellPadding, new Vector2(6f, 4f))
    ];

    /// <summary>For everything that is drawn until <see cref="Pop"/>.</summary>
    public static void Push()
    {
        foreach (var (color, value) in Colors)
            ImGui.PushStyleColor(color, value);
        foreach (var (which, value) in Numbers)
            ImGui.PushStyleVar(which, value * ImGuiHelpers.GlobalScale);
        foreach (var (which, value) in Pairs)
            ImGui.PushStyleVar(which, value * ImGuiHelpers.GlobalScale);

        // The title on the left, like other plugins have it.
        ImGui.PushStyleVar(ImGuiStyleVar.WindowTitleAlign, new Vector2(0f, 0.5f));
    }

    public static void Pop()
    {
        ImGui.PopStyleVar(Numbers.Length + Pairs.Length + 1);
        ImGui.PopStyleColor(Colors.Length);
    }

    private static Vector4 Rgb(uint hex) => new(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f, 1f);
}
