using BethesdaMultitool.Core.Media.Audio.Lip;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Builds decoded LIP grids directly, independent of the byte decoder, for the speech schedule tests.</summary>
internal static class LipSpeechFixture
{
    /// <summary>The number of weights in one LIP row.</summary>
    internal static int Channels => LipTimeline.Tracks.Count;

    /// <summary>Wraps a caller-owned sample array; the timeline keeps the array, so later writes show through it.</summary>
    internal static LipTimeline Wrap(int startingFrame, float[] samples)
    {
        var rows = samples.Length / Channels;
        var body = 8 + rows * 132;
        return new LipTimeline((uint)(body + 16), body + 12, rows, startingFrame, samples);
    }

    /// <summary>A grid of the given size whose every weight is zero.</summary>
    internal static LipTimeline Blank(int startingFrame, int rows) => Wrap(startingFrame, new float[rows * Channels]);

    /// <summary>A zero grid with one sample set, for admission tests.</summary>
    internal static LipTimeline WithSample(int startingFrame, int rows, int row, int channel, float value)
    {
        var samples = new float[rows * Channels];
        samples[row * Channels + channel] = value;
        return Wrap(startingFrame, samples);
    }

    /// <summary>A grid whose first channel follows the given values and whose other channels are zero.</summary>
    internal static LipTimeline FirstChannel(int startingFrame, params float[] values)
    {
        var samples = new float[values.Length * Channels];
        for (var row = 0; row < values.Length; row++)
        {
            samples[row * Channels] = values[row];
        }

        return Wrap(startingFrame, samples);
    }

    /// <summary>
    ///     A deterministic grid with phonemes in [0, 1] and signed modifiers in [-0.5, 1.5], from a fixed xorshift
    ///     sequence so the values never depend on a runtime random generator.
    /// </summary>
    internal static LipTimeline Varied(int startingFrame, int rows, uint seed)
    {
        var samples = new float[rows * Channels];
        var state = seed == 0 ? 0x9E3779B9u : seed;
        for (var index = 0; index < samples.Length; index++)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            var unit = (state >> 8) / 16777216f;
            samples[index] = index % Channels < 16 ? unit : unit * 2f - 0.5f;
        }

        return Wrap(startingFrame, samples);
    }
}
