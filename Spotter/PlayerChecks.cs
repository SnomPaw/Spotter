using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

public enum CheckState
{
    Found,
    NotFound,

    /// <summary>The game shows only so many, and they were not among those.</summary>
    TooMany,

    /// <summary>The list the game has is not the one that was asked for.</summary>
    NoAnswer
}

/// <param name="World">Where you were, since the game only searches that world.</param>
/// <param name="People">Who was found. More than one can have the name.</param>
public sealed record CheckAnswer(CheckState State, string World, DateTime When, IReadOnlyList<SearchResult> People)
{
    /// <summary>For each of them the map, and the home world if that is not the one you are on. Empty when there is nothing to say.</summary>
    public string Where(bool maps)
        => string.Join(", ", People.Select(p => One(maps ? p.Map : string.Empty, p.World)).Where(w => w.Length > 0).Distinct());

    private string One(string map, string home)
    {
        var from = home.Length == 0 || home.Equals(World, StringComparison.OrdinalIgnoreCase) ? string.Empty : $"from {home}";
        return map.Length == 0 ? from : from.Length == 0 ? map : $"{map} ({from})";
    }
}

/// <summary>Somebody in the results of the game's player search.</summary>
/// <param name="World">Their home world.</param>
/// <param name="Map">Where they are, or empty when the game does not say.</param>
public readonly record struct SearchResult(ulong Id, string Name, string World, string Map = "");

/// <summary>The game's own player search.</summary>
public interface IGameSearch
{
    /// <summary>Types a command. False when that was not possible.</summary>
    bool Send(string command);

    /// <summary>The results it has right now, which can still be those of the last search.</summary>
    IReadOnlyList<SearchResult> Results();

    /// <summary>
    /// The search was the last one for now. Its window opens with every search; one that was open before that stays open.
    /// </summary>
    /// <param name="close">Close it.</param>
    void Done(bool close);

    /// <summary>Its window is open, whoever opened it.</summary>
    bool WindowOpen { get; }

    void CloseWindow();
}

/// <summary>
/// Asks the game's player search whether somebody is online on your world. It takes a first or a last name and lists everyone
/// who has it, so the right one is looked for in there. Only when a button was pressed, never by itself, and only the last
/// answer is kept, until the game is closed.
/// </summary>
public sealed class PlayerChecks(IGameSearch game, Action<string> log)
{
    /// <summary>The game does not list more.</summary>
    public const int Most = 200;

    /// <summary>After an answer, until a button can start the next search.</summary>
    public const long PauseMs = 1000;

    /// <summary>The same between two of "Check everyone", which go out by themselves.</summary>
    public const long PauseAllMs = 2000;

    /// <summary>The results come in parts, so they are complete when nothing was added for this long.</summary>
    public const long SettleMs = 1500;

    /// <summary>The same when the one you asked about is in there already, so only somebody with the same name could be missing.</summary>
    public const long FoundMs = 750;

    /// <summary>The same while there are none, or when they are the same as before: the server may not have answered yet.</summary>
    public const long EmptyMs = 3000;

    private const long LongestMs = 15000;

    private readonly Dictionary<WatchedPlayer, CheckAnswer> _answers = new();

    /// <summary>For whom the other name is the better one, because too many people have the first that was tried.</summary>
    private readonly HashSet<WatchedPlayer> _other = [];
    private readonly List<WatchedPlayer> _waiting = [];
    private Search? _search;
    private long _next;

    /// <summary>The game's window is still open from a search.</summary>
    private bool _window;

    /// <summary>It is to stay open, since you want to see for yourself.</summary>
    private bool _keepWindow;

    /// <summary>You asked for it to be closed.</summary>
    private bool _closeWindow;

    /// <summary>The one you are on.</summary>
    private string _world = string.Empty;

    private sealed record Search(WatchedPlayer For, string Word, bool First, long Sent)
    {
        public ulong Seen { get; set; }
        public long Changed { get; set; } = -1;
    }

    /// <summary>More than one is being asked about.</summary>
    public bool GoingThroughAll { get; private set; }

    public CheckAnswer? Answer(WatchedPlayer watched) => _answers.GetValueOrDefault(watched);

    /// <summary>They are near you, so that they were not found before is not true anymore.</summary>
    public void IsHere(WatchedPlayer watched)
    {
        if (Answer(watched) is { State: CheckState.NotFound })
            _answers.Remove(watched);
    }

    public bool Asking(WatchedPlayer watched) => _search?.For == watched;

    public bool Waiting(WatchedPlayer watched) => _waiting.Contains(watched);

    public bool WindowOpen => game.WindowOpen;

    /// <summary>Closes the game's window with the next <see cref="Update"/>.</summary>
    public void CloseWindow() => _closeWindow = true;

    /// <summary>A new one can be asked about.</summary>
    public bool Ready(long now) => _search == null && _waiting.Count == 0 && now >= _next;

    /// <summary>The names a search can find: anything else does not belong into a command.</summary>
    public static bool Possible(WatchedPlayer watched)
        => Words(watched) is [{ Length: >= 2 }, { Length: >= 2 }] words && words.All(w => w.All(c => char.IsAsciiLetter(c) || c is '\'' or '-'));

    /// <param name="keepWindow">Leaves the game's window with the results open.</param>
    public void Check(WatchedPlayer watched, bool keepWindow = false)
    {
        if (_search != null || _waiting.Count > 0 || !Possible(watched))
            return;

        _keepWindow = keepWindow;
        _waiting.Add(watched);
    }

    /// <summary>Each of them once, one after the other.</summary>
    public void CheckAll(IEnumerable<WatchedPlayer> all)
    {
        if (_search != null || _waiting.Count > 0)
            return;

        _waiting.AddRange(all.Where(Possible));
        GoingThroughAll = _waiting.Count > 0;
        _keepWindow = false;
    }

    /// <summary>Nobody else is asked about. The search that is out already still gets its answer.</summary>
    public void Stop()
    {
        _waiting.Clear();
        GoingThroughAll = false;
    }

    /// <summary>Somebody who was looked up goes in the list, with the answer.</summary>
    public void Keep(WatchedPlayer lookedUp, WatchedPlayer added)
    {
        if (_answers.Remove(lookedUp, out var answer))
            _answers[added] = answer;
        Drop(lookedUp);
    }

    /// <summary>What is known about this one does not count anymore.</summary>
    public void Drop(WatchedPlayer watched)
    {
        _answers.Remove(watched);
        _other.Remove(watched);
        _waiting.Remove(watched);
        if (_search is not { } search || search.For != watched)
            return;

        // Its results still come, so the next search waits as long as if it had gone on.
        _next = search.Sent + EmptyMs + PauseMs;
        _search = null;
    }

    public void Forget()
    {
        Stop();
        _answers.Clear();
        _other.Clear();
        _search = null;
        LetGoOfWindow(false);
    }

    /// <summary>To be called a few times per second.</summary>
    /// <param name="world">The one you are on.</param>
    public void Update(long now, DateTime time, string world)
    {
        // What was found on another world does not count here. While a zone loads there is none.
        if (world.Length > 0 && world != _world)
        {
            if (_world.Length > 0)
                Forget();
            _world = world;
        }

        if (_closeWindow)
        {
            _closeWindow = false;
            if (_search == null)
                game.CloseWindow();
        }

        if (_search is { } search)
            Look(search, now, time, world);
        else if (_waiting.Count > 0 && now >= _next)
            Start(_waiting[0], now, time, world);
        else if (_waiting.Count == 0)
            GoingThroughAll = false;

        // Going through all, it would only flicker in between.
        if (_search == null && _waiting.Count == 0)
            LetGoOfWindow(!_keepWindow);
    }

    private void LetGoOfWindow(bool close)
    {
        if (!_window)
            return;

        _window = false;
        game.Done(close);
    }

    /// <summary>In all four languages, or the game leaves out who does not speak yours.</summary>
    public static string Command(string word, bool first) => $"/search {(first ? "forename" : "surname")} \"{word}\" JA EN FR DE";

    private void Start(WatchedPlayer watched, long now, DateTime time, string world)
    {
        _waiting.RemoveAt(0);
        var (word, first) = WordFor(watched);
        var before = Mark(game.Results());
        if (game.Send(Command(word, first)))
        {
            _window = true;
            _search = new Search(watched, word, first, now) { Seen = before };
            return;
        }

        log("The game's player search could not be asked.");
        Failed(watched, now, time, world);
    }

    private void Look(Search search, long now, DateTime time, string world)
    {
        var results = game.Results();
        var mark = Mark(results);
        if (mark != search.Seen)
        {
            search.Seen = mark;
            search.Changed = now;
        }

        var quiet = now - Math.Max(search.Changed, search.Sent);
        var wait = search.Changed < 0 || results.Count == 0 ? EmptyMs
            : !GoingThroughAll && results.Any(r => search.For.Is(r.Name, r.World)) ? FoundMs
            : SettleMs;
        if (quiet < wait && now - search.Sent < LongestMs)
            return;

        _search = null;
        _next = now + (GoingThroughAll ? PauseAllMs : PauseMs);
        // How it went, but never for whom.
        log($"Player search by {(search.First ? "first" : "last")} name: {results.Count} results after {now - search.Sent} ms{(search.Changed < 0 ? ", the same as before" : string.Empty)}.");
        if (results.Count > 0 && !results.Any(r => Has(r.Name, search.Word, search.First)))
        {
            log("Those are not the results of that search.");
            Failed(search.For, now, time, world);
            return;
        }

        // The same list can have others who are still waiting.
        foreach (var watched in _waiting.Where(w => Has(w.Name, search.Word, search.First)).Prepend(search.For).ToList())
        {
            var found = results.Where(r => watched.Is(r.Name, r.World)).OrderBy(r => r.World, StringComparer.Ordinal).ToList();
            var state = found.Count > 0 ? CheckState.Found : results.Count >= Most ? CheckState.TooMany : CheckState.NotFound;
            _answers[watched] = new CheckAnswer(state, world, time, found);
            _waiting.Remove(watched);
            if (state == CheckState.TooMany && !_other.Remove(watched))
                _other.Add(watched);
        }
    }

    /// <summary>The others would not get an answer either.</summary>
    private void Failed(WatchedPlayer watched, long now, DateTime time, string world)
    {
        _answers[watched] = new CheckAnswer(CheckState.NoAnswer, world, time, []);
        _next = now + PauseMs;
        Stop();
        // What the game says about it may be in there.
        LetGoOfWindow(false);
    }

    /// <summary>The longer one of the two names, since fewer people have that.</summary>
    private (string Word, bool First) WordFor(WatchedPlayer watched)
    {
        var words = Words(watched);
        var first = words[0].Length > words[1].Length != _other.Contains(watched);
        return (words[first ? 0 : 1], first);
    }

    private static string[] Words(WatchedPlayer watched) => watched.Name.Split(' ');

    /// <summary>The game also gives names that only begin with it.</summary>
    private static bool Has(string name, string word, bool first)
        => name.Split(' ') is [var one, var two] && (first ? one : two).StartsWith(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>Another number for other results.</summary>
    private static ulong Mark(IReadOnlyList<SearchResult> results)
        => results.Aggregate((ulong)results.Count + 1, (mark, r) => unchecked(mark * 1099511628211 ^ r.Id));
}
