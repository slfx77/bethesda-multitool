// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored graph string tables in original index order, separate from graph evaluation.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="EventNames">Ordered event names.</param>
/// <param name="AttributeNames">Ordered attribute names.</param>
/// <param name="VariableNames">Ordered graph variable names.</param>
/// <param name="CharacterPropertyNames">Ordered character-property names.</param>
internal sealed record Havok2010BehaviorGraphStringData(
    Havok2010Address Address,
    ImmutableArray<string?> EventNames,
    ImmutableArray<string?> AttributeNames,
    ImmutableArray<string?> VariableNames,
    ImmutableArray<string?> CharacterPropertyNames);

