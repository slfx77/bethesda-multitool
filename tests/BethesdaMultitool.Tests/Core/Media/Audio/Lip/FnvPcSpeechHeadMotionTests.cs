using System.Numerics;
using BethesdaMultitool.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Exercises the explicitly selected PC defaults and independent retained native head-rotation witnesses.</summary>
public sealed class FnvPcSpeechHeadMotionTests
{
    /// <summary>The external PC scatter witness used unequal settings; these literal outputs distinguish every axis.</summary>
    /// <remarks>fnv-head-pc-witness-20261026/verify/out_t4_scatter.txt, Part 2; only the admitted phoneme values are neutralized.</remarks>
    [Theory]
    [InlineData(1013.25f, 1014.25f, 1015.25f, 1016.25f, 3042.75f, 5076.25f, 7113.75f)]
    [InlineData(1113.25f, 1114.25f, 1115.25f, 1116.25f, 3342.75f, 5576.25f, 7813.75f)]
    [InlineData(1213.25f, 1214.25f, 1215.25f, 1216.25f, 3642.75f, 6076.25f, 8513.75f)]
    public void SelectedAxisTargetsMatchIndependentScatterWitness(float other, float pitch, float roll, float yaw,
        float expectedPitch, float expectedRoll, float expectedYaw)
    {
        var values = new float[LipSpeechFixture.Channels];
        values[29] = other; values[30] = pitch; values[31] = roll; values[32] = yaw;
        var settings = FnvSpeechHeadSettings.Parse(System.Text.Encoding.ASCII.GetBytes(
            FnvSpeechHeadSettingsTests.Ini("3", "5", "7")), "selected.ini");
        var schedule = LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(LipSpeechFixture.Wrap(0, values), 0f,
            settings, TestContext.Current.CancellationToken);
        Assert.Equal(other, schedule.GetKeyframeTarget(1, 29));
        Assert.Equal(expectedPitch, schedule.GetKeyframeTarget(1, 30));
        Assert.Equal(expectedRoll, schedule.GetKeyframeTarget(1, 31));
        Assert.Equal(expectedYaw, schedule.GetKeyframeTarget(1, 32));
        Assert.Equal(new[] { other, pitch, roll, yaw }, values[29..]);
        Assert.Equal(FnvSpeechHeadSettings.SelectedIniProfileId, schedule.HeadTrackProfileId);
    }

    /// <summary>A selected 2/2/2 file leaves every scheduled target and replayed sample unchanged, including seeks.</summary>
    [Fact]
    public void ExplicitDefaultsPreserveExistingNumericalResults()
    {
        var source = LipSpeechFixture.WithSample(-5, 3, 0, 30, 0.25f);
        var selected = FnvSpeechHeadSettings.Parse(System.Text.Encoding.ASCII.GetBytes(
            FnvSpeechHeadSettingsTests.Ini("2", "2", "2")), "defaults.ini");
        var prior = LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(source, 0.17f);
        var current = LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(source, 0.17f, selected);
        Assert.Equal(prior.AudioDelayMilliseconds, current.AudioDelayMilliseconds);
        Assert.Equal(prior.QueueDurationSeconds, current.QueueDurationSeconds);
        for (var row = 0; row < prior.KeyframeCount; row++)
            for (var channel = 0; channel < LipSpeechFixture.Channels; channel++)
                Assert.Equal(prior.GetKeyframeTarget(row, channel), current.GetKeyframeTarget(row, channel));
        var oldCursor = new LipSpeechCursor(prior, 60);
        var newCursor = new LipSpeechCursor(current, 60);
        foreach (var time in new[] { 0d, 0.01, 0.1, 2, 0.01, 0 })
        {
            var oldWeights = new float[33]; var newWeights = new float[33];
            oldCursor.Evaluate(time, oldWeights); newCursor.Evaluate(time, newWeights);
            Assert.Equal(oldWeights, newWeights);
        }
    }

    /// <summary>Settings scale the stored target before the quarter-frame interpolation and never clamp it early.</summary>
    [Fact]
    public void SelectedSettingsApplyBeforeInterpolationAndRefuseOverflow()
    {
        var settings = FnvSpeechHeadSettings.Parse(System.Text.Encoding.ASCII.GetBytes(
            FnvSpeechHeadSettingsTests.Ini("3", "5", "7")), "selected.ini");
        var schedule = LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(
            LipSpeechFixture.WithSample(0, 1, 0, 30, 1f), 0f, settings);
        var weights = new float[33]; var head = 0; var elapsed = 0d;
        schedule.Advance(ref head, ref elapsed, weights, LipSpeechSchedule.RowDurationSeconds / 4d);
        Assert.Equal(0.75f, weights[30]);
        var original = LipSpeechFixture.WithSample(0, 1, 0, 32, 1e38f);
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(original, 0f, settings));
        Assert.Equal(1e38f, original.GetValue(0, 32));
        Assert.Throws<OperationCanceledException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(
            original, 0f, settings, new CancellationToken(canceled: true)));
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(
            new LipTimeline(156, 152, 1, 0, new float[33], 0x0D), 0f, settings));
    }

    /// <summary>Only the three copied head targets change; the source grid and existing face-track policy are retained.</summary>
    [Theory]
    [InlineData(false, "fnv-pc-1.4-witnessed-head-defaults-2.0")]
    [InlineData(true, "fo3-pc-1.7.0.4-witnessed-head-defaults-2.0")]
    public void PreparationScalesOnlyCopiedHeadTargets(bool fallout3, string profile)
    {
        var values = new float[LipSpeechFixture.Channels];
        Array.Fill(values, 0.25f);
        values[16] = 3.5f;
        values[30] = 1f;
        values[31] = -1.5f;
        values[32] = 0.25f;
        var original = (float[])values.Clone();
        var timeline = LipSpeechFixture.Wrap(-5, values);
        var schedule = fallout3
            ? LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(timeline, 0.17f, TestContext.Current.CancellationToken)
            : LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(timeline, 0.17f, TestContext.Current.CancellationToken);

        Assert.Equal(original, values);
        for (var channel = 0; channel < 30; channel++)
        {
            Assert.Equal(original[channel], schedule.GetKeyframeTarget(1, channel));
        }

        Assert.Equal(2f, schedule.GetKeyframeTarget(1, 30));
        Assert.Equal(-3f, schedule.GetKeyframeTarget(1, 31));
        Assert.Equal(0.5f, schedule.GetKeyframeTarget(1, 32));
        Assert.Equal(336, schedule.AudioDelayMilliseconds);
        Assert.Equal(profile, schedule.HeadTrackProfileId);
        Array.Fill(values, 0f);
        Assert.Equal(2f, schedule.GetKeyframeTarget(1, 30));
        Assert.Equal(0f, schedule.GetKeyframeTarget(0, 30));
        Assert.Equal(0f, schedule.GetKeyframeTarget(2, 30));
    }

    /// <summary>Interpolation sees the scaled target; the current-angle clamp is applied only by quaternion conversion.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScaledTargetIsInterpolatedBeforeTheCurrentAngleClamp(bool fallout3)
    {
        var timeline = LipSpeechFixture.WithSample(0, 1, 0, 30, 1f);
        var schedule = fallout3
            ? LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(timeline, 0f, TestContext.Current.CancellationToken)
            : LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(timeline, 0f, TestContext.Current.CancellationToken);
        var weights = new float[LipSpeechFixture.Channels];
        var head = 0;
        var elapsed = 0d;
        schedule.Advance(ref head, ref elapsed, weights, LipSpeechSchedule.RowDurationSeconds / 4d);

        Assert.Equal(0.5f, weights[30]);
        var offset = FnvPcSpeechHeadMotion.CreateOffset(weights);
        AssertQuaternion(offset, 0f, 0f, -0.247403959f, 0.968912422f);
        // A target clamped before interpolation would yield pi/8, not 0.5 radians here.
        Assert.True(Math.Abs(weights[30] - MathF.PI / 8f) > 0.1f);
        Assert.Equal(0.5f, weights[30]);
    }

    /// <summary>Ordinary scheduling stays unscaled; Skyrim retains its own defaults and cannot select the FNV profile.</summary>
    [Fact]
    public void HeadDefaultsRequireTheNamedProfile()
    {
        var source = LipSpeechFixture.WithSample(0, 1, 0, 30, 0.25f);
        var ordinary = LipSpeechSchedule.Create(source, 0f, TestContext.Current.CancellationToken);
        Assert.Null(ordinary.HeadTrackProfileId);
        Assert.Equal(0.25f, ordinary.GetKeyframeTarget(1, 30));
        var skyrim = new LipTimeline(156, 152, 1, 0, new float[LipSpeechFixture.Channels], 0x0D);
        var originalSkyrim = LipSpeechSchedule.CreateOriginalSkyrim(skyrim, 0f,
            TestContext.Current.CancellationToken);
        Assert.Equal("skyrim-le-1.9.32-head-defaults-2.0", originalSkyrim.HeadTrackProfileId);
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(skyrim, 0f));
    }

    /// <summary>Nonfinite or overflowing targets fail before any partially prepared schedule can escape.</summary>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.MaxValue)]
    [InlineData(2e38f)]
    [InlineData(-2e38f)]
    public void ScaledTargetFailurePreservesTheSource(float value)
    {
        var source = LipSpeechFixture.WithSample(0, 1, 0, 31, value);
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(source, 0f));
        Assert.Equal(BitConverter.SingleToInt32Bits(value), BitConverter.SingleToInt32Bits(source.GetValue(0, 31)));
    }

    /// <summary>The FO3 factory retains flags-1, finite-target and cancellation admission instead of borrowing another profile.</summary>
    [Fact]
    public void Fallout3DefaultsRefuseUnqualifiedGridsAndOverflowWithoutChangingInput()
    {
        var source = LipSpeechFixture.WithSample(0, 1, 0, 31, 2e38f);
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(source, 0f));
        Assert.Equal(2e38f, source.GetValue(0, 31));
        Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(
            new LipTimeline(156, 152, 1, 0, new float[33], 0x0D), 0f));
        Assert.Throws<ArgumentNullException>(() => LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(null!, 0f));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(
            LipSpeechFixture.Blank(0, 1), 0f, canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
    }

    /// <summary>These numeric tuples come from the retained native 00A6E1F0 execution, in its yaw/roll/pitch order.</summary>
    /// <remarks>Witness: fnv-head-pc-witness-20261026/verify/out_t1_euler.txt; WXYZ output is asserted as XYZW.</remarks>
    [Theory]
    [InlineData(0.3f, -0.7f, 1.1f, -0.296891540f, -0.215672404f, -0.529169858f, 0.765062213f)]
    [InlineData(1.2f, 0.4f, -0.5f, -0.576750338f, 0.021961281f, 0.308810920f, 0.755984604f)]
    [InlineData(-0.9f, 1.3f, 0.25f, 0.411507368f, 0.497515589f, -0.350552142f, 0.678419650f)]
    [InlineData(0.05f, 0.6f, -1.4f, -0.208584994f, 0.210571185f, 0.620902419f, 0.725694358f)]
    [InlineData(-1.1f, -0.35f, 0.8f, 0.416271865f, -0.337149590f, -0.243097737f, 0.808672607f)]
    public void OffsetMatchesRetainedPcEulerWitness(float yaw, float roll, float pitch,
        float x, float y, float z, float w)
    {
        var weights = Weights(pitch, roll, yaw);
        var original = (float[])weights.Clone();
        AssertQuaternion(FnvPcSpeechHeadMotion.CreateOffset(weights), x, y, z, w);
        Assert.Equal(original, weights);
    }

    /// <summary>Positive FLT_MAX is neutral; its negative counterpart is a signed current value that clamps normally.</summary>
    [Fact]
    public void CurrentClampRetainsSentinelPolarityAndDoesNotScaleAgain()
    {
        Assert.Equal(Quaternion.Identity, FnvPcSpeechHeadMotion.CreateOffset(
            Weights(float.MaxValue, float.MaxValue, float.MaxValue)));
        AssertQuaternion(FnvPcSpeechHeadMotion.CreateOffset(Weights(-float.MaxValue, 0f, 0f)),
            0f, 0f, 0.707106781f, 0.707106781f);
        AssertQuaternion(FnvPcSpeechHeadMotion.CreateOffset(Weights(0f, 5f, 0f)),
            0f, 0.707106781f, 0f, 0.707106781f);
        AssertQuaternion(FnvPcSpeechHeadMotion.CreateOffset(Weights(0f, 0f, 5f)),
            -0.707106781f, 0f, 0f, 0.707106781f);
    }

    /// <summary>A noncommuting analytic pair distinguishes P*S, reversed order and unwanted normalization.</summary>
    [Fact]
    public void SpeechMultipliesThePosedModelRotationOnTheRightWithoutNormalization()
    {
        var weights = Weights(0f, MathF.PI / 2f, 0f);
        var posed = new Quaternion(0.5f, 0.5f, 0.5f, 0.5f);
        AssertQuaternion(FnvPcSpeechHeadMotion.ComposeModelRotation(posed, weights),
            0f, 0.707106781f, 0.707106781f, 0f);
        AssertQuaternion(FnvPcSpeechHeadMotion.ComposeModelRotation(new Quaternion(1f, 1f, 1f, 1f), weights),
            0f, 1.414213562f, 1.414213562f, 0f);
        Assert.Equal(posed, FnvPcSpeechHeadMotion.ComposeModelRotation(posed, Weights(0f, 0f, 0f)));
    }

    /// <summary>Preparation honors cancellation; malformed current rows or rotations cannot reach a scene consumer.</summary>
    [Fact]
    public void InvalidArgumentsAndCancellationFailExplicitly()
    {
        Assert.Throws<ArgumentNullException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(null!, 0f));
        Assert.Throws<OperationCanceledException>(() => LipSpeechSchedule.CreateWitnessedFnvPcHeadDefaults(
            LipSpeechFixture.Blank(0, 1), 0f, new CancellationToken(canceled: true)));
        Assert.Throws<ArgumentException>(() => FnvPcSpeechHeadMotion.CreateOffset(new float[32]));
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.Throws<ArgumentException>(() => FnvPcSpeechHeadMotion.CreateOffset(Weights(invalid, 0f, 0f)));
            Assert.Throws<ArgumentException>(() => FnvPcSpeechHeadMotion.ComposeModelRotation(
                new Quaternion(invalid, 0f, 0f, 1f), Weights(0f, 0f, 0f)));
        }

        Assert.Throws<ArgumentException>(() => FnvPcSpeechHeadMotion.ComposeModelRotation(
            new Quaternion(float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue),
            Weights(0f, MathF.PI / 2f, 0f)));
    }

    /// <summary>Constructs a complete current row with head channels at their independently documented indices.</summary>
    private static float[] Weights(float pitch, float roll, float yaw)
    {
        var result = new float[LipSpeechFixture.Channels];
        result[30] = pitch;
        result[31] = roll;
        result[32] = yaw;
        return result;
    }

    /// <summary>Compares against external or analytic tuples without quaternion sign equivalence hiding a sign error.</summary>
    private static void AssertQuaternion(Quaternion actual, float x, float y, float z, float w)
    {
        const float tolerance = 0.000001f;
        Assert.InRange(actual.X, x - tolerance, x + tolerance);
        Assert.InRange(actual.Y, y - tolerance, y + tolerance);
        Assert.InRange(actual.Z, z - tolerance, z + tolerance);
        Assert.InRange(actual.W, w - tolerance, w + tolerance);
    }
}
