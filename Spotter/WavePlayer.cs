using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spotter;

/// <summary>A sound that is playing, or was.</summary>
public sealed class PlayingSound
{
    private readonly Stopwatch _since = new();
    private readonly CancellationTokenSource _stop = new();

    public bool Over { get; private set; }

    /// <summary>Since it began to be heard, in seconds.</summary>
    public double At => _since.Elapsed.TotalSeconds;

    public void Stop() => _stop.Cancel();

    internal CancellationToken Stopped => _stop.Token;

    internal void Begins() => _since.Start();

    internal void Ends() => Over = true;
}

/// <summary>Plays sounds of our own with Windows itself (winmm). Any number of them at the same time.</summary>
public sealed class WavePlayer(Action<string> log) : IDisposable
{
    private const uint AnyDevice = 0xFFFFFFFF;
    private const uint Done = 1;

    private readonly List<(PlayingSound Sound, Task Task)> _playing = [];
    private string _lastFailure = string.Empty;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Align, Bits, More;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern int waveOutOpen(out nint device, uint number, ref Format format, nint callback, nint instance, uint flags);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern int waveOutPrepareHeader(nint device, nint header, uint size);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern int waveOutWrite(nint device, nint header, uint size);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern int waveOutUnprepareHeader(nint device, nint header, uint size);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern int waveOutReset(nint device);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern int waveOutClose(nint device);

    /// <param name="get">Gives the sound, on another thread.</param>
    /// <param name="volume">1 for as it is.</param>
    public PlayingSound Play(Func<Pcm> get, float volume)
    {
        var sound = new PlayingSound();
        lock (_playing)
        {
            _playing.RemoveAll(p => p.Task.IsCompleted);
            _playing.Add((sound, Task.Run(() => Run(get, volume, sound))));
        }

        return sound;
    }

    /// <summary>Nothing of this may still run when Spotter is unloaded.</summary>
    public void Dispose()
    {
        Task[] tasks;
        lock (_playing)
        {
            foreach (var (sound, _) in _playing)
                sound.Stop();
            tasks = _playing.ConvertAll(p => p.Task).ToArray();
            _playing.Clear();
        }

        Task.WaitAll(tasks, TimeSpan.FromSeconds(2));
    }

    private void Run(Func<Pcm> get, float volume, PlayingSound sound)
    {
        try
        {
            var pcm = get();
            Play(pcm, pcm.At(volume), sound);
        }
        catch (Exception ex)
        {
            Failed(ex.GetType().Name);
        }
        finally
        {
            sound.Ends();
        }
    }

    private void Play(Pcm pcm, short[] samples, PlayingSound sound)
    {
        var align = (ushort)(pcm.Channels * 2);
        var format = new Format { Tag = 1, Channels = (ushort)pcm.Channels, Rate = (uint)pcm.Rate, BytesPerSecond = (uint)(pcm.Rate * align), Align = align, Bits = 16 };
        if (waveOutOpen(out var device, AnyDevice, ref format, 0, 0, 0) is not 0 and var error)
        {
            Failed($"Windows did not open the speakers ({error})");
            return;
        }

        var size = (uint)Marshal.SizeOf<Header>();
        var header = Marshal.AllocHGlobal((int)size);
        var data = Marshal.AllocHGlobal(Math.Max(1, samples.Length * 2));
        try
        {
            Marshal.Copy(samples, 0, data, samples.Length);
            Marshal.StructureToPtr(new Header { Data = data, Length = (uint)(samples.Length * 2) }, header, false);
            if (waveOutPrepareHeader(device, header, size) != 0 || waveOutWrite(device, header, size) != 0)
            {
                Failed("Windows did not take the sound");
                return;
            }

            sound.Begins();
            // A device that is gone never says that it is done.
            while (!sound.Stopped.IsCancellationRequested && sound.At < pcm.Seconds + 2 && (Marshal.PtrToStructure<Header>(header).Flags & Done) == 0)
                sound.Stopped.WaitHandle.WaitOne(15);
        }
        finally
        {
            waveOutReset(device);
            waveOutUnprepareHeader(device, header, size);
            waveOutClose(device);
            Marshal.FreeHGlobal(header);
            Marshal.FreeHGlobal(data);
        }
    }

    private void Failed(string why)
    {
        if (_lastFailure == why)
            return;

        _lastFailure = why;
        log($"A sound of your own could not be played: {why}.");
    }
}
