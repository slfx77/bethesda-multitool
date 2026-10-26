// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One raw serialized expression record.</summary>
/// <param name="Expression">Stored expression text.</param>
/// <param name="AssignmentVariableIndex">Stored assignment destination, including unresolved sentinels.</param>
/// <param name="AssignmentEventIndex">Stored event destination, including unresolved sentinels.</param>
/// <param name="EventMode">Uninterpreted serialized event mode.</param>
internal sealed record Havok2010ExpressionData(
    string? Expression,
    int AssignmentVariableIndex,
    int AssignmentEventIndex,
    sbyte EventMode);

