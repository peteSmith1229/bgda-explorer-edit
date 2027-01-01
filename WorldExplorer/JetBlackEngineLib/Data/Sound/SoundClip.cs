// ═══════════════════════════════════════════════════════════════════════════════
// WorldExplorer/JetBlackEngineLib/Data/Sound/SoundClip.cs
//
// Dark Alliance's sounds, decoded. They are all the PlayStation's ADPCM: 16 bytes are 28 samples. Three kinds:
//
//   a .vag in an archive            with a header that says how fast it is (most are 10,000 to 24,000 samples a second)
//   a clip of a level's voice bank  without one: voices, and with two channels music and ambience, at 23,977 a second
//   a level's background (.VA1)     without one: two channels, at 48,000 a second, round and round
//
// The speeds of the last two are in the game's own sound module (HELLO.IRX: pitches 2046 and 4096 of 4096 to 48,000), and so is how two channels are
// laid: 1,024 bytes of the left one, then 1,024 of the right one.
// ═══════════════════════════════════════════════════════════════════════════════
using System;
using System.Buffers.Binary;

namespace JetBlackEngineLib.Data.Sound;

/// <summary>A sound, decoded: one channel, or two.</summary>
public sealed class SoundClip
{
    /// <summary>The speed of the clips in a level's voice bank.</summary>
    public const double BankRate = 48000.0 * 2046 / 4096;

    /// <summary>The speed of a level's background.</summary>
    public const double BackgroundRate = 48000;

    private const int Block = 16, SamplesPerBlock = 28, Interleave = 0x400, VagHeader = 48;

    public short[] Left { get; }

    /// <summary>The same as <see cref="Left"/> in a sound of one channel.</summary>
    public short[] Right { get; }

    /// <summary>Samples a second.</summary>
    public double Rate { get; }

    public int Length => Left.Length;
    public double Seconds => Length / Rate;

    public SoundClip(short[] left, short[] right, double rate)
    {
        if (left.Length != right.Length) throw new ArgumentException("The two channels aren't of the same length.");
        (Left, Right, Rate) = (left, right, rate);
    }

    /// <summary>Reads a .vag file; null when it isn't one.</summary>
    public static SoundClip? FromVag(ReadOnlySpan<byte> file)
    {
        if (file.Length < VagHeader || !file[..4].SequenceEqual("VAGp"u8)) return null;
        var length = Math.Min(BinaryPrimitives.ReadUInt32BigEndian(file[12..]), (uint)(file.Length - VagHeader));
        var rate = BinaryPrimitives.ReadUInt32BigEndian(file[16..]);
        if (rate is 0 or > 200_000) return null;
        var samples = Decode(file.Slice(VagHeader, (int)length));
        return new SoundClip(samples, samples, rate);
    }

    /// <summary>A voice: a clip of a level's bank with one channel.</summary>
    public static SoundClip Voice(ReadOnlySpan<byte> bytes)
    {
        var samples = Decode(bytes);
        return new SoundClip(samples, samples, BankRate);
    }

    /// <summary>Music or ambience (a clip of a level's bank), or a level's background: two channels.</summary>
    public static SoundClip TwoChannels(ReadOnlySpan<byte> bytes, double rate)
    {
        var each = bytes.Length / (2 * Interleave) * Interleave;
        var (left, right) = (new byte[each], new byte[each]);
        for (var at = 0; at < each; at += Interleave)
        {
            bytes.Slice(2 * at, Interleave).CopyTo(left.AsSpan(at));
            bytes.Slice(2 * at + Interleave, Interleave).CopyTo(right.AsSpan(at));
        }

        return new SoundClip(Decode(left), Decode(right), rate);
    }

    // in 64ths: how much of the last sample, and of the one before it, goes into the next
    private static readonly (int Last, int Before)[] Filters = { (0, 0), (60, 0), (115, -52), (98, -55), (122, -60) };

    /// <summary>Decodes blocks of the PlayStation's ADPCM. What is left over at the end, less than a block, is left out.</summary>
    public static short[] Decode(ReadOnlySpan<byte> blocks)
    {
        var samples = new short[blocks.Length / Block * SamplesPerBlock];
        int last = 0, before = 0, at = 0;
        for (var b = 0; b + Block <= blocks.Length; b += Block)
        {
            int filter = blocks[b] >> 4, shift = blocks[b] & 15;
            var (one, two) = Filters[filter < Filters.Length ? filter : 0];
            if (shift > 12) shift = 9;
            for (var i = 0; i < SamplesPerBlock; i++)
            {
                var nibble = blocks[b + 2 + i / 2] >> (i % 2 * 4) & 15;
                var sample = ((short)(nibble << 12) >> shift) + ((last * one + before * two + 32) >> 6);
                sample = Math.Clamp(sample, short.MinValue, short.MaxValue);
                (before, last) = (last, sample);
                samples[at++] = (short)sample;
            }
        }

        return samples;
    }
}
