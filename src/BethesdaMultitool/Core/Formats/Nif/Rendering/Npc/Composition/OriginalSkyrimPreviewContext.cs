// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>Qualified inputs for the explicitly composed original Skyrim preview, not observed live NPC equipment.</summary>
/// <param name="WeaponAdjustment">Clamped native weapAdj after weight and ordered occupied-slot contributions.</param>
/// <param name="NormalizedWeight">The selected actor's authored weight divided by 100.</param>
/// <param name="Multiplier">The retained source-qualified setting resolution.</param>
/// <param name="SlotContributions">Every eligible occupied-slot occurrence in native order.</param>
/// <param name="RightHandWeaponFormId">The preview's selected sword or dagger, or null for explicitly empty hands.</param>
/// <param name="RightHandWeaponType">The admitted selected weapon's original animation subtype, or null for empty hands.</param>
/// <param name="LeftHandArmorFormId">The selected armor proven to conflict with the selected default left-hand slot.</param>
internal sealed record OriginalSkyrimPreviewContext(
    float WeaponAdjustment,
    float NormalizedWeight,
    OriginalSkyrimWeaponAdjustmentMultiplierResolution Multiplier,
    ImmutableArray<OriginalSkyrimWeaponAdjustmentSlot> SlotContributions,
    uint? RightHandWeaponFormId,
    OriginalSkyrimWeaponType? RightHandWeaponType,
    uint? LeftHandArmorFormId = null)
{
    /// <summary>The admitted weapon retains its original hand type even while its mesh is sheathed.</summary>
    public int RightHandType => (int)(RightHandWeaponType ?? OriginalSkyrimWeaponType.HandToHand);
    /// <summary>A source-qualified selected left-hand armor supplies the native ARMO hand type.</summary>
    public int LeftHandType => LeftHandArmorFormId.HasValue ? 10 : 0;
    /// <summary>The current qualified attachment policy is the sheathed preview.</summary>
    public bool WeaponDrawn => false;
}
