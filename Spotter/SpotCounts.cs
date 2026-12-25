using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>One line for the log about how many people Spotter sees. Never who.</summary>
public static class SpotCounts
{
    /// <param name="players">Everyone around you.</param>
    /// <param name="listed">The lines of the list.</param>
    public static string Text(uint zone, IReadOnlyCollection<SpotEntry> players, IReadOnlyCollection<SpotEntry> listed)
    {
        var kinds = string.Join(", ", players.GroupBy(p => p.Kind).OrderBy(g => g.Key).Select(g => $"{SpotKinds.Label(g.Key)} {g.Count()}"));
        return $"Zone {zone}: {players.Count} players around{(kinds.Length > 0 ? $" ({kinds})" : string.Empty)}, " +
               $"{players.Count(p => p.Sync?.Load != null)} with mod sizes, {players.Count(p => p.HasProfile)} with a profile, " +
               $"{players.Count(p => p.Sync is { Paused: true })} paused, {players.Count(p => p.Sync is { Paused: false, HeldBack: true })} held back, {players.Count(p => p.Sync is { Auto: not null })} of both because of your limits, {players.Count(p => p.Targeting)} targeting you, " +
               $"{players.Count(p => p.Sound is { Playing: true })} playing a modded sound and {players.Count(p => p.Sound is { Playing: false })} who did before. " +
               $"{listed.Count} lines in the list, {listed.Count(p => p.Kind == SpotKind.Npc)} of them NPCs.";
    }
}
