using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
/// Resolves an explicit Fallout 4 / Fallout 76 actor's authored base outfit, skin and baked FaceGen identity.
/// A Fallout 4 person takes the look and the outfit from its templates where the record says so; leveled choices and
/// runtime object modifications are not simulated.
/// </summary>
internal static class FalloutActorNpcAppearanceFactory
{
    internal static NpcAppearance Build(NpcAppearanceIndex index, uint formId, NpcScanEntry npc,
        string pluginName, ActorInventoryGeneration? generation)
    {
        var issues = new List<string>();
        AddIssues(index, formId, issues);
        var (lookId, look) = Fallout4TemplateSource.Find(index, formId, npc, Fallout4TemplateSource.Traits, issues);
        var (gearId, gear) = Fallout4TemplateSource.Find(index, formId, npc, Fallout4TemplateSource.Inventory, issues);
        AddIssues(index, lookId, issues);
        AddIssues(index, gearId, issues);
        var race = look.RaceFormId is { } raceId ? index.Races.GetValueOrDefault(raceId) : null;
        if (race is null)
        {
            issues.Add("Fallout 4 NPC has no available explicit race.");
        }
        else
        {
            AddIssues(index, look.RaceFormId!.Value, issues);
        }
        var motionNotes = new List<string>();
        var (_, keywordSource) = Fallout4TemplateSource.Find(index, formId, npc, Fallout4TemplateSource.Keywords,
            motionNotes);
        var motionFolders = FalloutSubgraphSelection.Folders(index, race, keywordSource.KeywordFormIds,
            look.IsFemale ^ look.UsesOppositeGenderAnimations, motionNotes);
        var skeleton = MeshPath(look.IsFemale ? race?.FemaleSkeletonModelPath : race?.MaleSkeletonModelPath);
        if (skeleton is null)
        {
            issues.Add("Fallout 4 RACE has no authored skeleton for the selected sex.");
        }
        var standard = index.Game == BethesdaGame.Fallout4
            ? (look.IsFemale ? race?.FemaleHeadParts : race?.MaleHeadParts)?.Select(static part => part.FormId).ToArray()
            : null;
        var headParts = new NpcHeadPartPathResolver(index.HeadParts).ResolveSources(look.HeadPartFormIds,
            index, pluginName, issues, standard);
        foreach (var headPart in headParts.Where(static part => !part.IsRaceDefaultOnly))
        {
            AddIssues(index, headPart.FormId, issues);
        }
        Fallout4HairColorSource? hairColor = null;
        var standardColor = look.IsFemale ? race?.FemaleHairColorFormId : race?.MaleHairColorFormId;
        if (index.Fallout4NpcHairColorIds.TryGetValue(lookId, out var hairColorId) ||
            (index.Game == BethesdaGame.Fallout4 && (hairColorId = standardColor ?? 0) != 0))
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

        var skinId = look.SkinFormId is > 0 ? look.SkinFormId : race?.SkinFormId;
        var skin = new List<EquippedItem>();
        if (skinId is > 0)
        {
            var known = issues.Count;
            ResolveArmor(index, look, skinId.Value, skin, issues);
            if (skin.Count == 0 && issues.Count == known)
            {
                issues.Add($"Fallout 4 skin {skinId:X8} has no part for this person's race.");
            }
        }
        else
        {
            issues.Add("Fallout 4 NPC/RACE has no explicit skin armor.");
        }

        var outfit = new List<EquippedItem>();
        if (gear.DefaultOutfitFormId is > 0)
        {
            AddIssues(index, gear.DefaultOutfitFormId.Value, issues);
            if (index.Outfits.TryGetValue(gear.DefaultOutfitFormId.Value, out var armorIds))
            {
                var worn = index.Game == BethesdaGame.Fallout4
                    ? Fallout4BodySlots.StayOn(armorIds, armor => index.Armors.GetValueOrDefault(armor)?.BipedFlags ?? 0)
                    : armorIds.Distinct();
                foreach (var armorId in worn)
                {
                    ResolveArmor(index, look, armorId, outfit, issues);
                }
            }
            else
            {
                issues.Add($"Fallout 4 outfit {gear.DefaultOutfitFormId:X8} is unavailable.");
            }
        }
        else if (gear.InventoryItems?.Any(item => item.Count > 0 && index.Armors.ContainsKey(item.ItemFormId)) == true)
        {
            issues.Add("Fallout 4 inventory armor has no explicit default outfit; worn selection is unresolved.");
        }

        var origin = index.Sources.GetValueOrDefault(lookId);
        var appearance = new NpcAppearance
        {
            Game = index.Game, NpcFormId = formId, EditorId = npc.EditorId, FullName = npc.FullName,
            IsFemale = look.IsFemale, SkeletonNifPath = skeleton, SkinFormId = skinId,
            HeadParts = headParts, Fallout4HairColor = hairColor, Fallout4BodyTint = look.Fallout4BodyTint,
            Fallout4HeadSlots = race?.Fallout4HeadSlots,
            Fallout4Face = look.Fallout4Face,
            Fallout4FaceRangePath = Fallout4FaceBones.RangePath(race?.EditorId, look.IsFemale),
            FalloutMotionFolders = motionFolders,
            FalloutMotionNotes = motionNotes.Select(note => index.Game == BethesdaGame.Fallout76
                ? note.Replace("Fallout 4", "Fallout 76", StringComparison.Ordinal) : note).ToArray(),
            DefaultOutfitFormId = gear.DefaultOutfitFormId, SkinParts = skin.AsReadOnly(), EquippedItems = outfit,
            FaceGenNifPath = NpcAppearancePathDeriver.BuildFaceGenNifPath(origin?.Plugin ?? pluginName,
                origin?.FileLocalFormId ?? lookId, index.Game),
            SourcePreparationIssues = issues.Select(issue => index.Game == BethesdaGame.Fallout76
                ? issue.Replace("Fallout 4", "Fallout 76", StringComparison.Ordinal) : issue)
                .Distinct(StringComparer.Ordinal).ToArray()
        };
        appearance.AssetUses = NpcAssetUseFactory.Build(index, appearance, pluginName, look.RaceFormId,
            null, null, look.HeadPartFormIds, faceOwnerId: lookId);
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
            if (!Fits(index, addon, npc.RaceFormId))
            {
                // Fallout 4 leaves such a piece off (TESObjectARMO::AddToBiped).
                if (index.Game != BethesdaGame.Fallout4)
                {
                    issues.Add($"Fallout 4 armature {addonId:X8} does not explicitly support this actor's race.");
                }
                continue;
            }
            // A woman wears the male model, with its texture set and material swap, where an armature has no female
            // one (TESObjectARMA::AddToBiped).
            var female = npc.IsFemale &&
                         (index.Game != BethesdaGame.Fallout4 || MeshPath(addon.FemaleModelPath) is not null);
            var model = MeshPath(female ? addon.FemaleModelPath : addon.MaleModelPath);
            if (model is null || addon.BipedFlags == 0)
            {
                issues.Add($"Fallout 4 armature {addonId:X8} has no complete worn model for the selected sex.");
                continue;
            }
            var textureId = female ? addon.FemaleTextureSetFormId : addon.MaleTextureSetFormId;
            var texture = textureId is > 0 ? index.TextureSets.GetValueOrDefault(textureId.Value) : null;
            if (textureId is > 0)
            {
                AddIssues(index, textureId.Value, issues);
                if (texture is null)
                {
                    issues.Add($"Fallout 4 armature {addonId:X8} references unavailable skin texture {textureId:X8}.");
                }
            }
            var swapId = female ? addon.FemaleMaterialSwapFormId : addon.MaleMaterialSwapFormId;
            MaterialSwapTable? swap = null;
            if (swapId is > 0)
            {
                AddIssues(index, swapId.Value, issues);
                if (!index.MaterialSwaps.TryGetValue(swapId.Value, out swap))
                {
                    issues.Add($"Fallout 4 armature {addonId:X8} references unavailable material swap {swapId:X8}.");
                }
            }
            foreach (var armorSwapId in armor.MaterialSwapFormIds)
            {
                AddIssues(index, armorSwapId, issues);
                if (!index.MaterialSwaps.TryGetValue(armorSwapId, out var armorSwap))
                {
                    issues.Add($"Fallout 4 armor {armorId:X8} references unavailable material swap {armorSwapId:X8}.");
                }
                swap = armorSwap?.Over(swap) ?? swap;
            }
            var item = new EquippedItem
            {
                MeshPath = model, BipedFlags = addon.BipedFlags,
                FalloutArmature = new FalloutActorArmature(armorId, addonId, textureId, texture)
                {
                    IsFemaleModel = female,
                    Priority = npc.IsFemale ? addon.FemalePriority : addon.MalePriority,
                    ArmorBipedFlags = armor.BipedFlags,
                    MaterialSwapFormId = swapId,
                    ArmorMaterialSwapFormIds = armor.MaterialSwapFormIds,
                    MaterialSwap = swap,
                    ColorRemappingIndex = female ? addon.FemaleColorRemappingIndex : addon.MaleColorRemappingIndex
                }
            };
            item.AssetOwners.Add(new EquipmentAssetOwner(armorId, addonId, female ? "MOD3" : "MOD2"));
            parts.Add(item);
        }
    }

    /// <summary>Whether an armature names the race or, in Fallout 4, a race whose clothes that race wears.</summary>
    private static bool Fits(NpcAppearanceIndex index, ArmaAddonScanEntry addon, uint? race)
    {
        var seen = new HashSet<uint>();
        while (race is { } id && seen.Add(id))
        {
            if (addon.RaceFormId == id || addon.AdditionalRaceFormIds.Contains(id))
            {
                return true;
            }
            race = index.Game == BethesdaGame.Fallout4 ? index.Races.GetValueOrDefault(id)?.ArmorRaceFormId : null;
        }
        return false;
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
