using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Spotter;

/// <summary>Someone you are paired with in a sync plugin.</summary>
/// <param name="Plugin">Which one.</param>
/// <param name="Pair">The plugin's own object for them.</param>
/// <param name="Paused">By you, or by the plugin for you because of your limits.</param>
/// <param name="Load">Null until their mods are on them.</param>
/// <param name="Warning">What is over the warning thresholds you set in that plugin, or null.</param>
/// <param name="Line">What the plugin needs to draw its buttons for them, if it is not the pair itself.</param>
/// <param name="HeldBack">You did not pause them, but they paused you, or the plugin leaves out their mods because of your limits.</param>
/// <param name="Sound">The last sound of their mods.</param>
/// <param name="Auto">Only when the plugin did that by itself, because of your limits.</param>
public sealed record SyncedPair(SpotKind Plugin, object Pair, string Uid, bool HasProfile, bool Paused, ModLoad? Load,
    string? Warning = null, object? Line = null, bool HeldBack = false,
    AutoPause? Auto = null, ModdedSound? Sound = null)
{
    /// <summary>Paired, but nothing is synced right now.</summary>
    public bool Apart => Paused || HeldBack;
}

/// <summary>
/// The pairs of one sync plugin and the buttons of its own list. These plugins offer no call for that, so this looks
/// inside them. If an update changes what is in there, the part that needs it is missing and the rest keeps working.
/// </summary>
public abstract class SyncPairs(SpotKind kind, string pluginName, Action<string> log)
{
    /// <summary>The plugin may have been reloaded, and the old one would only give old pairs.</summary>
    private const long LookAgainMs = 5000;

    private long _lookAgain;
    private bool _buttonsFailed;
    private bool _loaded;
    private string _lastProblem = string.Empty;

    public SpotKind Kind => kind;

    /// <summary>Kept also while the plugin is loaded again, until you log out.</summary>
    public SoundTimes Sounds { get; } = new();

    protected string Label { get; } = SpotKinds.Label(kind);

    /// <summary>The plugin's own buttons can be drawn.</summary>
    public bool HasButtons => ButtonsFound && !_buttonsFailed;

    /// <summary>For the log.</summary>
    public string Status => !_loaded ? "not loaded" : HasButtons ? "found, with its buttons" : "found, without its buttons";

    /// <summary>Every pair around you, by the address of their character.</summary>
    public Dictionary<nint, SyncedPair> Visible()
    {
        var found = new Dictionary<nint, SyncedPair>();
        try
        {
            FindPlugin();
            var around = new List<(nint Address, object Pair)>();
            foreach (var (address, pair) in Around())
                if (address != nint.Zero)
                    around.Add((address, pair));

            Expect(around);
            foreach (var (address, pair) in around)
                found[address] = Describe(pair);
        }
        catch (Exception ex)
        {
            Problem($"{Label}'s pairs could not be read: {PluginInsides.Reason(ex)}");
            LetGo();
            _lookAgain = Environment.TickCount64 + LookAgainMs;
        }

        return found;
    }

    /// <summary>
    /// Adds the character of everyone who was online, under the plugin's own mark for it: a paused pair counts as offline, and
    /// the server does not tell anymore who they are.
    /// </summary>
    /// <param name="known">Gets their id in the plugin.</param>
    public void AddCharacters(Dictionary<(SpotKind Plugin, string Mark), string> known)
    {
        try
        {
            foreach (var (mark, uid) in Characters())
                if (mark.Length > 0 && uid.Length > 0)
                    known[(Kind, mark.ToUpperInvariant())] = uid;
        }
        catch (Exception ex)
        {
            Problem($"Which characters {Label}'s pairs play could not be read, so some who are paused are not recognized: {PluginInsides.Reason(ex)}");
        }
    }

    /// <summary>What the sync plugins call a character: made from its number in the game.</summary>
    public static string MarkOf(ulong contentId)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contentId.ToString(CultureInfo.InvariantCulture))));

    /// <summary>
    /// Whether a Penumbra collection is the one a sync plugin made for this pair. PlayerSync calls them "Mare_" and Lightless
    /// "Lightless_", with the pair's id behind that. Other plugins use "Mare_" too, so only the id tells them apart.
    /// </summary>
    public static bool IsOutfitOf(string collection, string uid) => uid.Length > 0 && collection.EndsWith($"_{uid}", StringComparison.Ordinal);

    /// <summary>
    /// This pair if you paused them, else null. The plugins do not know which character a paused pair is, so somebody has to
    /// remember that from before.
    /// </summary>
    public SyncedPair? Paused(string uid)
    {
        try
        {
            return ByUid(uid) is { } pair && PluginInsides.Read(pair, "IsPaused") is true ? Describe(pair) : null;
        }
        catch (Exception ex)
        {
            Problem($"A paused {Label} pair could not be read: {PluginInsides.Reason(ex)}");
            return null;
        }
    }

    /// <summary>
    /// The plugin itself draws the right end of its line for this pair: menu, pause, permissions, last sound. It continues
    /// the current line, at the right edge of the current window. After the last one of a frame comes <see cref="EndButtons"/>.
    /// </summary>
    /// <returns>Where the icons begin, from the left of the window, or null when nothing could be drawn.</returns>
    public float? DrawButtons(SyncedPair pair)
    {
        if (!HasButtons)
            return null;

        try
        {
            return Draw(pair);
        }
        catch (Exception ex)
        {
            // Not again until the window is opened anew: failing halfway through a line every frame helps nobody.
            _buttonsFailed = true;
            Problem($"{Label}'s buttons could not be drawn, so they are left out: {PluginInsides.Reason(ex)}");
            return null;
        }
    }

    /// <summary>
    /// Makes an exception of your limits for somebody the plugin paused because of them, and lets them play again. The
    /// exception comes first, or they would be paused again right away.
    /// </summary>
    public bool Resume(SyncedPair pair)
    {
        try
        {
            if (pair.Auto is { } auto && LetPlay(pair, auto.Reason))
                return true;

            Problem($"{Label} has no way anymore to resume somebody it paused, so that button does nothing.");
        }
        catch (Exception ex)
        {
            Problem($"Somebody {Label} paused could not be resumed: {PluginInsides.Reason(ex)}");
        }

        return false;
    }

    /// <summary>Whether you paused this pair, or null when the plugin does not know them right now.</summary>
    public bool? IsPaused(string uid)
    {
        try
        {
            return ByUid(uid) is { } pair ? PluginInsides.Read(pair, "IsPaused") as bool? : null;
        }
        catch (Exception ex)
        {
            Problem($"Whether a {Label} pair is paused could not be read: {PluginInsides.Reason(ex)}");
            return null;
        }
    }

    /// <summary>
    /// They are not connected to the plugin. A pair that is paused counts as offline too, but that is something else, so not
    /// for those.
    /// </summary>
    public bool IsOffline(string uid)
    {
        try
        {
            return ByUid(uid) is { } pair && PluginInsides.Read(pair, "IsOnline") is false && PluginInsides.Read(pair, "IsPaused") is false && !PausedYou(pair);
        }
        catch (Exception ex)
        {
            Problem($"Whether a {Label} pair is online could not be read: {PluginInsides.Reason(ex)}");
            return false;
        }
    }

    /// <summary>Your limits paused them, or you blocked them for good.</summary>
    public bool StaysHidden(string uid)
    {
        try
        {
            return IsBlocked(uid) || Paused(uid) is { Auto: not null };
        }
        catch (Exception ex)
        {
            Problem($"Why a {Label} pair is paused could not be read: {PluginInsides.Reason(ex)}");
            return true;
        }
    }

    /// <summary>
    /// True while the plugin is connected to its server, false when it was turned off there, and null for everything else, like
    /// a lost connection. Looked up each time, so only for now and then.
    /// </summary>
    public bool? IsOn()
    {
        try
        {
            if (Array.Find(SyncPlugin.All, p => p.Kind == kind) is not { } plugin || PluginInsides.Services(pluginName, out var assembly) is not { } services ||
                assembly?.GetType(plugin.Connection) is not { } type || services.GetService(type) is not { } connection)
                return null;

            return SyncPlugin.StateOf(connection, out var word) == SyncState.On ? true : word == "Disconnected" ? false : null;
        }
        catch (Exception ex)
        {
            Problem($"Whether {Label} is connected could not be read: {PluginInsides.Reason(ex)}");
            return null;
        }
    }

    /// <summary>Pauses or resumes a pair like the button in the plugin does. False when that was not possible.</summary>
    public bool SetPaused(string uid, bool paused)
    {
        try
        {
            if (ByUid(uid) is { } pair && PluginInsides.Read(pair, "UserData") is { } user && Send(user, paused))
                return true;

            Problem($"{Label} has no way anymore to {(paused ? "pause" : "resume")} somebody.");
        }
        catch (Exception ex)
        {
            Problem($"Somebody could not be {(paused ? "paused" : "resumed")} in {Label}: {PluginInsides.Reason(ex)}");
        }

        return false;
    }

    /// <summary>Has the plugin put their mods on them again, also if it thinks that they are.</summary>
    public void Dress(SyncedPair pair)
    {
        try
        {
            if (pair.Pair.GetType().GetMethod(DressMethod) is { } dress && dress.GetParameters() is { Length: > 0 } wants && wants[0].ParameterType == typeof(bool))
                dress.Invoke(pair.Pair, [true, .. wants.Skip(1).Select(p => p.DefaultValue)]);
            else
                Problem($"{Label} has no way anymore to put somebody's mods on again.");
        }
        catch (Exception ex)
        {
            Problem($"{Label} could not put somebody's mods on again: {PluginInsides.Reason(ex)}");
        }
    }

    /// <summary>All buttons of this frame are drawn.</summary>
    public virtual void EndButtons()
    {
    }

    /// <summary>Keeps nothing of the plugin, so it can be unloaded.</summary>
    public void Forget()
    {
        LetGo();
        _lookAgain = 0;
        _buttonsFailed = false;
    }

    protected abstract bool ButtonsFound { get; }

    protected abstract IEnumerable<(nint Address, object Pair)> Around();

    protected abstract object? ByUid(string uid);

    /// <summary>For <see cref="AddCharacters"/>.</summary>
    protected abstract IEnumerable<(string Mark, string Uid)> Characters();

    /// <summary>Before <see cref="Describe"/> is called for all of these, for what is cheaper to ask once for everyone.</summary>
    protected virtual void Expect(IReadOnlyCollection<(nint Address, object Pair)> around)
    {
    }

    protected abstract SyncedPair Describe(object pair);

    protected abstract float? Draw(SyncedPair pair);

    /// <summary>Also of somebody who is no pair anymore.</summary>
    protected virtual bool IsBlocked(string uid) => false;

    /// <summary>For <see cref="SetPaused"/>: what the plugin's own button sends.</summary>
    protected abstract bool Send(object user, bool paused);

    /// <summary>The method of a pair for <see cref="Dress"/>. The first thing it wants is whether to do it in any case.</summary>
    protected abstract string DressMethod { get; }

    /// <summary>For <see cref="Resume"/>. False when something for it is missing, and then nothing was changed.</summary>
    protected virtual bool LetPlay(SyncedPair pair, PauseReason reason) => false;

    /// <summary>Looks for everything that is needed. What was found before is still there, unless the plugin was gone.</summary>
    protected abstract void Find(IServiceProvider services, System.Reflection.Assembly assembly);

    protected abstract void LetGo();

    protected static string UidOf(object pair)
        => PluginInsides.Read(pair, "UserData") is { } user ? PluginInsides.Read(user, "UID") as string ?? string.Empty : string.Empty;

    /// <summary>
    /// They paused you. Mostly the server says that they are offline then, and they are not among those around anymore, but
    /// that can come later or not at all.
    /// </summary>
    protected static bool PausedYou(object pair)
        => PluginInsides.Read(pair, "UserPair") is { } both && HasFlag(PluginInsides.Read(both, "OtherPermissions"), "Paused");

    /// <summary>Whether an enum of the plugin has the flag with this name.</summary>
    protected static bool HasFlag(object? value, string name)
        => value is Enum flags && Enum.TryParse(flags.GetType(), name, out var found) && found is Enum flag && flags.HasFlag(flag);

    protected void Problem(string text)
    {
        if (text == _lastProblem)
            return;

        _lastProblem = text;
        log(text);
    }

    private void FindPlugin()
    {
        var now = Environment.TickCount64;
        if (now < _lookAgain)
            return;

        _lookAgain = now + LookAgainMs;
        _loaded = false;
        var services = PluginInsides.Services(pluginName, out var assembly);
        _loaded = assembly != null;
        if (services != null && assembly != null)
        {
            Find(services, assembly);
            return;
        }

        LetGo();
        if (assembly != null)
            Problem($"{Label}'s services were not found.");
    }
}
