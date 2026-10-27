// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The selected DOBJ's explicit LHEQ reference, without assuming a fixed plugin FormID.</summary>
/// <param name="LeftHandSlotFormId">The retained LHEQ candidate, file-local when scanned and rebased in a selected index; a value alone does not establish validity when entries are duplicated or null.</param>
/// <param name="Issues">Immutable failures; absence, zero, duplicates or malformed DNAM storage prevent acceptance.</param>
internal sealed record OriginalSkyrimDefaultObjects(uint? LeftHandSlotFormId, ImmutableArray<string> Issues);
