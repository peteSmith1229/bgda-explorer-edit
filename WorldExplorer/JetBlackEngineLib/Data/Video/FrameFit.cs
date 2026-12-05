using System;

namespace JetBlackEngineLib.Data.Video;

/// <summary>How a clip of one length fills a place in the game that needs another.</summary>
public enum FrameFitMode
{
    /// <summary>Loops: the clip again from the start until the place is full (a clip that is too long is cut).
    /// One-off clips: the clip, then its last picture held (a clip that is too long is cut).</summary>
    Repeat,

    /// <summary>Loops only: forward, then backward, and so on, slowing into each turn, so the loop always closes.</summary>
    BackAndForth,

    /// <summary>The clip played faster or slower to take exactly the time needed (pictures in between are mixed).</summary>
    Stretch,
}

/// <summary>
/// Which picture of a clip shows at each picture of the game's video. Positions may fall between two pictures
/// (<see cref="FrameStore.ReadAt"/> mixes them).
/// </summary>
public static class FrameFit
{
    /// <summary>
    /// The position in the clip (0 … <paramref name="sourceCount"/>) for each of the <paramref name="targetCount"/>
    /// pictures the game shows. Position 0 is the clip's first picture, shown first. A clip as long as the place
    /// plays as it is, whatever the mode.
    /// </summary>
    /// <param name="loop">True for the menu loops: the picture after the last is the first again.</param>
    public static double[] Map(int sourceCount, int targetCount, FrameFitMode mode, bool loop)
    {
        if (sourceCount <= 0) throw new ArgumentOutOfRangeException(nameof(sourceCount));
        if (targetCount <= 0) throw new ArgumentOutOfRangeException(nameof(targetCount));
        var map = new double[targetCount];
        if (sourceCount == targetCount || sourceCount == 1)
        {
            for (var i = 0; i < targetCount; i++) map[i] = Math.Min(i, sourceCount - 1);
            return map;
        }

        if (mode == FrameFitMode.BackAndForth && !loop) mode = FrameFitMode.Stretch;
        switch (mode)
        {
            case FrameFitMode.Repeat:
                for (var i = 0; i < targetCount; i++) map[i] = loop ? i % sourceCount : Math.Min(i, sourceCount - 1);
                break;

            case FrameFitMode.Stretch:
                for (var i = 0; i < targetCount; i++)
                {
                    map[i] = loop
                        ? (double)i * sourceCount / targetCount
                        : targetCount == 1 ? 0 : (double)i * (sourceCount - 1) / (targetCount - 1);
                }
                break;

            case FrameFitMode.BackAndForth:
            {
                // An even number of passes, each sweeping the whole clip one way, so the loop ends where it began;
                // as many as keeps a pass's length closest to the clip's own (ties: the slower).
                var span = sourceCount - 1;
                var pairs = Math.Max(1, (int)Math.Floor(targetCount / (2.0 * sourceCount)));
                var pass = (double)targetCount / (2 * pairs);
                var other = (double)targetCount / (2 * (pairs + 1));
                if (Math.Abs(other - sourceCount) < Math.Abs(pass - sourceCount)) pass = other;
                for (var i = 0; i < targetCount; i++)
                {
                    var t = i / pass;
                    var k = (int)Math.Floor(t);
                    var u = Ease(t - k);
                    map[i] = (k % 2 == 0 ? u : 1 - u) * span;
                }
                break;
            }
        }

        return map;
    }

    /// <summary>The way to fit a clip that is suggested first.</summary>
    public static FrameFitMode Suggest(int sourceCount, int targetCount, bool loop)
    {
        if (!loop) return sourceCount == 1 ? FrameFitMode.Repeat : FrameFitMode.Stretch;
        if (sourceCount <= 1 || targetCount % sourceCount == 0) return FrameFitMode.Repeat;
        return FrameFitMode.BackAndForth;
    }

    /// <summary>Speeds up from 0, runs evenly through the middle, slows to 1 (each end a fifth of the way).</summary>
    private static double Ease(double u)
    {
        const double r = 0.2;
        const double v = 1 / (1 - r);
        u = Math.Clamp(u, 0, 1);
        if (u < r) return v * u * u / (2 * r);
        if (u > 1 - r) return 1 - (v * (1 - u) * (1 - u) / (2 * r));
        return v * (u - (r / 2));
    }
}
