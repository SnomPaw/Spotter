using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Spotter;

/// <summary>
/// Small surprises for certain characters, on any world. Each is harmless, only shows to the one it is for, and stops with
/// <see cref="SpotterSettings.DisableEasterEggs"/>. Names of real people do not belong in the code, so there are only hashes.
/// </summary>
public static class EasterEggs
{
    /// <summary>A sound for each time a chat word is in a message, instead of one for all of them.</summary>
    private const string EveryPing = "CF68773ADF6C78AC9E5493983006818FC776CE6C0D238B52C0DB256515DA9F46";

    private static (string Name, string Hash) _last = (string.Empty, string.Empty);

    /// <param name="name">Of your own character, without the world.</param>
    public static bool PingsEveryTime(SpotterSettings settings, string? name) => Is(settings, name, EveryPing);

    public static string HashOf(string name) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.Trim().ToLowerInvariant())));

    private static bool Is(SpotterSettings settings, string? name, string hash)
    {
        if (settings.DisableEasterEggs || string.IsNullOrEmpty(name))
            return false;

        if (_last.Name != name)
            _last = (name, HashOf(name));
        return _last.Hash == hash;
    }
}

/// <summary>A sound that is to be played, and how loud.</summary>
public readonly record struct Ping(int Sound, float Volume = 1f);

/// <summary>Sounds one after the other, since the same one several times at once is only one to hear.</summary>
public sealed class PingQueue
{
    public const long ApartMs = 350;

    /// <summary>A message has room for more than a hundred short words, and nobody should hear that for a minute.</summary>
    public const int Most = 20;

    private readonly Queue<Ping> _waiting = new();
    private long _next;

    public bool Empty => _waiting.Count == 0;

    /// <summary>Gives how many of them will be heard.</summary>
    public int Add(IEnumerable<Ping> sounds)
    {
        var added = sounds.Take(Most - _waiting.Count).ToList();
        foreach (var sound in added)
            _waiting.Enqueue(sound);
        return added.Count;
    }

    /// <summary>The sound to play now, or null.</summary>
    public Ping? Due(long now)
    {
        if (_waiting.Count == 0 || now < _next)
            return null;

        _next = now + ApartMs;
        return _waiting.Dequeue();
    }

    public void Clear() => _waiting.Clear();
}
