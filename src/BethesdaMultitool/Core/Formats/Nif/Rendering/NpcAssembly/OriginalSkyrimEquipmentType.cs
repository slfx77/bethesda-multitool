// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Complete ARMO ETYP evidence; absent and explicit zero retain the native null slot.</summary>
internal sealed record OriginalSkyrimEquipmentType(uint? FormId, ImmutableArray<string> Issues);
