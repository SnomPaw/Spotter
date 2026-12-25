using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace Spotter;

/// <summary>Writes to the log which setting was changed, each time they are saved.</summary>
public sealed class SettingsWatch(SpotterSettings settings, Action<string> log)
{
    /// <summary>The windows have lines of their own in the log.</summary>
    private static readonly PropertyInfo[] Watched = typeof(SpotterSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public)
        .Where(p => p.CanWrite && p.Name is not (nameof(SpotterSettings.Open) or nameof(SpotterSettings.TargetsOpen) or nameof(SpotterSettings.OptionsOpen)
            or nameof(SpotterSettings.PausedOpen) or nameof(SpotterSettings.SearchOpen) or nameof(SpotterSettings.WordsOpen) or nameof(SpotterSettings.DotOpen)))
        .ToArray();

    private Dictionary<string, string> _last = Read(settings);

    public void Saved()
    {
        var now = Read(settings);
        foreach (var (name, value) in now)
            if (_last[name] != value)
                log($"Setting {name}: {_last[name]} -> {value}");
        _last = now;
    }

    private static Dictionary<string, string> Read(SpotterSettings settings)
        => Watched.ToDictionary(p => p.Name, p => p.GetValue(settings) switch
        {
            // Only how many: what is in there belongs to other people.
            ICollection many => many.Count.ToString(CultureInfo.InvariantCulture),
            IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
            var value => value?.ToString() ?? "nothing"
        });
}
