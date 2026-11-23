using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     A single piece of equipment resolved from NPC_ CNTO → ARMO.
/// </summary>
internal sealed class EquippedItem
{
    /// <summary>Biped slot flag for the Pip-Boy (bit 6).</summary>
    internal const uint PipBoyBipedFlag = 0x40;

    public uint BipedFlags { get; init; }
    public bool IsPowerArmor { get; init; }
    public EquipmentAttachmentMode AttachmentMode { get; init; }
    public string MeshPath { get; init; } = "";
    internal OriginalSkyrimArmature? SkyrimArmature { get; init; }

    /// <summary>The selected Fallout 4/76 armature and its sex-specific skin material, when present.</summary>
    internal FalloutActorArmature? FalloutArmature { get; init; }

    /// <summary>
    ///     Fallout 3 / New Vegas: the alternate-texture list of THIS model (the ARMO's or the ARMA's MODS for
    ///     the male biped model, MO3S for the female one) in stored order, each with its TXST record or null
    ///     when no loaded record has that FormID. Empty for every other game and for a model without a list.
    /// </summary>
    internal IReadOnlyList<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>> FalloutAlternateTextures
    {
        get;
        init;
    } = [];

    /// <summary>"MODS" or "MO3S": the field the list came from; null when the list is empty.</summary>
    internal string? FalloutAlternateTextureField { get; init; }
    internal List<EquipmentAssetOwner> AssetOwners { get; } = [];

    /// <summary>
    ///     True when the equipment set includes a Pip-Boy. Drives the engine's
    ///     PipBoyOn/PipBoyOff sleeve-variant toggle on armor meshes
    ///     (see <see cref="NifBlockParsers.IsSuppressedPipBoyVariantShape" />).
    /// </summary>
    internal static bool AnyPipBoy(IEnumerable<EquippedItem>? items)
    {
        return items != null &&
               items.Any(item => (item.BipedFlags & PipBoyBipedFlag) != 0);
    }
}

internal sealed record EquipmentAssetOwner(uint ArmorFormId, uint? AddonFormId, string Field,
    uint? InventoryFormId = null, uint? FormListId = null);
