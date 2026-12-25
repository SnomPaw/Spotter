using System;

namespace Spotter;

/// <summary>Moves softly between a window in use and one that is not.</summary>
public sealed class SpotFade
{
    private const float Seconds = 0.25f;

    /// <summary>1 in use, 0 not in use.</summary>
    private float _use = 1f;

    /// <summary>Once per frame.</summary>
    /// <param name="passed">Seconds since the last frame.</param>
    public void Step(bool inUse, float passed)
        => _use = Math.Clamp(_use + (inUse ? passed : -passed) / Seconds, 0f, 1f);

    /// <summary>How solid something is now. Fading never makes it more solid than it normally is.</summary>
    public float Now(float normal, float faded)
    {
        var low = Math.Min(normal, faded);
        return Math.Clamp(low + (normal - low) * _use, 0f, 1f);
    }
}
