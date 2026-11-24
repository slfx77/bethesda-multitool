using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     Synthetic camera sequences for the pose refresh tests. "Steady" is observations k = 0, 1, ... at
///     t = 100 + k/64 s (0.015625 s apart, exact in binary) at (0, 32k, 0) facing +Y: 2,048 units a second. With the
///     initial 0.2 s estimate the shortest stretch of at least 0.2 s is 13 steps (0.203125 s), so the 14th
///     observation is the first with a motion.
/// </summary>
internal static class PoseRefreshSequences
{
    internal const float Slack = 512f;

    internal static double Time(int k) => 100.0 + (k / 64.0);

    internal static Vector3 Along(int k) => new(0f, 32f * k, 0f);

    internal static void Observe(ReferencePoseRefreshState state, int k)
    {
        state.ObserveFrame(Along(k), Vector3.UnitY, Time(k), Slack);
    }

    internal static void ObserveSteady(ReferencePoseRefreshState state, int first, int count)
    {
        for (var k = first; k < first + count; k++)
        {
            Observe(state, k);
        }
    }

    /// <summary>A new state after the steady observations k = 0 to <paramref name="count" /> - 1.</summary>
    internal static ReferencePoseRefreshState Steady(int count = 16)
    {
        var state = new ReferencePoseRefreshState();
        ObserveSteady(state, 0, count);
        return state;
    }

    /// <summary>Sixteen steady positions with the forward turning 0.01 rad a step about Z: 0.64 rad/s.</summary>
    internal static ReferencePoseRefreshState Turning()
    {
        var state = new ReferencePoseRefreshState();
        for (var k = 0; k < 16; k++)
        {
            var forward = new Vector3(MathF.Sin(0.01f * k), MathF.Cos(0.01f * k), 0f);
            state.ObserveFrame(Along(k), forward, Time(k), Slack);
        }

        return state;
    }
}
