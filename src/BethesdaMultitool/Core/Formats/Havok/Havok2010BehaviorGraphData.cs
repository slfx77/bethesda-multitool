// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Raw variable metadata, initial-value and indexed-string references without graph execution.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableInfos">Ordered raw role, flags and type fields without coercion.</param>
/// <param name="VariableInitialValues">Authored value storage, if present.</param>
/// <param name="StringData">Authored attribute, event, variable and character-property names.</param>
internal sealed record Havok2010BehaviorGraphData(
    Havok2010Address Address,
    ImmutableArray<Havok2010VariableInfo> VariableInfos,
    Havok2010Address? VariableInitialValues,
    Havok2010Address? StringData);
