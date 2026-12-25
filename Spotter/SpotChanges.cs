using System;
using System.Collections.Generic;

namespace Spotter;

/// <summary>Things that are looked at again and again, and go to the log only when they are not what they were.</summary>
public sealed class SpotChanges(Action<string> log)
{
    private readonly Dictionary<string, string> _last = new(StringComparer.Ordinal);

    public void Now(string about, string state)
    {
        if (_last.TryGetValue(about, out var before) && before == state)
            return;

        _last[about] = state;
        log($"{about}: {state}.");
    }
}
