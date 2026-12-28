using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace Spotter;

/// <summary>What Spotter works with.</summary>
/// <param name="Save">Writes the settings to the disk.</param>
/// <param name="Log">Takes one line of text.</param>
public sealed record SpotterHost(IDalamudPluginInterface Plugin, IObjectTable Objects, ITargetManager Targets, IClientState Client,
    IFramework Framework, IDtrBar ServerBar, IGameGui Gui, INamePlateGui NamePlates, IDataManager Data, ICommandManager Commands, LoginWatch Login, SpotterSettings Settings, Action Save, Action<string> Log);

/// <summary>
/// Lists who is around you. The eye in front of a name puts the game's focus arrow above that person: while the mouse is on
/// it, or until you click it again. Whoever targets you is at the top with a glow; who did before is in <see cref="Targets"/>.
/// </summary>
public sealed class SpotterWindow : Window, IDisposable
{
    private const long ScanEveryMs = 250;

    /// <summary>For the names in the game and who gets auto-paused, while the list does not read who is around.</summary>
    private const long LookEveryMs = 1000;

    /// <summary>After opening Spotter or changing the zone, until most people are there to be counted for the log.</summary>
    private const long CountAfterMs = 5000;

    /// <summary>As wide as PlayerSync's window, which cannot be made wider or narrower.</summary>
    private const float Width = 375f;

    private static readonly WindowSizeConstraints FixedWidth = new()
    {
        MinimumSize = new Vector2(Width, 150),
        MaximumSize = new Vector2(Width, 2000)
    };

    private static readonly WindowSizeConstraints AnyWidth = new()
    {
        MinimumSize = new Vector2(265, 150),
        MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
    };

    /// <summary>These slots of the object table hold copies of characters (GPose, previews), nobody who is really there.</summary>
    private const int FirstCopySlot = 200;
    private const int LastCopySlot = 248;

    private const ulong NoObject = 0xE0000000;

    private readonly SpotterHost _host;
    private readonly SpotList _list = new();
    private readonly TargetLog _targeting = new();
    private readonly TargetChime _chime = new();
    private readonly TargetGaps _targetGaps = new();

    /// <summary>
    /// For the player search. People at the edge of what the game shows come and go all the time, and those of a group show up
    /// one after the other within a few seconds.
    /// </summary>
    private readonly Arrivals _arrivals = new();
    private readonly PlayerChecks _checks;

    /// <summary>
    /// The names were just changed, or Spotter was loaded while you are in the game: whoever is here already did not come near
    /// because of that.
    /// </summary>
    private bool _alreadyHere;

    /// <summary>Everyone was read once, or you were not in the game yet: then whoever is there at the login did come near.</summary>
    private bool _started;
    private readonly SpotPointer _pointer;
    private readonly PlayerSyncPairs _playerSync;
    private readonly LightlessPairs _lightless;
    private readonly SyncSources _sources;
    private readonly SpotLook _look;
    private readonly SpotBarEye _barEye;
    private readonly TargetDots _dots;
    private readonly NamePainter _names;
    private readonly AutoPauses _autoPauses;
    private readonly SpotTimer _timer = new();
    private readonly SpotChanges _changes;
    private readonly SlappyPairs _slappy;
    private readonly DoublePairs _doubles;
    private readonly GameSearch _gameSearch;
    private readonly LastSeen _lastSeen = new();
    private readonly SyncBar _syncBar;

    /// <summary>How many pairs of each sync plugin are around. Who is paired in two counts for both.</summary>
    private Dictionary<SpotKind, int> _pairsAround = new();

    private static readonly string PermissionIcon = FontAwesomeIcon.ArrowCircleUp.ToIconString();
    private static readonly string EyeIcon = FontAwesomeIcon.Eye.ToIconString();
    private static readonly string PauseIcon = FontAwesomeIcon.Pause.ToIconString();
    private static readonly string WarningIcon = FontAwesomeIcon.ExclamationTriangle.ToIconString();
    private static readonly string ProfileIcon = FontAwesomeIcon.Portrait.ToIconString();

    /// <summary>Looks like the one of PlayerSync.</summary>
    private static readonly string ClearIcon = FontAwesomeIcon.Times.ToIconString();
    private static readonly string SearchIcon = FontAwesomeIcon.Search.ToIconString();
    private static readonly string SoundIcon = FontAwesomeIcon.VolumeOff.ToIconString();
    private static readonly string MutedIcon = FontAwesomeIcon.VolumeMute.ToIconString();
    private static readonly Dictionary<uint, string> Worlds = new();

    private string _search = string.Empty;
    private float _lineHeight;
    private bool _drawSyncButtons;
    private Vector2 _syncPadding;
    private bool _listHovered;
    private int _linesDrawn;

    /// <summary>How much room the sync plugin's buttons took the last time, by <see cref="SpotEntry.Key"/>.</summary>
    private readonly Dictionary<string, float> _buttonWidths = new(StringComparer.Ordinal);

    /// <summary>The speakers that were moved in the last frame.</summary>
    private readonly Dictionary<string, IconGap> _gaps = new(StringComparer.Ordinal);

    /// <summary>How far from the right end the buttons of the sync plugin begin, without its icons in front of them.</summary>
    private readonly Dictionary<string, float> _buttonsFrom = new(StringComparer.Ordinal);

    private long _nextScan;
    private long _nextWatch;
    private long _nextLook;

    /// <summary>When the people around are to be counted for the log, or 0.</summary>
    private long _countAt;
    private bool _windowsBack;
    private bool _inGame;

    /// <summary>Every player of the last scan, by <see cref="SpotEntry.Key"/>.</summary>
    private Dictionary<string, SpotEntry> _players = new(StringComparer.Ordinal);

    /// <summary>Who of them was auto-paused.</summary>
    private List<PausedPerson> _paused = [];

    /// <summary>Who of the player search is around.</summary>
    private Dictionary<WatchedPlayer, SpotEntry> _watched = new();

    /// <summary>Where the buttons at the bottom are in this frame, for dragging one over another.</summary>
    private readonly List<(SpotButton Button, float Left, float Right)> _buttonPlaces = [];
    private SpotButton? _heldButton;
    private Vector2 _buttonSize;

    /// <summary>The sorting is written without "By", because there is little room.</summary>
    private bool _shortSort;

    /// <summary>The button that is held was moved, so letting go of it is not a click.</summary>
    private bool _buttonMoved;

    /// <summary>Who targeted you, or null when it has to be put together again.</summary>
    private List<TargetVisit>? _history;
    private uint _territory;
    private string _lastFailure = string.Empty;

    public SpotterWindow(SpotterHost host) : base($"Spotter {typeof(SpotterWindow).Assembly.GetName().Version?.ToString(3)}".TrimEnd() + "###Spotter", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        _changes = new SpotChanges(host.Log);
        Finder = new WindowFinder(this, "Spotter", host.Login, host.Log);
        _pointer = new SpotPointer(new GameFocus(host.Targets, host.Objects));
        _playerSync = new PlayerSyncPairs(host.Log, AudibleSounds.Files);
        _lightless = new LightlessPairs(host.Log);
        _sources = new SyncSources(host.Plugin, [_playerSync, _lightless]);
        _slappy = new SlappyPairs(host.Log);
        _syncBar = new SyncBar(host, _changes, kind => _pairsAround.GetValueOrDefault(kind));
        _autoPauses = new AutoPauses(host.Settings, host.Save);
        _doubles = new DoublePairs(host.Settings, _sources, host.Save, host.Log);
        foreach (var known in _autoPauses.Known)
            _sources.Remember(known.Plugin, known.Person, known.Uid);
        _list.SetSort(host.Settings.Sort);
        _targeting.Restore(TargetMemory.Take());
        if (_targeting.Visits.Count > 0)
            host.Log($"Still knows {_targeting.Visits.Count} people who targeted you, from before it was loaded again.");

        Targets = new TargetWindow(host, new TargetWindowSource(_pointer, ScanWhenDue, History, ClearHistory, LetGoWhenClosed));
        Paused = new PausedWindow(host, new PausedWindowSource(_pointer, ScanWhenDue, () => _paused, Resume, LetGoWhenClosed));
        _gameSearch = new GameSearch(host.Data, host.Gui, host.Log);
        _checks = new PlayerChecks(_gameSearch, host.Log);
        Sounds = SpotterSettingsUi.Sounds = new SoundWindow(host);
        Search = new SearchWindow(host, Sounds, new SearchWindowSource(_pointer, ScanWhenDue, () => _watched, (w, brief) => _lastSeen.Text(w, WorldNow(), DateTime.UtcNow, brief), _checks, () =>
        {
            _alreadyHere = true;
            _nextScan = _nextLook = 0;
        }, LetGoWhenClosed));

        Words = new WordsWindow(host, Sounds);
        Dot = new DotWindow(host);
        Options = new OptionsWindow(host);
        var windows = new GameWindows(host.Log);
        _barEye = new SpotBarEye(host, windows, Finder.Find, Targets.Finder.Find);
        _names = new NamePainter(host);
        _dots = new TargetDots(host, windows, () => _targeting.Visits);

        Size = new Vector2(Width, 460);
        SizeCondition = ImGuiCond.FirstUseEver;
        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(2f, 1.5f),
            Click = _ => Options.Finder.Switch(),
            Priority = 1,
            ShowTooltip = () => ImGui.SetTooltip("Options and colors")
        });

        // Also while the window is closed, or the history would miss most people.
        host.Framework.Update += WatchTargeting;
    }

    /// <summary>Opens and closes this window, and finds it again when it is minimized or behind others.</summary>
    public WindowFinder Finder { get; }

    /// <summary>Who targeted you, in a window of its own. To be added next to this one.</summary>
    public TargetWindow Targets { get; }

    /// <summary>The options, in a window of their own. To be added as well.</summary>
    public OptionsWindow Options { get; }

    /// <summary>Who was auto-paused, in a window of its own. To be added as well.</summary>
    public PausedWindow Paused { get; }

    /// <summary>The names you look for, in a window of its own. To be added as well.</summary>
    public SearchWindow Search { get; }

    /// <summary>The words that are noticed in the chat, in a window of their own. To be added as well.</summary>
    public WordsWindow Words { get; }

    /// <summary>The sounds from files, in a window of their own. To be added as well.</summary>
    public SoundWindow Sounds { get; }

    /// <summary>The dot on who targets you, in a window of its own. To be added as well.</summary>
    public DotWindow Dot { get; }

    /// <summary>What was typed behind Spotter's command: "target" or "ptom" for who targeted you, "paused", "search", "chat", "sounds", "dot", "options", else Spotter itself.</summary>
    public void Command(string words)
    {
        switch (words.Trim().ToLowerInvariant())
        {
            case "target" or "targets" or "targeting" or "ptom":
                Targets.Finder.Find();
                break;
            case "paused" or "pause" or "autopause" or "autopaused":
                Paused.Finder.Find();
                break;
            case "search" or "find" or "lookout":
                Search.Finder.Find();
                break;
            case "chat":
                Words.Finder.Find();
                break;
            case "sounds" or "sound":
                Sounds.Finder.Find();
                break;
            case "dot" or "dots":
                Dot.Finder.Find();
                break;
            case "options" or "settings" or "config":
                Options.Finder.Find();
                break;
            default:
                Finder.Find();
                break;
        }
    }

    /// <summary>Writes to the log what else would only be in there later, so it is complete when somebody asks for it.</summary>
    public void LogHowItIs()
    {
        _host.Log($"The log was asked for with {Finder.Where}; {Targets.Finder.Where}; {Paused.Finder.Where}; {Search.Finder.Where}; {Words.Finder.Where}; {Dot.Finder.Where}; {Options.Finder.Where}.");
        // Nobody is counted while neither window is in view, so there would only be old numbers.
        if (Finder.InView || Targets.Finder.InView || Paused.Finder.InView || Search.Finder.InView)
            _host.Log(SpotCounts.Text(_territory, _players.Values, _list.Entries));
        if (_timer.Take() is { } times)
            _host.Log(times);
        if (_doubles.Status is { } doubles)
            _host.Log(doubles);
        _host.Log(_names.Status);
        _host.Log($"Player search: {_lastSeen.Count} of {_host.Settings.Watched.Count} names were near you since you logged in.");
    }

    /// <summary>The windows that were open the last time come back once you are in the game, and from then on it is remembered which are.</summary>
    private void RememberWindows()
    {
        var settings = _host.Settings;
        if (!_windowsBack)
        {
            _windowsBack = true;
            IsOpen |= settings.Open;
            Targets.IsOpen |= settings.TargetsOpen;
            Options.IsOpen |= settings.OptionsOpen;
            Paused.IsOpen |= settings.PausedOpen;
            Search.IsOpen |= settings.SearchOpen;
            Words.IsOpen |= settings.WordsOpen;
            Dot.IsOpen |= settings.DotOpen;
        }

        if (settings.Open == IsOpen && settings.TargetsOpen == Targets.IsOpen && settings.OptionsOpen == Options.IsOpen &&
            settings.PausedOpen == Paused.IsOpen && settings.SearchOpen == Search.IsOpen && settings.WordsOpen == Words.IsOpen &&
            settings.DotOpen == Dot.IsOpen)
            return;

        settings.Open = IsOpen;
        settings.TargetsOpen = Targets.IsOpen;
        settings.OptionsOpen = Options.IsOpen;
        settings.PausedOpen = Paused.IsOpen;
        settings.SearchOpen = Search.IsOpen;
        settings.WordsOpen = Words.IsOpen;
        settings.DotOpen = Dot.IsOpen;
        _host.Save();
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        _pointer.Frame(ImGui.GetFrameCount());
        SizeConstraints = _host.Settings.FixedWidth ? FixedWidth : AnyWidth;
        _look.Begin(this, _host.Settings.Background, _host.Settings.Opacity, false,
            fade: new SpotFading(_host.Settings.FadeOut, _host.Settings.FadedOpacity, SpotterSettingsUi.PreviewFade));
    }

    public override void PostDraw() => _look.End();

    /// <summary>What was read for the small window alone does not count.</summary>
    public override void OnOpen()
    {
        _timer.Take();
        _countAt = Environment.TickCount64 + CountAfterMs;
    }

    public override void OnClose()
    {
        _pointer.Release();
        if (_timer.Take() is { } times)
            _host.Log(times);
        LetGoWhenClosed();
    }

    /// <summary>All windows with people in them share what is read, so the last one that closes lets go of it.</summary>
    private void LetGoWhenClosed()
    {
        if (!IsOpen && !Targets.IsOpen && !Paused.IsOpen && !Search.IsOpen)
            LetGo();
    }

    public void Dispose()
    {
        _host.Framework.Update -= WatchTargeting;
        if (_windowsBack)
            RememberWindows();
        TargetMemory.Keep(_targeting.Visits);
        _host.Log($"Unloaded with {Finder.Where}; {Targets.Finder.Where}; {Paused.Finder.Where}; {Search.Finder.Where}; {Words.Finder.Where}; {Dot.Finder.Where}; {Options.Finder.Where}.");
        Sounds.Dispose();
        SpotterSettingsUi.Sounds = null;
        _barEye.Dispose();
        _dots.Dispose();
        _names.Dispose();
        LetGo();
    }

    /// <summary>The windows stay open for the next login, only hidden, so nothing of this one may be left in them.</summary>
    private void LoggedOut()
    {
        _inGame = false;
        _host.Log("Logged out: hidden until you are in the game again.");
        _targeting.Update([], DateTime.Now);
        _names.Seen([]);
        _checks.Forget();
        _lastSeen.Forget();
        _playerSync.Sounds.Clear();
        _lightless.Sounds.Clear();
        _slappy.ForgetSounds();
        _territory = 0;
        LetGo();
    }

    private void LetGo()
    {
        _pointer.Release();
        _list.DropPairs();
        _players = new Dictionary<string, SpotEntry>(StringComparer.Ordinal);
        _pairsAround = new Dictionary<SpotKind, int>();
        _paused = [];
        _watched = new Dictionary<WatchedPlayer, SpotEntry>();
        _history = null;
        _buttonWidths.Clear();
        _gaps.Clear();
        _buttonsFrom.Clear();
        _sources.Forget();
        _slappy.Forget();
        _nextScan = 0;
    }

    public override void Draw()
    {
        _timer.StartFrame();
        _linesDrawn = 0;
        _look.MouseOver = SpotDraw.MouseOverWindow();
        ScanWhenDue();
        SpotterSettingsUi.SaveWhenDone(_host.Save);
        // A bit of room between the parts instead of lines, which looked out of place.
        var gap = MathF.Round(5f * ImGuiHelpers.GlobalScale);
        DrawTop();
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + gap);

        var buttons = TileHeight + ImGui.GetStyle().ItemSpacing.Y + gap;
        using (var people = ImRaii.Child("people", new Vector2(0, Math.Max(1f, ImGui.GetContentRegionAvail().Y - buttons)), false))
        {
            if (people)
                DrawPeople();
        }

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + gap);
        DrawButtons(false);
        EndButtonMove();
        _timer.EndFrame(_linesDrawn);
    }

    private void ScanWhenDue()
    {
        // The lists hold still while the mouse is on a person or a button, or those could move away from under it.
        var now = Environment.TickCount64;
        if (now < _nextScan || _pointer.HoldStill)
            return;

        _nextScan = now + ScanEveryMs;
        var since = SpotTimer.Now;
        Scan();
        _timer.Scanned(since);
    }

    private void ClearHistory()
    {
        _targeting.Clear();
        _history = null;
    }

    /// <summary>Who targeted you, with what the last scan says about them. Only put together while somebody looks at it.</summary>
    private IReadOnlyList<TargetVisit> History()
        => _history ??= _targeting.Visits.Select(v => v with
        {
            Person = _players.TryGetValue(v.Person.Key, out var here) ? here with { Sync = null } : v.Person with { Gone = true }
        }).ToList();

    private void WatchTargeting(IFramework framework)
    {
        var now = Environment.TickCount64;
        if (now < _nextWatch)
            return;

        _nextWatch = now + ScanEveryMs;
        try
        {
            if (!_host.Login.InGame)
            {
                _started = true;
                if (_inGame)
                    LoggedOut();
                return;
            }

            _inGame = true;
            RememberWindows();
            LookAround(now);
            _checks.Update(now, DateTime.Now, WorldNow());
            var targeting = WhoTargetsMe();
            var time = DateTime.Now;
            _targeting.Update(targeting, time);
            LogGaps(targeting, time);
            _chime.SamePersonSeconds = _host.Settings.TargetSoundAgain;
            if (_chime.Due(targeting, time) && _host.Settings.TargetSound)
                SpotSounds.Play(_host.Settings.TargetSoundNumber);
        }
        catch (Exception ex)
        {
            Failed(ex);
        }
    }

    /// <summary>
    /// The list does this too each time it reads who is around, so this is for while it is closed or holds still. Who is
    /// paused can only be recognized when they were seen before that.
    /// </summary>
    private void LookAround(long now)
    {
        if (now < _nextLook)
            return;

        _nextLook = now + LookEveryMs;
        var since = SpotTimer.Now;
        var players = new List<SpotEntry>();
        var both = new List<BothPairs>();
        if (_host.Objects[0] is { } me)
        {
            _sources.Refresh();
            for (var i = 1; i < FirstCopySlot; i++)
            {
                if (_host.Objects[i] is not IPlayerCharacter player || player.GameObjectId is 0 or NoObject)
                    continue;

                var person = _sources.Describe(Person(player, SpotKind.Player, 0f), player.Address, player.ObjectIndex);
                players.Add(IfWatched(person));
                both.Add(_sources.Both(person.Key, player.Address, me.Address));
            }
        }

        SeeEveryone(players);
        PauseDoubles(both);
        _names.Looked(since);
    }

    private void SeeEveryone(IReadOnlyCollection<SpotEntry> players)
    {
        _names.Seen(players);
        _autoPauses.Seen(players, DateTime.UtcNow);
        _alreadyHere |= !_started;
        _started = true;
        // In PvP this would be an advantage over others.
        if (_host.Client.IsPvP)
            return;

        var watched = players.Where(p => p.Watched).ToList();
        foreach (var name in _host.Settings.Watched.Where(w => watched.Exists(w.Is)))
            _checks.IsHere(name);
        uint zone = _host.Client.TerritoryType;
        _lastSeen.See(watched, _host.Settings.Watched, zone, () => _gameSearch.MapName(zone), WorldNow(), DateTime.UtcNow);
        var sounds = _arrivals.Due(watched, p => OwnSounds.For(_host.Settings, p), DateTime.UtcNow);
        var before = _alreadyHere;
        _alreadyHere = false;
        if (before || sounds.Count == 0)
            return;

        _host.Log($"Somebody from the player search came near{(!_host.Settings.WatchedSound ? string.Empty : sounds.TrueForAll(s => s == 0) ? ", without a sound" : sounds.Exists(OwnSounds.IsOwn) ? ", with a sound of your own" : string.Empty)}.");
        if (_host.Settings.WatchedSound)
            sounds.ForEach(s => SpotSounds.Play(s));
    }

    /// <summary>Not in group pose or PvP: the sync plugins do not always have everybody there.</summary>
    private void PauseDoubles(IReadOnlyCollection<BothPairs> around)
    {
        if (!_host.Login.Posing && !_host.Client.IsPvP)
            _doubles.Look(around, DateTime.UtcNow);
    }

    private SpotEntry IfWatched(SpotEntry person) => _host.Settings.Watched.Exists(w => w.Is(person)) ? person with { Watched = true } : person;

    /// <summary>The nearest one for each name, since more than one can have it.</summary>
    private Dictionary<WatchedPlayer, SpotEntry> WatchedAmong(IReadOnlyCollection<SpotEntry> players)
    {
        var found = new Dictionary<WatchedPlayer, SpotEntry>();
        foreach (var person in players.Where(p => p.Watched).OrderBy(p => p.Distance))
            foreach (var watched in _host.Settings.Watched.Where(w => w.Is(person)))
                found.TryAdd(watched, person);
        return found;
    }

    /// <summary>For the log: somebody who targets you again a moment after they stopped.</summary>
    private void LogGaps(List<SpotEntry> targeting, DateTime now)
    {
        var models = new Dictionary<ulong, nint>();
        foreach (var person in targeting)
            models[person.Id] = _host.Objects.SearchById(person.Id) is { } there ? ModelOf(there) : 0;
        foreach (var line in _targetGaps.Update(models, StateOf, now))
            _host.Log(line);
    }

    private TargeterState StateOf(ulong id)
        => _host.Objects.SearchById(id) is { } person
            ? new TargeterState(true, ModelOf(person), person.TargetObjectId is not (0 or NoObject))
            : default;

    private static unsafe nint ModelOf(IGameObject person) => (nint)((GameObject*)person.Address)->DrawObject;

    private List<SpotEntry> WhoTargetsMe()
    {
        var found = new List<SpotEntry>();
        // In PvP this would be an advantage over others.
        if (!_host.Settings.TrackTargeting || _host.Client.IsPvP || _host.Objects[0] is not { } me || me.GameObjectId is 0 or NoObject)
            return found;

        var asked = false;
        for (var i = 1; i < FirstCopySlot; i++)
        {
            if (_host.Objects[i] is not IPlayerCharacter player || player.TargetObjectId != me.GameObjectId)
                continue;

            var person = Person(player, SpotKind.Player, 0f);
            if (person.Name.Length == 0)
                continue;

            // The sync plugins are only asked about someone new.
            if (!_targeting.Knows(person.Key))
            {
                if (!asked)
                    _sources.Refresh();
                asked = true;
                person = person with { Kind = _sources.Of(player.Address, player.ObjectIndex, player.GameObjectId) };
            }

            found.Add(person);
        }

        return found;
    }

    private static SpotEntry Person(IPlayerCharacter player, SpotKind kind, float distance)
    {
        var name = player.Name.TextValue;
        return new SpotEntry($"{name}@{player.HomeWorld.RowId}", player.GameObjectId, name,
            WorldName(player), kind, distance, Friend: (player.StatusFlags & StatusFlags.Friend) != 0,
            Party: (player.StatusFlags & (StatusFlags.PartyMember | StatusFlags.AllianceMember)) != 0);
    }

    /// <summary>The world you are on, which is not always your own.</summary>
    private string WorldNow()
        => _host.Objects[0] is IPlayerCharacter me ? me.CurrentWorld.ValueNullable?.Name.ExtractText() ?? string.Empty : string.Empty;

    private static string WorldName(IPlayerCharacter player)
    {
        var world = player.HomeWorld.RowId;
        if (!Worlds.TryGetValue(world, out var name))
            Worlds[world] = name = player.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty;
        return name;
    }

    private void Failed(Exception ex)
    {
        if (ex.Message == _lastFailure)
            return;

        _lastFailure = ex.Message;
        _host.Log($"The people around you could not be read: {ex}");
    }

    private void Scan()
    {
        try
        {
            // Everyone from before is gone after a zone change, so a locked list would only be in the way.
            if (_territory != _host.Client.TerritoryType)
            {
                _territory = _host.Client.TerritoryType;
                _list.Clear();
                _countAt = Environment.TickCount64 + CountAfterMs;
            }

            _sources.Refresh();
            _changes.Now("PlayerSync", _playerSync.Status);
            _changes.Now("Lightless Sync", _lightless.Status);
            _slappy.Refresh();
            _changes.Now(SlappyPairs.Name, _slappy.Status);

            // Whoever targets you is in the small window already then.
            var apart = _host.Settings.TargetsApart && Targets.Finder.InView;
            _list.TargetingFirst = !apart;
            var around = new List<SpotEntry>();
            var players = new Dictionary<string, SpotEntry>(StringComparer.Ordinal);
            var pairs = new Dictionary<SpotKind, int>();
            var both = new List<BothPairs>();
            var me = _host.Objects[0];
            if (me != null)
            {
                // Real players are only in the slots before the copies; the NPCs of a town come after them.
                var wantNpcs = _host.Settings.ShowNpcs || _list.Locked;
                var end = wantNpcs ? _host.Objects.Length : FirstCopySlot;
                for (var i = 1; i < end; i++)
                {
                    if (i is >= FirstCopySlot and <= LastCopySlot || _host.Objects[i] is not { } obj)
                        continue;

                    // Before the name, since reading that takes the longest.
                    var isPlayer = obj is IPlayerCharacter;
                    if (isPlayer ? i >= FirstCopySlot : !wantNpcs || !IsNpc(obj.ObjectKind))
                        continue;

                    if (!obj.IsTargetable || obj.GameObjectId is 0 or NoObject)
                        continue;

                    var name = obj.Name.TextValue;
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    var distance = Vector3.Distance(me.Position, obj.Position);
                    if (obj is IPlayerCharacter player)
                    {
                        var person = _sources.Describe(Person(player, SpotKind.Player, distance), obj.Address, obj.ObjectIndex);
                        person = IfWatched(person) with { Targeting = _targeting.IsTargeting(person.Key), Slappy = _slappy.Of(obj.Address) };
                        players[person.Key] = person;
                        foreach (var plugin in SyncPlugin.All)
                            if (_sources.Has(plugin.Kind, obj.Address))
                                pairs[plugin.Kind] = pairs.GetValueOrDefault(plugin.Kind) + 1;
                        if (person.Kind == SpotKind.OtherSync)
                            pairs[SpotKind.OtherSync] = pairs.GetValueOrDefault(SpotKind.OtherSync) + 1;
                        both.Add(_sources.Both(person.Key, obj.Address, me.Address));
                        if (person.Kind != SpotKind.Player || _host.Settings.ShowPlayers || _list.Locked || person.Watched || person.Targeting && !apart)
                            around.Add(person);
                    }
                    else
                    {
                        around.Add(new SpotEntry($"#{obj.GameObjectId}", obj.GameObjectId, name, string.Empty, SpotKind.Npc, distance));
                    }
                }
            }

            _list.Update(around);
            _players = players;
            _pairsAround = pairs;
            _history = null;
            SeeEveryone(players.Values);
            PauseDoubles(both);
            _paused = _autoPauses.Among(players.Values);
            _watched = WatchedAmong(players.Values);
            _nextLook = Environment.TickCount64 + LookEveryMs;
            if (_countAt == 0 || Environment.TickCount64 < _countAt)
                return;

            _countAt = 0;
            _host.Log(SpotCounts.Text(_territory, players.Values, _list.Entries));
        }
        catch (Exception ex)
        {
            Failed(ex);
        }
    }

    private static bool IsNpc(ObjectKind kind)
        => kind is ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Companion or ObjectKind.Retainer;

    /// <summary>
    /// The sync plugins, who is in the list and how it is sorted, and under that the search. When not all of that has room in
    /// one line, the sync plugins get their own and the search goes into the other.
    /// </summary>
    private void DrawTop()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var start = ImGui.GetCursorPosX();
        var width = ImGui.GetContentRegionAvail().X;
        _syncBar.Prepare();
        _shortSort = false;
        if (_syncBar.Any)
        {
            var syncs = _syncBar.ShortWidth + spacing;
            _shortSort = syncs + ListWidth > width;
            if (syncs + ListWidth <= width)
            {
                _syncBar.DrawShort(_look.NeedsEdge);
                ImGui.SameLine(start + width - ListWidth);
                DrawListButtons();
                DrawSearch(width);
                return;
            }

            _shortSort = false;
            _syncBar.DrawWide(_look.NeedsEdge);
        }

        var room = width - ListWidth - spacing;
        var sameLine = room >= 80f * ImGuiHelpers.GlobalScale;
        DrawSearch(sameLine ? room : width);
        if (sameLine)
            ImGui.SameLine();
        else
            ImGui.SetCursorPosX(start + Math.Max(0f, width - ListWidth));
        DrawListButtons();
    }

    private void DrawSearch(float width)
    {
        var padding = ImGui.GetStyle().FramePadding;
        Vector2 icon;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            icon = ImGui.CalcTextSize(SearchIcon);
        // In a small field there is only room for the text.
        var withIcon = width >= 140f * ImGuiHelpers.GlobalScale;
        // The same room is left at both ends, so the cross is over the end of the field. In a small one it is behind it.
        var cross = _search.Length > 0;
        ImGui.SetNextItemWidth(Math.Max(1f, cross && !withIcon ? width - ImGui.GetFrameHeight() : width));
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, padding with { X = padding.X * 2f + icon.X }, withIcon))
            ImGui.InputTextWithHint("##search", "Name or world", ref _search, 64);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        if (cross)
        {
            // Or the field would keep the mouse for itself.
            ImGui.SetItemAllowOverlap();
            ImGui.SameLine(0f, 0f);
            if (withIcon)
                ImGui.SetCursorScreenPos(new Vector2(max.X - ImGui.GetFrameHeight(), min.Y));
            DrawClearSearch();
        }

        if (!withIcon)
            return;

        using (ImRaii.PushFont(UiBuilder.IconFont))
            SpotDraw.Text(new Vector2(min.X + padding.X, min.Y + (max.Y - min.Y - icon.Y) / 2f), SpotDraw.Dim, SearchIcon, false);
    }

    /// <summary>The cross in the search field.</summary>
    private void DrawClearSearch()
    {
        var size = new Vector2(ImGui.GetFrameHeight());
        // Only the cross itself gets lighter: a box in the field would look odd.
        bool pressed;
        using (ImRaii.PushColor(ImGuiCol.Button, SpotDraw.NoBox).Push(ImGuiCol.ButtonHovered, SpotDraw.NoBox).Push(ImGuiCol.ButtonActive, SpotDraw.NoBox))
            pressed = ImGui.Button("###clearSearch", size);
        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
            ImGui.SetTooltip("Clear the search");
        }

        using (ImRaii.PushFont(UiBuilder.IconFont))
            SpotDraw.Text(ImGui.GetItemRectMin() + (size - ImGui.CalcTextSize(ClearIcon)) / 2f, hovered ? SpotDraw.Plain(ImGuiCol.Text) : SpotDraw.Dim, ClearIcon, false);
        if (pressed)
            _search = string.Empty;
    }

    private void DrawListButtons()
    {
        DrawButtons(true);
        ImGui.SameLine();
        DrawSort();
    }

    /// <summary>Of <see cref="DrawListButtons"/>.</summary>
    private float ListWidth => ListButtonSize.X * ListButtons + ListButtonGap * (ListButtons - 1) + ImGui.GetStyle().ItemSpacing.X + SortWidth;

    /// <summary>Room for the longest one, so nothing moves when another one is picked.</summary>
    private float SortWidth
        => MathF.Ceiling(SpotSorts.Shown(_host.Settings.HiddenSorts, _list.Sort).Max(s => ImGui.CalcTextSize(SortLabel(s)).X) +
                         ImGui.GetStyle().FramePadding.X * 2f + ImGui.GetFrameHeight());

    private string SortLabel(SpotSort sort) => _shortSort ? SpotSorts.ShortLabel(sort) : SpotSorts.Label(sort);

    private void DrawSort()
    {
        ImGui.SetNextItemWidth(SortWidth);
        using (ImRaii.PushColor(ImGuiCol.FrameBg, SpotDraw.NoBox).Push(ImGuiCol.Button, SpotDraw.NoBox)
                   .Push(ImGuiCol.FrameBgHovered, SpotDraw.Plain(ImGuiCol.ButtonHovered)))
        using (var combo = ImRaii.Combo("##sort", SortLabel(_list.Sort)))
        {
            if (combo)
            {
                foreach (var sort in SpotSorts.Shown(_host.Settings.HiddenSorts, _list.Sort))
                {
                    if (!ImGui.Selectable(SpotSorts.Label(sort), sort == _list.Sort))
                        continue;

                    _list.SetSort(sort);
                    _host.Settings.Sort = sort;
                    _host.Save();
                }
            }
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Category goes by sync plugin, then other players, then NPCs.\nProfile puts everyone with a PlayerSync profile first.\n" +
                             "VRAM and triangles put the heaviest mods first; only PlayerSync and Lightless pairs have numbers.\n" +
                             "Sound puts whoever plays a modded sound right now first, then who did last.\n" +
                             (_list.TargetingFirst ? "Whoever targets you always comes before the rest." : "Whoever targets you is in the small window."));
    }

    private SyncPairs? InsideOf(SyncedPair pair)
        => pair.Plugin == _playerSync.Kind ? _playerSync : pair.Plugin == _lightless.Kind ? _lightless : null;

    private bool Resume(PausedPerson paused)
    {
        if (InsideOf(paused.Pair)?.Resume(paused.Pair) is not true)
            return false;

        _host.Log($"Somebody {SpotKinds.Label(paused.Pair.Plugin)} held back ({paused.Reason}) is resumed and on its whitelist now.");
        return true;
    }

    private bool HasButtons(SyncedPair? pair) => pair != null && InsideOf(pair) is { HasButtons: true };

    /// <summary>
    /// The room beside the icons of the sync plugins' buttons that makes them about as wide as they are high. They add it to the
    /// width of the icon themselves, and are wider with what the rest of Spotter has.
    /// </summary>
    private Vector2 SyncPadding()
    {
        float icon;
        using (_host.Plugin.UiBuilder.IconFontFixedWidthHandle.Push())
            icon = ImGui.CalcTextSize(PauseIcon).X;
        var usual = ImGui.GetStyle().FramePadding;
        return usual with { X = Math.Clamp(MathF.Floor((ImGui.GetFrameHeight() - icon) / 2f), MathF.Min(2f, usual.X), usual.X) };
    }

    private void DrawPeople()
    {
        // All lines have the same height, and the sync plugins' buttons need a bit more than text does.
        _drawSyncButtons = _host.Settings.ShowSyncButtons && _list.Entries.Any(e => HasButtons(e.Sync));
        _lineHeight = _drawSyncButtons ? ImGui.GetFrameHeight() : ImGui.GetTextLineHeight();

        if (_drawSyncButtons)
            _syncPadding = SyncPadding();

        _listHovered = ImGui.IsWindowHovered();

        var people = _list.Matching(_search);
        try
        {
            _linesDrawn = SpotDraw.Lines(people.Count, _lineHeight, i => DrawPerson(people[i]));
        }
        finally
        {
            _playerSync.EndButtons();
            _lightless.EndButtons();
        }

        if (people.Count == 0)
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped(_search.Trim().Length > 0 ? "Nobody here matches that." : "Nobody around.");
    }

    private void DrawPerson(SpotEntry entry)
    {
        using var id = ImRaii.PushId(entry.Key);
        var color = _host.Settings.Color(entry.Kind);
        if (entry.Gone)
            color.W *= 0.35f;

        var top = ImGui.GetCursorScreenPos().Y;
        var rightEdge = MathF.Floor(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
        if (_drawSyncButtons)
            ImGui.AlignTextToFramePadding();

        var locked = _pointer.IsLocked(entry);
        var pressed = DrawIcon("eye", EyeIcon, color, locked, out var hovered);
        var rightClicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        if (hovered && entry.Gone)
        {
            ImGui.SetTooltip("Not around right now.");
        }
        else if (hovered)
        {
            _pointer.Hover(entry.Id);
            ImGui.SetTooltip(($"{SpotKinds.Label(entry.Kind)}{(entry.Sync is { Paused: true } paused && paused.Plugin == entry.Kind ? " (paused)" : string.Empty)}, {entry.Distance:0} yalms away\n" +
                             (_doubles.PausedIn(entry.Key) is { } twice ? $"Paused in {SpotKinds.Label(twice)} by Spotter, or you would have them twice\n" : string.Empty) +
                             (entry.Sync?.Load is { } load ? $"\n{load.Text}\n\n" : string.Empty) +
                             SpotClicks.Help(_host.Settings, locked, entry.Kind == SpotKind.Npc)).TrimEnd());
        }

        if (!entry.Gone)
            PersonClick.Do(_host, _pointer, entry.Id, pressed, rightClicked);

        ImGui.SameLine();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var buttons = _drawSyncButtons && HasButtons(entry.Sync) ? ButtonWidth(entry.Key) : 0f;
        var warning = _host.Settings.ShowWarnings ? entry.Sync?.Warning : null;
        var showProfile = entry.HasProfile && !_host.Settings.HideProfiles;
        var nameAt = ImGui.GetCursorPosX();
        var number = WithNumbers ? SpotSorts.Number(_list.Sort, entry) : null;
        var numberWidth = number != null ? MathF.Ceiling(ImGui.CalcTextSize(number).X) : 0f;
        // The number ends where the buttons begin.
        var numberAt = rightEdge - (buttons > 0f ? buttons + spacing : 0f) - numberWidth;
        // The sync plugins' own speakers are hidden with their other icons, so this one is Spotter's. It is right before
        // the number, however long that is.
        var sound = WithNumbers ? entry.Sound : entry.Slappy?.Sound;
        var speaker = entry.Slappy is { Muted: true } || sound?.IsRecent(DateTime.UtcNow) == true;
        var soundAt = numberAt - IconSize.X;
        // A number can be yellow itself, so there is more room for the name without the sign.
        var yellow = warning != null && number != null && SpotSorts.IsLoad(_list.Sort);
        var sign = warning != null && !yellow;
        var room = (speaker ? soundAt : numberAt) - nameAt - (number != null || speaker ? spacing : 0f) - (sign ? IconSize.X + spacing : 0f) -
                   (showProfile ? IconSize.X + spacing : 0f);
        var nameColor = entry.Watched ? _host.Settings.WatchedColor with { W = color.W } : color;
        var nameWidth = DrawName(entry, nameColor, Math.Max(1f, room));

        if (number != null)
        {
            var numberColor = yellow ? SpotDraw.Warning : new Vector4(_host.Settings.SortNumberColor, 1f);
            SpotDraw.EdgedText(new Vector2(ImGui.GetWindowPos().X + numberAt, top + MathF.Floor((_lineHeight - ImGui.GetTextLineHeight()) / 2f)),
                numberColor with { W = entry.Gone ? 0.35f : 1f }, number);
        }

        if (speaker)
        {
            ImGui.SameLine(soundAt);
            DrawSpeaker(entry);
        }

        if (entry.Sync is not { } pair)
            return;

        var iconAt = nameAt + nameWidth + spacing;
        if (warning != null)
        {
            bool onWarning;
            if (sign)
            {
                ImGui.SameLine(iconAt);
                iconAt += IconSize.X + spacing;
                DrawIcon("warning", WarningIcon, SpotDraw.Warning, false, out onWarning);
            }
            else
            {
                ImGui.SameLine(numberAt);
                ImGui.Dummy(new Vector2(numberWidth, _lineHeight));
                onWarning = ImGui.IsItemHovered();
            }

            if (onWarning)
                ImGui.SetTooltip($"Over your warning threshold in {SpotKinds.Label(pair.Plugin)}\n\n{warning}");
        }

        if (showProfile)
        {
            ImGui.SameLine(iconAt);
            DrawProfile(pair);
        }

        if (buttons > 0f)
            DrawSyncButtons(entry.Key, pair, new Vector2(rightEdge, top), buttons);
    }

    /// <summary>The numbers of the sorting are behind the names, and the sync plugins' own icons are hidden then.</summary>
    private bool WithNumbers => _host.Settings.ShowSortNumber && SpotSorts.HasNumber(_list.Sort);

    /// <summary>For the sounds of their mods, and for those of Slappy &amp; Grabby, where a click mutes them.</summary>
    private void DrawSpeaker(SpotEntry entry)
    {
        var now = DateTime.UtcNow;
        var mods = WithNumbers && entry.Sync?.Sound is { } last && last.IsRecent(now) ? last : null;
        if (entry.Slappy is not { } pair || !pair.Muted && pair.Sound?.IsRecent(now) != true)
        {
            if (mods != null)
                DrawSound(mods);
            return;
        }

        var color = pair.Muted ? SpotDraw.Dim : ImGuiColors.HealerGreen with { W = entry.Sound?.Strength(now) ?? 1f };
        if (DrawIcon("slappy", pair.Muted ? MutedIcon : SoundIcon, color, false, out var hovered) && _slappy.Mute(pair, entry.Name, !pair.Muted))
            _nextScan = 0;
        if (!hovered)
            return;

        var also = mods == null ? string.Empty : $"{Heard(mods, now)}\n";
        ImGui.SetTooltip(pair.Muted
            ? $"{also}Muted in {SlappyPairs.Name}\nClick to hear them again{(pair.AllMuted ? "\nAll pairs are muted there too." : string.Empty)}"
            : $"{also}{SlappyPairs.Name}: {(pair.Sound is { Playing: false } sound ? $"last heard {sound.Ago(now)} ago" : "you hear them right now")}\nClick to mute them there");
    }

    private static string Heard(ModdedSound sound, DateTime now)
        => sound.Playing ? "Plays a modded sound right now" : $"Played a modded sound {sound.Ago(now)} ago";

    private void DrawSound(ModdedSound sound)
    {
        var now = DateTime.UtcNow;
        var size = IconSize;
        var min = ImGui.GetCursorScreenPos();
        // Nothing to click, so it does not light up either.
        ImGui.Dummy(size);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Heard(sound, now));
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.GetWindowDrawList().AddText(min + (size - ImGui.CalcTextSize(SoundIcon)) / 2f,
                ImGui.GetColorU32(ImGuiColors.HealerGreen with { W = sound.Strength(now) }), SoundIcon);
    }

    private void DrawProfile(SyncedPair pair)
    {
        var settings = _host.Settings;
        var opened = settings.MarkOpenedProfiles && OpenedProfiles.Has(settings, pair.Uid, DateTime.UtcNow);
        var color = opened ? new Vector4(settings.OpenedProfileColor, 1f) : SpotDraw.StyleColor(ImGuiCol.Text);
        if (DrawIcon("profile", ProfileIcon, color, false, out var hovered) && _playerSync.OpenProfile(pair) && settings.MarkOpenedProfiles)
        {
            OpenedProfiles.Add(settings, pair.Uid, DateTime.UtcNow);
            _host.Save();
        }

        if (hovered)
            ImGui.SetTooltip(opened ? "Open their PlayerSync profile again" : "Open their PlayerSync profile");
    }

    /// <summary>The name, cut off where the icons behind it begin. Returns how wide it is.</summary>
    private float DrawName(SpotEntry entry, Vector4 color, float room)
    {
        var label = SpotDraw.Name(_host, entry);
        var full = entry.Label;
        var width = ImGui.CalcTextSize(label).X;
        var cut = width > room;
        if (cut)
        {
            // A bit of room around it for the glow.
            var at = ImGui.GetCursorScreenPos();
            var around = new Vector2(4f, 4f) * ImGuiHelpers.GlobalScale;
            ImGui.PushClipRect(at - around, at + new Vector2(room, _lineHeight + around.Y), true);
        }

        var textAt = ImGui.GetCursorScreenPos() + new Vector2(0f, (_lineHeight - ImGui.GetTextLineHeight()) / 2f);
        if (entry.Targeting)
            SpotDraw.Glow(textAt, label, _host.Settings.GlowColor);
        if (_look.NeedsEdge)
            SpotDraw.Edge(textAt, color.W, label);
        using (ImRaii.PushColor(ImGuiCol.Text, color))
            ImGui.TextUnformatted(label);
        var hovered = ImGui.IsItemHovered();
        if (cut)
            ImGui.PopClipRect();

        var more = cut || full != label;
        if (hovered && (more || entry.Targeting))
            ImGui.SetTooltip(!entry.Targeting ? full : more ? $"{full}\nTargets you right now" : "Targets you right now");
        return Math.Min(width, room);
    }

    /// <summary>Until they were drawn once: room for the menu, pause and two icons.</summary>
    private float ButtonWidth(string key)
        => _buttonWidths.TryGetValue(key, out var width) ? width : MathF.Ceiling(ImGui.GetFrameHeight() * 4f);

    /// <summary>
    /// The sync plugin puts its buttons at the right edge of the list and tells where the leftmost begins. So if there is an
    /// icon more or less, the name has the right room one frame later.
    /// </summary>
    /// <param name="topRight">Where the line ends: across from the left of the list, down on the screen.</param>
    private void DrawSyncButtons(string key, SyncedPair pair, Vector2 topRight, float width)
    {
        var right = ImGui.GetWindowPos().X + topRight.X;
        if (_listHovered && ImGui.IsMouseHoveringRect(new Vector2(right - width, topRight.Y), new Vector2(right, topRight.Y + _lineHeight)))
            _pointer.Hold();

        var since = SpotTimer.Now;
        var mark = IconCentering.Mark();
        // With the icons, the numbers would end somewhere else in every line.
        var hide = WithNumbers;
        float? left;
        // Without their boxes, like everything else in this window.
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, _syncPadding))
        using (ImRaii.PushColor(ImGuiCol.Button, SpotDraw.NoBox))
            left = hide ? DrawWithoutIcons(key, pair, right) : DrawTheirButtons(key, pair, right);
        var drawn = IconCentering.Since(mark, out var buttons);
        if (left != null)
        {
            var found = buttons < float.MaxValue;
            if (found)
                _buttonsFrom[key] = right - buttons;
            if (hide && found)
            {
                IconGap.Hide(drawn, buttons);
                left = buttons - ImGui.GetWindowPos().X - ImGui.GetStyle().ItemSpacing.X;
            }
            else if (!hide && pair.Plugin == _playerSync.Kind)
            {
                left = CloseGap(key, drawn, right) ?? left;
            }
        }

        if (left is { } at)
            _buttonWidths[key] = Math.Clamp(topRight.X - at, ImGui.GetFrameHeight(), ImGui.GetFrameHeight() * 12f);
        _timer.DrewButtons(since);
    }

    private Vector2 IconSize => new(ImGui.GetTextLineHeight() * 1.4f, _lineHeight);

    /// <summary>A clickable icon as high as a line, with a filled background when it is on.</summary>
    private bool DrawIcon(string id, string icon, Vector4 color, bool on, out bool hovered)
    {
        var size = IconSize;
        var min = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton(id, size);
        hovered = ImGui.IsItemHovered();

        var draw = ImGui.GetWindowDrawList();
        if (on || hovered)
            draw.AddRectFilled(min, min + size, ImGui.GetColorU32(color with { W = on ? 0.4f : 0.18f }), ImGui.GetStyle().FrameRounding);
        SpotDraw.Icon(min, size, color, icon);

        return pressed;
    }

    /// <summary>
    /// What is outside of the clip rect is neither drawn nor does it notice the mouse. The first time it is not known yet where
    /// the buttons begin.
    /// </summary>
    private float? DrawWithoutIcons(string key, SyncedPair pair, float right)
    {
        _gaps.Remove(key);
        if (!_buttonsFrom.TryGetValue(key, out var from))
            return InsideOf(pair)?.DrawButtons(pair);

        var window = ImGui.GetWindowPos();
        ImGui.PushClipRect(window with { X = right - from }, window + ImGui.GetWindowSize(), true);
        try
        {
            return InsideOf(pair)?.DrawButtons(pair);
        }
        finally
        {
            ImGui.PopClipRect();
        }
    }

    private float? DrawTheirButtons(string key, SyncedPair pair, float right)
    {
        // Not while a menu is open, that has the mouse then.
        if (!_listHovered || !_gaps.TryGetValue(key, out var gap))
            return InsideOf(pair)?.DrawButtons(pair);

        var io = ImGui.GetIO();
        var mouse = io.MousePos;
        try
        {
            io.MousePos = mouse with { X = gap.Mouse(mouse.X, right, ImGui.GetStyle().ItemSpacing.X / 2f) };
            return InsideOf(pair)?.DrawButtons(pair);
        }
        finally
        {
            io.MousePos = mouse;
        }
    }

    /// <summary>Where the buttons begin then, from the left of the list, or null when there was no gap.</summary>
    private float? CloseGap(string key, Span<ImDrawVert> drawn, float right)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        float iconWidth;
        using (ImRaii.PushFont(UiBuilder.IconFont))
            iconWidth = ImGui.CalcTextSize(PermissionIcon).X;
        if (IconGap.Close(drawn, right, spacing, iconWidth, out var next) is not { } gap)
        {
            _gaps.Remove(key);
            return null;
        }

        _gaps[key] = gap;
        return next - ImGui.GetWindowPos().X - iconWidth - spacing * 2f;
    }

    /// <summary>How many of them are about the list.</summary>
    private const int ListButtons = 3;

    private static Vector2 ListButtonSize => new(MathF.Round(ImGui.GetFrameHeight() * 1.1f), ImGui.GetFrameHeight());

    private static float ListButtonGap => MathF.Round(4f * ImGuiHelpers.GlobalScale);

    /// <summary>Of those at the bottom: an icon with a word under it, or only the icon.</summary>
    private float TileHeight => _host.Settings.SmallButtons
        ? ListButtonSize.Y
        : MathF.Ceiling(ImGui.GetTextLineHeight() * 2f + ImGui.GetStyle().FramePadding.Y * 3f);

    /// <param name="list">Those about the list, else those with a window of their own.</param>
    private void DrawButtons(bool list)
    {
        var order = SpotButtons.Order(_host.Settings.Buttons);
        _buttonPlaces.Clear();
        _heldButton = null;
        var shown = order.Where(b => SpotButtons.ForList(b) == list).ToList();
        var gap = list ? ListButtonGap : ImGui.GetStyle().ItemSpacing.X;
        var small = !list && _host.Settings.SmallButtons;
        if (small)
        {
            // Spread over the line, with half as much room at its ends.
            var room = Math.Max(0f, (ImGui.GetContentRegionAvail().X - ListButtonSize.X * shown.Count) / shown.Count);
            gap = MathF.Floor(room);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Floor(room / 2f));
        }

        // The icons are about as wide as the text is high, or a bit more.
        var widths = list || small ? [] : SpotButtons.Widths(shown.Select(b => Math.Max(ImGui.CalcTextSize(SpotButtons.Word(b) ?? string.Empty).X, ImGui.GetTextLineHeight() * 1.3f)).ToList(),
            ImGui.GetContentRegionAvail().X, gap);
        for (var i = 0; i < shown.Count; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, gap);
            _buttonSize = list || small ? ListButtonSize : new Vector2(widths[i], TileHeight);
            DrawButton(shown[i]);
        }

        MoveHeldButton(order);
    }

    /// <summary>The button that is held goes where the mouse is, as soon as that is over another one.</summary>
    private void MoveHeldButton(List<SpotButton> order)
    {
        if (_heldButton is { } held)
        {
            var mouse = ImGui.GetMousePos().X;
            var over = _buttonPlaces.FindIndex(p => mouse >= p.Left && mouse < p.Right);
            var from = _buttonPlaces.Find(p => p.Button == held);
            if (over >= 0 && _buttonPlaces[over].Button != held &&
                SpotButtons.Passed((from.Left, from.Right), (_buttonPlaces[over].Left, _buttonPlaces[over].Right), mouse))
            {
                SpotButtons.Move(order, held, _buttonPlaces[over].Button);
                // The same list stays, because the settings can be looked at while this is going on.
                _host.Settings.Buttons.Clear();
                _host.Settings.Buttons.AddRange(order);
                _buttonMoved = true;
            }
        }
    }

    /// <summary>After all buttons, so none of them takes the end of it for a click.</summary>
    private void EndButtonMove()
    {
        if (!_buttonMoved || ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;

        _buttonMoved = false;
        _host.Save();
    }

    private void DrawButton(SpotButton button)
    {
        var settings = _host.Settings;
        var fixedList = _list.Locked ? "Unlock the list to change this." : null;
        switch (button)
        {
            case SpotButton.Players:
                using (ImRaii.Disabled(fixedList != null))
                {
                    if (DrawSwitch(button, FontAwesomeIcon.Users, settings.ShowPlayers))
                    {
                        settings.ShowPlayers = !settings.ShowPlayers;
                        _host.Save();
                        _nextScan = 0;
                    }
                }

                TipButton(fixedList ?? "Other players: also list everyone who is not paired with you.");
                break;
            case SpotButton.Npcs:
                using (ImRaii.Disabled(fixedList != null))
                {
                    if (DrawSwitch(button, FontAwesomeIcon.TheaterMasks, settings.ShowNpcs))
                    {
                        settings.ShowNpcs = !settings.ShowNpcs;
                        _host.Save();
                        _nextScan = 0;
                    }
                }

                TipButton(fixedList ?? "NPCs: townspeople, enemies, minions and retainers.");
                break;
            case SpotButton.Lock:
                if (DrawSwitch(button, _list.Locked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen, _list.Locked))
                {
                    _list.Lock(!_list.Locked);
                    _nextScan = 0;
                }

                TipButton(_list.Locked
                    ? "The list is locked: nobody is added or moved, and whoever left is faded. Click to unlock."
                    : "Lock the list, so it holds still while you look for someone.");
                break;
            case SpotButton.History:
                if (DrawSwitch(button, FontAwesomeIcon.History, Targets.IsOpen))
                    Targets.Finder.Switch();
                TipButton(Targets.IsOpen ? "Close the window with who targeted you." : "Who targeted you since you started the game, in a small window of its own.");
                break;
            case SpotButton.Paused:
                if (DrawSwitch(button, FontAwesomeIcon.PauseCircle, Paused.IsOpen, _paused.Count > 0 ? SpotDraw.Warning : null))
                    Paused.Finder.Switch();
                TipButton((_paused.Count switch
                {
                    0 => "Nobody around you is auto-paused.",
                    1 => "1 person around you is auto-paused because of your limits.",
                    var many => $"{many} people around you are auto-paused because of your limits."
                }) + (Paused.IsOpen ? "\nClick to close the window with them." : "\nClick to see who, how heavy they are, and to resume them."));
                break;
            case SpotButton.Search:
                if (DrawSwitch(button, FontAwesomeIcon.Binoculars, Search.IsOpen, _watched.Count > 0 ? settings.WatchedColor : null))
                    Search.Finder.Switch();
                TipButton((_watched.Count > 0 ? "Somebody you look for is here.\n" : string.Empty) +
                          (Search.IsOpen ? "Close the player search." : "Player search: names to look for. When one of them comes near, you hear a sound and their name is colored."));
                break;
            case SpotButton.Words:
                if (DrawSwitch(button, FontAwesomeIcon.CommentDots, Words.IsOpen))
                    Words.Finder.Switch();
                TipButton(Words.IsOpen ? "Close the chat words." : "Chat words: words to notice in the chat. They are colored there, and you hear a sound when somebody says one.");
                break;
            case SpotButton.Dot:
                if (DrawSwitch(button, FontAwesomeIcon.DotCircle, Dot.IsOpen))
                    Dot.Finder.Switch();
                if (settings.TrackTargeting && !_buttonMoved && ImGui.IsItemClicked(ImGuiMouseButton.Right))
                {
                    settings.TargetDot = !settings.TargetDot;
                    _host.Save();
                }

                TipButton(!settings.TrackTargeting ? "A dot in the world on who targets you. Click to turn it on." :
                    (settings.TargetDot ? "Whoever targets you has a dot in the world.\nRight-click to turn it off." : "The dot in the world on who targets you is off.\nRight-click to turn it on.") +
                    (Dot.IsOpen ? "\nClick to close its window." : "\nClick for its color, size and height."));
                break;
        }
    }

    /// <summary>Not while a button is being moved: there would be another one every moment.</summary>
    private void TipButton(string text)
    {
        if (!_buttonMoved)
            Tip(text);
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text);
    }

    /// <param name="color">Of the icon while it is off, or null for the usual one.</param>
    private bool DrawSwitch(SpotButton button, FontAwesomeIcon icon, bool on, Vector4? color = null)
    {
        var label = _host.Settings.SmallButtons ? null : SpotButtons.Word(button);
        // ImGui goes by what is behind the ###, so a button stays held when its icon changes or it moves.
        bool pressed;
        using (ImRaii.PushColor(ImGuiCol.Button, SpotDraw.NoBox))
            pressed = ImGui.Button($"###{button}", _buttonSize);
        // The same for all of them: grey is off, violet is on, and white is where the mouse is.
        DrawFace(icon.ToIconString(), label, on ? SpotDraw.Plain(ImGuiCol.CheckMark) : color ?? (ImGui.IsItemHovered() ? SpotDraw.Plain(ImGuiCol.Text) : SpotDraw.Dim));
        _buttonPlaces.Add((button, ImGui.GetItemRectMin().X, ImGui.GetItemRectMax().X));
        if (ImGui.IsItemActive())
            _heldButton = button;
        return pressed && !_buttonMoved;
    }

    /// <summary>What is on the button that was just drawn: an icon, and the word under it if it has one.</summary>
    private void DrawFace(string icon, string? label, Vector4 color)
    {
        var min = ImGui.GetItemRectMin();
        var size = ImGui.GetItemRectSize();
        var padding = ImGui.GetStyle().FramePadding.Y;
        // Under the mouse there is a box behind it, and the edge would show on that as a black line.
        var edge = _look.NeedsEdge && !ImGui.IsItemHovered();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            var iconSize = ImGui.CalcTextSize(icon);
            SpotDraw.Text(min + new Vector2((size.X - iconSize.X) / 2f, label == null ? (size.Y - iconSize.Y) / 2f : padding), color, icon, edge);
        }

        if (label == null)
            return;

        var text = SpotDraw.Fit(label, size.X - 2f);
        SpotDraw.Text(min + new Vector2((size.X - ImGui.CalcTextSize(text).X) / 2f, size.Y - padding - ImGui.GetTextLineHeight()), color, text, edge);
    }
}
