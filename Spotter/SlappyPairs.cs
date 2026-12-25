using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace Spotter;

/// <summary>Someone you are paired with in Slappy &amp; Grabby.</summary>
/// <param name="Key">What that plugin keeps their mute under.</param>
/// <param name="Direct">Paired with a code, and not by its Auto-Pair.</param>
/// <param name="Sound">The last sound of theirs that you heard from it.</param>
/// <param name="Muted">You muted them there, they themselves and not only everyone or their group.</param>
/// <param name="AllMuted">Nobody is heard there.</param>
public sealed record SlappyPair(string Key, bool Direct, ModdedSound? Sound, bool Muted, bool AllMuted);

/// <summary>
/// Remembers when somebody was last heard, for a plugin that only knows the end of their last sound and forgets it after half
/// a minute. Only in memory, for an hour at most.
/// </summary>
public sealed class HeardSounds
{
    /// <summary>A shorter silence is a part of the same sound: most are many short ones in a row.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1.5);

    private static readonly TimeSpan Keep = TimeSpan.FromHours(1);
    private const int TooMany = 500;

    private readonly Dictionary<string, ModdedSound> _last = new(StringComparer.Ordinal);

    /// <param name="until">When the last sound ends or ended, or null when the plugin does not know one anymore.</param>
    public ModdedSound? Of(string key, DateTime? until, DateTime now)
    {
        _last.TryGetValue(key, out var known);
        if (until is { } end)
        {
            var last = end < now ? end : now;
            if (known == null || last - known.Last > Pause)
                known = new ModdedSound(last, last, true);
            else if (last > known.Last)
                known = known with { Last = last };
        }

        if (known == null)
            return null;

        if (now - known.Last > Keep)
        {
            _last.Remove(key);
            return null;
        }

        if (_last.Count > TooMany)
            _last.Clear();
        return _last[key] = known with { Playing = now - known.Last < Pause };
    }

    public void Clear() => _last.Clear();
}

/// <summary>
/// Whose sounds you hear from Slappy &amp; Grabby, and its own mute for each of them. It plays them itself, not through the game
/// or a sync plugin, and offers no call for this, so this looks inside it. If an update of it changes what is in there, only
/// this is missing.
/// </summary>
public sealed class SlappyPairs(Action<string> log)
{
    public const string Name = "Slappy & Grabby";

    private const string InternalName = "GrabbySlappy";
    private const long LookAgainMs = 5000;
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly HeardSounds _sounds = new();
    private readonly Dictionary<nint, SlappyPair> _pairs = new();
    private Inside? _inside;
    private long _lookAgain;
    private bool _loaded;
    private string _lastProblem = string.Empty;

    /// <summary>What is needed of the plugin.</summary>
    private sealed record Inside(object Plugin, MethodInfo Access, PropertyInfo Prefs, MethodInfo Mute, MethodInfo Save);

    /// <summary>For the log.</summary>
    public string Status => !_loaded ? "not loaded" : _inside != null ? "found, with its sounds" : "found, without its sounds";

    /// <summary>What is known about somebody since the last <see cref="Refresh"/>.</summary>
    public SlappyPair? Of(nint address) => _pairs.GetValueOrDefault(address);

    /// <summary>Asks the plugin again, once per scan.</summary>
    public void Refresh()
    {
        _pairs.Clear();
        try
        {
            FindPlugin();
            if (_inside is { } inside)
                Read(inside);
        }
        catch (Exception ex)
        {
            Failed($"{Name}'s sounds could not be read", ex);
        }
    }

    /// <summary>Mutes somebody like the speaker in the plugin's own list does, or lets you hear them again.</summary>
    /// <param name="name">Of their character: the plugin shows it for those it paired by itself.</param>
    public bool Mute(SlappyPair pair, string name, bool muted)
    {
        try
        {
            // It may have been loaded again since the last look, and the old one would not hear of it.
            _lookAgain = 0;
            FindPlugin();
            if (_inside is not { } inside)
                return false;

            inside.Mute.Invoke(inside.Plugin, [pair.Key, muted, pair.Direct ? null : name]);
            inside.Save.Invoke(inside.Plugin, null);
            return true;
        }
        catch (Exception ex)
        {
            Failed($"Somebody could not be {(muted ? "muted" : "unmuted")} in {Name}", ex);
            return false;
        }
    }

    /// <summary>Keeps nothing of the plugin, so it can be unloaded.</summary>
    public void Forget()
    {
        _pairs.Clear();
        _inside = null;
        _lookAgain = 0;
    }

    /// <summary>For when you log out.</summary>
    public void ForgetSounds() => _sounds.Clear();

    private void Read(Inside inside)
    {
        if (PluginInsides.Field(inside.Plugin, "remotes") is not IDictionary { Count: > 0 } around)
            return;

        var peers = PluginInsides.Field(inside.Plugin, "syncPeers") as IDictionary;
        var channels = PluginInsides.Field(inside.Plugin, "pairChannels") as IDictionary;
        var prefs = inside.Prefs.GetValue(inside.Plugin);
        var muted = prefs == null ? null : PluginInsides.Field(prefs, "Overrides") as IReadOnlyDictionary<string, bool>;
        var all = prefs != null && PluginInsides.Field(prefs, "AllMuted") is true;
        var now = DateTime.UtcNow;
        var ticks = Environment.TickCount64;
        foreach (var one in around.Values)
        {
            if (one == null || PluginInsides.Field(one, "Owner") is not nint address || address == 0 ||
                PluginInsides.Field(one, "Uid") is not string { Length: > 0 } uid)
                continue;

            var direct = inside.Access.Invoke(inside.Plugin, [uid])?.ToString() switch { "Direct" => true, "Auto" => false, _ => (bool?)null };
            if (direct is not { } withCode)
                continue;

            // Those it paired by itself go by their character instead of their code.
            var key = withCode ? uid : peers?[uid] is { } peer ? PluginInsides.Field(peer, "Ident") as string : null;
            if (string.IsNullOrEmpty(key))
                continue;

            DateTime? until = channels?[key] is { } channel && PluginInsides.Read(channel, "Until") is long and > 0 and var end
                ? now.AddMilliseconds(end - ticks)
                : null;
            _pairs[address] = new SlappyPair(key, withCode, _sounds.Of(key, until, now), muted?.GetValueOrDefault(key) is true, all);
        }
    }

    private void FindPlugin()
    {
        var now = Environment.TickCount64;
        if (now < _lookAgain)
            return;

        _lookAgain = now + LookAgainMs;
        _inside = null;
        var plugin = LoadedPlugins.Find(InternalName);
        _loaded = plugin != null;
        if (plugin == null)
            return;

        var type = plugin.GetType();
        if (type.GetMethod("SenderAccess", Any, [typeof(string)]) is { } access && type.GetProperty("AudioPrefs", Any) is { } prefs &&
            type.GetMethod("SetPairMute", Any, [typeof(string), typeof(bool?), typeof(string)]) is { } mute &&
            type.GetMethod("Save", Any, Type.EmptyTypes) is { } save && PluginInsides.HasField(type, "remotes") &&
            PluginInsides.HasField(type, "syncPeers") && PluginInsides.HasField(type, "pairChannels"))
            _inside = new Inside(plugin, access, prefs, mute, save);
        else
            Problem($"{Name} keeps its sounds in another way than Spotter knows, so they are left out. Versions from before 20 December 2026 have no mute yet.");
    }

    private void Failed(string what, Exception ex)
    {
        Problem($"{what}: {PluginInsides.Reason(ex)}");
        _pairs.Clear();
        _inside = null;
        _lookAgain = Environment.TickCount64 + LookAgainMs;
    }

    private void Problem(string text)
    {
        if (text == _lastProblem)
            return;

        _lastProblem = text;
        log(text);
    }
}
