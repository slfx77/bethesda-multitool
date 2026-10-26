// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>All stored skeleton arrays, without matching them to animation tracks.</summary>
/// <param name="Address">Address of the serialized object.</param>
/// <param name="Name">Stored name; null and empty remain distinct.</param>
/// <param name="ParentIndices">Stored signed parent indices.</param>
/// <param name="Bones">Ordered bone definitions.</param>
/// <param name="ReferencePose">Complete stored reference transforms.</param>
/// <param name="ReferenceFloats">Stored reference float values.</param>
/// <param name="FloatSlots">Stored nullable float-slot names.</param>
/// <param name="LocalFrames">Stored local-frame bindings.</param>
internal sealed record Havok2010Skeleton(
    Havok2010Address Address,
    string? Name,
    ImmutableArray<short> ParentIndices,
    ImmutableArray<Havok2010Bone> Bones,
    ImmutableArray<Havok2010ReferenceTransform> ReferencePose,
    ImmutableArray<float> ReferenceFloats,
    ImmutableArray<string?> FloatSlots,
    ImmutableArray<Havok2010LocalFrame> LocalFrames);
