// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Ordered raw bone weights, without normalization, name remapping, or mask expansion.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Weights">Stored Float32 slots in skeleton index order.</param>
internal sealed record Havok2010BoneWeightArray(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    ImmutableArray<float> Weights);

