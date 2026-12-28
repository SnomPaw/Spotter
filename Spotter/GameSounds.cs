using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Sound;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Spotter;

/// <summary>
/// The 16 sounds of the chat (se.1 to se.16), which the /tell alert uses too. The game plays them itself, so they follow its
/// System Sounds volume and are never louder than that alert.
/// </summary>
public static unsafe class GameSounds
{
    public const int Count = 16;

    /// <summary>The game has room for 256 sounds at the same time.</summary>
    private const int Most = 512;

    /// <param name="volume">
    /// From 0 to 1. The game has no volume for these, so this looks for the sound that just began and turns that one down. If
    /// it is not there, it is as loud as always.
    /// </param>
    public static void Play(int number, float volume = 1f)
    {
        if (volume <= 0f)
            return;

        var before = volume < 1f ? Playing() : null;
        UIGlobals.PlayChatSoundEffect((uint)Math.Clamp(number, 1, Count));
        if (before == null)
            return;

        foreach (var sound in Playing())
            if (!before.Contains(sound))
                ((ISoundData*)sound)->SetVolume(volume);
    }

    private static HashSet<nint> Playing()
    {
        var sounds = new HashSet<nint>();
        var manager = SoundManager.Instance();
        var sound = manager == null ? null : (ISoundData*)manager->ActiveSoundDataListHead;
        for (var i = 0; sound != null && i < Most; i++)
        {
            sounds.Add((nint)sound);
            sound = sound->Next;
        }

        return sounds;
    }
}
