// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Original character binding names, optional alternate filenames, and authored rig/behavior references.</summary>
/// <param name="Address">Declared virtual object address.</param>
/// <param name="AnimationNames">Authored clip binding names in source order.</param>
/// <param name="AnimationFilenames">Optional parallel source filenames, preserved without inferring missing entries.</param>
/// <param name="Name">Authored character name.</param>
/// <param name="RigName">Authored skeletal HKX reference.</param>
/// <param name="RagdollName">Authored ragdoll reference, retained but not evaluated.</param>
/// <param name="BehaviorFilename">Authored entry behavior-graph reference.</param>
internal sealed record Havok2010CharacterStringData(Havok2010Address Address,
    ImmutableArray<string?> AnimationNames, ImmutableArray<string?> AnimationFilenames,
    string? Name, string? RigName, string? RagdollName, string? BehaviorFilename)
{
    /// <summary>Ordered character-local property names, preserving nulls and duplicates for later binding admission.</summary>
    public ImmutableArray<string?> CharacterPropertyNames { get; init; } = [];

    /// <summary>Authored retargeting-mapper sources; a private pose requires this array to be empty.</summary>
    public ImmutableArray<string?> RetargetingSkeletonMapperFilenames { get; init; } = [];
}
