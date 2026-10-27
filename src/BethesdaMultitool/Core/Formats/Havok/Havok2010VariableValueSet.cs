// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Owned raw initial values; word bits have no inferred integer, Boolean or floating-point meaning.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="WordVariableValues">Exact ordered 32-bit values, including nonfinite floating-point encodings.</param>
/// <param name="QuadVariableValues">Ordered four-component values without normalization.</param>
/// <param name="VariantVariableValues">Ordered referenced objects, preserving nulls and aliases.</param>
internal sealed record Havok2010VariableValueSet(
    Havok2010Address Address,
    ImmutableArray<uint> WordVariableValues,
    ImmutableArray<Vector4> QuadVariableValues,
    ImmutableArray<Havok2010Address?> VariantVariableValues);
