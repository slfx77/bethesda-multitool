// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Detached EQUP parents and DATA, whose value is not used by CheckForSlotConflict.</summary>
/// <param name="Parents">Immutable parent identities in authored order, file-local when scanned and rebased in a selected index. Invalid zero or repeated entries are retained with issues.</param>
/// <param name="Flags">The complete DATA word; null means no unique complete word was available. Slot-conflict traversal does not interpret this value.</param>
/// <param name="Issues">Immutable framing and value failures that prevent this record from qualifying a slot closure.</param>
internal sealed record OriginalSkyrimEquipSlot(ImmutableArray<uint> Parents, uint? Flags, ImmutableArray<string> Issues);
