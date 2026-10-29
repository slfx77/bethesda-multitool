using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Resolves only explicit Skyrim NPC/RACE skin and direct default-outfit references. It does
///     not choose leveled outfits, template winners or compatible races.
/// </summary>
internal static class SkyrimNpcSourceResolver
{
    /// <summary>Resolves only the proved original-TESV inventory group; no leveled/default actor is chosen.</summary>
    /// <param name="index">Appearance records from one retained source selection.</param>
    /// <param name="actorId">The selected root's mapped identity.</param>
    /// <param name="npc">The selected root; its traits remain the composition inputs.</param>
    /// <param name="issues">Explicit tool limitations, without implying an engine refusal.</param>
    /// <param name="sourceActor">The concrete inventory supplier when established, otherwise the unresolved identity.</param>
    internal static NpcScanEntry? ResolveInventorySource(NpcAppearanceIndex index, uint actorId, NpcScanEntry npc,
        List<string> issues, out uint sourceActor)
    {
        sourceActor = actorId;
        var seen = new HashSet<uint>();
        while (true)
        {
            if (!seen.Add(sourceActor) || seen.Count > 16)
            { issues.Add("BMT cannot resolve this Skyrim inventory template cycle or depth."); return null; }
            // A null template returns before group tests in TESNPC::CopyFromTemplateForm.
            if (npc.TemplateFormId is not > 0 || (npc.TemplateFlags & 0x100) == 0) return npc;
            sourceActor = npc.TemplateFormId.Value;
            if (!index.Npcs.TryGetValue(sourceActor, out var parent))
            { issues.Add("BMT supports only available direct NPC inventory templates; leveled/default dispatch remains unsupported."); return null; }
            npc = parent;
        }
    }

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

    /// <summary>Resolves the retained default outfit while using the selected actor's sex and race for armor composition.</summary>
    /// <param name="index">The current source-qualified appearance snapshot.</param>
    /// <param name="npc">The selected actor, whose traits are not substituted by inventory inheritance.</param>
    /// <param name="issues">Explicit unavailable or unsupported preparation details.</param>
    /// <param name="defaultOutfit">The effective inventory group's DOFT, including an empty/null replacement.</param>
    /// <param name="useEffectiveOutfit">Whether the supplied group decision replaces the local DOFT.</param>
    /// <param name="effectiveInventory">The same group's container, used only to report unresolved worn inventory armor.</param>
    internal static List<EquippedItem>? ResolveOutfit(
        NpcAppearanceIndex index, NpcScanEntry npc, List<string> issues, uint? defaultOutfit = null,
        bool useEffectiveOutfit = false, IReadOnlyList<InventoryItem>? effectiveInventory = null)
    {
        var outfitId = useEffectiveOutfit ? defaultOutfit : npc.DefaultOutfitFormId;
        if (outfitId is not > 0)
        {
            var inventory = useEffectiveOutfit ? effectiveInventory : npc.InventoryItems;
            if (inventory?.Any(item => index.Armors.ContainsKey(item.ItemFormId)) == true)
            {
                issues.Add("Skyrim inventory armor has no explicit default outfit; worn selection is unresolved.");
            }

            return null;
        }

        if (!index.Outfits.TryGetValue(outfitId.Value, out var armorIds))
        {
            issues.Add($"Skyrim default outfit {outfitId:X8} is unavailable.");
            return null;
        }

        return ResolveOutfitArmor(index, npc, armorIds, issues);
    }

    /// <summary>Displays only the retained tool-preview outfit, one copy per positive-count concrete ARMO identity.</summary>
    internal static List<EquippedItem> ResolveGeneratedOutfit(NpcAppearanceIndex index, NpcScanEntry npc,
        IReadOnlyList<InventoryItem> outfit, List<string> issues) =>
        ResolveOutfitArmor(index, npc, outfit.Where(item => item.Count > 0).Select(item => item.ItemFormId).Distinct(), issues);

    private static List<EquippedItem> ResolveOutfitArmor(NpcAppearanceIndex index, NpcScanEntry npc,
        IEnumerable<uint> armorIds, List<string> issues)
    {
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

        var equipmentSlot = skin ? null : OriginalSkyrimEquipmentSlotResolver.Resolve(index, armorId);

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

            // TESObjectARMA::GetBipedTESModel (original TESV 004E4DC0) falls back
            // only from an empty female model to the authored male model. Its material follows
            // that effective sex too; do not use the missing female material with a male mesh.
            var effectiveFemale = npc.IsFemale && !string.IsNullOrWhiteSpace(addon.FemaleModelPath);
            var mesh = effectiveFemale ? addon.FemaleModelPath : addon.MaleModelPath;
            if (string.IsNullOrWhiteSpace(mesh))
            {
                issues.Add($"Skyrim ARMA {addonId:X8} has no authored model for the selected sex.");
                continue;
            }

            var alternateTextures = new List<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>>();
            var alternateIssues = effectiveFemale ? addon.FemaleAlternateTextureIssues : addon.MaleAlternateTextureIssues;
            issues.AddRange(alternateIssues.Select(issue => $"Skyrim ARMA {addonId:X8}: {issue}"));
            foreach (var entry in effectiveFemale ? addon.FemaleAlternateTextures : addon.MaleAlternateTextures)
            {
                // UnpackTextureSwapChunkData skips wire FormID 0 before duplicate-index replacement.
                if (entry.TextureSetFormId == 0) continue;
                TextureSetRecord? replacement = null;
                // CreateNullTextureSet registers the built-in hide sentinel as FormID 00000028.
                if (entry.TextureSetFormId != 0x28 && !index.TextureSets.TryGetValue(entry.TextureSetFormId, out replacement))
                {
                    issues.Add($"Skyrim ARMA {addonId:X8} references unavailable alternate texture TXST {entry.TextureSetFormId:X8}.");
                    continue;
                }
                alternateTextures.Add(new(entry, replacement));
            }

            var textureSetId = effectiveFemale ? addon.FemaleTextureSetFormId : addon.MaleTextureSetFormId;
            var textureSet = textureSetId is > 0 ? index.TextureSets.GetValueOrDefault(textureSetId.Value) : null;
            if (textureSetId is > 0 && textureSet is null)
            {
                issues.Add($"Skyrim ARMA {addonId:X8} references an unavailable texture set TXST {textureSetId:X8}.");
            }

            var authoredMesh = NpcAppearancePathDeriver.AsMeshPath(mesh)!;
            var selectedMesh = authoredMesh;
            string? companion = null;
            float? normalizedWeight = null;
            var modelCount = effectiveFemale ? addon.FemaleModelCount : addon.MaleModelCount;
            var weightSlider = effectiveFemale ? addon.FemaleWeightSlider : addon.MaleWeightSlider;
            if (modelCount > 1 || weightSlider)
            {
                if (npc.Weight is not { } weight || !float.IsFinite(weight) || weight < 0f || weight > 100f || authoredMesh.Length < 6 ||
                    authoredMesh[^6] != '_' || authoredMesh[^5] is not ('0' or '1') ||
                    !authoredMesh.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add($"Skyrim ARMA {addonId:X8} requires weight interpolation ({npc.Weight}) with a finite weight from 0 to 100 and an authored _0/_1 model pair.");
                }
                else
                {
                    var prefix = authoredMesh[..^5];
                    selectedMesh = prefix + (npc.Weight == 100f ? "1" : "0") + authoredMesh[^4..];
                    companion = prefix + (npc.Weight == 100f ? "0" : "1") + authoredMesh[^4..];
                    if (weight is > 0f and < 100f)
                    {
                        var normalized = weight / 100f;
                        normalizedWeight = normalized > 0f ? normalized : null;
                    }
                }
            }

            var item = new EquippedItem
            {
                // Worn selection is ARMO's slot mask; ARMA's larger partition mask describes
                // source skin coverage and must not create false conflicts between outfit items.
                BipedFlags = skin ? addon.BipedFlags : armor.BipedFlags,
                MeshPath = selectedMesh,
                AttachmentMode = EquipmentAttachmentMode.None,
                SkyrimArmature = new OriginalSkyrimArmature(armorId, addonId, addon.BipedFlags, armor.BipedFlags,
                    effectiveFemale ? addon.FemalePriority : addon.MalePriority, modelCount,
                    authoredMesh, companion, skin, effectiveFemale, textureSet, normalizedWeight)
                {
                    AlternateTextures = alternateTextures.AsReadOnly(),
                    WeaponAdjustment = addon.WeaponAdjustment,
                    WeaponAdjustmentIssues = addon.WeaponAdjustmentIssues,
                    EquipmentSlot = equipmentSlot
                }
            };
            item.AssetOwners.Add(new EquipmentAssetOwner(armorId, addonId,
                effectiveFemale ? "FemaleModelPath" : "MaleModelPath", armorId));
            parts.Add(item);
        }

        if (parts.Count == 0)
        {
            issues.Add($"Skyrim ARMO {armorId:X8} has no explicit armature for the selected race and sex.");
        }

        return parts;
    }
}
