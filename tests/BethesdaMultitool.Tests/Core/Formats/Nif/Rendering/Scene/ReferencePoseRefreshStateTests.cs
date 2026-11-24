using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene.PoseRefreshSequences;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The pose refresh collaborator's motion window and build estimate: the measured pose-timer and frame-time
///     sequences, a key tap, a jump, a stall and a reversal, replayed on the steady sequence of
///     <see cref="PoseRefreshSequences" />. The published envelope is covered by ReferencePoseRefreshEnvelopeTests.
/// </summary>
public sealed class ReferencePoseRefreshStateTests
{
    [Fact]
    public void First_observations_have_no_motion()
    {
        var state = new ReferencePoseRefreshState();
        for (var k = 0; k <= 12; k++)
        {
            Observe(state, k);
            Assert.False(state.HasMotion);
            Assert.Equal(Vector3.Zero, state.Velocity);
            Assert.Equal(Vector3.Zero, state.CullLead(Slack));
        }
    }

    [Fact]
    public void Velocity_is_the_window_displacement_over_the_window_time()
    {
        var state = Steady(13);
        Observe(state, 13);
        Assert.True(state.HasMotion);

        Observe(state, 14);
        Observe(state, 15);
        Assert.Equal(2048f, state.Velocity.Y, 0.01f);
        Assert.Equal(0f, state.Velocity.X);
        Assert.Equal(0f, state.Velocity.Z);
        Assert.Equal(0f, state.AngularSpeed);
    }

    [Fact]
    public void Same_instant_is_ignored()
    {
        var state = Steady();
        var velocity = state.Velocity;

        state.ObserveFrame(new Vector3(0f, 9999f, 0f), Vector3.UnitY, Time(15) + 0.0005, Slack);
        Assert.Equal(velocity, state.Velocity);
        Observe(state, 16);
        Assert.Equal(2048f, state.Velocity.Y, 0.01f);
    }

    /// <summary>The profiler's pose timer: a frame pair would read 1,360 and 4,100 units a second.</summary>
    [Fact]
    public void A_slow_frame_then_a_catch_up_frame_keep_the_velocity()
    {
        var state = Steady();

        // 418 units over 0.2125 s, then 436 units over 0.20125 s: both within 10 % of 2,048.
        state.ObserveFrame(new Vector3(0f, 514f, 0f), Vector3.UnitY, Time(15) + 0.025, Slack);
        Assert.Equal(1967.06f, state.Velocity.Y, 1f);
        state.ObserveFrame(new Vector3(0f, 596f, 0f), Vector3.UnitY, Time(15) + 0.045, Slack);
        Assert.Equal(2166.46f, state.Velocity.Y, 1f);
    }

    /// <summary>The application's filtered timestep: a frame pair would read 1,280 and 4,000 units a second.</summary>
    [Fact]
    public void Uneven_frame_times_at_a_constant_step_keep_the_velocity()
    {
        var state = Steady();

        // 416 units over 0.2125 s, then 416 units over 0.204875 s.
        state.ObserveFrame(new Vector3(0f, 512f, 0f), Vector3.UnitY, Time(15) + 0.025, Slack);
        Assert.Equal(1957.65f, state.Velocity.Y, 1f);
        state.ObserveFrame(new Vector3(0f, 544f, 0f), Vector3.UnitY, Time(15) + 0.033, Slack);
        Assert.Equal(2030.51f, state.Velocity.Y, 1f);
    }

    [Fact]
    public void A_held_frame_between_moving_frames_keeps_the_motion()
    {
        var state = Steady();

        // 384 units over 0.203125 s.
        state.ObserveFrame(Along(15), Vector3.UnitY, Time(16), Slack);
        Assert.True(state.HasMotion);
        Assert.Equal(1890.46f, state.Velocity.Y, 1f);
    }

    [Fact]
    public void A_held_frame_then_a_double_step_does_not_double_the_velocity()
    {
        var state = Steady();
        state.ObserveFrame(Along(15), Vector3.UnitY, Time(16), Slack);

        Observe(state, 17);
        Assert.Equal(2048f, state.Velocity.Y, 0.01f);
    }

    [Fact]
    public void Rest_longer_than_the_rest_time_drops_the_motion()
    {
        var state = Steady();

        for (var held = 1; held <= 3; held++)
        {
            state.ObserveFrame(Along(15), Vector3.UnitY, Time(15 + held), Slack);
            Assert.True(state.HasMotion, $"held observation {held} ({held / 64.0:0.000} s) still moves");
        }

        // 0.0625 s without movement is over the 0.05 s rest time.
        state.ObserveFrame(Along(15), Vector3.UnitY, Time(19), Slack);
        Assert.False(state.HasMotion);
    }

    /// <summary>
    ///     Held frames up to the 0.05 s rest time count toward the window, so a tap gives no motion while it and
    ///     the held frames after it stay under the window (here 0.2 s).
    /// </summary>
    [Fact]
    public void A_tap_shorter_than_the_window_gives_no_motion()
    {
        var state = new ReferencePoseRefreshState();
        var y = 0f;
        for (var k = 0; k < 26; k++)
        {
            // Ten observations at rest, six moving by 32 units, ten at rest.
            if (k is >= 10 and < 16)
            {
                y += 32f;
            }

            state.ObserveFrame(new Vector3(0f, y, 0f), Vector3.UnitY, Time(k), Slack);
            Assert.False(state.HasMotion, $"observation {k} has motion");
            Assert.Equal(Vector3.Zero, state.CullLead(Slack));
        }
    }

    [Fact]
    public void A_jump_gives_no_motion_and_no_lead()
    {
        var state = Steady();

        state.ObserveFrame(new Vector3(600f, 512f, 0f), Vector3.UnitY, Time(16), Slack);
        Assert.False(state.HasMotion);
        Assert.Equal(Vector3.Zero, state.CullLead(Slack));
        for (var j = 1; j <= 12; j++)
        {
            state.ObserveFrame(new Vector3(600f, 512f + (32f * j), 0f), Vector3.UnitY, Time(16 + j), Slack);
            Assert.False(state.HasMotion, $"observation {j} after the jump has motion");
        }

        state.ObserveFrame(new Vector3(600f, 512f + (32f * 13), 0f), Vector3.UnitY, Time(29), Slack);
        Assert.True(state.HasMotion);
    }

    [Fact]
    public void A_stale_observation_drops_the_motion()
    {
        var state = Steady();

        state.ObserveFrame(Along(16), Vector3.UnitY, Time(15) + 0.6, Slack);
        Assert.False(state.HasMotion);
    }

    [Fact]
    public void A_reversal_restarts_the_run()
    {
        var state = Steady();

        for (var j = 1; j <= 12; j++)
        {
            state.ObserveFrame(new Vector3(0f, 480f - (32f * j), 0f), Vector3.UnitY, Time(15 + j), Slack);
            Assert.False(state.HasMotion, $"reversed step {j} has motion");
        }

        state.ObserveFrame(new Vector3(0f, 480f - (32f * 13), 0f), Vector3.UnitY, Time(28), Slack);
        Assert.True(state.HasMotion);
        Assert.Equal(-2048f, state.Velocity.Y, 0.01f);
        Assert.Equal(0f, state.Velocity.X);
    }

    [Fact]
    public void A_sharp_corner_restarts_the_run_and_a_gentle_turn_does_not()
    {
        var corner = Steady();
        corner.ObserveFrame(new Vector3(32f, 480f, 0f), Vector3.UnitY, Time(16), Slack);
        Assert.False(corner.HasMotion);

        // A 32-unit step 30 degrees off the run.
        var gentle = Steady();
        gentle.ObserveFrame(new Vector3(16f, 507.71f, 0f), Vector3.UnitY, Time(16), Slack);
        Assert.True(gentle.HasMotion);
    }

    [Fact]
    public void Equal_observations_give_no_motion()
    {
        var state = new ReferencePoseRefreshState();
        for (var k = 0; k < 20; k++)
        {
            state.ObserveFrame(new Vector3(100f, 200f, 300f), Vector3.UnitY, Time(k), Slack);
            Assert.False(state.HasMotion);
            Assert.Equal(Vector3.Zero, state.Velocity);
            Assert.Equal(Vector3.Zero, state.CullLead(Slack));
        }
    }

    [Fact]
    public void Angular_speed_is_measured_over_the_window()
    {
        // 0.13 rad over 0.203125 s.
        Assert.Equal(0.64f, Turning().AngularSpeed, 0.005f);
    }

    [Fact]
    public void Motion_along_Z_leads_along_Z()
    {
        var state = new ReferencePoseRefreshState();
        for (var k = 0; k < 16; k++)
        {
            state.ObserveFrame(new Vector3(0f, 0f, -32f * k), Vector3.UnitY, Time(k), Slack);
        }

        Assert.Equal(-2048f, state.Velocity.Z, 0.01f);
        Assert.Equal(0f, state.Velocity.Y);
        AssertLead(new Vector3(0f, 0f, -384f), state);
    }

    [Fact]
    public void ForgetMotion_needs_a_full_window_again()
    {
        var state = Steady();
        state.ForgetMotion();
        Assert.False(state.HasMotion);

        for (var k = 16; k <= 28; k++)
        {
            Observe(state, k);
            Assert.False(state.HasMotion, $"observation {k - 15} after ForgetMotion has motion");
        }

        Observe(state, 29);
        Assert.True(state.HasMotion);
    }

    [Fact]
    public void The_window_follows_the_estimate()
    {
        var state = new ReferencePoseRefreshState();
        state.BeginBuild();
        foreach (var expected in new[] { 0.125, 0.0875, 0.06875 })
        {
            state.CompleteBuild(0.05, 1.0);
            Assert.Equal(expected, state.BuildEstimateSeconds, 6);
        }

        Assert.Equal(0.1, state.WindowSeconds, 6);

        var slow = new ReferencePoseRefreshState();
        slow.BeginBuild();
        slow.CompleteBuild(0.9, 1.0);
        Assert.Equal(0.9, slow.BuildEstimateSeconds, 6);
        Assert.Equal(0.5, slow.WindowSeconds, 6);
    }

    [Fact]
    public void CullLead_is_zero_without_motion_and_uses_estimate_plus_safety()
    {
        var state = new ReferencePoseRefreshState();
        Assert.Equal(Vector3.Zero, state.CullLead(Slack));

        // 2,048 x (0.2 + 0.05) = 512, clamped to a length of 384.
        ObserveSteady(state, 0, 16);
        AssertLead(new Vector3(0f, 384f, 0f), state);

        // Estimate 0.15: 2,048 x 0.2 = 409.6, still clamped.
        state.BeginBuild();
        state.CompleteBuild(0.1, 1.0);
        Assert.Equal(0.15, state.BuildEstimateSeconds, 6);
        AssertLead(new Vector3(0f, 384f, 0f), state);

        // Estimates 0.125 then 0.1125: 2,048 x 0.1625 = 332.8.
        state.CompleteBuild(0.1, 1.0);
        state.CompleteBuild(0.1, 1.0);
        Assert.Equal(0.1125, state.BuildEstimateSeconds, 6);
        AssertLead(new Vector3(0f, 332.8f, 0f), state);
    }

    [Fact]
    public void CompleteBuild_scales_an_early_finish_and_ignores_an_interrupted_build()
    {
        // 0.1 s staged for a quarter of the work measures 0.4 s.
        var early = new ReferencePoseRefreshState();
        early.BeginBuild();
        early.CompleteBuild(0.1, 0.25);
        Assert.Equal(0.4, early.BuildEstimateSeconds, 6);

        var exactPass = new ReferencePoseRefreshState();
        exactPass.BeginBuild();
        exactPass.ForgetMotion();
        exactPass.CompleteBuild(0.9, 1.0);
        Assert.Equal(0.2, exactPass.BuildEstimateSeconds, 6);

        var stall = new ReferencePoseRefreshState();
        stall.BeginBuild();
        ObserveSteady(stall, 0, 16);
        stall.ObserveFrame(Along(16), Vector3.UnitY, Time(15) + 0.6, Slack);
        stall.CompleteBuild(0.9, 1.0);
        Assert.Equal(0.2, stall.BuildEstimateSeconds, 6);
        stall.BeginBuild();
        stall.CompleteBuild(0.9, 1.0);
        Assert.Equal(0.9, stall.BuildEstimateSeconds, 6);
    }

    [Fact]
    public void A_long_frame_inside_a_staged_build_is_not_measured_as_build_time()
    {
        // One frame of 0.35 s during the slices: under the half second that drops the motion window, so the
        // motion stays known, but the build measured across it is not a measurement of the build.
        var state = new ReferencePoseRefreshState();
        ObserveSteady(state, 0, 16);
        state.BeginBuild();
        state.ObserveFrame(Along(16), Vector3.UnitY, Time(15) + 0.35, Slack);
        Assert.True(state.HasMotion);
        state.CompleteBuild(0.47, 1.0);
        Assert.Equal(0.2, state.BuildEstimateSeconds, 6);

        // The next build, on ordinary frames, is measured again.
        state.BeginBuild();
        state.ObserveFrame(Along(17), Vector3.UnitY, Time(15) + 0.35 + (1.0 / 64.0), Slack);
        state.CompleteBuild(0.12, 1.0);
        Assert.Equal(0.16, state.BuildEstimateSeconds, 6);
    }

    [Fact]
    public void NoteMissedRefresh_lowers_the_estimate()
    {
        var state = new ReferencePoseRefreshState();
        state.NoteMissedRefresh();
        Assert.Equal(0.18, state.BuildEstimateSeconds, 6);
    }

    [Fact]
    public void RefreshRefusedLastFrame_holds_the_last_note()
    {
        var state = new ReferencePoseRefreshState();
        Assert.False(state.RefreshRefusedLastFrame);
        state.NoteRefreshRefused(true);
        Assert.True(state.RefreshRefusedLastFrame);
        state.NoteRefreshRefused(false);
        Assert.False(state.RefreshRefusedLastFrame);
        state.NoteRefreshRefused(true);
        state.Reset();
        Assert.False(state.RefreshRefusedLastFrame);
    }

    private static void AssertLead(Vector3 expected, ReferencePoseRefreshState state)
    {
        var lead = state.CullLead(Slack);
        Assert.Equal(expected.X, lead.X, 0.01f);
        Assert.Equal(expected.Y, lead.Y, 0.01f);
        Assert.Equal(expected.Z, lead.Z, 0.01f);
    }
}
