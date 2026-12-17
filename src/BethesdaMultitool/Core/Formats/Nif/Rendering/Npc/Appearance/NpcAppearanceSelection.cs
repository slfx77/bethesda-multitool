using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Appearance records selected by the same physical winners as dialogue and terrain.</summary>
internal static class NpcAppearanceSelection
{
    internal static NpcAppearanceIndex Build(PluginLoadOrder order, LoadOrderRecordIndex selection,
        CancellationToken cancellationToken = default)
    {
        NpcAppearanceIndex? result = null;
        var masterFiles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in order.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = File.ReadAllBytes(entry.Path);
            masterFiles[entry.Path] = NpcAppearanceIndexBuilder.IsMasterPlugin(bytes);
            var scan = EsmDescriptorScanner.Scan(bytes, _ => cancellationToken.ThrowIfCancellationRequested());
            var game = GameDetector.DetectFromBytes(bytes, entry.Name).Game;
            result ??= new NpcAppearanceIndex { Game = game };
            result.SourceHashes[entry.Path] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
            var records = scan.ScanResult.MainRecords.Where(record =>
            {
                if (!NpcAppearanceIndexBuilder.IsAppearanceRecord(record.RecordType, game)) return false;
                var id = order.Map(entry.Path, record.FormId).LoadOrderFormId;
                return selection.Records.TryGetValue(id, out var identity) &&
                    !identity.DeletedByWinner && !identity.TypeConflict && !identity.HasAmbiguousWinningRecords &&
                    identity.Winner.FilePath.Equals(entry.Path, StringComparison.OrdinalIgnoreCase) &&
                    identity.Winner.Offset == record.Offset;
            }).ToArray();
            var local = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.LongLength,
                records, EsmParser.IsBigEndian(bytes), game, cancellationToken: cancellationToken,
                localizedStrings: LocalizedStringTables.TryLoad(entry.Path),
                isLocalized: NpcAppearanceIndexBuilder.IsLocalizedPlugin(bytes));
            uint Map(uint id) => order.Map(entry.Path, id).LoadOrderFormId;
            bool IsReferenceAvailable(uint id)
            {
                var reference = order.Map(entry.Path, id);
                return reference.OwnerLoaded && !reference.WasClamped;
            }
            Append(result, local, Map, IsReferenceAvailable);
            foreach (var record in records)
            {
                var globalId = Map(record.FormId);
                result.Sources[globalId] = selection.Records[globalId].Winner;
                if (result.Creatures.TryGetValue(globalId, out var creature))
                    result.Creatures[globalId] = creature with { AssetOwner = result.Owner(globalId, "CREA") };
            }
        }
        if (result is { Game: BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas })
        {
            // BMT takes the facemod owner to be the last master-flagged file that contains the record (inferred from
            // the call site of func 0x822D5900, see FalloutFaceModPathResolver), so keep every file of each selected
            // NPC_, not only the winner.
            foreach (var id in result.Npcs.Keys)
            {
                if (selection.Records.TryGetValue(id, out var identity))
                {
                    result.NpcSourceFiles[id] = identity.Versions
                        .Select(version => new FalloutFaceModSourceFile(version.Plugin,
                            masterFiles.GetValueOrDefault(version.FilePath)))
                        .ToArray();
                }
            }
        }

        if (result is not null && selection.Records.Values.Any(identity =>
                identity.Versions.Any(version => version.Signature == "DOBJ") &&
                (identity.DeletedByWinner || identity.TypeConflict || identity.HasAmbiguousWinningRecords || identity.Winner.WasClamped)))
            result.HasUnresolvedDefaultObjects = true;
        if (result is { Game: BethesdaGame.Skyrim })
        {
            // Keep an unusable winning identity visible to inventory selection. Otherwise a
            // malformed first arrow could disappear and silently select a later CNTO entry.
            foreach (var identity in selection.Records.Values.Where(identity => identity.DeletedByWinner ||
                         identity.TypeConflict || identity.HasAmbiguousWinningRecords || identity.Winner.WasClamped))
            {
                const string issue = "The selected source record is deleted, conflicting, ambiguous or clamped.";
                if (identity.Versions.Any(version => version.Signature == "AMMO"))
                    result.Ammunition[identity.LoadOrderFormId] = new OriginalSkyrimAmmoScanEntry
                    {
                        FormId = identity.LoadOrderFormId, EditorId = identity.Winner.EditorId,
                        PreparationIssues = [issue]
                    };
                if (identity.Versions.Any(version => version.Signature == "GMST" &&
                        (string.IsNullOrWhiteSpace(version.EditorId) ||
                         string.Equals(version.EditorId, "iMaxArrowsInQuiver", StringComparison.OrdinalIgnoreCase))))
                    result.QuiverSettings[identity.LoadOrderFormId] = new OriginalSkyrimQuiverSettingScanEntry
                    {
                        FormId = identity.LoadOrderFormId, EditorId = identity.Winner.EditorId,
                        PreparationIssues = [issue]
                    };
            }
        }
        return result ?? new NpcAppearanceIndex();
    }

    internal static void Append(NpcAppearanceIndex target, NpcAppearanceIndex source, Func<uint, uint> map,
        Func<uint, bool>? isReferenceAvailable = null)
    {
        foreach (var (id, value) in source.Npcs) target.Npcs[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Races) target.Races[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Hairs) target.Hairs[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Eyes) target.Eyes[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.HeadParts) target.HeadParts[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Armors) target.Armors[map(id)] = Rebase(value, map, isReferenceAvailable);
        foreach (var (id, value) in source.ArmorAddons) target.ArmorAddons[map(id)] = Rebase(value, map, isReferenceAvailable);
        foreach (var (id, value) in source.Outfits) target.Outfits[map(id)] = value.Select(map).ToList();
        foreach (var id in source.Npcs.Keys.Concat(source.Races.Keys).Concat(source.HeadParts.Keys)
                     .Concat(source.Armors.Keys).Concat(source.ArmorAddons.Keys).Concat(source.Outfits.Keys)
                     .Concat(source.TextureSets.Keys).Concat(source.Fallout4HairColors.Keys)
                     .Concat(source.MaterialSwaps.Keys))
        {
            target.FalloutActorIssues.Remove(map(id));
        }
        foreach (var (id, value) in source.FalloutActorIssues)
        {
            target.FalloutActorIssues[map(id)] = value;
        }
        foreach (var id in source.Npcs.Keys)
        {
            target.Fallout4NpcHairColorIds.Remove(map(id));
        }
        foreach (var (id, value) in source.Fallout4NpcHairColorIds)
        {
            target.Fallout4NpcHairColorIds[map(id)] = map(value);
            if (isReferenceAvailable is not null && !isReferenceAvailable(value))
            {
                target.FalloutActorIssues[map(id)] = (target.FalloutActorIssues.GetValueOrDefault(map(id)) ?? [])
                    .Append("Fallout 4 hair color reference is clamped or its owner is unavailable.").ToArray();
            }
        }
        foreach (var (id, value) in source.Fallout4HairColors)
        {
            target.Fallout4HairColors[map(id)] = value is null ? null : value with { FormId = map(id) };
        }
        foreach (var (id, value) in source.MaterialSwaps)
        {
            target.MaterialSwaps[map(id)] = value;
        }
        foreach (var (id, value) in source.EquipSlots)
            target.EquipSlots[map(id)] = value with
            {
                Parents = value.Parents.Select(map).ToImmutableArray(),
                Issues = isReferenceAvailable is not null && value.Parents.Any(parent => !isReferenceAvailable(parent))
                    ? value.Issues.Add("EQUP parent reference is clamped or its owner is unavailable.") : value.Issues
            };
        foreach (var (id, value) in source.DefaultObjects)
            target.DefaultObjects[map(id)] = value with
            {
                LeftHandSlotFormId = value.LeftHandSlotFormId is > 0 ? map(value.LeftHandSlotFormId.Value) : value.LeftHandSlotFormId,
                Issues = isReferenceAvailable is not null && value.LeftHandSlotFormId is > 0 &&
                    !isReferenceAvailable(value.LeftHandSlotFormId.Value)
                    ? value.Issues.Add("DOBJ LHEQ reference is clamped or its owner is unavailable.") : value.Issues
            };
        target.HasUnresolvedDefaultObjects |= source.HasUnresolvedDefaultObjects;
        foreach (var (id, value) in source.TextureSets) target.TextureSets[map(id)] = value with { FormId = map(id) };
        foreach (var (id, value) in source.Weapons) target.Weapons[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Ammunition)
            target.Ammunition[map(id)] = value with
            {
                FormId = map(id),
                AlternateTextures = value.AlternateTextures.Select(entry => entry with
                {
                    TextureSetFormId = entry.TextureSetFormId is 0 or 0x28 ? entry.TextureSetFormId : map(entry.TextureSetFormId)
                }).ToArray(),
                PreparationIssues = value.PreparationIssues.Concat(value.AlternateTextures
                    .Where(entry => entry.TextureSetFormId is not (0 or 0x28) && isReferenceAvailable is not null && !isReferenceAvailable(entry.TextureSetFormId))
                    .Select(_ => "Ammunition alternate texture reference is clamped or its owner is unavailable.")).ToArray()
            };
        foreach (var (id, value) in source.QuiverSettings)
            target.QuiverSettings[map(id)] = value with { FormId = map(id) };
        foreach (var (id, value) in source.Abilities)
        {
            target.Abilities[map(id)] = [.. value.Select(map)];
        }

        foreach (var (id, value) in source.EffectScripts)
        {
            target.EffectScripts[map(id)] = [.. value.Select(script => Rebase(script, map))];
        }

        foreach (var (id, value) in source.EffectGlows)
        {
            target.EffectGlows[map(id)] = map(value);
        }

        foreach (var (id, value) in source.BodyGlows)
        {
            target.BodyGlows[map(id)] = value;
        }

        foreach (var (id, value) in source.VisualEffectArt)
        {
            target.VisualEffectArt[map(id)] = map(value);
        }

        foreach (var (id, value) in source.ArtModels)
        {
            target.ArtModels[map(id)] = value;
        }

        foreach (var (id, value) in source.Packages) target.Packages[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Idles) target.Idles[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.LeveledItemRecords) target.LeveledItemRecords[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.LeveledNpcRecords) target.LeveledNpcRecords[map(id)] = Rebase(value, map);
        foreach (var (id, value) in source.Creatures)
            target.Creatures[map(id)] = value with
            {
                CombatStyleFormId = MapOptional(value.CombatStyleFormId, map),
                InventoryItems = value.InventoryItems?.Select(item => item with { ItemFormId = map(item.ItemFormId) }).ToList()
            };
        foreach (var (id, value) in source.CombatStyles) target.CombatStyles[map(id)] = value;
        target.IdleChildrenByParent.Clear();
        foreach (var (id, idle) in target.Idles)
        {
            if (idle.ParentIdleFormId is not { } parent) continue;
            if (!target.IdleChildrenByParent.TryGetValue(parent, out var children))
                target.IdleChildrenByParent[parent] = children = [];
            children.Add(id);
        }
        foreach (var (id, value) in source.FormLists) target.FormLists[map(id)] = value.Select(map).ToList();
        foreach (var (id, value) in source.LeveledItems) target.LeveledItems[map(id)] = value.Select(map).ToList();
        foreach (var (id, value) in source.LeveledNpcs) target.LeveledNpcs[map(id)] = value.Select(map).ToList();
    }

    private static uint? MapOptional(uint? id, Func<uint, uint> map) => id is null ? null : map(id.Value);

    private static SkyrimEffectScript Rebase(SkyrimEffectScript value, Func<uint, uint> map) => value with
    {
        Properties = value.Properties.ToDictionary(static property => property.Key,
            property => property.Value is ScriptForm form ? new ScriptForm(map(form.FormId)) : property.Value, StringComparer.OrdinalIgnoreCase)
    };

    private static NpcScanEntry Rebase(NpcScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        FullName = value.FullName,
        RaceFormId = MapOptional(value.RaceFormId, map),
        VoiceTypeFormId = MapOptional(value.VoiceTypeFormId, map),
        SkinFormId = MapOptional(value.SkinFormId, map),
        DefaultOutfitFormId = MapOptional(value.DefaultOutfitFormId, map),
        Weight = value.Weight,
        BodyTint = value.BodyTint,
        Fallout4BodyTint = value.Fallout4BodyTint,
        Fallout4Face = value.Fallout4Face,
        IsFemale = value.IsFemale,
        AcbsFlags = value.AcbsFlags,
        UsesOppositeGenderAnimations = value.UsesOppositeGenderAnimations,
        HairFormId = MapOptional(value.HairFormId, map),
        EyesFormId = MapOptional(value.EyesFormId, map),
        HeadPartFormIds = value.HeadPartFormIds?.Select(map).ToList(),
        HairColor = value.HairColor,
        HairLength = value.HairLength,
        FaceGenSymmetric = value.FaceGenSymmetric,
        FaceGenAsymmetric = value.FaceGenAsymmetric,
        FaceGenTexture = value.FaceGenTexture,
        SpecialStats = value.SpecialStats,
        Skills = value.Skills,
        InventoryItems = value.InventoryItems?.Select(item => item with { ItemFormId = map(item.ItemFormId) }).ToList(),
        PackageFormIds = value.PackageFormIds?.Select(map).ToList(),
        AbilityFormIds = [.. value.AbilityFormIds.Select(map)],
        Scripts = [.. value.Scripts.Select(script => Rebase(script, map))],
        TemplateFormId = MapOptional(value.TemplateFormId, map),
        TemplateFlags = value.TemplateFlags,
        Level = value.Level,
        LowestLevel = value.LowestLevel,
        HighestLevel = value.HighestLevel,
        TemplateGroupFormIds = value.TemplateGroupFormIds?.Select(id => id == 0 ? 0 : map(id)).ToArray(),
        CombatStyleFormId = MapOptional(value.CombatStyleFormId, map),
    };

    private static RaceScanEntry Rebase(RaceScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        MaleSkeletonModelPath = value.MaleSkeletonModelPath,
        FemaleSkeletonModelPath = value.FemaleSkeletonModelPath,
        MaleBehaviorProjectPath = value.MaleBehaviorProjectPath,
        FemaleBehaviorProjectPath = value.FemaleBehaviorProjectPath,
        UngenderedAnimations = value.UngenderedAnimations,
        BehaviorProjectIssues = value.BehaviorProjectIssues,
        Fallout4HeadSlots = value.Fallout4HeadSlots,
        FaceGenHead = value.FaceGenHead,
        SkyrimHeadSlots = value.SkyrimHeadSlots,
        SkinFormId = MapOptional(value.SkinFormId, map),
        ArmorRaceFormId = MapOptional(value.ArmorRaceFormId, map),
        AbilityFormIds = [.. value.AbilityFormIds.Select(map)],
        MaleHairColorFormId = MapOptional(value.MaleHairColorFormId, map),
        FemaleHairColorFormId = MapOptional(value.FemaleHairColorFormId, map),
        OlderRaceFormId = MapOptional(value.OlderRaceFormId, map),
        MaleHeadParts = value.MaleHeadParts.Select(part => part with { FormId = map(part.FormId) }).ToArray(),
        FemaleHeadParts = value.FemaleHeadParts.Select(part => part with { FormId = map(part.FormId) }).ToArray(),
        HasMalformedHeadPartReferences = value.HasMalformedHeadPartReferences,
        YoungerRaceFormId = MapOptional(value.YoungerRaceFormId, map),
        DefaultEyesFormId = MapOptional(value.DefaultEyesFormId, map),
        MaleHeadModelPath = value.MaleHeadModelPath,
        FemaleHeadModelPath = value.FemaleHeadModelPath,
        MaleHeadTexturePath = value.MaleHeadTexturePath,
        FemaleHeadTexturePath = value.FemaleHeadTexturePath,
        MaleEarModelPath = value.MaleEarModelPath,
        FemaleEarModelPath = value.FemaleEarModelPath,
        MaleEarTexturePath = value.MaleEarTexturePath,
        FemaleEarTexturePath = value.FemaleEarTexturePath,
        MaleMouthModelPath = value.MaleMouthModelPath,
        FemaleMouthModelPath = value.FemaleMouthModelPath,
        MaleLowerTeethModelPath = value.MaleLowerTeethModelPath,
        FemaleLowerTeethModelPath = value.FemaleLowerTeethModelPath,
        MaleUpperTeethModelPath = value.MaleUpperTeethModelPath,
        FemaleUpperTeethModelPath = value.FemaleUpperTeethModelPath,
        MaleTongueModelPath = value.MaleTongueModelPath,
        FemaleTongueModelPath = value.FemaleTongueModelPath,
        MaleMouthTexturePath = value.MaleMouthTexturePath,
        FemaleMouthTexturePath = value.FemaleMouthTexturePath,
        MaleLowerTeethTexturePath = value.MaleLowerTeethTexturePath,
        FemaleLowerTeethTexturePath = value.FemaleLowerTeethTexturePath,
        MaleUpperTeethTexturePath = value.MaleUpperTeethTexturePath,
        FemaleUpperTeethTexturePath = value.FemaleUpperTeethTexturePath,
        MaleTongueTexturePath = value.MaleTongueTexturePath,
        FemaleTongueTexturePath = value.FemaleTongueTexturePath,
        MaleEyeLeftModelPath = value.MaleEyeLeftModelPath,
        FemaleEyeLeftModelPath = value.FemaleEyeLeftModelPath,
        MaleEyeRightModelPath = value.MaleEyeRightModelPath,
        FemaleEyeRightModelPath = value.FemaleEyeRightModelPath,
        MaleFaceGenSymmetric = value.MaleFaceGenSymmetric,
        FemaleFaceGenSymmetric = value.FemaleFaceGenSymmetric,
        MaleFaceGenAsymmetric = value.MaleFaceGenAsymmetric,
        FemaleFaceGenAsymmetric = value.FemaleFaceGenAsymmetric,
        MaleFaceGenTexture = value.MaleFaceGenTexture,
        FemaleFaceGenTexture = value.FemaleFaceGenTexture,
        MaleUpperBodyPath = value.MaleUpperBodyPath,
        FemaleUpperBodyPath = value.FemaleUpperBodyPath,
        MaleLowerBodyPath = value.MaleLowerBodyPath,
        FemaleLowerBodyPath = value.FemaleLowerBodyPath,
        MaleHandPath = value.MaleHandPath,
        FemaleHandPath = value.FemaleHandPath,
        MaleFootPath = value.MaleFootPath,
        FemaleFootPath = value.FemaleFootPath,
        MaleTailPath = value.MaleTailPath,
        FemaleTailPath = value.FemaleTailPath,
        MaleLeftHandPath = value.MaleLeftHandPath,
        FemaleLeftHandPath = value.FemaleLeftHandPath,
        MaleRightHandPath = value.MaleRightHandPath,
        FemaleRightHandPath = value.FemaleRightHandPath,
        MaleBodyTexturePath = value.MaleBodyTexturePath,
        FemaleBodyTexturePath = value.FemaleBodyTexturePath,
        MaleLowerBodyTexturePath = value.MaleLowerBodyTexturePath,
        FemaleLowerBodyTexturePath = value.FemaleLowerBodyTexturePath,
        MaleHandTexturePath = value.MaleHandTexturePath,
        FemaleHandTexturePath = value.FemaleHandTexturePath,
        MaleFootTexturePath = value.MaleFootTexturePath,
        FemaleFootTexturePath = value.FemaleFootTexturePath,
        MaleTailTexturePath = value.MaleTailTexturePath,
        FemaleTailTexturePath = value.FemaleTailTexturePath,
    };

    private static HairScanEntry Rebase(HairScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        ModelPath = value.ModelPath,
        TexturePath = value.TexturePath,
    };

    private static EyesScanEntry Rebase(EyesScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        TexturePath = value.TexturePath,
    };

    private static HdptScanEntry Rebase(HdptScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        HasNonAsciiEditorId = value.HasNonAsciiEditorId,
        ModelPath = value.ModelPath,
        PartType = value.PartType,
        ExtraPartFormIds = value.ExtraPartFormIds.Select(map).ToArray(),
        Morphs = value.Morphs,
        HasMalformedMorphReferences = value.HasMalformedMorphReferences,
    };

    private static ArmoScanEntry Rebase(ArmoScanEntry value, Func<uint, uint> map,
        Func<uint, bool>? isReferenceAvailable) => new()
    {
        EditorId = value.EditorId,
        IsClothing = value.IsClothing,
        BaseArmorRating = value.BaseArmorRating,
        BaseValue = value.BaseValue,
        DamageThreshold = value.DamageThreshold,
        Health = value.Health,
        BipedFlags = value.BipedFlags,
        GeneralFlags = value.GeneralFlags,
        MaleBipedModelPath = value.MaleBipedModelPath,
        FemaleBipedModelPath = value.FemaleBipedModelPath,
        BipedModelListFormId = MapOptional(value.BipedModelListFormId, map),
        AddonFormIds = value.AddonFormIds.Select(map).ToArray(),
        AddonIndices = value.AddonIndices,
        BaseAddonIndex = value.BaseAddonIndex,
        TemplateArmorFormId = MapOptional(value.TemplateArmorFormId, map),
        MaterialSwapFormIds = value.MaterialSwapFormIds.Select(map).ToArray(),
        EquipmentType = value.EquipmentType is { } type
            ? type with
            {
                FormId = type.FormId is > 0 ? map(type.FormId.Value) : type.FormId,
                Issues = isReferenceAvailable is not null && type.FormId is > 0 && !isReferenceAvailable(type.FormId.Value)
                    ? type.Issues.Add("ARMO ETYP reference is clamped or its owner is unavailable.") : type.Issues
            } : null,
            // Fallout 3 / New Vegas biped lists: zero is kept (the policy skips it); every other TXST is plugin-owned.
            MaleBipedAlternateTextures = value.MaleBipedAlternateTextures
                .Select(entry => entry with
                {
                    TextureSetFormId = entry.TextureSetFormId == 0 ? 0 : map(entry.TextureSetFormId)
                })
                .ToArray(),
            FemaleBipedAlternateTextures = value.FemaleBipedAlternateTextures
                .Select(entry => entry with
                {
                    TextureSetFormId = entry.TextureSetFormId == 0 ? 0 : map(entry.TextureSetFormId)
                })
                .ToArray(),
            MaleBipedAlternateTextureIssues = value.MaleBipedAlternateTextureIssues
                .Concat(value.MaleBipedAlternateTextures
                    .Where(entry => entry.TextureSetFormId != 0 && isReferenceAvailable is not null &&
                        !isReferenceAvailable(entry.TextureSetFormId))
                    .Select(_ => "Male biped alternate texture reference is clamped or its owner is unavailable."))
                .ToArray(),
            FemaleBipedAlternateTextureIssues = value.FemaleBipedAlternateTextureIssues
                .Concat(value.FemaleBipedAlternateTextures
                    .Where(entry => entry.TextureSetFormId != 0 && isReferenceAvailable is not null &&
                        !isReferenceAvailable(entry.TextureSetFormId))
                    .Select(_ => "Female biped alternate texture reference is clamped or its owner is unavailable."))
                .ToArray(),
    };

    private static ArmaAddonScanEntry Rebase(ArmaAddonScanEntry value, Func<uint, uint> map,
        Func<uint, bool>? isReferenceAvailable) => new()
    {
        EditorId = value.EditorId,
        BipedFlags = value.BipedFlags,
        MaleModelPath = value.MaleModelPath,
        FemaleModelPath = value.FemaleModelPath,
        RaceFormId = MapOptional(value.RaceFormId, map),
        AdditionalRaceFormIds = value.AdditionalRaceFormIds.Select(map).ToArray(),
        MalePriority = value.MalePriority,
        FemalePriority = value.FemalePriority,
        MaleModelCount = value.MaleModelCount,
        FemaleModelCount = value.FemaleModelCount,
        MaleWeightSlider = value.MaleWeightSlider,
        FemaleWeightSlider = value.FemaleWeightSlider,
        WeaponAdjustment = value.WeaponAdjustment,
        WeaponAdjustmentIssues = value.WeaponAdjustmentIssues,
        MaleTextureSetFormId = MapOptional(value.MaleTextureSetFormId, map),
        FemaleTextureSetFormId = MapOptional(value.FemaleTextureSetFormId, map),
        MaleMaterialSwapFormId = MapOptional(value.MaleMaterialSwapFormId, map),
        FemaleMaterialSwapFormId = MapOptional(value.FemaleMaterialSwapFormId, map),
        MaleColorRemappingIndex = value.MaleColorRemappingIndex,
        FemaleColorRemappingIndex = value.FemaleColorRemappingIndex,
        // Zero is ignored by the loader; 00000028 is TESV's built-in null-texture sentinel, not a plugin-owned record.
        MaleAlternateTextures = value.MaleAlternateTextures.Select(entry => entry with { TextureSetFormId = entry.TextureSetFormId is 0 or 0x28 ? entry.TextureSetFormId : map(entry.TextureSetFormId) }).ToArray(),
        FemaleAlternateTextures = value.FemaleAlternateTextures.Select(entry => entry with { TextureSetFormId = entry.TextureSetFormId is 0 or 0x28 ? entry.TextureSetFormId : map(entry.TextureSetFormId) }).ToArray(),
        MaleAlternateTextureIssues = value.MaleAlternateTextureIssues.Concat(value.MaleAlternateTextures
            .Where(entry => entry.TextureSetFormId is not (0 or 0x28) && isReferenceAvailable is not null && !isReferenceAvailable(entry.TextureSetFormId))
            .Select(_ => "Male alternate texture reference is clamped or its owner is unavailable.")).ToArray(),
        FemaleAlternateTextureIssues = value.FemaleAlternateTextureIssues.Concat(value.FemaleAlternateTextures
            .Where(entry => entry.TextureSetFormId is not (0 or 0x28) && isReferenceAvailable is not null && !isReferenceAvailable(entry.TextureSetFormId))
            .Select(_ => "Female alternate texture reference is clamped or its owner is unavailable.")).ToArray(),
    };

    private static WeapScanEntry Rebase(WeapScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        ModelPath = value.ModelPath,
        Mod2ModelPath = value.Mod2ModelPath,
        WeaponType = value.WeaponType,
        SkyrimWeapon = value.SkyrimWeapon,
        Damage = value.Damage,
        Health = value.Health,
        ShotsPerSec = value.ShotsPerSec,
        Spread = value.Spread,
        MinRange = value.MinRange,
        MaxRange = value.MaxRange,
        Flags = value.Flags,
        FlagsEx = value.FlagsEx,
        AmmoFormId = MapOptional(value.AmmoFormId, map),
        SkillActorValue = value.SkillActorValue,
        SkillRequirement = value.SkillRequirement,
        StrengthRequirement = value.StrengthRequirement,
        HandGripAnim = value.HandGripAnim,
        EmbeddedWeaponNode = value.EmbeddedWeaponNode,
        AttachmentPoseKfPath = value.AttachmentPoseKfPath,
    };

    private static PackageScanEntry Rebase(PackageScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        Type = value.Type,
        GeneralFlags = value.GeneralFlags,
        UseWeaponFormId = MapOptional(value.UseWeaponFormId, map),
    };

    private static IdleScanEntry Rebase(IdleScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        ModelPath = value.ModelPath,
        ParentIdleFormId = MapOptional(value.ParentIdleFormId, map),
        PreviousIdleFormId = MapOptional(value.PreviousIdleFormId, map),
        AnimData = value.AnimData,
        LoopMin = value.LoopMin,
        LoopMax = value.LoopMax,
        ReplayDelay = value.ReplayDelay,
        FlagsEx = value.FlagsEx,
    };

    private static LeveledListScanEntry Rebase(LeveledListScanEntry value, Func<uint, uint> map) => new()
    {
        EditorId = value.EditorId,
        ChanceNone = value.ChanceNone,
        Flags = value.Flags,
        Entries = value.Entries.Select(item => item with { FormId = map(item.FormId) }).ToList(),
    };
}
