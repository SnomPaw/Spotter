using System.Collections.Generic;
using System.Globalization;

namespace Spotter;

/// <summary>How heavy the mods are that a sync plugin put on someone. -1 is not known.</summary>
/// <param name="Files">Size of the files in bytes.</param>
/// <param name="Vram">Bytes of video memory, about.</param>
/// <param name="Triangles">Without those the game brings itself, about.</param>
/// <param name="LighterVram">The same after the sync plugin made the textures smaller, for plugins that do.</param>
/// <param name="FewerTriangles">The same after the sync plugin made the models simpler, for plugins that do.</param>
public sealed record ModLoad(long Files, long Vram, long Triangles, long LighterVram = -1, long FewerTriangles = -1)
{
    /// <summary>
    /// PlayerSync and Lightless come from the same source and still share most names; only the triangles are kept
    /// differently. Null without any mods.
    /// </summary>
    public static ModLoad? Of(object pair)
    {
        var triangles = Number(pair, "LastAppliedDataTris");
        var fewer = -1L;
        if (PluginInsides.Read(pair, "Triangles") is { } counted)
        {
            var active = Number(counted, "Active");
            var original = Number(counted, "BeforeDecimation");
            (triangles, fewer) = original >= 0 ? (original, active) : (active, -1);
        }

        var load = new ModLoad(Number(pair, "LastAppliedDataBytes"), Number(pair, "LastAppliedApproximateVRAMBytes"), triangles,
            Number(pair, "LastAppliedApproximateEffectiveVRAMBytes"), fewer);
        return load is { Files: < 0, Vram: < 0, Triangles: < 0 } ? null : load;
    }

    /// <summary>What it takes on your graphics card: after the sync plugin made the textures smaller, if it did.</summary>
    public long VramInUse => LighterVram >= 0 ? LighterVram : Vram;

    /// <summary>The same for the models.</summary>
    public long TrianglesInUse => FewerTriangles >= 0 ? FewerTriangles : Triangles;

    /// <summary>One line for each number that is known.</summary>
    public string Text
    {
        get
        {
            var lines = new List<string>();
            if (Files >= 0)
                lines.Add($"Files: {Size(Files)}");
            if (Vram >= 0)
                lines.Add($"VRAM: about {Size(Vram)}{After(Vram, LighterVram, Size(LighterVram))}");
            if (Triangles >= 0)
                lines.Add($"Triangles: about {Count(Triangles)}{After(Triangles, FewerTriangles, Count(FewerTriangles))}");
            return string.Join('\n', lines);
        }
    }

    /// <summary>What is over the limits in these settings of a sync plugin, one line each, or null. 0 is no limit.</summary>
    public string? Over(object limits)
    {
        var lines = new List<string>();
        var vram = Number(limits, "VRAMSizeWarningThresholdMiB");
        if (vram > 0 && Vram > vram * 1024 * 1024)
            lines.Add($"VRAM: {Size(Vram)}, your threshold is {vram} MiB");

        var triangles = Number(limits, "TrisWarningThresholdThousands");
        var shown = TrianglesInUse;
        if (triangles > 0 && shown > triangles * 1000)
            lines.Add($"Triangles: {Count(shown)}, your threshold is {triangles}k");
        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    private static string After(long before, long after, string text) => after >= 0 && after != before ? $" ({text} after optimizing)" : string.Empty;

    private static long Number(object pair, string property)
        => PluginInsides.Read(pair, property) switch
        {
            long number => number,
            int number => number,
            _ => -1
        };

    public static string Size(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB"];
        var unit = 0;
        double size = bytes;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return size.ToString(unit == 0 ? "0" : "0.00", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    /// <summary>The same for where there is little room.</summary>
    public static string ShortSize(long bytes)
    {
        var size = bytes / 1024d / 1024d;
        return size >= 1024 ? (size / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GiB" : size.ToString("0", CultureInfo.InvariantCulture) + " MiB";
    }

    public static string Count(long triangles)
        => triangles > 1000
            ? (triangles / 1000d).ToString("0.0", CultureInfo.InvariantCulture) + "k"
            : triangles.ToString(CultureInfo.InvariantCulture);
}
