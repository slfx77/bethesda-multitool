using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene.PoseRefreshSequences;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The pose refresh collaborator's published envelope: the containment test the renderer forces publication
///     with, the slack left, the predicted position and cone exits, and the check of a refresh that was not needed.
///     The record is centred at the origin facing +Y with a 4 degree cone, FOV 1.0, aspect 1.5 and radius 1,000.
/// </summary>
public sealed class ReferencePoseRefreshEnvelopeTests
{
    private const float FovY = 1.0f;
    private const float Aspect = 1.5f;
    private const float Radius = 1000f;
    private static readonly float Cos4Degrees = MathF.Cos(4f * MathF.PI / 180f);

    [Fact]
    public void PublishedContains_tests_the_lens_the_cone_and_the_strict_box()
    {
        Assert.False(new ReferencePoseRefreshState().PublishedContains(
            Vector3.Zero, Vector3.UnitY, FovY, Aspect, Radius, Slack));

        var state = Published(Pose(Vector3.Zero, Cos4Degrees));
        Assert.True(Contains(state, new Vector3(100f, -300f, 50f), Vector3.UnitY));
        Assert.False(Contains(state, new Vector3(512f, 0f, 0f), Vector3.UnitY));
        Assert.False(Contains(state, new Vector3(0f, -512.5f, 0f), Vector3.UnitY));
        Assert.False(Contains(state, new Vector3(0f, 0f, 600f), Vector3.UnitY));
        Assert.True(Contains(state, Vector3.Zero, TurnedAboutZ(3.9f * MathF.PI / 180f)));
        Assert.False(Contains(state, Vector3.Zero, TurnedAboutZ(4.1f * MathF.PI / 180f)));
        Assert.False(state.PublishedContains(Vector3.Zero, Vector3.UnitY, 1.01f, Aspect, Radius, Slack));
        Assert.False(state.PublishedContains(Vector3.Zero, Vector3.UnitY, FovY, 1.6f, Radius, Slack));
        Assert.False(state.PublishedContains(Vector3.Zero, Vector3.UnitY, FovY, Aspect, 1001f, Slack));

        // A cosine of 1 is an exact forward compare.
        var exact = Published(Pose(Vector3.Zero, 1f));
        Assert.True(Contains(exact, Vector3.Zero, Vector3.UnitY));
        Assert.False(Contains(exact, Vector3.Zero, TurnedAboutZ(0.001f)));
    }

    [Fact]
    public void SlackLeft_is_the_least_axis_margin()
    {
        Assert.Null(new ReferencePoseRefreshState().SlackLeft(Vector3.Zero, Slack));

        var state = Published(Pose(Vector3.Zero, Cos4Degrees));
        Assert.Equal<float?>(212f, state.SlackLeft(new Vector3(100f, -300f, 50f), Slack));
        Assert.Equal<float?>(-88f, state.SlackLeft(new Vector3(600f, 0f, 0f), Slack));
        Assert.Equal<float?>(12f, state.SlackLeft(new Vector3(0f, 0f, -500f), Slack));
    }

    [Fact]
    public void SecondsToPublishedPositionExit_needs_motion_and_a_record()
    {
        var moving = Steady();
        Assert.Equal(double.PositiveInfinity, moving.SecondsToPublishedPositionExit(Along(15), Slack));

        // The camera is at (0, 480, 0): (512 - 480) / 2,048.
        moving.Publish(Pose(Vector3.Zero, Cos4Degrees), false, 10.0);
        Assert.Equal(0.015625, moving.SecondsToPublishedPositionExit(Along(15), Slack), 6);

        var still = Published(Pose(Vector3.Zero, Cos4Degrees));
        Assert.Equal(double.PositiveInfinity, still.SecondsToPublishedPositionExit(Along(15), Slack));
    }

    [Fact]
    public void SecondsToPublishedConeExit_uses_the_turn_rate()
    {
        var turning = Turning();
        turning.Publish(Pose(Vector3.Zero, Cos4Degrees), false, 10.0);

        // The last forward is 0.15 rad from +Y, beyond the 4 degree cone; from +Y: 0.06981317 / 0.64.
        var last = new Vector3(MathF.Sin(0.15f), MathF.Cos(0.15f), 0f);
        Assert.Equal(0.0, turning.SecondsToPublishedConeExit(last));
        Assert.Equal(0.10908, turning.SecondsToPublishedConeExit(Vector3.UnitY), 0.001);

        var straight = Steady();
        straight.Publish(Pose(Vector3.Zero, Cos4Degrees), false, 10.0);
        Assert.Equal(double.PositiveInfinity, straight.SecondsToPublishedConeExit(Vector3.UnitY));
    }

    [Fact]
    public void A_refresh_is_unneeded_when_the_replaced_envelope_still_holds_the_camera()
    {
        // The deadline is 10.0 + 2 x 0.2 = 10.4.
        var state = RefreshedOnce();

        Assert.False(Replaced(state, new Vector3(0f, 100f, 0f), 10.1));
        Assert.True(Replaced(state, new Vector3(0f, 100f, 0f), 10.41));
        Assert.False(Replaced(state, new Vector3(0f, 100f, 0f), 10.5));
    }

    [Fact]
    public void A_refresh_is_needed_when_the_camera_leaves_the_replaced_envelope()
    {
        var state = RefreshedOnce();

        Assert.False(Replaced(state, new Vector3(0f, 600f, 0f), 10.2));
        Assert.False(Replaced(state, new Vector3(0f, 100f, 0f), 10.5));
    }

    [Fact]
    public void The_next_refresh_closes_an_open_check_as_unneeded()
    {
        var state = RefreshedOnce();
        state.Publish(Pose(new Vector3(0f, 800f, 0f), Cos4Degrees), true, 10.2);

        // Inside the second refresh's replaced envelope (centre (0, 400, 0)) before its deadline of 10.6.
        Assert.True(Replaced(state, new Vector3(0f, 450f, 0f), 10.25));
        Assert.False(Replaced(state, new Vector3(0f, 450f, 0f), 10.3));
    }

    [Fact]
    public void Other_publications_open_no_check()
    {
        var state = Published(Pose(Vector3.Zero, Cos4Degrees));
        state.Publish(Pose(new Vector3(0f, 400f, 0f), Cos4Degrees), false, 10.0);
        Assert.False(Replaced(state, new Vector3(0f, 100f, 0f), 11.0));

        // An exact build publishes no record and opens no check.
        state.Publish(null, true, 10.0);
        Assert.Null(state.Published);
        Assert.False(Replaced(state, new Vector3(0f, 100f, 0f), 11.0));
    }

    [Fact]
    public void ClearPublished_and_Reset()
    {
        // Without the clear, (0, 100, 0) at 10.5 would close the open check as unneeded.
        var state = RefreshedOnce();
        state.ClearPublished();
        Assert.Null(state.Published);
        Assert.False(Replaced(state, new Vector3(0f, 100f, 0f), 10.5));

        state.Publish(Pose(Vector3.Zero, Cos4Degrees), false, 11.0);
        ObserveSteady(state, 0, 16);
        state.NoteMissedRefresh();
        state.Reset();
        Assert.Equal(0.2, state.BuildEstimateSeconds, 6);
        Assert.False(state.HasMotion);
        Assert.Equal(Vector3.Zero, state.Velocity);
        Assert.Null(state.Published);
    }

    private static Vector3 TurnedAboutZ(float radians) => new(-MathF.Sin(radians), MathF.Cos(radians), 0f);

    private static ReferencePoseRefreshState.PublishedPose Pose(Vector3 centre, float forwardCos)
    {
        return new ReferencePoseRefreshState.PublishedPose(
            centre, Vector3.UnitY, forwardCos, FovY, Aspect, Radius, null);
    }

    private static ReferencePoseRefreshState Published(ReferencePoseRefreshState.PublishedPose pose)
    {
        var state = new ReferencePoseRefreshState();
        state.Publish(pose, false, 10.0);
        return state;
    }

    // A tolerant publication at the origin, then a pose refresh centred at (0, 400, 0), both at 10.0 s.
    private static ReferencePoseRefreshState RefreshedOnce()
    {
        var state = Published(Pose(Vector3.Zero, Cos4Degrees));
        state.Publish(Pose(new Vector3(0f, 400f, 0f), Cos4Degrees), true, 10.0);
        return state;
    }

    private static bool Contains(ReferencePoseRefreshState state, Vector3 position, Vector3 forward)
    {
        return state.PublishedContains(position, forward, FovY, Aspect, Radius, Slack);
    }

    private static bool Replaced(ReferencePoseRefreshState state, Vector3 position, double nowSeconds)
    {
        return state.ObserveReplacedEnvelope(position, Vector3.UnitY, FovY, Aspect, Radius, Slack, nowSeconds);
    }
}
