// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Complete ordered transform and float tracks; no skeleton or visibility semantics are inferred.</summary>
/// <param name="Transforms">Local transform tracks in stored order.</param>
/// <param name="Floats">Float tracks in stored order, without applying the binding map.</param>
internal sealed record Havok2010SplineSample(
    ImmutableArray<Havok2010SplineTransform> Transforms,
    ImmutableArray<float> Floats);
