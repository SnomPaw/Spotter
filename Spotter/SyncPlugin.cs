using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>Whether a sync plugin is connected to its server.</summary>
public enum SyncState
{
    /// <summary>It could not be read.</summary>
    Unknown,
    Off,

    /// <summary>On the way to one of the others.</summary>
    Busy,
    On
}

/// <summary>One of the sync plugins Spotter knows, for its button at the top.</summary>
/// <param name="InternalName">Of its dll, for finding it.</param>
/// <param name="Name">A short one, since there is not much room.</param>
/// <param name="Symbol">What it has in the server info bar: a letter of the game's font.</param>
/// <param name="Command">Opens its window. With "toggle on" and "toggle off" behind it, all of them connect and disconnect.</param>
/// <param name="Connection">The type that knows whether it is connected.</param>
public sealed record SyncPlugin(SpotKind Kind, string InternalName, string Name, string Symbol, string Command, string Connection)
{
    public static readonly SyncPlugin[] All =
    [
        // Not /sync: that belongs to whoever is loaded first.
        new(SpotKind.PlayerSync, "MareSempiterne", "PlayerSync", "\uE044", "/psync", "MareSynchronos.WebAPI.ApiController"),
        new(SpotKind.Lightless, "LightlessSync", "Lightless", "\uE044", "/light", "LightlessSync.WebAPI.ApiController"),
        new(SpotKind.Snowcloak, "Snowcloak", "Snowcloak", "\uE05D", "/snow", "Snowcloak.WebAPI.ApiController"),
        new(SpotKind.Laci, "LaciSynchroni", "Laci", "\uE044", "/laci", "LaciSynchroni.WebAPI.ApiController")
    ];

    /// <summary>What a plugin's connection says about itself.</summary>
    /// <param name="word">In its own words, for example "Unauthorized".</param>
    public static SyncState StateOf(object connection, out string word)
    {
        // Laci has more than one server.
        if (PluginInsides.Read(connection, "AnyServerConnected") is bool any)
        {
            word = any ? "Connected"
                : PluginInsides.Read(connection, "AnyServerConnecting") is true ? "Connecting"
                : PluginInsides.Read(connection, "AnyServerDisconnecting") is true ? "Disconnecting"
                : "Disconnected";
            return StateOf(word);
        }

        word = PluginInsides.Read(connection, "ServerState")?.ToString() ?? string.Empty;
        return StateOf(word);
    }

    private static SyncState StateOf(string word)
        => word switch
        {
            "" => SyncState.Unknown,
            "Connected" => SyncState.On,
            "Connecting" or "Reconnecting" or "Disconnecting" or "Discovering" or "WaitingForDatabase" or "WaitingForCache" or
                "Degraded" or "Resuming" => SyncState.Busy,
            _ => SyncState.Off
        };

    /// <summary>What a click sends, or null while it is disconnecting: none of them can be stopped at that.</summary>
    public string? Toggle(SyncState state, string word)
        => word == "Disconnecting" ? null : state switch
        {
            SyncState.Off => $"{Command} toggle on",
            SyncState.Unknown => $"{Command} toggle",
            _ => $"{Command} toggle off"
        };
}

/// <summary>Another plugin that shows its pairs in the server info bar, added in the options.</summary>
public sealed class ExtraSync
{
    /// <summary>Of its entry in the bar.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>What a click sends, or nothing: then it does what a click in the bar does.</summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>With the slash that was forgotten, or null when there is none.</summary>
    public static string? Clean(string command)
        => command.Trim() is not { Length: > 0 } typed ? null : typed[0] == '/' ? typed : $"/{typed}";

    /// <summary>
    /// The command that probably connects and disconnects a plugin, or nothing: most come from the same source and explain
    /// their "toggle" in the help of their command.
    /// </summary>
    public static string Guess(string title, IEnumerable<(string Command, string Help)> commands)
    {
        var name = title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (name == null)
            return string.Empty;

        foreach (var (command, help) in commands)
            if (help.Contains($"{command} toggle", StringComparison.OrdinalIgnoreCase) && help.Contains(name, StringComparison.OrdinalIgnoreCase))
                return $"{command} toggle";
        return string.Empty;
    }
}
