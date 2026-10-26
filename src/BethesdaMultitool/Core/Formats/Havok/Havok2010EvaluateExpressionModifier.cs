// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored expression modifier and enable value; expressions remain unevaluated source text.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Name">Stored modifier name.</param>
/// <param name="Enable">Stored enable value before variable binding.</param>
/// <param name="Expressions">Exact expression-array identity.</param>
internal sealed record Havok2010EvaluateExpressionModifier(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    bool Enable,
    Havok2010Address? Expressions);

