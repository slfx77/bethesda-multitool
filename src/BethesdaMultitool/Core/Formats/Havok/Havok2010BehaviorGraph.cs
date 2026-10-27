// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored graph root and data references; runtime clones and active state are not interpreted.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored bindings, if present.</param>
/// <param name="Name">Stored graph name.</param>
/// <param name="VariableMode">Uninterpreted signed variable-lifetime mode.</param>
/// <param name="RootGenerator">Authored root generator, if present.</param>
/// <param name="Data">Graph data containing initial values and indexed names.</param>
internal sealed record Havok2010BehaviorGraph(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    sbyte VariableMode,
    Havok2010Address? RootGenerator,
    Havok2010Address? Data);
