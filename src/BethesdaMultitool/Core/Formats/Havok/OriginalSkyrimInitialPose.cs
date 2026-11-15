// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>An owned initial animation-generator pose, distinct from gameplay animation and world-dependent modifiers.</summary>
/// <param name="BaseAnimation">The complete normal clip whose binding establishes native node and visibility correspondence.</param>
/// <param name="Skeleton">The authored rig used by every selected child.</param>
/// <param name="Transforms">Final local transforms in skeleton bone order.</param>
/// <param name="Floats">Base-clip float tracks before the source binding map.</param>
/// <param name="SourceDigest">Digest of the selected source files and explicit preview inputs.</param>
/// <param name="SelectionTrace">The followed authored graph and object identities.</param>
/// <param name="ExcludedModifiers">World/gameplay modifiers deliberately outside this initial generator-pose contract.</param>
internal sealed record OriginalSkyrimInitialPose(
    Havok2010Packfile BaseAnimation,
    Havok2010Packfile Skeleton,
    ImmutableArray<Havok2010SplineTransform> Transforms,
    ImmutableArray<float> Floats,
    string SourceDigest,
    ImmutableArray<string> SelectionTrace,
    ImmutableArray<string> ExcludedModifiers)
{
    /// <summary>Whether every consumed source passed the exact SSE sword-and-shield startup profile.</summary>
    internal bool UsesSkyrimSpecialEditionSources { get; init; }

    /// <summary>Owned selected-generator continuation, when every active time-dependent operation is qualified.</summary>
    internal OriginalSkyrimPoseDefinition? PreparedPlayback { get; init; }

    /// <summary>Why this valid static pose cannot also be offered as timed neutral playback.</summary>
    internal string? PlaybackUnavailableReason { get; init; }
}
