// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The selected original Skyrim ammunition, its actual base-inventory count and authored model dependencies.</summary>
/// <param name="FormId">Selected AMMO identity in the appearance index's namespace.</param>
/// <param name="Count">Positive source inventory count, not a number of generated arrow meshes.</param>
/// <param name="MeshPath">Normalized authored MODL path.</param>
/// <param name="Owner">Immutable source identity for the selected AMMO record.</param>
/// <param name="AlternateTextures">Owned ordered snapshot of model swaps and their selected immutable TXST records.</param>
internal sealed record OriginalSkyrimAmmunitionVisual(
    uint FormId,
    int Count,
    string MeshPath,
    AssetRecordOwner Owner,
    IReadOnlyList<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>> AlternateTextures)
{
    /// <summary>Resolved source actor whose unchanged CNTO container supplied the selected count.</summary>
    public uint? InventoryActorFormId { get; init; }
}
