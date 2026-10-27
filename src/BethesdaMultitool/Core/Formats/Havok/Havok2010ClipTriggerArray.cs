// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Owned clip events in authored order without sorting or dispatch.</summary>
/// <param name="Address">Serialized virtual object identity.</param>
/// <param name="Triggers">Raw authored trigger records.</param>
internal sealed record Havok2010ClipTriggerArray(
    Havok2010Address Address,
    ImmutableArray<Havok2010ClipTrigger> Triggers);
