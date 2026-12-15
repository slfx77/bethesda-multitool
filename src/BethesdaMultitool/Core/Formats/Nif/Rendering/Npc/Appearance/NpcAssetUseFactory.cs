using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Preserves identities at the point where typed record fields become component paths.</summary>
internal static class NpcAssetUseFactory
{
    internal static AssetUseGraph Build(NpcAppearanceIndex index, NpcAppearance npc, string plugin,
        uint? raceId, uint? hairId, uint? eyesId, List<uint>? headParts, bool runtimeNpc = false, uint? faceOwnerId = null)
    {
        var graph = new AssetUseGraphBuilder();
        AssetRecordOwner Owner(uint? id, string signature)
        {
            var owner = index.Owner(id, signature);
            return owner.Plugin is null && owner.Status is "StoredBytes" or "MappedRecord"
                ? owner with { Plugin = plugin } : owner;
        }
        (uint FormId, string Link) ArmorSource(uint id, string link)
        {
            if (npc.Game != BethesdaGame.Skyrim) return (id, link);
            // Only successfully prepared parts reach this graph. Repeat the same bounded lookup
            // over the borrowed snapshot to retain every physical TNAM edge without changing identity.
            foreach (var parent in SkyrimNpcSourceResolver.ResolveArmorSources(index, id, []).Skip(1))
            {
                var reference = graph.Add(Owner(id, "ARMO"), "armor-template", "TNAM", null,
                    "record-reference", [link]);
                link = graph.Add(Owner(parent, "ARMO"), "armor-template-source", "ARMO", null,
                    "template-replacement", [reference]);
                id = parent;
            }
            return (id, link);
        }
        var npcOwner = runtimeNpc ? AssetRecordOwner.Unavailable("NPC_", npc.NpcFormId) : Owner(npc.NpcFormId, "NPC_");
        var actor = graph.Add(npcOwner, "actor", "NPC_", null, runtimeNpc ? "runtime-record-identity-unavailable" : "selected-record");
        var race = Owner(raceId, "RACE");
        var raceLink = graph.Add(npcOwner, "race", "RaceFormId", null, "record-reference", [actor]);
        var gender = npc.IsFemale ? "Female" : "Male";
        string? Add(AssetRecordOwner? owner, string component, string field, string? path,
            string relation = "record-field", params string[] parents) => path is null ? null :
            graph.Add(owner, component, field, path, relation, parents.Length == 0 ? [actor] : parents);
        var skyrimFace = npc.HeadParts.FirstOrDefault(part => part.FormId == npc.BaseHeadPartFormId);
        var head = skyrimFace is null
            ? Add(race, "head", gender + "HeadModelPath", npc.BaseHeadNifPath, "record-field", raceLink)
            : Add(skyrimFace.Owner, "head", "MODL", npc.BaseHeadNifPath, "record-field", actor);
        if (head is not null)
        {
            if (npc.Game == BethesdaGame.Skyrim)
            {
                Add(skyrimFace?.Owner, "head-morph", "NAM0=1/NAM1", npc.BaseHeadTriPath, "record-field", head);
            }
            else
            {
                Add(null, "head-morph", "BaseHeadTriPath", npc.BaseHeadTriPath, "bmt-path-derivation", head);
                Add(null, "head-morph", "EGM", Path.ChangeExtension(npc.BaseHeadNifPath, ".egm"), "bmt-path-derivation", head);
                Add(null, "head-texture-morph", "EGT", Path.ChangeExtension(npc.BaseHeadNifPath, ".egt"), "bmt-path-derivation", head);
            }
        }
        Add(race, "head-texture", gender + "HeadTexturePath", npc.HeadDiffuseOverride, "record-field", raceLink);
        Add(faceOwnerId is { } faceId && faceId != npc.NpcFormId ? Owner(faceId, "NPC_") : npcOwner, "facegen",
            "FormId/Plugin", npc.FaceGenNifPath, "facegen-path-convention");
        Add(npcOwner, "facegen-map", "FormId/Plugin", npc.AuthoredFaceGenMap0Path, "facegen-path-convention");
        var hairLink = graph.Add(npcOwner, "hair", "HairFormId", null, "record-reference", [actor]);
        Add(Owner(hairId, "HAIR"), "hair-mesh", "ModelPath", npc.HairNifPath, "record-field", hairLink);
        Add(Owner(hairId, "HAIR"), "hair-texture", "TexturePath", npc.HairTexturePath, "record-field", hairLink);
        var eyesLink = graph.Add(npcOwner, "eyes", "EyesFormId / resolved race default", null, "appearance-selection", [actor, raceLink]);
        Add(Owner(eyesId, "EYES"), "eye-texture", "TexturePath", npc.EyeTexturePath, "record-field", eyesLink);
        foreach (var (component, field, path) in new (string, string, string?)[]
        {
            ("eye-left", "EyeLeftModelPath", npc.LeftEyeNifPath), ("eye-right", "EyeRightModelPath", npc.RightEyeNifPath),
            ("ear", "EarModelPath", npc.EarNifPath), ("mouth", "MouthModelPath", npc.MouthNifPath),
            ("teeth-lower", "LowerTeethModelPath", npc.LowerTeethNifPath), ("teeth-upper", "UpperTeethModelPath", npc.UpperTeethNifPath),
            ("tongue", "TongueModelPath", npc.TongueNifPath), ("upper-body", "UpperBodyPath", npc.UpperBodyNifPath),
            ("lower-body", "LowerBodyPath", npc.LowerBodyNifPath), ("hands", "HandPath", npc.HandNifPath),
            ("feet", "FootPath", npc.FootNifPath), ("tail", "TailPath", npc.TailNifPath),
            ("hand-left", "LeftHandPath", npc.LeftHandNifPath), ("hand-right", "RightHandPath", npc.RightHandNifPath),
            ("body-texture", "BodyTexturePath", npc.BodyTexturePath), ("lower-body-texture", "LowerBodyTexturePath", npc.LowerBodyTexturePath),
            ("foot-texture", "FootTexturePath", npc.FootTexturePath), ("tail-texture", "TailTexturePath", npc.TailTexturePath)
        }) Add(race, component, gender + field, path, "record-field", raceLink);
        index.Races.TryGetValue(raceId ?? 0, out var raceRecord);
        var authoredEar = npc.IsFemale ? raceRecord?.FemaleEarTexturePath : raceRecord?.MaleEarTexturePath;
        Add(race, "ear-texture", gender + (authoredEar is null ? "HeadTexturePath" : "EarTexturePath"),
            npc.EarTexturePath, authoredEar is null ? "appearance-fallback" : "record-field", raceLink);
        var authoredHands = npc.IsFemale ? raceRecord?.FemaleHandTexturePath : raceRecord?.MaleHandTexturePath;
        Add(race, "hand-texture", gender + (authoredHands is null ? "BodyTexturePath" : "HandTexturePath"),
            npc.HandTexturePath, authoredHands is null ? "bmt-path-derivation" : "record-field", raceLink);
        if (npc.Game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76)
        {
            Add(race, "skeleton", gender + "SkeletonModelPath", npc.SkeletonNifPath, "record-field", raceLink);
            if (npc.BehaviorProjectPath is not null)
            {
                var animationSelection = graph.Add(npcOwner, "animation-selection", "ACBS.Flags[0,19]", null,
                    "authored-animation-sex-selection", [actor]);
                var marker = npc.IsFemale ^ npc.UsesOppositeGenderAnimations ? "FNAM" : "MNAM";
                Add(race, "behavior-project", $"NAM3/{marker}/MODL", npc.BehaviorProjectPath,
                    "record-field", raceLink, animationSelection);
            }
        }
        else
        {
            Add(null, "skeleton", "SkeletonNifPath", npc.SkeletonNifPath, "renderer-default", actor);
        }
        foreach (var (component, path) in new[] { ("body-morph", npc.BodyEgtPath), ("hand-left-morph", npc.LeftHandEgtPath), ("hand-right-morph", npc.RightHandEgtPath) })
            Add(null, component, "EGT", path, "bmt-path-derivation", head ?? raceLink);
        var headLink = graph.Add(npcOwner, "head-parts", "HeadPartFormIds", null, "record-reference", [actor]);
        foreach (var reference in npc.DefaultHeadParts)
        {
            graph.Add(race, "default-head-part", $"{gender} INDX={reference.Index}/HEAD", null,
                "record-reference", [raceLink]);
        }
        foreach (var id in npc.Game == BethesdaGame.Skyrim ? npc.HeadParts.Select(part => part.FormId) : headParts ?? [])
        {
            index.HeadParts.TryGetValue(id, out var part);
            graph.Add(Owner(id, "HDPT"), "head-part", "ModelPath", NpcAppearancePathDeriver.AsMeshPath(part?.ModelPath), "record-field", [headLink]);
            if (npc.Game == BethesdaGame.Skyrim && part is not null)
            {
                foreach (var morph in part.Morphs)
                {
                    graph.Add(Owner(id, "HDPT"), "head-part-morph", $"NAM0={morph.Type}/NAM1",
                        NpcAppearancePathDeriver.AsMeshPath(morph.Path), "record-field", [headLink]);
                }
            }
        }
        foreach (var item in npc.SkinParts)
        {
            foreach (var source in item.AssetOwners)
            {
                var skinOwner = index.Npcs.TryGetValue(npc.NpcFormId, out var selectedNpc) && selectedNpc.SkinFormId is > 0
                    ? npcOwner : race;
                var link = graph.Add(skinOwner, "skin", "WNAM", null, "record-reference", [actor, raceLink]);
                var supplier = ArmorSource(source.ArmorFormId, link);
                var armor = graph.Add(Owner(supplier.FormId, "ARMO"), "skin-armature", "MODL", null,
                    "record-reference", [supplier.Link]);
                if (source.AddonFormId is { } addon)
                {
                    graph.Add(Owner(addon, "ARMA"), "skin-mesh", source.Field, item.MeshPath, "record-field", [armor]);
                }
            }
        }
        foreach (var item in npc.EquippedItems ?? [])
        foreach (var source in item.AssetOwners)
        {
            var inventory = source.InventoryFormId is { } inventoryId && inventoryId != source.ArmorFormId
                ? graph.Add(Owner(inventoryId, "LVLI"), "inventory-selection", "Items", null, "preview-leveled-selection", [actor]) : actor;
            if (npc.Game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76)
            {
                var outfit = graph.Add(npcOwner, "default-outfit", "DOFT", null, "record-reference", [actor]);
                inventory = graph.Add(Owner(npc.DefaultOutfitFormId, "OTFT"), "outfit-items", "INAM", null,
                    "record-reference", [outfit]);
            }

            var armor = graph.Add(Owner(source.ArmorFormId, "ARMO"), "equipment",
                npc.Game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 ? "selected-default-outfit-item" : "selected-inventory-item",
                null, "appearance-selection", [inventory]);
            var supplier = ArmorSource(source.ArmorFormId, armor);
            if (item.SkyrimArmature?.EquipmentSlot is { } slot)
            {
                var equipmentType = graph.Add(Owner(supplier.FormId, "ARMO"), "equipment-slot", "ETYP", null,
                    slot.IncludesLeftHand.HasValue ? "qualified-slot-context" : "unavailable-slot-context", [supplier.Link]);
                foreach (var dependency in slot.Sources.Where(owner => owner.Signature is "EQUP" or "DOBJ"))
                    graph.Add(dependency, "equipment-slot-source", dependency.Signature == "DOBJ" ? "DNAM/LHEQ" : "PNAM",
                        null, "record-reference", [equipmentType]);
            }
            if (source.AddonFormId is { } addon)
            {
                var list = graph.Add(Owner(supplier.FormId, "ARMO"), "equipment-addon",
                    npc.Game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 ? "MODL" : "BipedModelListFormId", null, "record-reference", [supplier.Link]);
                var entries = source.FormListId is { } listId
                    ? graph.Add(Owner(listId, "FLST"), "equipment-addon-list", "FormIds", null, "record-reference", [list]) : list;
                graph.Add(Owner(addon, "ARMA"), "equipment-mesh", source.Field, item.MeshPath, "record-field", [entries]);
            }
            else graph.Add(Owner(source.ArmorFormId, "ARMO"), "equipment-mesh", source.Field, item.MeshPath, "record-field", [armor]);
        }
        // Fallout 3 / New Vegas: the TXSTs that re-texture a worn model (MODS / MO3S), so a tile depends on them.
        foreach (var item in npc.EquippedItems ?? [])
        {
            if (item.FalloutAlternateTextures.Count == 0 || item.AssetOwners.Count == 0) continue;
            var source = item.AssetOwners[0];
            var swapOwner = source.AddonFormId is { } addonId
                ? Owner(addonId, "ARMA")
                : Owner(source.ArmorFormId, "ARMO");
            var swap = graph.Add(swapOwner, "equipment-texture-swap", item.FalloutAlternateTextureField!, null,
                "record-field", [actor]);
            foreach (var (entry, textures) in item.FalloutAlternateTextures)
            {
                if (entry.TextureSetFormId == 0) continue;
                var textureOwner = Owner(entry.TextureSetFormId, "TXST");
                var textureSet = graph.Add(textureOwner, "equipment-texture-set",
                    item.FalloutAlternateTextureField + "/TXST", null, "record-reference", [swap]);
                if (textures is null) continue;
                Add(textureOwner, "equipment-texture", "TX00",
                    NpcAppearancePathDeriver.AsTexturePath(textures.DiffuseTexture), "record-field", textureSet);
                Add(textureOwner, "equipment-texture", "TX01",
                    NpcAppearancePathDeriver.AsTexturePath(textures.NormalTexture), "record-field", textureSet);
            }
        }
        foreach (var item in npc.SkinParts.Concat(npc.EquippedItems ?? []))
        {
            if (item.FalloutArmature is not { TextureSet: { } textures } armature)
            {
                continue;
            }
            var selection = graph.Add(Owner(armature.AddonFormId, "ARMA"), "skin-texture-set",
                armature.IsFemaleModel ? "NAM1" : "NAM0", null, "record-reference", [actor]);
            var textureOwner = Owner(armature.TextureSetFormId, "TXST");
            Add(textureOwner, "skin-material", "MNAM", textures.MaterialPath, "record-field", selection);
            foreach (var (field, path) in new (string, string?)[]
            {
                ("TX00", textures.DiffuseTexture), ("TX01", textures.NormalTexture),
                ("TX02", textures.EnvironmentTexture), ("TX03", textures.GlowTexture),
                ("TX04", textures.ParallaxTexture), ("TX05", textures.EnvironmentMapTexture),
                ("TX06", textures.Texture06), ("TX07", textures.Texture07),
                ("TX08", textures.Texture08), ("TX09", textures.Texture09)
            })
            {
                Add(textureOwner, "skin-texture", field, NpcAppearancePathDeriver.AsTexturePath(path),
                    "record-field", selection);
            }
        }
        foreach (var item in npc.SkinParts.Concat(npc.EquippedItems ?? []))
        {
            foreach (var swap in item.FalloutArmature?.ArmorMaterialSwapFormIds ?? [])
            {
                var set = graph.Add(Owner(item.FalloutArmature!.ArmorFormId, "ARMO"), "material-swap", "OBTS", null,
                    "record-reference", [actor]);
                graph.Add(Owner(swap, "MSWP"), "material-swap-pairs", "BNAM/SNAM/CNAM", null, "record-data", [set]);
            }
            if (item.FalloutArmature is not { MaterialSwapFormId: > 0 } armature)
            {
                continue;
            }
            var selection = graph.Add(Owner(armature.AddonFormId, "ARMA"), "material-swap",
                armature.IsFemaleModel ? "MO3S" : "MO2S", null, "record-reference", [actor]);
            graph.Add(Owner(armature.MaterialSwapFormId, "MSWP"), "material-swap-pairs", "BNAM/SNAM/CNAM", null,
                "record-data", [selection]);
        }
        foreach (var item in npc.SkinParts.Concat(npc.EquippedItems ?? []))
        {
            if (item.SkyrimArmature is not { } armature) continue;
            var addonOwner = Owner(armature.AddonFormId, "ARMA");
            if (armature.RequiredCompanionPath is { } companion)
                Add(addonOwner, "weight-companion", armature.EffectiveFemale ? "FemaleModelPath" : "MaleModelPath",
                    companion, "authored-weight-endpoint-convention");
            if (armature.TextureSet is not { } textures) continue;
            var selection = graph.Add(addonOwner, "skin-texture-set", armature.EffectiveFemale ? "NAM1" : "NAM0",
                null, "record-reference", [actor]);
            var textureOwner = Owner(textures.FormId, "TXST");
            Add(textureOwner, "skin-diffuse", "TX00", NpcAppearancePathDeriver.AsTexturePath(textures.DiffuseTexture), "record-field", selection);
            Add(textureOwner, "skin-normal", "TX01", NpcAppearancePathDeriver.AsTexturePath(textures.NormalTexture), "record-field", selection);
            Add(textureOwner, "skin-subsurface", "TX03", NpcAppearancePathDeriver.AsTexturePath(textures.GlowTexture), "record-field", selection);
            Add(textureOwner, "skin-specular", "TX07", NpcAppearancePathDeriver.AsTexturePath(textures.Texture07), "record-field", selection);
        }
        if (npc.Game == BethesdaGame.Skyrim && npc.BodyTint is not null || npc.Fallout4BodyTint is not null)
            graph.Add(npcOwner, "body-tint", "QNAM", null, "record-data", [actor]);
        if (npc.Ammunition is { } ammunition)
        {
            var selection = graph.Add(Owner(ammunition.InventoryActorFormId, "NPC_"), "ammunition-selection",
                "CNTO.Item/Count", null, "unchanged-base-inventory-selection", [actor]);
            var model = graph.Add(Owner(ammunition.FormId, "AMMO"), "ammunition-mesh", "MODL",
                ammunition.MeshPath, "record-field", [selection]);
            foreach (var (entry, textures) in ammunition.AlternateTextures)
            {
                if (entry.TextureSetFormId is 0 or 0x28) continue;
                var textureOwner = Owner(entry.TextureSetFormId, "TXST");
                var textureSet = graph.Add(textureOwner, "ammunition-texture-set", "MODS/TXST",
                    null, "record-reference", [model]);
                if (textures is null) continue;
                foreach (var (field, path) in new (string, string?)[]
                {
                    ("TX00", textures.DiffuseTexture), ("TX01", textures.NormalTexture),
                    ("TX02", textures.EnvironmentTexture), ("TX03", textures.GlowTexture),
                    ("TX04", textures.ParallaxTexture), ("TX05", textures.EnvironmentMapTexture),
                    ("TX06", textures.Texture06), ("TX07", textures.Texture07),
                ("TX08", textures.Texture08), ("TX09", textures.Texture09)
                })
                    if (!string.IsNullOrWhiteSpace(path))
                        Add(textureOwner, "ammunition-texture", field, NpcAppearancePathDeriver.AsTexturePath(path),
                            "record-field", textureSet);
            }
            foreach (var setting in index.QuiverSettings.Values)
                graph.Add(Owner(setting.FormId, "GMST"), "quiver-count-limit", "iMaxArrowsInQuiver/DATA",
                    null, "record-data", [selection]);
        }
        if (npc.WeaponVisual is { } weapon)
        {
            Add(Owner(weapon.WeaponFormId, "WEAP"), "weapon", "ModelPath", weapon.MeshPath, "appearance-selection", actor);
            // Existing hand-to-hand addon matching is a preview heuristic, not an authored WEAP→ARMA link.
            foreach (var addon in weapon.AddonMeshes ?? [])
            {
                if (addon.AssetOwners.Count == 0)
                    Add(null, "weapon-addon", "MeshPath", addon.MeshPath, "preview-heuristic-owner-unavailable", actor);
                foreach (var source in addon.AssetOwners)
                    Add(Owner(source.FormId, "ARMA"), "weapon-addon", source.Field, addon.MeshPath, "preview-heuristic-selection", actor);
            }
        }
        if (npc.NpcFaceGenTextureCoeffs is not null)
            graph.Add(npcOwner, "facegen-texture-coefficients", "FaceGenTexture", null, "record-data", [actor]);
        if (npc.RaceFaceGenTextureCoeffs is not null)
            graph.Add(race, "facegen-texture-coefficients", gender + "FaceGenTexture", null, "record-data", [raceLink]);
        return graph.Build();
    }
}
