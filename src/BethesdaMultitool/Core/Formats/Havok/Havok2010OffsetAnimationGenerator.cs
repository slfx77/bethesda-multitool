// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored offset-wrapper inputs; cached frames and runtime offsets are not interpreted.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable bindings, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="DefaultGenerator">Generator receiving the offset.</param>
/// <param name="OffsetClipGenerator">Authored offset clip identity.</param>
/// <param name="OffsetVariable">Unmodified stored control value.</param>
/// <param name="OffsetRangeStart">Unmodified authored range start.</param>
/// <param name="OffsetRangeEnd">Unmodified authored range end.</param>
internal sealed record Havok2010OffsetAnimationGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    Havok2010Address? DefaultGenerator,
    Havok2010Address? OffsetClipGenerator,
    float OffsetVariable,
    float OffsetRangeStart,
    float OffsetRangeEnd);
