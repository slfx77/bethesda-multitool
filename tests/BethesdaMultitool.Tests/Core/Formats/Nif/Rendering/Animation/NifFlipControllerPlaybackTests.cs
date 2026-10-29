using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     NiFlipController playback against numbers Oblivion.exe 1.2.0416's own code produced (design OB-FIRE2 C1 to C3;
///     the verifier's unicorn runs, verify/uc_clock.json and verify/uc_index.json, copied here as data: no game file is
///     read). Each test scores near misses on the same samples; the counts match the verifier's board
///     (verify/flipmodel.json) and were reproduced by an independent Python mirror of this C# before staging.
/// </summary>
public sealed class NifFlipControllerPlaybackTests
{
    // The twelve sequential scene times of the emulation (fed to the game as float32).
    private static readonly double[] SampleTimes = [0.0, 0.05, 0.1, 0.25, 1.0 / 3.0, 0.5, 0.75, 1.0, 1.15, 1.5, 2.0, 3.7];

    // The six distinct key sets of the 20 flame flips (verify/flips.json): (sources, stop) -> STEP keys.
    private static readonly FlameKeySet[] KeySets =
    [
        new(10, 0.33333334f, [new(0.0f, 0.0f), new(0.033333335f, 1.0f), new(0.06666667f, 2.0f), new(0.10000001f, 3.0f), new(0.13333334f, 4.0f), new(0.16666667f, 5.0f), new(0.20000002f, 6.0f), new(0.23333335f, 7.0f), new(0.26666668f, 8.0f), new(0.3f, 9.0f), new(0.33333334f, 9.0f)]),
        new(10, 0.5f, [new(0.0f, 0.0f), new(0.05f, 1.0f), new(0.1f, 2.0f), new(0.15f, 3.0f), new(0.2f, 4.0f), new(0.25f, 5.0f), new(0.3f, 6.0f), new(0.35f, 7.0f), new(0.4f, 8.0f), new(0.45000002f, 9.0f), new(0.5f, 9.0f)]),
        new(16, 1.0666667f, [new(0.0f, 0.0f), new(0.06666667f, 1.0f), new(0.13333334f, 2.0f), new(0.20000002f, 3.0f), new(0.26666668f, 4.0f), new(0.33333334f, 5.0f), new(0.40000004f, 6.0f), new(0.4666667f, 7.0f), new(0.53333336f, 8.0f), new(0.6f, 9.0f), new(0.6666667f, 10.0f), new(0.73333335f, 11.0f), new(0.8000001f, 12.0f), new(0.86666673f, 13.0f), new(0.9333334f, 14.0f), new(1.0f, 15.0f), new(1.0666667f, 15.0f)]),
        new(20, 1.0f, [new(0.0f, 0.0f), new(0.05f, 1.0f), new(0.1f, 2.0f), new(0.15f, 3.0f), new(0.2f, 4.0f), new(0.25f, 5.0f), new(0.3f, 6.0f), new(0.35f, 7.0f), new(0.4f, 8.0f), new(0.45000002f, 9.0f), new(0.5f, 10.0f), new(0.55f, 11.0f), new(0.6f, 12.0f), new(0.65000004f, 13.0f), new(0.7f, 14.0f), new(0.75f, 15.0f), new(0.8f, 16.0f), new(0.85f, 17.0f), new(0.90000004f, 18.0f), new(0.95f, 19.0f), new(1.0f, 19.0f)]),
        new(23, 0.7666667f, [new(0.0f, 0.0f), new(0.033333335f, 1.0f), new(0.06666667f, 2.0f), new(0.10000001f, 3.0f), new(0.13333334f, 4.0f), new(0.16666667f, 5.0f), new(0.20000002f, 6.0f), new(0.23333335f, 7.0f), new(0.26666668f, 8.0f), new(0.3f, 9.0f), new(0.33333334f, 10.0f), new(0.36666667f, 11.0f), new(0.40000004f, 12.0f), new(0.43333337f, 13.0f), new(0.4666667f, 14.0f), new(0.5f, 15.0f), new(0.53333336f, 16.0f), new(0.5666667f, 17.0f), new(0.6f, 18.0f), new(0.6333334f, 19.0f), new(0.6666667f, 20.0f), new(0.70000005f, 21.0f), new(0.73333335f, 22.0f), new(0.7666667f, 22.0f)]),
        new(23, 1.15f, [new(0.0f, 0.0f), new(0.05f, 1.0f), new(0.1f, 2.0f), new(0.15f, 3.0f), new(0.2f, 4.0f), new(0.25f, 5.0f), new(0.3f, 6.0f), new(0.35f, 7.0f), new(0.4f, 8.0f), new(0.45000002f, 9.0f), new(0.5f, 10.0f), new(0.55f, 11.0f), new(0.6f, 12.0f), new(0.65000004f, 13.0f), new(0.7f, 14.0f), new(0.75f, 15.0f), new(0.8f, 16.0f), new(0.85f, 17.0f), new(0.90000004f, 18.0f), new(0.95f, 19.0f), new(1.0f, 20.0f), new(1.0500001f, 21.0f), new(1.1f, 22.0f), new(1.15f, 22.0f)])
    ];

    // uc_clock.json: the game's frames (unicorn over 0x007155A0, 0x006BB270, 0x006C23C0 and 0x006D19D3..) for
    // each of the 20 flame flips at phase 0 and 3.21, at the 12 sequential times of SampleTimes.
    private static readonly GameRow[] GameRows =
    [
        new("firecandleflame", 2, 0.0f, [0, 0, 1, 3, 5, 7, 11, 15, 1, 6, 13, 7]),
        new("firecandleflame", 2, 3.21f, [0, 0, 1, 3, 5, 7, 11, 15, 1, 6, 14, 7]),
        new("firetorchsmall", 3, 0.0f, [0, 1, 2, 5, 6, 10, 15, 0, 2, 10, 0, 14]),
        new("firetorchsmall", 3, 3.21f, [4, 5, 6, 9, 10, 14, 19, 4, 7, 14, 4, 18]),
        new("firetorchlarge", 3, 0.0f, [0, 1, 2, 5, 6, 10, 15, 0, 2, 10, 0, 14]),
        new("firetorchlarge", 3, 3.21f, [4, 5, 6, 9, 10, 14, 19, 4, 7, 14, 4, 18]),
        new("firetorchlargesmoke", 3, 0.0f, [0, 1, 2, 5, 6, 10, 15, 0, 2, 10, 0, 14]),
        new("firetorchlargesmoke", 3, 3.21f, [4, 5, 6, 9, 10, 14, 19, 4, 7, 14, 4, 18]),
        new("fireopensmall", 5, 0.0f, [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5]),
        new("fireopensmall", 5, 3.21f, [18, 19, 20, 0, 1, 5, 10, 15, 18, 2, 12, 0]),
        new("fireopensmall", 1, 0.0f, [0, 1, 2, 5, 6, 0, 5, 0, 2, 0, 0, 4]),
        new("fireopensmall", 1, 3.21f, [4, 5, 6, 9, 0, 4, 9, 4, 7, 4, 4, 8]),
        new("fireopensmallsmoke", 5, 0.0f, [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5]),
        new("fireopensmallsmoke", 5, 3.21f, [18, 19, 20, 0, 1, 5, 10, 15, 18, 2, 12, 0]),
        new("fireopensmallsmoke", 1, 0.0f, [0, 1, 2, 5, 6, 0, 5, 0, 2, 0, 0, 4]),
        new("fireopensmallsmoke", 1, 3.21f, [4, 5, 6, 9, 0, 4, 9, 4, 7, 4, 4, 8]),
        new("fireopenmedium", 5, 0.0f, [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5]),
        new("fireopenmedium", 5, 3.21f, [18, 19, 20, 0, 1, 5, 10, 15, 18, 2, 12, 0]),
        new("fireopenmedium", 5, 0.0f, [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5]),
        new("fireopenmedium", 5, 3.21f, [18, 19, 20, 0, 1, 5, 10, 15, 18, 2, 12, 0]),
        new("fireopenmedium", 1, 0.0f, [0, 1, 2, 5, 6, 0, 5, 0, 2, 0, 0, 4]),
        new("fireopenmedium", 1, 3.21f, [4, 5, 6, 9, 0, 4, 9, 4, 7, 4, 4, 8]),
        new("fireopenmediumsmoke", 5, 0.0f, [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5]),
        new("fireopenmediumsmoke", 5, 3.21f, [18, 19, 20, 0, 1, 5, 10, 15, 18, 2, 12, 0]),
        new("fireopenmediumsmoke", 5, 0.0f, [0, 1, 2, 5, 6, 10, 15, 20, 0, 7, 17, 5]),
        new("fireopenmediumsmoke", 5, 3.21f, [18, 19, 20, 0, 1, 5, 10, 15, 18, 2, 12, 0]),
        new("fireopenmediumsmoke", 1, 0.0f, [0, 1, 2, 5, 6, 0, 5, 0, 2, 0, 0, 4]),
        new("fireopenmediumsmoke", 1, 3.21f, [4, 5, 6, 9, 0, 4, 9, 4, 7, 4, 4, 8]),
        new("fireopenlarge", 4, 0.0f, [0, 1, 2, 7, 10, 15, 22, 6, 11, 21, 13, 18]),
        new("fireopenlarge", 4, 3.21f, [4, 5, 7, 11, 14, 19, 3, 11, 15, 3, 18, 0]),
        new("fireopenlarge", 4, 0.0f, [0, 1, 2, 7, 10, 15, 22, 6, 11, 21, 13, 18]),
        new("fireopenlarge", 4, 3.21f, [4, 5, 7, 11, 14, 19, 3, 11, 15, 3, 18, 0]),
        new("fireopenlarge", 0, 0.0f, [0, 1, 2, 7, 0, 4, 2, 9, 4, 4, 9, 0]),
        new("fireopenlarge", 0, 3.21f, [6, 7, 9, 3, 6, 1, 8, 6, 0, 1, 6, 7]),
        new("fireopenlargesmoke", 4, 0.0f, [0, 1, 2, 7, 10, 15, 22, 6, 11, 21, 13, 18]),
        new("fireopenlargesmoke", 4, 3.21f, [4, 5, 7, 11, 14, 19, 3, 11, 15, 3, 18, 0]),
        new("fireopenlargesmoke", 4, 0.0f, [0, 1, 2, 7, 10, 15, 22, 6, 11, 21, 13, 18]),
        new("fireopenlargesmoke", 4, 3.21f, [4, 5, 7, 11, 14, 19, 3, 11, 15, 3, 18, 0]),
        new("fireopenlargesmoke", 0, 0.0f, [0, 1, 2, 7, 0, 4, 2, 9, 4, 4, 9, 0]),
        new("fireopenlargesmoke", 0, 3.21f, [6, 7, 9, 3, 6, 1, 8, 6, 0, 1, 6, 7])
    ];

    [Fact]
    public void TheGamesFramesAt480Samples()
    {
        var samples = 0;
        var mismatches = new List<string>();
        foreach (var row in GameRows)
        {
            var playback = Retail(row.KeySet, row.Phase);
            for (var i = 0; i < SampleTimes.Length; i++)
            {
                samples++;
                var frame = playback.FrameIndex(SampleTimes[i], null);
                if (frame != row.Frames[i])
                {
                    mismatches.Add($"{row.File} set {row.KeySet} phase {row.Phase} t {SampleTimes[i]}: {frame}");
                }
            }
        }

        Assert.Equal(480, samples);
        Assert.Empty(mismatches);
    }

    // Each near miss fails on the same 480 samples, as often as the verifier's board counts (flipmodel.json).
    [Fact]
    public void NearMisses_FailTheGamesSamples()
    {
        Assert.Equal(329, CountMismatches(static (row, t) =>
            Retail(row.KeySet, row.Phase, flags: 0x0C).FrameIndex(t, null))); // clamp instead of loop
        Assert.Equal(36, CountMismatches(static (row, t) =>
            Retail(row.KeySet, row.Phase, NifKeyInterpolation.Linear).FrameIndex(t, null)));
        Assert.Equal(86, CountMismatches(static (row, t) =>
        {
            var playback = Retail(row.KeySet, row.Phase);
            return NifFlipControllerPlayback.Index(StepGreaterThanOne(playback, playback.ScaledTime(t, null)),
                playback.SourceCount);
        }));
        Assert.Equal(54, CountMismatches(static (row, t) =>
        {
            var playback = Retail(row.KeySet, row.Phase);
            var delta = (float)((double)playback.StopTime / playback.SourceCount);
            return Math.Min((int)Math.Floor(playback.ScaledTime(t, null) / (double)delta), playback.SourceCount - 1);
        }));
        Assert.Equal(109, CountMismatches(static (row, t) =>
        {
            var playback = Retail(row.KeySet, row.Phase);
            var delta = (float)((double)playback.StopTime / playback.SourceCount);
            var local = (float)((float)t + playback.Phase);
            return (int)Math.Floor(local / (double)delta) % playback.SourceCount;
        }));
    }

    // uc_index.json: unicorn over 0x006D19D3..0x006D1A10 with Num Sources 20.
    [Theory]
    [InlineData(0.0f, 0)]
    [InlineData(4.0f, 4)]
    [InlineData(4.49f, 4)]
    [InlineData(4.6f, 4)]
    [InlineData(4.99f, 4)]
    [InlineData(4.995f, 5)]
    [InlineData(19.0f, 19)]
    [InlineData(19.7f, 19)]
    [InlineData(20.0f, 19)]
    [InlineData(25.0f, 19)]
    [InlineData(-0.5f, 0)]
    [InlineData(-2.0f, 19)]
    public void IndexTruncatesAndClampsUnsigned(float value, int expected)
    {
        Assert.Equal(expected, NifFlipControllerPlayback.Index(value, 20));
    }

    // Near misses: rounding half up after the bias (Ghidra's ROUND) and a modulo instead of the clamp.
    [Fact]
    public void Index_NearMissesDiffer()
    {
        // (4.49f rounds to 4 either way in float32, so it cannot tell them apart: 4.6f and 4.99f can.)
        Assert.Equal(5, (long)Math.Floor(4.6f + NifFlipControllerPlayback.IndexBias + 0.5));
        Assert.Equal(4, NifFlipControllerPlayback.Index(4.6f, 20));
        Assert.Equal(5, (long)Math.Floor(4.99f + NifFlipControllerPlayback.IndexBias + 0.5));
        Assert.Equal(4, NifFlipControllerPlayback.Index(4.99f, 20));
        Assert.Equal(5, (int)Math.Truncate(25f + NifFlipControllerPlayback.IndexBias) % 20);
        Assert.Equal(19, NifFlipControllerPlayback.Index(25f, 20));
        Assert.Equal(0, NifFlipControllerPlayback.Index(float.NaN, 20));
    }

    [Fact]
    public void LinearValue_ClampsBeforeFirstKeyAndPreservesLaterSamples()
    {
        var playback = new NifFlipControllerPlayback(0x0C, 1f, 0f, 0f, 4f, NifKeyInterpolation.Linear,
            [new NifFloatKey(1f, 4f), new NifFloatKey(3f, 8f)], null, 10);

        Assert.True(playback.IsPlayable);
        Assert.Equal(0.5f, playback.ScaledTime(0.5, null));
        // R8 holds the first value before its key; extrapolating this segment would yield 3.
        Assert.Equal(4f, playback.Value(0.5f));
        Assert.Equal(4, playback.FrameIndex(0.5, null));
        Assert.Equal(4f, playback.Value(1f));
        Assert.Equal(6f, playback.Value(2f));
        Assert.Equal(8f, playback.Value(3f));
        Assert.Equal(8f, playback.Value(4f));
        Assert.Equal(4f, playback.Value(-float.MaxValue));
    }

    [Fact]
    public void PhaseIsAddedAfterTheMultiply()
    {
        var playback = new NifFlipControllerPlayback(0x8, 2f, 0.25f, 0f, 100f, NifKeyInterpolation.Constant,
            [new NifFloatKey(0f, 0f), new NifFloatKey(100f, 1f)], null, 2);

        Assert.Equal(0.45f, playback.ScaledTime(0.1, null));
        // Near miss: frequency x (time + phase) gives 0.7.
        Assert.Equal(0.7f, (float)(2f * (0.1f + 0.25f)));
        Assert.NotEqual((float)(2f * (0.1f + 0.25f)), playback.ScaledTime(0.1, null));
    }

    // C1: REVERSE folds fmod(scaled, 2 span) without subtracting lo first (0x007156D9..0x00715740).
    [Theory]
    [InlineData(2.0, 0.5f, 1.0f)]
    [InlineData(0.75, 1.25f, 0.75f)]
    public void ReverseFoldsWithoutSubtractingStart(double time, float expected, float nearMiss)
    {
        var playback = new NifFlipControllerPlayback(0x8 | 0x2, 1f, 0f, 0.5f, 1.5f, NifKeyInterpolation.Constant,
            [new NifFloatKey(0.5f, 0f), new NifFloatKey(1.5f, 1f)], null, 2);

        Assert.Equal(expected, playback.ScaledTime(time, null));
        Assert.Equal(nearMiss, ReverseSubtractingStart((float)time, 0.5f, 1.5f));
        Assert.NotEqual(nearMiss, expected);
    }

    // t = 2.25 cannot tell the two folds apart (both 0.75): kept as a non-discriminating sample (design review DR-06).
    [Fact]
    public void Reverse_NonDiscriminatingSampleAgrees()
    {
        var playback = new NifFlipControllerPlayback(0x8 | 0x2, 1f, 0f, 0.5f, 1.5f, NifKeyInterpolation.Constant,
            [new NifFloatKey(0.5f, 0f), new NifFloatKey(1.5f, 1f)], null, 2);

        Assert.Equal(0.75f, playback.ScaledTime(2.25, null));
        Assert.Equal(0.75f, ReverseSubtractingStart(2.25f, 0.5f, 1.5f));
    }

    [Theory]
    [InlineData((ushort)0x0, false)] // inactive (DontDoUpdate skips it)
    [InlineData((ushort)0x28, false)] // manager-controlled
    [InlineData((ushort)0x8, true)]
    public void OnlyActiveSelfDrivenControllersArePlayable(ushort flags, bool playable)
    {
        var playback = Retail(3, 0f) with { Flags = flags };

        Assert.Equal(playable, playback.IsPlayable);
    }

    [Theory]
    [InlineData(NifKeyInterpolation.Quadratic, false)]
    [InlineData(NifKeyInterpolation.Tbc, false)]
    [InlineData(NifKeyInterpolation.Linear, true)]
    [InlineData(NifKeyInterpolation.Constant, true)]
    internal void OnlyStepAndLinearKeysArePlayable(NifKeyInterpolation keyType, bool playable)
    {
        Assert.Equal(playable, (Retail(3, 0f) with { KeyType = keyType }).IsPlayable);
    }

    // R6: a deterministic phase per (reference, ordinal) in the game's value set (rand() % 1000) / 100.
    [Fact]
    public void AttachmentPhase_IsDeterministicPerReferenceAndOrdinal()
    {
        var first = NifFlipControllerPlayback.AttachmentPhase(0x0005E29A, 0);
        var second = NifFlipControllerPlayback.AttachmentPhase(0x0005E29A, 1);

        Assert.Equal(0.45f, first);
        Assert.Equal(0.58f, second);
        Assert.Equal(first, NifFlipControllerPlayback.AttachmentPhase(0x0005E29A, 0));
        Assert.Equal(5.64f, NifFlipControllerPlayback.AttachmentPhase(0x0005E299, 0));
        for (var ordinal = 0; ordinal < 64; ordinal++)
        {
            var phase = NifFlipControllerPlayback.AttachmentPhase(0x00012345, ordinal);
            Assert.InRange(phase, 0f, 9.99f);
            var hundredths = phase * 100.0;
            Assert.Equal(Math.Round(hundredths), hundredths, 3);
        }
    }

    // FireTorchSmall's flip (20 sources, stop 1.0): the attachment phase moves the frame; no ordinal or no reference
    // keeps the stored phase, and animations off parks the clock at 0.
    [Fact]
    public void Flipbook_ResolveFrameUsesTheAttachmentPhaseOnlyWithAReference()
    {
        var flipbook = new NifFlipbook(new string?[20], Retail(3, 0f));

        Assert.Equal(8, flipbook.ResolveFrame(0.0, true, 0, 0x0005E29A)); // phase 0.45
        Assert.Equal(11, flipbook.ResolveFrame(0.0, true, 1, 0x0005E29A)); // phase 0.58
        Assert.Equal(14, flipbook.ResolveFrame(0.25, true, 0, 0x0005E29A));
        Assert.Equal(5, flipbook.ResolveFrame(0.25, true, -1, 0x0005E29A));
        Assert.Equal(5, flipbook.ResolveFrame(0.25, true, 0, 0));
        Assert.Equal(8, flipbook.ResolveFrame(0.25, false, 0, 0x0005E29A));
    }

    private static int CountMismatches(Func<GameRow, double, int> frame)
    {
        var mismatches = 0;
        foreach (var row in GameRows)
        {
            for (var i = 0; i < SampleTimes.Length; i++)
            {
                mismatches += frame(row, SampleTimes[i]) == row.Frames[i] ? 0 : 1;
            }
        }

        return mismatches;
    }

    private static NifFlipControllerPlayback Retail(
        int keySet,
        float phase,
        NifKeyInterpolation keyType = NifKeyInterpolation.Constant,
        ushort flags = 0x8)
    {
        var set = KeySets[keySet];
        return new NifFlipControllerPlayback(flags, 1f, phase, 0f, set.Stop, keyType, set.Keys, null, set.Sources);
    }

    private static float StepGreaterThanOne(NifFlipControllerPlayback playback, float x)
    {
        var keys = playback.Keys;
        var previous = 0;
        var next = 1;
        while (next < keys.Length && keys[next].Time < x)
        {
            previous = next;
            next++;
        }

        if (next >= keys.Length)
        {
            return keys[^1].Value;
        }

        var p = (float)(((double)x - keys[previous].Time) / ((double)keys[next].Time - keys[previous].Time));
        return p > 1f ? keys[next].Value : keys[previous].Value;
    }

    private static float ReverseSubtractingStart(float time, float lo, float hi)
    {
        var span = hi - lo;
        var twoSpan = span + span;
        var x = (float)((double)(time - lo) % twoSpan);
        if (x < 0f)
        {
            x += twoSpan;
        }

        if (span < x)
        {
            x = twoSpan - x;
        }

        return x + lo;
    }

    private sealed record FlameKeySet(int Sources, float Stop, NifFloatKey[] Keys);

    private sealed record GameRow(string File, int KeySet, float Phase, int[] Frames);
}
