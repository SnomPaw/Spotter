using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Sound;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;

namespace Spotter;

/// <summary>The files of all sounds the game plays right now, the game's own included. Only read, and only on its main thread.</summary>
public static unsafe class AudibleSounds
{
    /// <summary>The game has room for 256.</summary>
    private const int Most = 512;

    public static IReadOnlySet<string> Files()
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        var manager = SoundManager.Instance();
        if (manager == null)
            return files;

        var sound = manager->ActiveSoundDataListHead;
        for (var i = 0; sound != null && i < Most; i++)
        {
            var any = (ISoundData*)sound;
            var file = (ResourceHandle*)sound->SoundResourceHandle;
            if (file != null && any->IsPlaying())
                files.Add(SoundTimes.Clean(file->FileName.ToString()));
            sound = (SoundData*)any->Next;
        }

        return files;
    }
}
