using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>What became of somebody who had you as their target.</summary>
/// <param name="There">They are around.</param>
/// <param name="Model">Where the game has what it draws of them, or 0 while it draws nothing.</param>
/// <param name="Elsewhere">They have another target.</param>
public readonly record struct TargeterState(bool There, nint Model, bool Elsewhere);

/// <summary>
/// For the log: who stops to target you and does it again a moment later, and what happened to them in between. Mods that are
/// loaded again can look like that, and then it should not count as new.
/// </summary>
public sealed class TargetGaps
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);
    private const int MostLines = 20;

    private readonly Dictionary<ulong, Look> _looks = [];
    private int _lines;

    private sealed class Look
    {
        public DateTime Last;
        public nint Model;
        public bool Away;
        public bool Gone;
        public bool NotDrawn;
        public bool NewModel;
        public bool Elsewhere;
    }

    /// <summary>The lines for the log, without any names.</summary>
    /// <param name="targeting">Everyone who targets you now, and their model.</param>
    /// <param name="stateOf">Asked for those who did a moment ago.</param>
    public List<string> Update(IReadOnlyDictionary<ulong, nint> targeting, Func<ulong, TargeterState> stateOf, DateTime now)
    {
        var lines = new List<string>();
        foreach (var (id, look) in _looks.ToList())
        {
            if (targeting.ContainsKey(id))
                continue;

            if (now - look.Last > Longest)
            {
                _looks.Remove(id);
                continue;
            }

            var state = stateOf(id);
            look.Away = true;
            look.Gone |= !state.There;
            look.NotDrawn |= state.There && state.Model == 0;
            look.NewModel |= state.Model != 0 && look.Model != 0 && state.Model != look.Model;
            look.Elsewhere |= state.Elsewhere;
        }

        foreach (var (id, model) in targeting)
        {
            if (_looks.TryGetValue(id, out var look) && look.Away && _lines < MostLines)
            {
                look.NewModel |= model != 0 && look.Model != 0 && model != look.Model;
                lines.Add(FormattableString.Invariant($"Somebody who targeted you does again after {(now - look.Last).TotalSeconds:0.0} s: {What(look)}.") +
                          (++_lines == MostLines ? " No more of these are written until Spotter is loaded again." : string.Empty));
            }

            _looks[id] = new Look { Last = now, Model = model };
        }

        return lines;
    }

    private static string What(Look look)
    {
        var parts = new[]
        {
            look.Gone ? "they were gone" : null, look.NotDrawn ? "they were not drawn" : null, look.NewModel ? "they were drawn anew" : null,
            look.Elsewhere ? "they had another target" : null
        }.OfType<string>().ToList();
        return parts.Count > 0 ? string.Join(", ", parts) : "they only had no target";
    }
}
