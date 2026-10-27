// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Resolves the composed armor's native slot conflict against the selected DOBJ LHEQ.</summary>
internal static class OriginalSkyrimEquipmentSlotResolver
{
    /// <summary>Resolves whether the selected armor's equipment slot conflicts with the selected left-hand slot.</summary>
    /// <param name="index">Borrowed selected appearance records and their owner metadata, in one FormID namespace.</param>
    /// <param name="armorId">The selected ARMO identity in <paramref name="index" />.</param>
    /// <returns>
    /// Detached membership and provenance: false for an absent or zero ETYP, true for intersecting EQUP parent
    /// closures, or null with a reason when source evidence or the supported hand context is unavailable.
    /// </returns>
    /// <remarks>
    /// The source index is not changed or retained by the result. Both closures share a 64-node bound;
    /// cycles, deleted or ambiguous records, malformed fields and non-left-hand non-null slots are refused.
    /// Refusal is returned as evidence rather than silently choosing another record or throwing for that condition.
    /// </remarks>
    internal static OriginalSkyrimEquipmentSlotResolution Resolve(NpcAppearanceIndex index, uint armorId)
    {
        var owners = ImmutableArray.CreateBuilder<AssetRecordOwner>();
        var armorOwner = index.Owner(armorId, "ARMO");
        owners.Add(armorOwner);
        uint? equip = null;
        uint? left = null;
        OriginalSkyrimEquipmentSlotResolution Refuse(string reason) => new(null, equip, left, owners.ToImmutable(), reason);
        if (!IsAvailable(armorOwner, "ARMO") || !index.Armors.TryGetValue(armorId, out var armor) ||
            armor.EquipmentType is not { } type)
            return Refuse($"Selected ARMO {armorId:X8} equipment source is unavailable.");
        equip = type.FormId;
        if (!type.Issues.IsEmpty) return Refuse(string.Join("; ", type.Issues));
        // Original BGSEquipType initializes its slot to null. Equip skips SetEquippedItem for null slots.
        if (equip is null or 0) return new(false, equip, null, owners.ToImmutable(), null);
        if (index.HasUnresolvedDefaultObjects || index.DefaultObjects.Count != 1)
            return Refuse("The selected default-object manager is absent or ambiguous.");
        var manager = index.DefaultObjects.Single();
        var managerOwner = index.Owner(manager.Key, "DOBJ");
        owners.Add(managerOwner);
        left = manager.Value.LeftHandSlotFormId;
        if (!IsAvailable(managerOwner, "DOBJ") || !manager.Value.Issues.IsEmpty || left is not > 0)
            return Refuse("The selected DOBJ LHEQ is unavailable: " + string.Join("; ", manager.Value.Issues));

        var nodes = new Dictionary<uint, OriginalSkyrimEquipSlot>();
        var active = new HashSet<uint>();
        string? failure = null;
        bool Visit(uint id, HashSet<uint> ancestors)
        {
            if (active.Contains(id)) { failure = "EQUP parent cycle is unsupported."; return false; }
            if (ancestors.Contains(id)) return true;
            if (!nodes.TryGetValue(id, out var slot))
            {
                if (nodes.Count >= 64) { failure = "EQUP parent graph exceeds the bounded preview limit."; return false; }
                var owner = index.Owner(id, "EQUP");
                owners.Add(owner);
                if (!IsAvailable(owner, "EQUP") || !index.EquipSlots.TryGetValue(id, out slot) || !slot.Issues.IsEmpty)
                { failure = $"EQUP {id:X8} has unavailable, ambiguous or malformed source evidence."; return false; }
                nodes.Add(id, slot);
            }
            active.Add(id);
            ancestors.Add(id);
            foreach (var parent in slot.Parents)
                if (!Visit(parent, ancestors)) return false;
            active.Remove(id);
            return true;
        }
        // CheckForSlotConflict searches both parent closures for equality. DATA is not consulted.
        var equipmentAncestors = new HashSet<uint>();
        var leftAncestors = new HashSet<uint>();
        if (!Visit(equip.Value, equipmentAncestors) || !Visit(left.Value, leftAncestors))
            return Refuse(failure!);
        if (!equipmentAncestors.Overlaps(leftAncestors))
            return Refuse("The selected non-null armor equipment slot does not resolve to the supported left-hand context.");
        return new(true, equip, left, owners.ToImmutable(), null);
    }

    private static bool IsAvailable(AssetRecordOwner owner, string signature) =>
        owner.Signature == signature && owner.Status is "Selected" or "MappedRecord" or "StoredBytes" &&
        owner.FileLocalFormId is > 0 && owner.RecordOffset is >= 0 && owner.Flags is { } flags && (flags & 0x20) == 0;
}
