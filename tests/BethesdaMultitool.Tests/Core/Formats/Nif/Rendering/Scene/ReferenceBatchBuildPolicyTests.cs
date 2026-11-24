using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

public sealed class ReferenceBatchBuildPolicyTests
{
    private const float Slack = 512f;

    // Four degrees, the tolerant cull's angle slack.
    private const float AngleSlack = 0.06981317f;

    [Theory]
    [InlineData(true, false, false, 0, true)]
    [InlineData(true, true, true, 0, true)]
    [InlineData(false, false, false, 0, false)]
    [InlineData(true, true, false, 0, false)]
    [InlineData(true, false, false, 1, false)]
    public void Periodic_refresh_is_skipped_only_for_terminal_settled_content(
        bool buildQuiesced,
        bool hasMissingMeshes,
        bool missingMeshesStalled,
        int pendingMaterializationRetries,
        bool expected)
    {
        Assert.Equal(
            expected,
            ReferenceBatchBuildPolicy.CanSkipPeriodicRefresh(
                buildQuiesced,
                hasMissingMeshes,
                missingMeshesStalled,
                pendingMaterializationRetries));
    }

    [Fact]
    public void Refresh_only_build_with_every_hard_key_matching_can_be_amortized()
    {
        Assert.True(CanAmortize());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Any_false_input_forces_a_synchronous_build(int falseInput)
    {
        var inputs = Enumerable.Repeat(true, 8).ToArray();
        inputs[falseInput] = false;

        Assert.False(ReferenceBatchBuildPolicy.CanAmortize(
            inputs[0], inputs[1], inputs[2], inputs[3],
            inputs[4], inputs[5], inputs[6], inputs[7]));
    }

    [Fact]
    public void Position_exit_is_infinite_when_nothing_moves()
    {
        Assert.Equal(double.PositiveInfinity, PositionExit(new Vector3(100f, 0f, 0f), Vector3.Zero));
    }

    [Fact]
    public void Position_exit_outward_axis()
    {
        // (512 - 100) / 400.
        Assert.Equal(1.03, PositionExit(new Vector3(100f, 0f, 0f), new Vector3(400f, 0f, 0f)), 4);
    }

    [Fact]
    public void Position_exit_inward_axis_exits_the_far_side()
    {
        // (512 + 100) / 400.
        Assert.Equal(1.53, PositionExit(new Vector3(100f, 0f, 0f), new Vector3(-400f, 0f, 0f)), 4);
    }

    [Fact]
    public void Position_exit_negative_offset_outward_and_inward()
    {
        Assert.Equal(1.03, PositionExit(new Vector3(-100f, 0f, 0f), new Vector3(-400f, 0f, 0f)), 4);
        Assert.Equal(1.53, PositionExit(new Vector3(-100f, 0f, 0f), new Vector3(400f, 0f, 0f)), 4);
    }

    [Fact]
    public void Position_exit_diagonal_binds_on_the_faster_axis()
    {
        // X needs 512 / 300 = 1.71 s, Y 512 / 400 = 1.28 s.
        Assert.Equal(1.28, PositionExit(Vector3.Zero, new Vector3(300f, 400f, 0f)), 4);
    }

    [Fact]
    public void Position_exit_z_axis_binds()
    {
        // X needs 512 / 100 = 5.12 s; Z moves out through the face 100 units away: (512 - 412) / 200 = 0.5 s.
        Assert.Equal(0.5, PositionExit(new Vector3(0f, 0f, -412f), new Vector3(100f, 0f, -200f)), 4);
    }

    [Fact]
    public void Position_exit_no_slack_left()
    {
        Assert.Equal(0.0, PositionExit(new Vector3(512f, 0f, 0f), new Vector3(1f, 0f, 0f)));
    }

    [Fact]
    public void Position_exit_already_outside_is_zero_whatever_the_motion()
    {
        Assert.Equal(0.0, PositionExit(new Vector3(600f, 0f, 0f), Vector3.Zero));
        Assert.Equal(0.0, PositionExit(new Vector3(-600f, 0f, 0f), new Vector3(400f, 0f, 0f)));
        Assert.Equal(0.0, PositionExit(new Vector3(0f, 0f, 512f), new Vector3(0f, 0f, -1f)));
    }

    [Fact]
    public void Cone_exit()
    {
        // (0.06981317 - 0.02) / 0.1.
        Assert.Equal(0.4981317, ReferenceBatchBuildPolicy.SecondsToConeExit(0.02f, 0.1f, AngleSlack), 4);
    }

    [Fact]
    public void Cone_exit_without_turn()
    {
        Assert.Equal(double.PositiveInfinity, ReferenceBatchBuildPolicy.SecondsToConeExit(0.02f, 0f, AngleSlack));
    }

    [Fact]
    public void Cone_exit_beyond_the_slack_while_turning()
    {
        Assert.Equal(0.0, ReferenceBatchBuildPolicy.SecondsToConeExit(0.08f, 0.1f, AngleSlack));
    }

    [Fact]
    public void Exact_forward_compare_exits_on_any_turn()
    {
        Assert.Equal(0.0, ReferenceBatchBuildPolicy.SecondsToConeExit(0f, 0.01f, 0f));
    }

    [Fact]
    public void LedCrossingSeconds_is_the_lead_and_the_slack_over_the_speed_of_the_binding_axis()
    {
        Assert.Equal(
            896.0 / 2048.0,
            ReferenceBatchBuildPolicy.LedCrossingSeconds(new Vector3(384f, 0f, 0f), new Vector3(2048f, 0f, 0f), Slack),
            4);
        Assert.Equal(
            (271.53 + 512.0) / 4096.0,
            ReferenceBatchBuildPolicy.LedCrossingSeconds(
                new Vector3(271.53f, -271.53f, 0f), new Vector3(4096f, -4096f, 0f), Slack),
            4);
        Assert.Equal(
            896.0 / 3000.0,
            ReferenceBatchBuildPolicy.LedCrossingSeconds(
                new Vector3(0f, 0f, -384f), new Vector3(0f, 0f, -3000f), Slack),
            4);
        Assert.Equal(
            double.PositiveInfinity,
            ReferenceBatchBuildPolicy.LedCrossingSeconds(Vector3.Zero, Vector3.Zero, Slack));
    }

    /// <summary>
    ///     Estimate 0.12 s, no turn, crossing 0.4375 s: a refresh starts while the position exit is within
    ///     min(0.12 + 0.05, 0.5 x 0.4375) = 0.17 s and at least 0.5 x 0.12 = 0.06 s away.
    /// </summary>
    [Theory]
    [InlineData(true, 0.169, true)]
    [InlineData(true, 0.171, false)]
    [InlineData(true, 0.10, true)]
    [InlineData(true, 0.061, true)]
    [InlineData(true, 0.059, false)]
    [InlineData(true, double.PositiveInfinity, false)]
    [InlineData(true, double.NaN, false)]
    [InlineData(false, 0.10, false)]
    public void IsPoseRefreshDue_position_window(bool hasMotion, double positionExit, bool expected)
    {
        Assert.Equal(expected, IsDue(positionExit, hasMotion: hasMotion));
    }

    /// <summary>
    ///     The gain bound: with a crossing of 0.2 s the latest start is 0.1 s; with 0.1 s it is 0.05 s, under the
    ///     0.06 s the hopeless test needs, so nothing starts.
    /// </summary>
    [Theory]
    [InlineData(0.2, 0.099, true)]
    [InlineData(0.2, 0.101, false)]
    [InlineData(0.1, 0.05, false)]
    [InlineData(0.1, 0.07, false)]
    public void IsPoseRefreshDue_needs_the_envelope_to_gain(double crossing, double positionExit, bool expected)
    {
        Assert.Equal(expected, IsDue(positionExit, crossing: crossing));
    }

    [Theory]
    [InlineData(0.05, false)]
    [InlineData(0.07, true)]
    public void IsPoseRefreshDue_counts_the_cone_exit_as_hopeless(double coneExit, bool expected)
    {
        Assert.Equal(expected, IsDue(0.10, coneExit: coneExit));
    }

    /// <summary>0.5 x 0.17 = 0.085 rad is more than the 0.0698 rad slack; 0.4 x 0.17 = 0.068 rad is not.</summary>
    [Theory]
    [InlineData(0.5f, false)]
    [InlineData(0.4f, true)]
    public void IsPoseRefreshDue_is_vetoed_by_a_turn_that_outruns_the_build(float angularSpeed, bool expected)
    {
        Assert.Equal(expected, IsDue(0.10, coneExit: 0.15, angularSpeed: angularSpeed));
    }

    [Theory]
    [InlineData(0.01f, false)]
    [InlineData(0f, true)]
    public void IsPoseRefreshDue_with_an_exact_forward_compare(float angularSpeed, bool expected)
    {
        Assert.Equal(expected, IsDue(0.10, angularSpeed: angularSpeed, angleSlack: 0f));
    }

    [Fact]
    public void CullLead_is_the_velocity_over_the_lead_time()
    {
        AssertVector(
            new Vector3(348.16f, 0f, 0f),
            ReferenceBatchBuildPolicy.CullLead(new Vector3(2048f, 0f, 0f), 0.17, Slack));
    }

    /// <summary>The LENGTH is clamped to 0.75 x 512 = 384: a diagonal lead keeps its direction, 384 / sqrt 2.</summary>
    [Theory]
    [InlineData(2048f, 0f, 0f, 0.25, 384f, 0f, 0f)]
    [InlineData(4096f, -4096f, 0f, 0.25, 271.53f, -271.53f, 0f)]
    [InlineData(0f, 0f, -3000f, 0.2, 0f, 0f, -384f)]
    public void CullLead_is_clamped_by_length(
        float vx,
        float vy,
        float vz,
        double seconds,
        float ex,
        float ey,
        float ez)
    {
        var lead = ReferenceBatchBuildPolicy.CullLead(new Vector3(vx, vy, vz), seconds, Slack);

        AssertVector(new Vector3(ex, ey, ez), lead);
        Assert.True(lead.Length() <= 384.01f, $"lead {lead} is longer than 384");
    }

    [Theory]
    [InlineData(float.NaN, 0.2)]
    [InlineData(100f, -1.0)]
    [InlineData(100f, double.NaN)]
    [InlineData(3e38f, 10.0)]
    public void CullLead_rejects_non_finite_and_negative_time(float vx, double seconds)
    {
        Assert.Equal(Vector3.Zero, ReferenceBatchBuildPolicy.CullLead(new Vector3(vx, 0f, 0f), seconds, Slack));
    }

    /// <summary>
    ///     max(measured, (previous + measured) / 2) with measured = staged / clamp(fraction, 0.1, 1), clamped to
    ///     [1/30, 1]; a non-finite or non-positive input keeps the previous value.
    /// </summary>
    [Theory]
    [InlineData(0.2, 0.12, 1.0, 0.16)]
    [InlineData(0.16, 0.30, 1.0, 0.30)]
    [InlineData(0.2, 0.1, 0.5, 0.2)]
    [InlineData(0.12, 0.1, 0.25, 0.4)]
    [InlineData(0.2, 0.1, 0.05, 1.0)]
    [InlineData(0.9, 0.9, 0.5, 1.0)]
    [InlineData(0.04, 0.01, 1.0, 1.0 / 30.0)]
    [InlineData(0.2, 0.12, 1.5, 0.16)]
    [InlineData(0.2, double.NaN, 1.0, 0.2)]
    [InlineData(0.2, 0.0, 1.0, 0.2)]
    [InlineData(0.2, 0.1, 0.0, 0.2)]
    [InlineData(0.2, 0.1, double.NaN, 0.2)]
    public void NextBuildEstimateSeconds_rises_at_once_and_decays_by_halves(
        double previous,
        double stagedSeconds,
        double completedFraction,
        double expected)
    {
        Assert.Equal(
            expected,
            ReferenceBatchBuildPolicy.NextBuildEstimateSeconds(previous, stagedSeconds, completedFraction),
            4);
    }

    [Theory]
    [InlineData(1.0, 0.9)]
    [InlineData(0.2, 0.18)]
    [InlineData(0.034, 1.0 / 30.0)]
    public void DecayedBuildEstimateSeconds_lowers_by_a_tenth_down_to_the_floor(double previous, double expected)
    {
        Assert.Equal(expected, ReferenceBatchBuildPolicy.DecayedBuildEstimateSeconds(previous), 4);
    }

    [Theory]
    [InlineData(false, false, false, ReferenceBatchBuildMode.Synchronous)]
    [InlineData(false, false, true, ReferenceBatchBuildMode.Synchronous)]
    [InlineData(false, true, false, ReferenceBatchBuildMode.Synchronous)]
    [InlineData(false, true, true, ReferenceBatchBuildMode.Synchronous)]
    [InlineData(true, false, false, ReferenceBatchBuildMode.Slice)]
    [InlineData(true, false, true, ReferenceBatchBuildMode.Slice)]
    [InlineData(true, true, true, ReferenceBatchBuildMode.FinishNow)]
    [InlineData(true, true, false, ReferenceBatchBuildMode.Synchronous)]
    internal void ResolveBuildMode_never_slices_outside_the_published_envelope(
        bool canAmortize,
        bool publishedEnvelopeLeft,
        bool validStagedContinuation,
        ReferenceBatchBuildMode expected)
    {
        Assert.Equal(
            expected,
            ReferenceBatchBuildPolicy.ResolveBuildMode(canAmortize, publishedEnvelopeLeft, validStagedContinuation));
    }

    [Theory]
    [InlineData(true, 2.0, 0.0, 3.0)]
    [InlineData(true, 2.0, 2.2, 0.8)]
    [InlineData(true, 2.0, 2.9, 0.5)]
    [InlineData(true, 2.0, -1.0, 3.0)]
    [InlineData(true, 2.0, double.NaN, 3.0)]
    [InlineData(false, 2.0, 0.0, 2.0)]
    [InlineData(false, 2.0, 5.0, 2.0)]
    public void SliceBudgetMilliseconds_charges_the_cull_to_urgent_slices_only(
        bool urgent,
        double softBudget,
        double cullMilliseconds,
        double expected)
    {
        Assert.Equal(
            expected,
            ReferenceBatchBuildPolicy.SliceBudgetMilliseconds(urgent, softBudget, cullMilliseconds),
            4);
    }

    [Theory]
    [InlineData(511.9f, 0f, 0f, true)]
    [InlineData(512f, 0f, 0f, false)]
    [InlineData(0f, -512f, 0f, false)]
    [InlineData(0f, 0f, 512.1f, false)]
    public void ChebyshevWithin_is_strict_on_every_axis(float x, float y, float z, bool expected)
    {
        Assert.Equal(expected, ReferenceBatchBuildPolicy.ChebyshevWithin(new Vector3(x, y, z), Vector3.Zero, Slack));
    }

    [Fact]
    public void ForwardWithin_is_a_cone_or_an_exact_compare()
    {
        var cos4 = MathF.Cos(4f * MathF.PI / 180f);

        Assert.True(ReferenceBatchBuildPolicy.ForwardWithin(Vector3.UnitY, TurnedAboutZ(3.9f), cos4));
        Assert.False(ReferenceBatchBuildPolicy.ForwardWithin(Vector3.UnitY, TurnedAboutZ(4.1f), cos4));
        Assert.True(ReferenceBatchBuildPolicy.ForwardWithin(Vector3.UnitY, Vector3.UnitY, 1f));
        var turned = new Vector3(-MathF.Sin(0.001f), MathF.Cos(0.001f), 0f);
        Assert.False(ReferenceBatchBuildPolicy.ForwardWithin(Vector3.UnitY, turned, 1f));
    }

    [Fact]
    public void Pose_refresh_trigger_code()
    {
        // BatchReuseBlocker.PoseRefresh takes this value; 4 would read as FrameCeiling maintenance.
        Assert.Equal(11, ReferenceBatchBuildPolicy.PoseRefreshTriggerCode);
    }

    private static double PositionExit(Vector3 offset, Vector3 velocity)
    {
        return ReferenceBatchBuildPolicy.SecondsToPositionExit(offset, velocity, Slack);
    }

    // The IsPoseRefreshDue cases of the design: estimate 0.12 s, cone exit infinite, crossing 0.4375 s, no turn.
    private static bool IsDue(
        double positionExit,
        double coneExit = double.PositiveInfinity,
        double crossing = 0.4375,
        float angularSpeed = 0f,
        float angleSlack = AngleSlack,
        bool hasMotion = true)
    {
        return ReferenceBatchBuildPolicy.IsPoseRefreshDue(
            hasMotion, positionExit, coneExit, 0.12, crossing, angularSpeed, angleSlack);
    }

    private static Vector3 TurnedAboutZ(float degrees)
    {
        var radians = degrees * MathF.PI / 180f;
        return new Vector3(-MathF.Sin(radians), MathF.Cos(radians), 0f);
    }

    private static void AssertVector(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 0.01f);
        Assert.Equal(expected.Y, actual.Y, 0.01f);
        Assert.Equal(expected.Z, actual.Z, 0.01f);
    }

    private static bool CanAmortize()
    {
        return ReferenceBatchBuildPolicy.CanAmortize(
            true,
            true,
            true,
            true,
            true,
            true,
            true,
            true);
    }
}