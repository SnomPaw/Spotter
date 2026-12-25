using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>The last sound of somebody's mods, as their sync plugin noticed it.</summary>
/// <param name="Started">When the newest one began.</param>
/// <param name="Last">When it was still to be heard.</param>
public sealed record ModdedSound(DateTime Started, DateTime Last, bool Playing)
{
    /// <summary>From then on there is no speaker anymore, only the sorting still knows it.</summary>
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(5);

    /// <summary>The one that plays, or that did last.</summary>
    public static ModdedSound? Newer(ModdedSound? one, ModdedSound? other)
        => one == null ? other
            : other == null ? one
            : one.Playing != other.Playing ? one.Playing ? one : other
            : (one.Playing ? one.Started >= other.Started : one.Last >= other.Last) ? one : other;

    public bool IsRecent(DateTime now) => Playing || now - Last < Recent;

    /// <summary>Solid while it plays, and then slowly fainter, about like the speaker of PlayerSync.</summary>
    public float Strength(DateTime now) => Playing ? 1f : 0.7f - 0.55f * (float)Math.Clamp((now - Last) / Recent, 0d, 1d);

    /// <summary>For example "now", "12 s" or "3 min".</summary>
    public string Ago(DateTime now)
    {
        if (Playing)
            return "now";

        var seconds = Math.Max(0, (int)(now - Last).TotalSeconds);
        return seconds < 60 ? $"{seconds} s" : $"{seconds / 60} min";
    }
}

/// <summary>
/// Remembers when each pair of a sync plugin was last heard: the plugins only know when a sound began, and forget even that
/// soon (Lightless half a minute after the sound, PlayerSync when somebody is drawn again). Only in memory, for an hour at most.
/// </summary>
public sealed class SoundTimes
{
    /// <summary>From loading the file until the game plays it.</summary>
    private static readonly TimeSpan StartTakes = TimeSpan.FromSeconds(1.5);

    private static readonly TimeSpan Keep = TimeSpan.FromHours(1);
    private const int TooMany = 500;

    private readonly Dictionary<string, ModdedSound> _last = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, Load>> _loads = new(StringComparer.Ordinal);

    /// <summary>One file somebody loaded.</summary>
    private sealed class Load(DateTime at)
    {
        public DateTime At => at;
        public bool Heard;
        public bool Over;
    }

    /// <summary>What is known about their sound now.</summary>
    /// <param name="started">When the plugin says the last one began, or null when it does not know one anymore.</param>
    public ModdedSound? Of(string uid, DateTime? started, bool playing, DateTime now)
    {
        if (uid.Length == 0)
            return null;

        _last.TryGetValue(uid, out var known);
        playing |= started is { } just && now - just < StartTakes;
        if (playing)
            known = new ModdedSound(started ?? known?.Started ?? now, now, true);
        else if (started is { } at && (known == null || at > known.Last))
            known = new ModdedSound(at, at, false);
        else if (known is { Playing: true })
            known = known with { Playing = false };

        if (known == null)
            return null;

        if (now - known.Last > Keep)
        {
            _last.Remove(uid);
            return null;
        }

        if (_last.Count > TooMany)
            foreach (var old in _last.Where(l => now - l.Value.Last > Keep).Select(l => l.Key).ToList())
                _last.Remove(old);
        _last[uid] = known;
        return known;
    }

    /// <summary>
    /// Whether the game still plays a file that somebody loaded, also an earlier one. It does not say whose sound it is, and
    /// many people have the same mods, so a file that stopped only counts again after they loaded it again.
    /// </summary>
    /// <param name="file">The last one, or null when there is none anymore.</param>
    /// <param name="audible">All that the game plays right now, see <see cref="Clean"/>.</param>
    public bool IsPlaying(string uid, string? file, DateTime? started, IReadOnlySet<string> audible, DateTime now)
    {
        if (string.IsNullOrEmpty(file) || started is not { } at)
        {
            _loads.Remove(uid);
            return false;
        }

        if (!_loads.TryGetValue(uid, out var loads))
            _loads[uid] = loads = new Dictionary<string, Load>(StringComparer.Ordinal);

        file = Clean(file);
        if (!loads.TryGetValue(file, out var newest) || newest.At != at)
            loads[file] = new Load(at);

        foreach (var (path, load) in loads)
        {
            if (load.Over)
                continue;

            if (audible.Contains(path))
                load.Heard = true;
            else if (load.Heard || now - load.At > StartTakes)
                load.Over = true;
        }

        foreach (var path in loads.Where(l => l.Value.Over && l.Key != file).Select(l => l.Key).ToList())
            loads.Remove(path);
        return loads.Values.Any(l => l.Heard && !l.Over);
    }

    public void Clear()
    {
        _last.Clear();
        _loads.Clear();
    }

    /// <summary>The game and the plugins do not write a path the same way.</summary>
    public static string Clean(string path) => path.Replace('\\', '/').ToLowerInvariant();
}
