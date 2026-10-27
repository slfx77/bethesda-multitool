// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Detached selected-armor hand membership and its exact record owners; null membership is unavailable.</summary>
internal sealed record OriginalSkyrimEquipmentSlotResolution(bool? IncludesLeftHand, uint? EquipSlotFormId,
    uint? LeftHandSlotFormId, ImmutableArray<AssetRecordOwner> Sources, string? Reason);
