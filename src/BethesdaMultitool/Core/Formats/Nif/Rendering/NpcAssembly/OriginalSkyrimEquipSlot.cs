// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Detached EQUP parents and DATA, whose value is not used by CheckForSlotConflict.</summary>
internal sealed record OriginalSkyrimEquipSlot(ImmutableArray<uint> Parents, uint? Flags, ImmutableArray<string> Issues);
