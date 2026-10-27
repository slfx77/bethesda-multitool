// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>One qualified occupied-slot contribution, retaining repeated addon identities in native slot order.</summary>
/// <param name="Slot">Zero-based slot in the reconstructed 32-slot armor state.</param>
/// <param name="ArmorFormId">The owning selected ARMO identity.</param>
/// <param name="AddonFormId">The selected ARMA identity.</param>
/// <param name="Adjustment">The finite authored DNAM weapon adjustment for this occurrence.</param>
internal readonly record struct OriginalSkyrimWeaponAdjustmentSlot(
    int Slot, uint ArmorFormId, uint AddonFormId, float Adjustment);
