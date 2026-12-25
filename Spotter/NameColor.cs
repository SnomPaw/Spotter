using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Spotter;

/// <summary>Which names in the game get which color, and how the game wants a color inside a text.</summary>
public static class NameColor
{
    /// <summary>The marks for the color of the letters and for the one of their edge.</summary>
    public const byte Letters = 0x13;
    public const byte Edge = 0x14;

    /// <summary>Ends a color, so what comes after it looks as before.</summary>
    private const byte Back = 0xEC;

    /// <summary>The names are pale letters on whatever is behind them, so the edge is the same color but dark.</summary>
    private const float EdgeShare = 0.25f;

    /// <summary>Red, green and blue from high to low, always solid.</summary>
    public static uint Pack(Vector4 color) => 0xFF000000u | (uint)Part(color.X) << 16 | (uint)Part(color.Y) << 8 | Part(color.Z);

    public static uint EdgeOf(uint color)
        => 0xFF000000u | Darker(color >> 16) << 16 | Darker(color >> 8) << 8 | Darker(color);

    /// <summary>A mark that starts a color.</summary>
    public static byte[] Start(byte mark, uint color)
    {
        // A number is a byte that tells which of its four bytes follow, and then those that are not 0, the highest first.
        var number = new List<byte> { 0 };
        var which = 0xF0;
        for (var i = 3; i >= 0; i--)
        {
            if ((byte)(color >> (i * 8)) is not (> 0 and var part))
                continue;

            number.Add(part);
            which |= 1 << i;
        }

        number[0] = (byte)(which - 1);
        return Whole(mark, number);
    }

    /// <summary>A mark that ends the color again.</summary>
    public static byte[] End(byte mark) => Whole(mark, [Back]);

    /// <summary>A text without the marks of these colors, or null when it has none of them. All other marks stay.</summary>
    public static byte[]? Without(ReadOnlySpan<byte> text, byte mark, IEnumerable<uint> colors)
    {
        var starts = colors.Distinct().Select(c => Start(mark, c)).ToList();
        var end = End(mark);
        var left = new List<byte>(text.Length);
        var inside = false;
        for (var at = 0; at < text.Length;)
        {
            var rest = text[at..];
            var skip = 0;
            if (inside && rest.StartsWith(end))
            {
                inside = false;
                skip = end.Length;
            }
            else
            {
                foreach (var start in starts)
                    if (!inside && rest.StartsWith(start))
                        skip = start.Length;
                inside |= skip > 0;
            }

            if (skip == 0)
                left.Add(text[at++]);
            at += skip;
        }

        return left.Count == text.Length ? null : left.ToArray();
    }

    /// <summary>The color of everyone whose name should have one, by their id in the game. Friends and your party can keep the game's, and who is paused does, but not somebody you look for.</summary>
    public static Dictionary<ulong, uint> Of(IEnumerable<SpotEntry> players, SpotterSettings settings)
    {
        var colors = new Dictionary<ulong, uint>();
        foreach (var player in players)
            if (player.Watched && settings.WatchedNames)
                colors[player.Id] = Pack(settings.WatchedColor);
            else if (settings.NamesInGame(player.Kind) && !player.Apart && !(player.Friend && settings.NamesKeepFriends) && !(player.Party && settings.NamesKeepParty))
                colors[player.Id] = Pack(settings.Color(player.Kind));
        return colors;
    }

    /// <summary>Somebody who is there has another color than before. Who left does not count: their name is gone anyway.</summary>
    public static bool Changed(IReadOnlyDictionary<ulong, uint> before, IReadOnlyDictionary<ulong, uint> now, IEnumerable<SpotEntry> players)
    {
        foreach (var player in players)
        {
            var had = before.TryGetValue(player.Id, out var old);
            var has = now.TryGetValue(player.Id, out var color);
            if (had != has || old != color)
                return true;
        }

        return false;
    }

    /// <summary>Lengths this short are written as one more than they are.</summary>
    private static byte[] Whole(byte mark, IReadOnlyCollection<byte> what) => [0x02, mark, (byte)(what.Count + 1), .. what, 0x03];

    private static byte Part(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);

    private static uint Darker(uint part) => (uint)MathF.Round((part & 0xFF) * EdgeShare);
}
