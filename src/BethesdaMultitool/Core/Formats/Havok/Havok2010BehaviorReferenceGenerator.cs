// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Exact authored reference to another behavior file; no generator state is selected.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="BehaviorName">Stored behavior filename, without path rewriting.</param>
internal sealed record Havok2010BehaviorReferenceGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    string? BehaviorName);
