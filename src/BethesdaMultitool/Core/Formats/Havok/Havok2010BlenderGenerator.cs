// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Authored ordered blender inputs and raw mode fields; no state or pose is evaluated.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="VariableBindingSet">Authored variable-binding set, if present.</param>
/// <param name="Name">Stored generator name.</param>
/// <param name="ReferencePoseWeightThreshold">Stored per-bone reference-pose threshold.</param>
/// <param name="Flags">Uninterpreted serialized mode flags.</param>
/// <param name="SubtractLastChild">Authored subtraction option.</param>
/// <param name="Children">Ordered child identities, retaining nulls and repeated references.</param>
/// <param name="IndexOfSyncMasterChild">Raw signed synchronization-master index; minus one selects no master.</param>
internal sealed record Havok2010BlenderGenerator(
    Havok2010Address Address,
    Havok2010Address? VariableBindingSet,
    string? Name,
    float ReferencePoseWeightThreshold,
    short Flags,
    bool SubtractLastChild,
    ImmutableArray<Havok2010Address?> Children,
    short IndexOfSyncMasterChild = -1);

