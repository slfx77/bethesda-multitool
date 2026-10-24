// SPDX-License-Identifier: 0BSD

using BethesdaMultitool.Core.Media.Music;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>Checks interpolation, anti-aliasing and bounded forward-source access against independent signals.</summary>
public sealed class WindowedSincResamplerTests
{
    private const double NativeRate = 3_579_545.0 / 72;

    /// <summary>Invalid input clocks are rejected before borrowing the source.</summary>
    /// <param name="rate">A nonpositive or nonfinite source rate.</param>
    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InvalidInputRateIsRejected(double rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>("inputRate",
            () => new WindowedSincResampler(rate, 44100, static _ => 0));
    }

    /// <summary>Invalid destination clocks cannot create a usable resampler.</summary>
    /// <param name="rate">A nonpositive destination rate.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidOutputRateIsRejected(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>("outputRate",
            () => new WindowedSincResampler(NativeRate, rate, static _ => 0));
    }

    /// <summary>The accessor is required without invoking or replacing it.</summary>
    [Fact]
    public void MissingSourceIsRejected()
    {
        Assert.Throws<ArgumentNullException>("sampleAt", () => new WindowedSincResampler(NativeRate, 44100, null!));
    }

    /// <summary>Invalid output positions fail before any source access.</summary>
    /// <param name="frame">A negative frame or one whose doubled input position overflows.</param>
    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    public void UnaddressableOutputFrameDoesNotReadSource(long frame)
    {
        var calls = 0;
        var resampler = new WindowedSincResampler(2, 1, _ => { calls++; return 0; });

        Assert.Throws<ArgumentOutOfRangeException>("outputFrame", () => resampler.Sample(frame));
        Assert.Equal(0, calls);
    }

    /// <summary>Invalid audio does not silently contaminate subsequent samples.</summary>
    /// <param name="sample">A nonfinite source sample.</param>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void NonfiniteSourceSampleIsRejected(float sample)
    {
        var resampler = new WindowedSincResampler(44100, 44100, frame => frame < 0 ? 0 : sample);

        Assert.Throws<InvalidDataException>(() => resampler.Sample(0));
    }

    /// <summary>DC remains unchanged at differing fractional phases and at a lower destination Nyquist frequency.</summary>
    /// <param name="inputRate">The source clock.</param>
    /// <param name="outputRate">The destination clock.</param>
    [Theory]
    [InlineData(NativeRate, 44100)]
    [InlineData(44100.0, 48000)]
    [InlineData(96000.0, 24000)]
    public void ConstantSignalRetainsUnityGain(double inputRate, int outputRate)
    {
        var resampler = new WindowedSincResampler(inputRate, outputRate,
            static frame => frame is >= 0 and < 2000 ? 0.375f : 0);

        for (var frame = 100; frame < 160; frame++)
        {
            Assert.InRange(Math.Abs(resampler.Sample(frame) - 0.375), 0, 1e-7);
        }
    }

    /// <summary>Equal-rate sampling preserves impulses at either end of a finite source and emits zero outside it.</summary>
    /// <param name="impulse">The independent impulse position, at the source's beginning or end.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(64L)]
    public void EqualRatePreservesFiniteImpulseAndZeroPadding(long impulse)
    {
        var readBeforeStart = false;
        var readAfterEnd = false;
        var resampler = new WindowedSincResampler(48000, 48000, frame =>
        {
            readBeforeStart |= frame < 0;
            readAfterEnd |= frame >= 65;
            return frame == impulse ? 1 : 0;
        });

        for (var frame = 0; frame < 97; frame++)
        {
            Assert.InRange(Math.Abs(resampler.Sample(frame) - (frame == impulse ? 1 : 0)), 0, 1e-7);
        }
        Assert.True(readBeforeStart);
        Assert.True(readAfterEnd);
    }

    /// <summary>A doubled-rate impulse has symmetric interpolated lobes and the same time-integrated area.</summary>
    [Fact]
    public void UpsampledImpulsePreservesSymmetryAndArea()
    {
        var resampler = new WindowedSincResampler(24000, 48000, static frame => frame == 64 ? 1 : 0);
        double sum = 0;
        for (var frame = 0; frame < 256; frame++)
        {
            sum += resampler.Sample(frame);
        }

        Assert.InRange(Math.Abs(sum / 2 - 1), 0, 2e-6);
        Assert.InRange(resampler.Sample(127), 0.62f, 0.65f);
        Assert.InRange(resampler.Sample(129), 0.62f, 0.65f);
        for (var offset = 0; offset < 64; offset++)
        {
            Assert.InRange(Math.Abs(resampler.Sample(128 - offset) - resampler.Sample(128 + offset)), 0, 1e-7);
        }
    }

    /// <summary>A late tone stays on the exact physical time axis rather than accumulating integer-clock drift.</summary>
    [Fact]
    public void NativeFractionalClockPreservesTonePhase()
    {
        const double frequency = 1000;
        var resampler = new WindowedSincResampler(NativeRate, 44100,
            frame => frame < 0 ? 0 : (float)Math.Sin(2 * Math.PI * frequency * frame / NativeRate));
        double largestError = 0;
        for (var frame = 20000; frame < 20500; frame++)
        {
            var expected = Math.Sin(2 * Math.PI * frequency * frame / 44100);
            largestError = Math.Max(largestError, Math.Abs(resampler.Sample(frame) - expected));
        }

        Assert.InRange(largestError, 0, 0.0003);
    }

    /// <summary>A preserved audible tone and a rejected alias distinguish a low-pass resampler from point sampling.</summary>
    /// <param name="frequency">The original tone frequency in Hz.</param>
    /// <param name="minimumRms">The independently expected minimum output RMS.</param>
    /// <param name="maximumRms">The independently expected maximum output RMS.</param>
    [Theory]
    [InlineData(1000.0, 0.700, 0.715)]
    [InlineData(20000.0, 0.0, 0.002)]
    public void DownsamplingPreservesPassbandAndRejectsStopband(double frequency, double minimumRms, double maximumRms)
    {
        var resampler = new WindowedSincResampler(96000, 24000,
            frame => frame < 0 ? 0 : (float)Math.Sin(2 * Math.PI * frequency * frame / 96000));
        double squares = 0;
        const int count = 2048;
        for (var frame = 512; frame < 512 + count; frame++)
        {
            var sample = resampler.Sample(frame);
            squares += sample * (double)sample;
        }

        Assert.InRange(Math.Sqrt(squares / count), minimumRms, maximumRms);
    }

    /// <summary>A fixed 128-sample source ring survives window overlap, refill boundaries and the real source end.</summary>
    /// <param name="chunkSize">The bounded number of source samples generated by each refill.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(64)]
    public void BoundedChunkSourceMatchesDirectSourceAcrossWindows(int chunkSize)
    {
        const int sourceFrames = 4096;
        var direct = new WindowedSincResampler(NativeRate, 44100,
            frame => frame is >= 0 and < sourceFrames ? Signal(frame) : 0);
        var chunked = new WindowedSincResampler(NativeRate, 44100, RingSource(sourceFrames, chunkSize));
        var outputFrames = (int)Math.Ceiling(sourceFrames * 44100 / NativeRate) + 64;

        for (var frame = 0; frame < outputFrames; frame++)
        {
            Assert.Equal(direct.Sample(frame), chunked.Sample(frame));
        }
    }

    /// <summary>Supplies an independent mixture with nonzero DC and two unrelated tone frequencies.</summary>
    /// <param name="frame">The original source index.</param>
    /// <returns>The authored finite sample.</returns>
    private static float Signal(long frame)
    {
        return 0.2f + 0.4f * (float)Math.Sin(frame * 0.071) + 0.1f * (float)Math.Cos(frame * 0.337);
    }

    /// <summary>Models the renderer's bounded, forward-only generation with explicit start/end zero padding.</summary>
    /// <param name="sourceFrames">The real source extent.</param>
    /// <param name="chunkSize">The fixed refill size.</param>
    /// <returns>One retained callback over a fixed ring, which fails if a required frame was evicted.</returns>
    private static Func<long, float> RingSource(int sourceFrames, int chunkSize)
    {
        var ring = new float[128];
        long generated = 0;
        return frame =>
        {
            if (frame < 0 || frame >= sourceFrames)
            {
                return 0;
            }

            while (generated <= frame)
            {
                var end = Math.Min(sourceFrames, generated + chunkSize);
                while (generated < end)
                {
                    ring[(int)(generated % ring.Length)] = Signal(generated);
                    generated++;
                }
            }

            if (frame < generated - ring.Length)
            {
                throw new InvalidOperationException("The resampler requested an evicted source frame.");
            }

            return ring[(int)(frame % ring.Length)];
        };
    }
}
