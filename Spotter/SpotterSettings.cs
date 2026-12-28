using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;

namespace Spotter;

public sealed class SpotterSettings : IPluginConfiguration
{
    /// <summary>Of the settings file, for when something in it has to be changed one day.</summary>
    public int Version { get; set; } = 2;

    /// <summary>Brings settings from an older Spotter up to date.</summary>
    public void Upgrade()
    {
        // Fading was one setting for both windows.
        if (Version < 2)
        {
            TargetsFadeOut = FadeOut;
            TargetsFadedOpacity = FadedOpacity;
        }

        // Typed before they were written the way the game does.
        foreach (var watched in Watched)
            watched.Name = WatchedPlayer.Clean(watched.Name) ?? watched.Name;
        SearchFolders.Arrange(Watched, WatchedFolders);

        Version = 2;
    }

    /// <summary>Which windows were open the last time, so they come back. ImGui itself remembers where and how big they were.</summary>
    public bool Open { get; set; }
    public bool TargetsOpen { get; set; }
    public bool OptionsOpen { get; set; }
    public bool PausedOpen { get; set; }
    public bool SearchOpen { get; set; }
    public bool WordsOpen { get; set; }
    public bool DotOpen { get; set; }

    /// <summary>What to notice in the chat.</summary>
    public List<ChatWord> Words { get; set; } = [];

    /// <summary>Not when they are a part of a longer word.</summary>
    public bool WordsWhole { get; set; } = true;

    /// <summary>They have a glow in their color, instead of that color itself.</summary>
    public bool WordsGlow { get; set; }

    /// <summary>Sounds from files, that can be picked next to those of the game.</summary>
    public List<OwnSound> OwnSounds { get; set; } = [];

    /// <summary>Where they are not looked for.</summary>
    public List<ChatPlace> WordsNotIn { get; set; } = [];

    /// <summary>They have their color in the game's chat bubbles too.</summary>
    public bool WordsInBubbles { get; set; }

    /// <summary>The sync plugins at the top of Spotter. See <see cref="SyncBar"/>.</summary>
    public bool ShowSyncBar { get; set; } = true;

    /// <summary>Other plugins that are shown there.</summary>
    public List<ExtraSync> ExtraSyncs { get; set; } = [];

    /// <summary>The buttons at the bottom are only icons, as small as those at the top.</summary>
    public bool SmallButtons { get; set; }

    /// <summary>The order of the buttons, once they were moved. See <see cref="SpotButtons.Order"/>.</summary>
    public List<SpotButton> Buttons { get; set; } = [];

    /// <summary>The names in the player search.</summary>
    public List<WatchedPlayer> Watched { get; set; } = [];

    /// <summary>The folders some of them are in.</summary>
    public List<WatchedFolder> WatchedFolders { get; set; } = [];

    /// <summary>Of their name in the list.</summary>
    public Vector4 WatchedColor { get; set; } = DefaultWatched;

    public static Vector4 DefaultWatched => new(1f, 0.85f, 0.2f, 1f);

    /// <summary>The name above their head has that color too.</summary>
    public bool WatchedNames { get; set; } = true;

    /// <summary>Where they are, when the game was asked whether they are online.</summary>
    public bool WatchedMaps { get; set; } = true;

    /// <summary>Play one of the game's chat sounds when one of them comes near.</summary>
    public bool WatchedSound { get; set; } = true;
    public int WatchedSoundNumber { get; set; } = 6;

    public bool ShowPlayers { get; set; } = true;

    public bool ShowNpcs { get; set; }

    public SpotSort Sort { get; set; } = SpotSort.Name;

    /// <summary>Ways to sort that are left out of the menu.</summary>
    public List<SpotSort> HiddenSorts { get; set; } = [];

    /// <summary>While the list is sorted by VRAM or triangles, the number is behind the names.</summary>
    public bool ShowSortNumber { get; set; } = true;

    /// <summary>Of that number, unless it is yellow because they are over a warning threshold.</summary>
    public Vector3 SortNumberColor { get; set; } = DefaultSortNumber;

    public static Vector3 DefaultSortNumber => new(0.82f, 0.82f, 0.86f);

    /// <summary>What a click on somebody does, in every window. See <see cref="SpotClicks"/>.</summary>
    public SpotAction Click { get; set; } = SpotAction.Arrow;
    public SpotAction RightClick { get; set; } = SpotAction.Nothing;
    public SpotAction ShiftClick { get; set; } = SpotAction.Target;
    public SpotAction ShiftRightClick { get; set; } = SpotAction.Nothing;

    /// <summary>What the auto-paused people are sorted by: the highest number first, or the names from A to Z.</summary>
    public PausedSort PausedSort { get; set; } = PausedSort.Vram;

    /// <summary>The other way round.</summary>
    public bool PausedReversed { get; set; }

    /// <summary>Spotter is as wide as PlayerSync's window and only its height can be changed.</summary>
    public bool FixedWidth { get; set; } = true;

    /// <summary>The background of Spotter, black for the one of the theme.</summary>
    public Vector3 Background { get; set; }

    /// <summary>The same for the window with who targeted you.</summary>
    public Vector3 TargetsBackground { get; set; }

    /// <summary>Of the buttons and the lines between the parts, in every window.</summary>
    public Vector3 ButtonColor { get; set; } = DefaultButton;

    public static Vector3 DefaultButton => new(0.18f, 0.18f, 0.205f);

    /// <summary>How solid the background of Spotter is, 0 to 1.</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>The same for the window with who targeted you.</summary>
    public float TargetsOpacity { get; set; } = 0.5f;

    /// <summary>Let the background of Spotter fade while neither the mouse nor the focus is on it.</summary>
    public bool FadeOut { get; set; }

    /// <summary>How solid it still is then.</summary>
    public float FadedOpacity { get; set; } = 0.2f;

    /// <summary>The same for the window with who targeted you.</summary>
    public bool TargetsFadeOut { get; set; }
    public float TargetsFadedOpacity { get; set; } = 0.2f;

    /// <summary>An eye in the game's server info bar that opens Spotter.</summary>
    public bool BarEye { get; set; }

    /// <summary>What to show there: a symbol of the game's font (its number as a character), or 0 for the eye.</summary>
    public int BarSymbol { get; set; }

    /// <summary>The eye looks like the text of the bar, instead of having <see cref="BarEyeColor"/>.</summary>
    public bool BarEyeLikeBar { get; set; } = true;

    public Vector3 BarEyeColor { get; set; } = DefaultBarEye;

    public static Vector3 DefaultBarEye => new(0.72f, 0.62f, 1f);

    /// <summary>The world behind the names. Without it, it is in the tooltip of the name.</summary>
    public bool ShowWorld { get; set; } = true;

    /// <summary>The sync plugin's own buttons behind PlayerSync and Lightless pairs: menu, pause, permissions, last sound.</summary>
    public bool ShowSyncButtons { get; set; } = true;

    /// <summary>A yellow sign behind people whose mods are over the limits set in PlayerSync or Lightless.</summary>
    public bool ShowWarnings { get; set; } = true;

    /// <summary>No profile icon behind the names.</summary>
    public bool HideProfiles { get; set; }

    /// <summary>The profile icon has <see cref="OpenedProfileColor"/> once you opened that profile.</summary>
    public bool MarkOpenedProfiles { get; set; } = true;

    public Vector3 OpenedProfileColor { get; set; } = DefaultOpenedProfile;

    public static Vector3 DefaultOpenedProfile => new(0.62f, 0.42f, 0.95f);

    /// <summary>For how long that is remembered.</summary>
    public int OpenedProfileDays { get; set; } = 7;

    /// <summary>When you opened a profile last (UTC), by the id of the pair in the sync plugin.</summary>
    public Dictionary<string, DateTime> OpenedProfiles { get; set; } = new();

    /// <summary>Who was paused automatically by a sync plugin, by its name and their id there.</summary>
    public Dictionary<string, SavedPause> AutoPaused { get; set; } = new();

    /// <summary>Whoever is paired with you in PlayerSync and in Lightless is paused in one of them. See <see cref="DoublePairs"/>.</summary>
    public bool PauseDoubles { get; set; }

    /// <summary>The one where they are not paused: PlayerSync or Lightless.</summary>
    public SpotKind KeepSync { get; set; } = SpotKind.PlayerSync;

    /// <summary>Who is paused because of that, by the plugin and their id there.</summary>
    public Dictionary<string, DoublePause> DoublePaused { get; set; } = new();

    /// <summary>Show and remember who targets you.</summary>
    public bool TrackTargeting { get; set; } = true;

    /// <summary>
    /// While the window with who targeted you is in view, they are not also put at the top of the list. Somebody who would not
    /// be in the list otherwise stays out of it.
    /// </summary>
    public bool TargetsApart { get; set; }

    /// <summary>A dot in the world on everyone who targets you right now.</summary>
    public bool TargetDot { get; set; } = true;

    public Vector4 TargetDotColor { get; set; } = DefaultTargetDot;

    public static Vector4 DefaultTargetDot => new(1f, 0.25f, 0.45f, 0.9f);

    /// <summary>From its middle to its edge, in pixels.</summary>
    public float TargetDotSize { get; set; } = 6f;

    /// <summary>Above the ground they stand on, in yalms.</summary>
    public float TargetDotHeight { get; set; }

    /// <summary>A dark edge, so it also shows on something with the same color.</summary>
    public bool TargetDotEdge { get; set; } = true;

    /// <summary>Play one of the game's chat sounds when someone starts to target you.</summary>
    public bool TargetSound { get; set; }

    /// <summary>1 to 16, as in the chat (se.1 to se.16).</summary>
    public int TargetSoundNumber { get; set; } = 1;

    /// <summary>For how many seconds somebody must not have targeted you before it plays for them again.</summary>
    public int TargetSoundAgain { get; set; } = 30;

    public Vector4 PlayerSyncColor { get; set; } = DefaultColor(SpotKind.PlayerSync);
    public Vector4 LightlessColor { get; set; } = DefaultColor(SpotKind.Lightless);
    public Vector4 SnowcloakColor { get; set; } = DefaultColor(SpotKind.Snowcloak);
    public Vector4 LaciColor { get; set; } = DefaultColor(SpotKind.Laci);
    public Vector4 OtherSyncColor { get; set; } = DefaultColor(SpotKind.OtherSync);
    public Vector4 PlayerColor { get; set; } = DefaultColor(SpotKind.Player);
    public Vector4 NpcColor { get; set; } = DefaultColor(SpotKind.Npc);

    /// <summary>Around the name of someone who targets you.</summary>
    public Vector4 GlowColor { get; set; } = DefaultGlow;

    public static Vector4 DefaultGlow => new(1f, 0.55f, 0.75f, 1f);

    /// <summary>The names above the people of that sync plugin have its color in the game too.</summary>
    public bool PlayerSyncNames { get; set; }
    public bool LightlessNames { get; set; }
    public bool SnowcloakNames { get; set; }
    public bool LaciNames { get; set; }
    public bool OtherSyncNames { get; set; }

    /// <summary>Friends keep the color the game gives their name.</summary>
    public bool NamesKeepFriends { get; set; } = true;

    /// <summary>The same for your party and alliance.</summary>
    public bool NamesKeepParty { get; set; } = true;

    /// <summary>The free company tag, or what the game shows there for visitors from elsewhere, gets the color of the name.</summary>
    public bool NamesColorTag { get; set; }

    /// <summary>The title too.</summary>
    public bool NamesColorTitle { get; set; }

    public bool NamesInGame(SpotKind kind)
        => kind switch
        {
            SpotKind.PlayerSync => PlayerSyncNames,
            SpotKind.Lightless => LightlessNames,
            SpotKind.Snowcloak => SnowcloakNames,
            SpotKind.Laci => LaciNames,
            SpotKind.OtherSync => OtherSyncNames,
            _ => false
        };

    public void SetNamesInGame(SpotKind kind, bool on)
    {
        switch (kind)
        {
            case SpotKind.PlayerSync: PlayerSyncNames = on; break;
            case SpotKind.Lightless: LightlessNames = on; break;
            case SpotKind.Snowcloak: SnowcloakNames = on; break;
            case SpotKind.Laci: LaciNames = on; break;
            case SpotKind.OtherSync: OtherSyncNames = on; break;
        }
    }

    public Vector4 Color(SpotKind kind)
        => kind switch
        {
            SpotKind.PlayerSync => PlayerSyncColor,
            SpotKind.Lightless => LightlessColor,
            SpotKind.Snowcloak => SnowcloakColor,
            SpotKind.Laci => LaciColor,
            SpotKind.OtherSync => OtherSyncColor,
            SpotKind.Player => PlayerColor,
            _ => NpcColor
        };

    public void SetColor(SpotKind kind, Vector4 color)
    {
        switch (kind)
        {
            case SpotKind.PlayerSync: PlayerSyncColor = color; break;
            case SpotKind.Lightless: LightlessColor = color; break;
            case SpotKind.Snowcloak: SnowcloakColor = color; break;
            case SpotKind.Laci: LaciColor = color; break;
            case SpotKind.OtherSync: OtherSyncColor = color; break;
            case SpotKind.Player: PlayerColor = color; break;
            default: NpcColor = color; break;
        }
    }

    public static Vector4 DefaultColor(SpotKind kind)
        => kind switch
        {
            SpotKind.PlayerSync => new Vector4(0.47f, 0.84f, 0.76f, 1f),
            SpotKind.Lightless => new Vector4(0.68f, 0.54f, 0.96f, 1f),
            SpotKind.Snowcloak => new Vector4(0.43f, 0.69f, 1f, 1f),
            SpotKind.Laci => new Vector4(0.96f, 0.52f, 0.71f, 1f),
            SpotKind.OtherSync => new Vector4(0.95f, 0.72f, 0.29f, 1f),
            SpotKind.Player => new Vector4(0.93f, 0.93f, 0.95f, 1f),
            _ => new Vector4(0.59f, 0.59f, 0.65f, 1f)
        };

    /// <summary>Your own messages can set off the sound of a chat word too.</summary>
    public bool PingOwnMessages { get; set; }

    /// <summary>A chat word that is in a message more than once plays each time.</summary>
    public bool PingEveryMatch { get; set; }

    /// <summary>None of the <see cref="EasterEggs"/>.</summary>
    public bool DisableEasterEggs { get; set; }

    public override string ToString() => $"players {ShowPlayers}, NPCs {ShowNpcs}, sorted by {Sort} ({HiddenSorts.Count} hidden, number {ShowSortNumber}), clicks {Click}/{RightClick}/{ShiftClick}/{ShiftRightClick}, auto-paused by {PausedSort} (reversed {PausedReversed}), worlds {ShowWorld}, sync buttons {ShowSyncButtons}, sync plugins at the top {ShowSyncBar} and {ExtraSyncs.Count} others, who is there twice {(PauseDoubles ? $"only in {KeepSync}" : "left alone")} ({DoublePaused.Count} paused), warnings {ShowWarnings}, profiles hidden {HideProfiles}, opened ones marked {MarkOpenedProfiles} for {OpenedProfileDays} days ({OpenedProfiles.Count} known), who targets me {TrackTargeting}, apart {TargetsApart}, sound {(TargetSound ? TargetSoundNumber : "off")} again after {TargetSoundAgain} s, " +
           FormattableString.Invariant($"fixed width {FixedWidth}, small buttons {SmallButtons}, dot {(TargetDot ? FormattableString.Invariant($"size {TargetDotSize:0.#}, height {TargetDotHeight:0.0#}, color {TargetDotColor:0.00}, edge {TargetDotEdge}") : "off")}, background {Opacity:0.00} and {TargetsOpacity:0.00}, fades {FadeOut} to {FadedOpacity:0.00} and {TargetsFadeOut} to {TargetsFadedOpacity:0.00}, colors {Background:0.00} and {TargetsBackground:0.00}, buttons {ButtonColor:0.00}, eye in the bar {BarEye}, symbol {BarSymbol:X4}, like the bar {BarEyeLikeBar}, names in the game: PlayerSync {PlayerSyncNames}, Lightless {LightlessNames}, Snowcloak {SnowcloakNames}, Laci {LaciNames}, other {OtherSyncNames}, not friends {NamesKeepFriends}, not party {NamesKeepParty}, tags {NamesColorTag}, titles {NamesColorTitle}, player search {Watched.Count} names and {WatchedFolders.Count} folders, color {WatchedColor:0.00}, in the game {WatchedNames}, maps {WatchedMaps}, sound {(WatchedSound ? WatchedSoundNumber : "off")}, chat words {Words.Count} (whole {WordsWhole}, glow {WordsGlow}, in {ChatPlaces.Text(WordsNotIn)}, in bubbles {WordsInBubbles}, own messages {PingOwnMessages}, every match {PingEveryMatch}), own sounds {OwnSounds.Count}, folders silenced {WatchedFolders.FindAll(f => f.Silent).Count}, easter eggs {!DisableEasterEggs}");
}
