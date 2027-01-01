using System;
using System.Collections.Generic;
using System.Linq;

namespace JetBlackEngineLib.Data.Sound;

/// <summary>A sound in a mix.</summary>
/// <param name="From">When it begins, in seconds.</param>
/// <param name="To">When it is cut off; a sound that is over sooner is over.</param>
/// <param name="Left">How loud it is on the left: 1 as it was recorded.</param>
/// <param name="Pitch">How many times as fast, and so as high, as it was recorded.</param>
/// <param name="Loops">It begins again when it is over.</param>
public sealed record MixedSound(SoundClip Clip, double From, double To, double Left, double Right, double Pitch = 1, bool Loops = false);

/// <summary>Sounds that are heard together, each at its time. Any part of it can be worked out without what comes before it.</summary>
public sealed class SoundMix
{
    /// <summary>Samples a second of what comes out, in two channels.</summary>
    public const int Rate = 48000;

    private readonly MixedSound[] _sounds;
    private readonly (long From, long To)[] _times;

    public SoundMix(IEnumerable<MixedSound> sounds)
    {
        _sounds = sounds.Where(s => s.Clip.Length > 0 && s.Pitch > 0 && (s.Left > 0 || s.Right > 0)).OrderBy(s => s.From).ToArray();
        _times = _sounds.Select(s =>
        {
            var from = (long)Math.Round(s.From * Rate);
            var ends = s.Loops ? double.PositiveInfinity : s.From + s.Clip.Seconds / s.Pitch;
            var to = Math.Min(s.To, ends);
            return (from, to > 1e9 ? long.MaxValue : (long)Math.Round(to * Rate));
        }).ToArray();
    }

    public IReadOnlyList<MixedSound> Sounds => _sounds;

    /// <summary>Works out a part: left and right in turn, from -1 to 1 and, where much is heard at once, beyond.</summary>
    /// <param name="start">The first sample's number, from the mix's start.</param>
    /// <param name="into">Where it goes, two values a sample. What is there is overwritten.</param>
    public void Render(long start, Span<float> into)
    {
        into.Clear();
        var count = into.Length / 2;
        for (var s = 0; s < _sounds.Length; s++)
        {
            var (from, to) = _times[s];
            if (from >= start + count) break; // (they are in order)
            if (to <= start) continue;
            var sound = _sounds[s];
            var clip = sound.Clip;
            var step = clip.Rate * sound.Pitch / Rate;
            var first = (int)Math.Max(0, from - start);
            var last = (int)Math.Min(count, to - start);
            var at = (start + first - from) * step;
            if (sound.Loops) at %= clip.Length;
            var (left, right) = ((float)sound.Left / 32768, (float)sound.Right / 32768);
            for (var i = first; i < last; i++, at += step)
            {
                if (at >= clip.Length)
                {
                    if (!sound.Loops) break;
                    at -= clip.Length;
                }

                var whole = (int)at;
                var next = whole + 1 < clip.Length ? whole + 1 : sound.Loops ? 0 : whole;
                var part = (float)(at - whole);
                into[2 * i] += (clip.Left[whole] + (clip.Left[next] - clip.Left[whole]) * part) * left;
                into[2 * i + 1] += (clip.Right[whole] + (clip.Right[next] - clip.Right[whole]) * part) * right;
            }
        }
    }

    /// <summary>A part as a sound card takes it, at <paramref name="volume"/> times its loudness.</summary>
    public void Render(long start, Span<short> into, double volume)
    {
        Span<float> mixed = into.Length <= 4096 ? stackalloc float[into.Length] : new float[into.Length];
        Render(start, mixed);
        for (var i = 0; i < into.Length; i++) into[i] = (short)Math.Clamp(mixed[i] * volume * 32767, short.MinValue, short.MaxValue);
    }
}
