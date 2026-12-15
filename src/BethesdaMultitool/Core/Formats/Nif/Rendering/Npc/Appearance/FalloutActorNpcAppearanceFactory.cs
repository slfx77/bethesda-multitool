using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
/// Resolves an explicit Fallout 4 / Fallout 76 actor's authored base outfit, skin and baked FaceGen identity.
/// It does not simulate leveled outfits, appearance-template groups or runtime object modifications.
/// </summary>
internal static class FalloutActorNpcAppearanceFactory
{
    internal static NpcAppearance Build(NpcAppearanceIndex index, uint formId, NpcScanEntry npc,
        string pluginName, ActorInventoryGeneration? generation)
    {
        var issues = new List<string>();
        AddIssues(index, formId, issues);
        var race = npc.RaceFormId is { } raceId ? index.Races.GetValueOrDefault(raceId) : null;
        if (race is null)
        {
            issues.Add("Fallout 4 NPC has no available explicit race.");
        }
        else
        {
            AddIssues(index, npc.RaceFormId!.Value, issues);
        }
        var skeleton = MeshPath(npc.IsFemale ? race?.FemaleSkeletonModelPath : race?.MaleSkeletonModelPath);
        if (skeleton is null)
        {
            issues.Add("Fallout 4 RACE has no authored skeleton for the selected sex.");
        }
        if (npc.TemplateFlags != 0)
        {
            issues.Add("Fallout 4 template-derived appearance is not prepared.");
        }
        var headParts = new NpcHeadPartPathResolver(index.HeadParts).ResolveSources(npc.HeadPartFormIds,
            index, pluginName, issues);
        foreach (var headPart in headParts)
        {
            AddIssues(index, headPart.FormId, issues);
        }
        Fallout4HairColorSource? hairColor = null;
        if (index.Fallout4NpcHairColorIds.TryGetValue(formId, out var hairColorId))
        {
            AddIssues(index, hairColorId, issues);
            hairColor = index.Fallout4HairColors.GetValueOrDefault(hairColorId);
            if (hairColor is null)
            {
                issues.Add($"Fallout 4 hair color {hairColorId:X8} is unavailable.");
            }
        }

        // A generated inventory is not an outfit. Never replace DOFT with a best-value armor guess.
        if (generation is not null)
        {
            issues.Add("Generated Fallout 4 inventory cannot be represented by the authored base-outfit preview.");
        }

        var skinId = npc.SkinFormId is > 0 ? npc.SkinFormId : race?.SkinFormId;
        var skin = new List<EquippedItem>();
        if (skinId is > 0)
        {
            ResolveArmor(index, npc, skinId.Value, skin, issues);
        }
        else
        {
            issues.Add("Fallout 4 NPC/RACE has no explicit skin armor.");
        }

        var outfit = new List<EquippedItem>();
        if (npc.DefaultOutfitFormId is > 0)
        {
            AddIssues(index, npc.DefaultOutfitFormId.Value, issues);
            if (index.Outfits.TryGetValue(npc.DefaultOutfitFormId.Value, out var armorIds))
            {
                foreach (var armorId in armorIds.Distinct())
                {
                    ResolveArmor(index, npc, armorId, outfit, issues);
                }
            }
            else
            {
                issues.Add($"Fallout 4 outfit {npc.DefaultOutfitFormId:X8} is unavailable.");
            }
        }
        else if (npc.InventoryItems?.Any(item => item.Count > 0 && index.Armors.ContainsKey(item.ItemFormId)) == true)
        {
            issues.Add("Fallout 4 inventory armor has no explicit default outfit; worn selection is unresolved.");
        }

        var origin = index.Sources.GetValueOrDefault(formId);
        var appearance = new NpcAppearance
        {
            Game = index.Game, NpcFormId = formId, EditorId = npc.EditorId, FullName = npc.FullName,
            IsFemale = npc.IsFemale, SkeletonNifPath = skeleton, SkinFormId = skinId,
            HeadParts = headParts, Fallout4HairColor = hairColor, Fallout4BodyTint = npc.Fallout4BodyTint,
            Fallout4HeadSlots = race?.Fallout4HeadSlots,
            DefaultOutfitFormId = npc.DefaultOutfitFormId, SkinParts = skin.AsReadOnly(), EquippedItems = outfit,
            FaceGenNifPath = NpcAppearancePathDeriver.BuildFaceGenNifPath(origin?.Plugin ?? pluginName,
                origin?.FileLocalFormId ?? formId, index.Game),
            SourcePreparationIssues = issues.Select(issue => index.Game == BethesdaGame.Fallout76
                ? issue.Replace("Fallout 4", "Fallout 76", StringComparison.Ordinal) : issue)
                .Distinct(StringComparer.Ordinal).ToArray()
        };
        appearance.AssetUses = NpcAssetUseFactory.Build(index, appearance, pluginName, npc.RaceFormId,
            null, null, npc.HeadPartFormIds);
        return appearance;
    }

    private static void ResolveArmor(NpcAppearanceIndex index, NpcScanEntry npc, uint armorId,
        List<EquippedItem> parts, List<string> issues)
    {
        AddIssues(index, armorId, issues);
        if (!index.Armors.TryGetValue(armorId, out var armor))
        {
            issues.Add($"Fallout 4 armor {armorId:X8} is unavailable; leveled outfit selection is not prepared.");
            return;
        }
        if (armor.AddonFormIds.Count == 0)
        {
            issues.Add($"Fallout 4 armor {armorId:X8} has no explicit base armature.");
        }
        foreach (var addonId in armor.AddonFormIds.Distinct())
        {
            AddIssues(index, addonId, issues);
            if (!index.ArmorAddons.TryGetValue(addonId, out var addon))
            {
                issues.Add($"Fallout 4 armature {addonId:X8} is unavailable.");
                continue;
            }
            if (npc.RaceFormId is not { } raceId || addon.RaceFormId != raceId &&
                !addon.AdditionalRaceFormIds.Contains(raceId))
            {
                issues.Add($"Fallout 4 armature {addonId:X8} does not explicitly support this actor's race.");
                continue;
            }
            var model = MeshPath(npc.IsFemale ? addon.FemaleModelPath : addon.MaleModelPath);
            if (model is null || addon.BipedFlags == 0)
            {
                issues.Add($"Fallout 4 armature {addonId:X8} has no complete worn model for the selected sex.");
                continue;
            }
            var textureId = npc.IsFemale ? addon.FemaleTextureSetFormId : addon.MaleTextureSetFormId;
            var texture = textureId is > 0 ? index.TextureSets.GetValueOrDefault(textureId.Value) : null;
            if (textureId is > 0)
            {
                AddIssues(index, textureId.Value, issues);
                if (texture is null)
                {
                    issues.Add($"Fallout 4 armature {addonId:X8} references unavailable skin texture {textureId:X8}.");
                }
            }
            var swapId = npc.IsFemale ? addon.FemaleMaterialSwapFormId : addon.MaleMaterialSwapFormId;
            MaterialSwapTable? swap = null;
            if (swapId is > 0)
            {
                AddIssues(index, swapId.Value, issues);
                if (!index.MaterialSwaps.TryGetValue(swapId.Value, out swap))
                {
                    issues.Add($"Fallout 4 armature {addonId:X8} references unavailable material swap {swapId:X8}.");
                }
            }
            var item = new EquippedItem
            {
                MeshPath = model, BipedFlags = addon.BipedFlags,
                FalloutArmature = new FalloutActorArmature(armorId, addonId, textureId, texture)
                {
                    Priority = npc.IsFemale ? addon.FemalePriority : addon.MalePriority,
                    ArmorBipedFlags = armor.BipedFlags,
                    MaterialSwapFormId = swapId,
                    MaterialSwap = swap,
                    ColorRemappingIndex = npc.IsFemale ? addon.FemaleColorRemappingIndex : addon.MaleColorRemappingIndex
                }
            };
            item.AssetOwners.Add(new EquipmentAssetOwner(armorId, addonId, npc.IsFemale ? "MOD3" : "MOD2"));
            parts.Add(item);
        }
    }

    private static void AddIssues(NpcAppearanceIndex index, uint formId, List<string> issues)
    {
        if (index.FalloutActorIssues.TryGetValue(formId, out var sourceIssues))
        {
            issues.AddRange(sourceIssues.Select(issue => $"{formId:X8}: {issue}"));
        }
    }

    private static string? MeshPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        var normalized = path.Replace('/', '\\');
        return normalized.StartsWith("meshes\\", StringComparison.OrdinalIgnoreCase) ? normalized : "meshes\\" + normalized;
    }
}
