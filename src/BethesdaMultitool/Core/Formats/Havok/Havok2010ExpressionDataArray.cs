// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Ordered source expressions and destination indices; no expression syntax is inferred.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="Expressions">Owned expression records in authored order.</param>
internal sealed record Havok2010ExpressionDataArray(
    Havok2010Address Address,
    ImmutableArray<Havok2010ExpressionData> Expressions);

