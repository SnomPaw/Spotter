using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Spotter;

/// <summary>
/// An eye or a symbol in the game's server info bar that opens Spotter. The font of the bar has no eye, so for that the entry
/// is empty and only keeps the room, and the eye is drawn on top of it. A symbol of the font is drawn by the game itself.
/// </summary>
public sealed class SpotBarEye : IDisposable
{
    private const string Title = "Spotter";

    /// <summary>In the units of the bar, whose text is 14 high.</summary>
    private const ushort EntryWidth = 18;
    private const float EyeSize = 14f;

    private const uint Black = 0xFF000000;

    /// <summary>What Dalamud gives every entry in the bar: white with a golden edge.</summary>
    private static readonly Vector4 BarText = new(1f, 1f, 1f, 1f);
    private static readonly Vector4 BarEdge = new(142f / 255f, 106f / 255f, 12f / 255f, 1f);

    private readonly SpotterHost _host;
    private readonly Action _left;
    private readonly Action _right;
    private readonly GameWindows _windows;
    private IDtrBarEntry? _entry;
    private (int Symbol, uint? Color)? _shown;
    private bool _failed;

    public SpotBarEye(SpotterHost host, GameWindows windows, Action left, Action right)
    {
        _host = host;
        _windows = windows;
        _left = left;
        _right = right;
        _host.Plugin.UiBuilder.Draw += Draw;
    }

    public void Dispose()
    {
        _host.Plugin.UiBuilder.Draw -= Draw;
        Remove();
    }

    private void Draw()
    {
        if (!_host.Settings.BarEye)
        {
            Remove();
            _failed = false;
            return;
        }

        if (_failed)
            return;

        try
        {
            _entry ??= Add();
            var inGame = _host.Login.InGame;
            if (_entry.Shown != inGame)
                _entry.Shown = inGame;
            if (!inGame)
                return;

            Fill(_entry);
            if (_host.Settings.BarSymbol == 0)
                DrawEye(_entry);
        }
        catch (Exception ex)
        {
            _failed = true;
            Remove();
            _host.Log($"The eye in the server info bar does not work: {ex.Message}");
        }
    }

    private IDtrBarEntry Add()
    {
        var entry = _host.ServerBar.Get(Title);
        entry.Tooltip = (SeString)"Spotter\nRight-click: who targeted you";
        entry.OnClick = click => (click.ClickType == MouseClickType.Right ? _right : _left)();
        return entry;
    }

    private void Remove()
    {
        if (_entry == null)
            return;

        _entry.OnClick = null;
        _entry.Remove();
        _entry = null;
        _shown = null;
    }

    /// <summary>What the game writes in the bar, only when that is something else than before.</summary>
    private void Fill(IDtrBarEntry entry)
    {
        var settings = _host.Settings;
        uint? color = settings.BarSymbol == 0 || settings.BarEyeLikeBar ? null : NameColor.Pack(new Vector4(settings.BarEyeColor, 1f));
        if (_shown == (settings.BarSymbol, color))
            return;

        _shown = (settings.BarSymbol, color);
        entry.MinimumWidth = settings.BarSymbol == 0 ? EntryWidth : (ushort)0;
        var text = settings.BarSymbol == 0 ? " " : ((char)settings.BarSymbol).ToString();
        entry.Text = color is { } letters
            ? new SeString(new RawPayload(NameColor.Start(NameColor.Letters, letters)), new RawPayload(NameColor.Start(NameColor.Edge, Black)),
                new TextPayload(text), new RawPayload(NameColor.End(NameColor.Edge)), new RawPayload(NameColor.End(NameColor.Letters)))
            : (SeString)text;
    }

    private void DrawEye(IDtrBarEntry entry)
    {
        // Loading screens and group pose hide the bar, but not what is drawn on top of it.
        if (_host.Client.IsGPosing || _host.Objects[0] == null)
            return;

        var scale = BarScale();
        if (scale <= 0f)
            return;

        var (min, max) = entry.ScreenBounds;
        if (max.X <= min.X)
            return;

        var color = _host.Settings.BarEyeLikeBar ? BarText : new Vector4(_host.Settings.BarEyeColor, 1f);
        var edge = _host.Settings.BarEyeLikeBar ? BarEdge : new Vector4(0f, 0f, 0f, 1f);
        using var icons = ImRaii.PushFont(UiBuilder.IconFont);
        var eye = FontAwesomeIcon.Eye.ToIconString();
        var height = EyeSize * scale;
        var size = ImGui.CalcTextSize(eye) * (height / ImGui.GetFontSize());

        // The bounds have the right place, but their size is the one before the bar is scaled.
        var at = ImGui.GetMainViewport().Pos + min + ((max - min) * scale - size) / 2f;
        at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));

        // The rest of the bar is under the game's windows, and this is drawn over everything the game shows.
        var draw = ImGui.GetBackgroundDrawList();
        var edgeColor = ImGui.ColorConvertFloat4ToU32(edge with { W = 0.6f });
        var eyeColor = ImGui.ColorConvertFloat4ToU32(color);
        var around = new Vector2(2f);
        _windows.DrawUnder(draw, at - around, at + size + around, () =>
        {
            for (var x = -1; x <= 1; x++)
                for (var y = -1; y <= 1; y++)
                    if (x != 0 || y != 0)
                        draw.AddText(UiBuilder.IconFont, height, at + new Vector2(x, y), edgeColor, eye);
            draw.AddText(UiBuilder.IconFont, height, at, eyeColor, eye);
        });
    }

    /// <summary>How big the bar is in the HUD layout, or 0 while it is not on the screen.</summary>
    private static unsafe float BarScale()
    {
        var units = RaptureAtkUnitManager.Instance();
        if (units == null)
            return 0f;

        var bar = units->GetAddonByName("_DTR");
        return bar == null || !bar->IsVisible || bar->RootNode == null || !bar->RootNode->IsVisible() ? 0f : bar->Scale;
    }
}
