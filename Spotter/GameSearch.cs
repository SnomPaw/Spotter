using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using TerritoryType = Lumina.Excel.Sheets.TerritoryType;
using World = Lumina.Excel.Sheets.World;

namespace Spotter;

/// <summary>
/// The game's player search: asked with its own text command, as if it was typed into the chat, and its results are only
/// read. Both only in the game's own thread.
/// </summary>
public sealed unsafe class GameSearch(IDataManager data, IGameGui gui, Action<string> log) : IGameSearch
{
    /// <summary>The game's window with the tabs for the party, friends, the blacklist and the player search.</summary>
    private const string WindowName = "Social";

    private readonly Dictionary<uint, string> _worlds = new();
    private readonly Dictionary<uint, string> _maps = new();

    /// <summary>Whether that window was open before the first of these searches, or null when there was none.</summary>
    private bool? _wasOpen;

    public bool Send(string command)
    {
        var ui = UIModule.Instance();
        if (ui == null)
            return false;

        var text = Utf8String.FromString(command);
        if (text == null)
            return false;

        _wasOpen ??= WindowOpen;
        ui->ProcessChatBoxEntry(text);
        text->Dtor(true);
        return true;
    }

    public IReadOnlyList<SearchResult> Results()
    {
        var module = InfoModule.Instance();
        var search = module == null ? null : module->GetInfoProxyById(InfoProxyId.PlayerSearch);
        if (search == null)
            return [];

        var list = (InfoProxyCommonList*)search;
        var count = Math.Min(search->EntryCount, PlayerChecks.Most);
        if (list->CharData == null || count == 0)
            return [];

        var results = new List<SearchResult>();
        for (var i = 0; i < count; i++)
        {
            var person = list->CharData + i;
            results.Add(new SearchResult(person->ContentId, person->NameString, WorldName(person->HomeWorld), MapName(person->Location)));
        }

        return results;
    }

    public void Done(bool close)
    {
        var wasOpen = _wasOpen == true;
        _wasOpen = null;
        if (!close || wasOpen)
            return;

        if (WindowOpen)
            CloseWindow();
        else
            log("The game's window of the player search was not there to be closed.");
    }

    public bool WindowOpen => gui.GetAddonByName(WindowName).IsVisible;

    /// <summary>Like its own X.</summary>
    public void CloseWindow()
    {
        var window = gui.GetAddonByName(WindowName);
        if (window.IsVisible)
            ((AtkUnitBase*)window.Address)->Close(true);
    }

    /// <summary>What the game calls a zone, or empty.</summary>
    public string MapName(uint id)
    {
        if (!_maps.TryGetValue(id, out var name))
            _maps[id] = name = id != 0 && data.GetExcelSheet<TerritoryType>().TryGetRow(id, out var zone)
                ? zone.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty
                : string.Empty;
        return name;
    }

    private string WorldName(uint id)
    {
        if (!_worlds.TryGetValue(id, out var name))
            _worlds[id] = name = data.GetExcelSheet<World>().TryGetRow(id, out var world) ? world.Name.ExtractText() : string.Empty;
        return name;
    }
}
