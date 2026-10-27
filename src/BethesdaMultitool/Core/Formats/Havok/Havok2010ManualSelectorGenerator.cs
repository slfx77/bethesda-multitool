// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored selector children and raw selection input, distinct from a runtime current child.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored selection bindings, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="Generators">Ordered children, retaining nulls and aliases.</param>
/// <param name="SelectedGeneratorIndex">Raw signed selected index, without range coercion or child selection.</param>
internal sealed record Havok2010ManualSelectorGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    ImmutableArray<Havok2010Address?> Generators,
    sbyte SelectedGeneratorIndex);
