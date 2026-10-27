// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored ordered modifier references; unknown modifiers remain identities rather than implicit no-ops.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored list bindings, if present.</param>
/// <param name="Name">Stored modifier name.</param>
/// <param name="Enable">Stored Boolean enable flag.</param>
/// <param name="Modifiers">Ordered modifier identities, preserving nulls and aliases.</param>
internal sealed record Havok2010ModifierList(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    bool Enable,
    ImmutableArray<Havok2010Address?> Modifiers);
