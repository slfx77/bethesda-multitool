// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The selected DOBJ's explicit LHEQ reference, without assuming a fixed plugin FormID.</summary>
internal sealed record OriginalSkyrimDefaultObjects(uint? LeftHandSlotFormId, ImmutableArray<string> Issues);
