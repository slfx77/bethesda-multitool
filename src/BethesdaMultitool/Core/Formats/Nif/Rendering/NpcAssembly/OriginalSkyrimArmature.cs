using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Authored ARMA selection retained until actual partition/material assembly.</summary>
/// <param name="ArmorFormId">The owning armor record identity.</param>
/// <param name="AddonFormId">The selected armor-addon record identity.</param>
/// <param name="Slots">The addon slots used for biped visibility.</param>
/// <param name="OwningArmorFlags">The owning ARMO's slots, distinct from the addon's extended skin coverage.</param>
/// <param name="Priority">The selected sex's addon priority.</param>
/// <param name="ModelCount">The selected sex's authored model count.</param>
/// <param name="AuthoredModelPath">The model path before endpoint selection.</param>
/// <param name="RequiredCompanionPath">The other required weight endpoint, or null for an unpaired model.</param>
/// <param name="IsSkin">Whether this addon was selected as the actor's skin.</param>
/// <param name="EffectiveFemale">Whether the selected model uses the female source fields.</param>
/// <param name="TextureSet">The selected source texture override, if present.</param>
/// <param name="NormalizedWeight">Actor weight divided by 100 for an intermediate blend; null selects an exact endpoint.</param>
internal sealed record OriginalSkyrimArmature(
    uint ArmorFormId,
    uint AddonFormId,
    uint Slots,
    uint OwningArmorFlags,
    byte Priority,
    byte ModelCount,
    string AuthoredModelPath,
    string? RequiredCompanionPath,
    bool IsSkin,
    bool EffectiveFemale,
    TextureSetRecord? TextureSet,
    float? NormalizedWeight = null)
{
    /// <summary>The original actor weight before version-specific float32 normalization; null means unavailable.</summary>
    /// <remarks>Retained for SSE multiplication by 0.01; original Skyrim continues using NormalizedWeight.</remarks>
    public float? AuthoredWeight { get; init; }

    /// <summary>Resolved per-geometry MO2S/MO3S replacements in stored order; a null value denotes built-in FormID 00000028 hiding.</summary>
    /// <remarks>Detached source values; numeric indices refer to the complete original model hierarchy, before hidden shapes are removed.</remarks>
    public IReadOnlyList<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>> AlternateTextures { get; init; } = [];
    /// <summary>The selected addon's authored weapon adjustment; null retains an unresolved source value.</summary>
    /// <remarks>This is an occupied-slot pose input, not an inventory-wide sum or a geometry transform.</remarks>
    public float? WeaponAdjustment { get; init; }
    /// <summary>The selected addon's original DNAM failures, retained until a pose consumer can qualify the input.</summary>
    public IReadOnlyList<string> WeaponAdjustmentIssues { get; init; } = [];
    /// <summary>The owning selected armor's detached equipment-slot evidence, shared by its addons.</summary>
    public OriginalSkyrimEquipmentSlotResolution? EquipmentSlot { get; init; }
}
