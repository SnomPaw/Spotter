using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>A sound made from a file. The part that was cut out is saved next to the settings, so the file itself may go.</summary>
public sealed class OwnSound
{
    /// <summary>What is picked for a word or a name. From 101, since the game's own are 1 to 16.</summary>
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The file it is from, to cut it again.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>The part of that file, in seconds.</summary>
    public double From { get; set; }
    public double To { get; set; }

    /// <summary>From 0 to 1, and the volume of the game comes on top.</summary>
    public float Volume { get; set; } = DefaultVolume;

    /// <summary>Music is a lot louder than the sounds of the game.</summary>
    public const float DefaultVolume = 0.6f;
}

/// <summary>The sounds from files, and everything they can be picked for.</summary>
public static class OwnSounds
{
    public const int LongestName = 40;
    private const int First = 101;

    public static bool IsOwn(int sound) => sound >= First;

    public static OwnSound? Find(SpotterSettings settings, int sound) => settings.OwnSounds.Find(s => s.Id == sound);

    public static string Label(SpotterSettings settings, int sound)
        => sound <= 0 ? "No sound" : IsOwn(sound) ? Find(settings, sound)?.Name ?? "Sound is gone" : $"Sound {sound}";

    public static OwnSound Add(SpotterSettings settings, string name)
    {
        var sound = new OwnSound { Id = Math.Max(First - 1, settings.OwnSounds.Select(s => s.Id).DefaultIfEmpty().Max()) + 1, Name = name };
        settings.OwnSounds.Add(sound);
        return sound;
    }

    /// <summary>Whatever had it gets back what it would have without it.</summary>
    public static void Remove(SpotterSettings settings, OwnSound sound)
    {
        settings.OwnSounds.Remove(sound);
        foreach (var word in settings.Words.Where(w => w.Sound == sound.Id))
            (word.Sound, word.Volume) = (ChatWord.DefaultSound, Math.Min(word.Volume, 1f));
        foreach (var player in settings.Watched.Where(w => w.Sound == sound.Id))
            player.Sound = null;
        foreach (var folder in settings.WatchedFolders.Where(f => f.Sound == sound.Id))
            folder.Sound = null;
        var first = new SpotterSettings();
        if (settings.TargetSoundNumber == sound.Id)
            settings.TargetSoundNumber = first.TargetSoundNumber;
        if (settings.WatchedSoundNumber == sound.Id)
            settings.WatchedSoundNumber = first.WatchedSoundNumber;
    }

    /// <summary>For how many things it is picked.</summary>
    public static int Uses(SpotterSettings settings, OwnSound sound)
        => settings.Words.Count(w => w.Sound == sound.Id) + settings.Watched.Count(w => w.Sound == sound.Id) + settings.WatchedFolders.Count(f => f.Sound == sound.Id) +
           (settings.TargetSoundNumber == sound.Id ? 1 : 0) + (settings.WatchedSoundNumber == sound.Id ? 1 : 0);

    /// <summary>What plays when somebody from the player search comes near: their own sound, or that of their folder, or the one for everybody. 0 for none.</summary>
    public static int For(SpotterSettings settings, WatchedPlayer player)
    {
        var folder = settings.WatchedFolders.Find(f => f.Id == player.Folder);
        return folder?.Silent == true ? 0 : player.Sound ?? folder?.Sound ?? settings.WatchedSoundNumber;
    }

    /// <summary>The same for somebody around you, who can be in the list more than once: with their world, and without.</summary>
    public static int For(SpotterSettings settings, SpotEntry person)
        => settings.Watched.Where(w => w.Is(person)).OrderBy(w => w.World.Length == 0).Select(w => For(settings, w)).FirstOrDefault(s => s > 0);

    /// <summary>How loud the game plays its own alerts, from 0 to 1, so those from files are quiet when they are.</summary>
    public static float GameVolume(uint master, bool masterOff, uint system, bool systemOff)
        => masterOff || systemOff ? 0f : Math.Min(master, 100) / 100f * (Math.Min(system, 100) / 100f);
}
