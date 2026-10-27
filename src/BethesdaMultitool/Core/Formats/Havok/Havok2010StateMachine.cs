// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored startup inputs and state references; no state is selected and runtime overrides are not interpreted.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored bindings, including any bound start-state value.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="StartStateChooser">Custom chooser identity, retained without invocation.</param>
/// <param name="StartStateId">Raw authored start-state identifier.</param>
/// <param name="SyncVariableIndex">Raw synchronized-variable index, including negative sentinels.</param>
/// <param name="StartStateMode">Uninterpreted signed startup mode.</param>
/// <param name="States">Ordered state identities, retaining nulls and aliases.</param>
/// <param name="WildcardTransitions">Uninterpreted wildcard-transition container identity.</param>
internal sealed record Havok2010StateMachine(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    Havok2010Address? StartStateChooser,
    int StartStateId,
    int SyncVariableIndex,
    sbyte StartStateMode,
    ImmutableArray<Havok2010Address?> States,
    Havok2010Address? WildcardTransitions);
