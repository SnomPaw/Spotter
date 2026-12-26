using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace Spotter;

/// <summary>
/// The sync plugins that are loaded, at the top of Spotter: each with how many of its pairs are around you, and a click
/// connects or disconnects it. That goes through the plugins' own chat commands.
/// </summary>
/// <param name="changes">For the log.</param>
/// <param name="around">How many pairs of a plugin are around you.</param>
public sealed class SyncBar(SpotterHost host, SpotChanges changes, Func<SpotKind, int> around)
{
    private const long FindEveryMs = 2000;
    private const long ReadEveryMs = 250;
    private const long OthersStayMs = 15000;

    /// <summary>What the plugins have in the server info bar while they are not connected: a cross.</summary>
    private const string Cross = "\uE04C";

    private static readonly Vector4 OffColor = new(0.78f, 0.36f, 0.36f, 1f);

    private readonly List<Link> _links = [];
    private readonly List<Item> _items = [];
    private long _nextFind;
    private long _nextRead;
    private long _othersUntil;

    /// <summary>One of the plugins Spotter knows. What it has of the plugin does not keep that from being unloaded.</summary>
    private sealed class Link(SyncPlugin plugin)
    {
        public SyncPlugin Plugin => plugin;
        public WeakReference<object>? Connection;
        public SyncState State;
        public string Word = string.Empty;
    }

    /// <param name="Name">Left out when there is no room for it.</param>
    private readonly record struct Item(string Id, string Symbol, string Name, string Number, Vector4 Color, string Tip, Action? Click, Action? RightClick)
    {
        public string Long => string.Join(' ', new[] { Symbol, Name, Number }.Where(p => p.Length > 0));
        public string Short => string.Join(' ', new[] { Symbol, Number }.Where(p => p.Length > 0));
    }

    /// <summary>There is something to show. Only after <see cref="Prepare"/>.</summary>
    public bool Any => _items.Count > 0;

    /// <summary>How much room <see cref="DrawShort"/> needs.</summary>
    public float ShortWidth => _items.Sum(i => WidthOf(i.Short)) + Gap * (_items.Count - 1);

    private static float Gap => MathF.Round(4f * ImGuiHelpers.GlobalScale);

    private static float WidthOf(string text) => MathF.Ceiling(ImGui.CalcTextSize(text).X + 10f * ImGuiHelpers.GlobalScale);

    /// <summary>Once per frame, before anything else.</summary>
    public void Prepare()
    {
        _items.Clear();
        if (!host.Settings.ShowSyncBar)
            return;

        Look();
        _items.AddRange(_links.Select(Known));
        if (Others() is { } others)
            _items.Add(others);
        _items.AddRange(host.Settings.ExtraSyncs.Select(Extra).OfType<Item>());
    }

    /// <summary>Only the symbols and numbers, for a line with other things in it. The names show with the mouse on them.</summary>
    /// <param name="edge">The game shows through behind it.</param>
    public void DrawShort(bool edge)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, Gap);
            DrawItem(_items[i], _items[i].Short, new Vector2(WidthOf(_items[i].Short), ImGui.GetFrameHeight()), edge);
        }
    }

    /// <summary>In a line of their own, with their names if there is room.</summary>
    public void DrawWide(bool edge)
    {
        var width = MathF.Floor((ImGui.GetContentRegionAvail().X - Gap * (_items.Count - 1)) / _items.Count);
        var names = _items.TrueForAll(i => WidthOf(i.Long) <= width);
        for (var i = 0; i < _items.Count; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, Gap);
            DrawItem(_items[i], names ? _items[i].Long : _items[i].Short, new Vector2(Math.Max(1f, width), ImGui.GetFrameHeight()), edge);
        }
    }

    private static void DrawItem(Item item, string text, Vector2 size, bool edge)
    {
        bool clicked;
        using (ImRaii.PushColor(ImGuiCol.Button, SpotDraw.NoBox))
            clicked = ImGui.Button($"###sync{item.Id}", size);
        var rightClicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(item.Tip);
            // There is a box behind it then, and the edge would show on that as a black line.
            edge = false;
        }

        text = SpotDraw.Fit(text, size.X);
        SpotDraw.Text(ImGui.GetItemRectMin() + (size - ImGui.CalcTextSize(text)) / 2f, item.Color, text, edge);
        if (clicked)
            item.Click?.Invoke();
        else if (rightClicked)
            item.RightClick?.Invoke();
    }

    private Item Known(Link link)
    {
        var plugin = link.Plugin;
        var count = around(plugin.Kind);
        var state = link.State;
        var tip = $"{SpotKinds.Label(plugin.Kind)}: " + state switch
        {
            SyncState.On => "connected\n" + (count == 1 ? "1 pair around you" : $"{count} pairs around you"),
            SyncState.Busy => $"{link.Word.ToLowerInvariant()}...",
            SyncState.Off => link.Word is "Disconnected" or "Offline" ? "not connected" : $"not connected ({link.Word})",
            _ => "it does not say whether it is connected"
        };
        var command = plugin.Toggle(state, link.Word);
        tip += "\n\n" + (command == null ? string.Empty : state switch
        {
            SyncState.Off => "Click to connect\n",
            SyncState.Unknown => "Click to connect or disconnect\n",
            _ => "Click to disconnect\n"
        }) + "Right-click to open its window";
        return new Item(plugin.InternalName, plugin.Symbol, plugin.Name, state switch
            {
                SyncState.On => count.ToString(),
                SyncState.Busy => "...",
                SyncState.Off => Cross,
                _ => "?"
            }, state switch
            {
                SyncState.On => host.Settings.Color(plugin.Kind) with { W = 1f },
                SyncState.Busy => SpotDraw.Warning,
                SyncState.Off => OffColor,
                _ => SpotDraw.StyleColor(ImGuiCol.Text)
            }, tip, command == null ? null : () => Send(command, SpotKinds.Label(plugin.Kind)), () => Send(plugin.Command, SpotKinds.Label(plugin.Kind)));
    }

    /// <summary>
    /// Whoever wears synced files from a plugin that Spotter does not know. There is nothing to connect, so it only counts
    /// them. Null when there was nobody for a while: gone at once, everything next to it would jump each time.
    /// </summary>
    private Item? Others()
    {
        var count = around(SpotKind.OtherSync);
        var now = Environment.TickCount64;
        if (count > 0)
            _othersUntil = now + OthersStayMs;
        if (now >= _othersUntil)
            return null;

        return new Item("others", "\uE044", "Other", count.ToString(), host.Settings.Color(SpotKind.OtherSync) with { W = 1f },
            $"{SpotKinds.Label(SpotKind.OtherSync)}\n" + (count == 1 ? "1 person around you" : $"{count} people around you") +
            "\n\nSpotter does not know which one it is,\nso it cannot be connected or disconnected here.", null, null);
    }

    /// <summary>As it is in the server info bar. Null while it is not there.</summary>
    private Item? Extra(ExtraSync extra)
    {
        if (host.ServerBar.Entries.FirstOrDefault(e => e.Title == extra.Title) is not { Shown: true } entry)
            return null;

        var text = entry.Text?.TextValue.Trim() ?? string.Empty;
        var command = ExtraSync.Clean(extra.Command);
        var says = entry.Tooltip?.TextValue.Trim() ?? string.Empty;
        var tip = (says.StartsWith(extra.Title, StringComparison.OrdinalIgnoreCase) ? says : $"{extra.Title}\n{says}".TrimEnd()) + "\n\n" +
                  (command == null ? "Click to open it" : $"Click for {command}\nRight-click to open it");
        Action open = () => ClickInBar(extra.Title);
        return new Item(extra.Title, string.Empty, extra.Title, text.Length > 0 ? text : "?",
            text.Contains(Cross, StringComparison.Ordinal) ? OffColor : SpotDraw.StyleColor(ImGuiCol.Text), tip,
            command == null ? open : () => Send(command, "Another plugin"), open);
    }

    private void Send(string command, string who)
    {
        _nextRead = 0;
        try
        {
            // Only commands of plugins are found like this, so nothing can end up in the chat.
            var known = host.Commands.ProcessCommand(command);
            // What was typed in the options is nobody else's business.
            var what = who == "Another plugin" ? "its command" : command;
            host.Log(known ? $"{who}: sent {what}." : $"{who}: {what} is no command of a plugin that is loaded.");
        }
        catch (Exception ex)
        {
            host.Log($"{who}: its command failed: {ex.Message}");
        }
    }

    private void ClickInBar(string title)
    {
        try
        {
            host.ServerBar.Entries.FirstOrDefault(e => e.Title == title)?.OnClick?.Invoke(new DtrInteractionEvent { ClickType = MouseClickType.Left });
        }
        catch (Exception ex)
        {
            host.Log($"Another plugin did not take the click on its entry in the server info bar: {ex.Message}");
        }
    }

    private void Look()
    {
        var now = Environment.TickCount64;
        if (now >= _nextFind)
        {
            _nextFind = now + FindEveryMs;
            // Only those that are done loading, or looking inside could start something in them too early.
            var loaded = host.Plugin.InstalledPlugins.Where(p => p.IsLoaded).Select(p => p.InternalName).ToHashSet(StringComparer.Ordinal);
            _links.RemoveAll(l => !loaded.Contains(l.Plugin.InternalName));
            for (var i = 0; i < SyncPlugin.All.Length; i++)
            {
                var plugin = SyncPlugin.All[i];
                if (!loaded.Contains(plugin.InternalName))
                    continue;

                var link = _links.Find(l => l.Plugin == plugin);
                if (link == null)
                {
                    link = new Link(plugin);
                    _links.Add(link);
                }

                Connect(link);
            }

            _links.Sort((a, b) => a.Plugin.Kind.CompareTo(b.Plugin.Kind));
        }

        if (now < _nextRead)
            return;

        _nextRead = now + ReadEveryMs;
        foreach (var link in _links)
            Read(link);
    }

    private void Connect(Link link)
    {
        link.Connection = null;
        try
        {
            if (PluginInsides.Services(link.Plugin.InternalName, out var assembly) is { } services &&
                assembly?.GetType(link.Plugin.Connection) is { } type && services.GetService(type) is { } connection)
                link.Connection = new WeakReference<object>(connection);
        }
        catch (Exception ex)
        {
            changes.Now($"{SpotKinds.Label(link.Plugin.Kind)}'s connection", $"could not be found: {PluginInsides.Reason(ex)}");
        }
    }

    private void Read(Link link)
    {
        link.State = SyncState.Unknown;
        link.Word = string.Empty;
        try
        {
            if (link.Connection?.TryGetTarget(out var connection) == true)
                link.State = SyncPlugin.StateOf(connection, out link.Word);
            changes.Now($"{SpotKinds.Label(link.Plugin.Kind)}'s connection", link.State == SyncState.Unknown ? "unknown" : link.Word);
        }
        catch (Exception ex)
        {
            changes.Now($"{SpotKinds.Label(link.Plugin.Kind)}'s connection", $"could not be read: {PluginInsides.Reason(ex)}");
        }
    }
}
