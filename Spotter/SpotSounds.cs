using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Dalamud.Game.Config;
using Dalamud.Plugin.Services;

namespace Spotter;

/// <summary>
/// Plays whatever was picked: one of the game's sounds, or one from a file (<see cref="OwnSound"/>). Those from files follow
/// the game's Master and System Sounds volume, like its own.
/// </summary>
public static class SpotSounds
{
    private static readonly ConcurrentDictionary<int, Pcm> Loaded = new();
    private static readonly Dictionary<int, PlayingSound> Last = new();

    private static IGameConfig? _config;
    private static WavePlayer? _player;
    private static Action<string> _log = _ => { };
    private static string _folder = string.Empty;
    private static bool _missed;

    /// <summary>For the menus to pick a sound, which are all over Spotter.</summary>
    public static SpotterSettings Settings { get; private set; } = new();

    public static void Start(string folder, SpotterSettings settings, IGameConfig config, Action<string> log)
    {
        _folder = Path.Combine(folder, "sounds");
        Settings = settings;
        _config = config;
        _log = log;
        _player = new WavePlayer(log);
    }

    public static void Stop()
    {
        _player?.Dispose();
        _player = null;
        _config = null;
        Settings = new SpotterSettings();
        Loaded.Clear();
        Last.Clear();
    }

    /// <summary>Nothing for 0.</summary>
    /// <param name="volume">1 for as loud as it is.</param>
    public static void Play(int number, float volume = 1f)
    {
        if (number <= 0)
            return;

        if (!OwnSounds.IsOwn(number))
        {
            GameSounds.Play(number, volume);
            return;
        }

        if (OwnSounds.Find(Settings, number) is not { } sound || !Loaded.ContainsKey(number) && !File.Exists(FileOf(sound)))
        {
            // Better than to miss somebody.
            GameSounds.Play(ChatWord.DefaultSound, Math.Min(volume, 1f));
            if (!_missed)
                _log("The file of a sound of your own is gone, so one of the game plays instead.");
            _missed = true;
            return;
        }

        // The same one again begins anew, instead of twice at the same time.
        if (Last.TryGetValue(number, out var last))
            last.Stop();
        if (GameVolume is > 0f and var game && _player != null)
            Last[number] = _player.Play(() => Load(sound), sound.Volume * game * volume);
    }

    /// <summary>A part that is not saved yet, for the window where it is cut.</summary>
    public static PlayingSound? Preview(Pcm part, float volume) => _player?.Play(() => part, volume * GameVolume);

    /// <summary>0 while the game's sound is off.</summary>
    public static float GameVolume
    {
        get
        {
            return _config == null ? 1f : OwnSounds.GameVolume(Option(SystemConfigOption.SoundMaster, 100), Option(SystemConfigOption.IsSndMaster, 0) != 0,
                Option(SystemConfigOption.SoundSystem, 100), Option(SystemConfigOption.IsSndSystem, 0) != 0);

            static uint Option(SystemConfigOption option, uint otherwise) => _config!.TryGet(option, out uint value) ? value : otherwise;
        }
    }

    /// <summary>What was cut out before.</summary>
    public static Pcm Load(OwnSound sound) => Loaded.GetOrAdd(sound.Id, _ => Pcm.Load(FileOf(sound)));

    public static void Save(OwnSound sound, Pcm part)
    {
        Directory.CreateDirectory(_folder);
        part.Save(FileOf(sound));
        Loaded[sound.Id] = part;
    }

    public static void Delete(OwnSound sound)
    {
        if (Last.Remove(sound.Id, out var last))
            last.Stop();
        Loaded.TryRemove(sound.Id, out _);
        try
        {
            File.Delete(FileOf(sound));
        }
        catch (Exception ex)
        {
            _log($"The file of a sound of your own could not be deleted: {ex.GetType().Name}.");
        }
    }

    private static string FileOf(OwnSound sound) => Path.Combine(_folder, $"{sound.Id}.wav");
}
