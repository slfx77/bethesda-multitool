// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>Prepares pure actor inputs from the composition's selected sources without reading assets or assuming live state.</summary>
internal static class OriginalSkyrimPreviewContextPreparation
{
    /// <summary>Combines the qualified multiplier and native occupied-slot adjustment with explicit composed hand assignments.</summary>
    /// <param name="plan">The exact appearance and equipment selected for the preview.</param>
    /// <param name="biped">The same reconstructed occupied state used to assemble this plan's body meshes.</param>
    /// <param name="multiplier">Source-qualified fBodyMorphWeaponAdjustMult, including proved absence or unresolved evidence.</param>
    /// <param name="cancellationToken">Cancels preparation without publishing partial context.</param>
    /// <returns>A qualified context or an explicit unsupported/unavailable reason.</returns>
    internal static OriginalSkyrimPreviewContextResult Prepare(NpcCompositionPlan plan, OriginalSkyrimBipedState biped,
        OriginalSkyrimWeaponAdjustmentMultiplierResolution multiplier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(biped);
        ArgumentNullException.ThrowIfNull(multiplier);
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.Appearance.Game != BethesdaGame.Skyrim || plan.Options.HeadOnly || plan.Options.BindPose ||
            plan.Options.AnimOverride is not null)
        {
            return Unavailable("Original Skyrim context requires a full-body composed preview without a pose override.");
        }
        if (plan.Appearance.SourcePreparationIssues.Count != 0)
        {
            return Unavailable("The selected actor has unresolved appearance sources: " +
                string.Join("; ", plan.Appearance.SourcePreparationIssues));
        }
        if (plan.Appearance.Weight is not { } weight || !float.IsFinite(weight) || weight < 0 || weight > 100)
        {
            return Unavailable("Original Skyrim context requires an authored finite actor weight from 0 to 100.");
        }
        if (multiplier.Value is not { } factor || !float.IsFinite(factor))
        {
            return Unavailable("The weapon-adjustment multiplier is unavailable: " + multiplier.Reason);
        }
        foreach (var body in plan.BodyParts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (body.SkyrimSource?.SkyrimArmature is null)
            {
                return Unavailable("A composed body source has no original Skyrim armature identity.");
            }
        }
        uint? leftHandArmor = null;
        var selectedArmor = new Dictionary<uint, OriginalSkyrimEquipmentSlotResolution>();
        foreach (var item in plan.BodyEquipment)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item.SkyrimArmature is not { } part)
            {
                return Unavailable("A selected equipment source has no original Skyrim armature identity.");
            }
            if (part.EquipmentSlot is not { IncludesLeftHand: not null } slot)
            {
                return Unavailable($"Selected ARMO {part.ArmorFormId:X8} has unavailable equipment-slot evidence: " +
                    part.EquipmentSlot?.Reason);
            }
            if (selectedArmor.TryGetValue(part.ArmorFormId, out var prior) &&
                (prior.IncludesLeftHand != slot.IncludesLeftHand || prior.EquipSlotFormId != slot.EquipSlotFormId ||
                 prior.LeftHandSlotFormId != slot.LeftHandSlotFormId || !prior.Sources.SequenceEqual(slot.Sources)))
                return Unavailable($"Selected ARMO {part.ArmorFormId:X8} has inconsistent addon equipment evidence.");
            selectedArmor[part.ArmorFormId] = slot;
            if (slot.IncludesLeftHand == true)
            {
                if (leftHandArmor.HasValue && leftHandArmor.Value != part.ArmorFormId)
                    return Unavailable("The composed preview selects multiple left-hand armor identities.");
                leftHandArmor = part.ArmorFormId;
            }
        }
        if (!plan.Options.IncludeEquipment && plan.BodyEquipment.Count != 0)
        {
            return Unavailable("The composition contains equipment excluded by its preview options.");
        }
        var handFailure = ResolveRightHand(plan, out var rightHandWeapon, out var rightHandWeaponType);
        if (handFailure is not null)
        {
            return Unavailable(handFailure);
        }

        var normalizedWeight = weight / 100f;
        var slotAdjustment = 0f;
        var contributions = ImmutableArray.CreateBuilder<OriginalSkyrimWeaponAdjustmentSlot>();
        foreach (var (slot, part) in biped.WeaponAdjustmentSlots())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (part.WeaponAdjustment is not { } value || !float.IsFinite(value) || part.WeaponAdjustmentIssues.Count != 0)
            {
                return Unavailable($"Occupied slot {slot} ARMA {part.AddonFormId:X8} has unavailable weapon adjustment: " +
                    string.Join("; ", part.WeaponAdjustmentIssues));
            }
            slotAdjustment += value;
            if (!float.IsFinite(slotAdjustment))
            {
                return Unavailable("The ordered occupied-slot weapon adjustment overflowed.");
            }
            contributions.Add(new OriginalSkyrimWeaponAdjustmentSlot(slot, part.ArmorFormId, part.AddonFormId, value));
        }
        var adjustment = normalizedWeight * factor + slotAdjustment;
        if (!float.IsFinite(adjustment))
        {
            return Unavailable("The combined actor weapon adjustment overflowed.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new OriginalSkyrimPreviewContextResult(new OriginalSkyrimPreviewContext(
            Math.Clamp(adjustment, 0, 1), normalizedWeight, multiplier, contributions.ToImmutable(), rightHandWeapon,
            rightHandWeaponType, leftHandArmor), null);
    }

    /// <summary>Admits explicit empty hands or one composed sheathed weapon, preserving selected-item failures and staff identity.</summary>
    private static string? ResolveRightHand(NpcCompositionPlan plan, out uint? weaponFormId,
        out OriginalSkyrimWeaponType? weaponType)
    {
        weaponFormId = null;
        weaponType = null;
        var selected = plan.Appearance.WeaponVisual;
        if (!plan.Options.IncludeWeapon)
        {
            return plan.Weapon is null ? null : "The composition contains a weapon excluded by its preview options.";
        }
        if (selected is null)
        {
            return plan.Weapon is null ? null : "The weapon plan has no corresponding selected appearance weapon.";
        }
        if (!selected.IsVisible)
        {
            return selected.SourceKind == WeaponVisualSourceKind.OmittedUnequipped &&
                selected.WeaponFormId is null && plan.Weapon is null
                ? null : "The preview weapon selection is unresolved or omitted; empty hands cannot be inferred.";
        }
        if (plan.Weapon is not { } weapon || !ReferenceEquals(weapon.WeaponVisual, selected))
        {
            return "The selected weapon is missing from the exact composition plan.";
        }
        if (weapon.AttachmentOmitReason is { } reason)
        {
            return "The selected weapon attachment is unavailable: " + reason;
        }
        if (selected.SourceKind is not (WeaponVisualSourceKind.EsmPackage or WeaponVisualSourceKind.EsmBestWeapon or
            WeaponVisualSourceKind.GeneratedPreviewInventory) ||
            selected.SkyrimWeaponType is not (OriginalSkyrimWeaponType.OneHandSword or OriginalSkyrimWeaponType.OneHandDagger or
                OriginalSkyrimWeaponType.OneHandAxe or OriginalSkyrimWeaponType.OneHandMace or
                OriginalSkyrimWeaponType.TwoHandSword or OriginalSkyrimWeaponType.TwoHandAxe or OriginalSkyrimWeaponType.Bow or
                OriginalSkyrimWeaponType.Staff) ||
            selected.WeaponFormId is not > 0 || string.IsNullOrWhiteSpace(selected.MeshPath) ||
            selected.AttachmentMode != WeaponAttachmentMode.HolsterPose || selected.IsEmbeddedWeapon ||
            !selected.RenderStandaloneMesh || selected.AmmoFormId.HasValue || selected.AddonMeshes is { Count: > 0 } ||
            weapon.AddonMeshes.Count != 0)
        {
            return "The selected weapon context is unsupported; only one original Skyrim sheathed sword, dagger, axe, mace, greatsword, battleaxe, bow or staff is prepared.";
        }
        weaponFormId = selected.WeaponFormId;
        // TESV GetEquipTypeID 0046D060 returns the WEAP subtype through 004092D0, without a sheathing test.
        weaponType = selected.SkyrimWeaponType;
        return null;
    }

    /// <summary>Keeps unavailable context distinct from a valid zero adjustment or empty-hand selection.</summary>
    private static OriginalSkyrimPreviewContextResult Unavailable(string reason) => new(null, reason);
}
