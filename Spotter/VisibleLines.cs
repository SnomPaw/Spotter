using System;

namespace Spotter;

/// <summary>Which lines of a long list are on the screen, so only those are drawn.</summary>
public static class VisibleLines
{
    /// <param name="step">From the top of one line to the top of the next.</param>
    /// <param name="scrolled">How much of the list is above the window.</param>
    /// <param name="height">Of the window.</param>
    /// <returns>The first line to draw and the one after the last.</returns>
    public static (int First, int End) Of(int count, float step, float scrolled, float height)
    {
        if (count <= 0 || step <= 0f)
            return (0, 0);

        var first = Math.Clamp((int)MathF.Floor(scrolled / step), 0, count);
        return (first, Math.Clamp((int)MathF.Ceiling((scrolled + height) / step), first, count));
    }
}
