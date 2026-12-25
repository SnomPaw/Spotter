using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Spotter;

/// <summary>A dot in the world on everyone who targets you right now.</summary>
public sealed class TargetDots : IDisposable
{
    private readonly SpotterHost _host;
    private readonly GameWindows _windows;
    private readonly Func<IReadOnlyList<TargetVisit>> _visits;
    private bool _failed;

    /// <param name="visits">Who targeted you, those who do it now first.</param>
    public TargetDots(SpotterHost host, GameWindows windows, Func<IReadOnlyList<TargetVisit>> visits)
    {
        _host = host;
        _windows = windows;
        _visits = visits;
        _host.Plugin.UiBuilder.Draw += Draw;
    }

    public void Dispose() => _host.Plugin.UiBuilder.Draw -= Draw;

    private void Draw()
    {
        var settings = _host.Settings;
        if (_failed || !settings.TargetDot || !settings.TrackTargeting || _host.Client.IsGPosing || _host.Client.IsPvP || _host.Objects[0] is not { } me)
            return;

        try
        {
            foreach (var visit in _visits())
            {
                if (!visit.Now)
                    break;
                if (_host.Objects.SearchById(visit.Person.Id) is { } person)
                    DrawDot(person.Position, settings);
            }

            // To see the size, height and color while they are changed, also when nobody is around.
            if (SpotterSettingsUi.PreviewDot)
                DrawDot(me.Position, settings);
        }
        catch (Exception ex)
        {
            _failed = true;
            _host.Log($"The dots on who targets you do not work: {ex.Message}");
        }
    }

    private void DrawDot(Vector3 feet, SpotterSettings settings)
    {
        if (!_host.Gui.WorldToScreen(feet + new Vector3(0f, settings.TargetDotHeight, 0f), out var at, out var inView) || !inView)
            return;

        var size = settings.TargetDotSize * ImGuiHelpers.GlobalScale;
        var edge = size + MathF.Max(1f, 1.5f * ImGuiHelpers.GlobalScale);
        var around = new Vector2(edge + 1f);

        // Behind every plugin window, and under those of the game.
        var draw = ImGui.GetBackgroundDrawList();
        var color = settings.TargetDotColor;
        _windows.DrawUnder(draw, at - around, at + around, () =>
        {
            if (settings.TargetDotEdge)
                draw.AddCircleFilled(at, edge, ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.8f * color.W)));
            draw.AddCircleFilled(at, size, ImGui.ColorConvertFloat4ToU32(color));
        });
    }
}
