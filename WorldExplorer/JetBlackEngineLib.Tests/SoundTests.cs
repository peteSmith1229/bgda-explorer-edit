using JetBlackEngineLib.Data.Sound;
using NUnit.Framework;
using System;
using System.Linq;

namespace JetBlackEngineLib.Tests;

/// <summary>The game's sounds, decoded and put together (Data/Sound).</summary>
public class SoundTests
{
    private static byte[] Block(int filter, int shift, params int[] nibbles)
    {
        var block = new byte[16];
        block[0] = (byte)(filter << 4 | shift);
        for (var i = 0; i < nibbles.Length; i++) block[2 + i / 2] |= (byte)((nibbles[i] & 15) << (i % 2 * 4));
        return block;
    }

    [Test]
    public void ABlock_IsDecodedAsThePlaystationDoes()
    {
        // without a filter: each nibble is a sample, 4,096 times as big, and made smaller by the shift
        Assert.That(SoundClip.Decode(Block(0, 0, 1, -1, 7, -8))[..5], Is.EqualTo(new short[] { 4096, -4096, 28672, -32768, 0 }));
        Assert.That(SoundClip.Decode(Block(0, 4, 1, -1, 7, -8))[..5], Is.EqualTo(new short[] { 256, -256, 1792, -2048, 0 }));

        // with the first: 60/64 of the last sample goes into the next
        Assert.That(SoundClip.Decode(Block(1, 2, 1))[..4], Is.EqualTo(new short[] { 1024, 960, 900, 844 }));

        // and it goes on from one block into the next
        var two = SoundClip.Decode(Block(0, 2, Enumerable.Repeat(1, 28).ToArray()).Concat(Block(1, 2)).ToArray());
        Assert.That(two, Has.Length.EqualTo(56));
        Assert.That(two[27..30], Is.EqualTo(new short[] { 1024, 960, 900 }));
    }

    [Test]
    public void TwoChannels_AreLaidInPiecesOf1024Bytes()
    {
        byte[] Piece(int nibble) => Enumerable.Range(0, 64).SelectMany(_ => Block(0, 0, Enumerable.Repeat(nibble, 28).ToArray())).ToArray();
        var clip = SoundClip.TwoChannels(Piece(1).Concat(Piece(2)).Concat(Piece(3)).Concat(Piece(4)).ToArray(), SoundClip.BankRate);

        Assert.That(clip.Length, Is.EqualTo(2 * 64 * 28));
        Assert.That((clip.Left[0], clip.Right[0], clip.Left[^1], clip.Right[^1]), Is.EqualTo(((short)4096, (short)8192, (short)12288, (short)16384)));
        Assert.That(clip.Seconds, Is.EqualTo(3584 / 23976.5625).Within(1e-9));
    }

    [Test]
    public void AVag_SaysHowFastItIs()
    {
        var file = new byte[48 + 32];
        "VAGp"u8.CopyTo(file);
        file[15] = 32;
        (file[18], file[19]) = (0x36, 0xB0); // 14,000
        Block(0, 0, 1).CopyTo(file, 48);
        var clip = SoundClip.FromVag(file)!;

        Assert.That((clip.Rate, clip.Length, clip.Left[0]), Is.EqualTo((14000.0, 56, (short)4096)));
        Assert.That(SoundClip.FromVag(new byte[100]), Is.Null);
        Assert.That(SoundClip.FromVag(file[..20]), Is.Null);
    }

    private static SoundClip Ramp(int length, double rate)
    {
        var samples = Enumerable.Range(0, length).Select(i => (short)(i * 7 % 20000 - 10000)).ToArray();
        return new SoundClip(samples, samples.Select(s => (short)-s).ToArray(), rate);
    }

    [Test]
    public void AnyPartOfAMix_IsTheSameAsInTheWhole()
    {
        var mix = new SoundMix(new[]
        {
            new MixedSound(Ramp(5000, 23976.5625), 0.05, double.PositiveInfinity, 0.5, 1), new MixedSound(Ramp(900, 48000), 0, 0.3, 0.78, 0.78, Loops: true),
            new MixedSound(Ramp(3000, 14000), 0.1, 0.2, 1, 0.25, 1.1)
        });
        var whole = new float[2 * 20000];
        mix.Render(0, whole);

        foreach (var start in new[] { 1, 777, 2400, 4801, 9600, 14399, 19000 })
        {
            var part = new float[2 * 1000];
            mix.Render(start, part);
            for (var i = 0; i < part.Length; i++) Assert.That(part[i], Is.EqualTo(whole[2 * start + i]).Within(0.001f), $"sample {start + i / 2}");
        }
    }

    [Test]
    public void ASound_BeginsAndEndsWhereItShould()
    {
        var loud = new SoundClip(Enumerable.Repeat((short)16384, 4800).ToArray(), new short[4800], 48000); // a tenth of a second, on the left
        var mixed = new float[2 * 48000];
        new SoundMix(new[] { new MixedSound(loud, 0.1, 0.15, 1, 1), new MixedSound(loud, 0.5, 1, 0.5, 1), new MixedSound(loud, 0.8, 0.95, 1, 1, Loops: true) }).Render(0, mixed);
        float At(double seconds) => mixed[2 * (int)(seconds * 48000)];

        Assert.That(new[] { At(0.0999), At(0.1001), At(0.1499), At(0.1501) }, Is.EqualTo(new[] { 0, 0.5f, 0.5f, 0 }), "cut off");
        Assert.That(new[] { At(0.4999), At(0.5001), At(0.5999), At(0.6001) }, Is.EqualTo(new[] { 0, 0.25f, 0.25f, 0 }), "over");
        Assert.That(new[] { At(0.85), At(0.92), At(0.9501) }, Is.EqualTo(new[] { 0.5f, 0.5f, 0 }), "round again");
        Assert.That(mixed.Where((_, i) => i % 2 == 1), Is.All.EqualTo(0));

        var card = new short[8];
        new SoundMix(new[] { new MixedSound(loud, 0, 1, 1, 1), new MixedSound(loud, 0, 1, 2, 1) }).Render(0, card, 1);
        Assert.That(card, Is.EqualTo(new short[] { 32767, 0, 32767, 0, 32767, 0, 32767, 0 }), "too much at once doesn't turn over");
    }
}
