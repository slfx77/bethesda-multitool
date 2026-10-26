// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored modifier-before-generator relationship without executing either object.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="Modifier">Exact modifier identity.</param>
/// <param name="Generator">Exact child generator identity.</param>
internal sealed record Havok2010ModifierGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    Havok2010Address? Modifier,
    Havok2010Address? Generator);

