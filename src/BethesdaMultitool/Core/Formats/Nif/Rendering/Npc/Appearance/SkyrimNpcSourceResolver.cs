using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Resolves only explicit Skyrim NPC/RACE skin and direct default-outfit references. It does
///     not choose leveled outfits, template winners, alternate weight meshes or compatible races.
/// </summary>
internal static class SkyrimNpcSourceResolver
{
    internal static IReadOnlyList<EquippedItem> ResolveSkin(
        NpcAppearanceIndex index, NpcScanEntry npc, RaceScanEntry? race, List<string> issues)
    {
        var skinId = npc.SkinFormId is > 0 ? npc.SkinFormId : race?.SkinFormId;
        if (skinId is not > 0)
        {
            issues.Add("Skyrim NPC/RACE has no explicit skin ARMO reference.");
            return [];
        }

        return ResolveArmor(index, npc, skinId.Value, issues, skin: true);
    }

    internal static List<EquippedItem>? ResolveOutfit(
        NpcAppearanceIndex index, NpcScanEntry npc, List<string> issues)
    {
        if (npc.DefaultOutfitFormId is not > 0)
        {
            if (npc.InventoryItems?.Any(item => index.Armors.ContainsKey(item.ItemFormId)) == true)
            {
                issues.Add("Skyrim inventory armor has no explicit default outfit; worn selection is unresolved.");
            }

            return null;
        }

        if (!index.Outfits.TryGetValue(npc.DefaultOutfitFormId.Value, out var armorIds))
        {
            issues.Add($"Skyrim default outfit {npc.DefaultOutfitFormId:X8} is unavailable.");
            return null;
        }

        var items = new List<EquippedItem>();
        uint covered = 0;
        foreach (var armorId in armorIds)
        {
            var parts = ResolveArmor(index, npc, armorId, issues);
            var slots = parts.Aggregate(0u, static (mask, part) => mask | part.BipedFlags);
            if ((covered & slots) != 0)
            {
                issues.Add($"Skyrim outfit has overlapping armor slots at {armorId:X8}; worn priority is unresolved.");
            }

            covered |= slots;
            items.AddRange(parts);
        }

        return items;
    }

    private static List<EquippedItem> ResolveArmor(
        NpcAppearanceIndex index, NpcScanEntry npc, uint armorId, List<string> issues, bool skin = false)
    {
        var parts = new List<EquippedItem>();
        if (!index.Armors.TryGetValue(armorId, out var armor))
        {
            issues.Add($"Skyrim ARMO {armorId:X8} is unavailable or requires leveled selection.");
            return parts;
        }

        if (armor.TemplateArmorFormId is > 0)
        {
            issues.Add($"Skyrim ARMO {armorId:X8} requires unresolved template {armor.TemplateArmorFormId:X8}.");
            return parts;
        }

        if (armor.AddonFormIds.Count == 0)
        {
            issues.Add($"Skyrim ARMO {armorId:X8} has no authored armature references.");
        }

        foreach (var addonId in armor.AddonFormIds)
        {
            if (!index.ArmorAddons.TryGetValue(addonId, out var addon))
            {
                issues.Add($"Skyrim ARMO {armorId:X8} references unavailable ARMA {addonId:X8}.");
                continue;
            }

            if (npc.RaceFormId is not { } raceId ||
                (addon.RaceFormId != raceId && !addon.AdditionalRaceFormIds.Contains(raceId)))
            {
                continue;
            }

            if ((npc.IsFemale ? addon.FemaleTextureSetFormId : addon.MaleTextureSetFormId) is > 0 ||
                (npc.IsFemale ? addon.FemaleAlternateTextures : addon.MaleAlternateTextures))
            {
                issues.Add($"Skyrim ARMA {addonId:X8} requires an unresolved authored texture override.");
            }

            if (npc.IsFemale ? addon.FemaleWeightSlider : addon.MaleWeightSlider)
            {
                issues.Add($"Skyrim ARMA {addonId:X8} requires weight interpolation ({npc.Weight}); alternate mesh binding is unresolved.");
            }

            var mesh = npc.IsFemale ? addon.FemaleModelPath : addon.MaleModelPath;
            if (string.IsNullOrWhiteSpace(mesh))
            {
                issues.Add($"Skyrim ARMA {addonId:X8} has no authored model for the selected sex.");
                continue;
            }

            var item = new EquippedItem
            {
                // Worn selection is ARMO's slot mask; ARMA's larger partition mask describes
                // source skin coverage and must not create false conflicts between outfit items.
                BipedFlags = skin ? addon.BipedFlags : armor.BipedFlags,
                MeshPath = NpcAppearancePathDeriver.AsMeshPath(mesh)!,
                AttachmentMode = EquipmentAttachmentMode.None
            };
            item.AssetOwners.Add(new EquipmentAssetOwner(armorId, addonId,
                npc.IsFemale ? "FemaleModelPath" : "MaleModelPath", armorId));
            parts.Add(item);
        }

        if (parts.Count == 0)
        {
            issues.Add($"Skyrim ARMO {armorId:X8} has no explicit armature for the selected race and sex.");
        }

        return parts;
    }
}
