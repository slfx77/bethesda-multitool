// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored state properties and opaque notification/transition identities without activation.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored state bindings, if present.</param>
/// <param name="Listeners">Ordered listener identities, preserving nulls and repeated references.</param>
/// <param name="EnterNotifyEvents">Uninterpreted enter-notification container.</param>
/// <param name="ExitNotifyEvents">Uninterpreted exit-notification container.</param>
/// <param name="Transitions">Uninterpreted transition container.</param>
/// <param name="Generator">Authored generator identity, if present.</param>
/// <param name="Name">Stored state name.</param>
/// <param name="StateId">Raw authored identifier; uniqueness is a later semantic admission check.</param>
/// <param name="Probability">Unmodified stored random-start probability.</param>
/// <param name="Enable">Stored Boolean enable flag.</param>
internal sealed record Havok2010StateMachineStateInfo(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    ImmutableArray<Havok2010Address?> Listeners,
    Havok2010Address? EnterNotifyEvents,
    Havok2010Address? ExitNotifyEvents,
    Havok2010Address? Transitions,
    Havok2010Address? Generator,
    string? Name,
    int StateId,
    float Probability,
    bool Enable);
