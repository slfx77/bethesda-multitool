// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored bone-switch default and ordered child references, excluding runtime outputs.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="DefaultGenerator">Generator supplying the initial complete output.</param>
/// <param name="Children">Ordered bone-data references, preserving nulls and aliases.</param>
internal sealed record Havok2010BoneSwitchGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    Havok2010Address? DefaultGenerator,
    ImmutableArray<Havok2010Address?> Children);
