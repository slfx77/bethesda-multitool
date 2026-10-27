// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Complete ARMO ETYP evidence; absent and explicit zero retain the native null slot.</summary>
/// <param name="FormId">The ETYP value, file-local when scanned and rebased in a selected index; null means absent or unusable, distinguished by <paramref name="Issues" />. Zero preserves an explicit native null slot.</param>
/// <param name="Issues">Immutable source-validation failures; an empty array permits the retained value or legitimate absence to be interpreted.</param>
internal sealed record OriginalSkyrimEquipmentType(uint? FormId, ImmutableArray<string> Issues);
