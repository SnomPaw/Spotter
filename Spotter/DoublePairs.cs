using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>Somebody Spotter paused in one sync plugin because you have them in the other one too. Kept in the settings.</summary>
public sealed class DoublePause
{
    /// <summary>Where they are paused.</summary>
    public SpotKind Plugin { get; set; }
    public string Uid { get; set; } = string.Empty;

    /// <summary>Their id in the plugin where they go on.</summary>
    public string KeptUid { get; set; } = string.Empty;

    /// <summary>The <see cref="SpotEntry.Key"/> of their character.</summary>
    public string Person { get; set; } = string.Empty;
}

/// <summary>Somebody around you, with what each of the two plugins has of them right now.</summary>
/// <param name="First">Of the two of you, you are the one who acts first. For them it is the other way around.</param>
public readonly record struct BothPairs(string Person, bool First, SyncedPair? PlayerSync, SyncedPair? Lightless)
{
    public SyncedPair? In(SpotKind plugin) => plugin == SpotKind.PlayerSync ? PlayerSync : Lightless;
}

/// <summary>What the sync plugins can be asked and told.</summary>
public interface IPairSwitch
{
    /// <summary>Null when the plugin does not know them, for example while it is not connected.</summary>
    bool? IsPaused(SpotKind plugin, string uid);

    bool SetPaused(SpotKind plugin, string uid, bool paused);

    /// <summary>Your limits paused them, or you blocked them there, so they should not come back through the other plugin.</summary>
    bool StaysHidden(SpotKind plugin, string uid);

    /// <summary>True while the plugin is connected, false when you turned it off, and null for anything else, like a lost connection.</summary>
    bool? IsOn(SpotKind plugin);

    /// <summary>They are not connected to that plugin themselves. Not for a pair that is paused, also when it was them.</summary>
    bool IsOffline(SpotKind plugin, string uid);

    /// <summary>Puts their mods on them again: the other plugin undoes the whole look of somebody it pauses.</summary>
    void Dress(SyncedPair pair);
}

/// <summary>
/// Pauses people in one sync plugin who are paired with you in another one too, so their mods are only loaded once, and
/// lets them play there again when the other one does not have them anymore. A pause goes to the server and counts for both
/// sides, so this only sends a few at a time, and gives up on somebody it does not work for.
/// </summary>
public sealed class DoublePairs(SpotterSettings settings, IPairSwitch plugins, Action save, Action<string> log)
{
    /// <summary>After something was sent. PlayerSync itself sends four a second when it has many.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);
    private const int MostAtOnce = 4;

    /// <summary>
    /// Whoever comes near is paused at once, before much of their mods is downloaded twice. But if both of you use this with
    /// another choice, both would pause and nothing would be left. So one of you waits, and mostly sees by then that it is
    /// done. If not, both notice that they are missing and start again.
    /// </summary>
    private static readonly TimeSpan SecondWaits = TimeSpan.FromSeconds(3);

    /// <summary>For the plugin that stays to put their mods on them. Long, since those can be big.</summary>
    private static readonly TimeSpan LoadTakes = TimeSpan.FromMinutes(3);

    /// <summary>A sync plugin needs a moment after a change of the zone or when it connects again.</summary>
    private static readonly TimeSpan MissingFor = TimeSpan.FromSeconds(30);

    /// <summary>
    /// When the plugin is connected and says that they are no pair anymore, for example because you left a syncshell or turned
    /// off ZoneSync, or when you turned off the plugin itself.
    /// </summary>
    private static readonly TimeSpan DroppedFor = TimeSpan.FromSeconds(5);

    /// <summary>
    /// When they turned it off. The pause of the one of you who has it holds back both, and theirs cannot take it away, so
    /// this should not take long. Turning it off and on again takes 5 seconds, and nobody should be swapped for that.
    /// </summary>
    private static readonly TimeSpan OfflineFor = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Only then the short wait counts for somebody who is no pair anymore: after a change of the zone, ZoneSync has both of
    /// you join again, each after a delay of 10 seconds or more.
    /// </summary>
    private static readonly TimeSpan SettledAfter = TimeSpan.FromMinutes(1);

    /// <summary>For the answer of the server.</summary>
    private static readonly TimeSpan AnswerTakes = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DressAfter = TimeSpan.FromSeconds(3);
    private const int MostPauses = 3;

    private readonly Dictionary<string, DateTime> _both = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _missing = new(StringComparer.Ordinal);

    /// <summary>The same for those where it is known why, so there is less to wait for.</summary>
    private readonly Dictionary<string, (Reason Why, DateTime Since)> _dropped = new(StringComparer.Ordinal);

    /// <summary>Whom you paused in the plugin that stays, and since when.</summary>
    private readonly Dictionary<string, DateTime> _byYou = new(StringComparer.Ordinal);

    /// <summary>Since when people are around you.</summary>
    private readonly Dictionary<string, DateTime> _near = new(StringComparer.Ordinal);

    /// <summary>How many of those who are paused are around you, and how many of them the plugin that stays has.</summary>
    private (int Near, int Kept) _counts;

    /// <summary>Who has nothing on yet from the plugin that stays, and since when.</summary>
    private readonly Dictionary<string, DateTime> _bare = new(StringComparer.Ordinal);

    /// <summary>Their mods from the plugin that stays were on them once, so it works.</summary>
    private readonly HashSet<string> _works = new(StringComparer.Ordinal);

    /// <summary>When something was asked for last, by plugin and id, and what.</summary>
    private readonly Dictionary<string, (DateTime When, bool Pause)> _asked = new(StringComparer.Ordinal);

    /// <summary>Who has to be dressed again, and when.</summary>
    private readonly Dictionary<string, DateTime> _dress = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _pauses = new(StringComparer.Ordinal);

    /// <summary>You resumed them yourself, or it did not work: not again until this is turned on anew.</summary>
    private readonly HashSet<string> _leaveAlone = new(StringComparer.Ordinal);
    private DateTime _next;

    /// <summary>Why the plugin that stays does not have somebody.</summary>
    private enum Reason
    {
        NoPair,
        TheyAreOffline,
        TurnedOff,
    }

    private (bool On, SpotKind Keep) _choice;

    /// <summary>For the log, or null when there is nothing to say.</summary>
    public string? Status
        => !settings.PauseDoubles && settings.DoublePaused.Count == 0 ? null
            : $"People you have twice: {settings.DoublePaused.Count} paused, {_counts.Near} of them around you, and {SpotKinds.Label(_choice.Keep)} has {_counts.Kept} of those. {_leaveAlone.Count} left alone.";

    /// <summary>Where they are paused, or null.</summary>
    public SpotKind? PausedIn(string person)
    {
        foreach (var held in settings.DoublePaused.Values)
            if (held.Person == person)
                return held.Plugin;
        return null;
    }

    /// <summary>Everyone around you, each time that was read.</summary>
    public void Look(IReadOnlyCollection<BothPairs> around, DateTime now)
    {
        if (now < _next && _next - now <= Every)
            return;

        var keep = settings.KeepSync == SpotKind.Lightless ? SpotKind.Lightless : SpotKind.PlayerSync;
        var choice = (settings.PauseDoubles, keep);
        if (choice != _choice)
        {
            _choice = choice;
            _leaveAlone.Clear();
            _pauses.Clear();
            _both.Clear();
            _bare.Clear();
            _works.Clear();
        }

        if (!settings.PauseDoubles && settings.DoublePaused.Count == 0)
            return;

        var people = new Dictionary<string, BothPairs>(StringComparer.Ordinal);
        foreach (var person in around)
            people[person.Person] = person;
        foreach (var gone in _near.Keys.Where(p => !people.ContainsKey(p)).ToList())
            _near.Remove(gone);
        foreach (var person in people.Keys)
            _near.TryAdd(person, now);
        var paused = settings.DoublePaused.Values.Where(h => people.ContainsKey(h.Person)).ToList();
        _counts = (paused.Count, paused.Count(h => people[h.Person].In(keep) != null));
        Dress(people, keep, now);
        var sent = LookAtPaused(people, keep, now);
        if (settings.PauseDoubles)
            sent = LookForNew(people, keep, now, sent);
        if (sent > 0)
            _next = now + Every;
    }

    private void Dress(Dictionary<string, BothPairs> people, SpotKind keep, DateTime now)
    {
        foreach (var (person, when) in _dress.ToList())
        {
            if (now < when)
                continue;

            _dress.Remove(person);
            if (people.TryGetValue(person, out var here) && here.In(keep) is { Apart: false, Load: not null } pair)
                plugins.Dress(pair);
        }
    }

    /// <summary>Gives how many were sent something.</summary>
    private int LookAtPaused(Dictionary<string, BothPairs> people, SpotKind keep, DateTime now)
    {
        var sent = 0;
        foreach (var (key, held) in settings.DoublePaused.ToList())
        {
            // Not connected right now, or not a pair anymore.
            if (plugins.IsPaused(held.Plugin, held.Uid) is not { } paused)
                continue;

            var asked = _asked.TryGetValue(key, out var last) && now - last.When < AnswerTakes ? last.Pause : (bool?)null;
            if (!paused)
            {
                if (asked == true)
                    continue;

                settings.DoublePaused.Remove(key);
                // Not because of us, so it was you, or the server did not take the pause.
                if (!last.Pause && last.When != default)
                    log($"Somebody goes on in {SpotKinds.Label(held.Plugin)} again.");
                else if (_missing.ContainsKey(held.Person) || _byYou.ContainsKey(held.Person))
                    // You were quicker. If they are there twice again later, that is as new as the first time.
                    log($"Somebody goes on in {SpotKinds.Label(held.Plugin)} again: you resumed them yourself, while {SpotKinds.Label(keep)} does not sync them.");
                else if (_leaveAlone.Add(held.Person))
                    log($"Somebody Spotter paused in {SpotKinds.Label(held.Plugin)} is not paused there, so they are left alone.");
                // To and fro as often as you like: only what goes wrong by itself has a limit.
                if (_byYou.ContainsKey(held.Person))
                    _pauses.Remove(held.Person);
                _asked.Remove(key);
                Found(held.Person);
                _bare.Remove(held.Person);
                save();
                continue;
            }

            // The pause is through.
            if (last.Pause && last.When != default)
            {
                _asked.Remove(key);
                _dress[held.Person] = now + DressAfter;
            }

            if (asked == false || !ShouldGoOn(held, people, keep, now) || sent >= MostAtOnce)
                continue;

            _asked[key] = (now, false);
            if (!plugins.SetPaused(held.Plugin, held.Uid, false))
                continue;

            sent++;
            var off = plugins.IsOn(keep) == false;
            var offline = !off && _dropped.TryGetValue(held.Person, out var why) && why.Why == Reason.TheyAreOffline;
            // That was one of you, so it does not count as something that goes wrong.
            if (off || offline)
                _pauses.Remove(held.Person);
            if (_byYou.ContainsKey(held.Person))
                log($"You paused somebody in {SpotKinds.Label(keep)}, so they are resumed in {SpotKinds.Label(held.Plugin)}.");
            else if (off)
                log($"{SpotKinds.Label(keep)} is turned off, so somebody is resumed in {SpotKinds.Label(held.Plugin)}.");
            else if (_missing.TryGetValue(held.Person, out var missing))
                log($"{SpotKinds.Label(keep)} has not had somebody for {(now - missing).TotalSeconds:0} s who is paused in {SpotKinds.Label(held.Plugin)}{(offline ? " (they are offline)" : string.Empty)}, so they are resumed there.");
        }

        return sent;
    }

    private bool ShouldGoOn(DoublePause held, Dictionary<string, BothPairs> people, SpotKind keep, DateTime now)
    {
        if (!settings.PauseDoubles || held.Plugin == keep)
            return true;

        // Nothing is known about somebody who is not here.
        var paused = plugins.IsPaused(keep, held.KeptUid);
        if (!people.TryGetValue(held.Person, out var here) || plugins.StaysHidden(keep, held.KeptUid))
        {
            Found(held.Person);
            _bare.Remove(held.Person);
            return false;
        }

        // You want to try the other one, for example because this one is slow. Not at once, since the plugins say a moment
        // later why somebody is paused.
        if (paused == true)
        {
            _missing.Remove(held.Person);
            _dropped.Remove(held.Person);
            _bare.Remove(held.Person);
            _byYou.TryAdd(held.Person, now);
            return now - _byYou[held.Person] >= DroppedFor;
        }

        _byYou.Remove(held.Person);
        if (here.In(keep) is { } pair && (!pair.HeldBack || pair.Auto != null))
        {
            Found(held.Person);
            return HasNothingOn(held.Person, here.In(keep), keep, now);
        }

        _bare.Remove(held.Person);
        _missing.TryAdd(held.Person, now);
        // Not there because it lost its connection is something else than not a pair anymore.
        Reason? why = plugins.IsOn(keep) switch
        {
            false => Reason.TurnedOff,
            true when paused == null => Reason.NoPair,
            true when plugins.IsOffline(keep, held.KeptUid) => Reason.TheyAreOffline,
            _ => null,
        };
        if (why is not { } reason)
            _dropped.Remove(held.Person);
        else if (!_dropped.TryGetValue(held.Person, out var before) || before.Why != reason)
            _dropped[held.Person] = (reason, now);
        return now - _missing[held.Person] >= MissingFor || _dropped.TryGetValue(held.Person, out var dropped) && dropped.Why switch
        {
            Reason.TurnedOff => now - dropped.Since >= DroppedFor,
            Reason.TheyAreOffline => now - dropped.Since >= OfflineFor,
            _ => now - dropped.Since >= DroppedFor && _near.TryGetValue(held.Person, out var near) && dropped.Since - near >= SettledAfter,
        };
    }

    private void Found(string person)
    {
        _missing.Remove(person);
        _dropped.Remove(person);
        _byYou.Remove(person);
    }

    /// <summary>
    /// They were paused before anything was on them, so it is only known later whether the plugin that stays works for them.
    /// If not, the other one gets another chance.
    /// </summary>
    private bool HasNothingOn(string person, SyncedPair? pair, SpotKind keep, DateTime now)
    {
        if (pair is not { Apart: false } || _works.Contains(person) || pair.Load != null && _works.Add(person))
        {
            _bare.Remove(person);
            return false;
        }

        _bare.TryAdd(person, now);
        if (now - _bare[person] < LoadTakes)
            return false;

        if (_leaveAlone.Add(person))
            log($"{SpotKinds.Label(keep)} put no mods on somebody you have twice, so they are left alone.");
        return true;
    }

    /// <summary>Gives how many were sent something, with those from before.</summary>
    private int LookForNew(Dictionary<string, BothPairs> people, SpotKind keep, DateTime now, int sent)
    {
        var other = keep == SpotKind.PlayerSync ? SpotKind.Lightless : SpotKind.PlayerSync;
        foreach (var gone in _both.Keys.Where(p => !people.ContainsKey(p)).ToList())
            _both.Remove(gone);
        foreach (var here in people.Values)
        {
            if (here.In(keep) is not { Apart: false, Uid.Length: > 0 } kept ||
                here.In(other) is not { Apart: false, Uid.Length: > 0 } twice || _leaveAlone.Contains(here.Person))
            {
                _both.Remove(here.Person);
                continue;
            }

            var key = $"{other}:{twice.Uid}";
            if (settings.DoublePaused.ContainsKey(key))
                continue;

            _both.TryAdd(here.Person, now);
            if (sent >= MostAtOnce || !here.First && now - _both[here.Person] < SecondWaits)
                continue;

            _both.Remove(here.Person);
            var times = _pauses[here.Person] = _pauses.GetValueOrDefault(here.Person) + 1;
            if (times > MostPauses || !plugins.SetPaused(other, twice.Uid, true))
            {
                _leaveAlone.Add(here.Person);
                log($"Somebody you have twice is left alone: {(times > MostPauses ? "they were paused and resumed too often" : $"{SpotKinds.Label(other)} could not pause them")}.");
                continue;
            }

            _asked[key] = (now, true);
            settings.DoublePaused[key] = new DoublePause { Plugin = other, Uid = twice.Uid, KeptUid = kept.Uid, Person = here.Person };
            log($"Somebody you have twice was paused in {SpotKinds.Label(other)}.");
            save();
            sent++;
        }

        return sent;
    }
}
