using System;

namespace Spotter;

/// <summary>
/// Which part of a sound is picked, and which part of it can be seen, both in seconds. For cutting it with the mouse.
/// </summary>
public sealed class ClipView
{
    public const double Shortest = 0.05;
    public const double Longest = 30;

    /// <summary>What can be seen at least, however far you zoom in.</summary>
    private const double Closest = 0.25;

    private enum Grip
    {
        None,
        From,
        To,
        Both
    }

    private Grip _grip;
    private double _hold;

    public double Length { get; }
    public double From { get; private set; }
    public double To { get; private set; }
    public double Left { get; private set; }
    public double Right { get; private set; }

    /// <param name="from">What was picked before.</param>
    public ClipView(double length, double from = 0, double to = 0)
    {
        Length = length;
        Right = length;
        // Of a whole song most of it is not wanted, so there is something to begin with.
        if (to <= from || from >= length)
            (from, to) = (0, length <= 10 ? length : 5);
        From = Math.Clamp(from, 0, length);
        To = Math.Clamp(to, From, Math.Min(length, From + Longest));
    }

    public double Picked => To - From;

    /// <summary>The start is set. The end only moves when it has to.</summary>
    public void SetFrom(double seconds)
    {
        From = Math.Clamp(seconds, 0, Math.Max(0, Length - Shortest));
        To = Math.Clamp(To, Math.Min(Length, From + Shortest), Math.Min(Length, From + Longest));
    }

    /// <summary>The same the other way round.</summary>
    public void SetTo(double seconds)
    {
        To = Math.Clamp(seconds, Math.Min(Length, Shortest), Length);
        From = Math.Clamp(From, Math.Max(0, To - Longest), Math.Max(0, To - Shortest));
    }

    /// <summary>The mouse was pressed: it takes the end that is close, or all of it, or else the end that is closer comes to it.</summary>
    /// <param name="close">How far from an end still takes it.</param>
    public void Press(double at, double close)
    {
        double from = Math.Abs(at - From), to = Math.Abs(at - To);
        if (Math.Min(from, to) <= close)
            _grip = from < to || from == to && at < From ? Grip.From : Grip.To;
        else if (at > From && at < To)
            _grip = Grip.Both;
        else
            _grip = at < From ? Grip.From : Grip.To;
        _hold = at - From;
        if (_grip != Grip.Both)
            Drag(at);
    }

    /// <summary>The mouse is there now. An end does not push the other one away.</summary>
    public void Drag(double at)
    {
        switch (_grip)
        {
            case Grip.From:
                From = Math.Clamp(at, Math.Max(0, To - Longest), Math.Max(0, To - Shortest));
                break;
            case Grip.To:
                To = Math.Clamp(at, Math.Min(Length, From + Shortest), Math.Min(Length, From + Longest));
                break;
            case Grip.Both:
                var picked = Picked;
                From = Math.Clamp(at - _hold, 0, Length - picked);
                To = From + picked;
                break;
        }
    }

    public void LetGo() => _grip = Grip.None;

    /// <summary>What is under the mouse stays there.</summary>
    /// <param name="steps">Of the mouse wheel: up is closer.</param>
    public void Zoom(double at, float steps)
    {
        var now = Right - Left;
        var size = Math.Clamp(now * Math.Pow(0.8, steps), Math.Min(Closest, Length), Length);
        Left = Math.Clamp(at - (at - Left) * size / now, 0, Length - size);
        Right = Left + size;
    }

    /// <summary>A time as it is written for people: 1:05.32.</summary>
    public static string Time(double seconds)
    {
        var hundredths = (long)Math.Round(seconds * 100);
        return FormattableString.Invariant($"{hundredths / 6000}:{hundredths / 100 % 60:00}.{hundredths % 100:00}");
    }
}
