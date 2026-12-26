using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace Spotter;

/// <summary>Which sync plugin the players around you are paired through.</summary>
public sealed class SyncSources : IPairSwitch
{
    private readonly (SpotKind Kind, ICallGateSubscriber<List<nint>> Handled)[] _plugins;
    private readonly ICallGateSubscriber<Dictionary<Guid, string>> _collections;
    private readonly ICallGateSubscriber<int, (bool Valid, bool Individual, (Guid Id, string Name) Effective)> _collectionOf;
    private readonly SyncPairs[] _insides;

    private readonly Dictionary<nint, SpotKind> _paired = new();
    private readonly Dictionary<nint, SyncedPair> _pairs = new();

    /// <summary>The same for each plugin, also who is paired in another one too.</summary>
    private readonly Dictionary<(SpotKind Plugin, nint Address), SyncedPair> _each = new();

    /// <summary>Everyone each plugin has, also who is paired in another one too.</summary>
    private readonly HashSet<(SpotKind Plugin, nint Address)> _handled = [];

    /// <summary>The id in each plugin of everyone seen, by name and world: a paused pair has no character anymore.</summary>
    private readonly Dictionary<(SpotKind Plugin, string Person), string> _seen = new();

    /// <summary>
    /// The same for everyone who was online since Spotter started, by the plugin's mark of their character. With that also
    /// somebody is recognized who was paused right when they came near.
    /// </summary>
    private readonly Dictionary<(SpotKind Plugin, string Mark), string> _characters = new();
    private long _nextCharacters;

    /// <summary>The mark of everyone around, by the number of their character: working it out takes a moment.</summary>
    private readonly Dictionary<ulong, string> _marks = new();
    private HashSet<Guid> _ownCollections = [];
    private long _nextCollections;

    /// <summary>
    /// The Penumbra collection of someone who wears synced files, else null, by their id in the game, and until when that
    /// counts. Penumbra has to be asked for each person, and most of a crowded town is in no sync plugin at all.
    /// </summary>
    private readonly Dictionary<ulong, (string? Outfit, long Until)> _wears = new();

    private const long CollectionsEveryMs = 5000;
    private const long WearsForMs = 2000;
    private const int TooManyWears = 1000;
    private const long CharactersEveryMs = 2000;
    private const int TooManyMarks = 2000;

    public SyncSources(IDalamudPluginInterface plugin, SyncPairs[] insides)
    {
        // Also in the order below.
        _insides = insides;
        // In the order that decides when someone is paired in more than one.
        _plugins =
        [
            (SpotKind.PlayerSync, plugin.GetIpcSubscriber<List<nint>>("PlayerSync.GetHandledAddresses")),
            (SpotKind.Lightless, plugin.GetIpcSubscriber<List<nint>>("LightlessSync.GetHandledAddresses")),
            (SpotKind.Snowcloak, plugin.GetIpcSubscriber<List<nint>>("Snowcloak.GetHandledAddresses")),
            (SpotKind.Laci, plugin.GetIpcSubscriber<List<nint>>("LaciSynchroni.GetHandledAddresses"))
        ];
        _collections = plugin.GetIpcSubscriber<Dictionary<Guid, string>>("Penumbra.GetCollections.V5");
        _collectionOf = plugin.GetIpcSubscriber<int, (bool Valid, bool Individual, (Guid Id, string Name) Effective)>("Penumbra.GetCollectionForObject.V5");
    }

    /// <summary>Asks every sync plugin again. Once per scan, before <see cref="Of"/>.</summary>
    public void Refresh()
    {
        _each.Clear();
        _paired.Clear();
        _pairs.Clear();
        _handled.Clear();
        var now = Environment.TickCount64;
        var characters = now >= _nextCharacters;
        if (characters)
            _nextCharacters = now + CharactersEveryMs;
        foreach (var (kind, handled) in _plugins)
        {
            foreach (var inside in _insides)
            {
                if (inside.Kind != kind)
                    continue;

                foreach (var (address, pair) in inside.Visible())
                {
                    _paired.TryAdd(address, kind);
                    _pairs.TryAdd(address, pair);
                    _each[(kind, address)] = pair;
                    if (!pair.Paused)
                        _handled.Add((kind, address));
                }

                if (characters)
                    inside.AddCharacters(_characters);
            }

            try
            {
                if (!handled.HasFunction)
                    continue;

                foreach (var address in handled.InvokeFunc())
                {
                    if (address == nint.Zero)
                        continue;

                    _paired.TryAdd(address, kind);
                    _handled.Add((kind, address));
                }
            }
            catch (Exception)
            {
                // Not loaded, or still loading: it has no pairs then.
            }
        }

        if (now < _nextCollections)
            return;

        _nextCollections = now + CollectionsEveryMs;
        try
        {
            _ownCollections = _collections.InvokeFunc().Keys.ToHashSet();
        }
        catch (Exception)
        {
            _ownCollections = [];
        }
    }

    /// <summary>Keeps nothing of the other plugins until the next <see cref="Refresh"/>.</summary>
    public void Forget()
    {
        _each.Clear();
        _paired.Clear();
        _pairs.Clear();
        _handled.Clear();
        _wears.Clear();
        _nextCollections = 0;
        foreach (var inside in _insides)
            inside.Forget();
    }

    /// <summary>Somebody who was seen in an earlier session, or they could not be recognized while they are paused.</summary>
    public void Remember(SpotKind plugin, string person, string uid) => _seen.TryAdd((plugin, person), uid);

    public bool? IsPaused(SpotKind plugin, string uid) => Array.Find(_insides, i => i.Kind == plugin)?.IsPaused(uid);

    public bool SetPaused(SpotKind plugin, string uid, bool paused) => Array.Find(_insides, i => i.Kind == plugin)?.SetPaused(uid, paused) == true;

    public bool StaysHidden(SpotKind plugin, string uid) => Array.Find(_insides, i => i.Kind == plugin)?.StaysHidden(uid) == true;

    public bool? IsOn(SpotKind plugin) => Array.Find(_insides, i => i.Kind == plugin)?.IsOn();

    public bool IsOffline(SpotKind plugin, string uid) => Array.Find(_insides, i => i.Kind == plugin)?.IsOffline(uid) == true;

    public void Dress(SyncedPair pair) => Array.Find(_insides, i => i.Kind == pair.Plugin)?.Dress(pair);

    /// <summary>Paired in this plugin, whatever others they are paired in.</summary>
    public bool Has(SpotKind plugin, nint address) => _handled.Contains((plugin, address));

    /// <summary>What both PlayerSync and Lightless have of them.</summary>
    /// <param name="me">Your own character: whose mark comes first in the alphabet is the same for both of you.</param>
    public BothPairs Both(string person, nint address, nint me)
        => new(person, string.CompareOrdinal(MarkOf(me), MarkOf(address)) < 0, _each.GetValueOrDefault((SpotKind.PlayerSync, address)),
            _each.GetValueOrDefault((SpotKind.Lightless, address)));

    public SpotKind Of(nint address, int objectIndex, ulong id)
    {
        if (_paired.TryGetValue(address, out var kind))
            return kind;

        return SyncedOutfit(objectIndex, id) is { } outfit ? MadeBy(outfit, address) : SpotKind.Player;
    }

    /// <summary>
    /// A pair that is gone from the list of its plugin while a zone changes keeps the outfit, so they are still shown as
    /// that plugin's.
    /// </summary>
    private SpotKind MadeBy(string outfit, nint address)
    {
        var mark = _characters.Count == 0 ? string.Empty : MarkOf(address);
        foreach (var inside in _insides)
            if (_characters.TryGetValue((inside.Kind, mark), out var uid) && SyncPairs.IsOutfitOf(outfit, uid))
                return inside.Kind;
        return SpotKind.OtherSync;
    }

    /// <summary>Adds which plugin someone is paired through and what is known about that.</summary>
    public SpotEntry Describe(SpotEntry person, nint address, int objectIndex)
    {
        var kind = Of(address, objectIndex, person.Id);
        if (_pairs.TryGetValue(address, out var pair))
        {
            if (pair.Uid.Length > 0)
                _seen[(pair.Plugin, person.Key)] = pair.Uid;
        }
        else
        {
            pair = PausedPair(person.Key, address);
            // Still in the list as a pair, or there would be no way to let them play again.
            if (pair != null && kind == SpotKind.Player)
                kind = pair.Plugin;
        }

        return person with { Kind = kind, Sync = pair };
    }

    private SyncedPair? PausedPair(string person, nint address)
    {
        var mark = _characters.Count == 0 ? string.Empty : MarkOf(address);
        foreach (var inside in _insides)
        {
            // The mark first, since it cannot belong to anybody else.
            if ((_characters.TryGetValue((inside.Kind, mark), out var uid) || _seen.TryGetValue((inside.Kind, person), out uid)) &&
                inside.Paused(uid) is { } pair)
                return pair;
        }

        return null;
    }

    private unsafe string MarkOf(nint address)
    {
        var contentId = ((Character*)address)->ContentId;
        if (contentId == 0)
            return string.Empty;

        if (_marks.TryGetValue(contentId, out var known))
            return known;

        if (_marks.Count > TooManyMarks)
            _marks.Clear();
        return _marks[contentId] = SyncPairs.MarkOf(contentId);
    }

    /// <summary>
    /// Sync plugins dress people through a temporary Penumbra collection, and those are not in Penumbra's own list.
    /// </summary>
    /// <returns>The name of that collection, or null when they wear none.</returns>
    private string? SyncedOutfit(int objectIndex, ulong id)
    {
        if (_ownCollections.Count == 0)
            return null;

        var now = Environment.TickCount64;
        if (_wears.TryGetValue(id, out var known) && now < known.Until)
            return known.Outfit;

        if (_wears.Count > TooManyWears)
            _wears.Clear();

        // Not for everyone in the same moment, or that one would take long.
        var outfit = AskPenumbra(objectIndex);
        _wears[id] = (outfit, now + WearsForMs + (long)(id % 8) * 250);
        return outfit;
    }

    private string? AskPenumbra(int objectIndex)
    {
        try
        {
            var (valid, _, collection) = _collectionOf.InvokeFunc(objectIndex);
            return valid && collection.Id != Guid.Empty && !_ownCollections.Contains(collection.Id) ? collection.Name ?? string.Empty : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
