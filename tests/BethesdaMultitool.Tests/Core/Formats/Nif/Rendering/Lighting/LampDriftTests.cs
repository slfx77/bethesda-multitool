using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Lighting;

/// <summary>The random drift of a flickering lamp's phases.</summary>
public sealed class LampDriftTests
{
    /// <summary>Every frame moves a phase by at least the smallest step and at most the smallest plus the spread.</summary>
    [Theory]
    [InlineData(0, 1.1f, 12f)]
    [InlineData(1, 1.2f, 12f)]
    [InlineData(2, 1.3f, 18f)]
    public void Each_frame_moves_a_phase_by_a_step_the_games_can_draw(int phase, float slowest, float spread)
    {
        const double frame = 1.0 / LampDrift.StepsPerSecond;
        var steps = new List<double>();
        var last = LampDrift.Phase(phase, slowest, spread, 1f, 7, 0);
        for (var at = 1; at < LampDrift.Steps * 2; at++)
        {
            var next = LampDrift.Phase(phase, slowest, spread, 1f, 7, at * frame);
            var step = (next - last + Math.Tau) % Math.Tau / frame;
            Assert.InRange(step, slowest - 0.05, slowest + spread + 0.05);
            steps.Add(step);
            last = next;
        }

        Assert.InRange(steps.Average(), slowest + spread * 0.48, slowest + spread * 0.52);
        Assert.True(steps.Min() < slowest + spread * 0.01);
        Assert.True(steps.Max() > slowest + spread * 0.99);
    }

    [Fact]
    public void A_phase_stays_within_one_turn_and_runs_smoothly_between_two_frames()
    {
        for (var at = 0; at < 2000; at++)
        {
            Assert.InRange(LampDrift.Phase(2, 1.3f, 18f, 1f, 99, at * 0.37), 0f, MathF.Tau);
        }

        var first = LampDrift.Phase(0, 1.1f, 12f, 0.01f, 3, 1.0);
        var between = LampDrift.Phase(0, 1.1f, 12f, 0.01f, 3, 1.0 + 0.5 / 60);
        var second = LampDrift.Phase(0, 1.1f, 12f, 0.01f, 3, 1.0 + 1.0 / 60);
        Assert.Equal((first + second) / 2, between, 5);
    }

    [Fact]
    public void A_time_before_the_start_counts_as_the_start()
    {
        Assert.Equal(LampDrift.Phase(1, 1.2f, 12f, 1f, 5, 0), LampDrift.Phase(1, 1.2f, 12f, 1f, 5, -3));
    }
}
