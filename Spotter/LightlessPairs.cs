using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Spotter;

/// <summary>
/// Lightless's pairs and the buttons of its own list. Those are drawn by its main window, which is there from the login on,
/// also while it is closed.
/// </summary>
public sealed class LightlessPairs(Action<string> log) : SyncPairs(SpotKind.Lightless, "LightlessSync", log)
{
    private const string PairsType = "LightlessSync.PlayerData.Pairs.PairManager";
    private const string MainType = "LightlessSync.LightlessPlugin";
    private const string LifecycleField = "_runtimeLifecycle";
    private const string ScopeField = "_scope";
    private const string WindowType = "LightlessSync.UI.CompactUi";
    private const string LimitsType = "LightlessSync.LightlessConfiguration.PlayerPerformanceConfigService";
    private const string PausingType = "LightlessSync.Services.PlayerPerformanceService";
    private const string MediatorType = "LightlessSync.Services.Mediator.LightlessMediator";
    private const string PauseMessageType = "LightlessSync.Services.Mediator.PauseMessage";
    private const string UnpauseMessageType = "LightlessSync.Services.Mediator.UnpauseMessage";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private object? _pairs;
    private MethodInfo? _all;
    private MethodInfo? _pairByUid;
    private Buttons? _buttons;

    /// <summary>Your limits, and whom they paused lately.</summary>
    private object? _limits;

    /// <summary>What pauses people because of them.</summary>
    private object? _pausing;
    private object? _mediator;

    /// <summary>From sending a pause to the server until the pair is paused.</summary>
    private static readonly TimeSpan PauseTakes = TimeSpan.FromMinutes(1);

    /// <summary>Who is paused because of your limits, by their id.</summary>
    private readonly Dictionary<string, AutoPause> _auto = new(StringComparer.Ordinal);

    /// <summary>When the last pause was of those who played again since: if they are paused now, that was you.</summary>
    private readonly Dictionary<string, DateTime> _over = new(StringComparer.Ordinal);

    /// <summary>The pairs that entries are to be made for.</summary>
    private readonly HashSet<object> _wanted = new(ReferenceEqualityComparer.Instance);

    /// <summary>The entries of everyone around, by pair.</summary>
    private readonly Dictionary<object, object> _entries = new(ReferenceEqualityComparer.Instance);

    /// <summary>What the main window had measured for its own list, while it draws lines here.</summary>
    private (Buttons Of, object? Measured)? _borrowed;

    /// <summary>What it takes to have Lightless's main window draw one line.</summary>
    /// <param name="Prepare">Measures the window the line goes to.</param>
    /// <param name="Measured">Where the main window keeps that, which is given back afterwards.</param>
    /// <param name="Include">Tells for which pairs an entry is to be made: only those in <see cref="_wanted"/>.</param>
    private sealed record Buttons(object Window, MethodInfo Prepare, FieldInfo Measured, MethodInfo Draw, ConstructorInfo Line,
        object Factory, MethodInfo Entries, MethodInfo Performance, object Views, MethodInfo View, object Options, Delegate Include,
        object? Limits);

    protected override bool ButtonsFound => _buttons != null;

    protected override IEnumerable<(nint Address, object Pair)> Around()
    {
        if (_pairs == null || _all?.Invoke(_pairs, null) is not IEnumerable pairs)
            yield break;

        foreach (var pair in pairs)
            if (pair != null && PluginInsides.Read(pair, "IsVisible") is true && PluginInsides.Read(pair, "PlayerCharacter") is nint address)
                yield return (address, pair);
    }

    protected override object? ByUid(string uid) => _pairs == null ? null : _pairByUid?.Invoke(_pairs, [uid]);

    protected override IEnumerable<(string Mark, string Uid)> Characters()
    {
        if (_pairs == null || _all?.Invoke(_pairs, null) is not IEnumerable pairs)
            yield break;

        var pauses = LastPauses();
        foreach (var pair in pairs)
        {
            if (pair == null || UidOf(pair) is not { Length: > 0 } uid)
                continue;

            SortOut(pair, uid, pauses);
            if (PluginInsides.Read(pair, "LastKnownIdent") is string mark)
                yield return (mark, uid);
        }
    }

    /// <summary>
    /// Lightless does not keep who is paused by itself, only a list of the last 20 times that happened, with the id or the
    /// alias. Somebody in there can have been resumed since, and paused by hand after that.
    /// </summary>
    private Dictionary<string, (DateTime When, AutoPause Pause)> LastPauses()
    {
        var last = new Dictionary<string, (DateTime When, AutoPause Pause)>(StringComparer.Ordinal);
        if (_limits == null || PluginInsides.Read(_limits, "Current") is not { } limits ||
            PluginInsides.Read(limits, "AutoPauseHistory") is not IEnumerable history)
            return last;

        foreach (var entry in history)
            if (entry != null && PluginInsides.Read(entry, "UID") is string who && PluginInsides.Read(entry, "Timestamp") is DateTime when &&
                PluginInsides.Read(entry, "Reason") is string reason && PauseOf(reason) is { } pause &&
                (!last.TryGetValue(who, out var other) || other.When < when.ToUniversalTime()))
                last[who] = (when.ToUniversalTime(), pause);
        return last;
    }

    private void SortOut(object pair, string uid, Dictionary<string, (DateTime When, AutoPause Pause)> pauses)
    {
        var known = pauses.TryGetValue(uid, out var last) || PluginInsides.Read(pair, "UserData") is { } user &&
            PluginInsides.Read(user, "Alias") is string { Length: > 0 } alias && pauses.TryGetValue(alias, out last);
        if (PluginInsides.Read(pair, "IsPaused") is not true)
        {
            _auto.Remove(uid);
            if (known && DateTime.UtcNow - last.When > PauseTakes)
                _over[uid] = last.When;
        }
        else if (known && (!_over.TryGetValue(uid, out var over) || last.When > over))
        {
            _auto[uid] = last.Pause;
        }
    }

    /// <summary>
    /// From the text Lightless writes for it, for example "VRAM threshold exceeded: 612.34 MB/550 MiB": the pair itself has
    /// no numbers anymore once it is paused.
    /// </summary>
    public static AutoPause? PauseOf(string text)
    {
        PauseReason? reason = text.StartsWith("VRAM", StringComparison.Ordinal) ? PauseReason.Vram
            : text.StartsWith("Triangle", StringComparison.Ordinal) ? PauseReason.Triangles
            : text.StartsWith("Height", StringComparison.Ordinal) ? PauseReason.Height
            : null;
        if (reason is not { } why)
            return null;

        // Written the way of the computer's language, but never with anything between the thousands.
        var number = Regex.Match(text, @": *(\d+(?:[.,]\d+)?) *([KMG]?)");
        if (why == PauseReason.Height || !number.Success ||
            !double.TryParse(number.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
            return new AutoPause(why, null);

        return new AutoPause(why, why == PauseReason.Triangles
            ? new ModLoad(-1, -1, (long)size)
            : new ModLoad(-1, (long)(size * Math.Pow(1024, " KMG".IndexOf(number.Groups[2].Value.PadLeft(1)[0]))), -1));
    }

    /// <summary>Lightless has a call that does both, for the button in its own notification.</summary>
    protected override bool LetPlay(SyncedPair pair, PauseReason reason)
    {
        var add = _pausing?.GetType().GetMethod("AddPerformanceWhitelist");
        if (add?.GetParameters() is not { Length: 2 } wants || !wants[1].ParameterType.IsEnum ||
            PluginInsides.Read(pair.Pair, "UserData") is not { } user || !wants[0].ParameterType.IsInstanceOfType(user) ||
            !Enum.TryParse(wants[1].ParameterType, reason == PauseReason.Height ? "Height" : "Performance", out var list))
            return false;

        add.Invoke(_pausing, [user, list]);
        return true;
    }

    protected override string DressMethod => "ApplyLastReceivedData";

    protected override bool Send(object user, bool paused)
    {
        if (_mediator?.GetType() is not { } type || type.Assembly.GetType(paused ? PauseMessageType : UnpauseMessageType) is not { } message ||
            type.GetMethod("Publish") is not { } publish)
            return false;

        publish.MakeGenericMethod(message).Invoke(_mediator, [Activator.CreateInstance(message, user)]);
        return true;
    }

    protected override SyncedPair Describe(object pair)
    {
        var paused = PluginInsides.Read(pair, "IsPaused") is true;
        var load = paused ? null : ModLoad.Of(pair);
        object? line = null;
        string? warning = null;
        object? sound = null;
        try
        {
            if (_buttons is { } buttons && EntryOf(pair) is { } entry)
            {
                line = buttons.Line.Invoke(["Spotter", 0, entry, null]);
                sound = PluginInsides.Read(entry, "RecentSoundActivity");
                if (load != null)
                    warning = Warning(entry, load);
            }
        }
        catch (Exception ex)
        {
            // The sizes are still worth showing.
            Problem($"What Lightless shows about a pair could not be read: {PluginInsides.Reason(ex)}");
        }

        var uid = UidOf(pair);
        return new SyncedPair(Kind, pair, uid, false, paused, load, warning, line, PausedYou(pair), paused ? _auto.GetValueOrDefault(uid) : null,
            Sounds.Of(uid, sound == null ? null : PluginInsides.Read(sound, "LastObservedAtUtc") as DateTime?,
                sound != null && PluginInsides.Read(sound, "IsCurrentlyPlaying") is true, DateTime.UtcNow));
    }

    protected override float? Draw(SyncedPair pair)
    {
        if (_buttons is not { } buttons || pair.Line == null)
            return null;

        // Once per frame is enough: all lines go to the same window.
        if (_borrowed == null)
        {
            _borrowed = (buttons, buttons.Measured.GetValue(buttons.Window));
            buttons.Prepare.Invoke(buttons.Window, [true]);
        }

        return buttons.Draw.Invoke(buttons.Window, [pair.Line, false]) is float left ? left : null;
    }

    public override void EndButtons()
    {
        if (_borrowed is not { } borrowed)
            return;

        _borrowed = null;
        borrowed.Of.Measured.SetValue(borrowed.Of.Window, borrowed.Measured);
    }

    protected override void LetGo()
    {
        _pairs = null;
        _all = null;
        _pairByUid = null;
        _limits = null;
        _pausing = null;
        _mediator = null;
        _buttons = null;
        _wanted.Clear();
        _entries.Clear();
    }

    protected override void Find(IServiceProvider services, Assembly assembly)
    {
        var pairsType = assembly.GetType(PairsType);
        var pairs = pairsType == null ? null : services.GetService(pairsType);
        if (!ReferenceEquals(pairs, _pairs))
            LetGo();

        _pairs = pairs;
        _all ??= pairsType?.GetMethod("EnumeratePairs", Any, Type.EmptyTypes);
        _pairByUid ??= pairsType?.GetMethod("GetPairByUID", Any, [typeof(string)]);
        if (_pairs == null || _all == null)
        {
            Problem("Lightless's list of pairs was not found, so its own address list is used, without mod sizes and buttons.");
            return;
        }

        _limits ??= assembly.GetType(LimitsType) is { } limitsType ? services.GetService(limitsType) : null;
        _pausing ??= assembly.GetType(PausingType) is { } pausingType ? services.GetService(pausingType) : null;
        _mediator ??= assembly.GetType(MediatorType) is { } mediatorType ? services.GetService(mediatorType) : null;
        if (_limits == null)
            Problem("Whom Lightless paused because of your limits was not found, so none of its pairs show as auto-paused.");
        FindButtons(services, assembly);
    }

    /// <summary>Lightless decides who gets a warning, by your settings there. This only tells what it is about.</summary>
    private string? Warning(object entry, ModLoad load)
    {
        if (_buttons is not { Limits: { } service } buttons || PluginInsides.Read(service, "Current") is not { } limits ||
            buttons.Performance.Invoke(buttons.Factory, [entry]) is not { } performance || PluginInsides.Read(performance, "Warning") == null)
            return null;

        return load.Over(limits) ?? "Taller than the threshold you set";
    }

    /// <summary>Lightless draws from an entry that says how things were a moment ago, for example when the last sound was.</summary>
    private object? EntryOf(object pair)
    {
        // Somebody who is paused is not among those around.
        if (!_entries.ContainsKey(pair))
            ReadEntries([pair]);
        return _entries.GetValueOrDefault(pair);
    }

    /// <summary>For everyone at once: Lightless goes through all pairs you have for this, however few are wanted.</summary>
    protected override void Expect(IReadOnlyCollection<(nint Address, object Pair)> around)
    {
        _entries.Clear();
        try
        {
            if (around.Count > 0)
                ReadEntries(around.Select(a => a.Pair));
        }
        catch (Exception ex)
        {
            Problem($"What Lightless shows about its pairs could not be read: {PluginInsides.Reason(ex)}");
        }
    }

    private void ReadEntries(IEnumerable<object> pairs)
    {
        if (_buttons is not { } buttons)
            return;

        _wanted.UnionWith(pairs);
        try
        {
            var view = buttons.View.Invoke(buttons.Views, null);
            if (buttons.Entries.Invoke(buttons.Factory, [view, buttons.Options, buttons.Include]) is not IEnumerable entries)
                return;

            foreach (var entry in entries)
                if (PluginInsides.Read(entry, "DisplayEntry") is { } shown && PluginInsides.Read(shown, "Pair") is { } pair)
                    _entries[pair] = entry;
        }
        finally
        {
            _wanted.Clear();
        }
    }

    private bool IsWanted(object pair) => _wanted.Contains(pair);

    /// <summary>
    /// The windows belong to a scope that starts when you log in, so the main window is taken from there: a new scope would
    /// make a second set of them.
    /// </summary>
    private void FindButtons(IServiceProvider services, Assembly assembly)
    {
        var windowType = assembly.GetType(WindowType);
        var mainType = assembly.GetType(MainType);
        if (windowType?.BaseType == null || mainType == null || !PluginInsides.HasField(mainType, LifecycleField))
        {
            _buttons = null;
            Problem("What draws Lightless's buttons was not found, so they are left out.");
            return;
        }

        object? window = null;
        try
        {
            if (services.GetService(mainType) is { } main && PluginInsides.Field(main, LifecycleField) is { } lifecycle &&
                PluginInsides.Field(lifecycle, ScopeField) is { } scope && PluginInsides.Read(scope, "ServiceProvider") is IServiceProvider scoped &&
                scoped.GetService(typeof(IEnumerable<>).MakeGenericType(windowType.BaseType)) is IEnumerable windows)
                window = windows.Cast<object>().FirstOrDefault(windowType.IsInstanceOfType);
        }
        catch (ObjectDisposedException)
        {
            // Logged out just now.
        }

        if (window == null)
        {
            _buttons = null;
            return;
        }

        if (ReferenceEquals(_buttons?.Window, window))
            return;

        try
        {
            _buttons = ButtonsOf(window, windowType);
        }
        catch (AmbiguousMatchException)
        {
            _buttons = null;
        }

        if (_buttons == null)
            Problem("Lightless's buttons were not found, so they are left out.");
    }

    private Buttons? ButtonsOf(object window, Type type)
    {
        var prepare = type.GetMethod("CaptureCompactPairListDrawSettings", Any, [typeof(bool)]);
        var measured = type.GetField("_compactPairListDrawState", Any);
        var draw = type.GetMethod("DrawCompactPairRight", Any);
        var factory = PluginInsides.Field(window, "_pairUiEntryFactory");
        var views = PluginInsides.Field(window, "_pairUiService");
        var entries = factory?.GetType().GetMethod("GetEntries", Any);
        var performance = factory?.GetType().GetMethod("GetPerformance", Any);
        var view = views?.GetType().GetMethod("GetSnapshot", Any, Type.EmptyTypes);
        if (prepare == null || measured == null || draw == null || factory == null || views == null || entries == null ||
            performance == null || view == null || draw.ReturnType != typeof(float) || performance.GetParameters().Length != 1)
            return null;

        var drawWants = draw.GetParameters();
        var entriesWant = entries.GetParameters();
        if (drawWants.Length != 2 || drawWants[1].ParameterType != typeof(bool).MakeByRefType() || entriesWant.Length != 3 ||
            !typeof(Delegate).IsAssignableFrom(entriesWant[2].ParameterType))
            return null;

        // A line is made of an id, how far it is indented, the entry, and the syncshell it is listed under.
        var line = Array.Find(drawWants[0].ParameterType.GetConstructors(), c => c.GetParameters().Length == 4);
        // Which parts an entry should have: sounds, and the notes and syncshells.
        var options = Array.Find(entriesWant[1].ParameterType.GetConstructors(), c => c.GetParameters().Length == 2)?.Invoke([true, true]);
        if (line == null || options == null)
            return null;

        var include = Delegate.CreateDelegate(entriesWant[2].ParameterType, this, typeof(LightlessPairs).GetMethod(nameof(IsWanted), Any)!);
        return new Buttons(window, prepare, measured, draw, line, factory, entries, performance, views, view, options, include,
            PluginInsides.Field(window, "_playerPerformanceConfig"));
    }
}
