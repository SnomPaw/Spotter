using System;
using System.IO;
using System.Text;

namespace Spotter;

/// <summary>A sound as plain numbers: 16 bits, one after the other for each channel.</summary>
public sealed class Pcm(short[] samples, int rate, int channels)
{
    /// <summary>At both ends of a part that was cut out, or it would click there.</summary>
    private const double FadeSeconds = 0.005;

    public short[] Samples { get; } = samples;
    public int Rate { get; } = rate;
    public int Channels { get; } = channels;

    private int Frames => Samples.Length / Channels;

    public double Seconds => (double)Frames / Rate;

    /// <summary>Only a part of it, with ends that do not click.</summary>
    public Pcm Cut(double from, double to)
    {
        var first = Place(from);
        var part = Samples[(first * Channels)..(Math.Max(first, Place(to)) * Channels)];
        var frames = part.Length / Channels;
        var fade = Math.Min((int)(FadeSeconds * Rate), frames / 2);
        for (var i = 0; i < fade; i++)
            for (var c = 0; c < Channels; c++)
            {
                var end = (frames - 1 - i) * Channels + c;
                part[i * Channels + c] = (short)(part[i * Channels + c] * i / fade);
                part[end] = (short)(part[end] * i / fade);
            }

        return new Pcm(part, Rate, Channels);
    }

    /// <summary>The same at another loudness, 1 for as it is. What gets too loud is cut off.</summary>
    public short[] At(float volume)
    {
        var quiet = new short[Samples.Length];
        for (var i = 0; i < quiet.Length; i++)
            quiet[i] = (short)Math.Clamp(Samples[i] * volume, short.MinValue, short.MaxValue);
        return quiet;
    }

    /// <summary>How loud it is, from 0 to 1, in each of so many equal steps between two times. To draw it.</summary>
    public float[] Peaks(double from, double to, int steps)
    {
        // Enough to see where something is, also when a step is a whole second.
        const int looks = 200;
        var peaks = new float[steps];
        for (var i = 0; i < steps; i++)
        {
            var first = Place(from + (to - from) * i / steps);
            var end = Math.Max(first + 1, Place(from + (to - from) * (i + 1) / steps));
            var skip = Math.Max(1, (end - first) / looks);
            var loudest = 0;
            for (var frame = first; frame < end && frame < Frames; frame += skip)
                for (var c = 0; c < Channels; c++)
                    loudest = Math.Max(loudest, Math.Abs((int)Samples[frame * Channels + c]));
            peaks[i] = loudest / 32768f;
        }

        return peaks;
    }

    private int Place(double seconds) => (int)Math.Clamp(seconds * Rate, 0, Frames);

    public void Save(string file)
    {
        using var writer = new BinaryWriter(File.Create(file));
        var size = Samples.Length * 2;
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + size);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)Channels);
        writer.Write(Rate);
        writer.Write(Rate * Channels * 2);
        writer.Write((short)(Channels * 2));
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(size);
        var bytes = new byte[size];
        Buffer.BlockCopy(Samples, 0, bytes, 0, size);
        writer.Write(bytes);
    }

    /// <summary>What <see cref="Save"/> wrote. Any other wav goes through <see cref="AudioFile"/>.</summary>
    public static Pcm Load(string file)
    {
        var bytes = File.ReadAllBytes(file);
        if (bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 36, 4) != "data" ||
            BitConverter.ToInt16(bytes, 34) != 16 || BitConverter.ToInt16(bytes, 22) is var channels && channels < 1 || BitConverter.ToInt32(bytes, 24) is var rate && rate < 1)
            throw new InvalidDataException("This is not a sound Spotter saved.");

        var samples = new short[(bytes.Length - 44) / 2 / channels * channels];
        Buffer.BlockCopy(bytes, 44, samples, 0, samples.Length * 2);
        return new Pcm(samples, rate, channels);
    }
}
