using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>Where people talk. Saved as numbers, so new ones go at the end.</summary>
public enum ChatPlace
{
    Say,
    Yell,
    Shout,
    Tell,
    Party,
    Alliance,
    FreeCompany,
    Linkshell,
    CrossLinkshell,
    NoviceNetwork,
    PvpTeam,

    /// <summary>Those that are written with /em. The ones of the menu have names in them all the time.</summary>
    Emote
}

/// <summary>In which of them the chat words are looked for. Only those that are left out are saved, so a new one is on.</summary>
public static class ChatPlaces
{
    public static readonly ChatPlace[] All = Enum.GetValues<ChatPlace>();

    public static string Label(ChatPlace place)
        => place switch
        {
            ChatPlace.FreeCompany => "Free Company",
            ChatPlace.Linkshell => "Linkshells",
            ChatPlace.CrossLinkshell => "Cross-world linkshells",
            ChatPlace.NoviceNetwork => "Novice Network",
            ChatPlace.PvpTeam => "PvP team",
            ChatPlace.Emote => "Written emotes (/em)",
            ChatPlace.Tell => "Tells",
            _ => place.ToString()
        };

    public static void Set(List<ChatPlace> off, ChatPlace place, bool on)
    {
        off.RemoveAll(p => p == place);
        if (!on)
            off.Add(place);
    }

    public static void SetAll(List<ChatPlace> off, bool on)
    {
        off.Clear();
        if (!on)
            off.AddRange(All);
    }

    /// <summary>In one line, for example "Say, Party".</summary>
    public static string Text(IReadOnlyCollection<ChatPlace> off)
    {
        var on = All.Where(p => !off.Contains(p)).ToList();
        return on.Count == All.Length ? "everywhere" : on.Count == 0 ? "nowhere" : string.Join(", ", on.Select(Label));
    }
}
