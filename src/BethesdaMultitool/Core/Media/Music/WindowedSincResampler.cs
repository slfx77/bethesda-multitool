// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>Resamples a mono source through one bounded 64-tap Blackman-windowed sinc filter.</summary>
/// <remarks>
///     The cutoff is the lower Nyquist frequency, expressed in input samples. Each fractional phase has unity
///     DC gain; this is filter-coefficient normalization, not audio loudness normalization or limiting.
///     No samples or output arrays are retained. The source callback supplies zero before its first frame and
///     after its final frame, and otherwise supplies the exact requested sample. Calls within one output frame
///     ascend from floor(position) - 31 through floor(position) + 32. A forward source therefore retains the
///     preceding window while advancing; consecutive output frames can revisit up to 63 earlier samples.
///     The input rate remains fractional, including the OPL2 crystal divided by 72, rather than an integer rate.
/// </remarks>
internal sealed class WindowedSincResampler
{
    private const int Radius = 32;
    private const int Taps = 2 * Radius;
    private readonly double _cutoff;
    private readonly double _inputFramesPerOutputFrame;
    private readonly Func<long, float> _sampleAt;

    /// <summary>Retains one sample accessor and fixes the input/output frequency ratio.</summary>
    /// <param name="inputRate">Positive finite input frames per second, without rounding a fractional clock.</param>
    /// <param name="outputRate">Positive output frames per second.</param>
    /// <param name="sampleAt">Returns a finite mono sample, or zero outside the real source extent.</param>
    /// <exception cref="ArgumentOutOfRangeException">A rate or its representable ratio is invalid.</exception>
    /// <exception cref="ArgumentNullException">The sample accessor is null.</exception>
    public WindowedSincResampler(double inputRate, int outputRate, Func<long, float> sampleAt)
    {
        if (!double.IsFinite(inputRate) || inputRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inputRate));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputRate);
        ArgumentNullException.ThrowIfNull(sampleAt);
        _inputFramesPerOutputFrame = inputRate / outputRate;
        if (_inputFramesPerOutputFrame == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(inputRate), "The input/output rate ratio is too small.");
        }

        _cutoff = Math.Min(1, outputRate / inputRate);
        _sampleAt = sampleAt;
    }

    /// <summary>Computes one output sample without allocating or retaining an audio payload.</summary>
    /// <param name="outputFrame">Nonnegative output-frame index whose complete input window is addressable.</param>
    /// <returns>The filtered mono sample, without clipping or a level adjustment.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output frame is negative or its input window overflows.</exception>
    /// <exception cref="InvalidDataException">The source returns a sample that is not finite.</exception>
    /// <remarks>Source exceptions propagate unchanged; cancellation belongs to the source accessor or renderer.</remarks>
    public float Sample(long outputFrame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(outputFrame);
        var position = outputFrame * _inputFramesPerOutputFrame;
        if (!double.IsFinite(position) || position >= (double)long.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(outputFrame), "The input window is not addressable.");
        }

        var center = (long)Math.Floor(position);
        if (center > long.MaxValue - Radius)
        {
            throw new ArgumentOutOfRangeException(nameof(outputFrame), "The input window is not addressable.");
        }

        var first = center - (Radius - 1);
        var fraction = position - center;
        double weighted = 0;
        double weights = 0;
        for (var tap = 0; tap < Taps; tap++)
        {
            var frame = first + tap;
            var distance = tap - (Radius - 1) - fraction;
            var phase = Math.PI * distance / Radius;
            var window = 0.42 + 0.5 * Math.Cos(phase) + 0.08 * Math.Cos(2 * phase);
            var argument = Math.PI * _cutoff * distance;
            var sinc = argument == 0 ? 1 : Math.Sin(argument) / argument;
            var weight = sinc * window;
            var sample = _sampleAt(frame);
            if (!float.IsFinite(sample))
            {
                throw new InvalidDataException("The resampler source returned a nonfinite sample.");
            }

            weighted += sample * weight;
            weights += weight;
        }

        return (float)(weighted / weights);
    }
}
