// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Raw binding data. Empty maps remain empty; they are not expanded to identity maps.</summary>
/// <param name="Address">Address of the serialized object.</param>
/// <param name="OriginalSkeletonName">Stored skeleton name, or null.</param>
/// <param name="Animation">Declared animation object address, or null.</param>
/// <param name="TransformTrackToBoneIndices">Stored signed transform map; no implicit entries are synthesized.</param>
/// <param name="FloatTrackToFloatSlotIndices">Stored signed float map; no implicit entries are synthesized.</param>
/// <param name="BlendHint">Raw signed blend hint value.</param>
internal sealed record Havok2010AnimationBinding(
    Havok2010Address Address,
    string? OriginalSkeletonName,
    Havok2010Address? Animation,
    ImmutableArray<short> TransformTrackToBoneIndices,
    ImmutableArray<short> FloatTrackToFloatSlotIndices,
    sbyte BlendHint);
