// SPDX-License-Identifier: 0BSD

using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>
///     A default animated reference frame (hkaDefaultAnimatedReferenceFrame): the motion a clip extracts from its root.
///     Each sample holds the frame's translation in its first three lanes and its turn about the up axis in the fourth.
/// </summary>
/// <param name="Address">Address of the serialized object.</param>
/// <param name="Up">The up axis.</param>
/// <param name="Forward">The forward axis.</param>
/// <param name="Duration">The clip's length in seconds.</param>
/// <param name="Samples">One sample per frame, in time order.</param>
internal sealed record Havok2010AnimatedReferenceFrame(
    Havok2010Address Address,
    Vector4 Up,
    Vector4 Forward,
    float Duration,
    ImmutableArray<Vector4> Samples)
{
    /// <summary>The largest translation or turn any sample may hold for the frame to count as standing still.</summary>
    internal const float StillTolerance = 1e-4f;

    /// <summary>Whether every sample stays at the origin, unturned: the clip moves nothing out of its root.</summary>
    internal bool StaysStill => Samples.All(static sample => float.IsFinite(sample.X) && float.IsFinite(sample.Y) &&
        float.IsFinite(sample.Z) && float.IsFinite(sample.W) && MathF.Abs(sample.X) <= StillTolerance &&
        MathF.Abs(sample.Y) <= StillTolerance && MathF.Abs(sample.Z) <= StillTolerance &&
        MathF.Abs(sample.W) <= StillTolerance);
}
