using System;
using System.Collections.Generic;
using System.Diagnostics;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

namespace Spotter;

/// <summary>
/// Colors the names above the people you are paired with or look for. The game writes a name only when something about it changes, so
/// this asks for all of them again when somebody gets another color.
/// </summary>
public sealed class NamePainter(SpotterHost host) : IDisposable
{
    private const int TooManyWraps = 64;

    private static readonly SpotKind[] Kinds = Enum.GetValues<SpotKind>();

    private readonly Dictionary<uint, (SeString, SeString)> _wraps = new();
    private Dictionary<ulong, uint> _colors = new();
    private bool _on;
    private (bool Tag, bool Title) _also;
    private long _looks;
    private long _looking;
    private long _longest;

    /// <summary>It is turned on for at least one sync plugin, or you look for somebody.</summary>
    public bool Wanted => Array.Exists(Kinds, host.Settings.NamesInGame) || host.Settings is { WatchedNames: true, Watched.Count: > 0 };

    /// <summary>For the log.</summary>
    public string Status
    {
        get
        {
            var each = _looks == 0 ? 0 : Ms(_looking) / _looks;
            return FormattableString.Invariant(
                $"Names in the game: {_colors.Count} colored. Looked {_looks} times without the list, {each:0.00} ms each, {Ms(_longest):0.00} at most.");
        }
    }

    /// <summary>Everyone around you, each time that was read.</summary>
    public void Seen(IReadOnlyCollection<SpotEntry> players)
    {
        if (!Wanted)
        {
            Stop();
            return;
        }

        if (!_on)
        {
            _on = true;
            host.NamePlates.OnNamePlateUpdate += Paint;
        }

        // Who is on which side matters more in PvP.
        var colors = host.Client.IsPvP ? new Dictionary<ulong, uint>() : NameColor.Of(players, host.Settings);
        var also = (host.Settings.NamesColorTag, host.Settings.NamesColorTitle);
        var changed = also != _also || NameColor.Changed(_colors, colors, players);
        _also = also;
        _colors = colors;
        if (changed)
            host.NamePlates.RequestRedraw();
    }

    /// <summary>Everyone had to be read only for this, because the list was not doing it.</summary>
    public void Looked(long since)
    {
        var took = SpotTimer.Now - since;
        _looks++;
        _looking += took;
        _longest = Math.Max(_longest, took);
    }

    /// <summary>All names are as the game has them.</summary>
    public void Stop()
    {
        if (!_on)
            return;

        _on = false;
        _colors.Clear();
        host.NamePlates.OnNamePlateUpdate -= Paint;
        host.NamePlates.RequestRedraw();
    }

    public void Dispose() => Stop();

    private void Paint(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> plates)
    {
        foreach (var plate in plates)
        {
            if (!_colors.TryGetValue(plate.GameObjectId, out var color))
                continue;

            var wrap = Wrap(color);
            plate.NameParts.TextWrap = wrap;
            if (_also.Tag)
                PaintQuoted(plate, false, wrap);
            if (_also.Title)
                PaintQuoted(plate, true, wrap);
        }
    }

    /// <summary>
    /// The tag or the title. Only for those who have one: Dalamud already writes empty quotes for somebody whose parts were
    /// merely looked at. It also puts its own quotes around it, so other ones are kept as a part of the text.
    /// </summary>
    private static void PaintQuoted(INamePlateUpdateHandler plate, bool title, (SeString, SeString) wrap)
    {
        var field = title ? NamePlateStringField.Title : NamePlateStringField.FreeCompanyTag;
        var text = plate.GetFieldAsSpan(field);
        var left = title ? "《"u8 : " «"u8;
        var right = title ? "》"u8 : "»"u8;
        var quoted = text.StartsWith(left) && text.EndsWith(right);
        if (text.Length == 0 || quoted && text.Length <= left.Length + right.Length)
            return;

        var parts = title ? plate.TitleParts : plate.FreeCompanyTagParts;
        parts.OuterWrap = wrap;
        if (parts.Text != null || quoted)
            return;

        parts.Text = plate.GetFieldAsSeString(field);
        parts.LeftQuote = new SeString();
        parts.RightQuote = new SeString();
    }

    private (SeString, SeString) Wrap(uint color)
    {
        if (_wraps.TryGetValue(color, out var wrap))
            return wrap;

        // Dragging through a color makes many.
        if (_wraps.Count >= TooManyWraps)
            _wraps.Clear();
        return _wraps[color] = (
            new SeString(new RawPayload(NameColor.Start(NameColor.Letters, color)), new RawPayload(NameColor.Start(NameColor.Edge, NameColor.EdgeOf(color)))),
            new SeString(new RawPayload(NameColor.End(NameColor.Edge)), new RawPayload(NameColor.End(NameColor.Letters))));
    }

    private static double Ms(long ticks) => ticks * 1000d / Stopwatch.Frequency;
}
