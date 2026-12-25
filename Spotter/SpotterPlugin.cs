using System;
using System.Diagnostics;
using System.Linq;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Spotter;

public sealed class SpotterPlugin : IDalamudPlugin
{
    private const string CommandName = "/spotter";

    /// <summary>Dalamud looks a command up as it is typed, so the one with a capital needs an entry of its own.</summary>
    private const string CommandNameCapital = "/Spotter";

    /// <summary>
    /// For the player search. It cannot be /search: that is the game's own, which <see cref="GameSearch"/> needs, and Dalamud
    /// would keep it from the game.
    /// </summary>
    private const string CommandNameSearch = "/psearch";

    /// <summary>What Spotter works with; an update of one of these can break a part of it, so the log says which are there.</summary>
    private static readonly string[] WorksWith = ["MareSempiterne", "LightlessSync", "Snowcloak", "LaciSynchroni", "Penumbra"];

    private readonly IDalamudPluginInterface _plugin;
    private readonly ICommandManager _commands;
    private readonly IChatGui _chat;
    private readonly SpotLog _log;
    private readonly WindowSystem _windows = new("Spotter");
    private readonly SpotterWindow _spotter;
    private readonly ChatWatch _words;
    private readonly ChatBubbles _bubbles;

    public SpotterPlugin(IDalamudPluginInterface plugin, ICommandManager commands, IObjectTable objects, ITargetManager targets,
        IClientState client, IFramework framework, IDtrBar serverBar, IGameGui gui, INamePlateGui namePlates, IDataManager data, IChatGui chat, IGameInteropProvider interop, IPluginLog dalamudLog)
    {
        _plugin = plugin;
        _commands = commands;
        _chat = chat;
        _log = new SpotLog(plugin.GetPluginConfigDirectory(), dalamudLog);

        var settings = LoadSettings();
        _log.Add($"Spotter {GetType().Assembly.GetName().Version} started, with " +
                 string.Join(", ", plugin.InstalledPlugins.Where(p => p.IsLoaded && WorksWith.Contains(p.InternalName))
                     .Select(p => $"{p.Name} {p.Version}").DefaultIfEmpty("no sync plugin or Penumbra")) + ".");
        _log.Add($"Settings: {settings}");

        var watch = new SettingsWatch(settings, _log.Add);
        _spotter = new SpotterWindow(new SpotterHost(plugin, objects, targets, client, framework, serverBar, gui, namePlates, data, commands, new LoginWatch(client, objects), settings,
            () =>
            {
                plugin.SavePluginConfig(settings);
                watch.Saved();
            }, _log.Add));
        _windows.AddWindow(_spotter);
        _windows.AddWindow(_spotter.Targets);
        _windows.AddWindow(_spotter.Options);
        _windows.AddWindow(_spotter.Paused);
        _windows.AddWindow(_spotter.Search);
        _windows.AddWindow(_spotter.Words);
        _windows.AddWindow(_spotter.Dot);
        _words = new ChatWatch(chat, objects, settings, _log.Add);
        _bubbles = new ChatBubbles(interop, settings, _log.Add);

        commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens Spotter: see who is around you, point an arrow at them, and see who targets you.\n" +
                          "/spotter target (or ptom): the small window with who targeted you\n" +
                          "/spotter paused: who around you was auto-paused by a sync plugin\n" +
                          "/spotter search: names to look for, with a sound when one of them comes near\n" +
                          "/spotter chat: words to notice in the chat, with a color and a sound\n" +
                          "/spotter dot: the dot in the world on who targets you\n" +
                          "/spotter options: the options\n" +
                          "/spotter log: the log file, for when something does not work"
        });
        commands.AddHandler(CommandNameCapital, new CommandInfo(OnCommand) { ShowInHelp = false });
        commands.AddHandler(CommandNameSearch, new CommandInfo((_, _) => _spotter.Command("search")) { HelpMessage = "Opens Spotter's player search." });

        plugin.UiBuilder.DisableGposeUiHide = true;
        plugin.UiBuilder.Draw += _windows.Draw;
        plugin.UiBuilder.OpenMainUi += _spotter.Finder.Find;
        plugin.UiBuilder.OpenConfigUi += _spotter.Options.Finder.Find;
    }

    public void Dispose()
    {
        _plugin.UiBuilder.Draw -= _windows.Draw;
        _plugin.UiBuilder.OpenMainUi -= _spotter.Finder.Find;
        _plugin.UiBuilder.OpenConfigUi -= _spotter.Options.Finder.Find;
        _commands.RemoveHandler(CommandName);
        _commands.RemoveHandler(CommandNameCapital);
        _commands.RemoveHandler(CommandNameSearch);
        _windows.RemoveAllWindows();
        _bubbles.Dispose();
        _words.Dispose();
        _spotter.Dispose();
        _log.Dispose();
    }

    private void OnCommand(string command, string words)
    {
        if (words.Trim().Equals("log", StringComparison.OrdinalIgnoreCase))
            ShowLog();
        else
            _spotter.Command(words);
    }

    private void ShowLog()
    {
        _spotter.LogHowItIs();
        if (_log.File is not { } file)
        {
            _chat.PrintError("There is no log file, see /xllog.", "Spotter");
            return;
        }

        _chat.Print($"The log: {file}", "Spotter");
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Add($"The folder of the log could not be opened: {ex.Message}");
        }
    }

    private SpotterSettings LoadSettings()
    {
        try
        {
            var settings = _plugin.GetPluginConfig() as SpotterSettings ?? new SpotterSettings();
            settings.Upgrade();
            return settings;
        }
        catch (Exception ex)
        {
            _log.Add($"The settings could not be read, so everything is as it was at first: {ex.Message}");
            return new SpotterSettings();
        }
    }
}
