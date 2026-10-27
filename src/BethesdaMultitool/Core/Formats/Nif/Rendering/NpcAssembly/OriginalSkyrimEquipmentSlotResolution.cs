// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Detached selected-armor hand membership and its exact record owners; null membership is unavailable.</summary>
/// <param name="IncludesLeftHand">True for proven intersecting slot closures, false only for absent or zero armor ETYP, and null for unavailable or unsupported evidence.</param>
/// <param name="EquipSlotFormId">The armor's ETYP identity in the selected namespace, when available; zero preserves an explicit null slot.</param>
/// <param name="LeftHandSlotFormId">The selected DOBJ LHEQ identity, when reached and available.</param>
/// <param name="Sources">Immutable detached record-owner metadata collected during resolution, including refusal evidence; no source stream or lease is owned.</param>
/// <param name="Reason">The diagnostic for unavailable membership, or null when membership is established.</param>
internal sealed record OriginalSkyrimEquipmentSlotResolution(bool? IncludesLeftHand, uint? EquipSlotFormId,
    uint? LeftHandSlotFormId, ImmutableArray<AssetRecordOwner> Sources, string? Reason);
