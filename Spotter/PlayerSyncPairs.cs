using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Spotter;

/// <summary>PlayerSync's pairs, their profiles and the buttons of its own list.</summary>
/// <param name="audible">The files of all sounds the game plays: PlayerSync only knows when somebody's last one began.</param>
public sealed class PlayerSyncPairs(Action<string> log, Func<IReadOnlySet<string>>? audible = null) : SyncPairs(SpotKind.PlayerSync, "MareSempiterne", log)
{
    private const string PairsType = "MareSynchronos.PlayerData.Pairs.PairManager";
    private const string MediatorType = "MareSynchronos.Services.Mediator.MareMediator";
    private const string OpenMessageType = "MareSynchronos.Services.Mediator.ProfileOpenStandaloneMessage";
    private const string LimitsType = "MareSynchronos.MareConfiguration.PlayerPerformanceConfigService";
    private const string MainType = "MareSynchronos.MarePlugin";
    private const string ScopeField = "_runtimeServiceScope";
    /// <summary>It was moved in the versions after 1.15.6.4.</summary>
    private static readonly string[] ReasonsTypes =
    [
        "MareSynchronos.Services.ServerConfiguration.ServerConfigurationManager", "MareSynchronos.Services.Configuration.ServerConfigurationManager"
    ];

    private const string ExceptionsType = "MareSynchronos.Services.Configuration.PerformanceConfigurationManager";
    private const string PauseMessageType = "MareSynchronos.Services.Mediator.PauseMessage";
    private const string UnpauseMessageType = "MareSynchronos.Services.Mediator.UnPauseMessage";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string RowFactoryType = "MareSynchronos.UI.DrawEntityFactory";

    /// <summary>The list of pairs around you: its name in newer versions, then the one up to 1.15.6.4 and a bit later.</summary>
    private static readonly string[] VisiblePairsNames = ["EnumerateVisiblePairs", "GetVisiblePairs"];

    private readonly Dictionary<object, Row> _rows = new(ReferenceEqualityComparer.Instance);
    private object? _pairs;
    private MethodInfo? _visiblePairs;
    private MethodInfo? _pairByUid;
    private object? _mediator;
    private MethodInfo? _publish;
    private Type? _openMessage;
    private object? _limits;
    private object? _reasons;
    private MethodInfo? _reasonOf;
    private object? _exceptions;
    private Type? _pauseMessage;
    private Type? _unpauseMessage;
    private object? _rowFactory;
    private MethodInfo? _createRow;
    private MethodInfo? _drawButtons;
    private object?[] _drawArguments = [];

    /// <summary>What <paramref name="audible"/> said for this scan, once somebody had a sound.</summary>
    private IReadOnlySet<string>? _audible;

    /// <summary>One line of PlayerSync's own list.</summary>
    /// <param name="Checked">What was known about the pair when the line was last checked against their syncshells.</param>
    private sealed record Row(object Drawer, object? Groups, SyncedPair Checked);

    protected override bool ButtonsFound => _rowFactory != null && _createRow != null && _drawButtons != null;

    /// <summary>Opens the profile window, or closes it when it already shows this person, like the button in PlayerSync.</summary>
    public bool OpenProfile(SyncedPair pair)
    {
        try
        {
            if (_mediator == null || _publish == null || _openMessage == null)
                return false;

            _publish.Invoke(_mediator, [Activator.CreateInstance(_openMessage, pair.Pair)]);
            return true;
        }
        catch (Exception ex)
        {
            Problem($"The PlayerSync profile could not be opened: {PluginInsides.Reason(ex)}");
            LetGo();
            return false;
        }
    }

    protected override IEnumerable<(nint Address, object Pair)> Around()
    {
        if (_pairs == null || _visiblePairs?.Invoke(_pairs, null) is not IEnumerable pairs)
            yield break;

        foreach (var pair in pairs)
            if (pair != null && PluginInsides.Read(pair, "Address") is nint address)
                yield return (address, pair);
    }

    protected override object? ByUid(string uid) => _pairs == null ? null : _pairByUid?.Invoke(_pairs, [uid]);

    protected override IEnumerable<(string Mark, string Uid)> Characters()
    {
        // Everyone online, also far away.
        if (_pairs == null || PluginInsides.Field(_pairs, "_identToUserPairs") is not IDictionary online)
            yield break;

        foreach (DictionaryEntry one in online)
            if (one is { Key: string mark, Value: { } pair })
                yield return (mark, UidOf(pair));
    }

    protected override SyncedPair Describe(object pair)
    {
        var paused = PluginInsides.Read(pair, "IsPaused") is true;
        var load = paused ? null : ModLoad.Of(pair);
        // With "Filter pair data vs fully pausing", whoever is over the limits is only undressed instead of paused.
        var filtered = HasFlag(PluginInsides.Read(pair, "AppearanceFilterReasons"), "Threshold");
        var uid = UidOf(pair);
        PauseReason? reason = paused ? ReasonOf(uid) : filtered ? PauseReason.Filtered : null;
        return new SyncedPair(Kind, pair, uid, _publish != null && !paused && PluginInsides.Read(pair, "HasProfile") is true,
            paused, load, load == null ? null : Warning(pair, load),
            HeldBack: PausedYou(pair) || filtered, Auto: reason is { } why ? new AutoPause(why, ModLoad.Of(pair)) : null, Sound: SoundOf(pair, uid));
    }

    protected override void Expect(IReadOnlyCollection<(nint Address, object Pair)> around) => _audible = null;

    private ModdedSound? SoundOf(object pair, string uid)
    {
        var now = DateTime.UtcNow;
        var started = (PluginInsides.Read(pair, "LastLoadedSoundSinceRedrawTime") as DateTimeOffset?)?.UtcDateTime;
        var file = PluginInsides.Read(pair, "LastLoadedSoundSinceRedraw") as string;
        return Sounds.Of(uid, started, Sounds.IsPlaying(uid, file, started, started == null ? Silence : Audible(), now), now);
    }

    private static readonly IReadOnlySet<string> Silence = new HashSet<string>();

    private IReadOnlySet<string> Audible()
    {
        if (_audible != null)
            return _audible;

        try
        {
            return _audible = audible?.Invoke() ?? Silence;
        }
        catch (Exception ex)
        {
            Problem($"What the game plays right now could not be read, so nobody's sound counts as still playing: {ex.Message}");
            return _audible = Silence;
        }
    }

    /// <summary>PlayerSync keeps that also when the pair is gone: its "Block Pairing" pauses them and then removes the pair.</summary>
    protected override bool IsBlocked(string uid) => ReasonText(uid) == "Permanent";

    private string? ReasonText(string uid) => _reasons == null ? null : _reasonOf?.Invoke(_reasons, [uid])?.ToString();

    /// <summary>Null when it was not PlayerSync that paused them.</summary>
    private PauseReason? ReasonOf(string uid)
        => ReasonText(uid) switch
        {
            "ThresholdVram" => PauseReason.Vram,
            "ThresholdTriangles" => PauseReason.Triangles,
            "ThresholdHeight" => PauseReason.Height,
            _ => null
        };

    protected override bool LetPlay(SyncedPair pair, PauseReason reason)
    {
        if (_mediator == null || _unpauseMessage == null || PluginInsides.Read(pair.Pair, "UserData") is not { } user)
            return false;

        // The one for who is only filtered.
        var reapply = pair.Pair.GetType().GetMethod(DressMethod);
        if (reason == PauseReason.Filtered && reapply == null || !AddException(user, pair.Uid, reason == PauseReason.Height))
            return false;

        if (reason == PauseReason.Filtered)
            // The first is to do it even if nothing seems changed; newer versions have more, which can stay as they are.
            reapply!.Invoke(pair.Pair, [true, .. reapply.GetParameters().Skip(1).Select(p => p.DefaultValue)]);
        else
            Publish(_unpauseMessage, user, false);
        return true;
    }

    protected override string DressMethod => "ReapplyCachedData";

    protected override bool Send(object user, bool paused)
    {
        if (_mediator == null || (paused ? _pauseMessage : _unpauseMessage) is not { } message)
            return false;

        if (!paused)
        {
            Publish(message, user, false);
            return true;
        }

        // Who, why, for how long, and in newer versions more, which can stay as it is.
        var make = Array.Find(message.GetConstructors(), c => c.GetParameters() is { Length: >= 3 } p && p[0].ParameterType.IsInstanceOfType(user));
        if (make?.GetParameters() is not { } wants || !wants[1].ParameterType.IsEnum ||
            (Nullable.GetUnderlyingType(wants[2].ParameterType) ?? wants[2].ParameterType) is not { IsEnum: true } length ||
            !Enum.TryParse(wants[1].ParameterType, "Manual", out var reason) || !Enum.TryParse(length, "Indefinitely", out var always))
            return false;

        Publish(message, [user, reason, always, .. wants.Skip(3).Select(p => p.HasDefaultValue ? p.DefaultValue : null)]);
        return true;
    }

    private void Publish(Type message, params object?[] with)
        => _mediator!.GetType().GetMethod("Publish")!.MakeGenericMethod(message).Invoke(_mediator, [Activator.CreateInstance(message, with)]);

    /// <summary>PlayerSync's whitelist: up to 1.15.6.4 lists in its settings, and in newer versions behind one method.</summary>
    private bool AddException(object user, string uid, bool height)
    {
        if (uid.Length == 0)
            return false;

        var change = Array.Find(_exceptions?.GetType().GetMethods() ?? [], m => m.Name == "ChangeOverride" && m.GetParameters() is { Length: 4 } wants &&
                                                        wants[0].ParameterType.IsEnum && wants[1].ParameterType.IsInstanceOfType(user) &&
                                                        wants[2].ParameterType == typeof(bool) && wants[3].ParameterType == typeof(bool));
        if (change != null)
        {
            if (!Enum.TryParse(change.GetParameters()[0].ParameterType, height ? "AutoHeightPausing" : "AutoThresholdPausing", out var list))
                return false;

            change.Invoke(_exceptions, [list, user, true, true]);
            return true;
        }

        var save = _limits?.GetType().GetMethod("Save", Type.EmptyTypes);
        if (save == null || PluginInsides.Read(_limits!, "Current") is not { } limits ||
            PluginInsides.Read(limits, height ? "UIDsToIgnoreForHeightPausing" : "UIDsToIgnore") is not IList<string> uids)
            return false;

        if (!uids.Contains(uid))
            uids.Add(uid);
        save.Invoke(_limits, null);
        return true;
    }

    protected override float? Draw(SyncedPair pair)
        => _drawButtons!.Invoke(RowOf(pair).Drawer, _drawArguments) is float left ? left : null;

    protected override void LetGo()
    {
        _rows.Clear();
        _pairs = null;
        _visiblePairs = null;
        _pairByUid = null;
        _mediator = null;
        _publish = null;
        _openMessage = null;
        _limits = null;
        _reasons = null;
        _reasonOf = null;
        _exceptions = null;
        _pauseMessage = null;
        _unpauseMessage = null;
        _rowFactory = null;
        _createRow = null;
        _drawButtons = null;
    }

    protected override void Find(IServiceProvider services, Assembly assembly)
    {
        var pairsType = assembly.GetType(PairsType);
        var pairs = pairsType == null ? null : services.GetService(pairsType);
        if (!ReferenceEquals(pairs, _pairs))
            LetGo();

        _pairs = pairs;
        if (pairsType != null)
        {
            foreach (var name in VisiblePairsNames)
                _visiblePairs ??= pairsType.GetMethod(name, Type.EmptyTypes);
            _pairByUid ??= pairsType.GetMethod("GetPairByUID", [typeof(string)]);
        }

        _limits = assembly.GetType(LimitsType) is { } limitsType ? services.GetService(limitsType) : null;
        _openMessage = assembly.GetType(OpenMessageType);
        _pauseMessage = assembly.GetType(PauseMessageType);
        _unpauseMessage = assembly.GetType(UnpauseMessageType);
        _exceptions = assembly.GetType(ExceptionsType) is { } exceptionsType ? services.GetService(exceptionsType) : null;
        _reasons = ReasonsTypes.Select(t => assembly.GetType(t)).FirstOrDefault(t => t != null) is { } reasonsType ? services.GetService(reasonsType) : null;
        _reasonOf = _reasons?.GetType().GetMethod("GetPauseReasonForUid", Any, [typeof(string)]);
        if (assembly.GetType(MediatorType) is { } mediatorType && _openMessage != null)
        {
            _mediator = services.GetService(mediatorType);
            _publish = _mediator == null ? null : mediatorType.GetMethod("Publish")?.MakeGenericMethod(_openMessage);
        }

        if (_pairs == null || _visiblePairs == null)
            Problem("PlayerSync's list of pairs was not found, so its own address list is used, without profiles and buttons.");
        else if (_publish == null)
            Problem("PlayerSync's profile window was not found, so there are no profile buttons.");
        else if (_reasonOf == null)
            Problem("Why PlayerSync paused somebody was not found, so nobody shows as auto-paused.");

        FindButtons(services, assembly);
    }

    /// <summary>For the same people as the yellow sign in PlayerSync: not for those it should ignore or that you prefer.</summary>
    private string? Warning(object pair, ModLoad load)
    {
        if (_limits == null || PluginInsides.Read(_limits, "Current") is not { } limits || PluginInsides.Read(limits, "ShowPerformanceIndicator") is not true)
            return null;

        var text = load.Over(limits);
        if (text == null)
            return null;

        if (PluginInsides.Read(limits, "UIDsToIgnore") is IEnumerable<string> ignored && PluginInsides.Read(pair, "UserData") is { } user &&
            ignored.Any(i => i.Equals(PluginInsides.Read(user, "UID")) || i.Equals(PluginInsides.Read(user, "Alias"))))
            return null;

        var preferred = PluginInsides.Read(pair, "UserPair") is { } both && HasFlag(PluginInsides.Read(both, "OwnPermissions"), "Sticky");
        return preferred && PluginInsides.Read(limits, "WarnOnPreferredPermissionsExceedingThresholds") is not true ? null : text;
    }

    /// <summary>A line belongs to the pair and the syncshells they are in, so it is made anew when those change.</summary>
    private Row RowOf(SyncedPair synced)
    {
        // Everyone is described anew a few times a second, and checking the syncshells more often than that is wasted.
        var pair = synced.Pair;
        if (_rows.TryGetValue(pair, out var row) && ReferenceEquals(row.Checked, synced))
            return row;

        var groups = _pairs == null ? null : (PluginInsides.Read(_pairs, "PairsWithGroups") as IDictionary)?[pair];
        if (row != null && ReferenceEquals(row.Groups, groups))
        {
            row = row with { Checked = synced };
        }
        else
        {
            var list = groups ?? Activator.CreateInstance(_createRow!.GetParameters()[2].ParameterType);
            row = new Row(_createRow!.Invoke(_rowFactory, ["Spotter", pair, list, null])!, groups, synced);
        }

        _rows[pair] = row;
        return row;
    }

    /// <summary>
    /// What draws PlayerSync's list belongs to a scope that starts when you log in, so it is taken from there: a new scope
    /// would make a second set of its windows.
    /// </summary>
    private void FindButtons(IServiceProvider services, Assembly assembly)
    {
        object? factory = null;
        var factoryType = assembly.GetType(RowFactoryType);
        var mainType = assembly.GetType(MainType);
        if (factoryType == null || mainType == null || !PluginInsides.HasField(mainType, ScopeField))
        {
            Problem("What draws PlayerSync's buttons was not found, so they are left out.");
            return;
        }

        try
        {
            if (services.GetService(mainType) is { } main && PluginInsides.Field(main, ScopeField) is { } scope &&
                PluginInsides.Read(scope, "ServiceProvider") is IServiceProvider scoped)
                factory = scoped.GetService(factoryType);
        }
        catch (ObjectDisposedException)
        {
            // Logged out just now.
        }

        if (!ReferenceEquals(factory, _rowFactory))
            _rows.Clear();
        _rowFactory = factory;
        if (factory == null || _createRow != null)
            return;

        var create = factoryType.GetMethod("CreateDrawPair");
        var draw = create?.ReturnType.GetMethod("DrawRightSide", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var wanted = draw?.GetParameters() ?? [];
        // Newer versions want to know whether the pair is a DJ, for one more icon.
        if (create?.GetParameters().Length != 4 || draw == null || draw.ReturnType != typeof(float) ||
            Array.Exists(wanted, p => p.ParameterType != typeof(bool)))
        {
            Problem("PlayerSync's buttons were not found, so they are left out.");
            return;
        }

        _createRow = create;
        _drawButtons = draw;
        _drawArguments = Array.ConvertAll(wanted, _ => (object?)false);
    }
}
