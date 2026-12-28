using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spotter;

/// <summary>
/// Reads an mp3 and what else Windows can play, with Media Foundation, which is a part of Windows. Its objects are only used
/// here, so this calls the few functions that are needed by their place in the table of each.
/// </summary>
public static unsafe class AudioFile
{
    /// <summary>For the menu that picks a file.</summary>
    public const string Kinds = ".mp3,.wav,.m4a,.flac,.wma";

    /// <summary>More of a file is not read: all of it is in memory while it is being cut.</summary>
    public const double LongestSeconds = 600;

    private const uint Version = 0x00020070;
    private const uint Lite = 1;
    private const uint FirstAudio = 0xFFFFFFFD;
    private const uint AllStreams = 0xFFFFFFFE;
    private const uint EndOfStream = 2;

    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    private static readonly Guid Rate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    private static readonly Guid Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    private static readonly Guid Audio = new("73647561-0000-0010-8000-00aa00389b71");
    private static readonly Guid PlainNumbers = new("00000001-0000-0010-8000-00aa00389b71");

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMediaType(void** type);

    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(string url, void* attributes, void** reader);

    /// <summary>Takes a moment, so not on the thread of the game.</summary>
    public static Pcm Read(string file, CancellationToken stop)
    {
        Check(MFStartup(Version, Lite));
        void* reader = null;
        void* wanted = null;
        void* got = null;
        try
        {
            Check(MFCreateSourceReaderFromURL(file, null, &reader));
            Check(((delegate* unmanaged[Stdcall]<void*, uint, int, int>)Function(reader, 4))(reader, AllStreams, 0));
            Check(((delegate* unmanaged[Stdcall]<void*, uint, int, int>)Function(reader, 4))(reader, FirstAudio, 1));

            Check(MFCreateMediaType(&wanted));
            Set(wanted, MajorType, Audio);
            Set(wanted, SubType, PlainNumbers);
            var bits = Bits;
            Check(((delegate* unmanaged[Stdcall]<void*, Guid*, uint, int>)Function(wanted, 21))(wanted, &bits, 16));
            Check(((delegate* unmanaged[Stdcall]<void*, uint, uint*, void*, int>)Function(reader, 7))(reader, FirstAudio, null, wanted));
            Check(((delegate* unmanaged[Stdcall]<void*, uint, void**, int>)Function(reader, 6))(reader, FirstAudio, &got));
            var rate = (int)Get(got, Rate);
            var channels = (int)Get(got, Channels);
            if (rate <= 0 || channels <= 0)
                throw new InvalidDataException("There is no sound in this file.");

            return ReadAll(reader, rate, channels, stop);
        }
        finally
        {
            Release(got);
            Release(wanted);
            Release(reader);
            MFShutdown();
        }
    }

    private static Pcm ReadAll(void* reader, int rate, int channels, CancellationToken stop)
    {
        var parts = new List<short[]>();
        var length = 0L;
        var most = (long)(LongestSeconds * rate) * channels;
        while (length < most)
        {
            stop.ThrowIfCancellationRequested();
            uint flags = 0;
            void* sample = null;
            Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, uint*, uint*, long*, void**, int>)Function(reader, 9))(reader, FirstAudio, 0, null, &flags, null, &sample));
            if (sample != null)
            {
                try
                {
                    var part = Part(sample);
                    length += part.Length;
                    parts.Add(part);
                }
                finally
                {
                    Release(sample);
                }
            }

            if ((flags & EndOfStream) != 0)
                break;
        }

        // Of a film sound with more channels than two, only the first two.
        var kept = Math.Min(channels, 2);
        var frames = Math.Min(length, most) / channels;
        if (frames == 0)
            throw new InvalidDataException("There is no sound in this file.");

        var all = new short[frames * kept];
        var at = 0L;
        foreach (var part in parts)
            for (var i = 0; i < part.Length; i++, at++)
                if (at / channels < frames && at % channels < kept)
                    all[at / channels * kept + at % channels] = part[i];
        return new Pcm(all, rate, kept);
    }

    private static short[] Part(void* sample)
    {
        void* buffer = null;
        Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Function(sample, 41))(sample, &buffer));
        try
        {
            byte* bytes;
            uint length;
            Check(((delegate* unmanaged[Stdcall]<void*, byte**, uint*, uint*, int>)Function(buffer, 3))(buffer, &bytes, null, &length));
            var part = new ReadOnlySpan<short>(bytes, (int)(length / 2)).ToArray();
            ((delegate* unmanaged[Stdcall]<void*, int>)Function(buffer, 4))(buffer);
            return part;
        }
        finally
        {
            Release(buffer);
        }
    }

    private static void* Function(void* thing, int place) => (*(void***)thing)[place];

    private static void Set(void* type, Guid key, Guid value)
        => Check(((delegate* unmanaged[Stdcall]<void*, Guid*, Guid*, int>)Function(type, 24))(type, &key, &value));

    private static uint Get(void* type, Guid key)
    {
        uint value;
        return ((delegate* unmanaged[Stdcall]<void*, Guid*, uint*, int>)Function(type, 7))(type, &key, &value) < 0 ? 0 : value;
    }

    private static void Release(void* thing)
    {
        if (thing != null)
            ((delegate* unmanaged[Stdcall]<void*, uint>)Function(thing, 2))(thing);
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
}
