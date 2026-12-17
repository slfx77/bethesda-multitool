using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Assembles an <see cref="NpcAppearance" /> from a scanned NPC record by resolving its head parts, equipment,
///     and FaceGen coefficients.
/// </summary>
internal sealed class NpcAppearanceFactory
{
    /// <summary>The player's base NPC_ record ("PlayerBase", engine-reserved FormID).</summary>
    private const uint PlayerBaseFormId = 0x7;

    private const string HumanoidSkeletonNifPath = @"meshes\characters\_Male\skeleton.nif";
    private const string Tes4BeastSkeletonNifPath = @"meshes\characters\_Male\skeletonbeast.nif";

    private readonly NpcEquipmentResolver _equipmentResolver;
    private readonly NpcHeadPartPathResolver _headPartPathResolver;
    private readonly NpcAppearanceIndex _index;
    private readonly NpcInventoryResolver _inventoryResolver;
    private readonly NpcWeaponResolver _weaponResolver;

    internal NpcAppearanceFactory(NpcAppearanceIndex index)
    {
        _index = index;
        _headPartPathResolver = new NpcHeadPartPathResolver(index.HeadParts);
        _inventoryResolver = new NpcInventoryResolver(index.Npcs, index.LeveledNpcs, index.Game);
        _equipmentResolver = new NpcEquipmentResolver(
            index.Armors,
            index.ArmorAddons,
            index.FormLists,
            index.LeveledItems,
            index.Game,
            index.TextureSets);
        _weaponResolver = new NpcWeaponResolver(
            index.Packages,
            index.Weapons,
            index.ArmorAddons,
            index.LeveledItems,
            index.Idles,
            index.CombatStyles,
            index.Game,
            index.LeveledItemRecords);
    }

    /// <summary>Assembles head/body appearance and selects equipment from the supplied concrete generation or legacy inventory.</summary>
    internal NpcAppearance Build(
        uint formId,
        NpcScanEntry person,
        string pluginName,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null)
    {
        if (_index.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76)
        {
            return FalloutActorNpcAppearanceFactory.Build(_index, formId, person, pluginName, generation,
                previewPlayerLevel ?? 1);
        }

        var sourceIssues = new List<string>();
        var npc = person;
        var lookId = formId;
        LeveledPicks? picks = null;
        if (_index.Game == BethesdaGame.Skyrim)
        {
            // Everything below that reads npc is the look, and a template may supply it. Name and items stay the person's.
            picks = new LeveledPicks(_index, formId,
                SkyrimTemplateSource.Level(_index, formId, person, previewPlayerLevel ?? 1));
            (lookId, npc) = SkyrimTemplateSource.Find(_index, formId, person, SkyrimTemplateSource.Traits, picks, sourceIssues)
                ?? (formId, person);
        }
        var assetOrigin = _index.Sources.GetValueOrDefault(lookId);
        var assetPlugin = assetOrigin?.Plugin ?? pluginName;
        var assetFormId = assetOrigin?.FileLocalFormId ?? lookId;
        var race = ResolveRace(npc.RaceFormId);
        var usesOppositeGenderAnimations = _index.Game == BethesdaGame.Skyrim && npc.UsesOppositeGenderAnimations;
        var behaviorProject = ResolveBehaviorProject(race, npc.IsFemale, usesOppositeGenderAnimations);
        IReadOnlyList<NpcHeadPartSource> headParts = [];
        IReadOnlyList<RaceHeadPartReference> defaultHeadParts = [];
        if (_index.Game == BethesdaGame.Skyrim)
        {
            defaultHeadParts = (npc.IsFemale ? race?.FemaleHeadParts : race?.MaleHeadParts) ?? [];
            headParts = _headPartPathResolver.ResolveSources(npc.HeadPartFormIds, _index, pluginName, sourceIssues,
                defaultHeadParts.Select(part => part.FormId).ToArray());
            if (race?.HasMalformedHeadPartReferences == true)
            {
                sourceIssues.Add("Skyrim RACE has malformed indexed head-part references.");
            }
        }

        var headModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleHeadModelPath,
            race?.FemaleHeadModelPath);
        string? authoredHeadTriPath = null;
        uint? baseHeadPartFormId = null;
        if (_index.Game == BethesdaGame.Skyrim)
        {
            var explicitFaces = headParts.Where(part => npc.HeadPartFormIds?.Contains(part.FormId) == true &&
                part.Definition.PartType == SkyrimHeadPartType.Face).ToArray();
            var faces = explicitFaces.Length > 0 ? explicitFaces : headParts.Where(part =>
                defaultHeadParts.Any(reference => reference.FormId == part.FormId) &&
                part.Definition.PartType == SkyrimHeadPartType.Face).ToArray();
            if (faces.Length == 1)
            {
                baseHeadPartFormId = faces[0].FormId;
                headModelPath = faces[0].Definition.ModelPath;
                if (string.IsNullOrWhiteSpace(headModelPath))
                {
                    sourceIssues.Add("Skyrim Face HDPT has no authored base model.");
                }

                var expressionMorphs = faces[0].Definition.Morphs.Where(morph => morph.Type == 1).ToArray();
                if (expressionMorphs.Length == 1)
                {
                    authoredHeadTriPath = NpcAppearancePathDeriver.AsMeshPath(expressionMorphs[0].Path);
                }
                else
                {
                    sourceIssues.Add("Skyrim Face HDPT must have one explicit expression TRI reference.");
                }
            }
            else
            {
                headModelPath = null;
                sourceIssues.Add("Skyrim NPC must reference one unambiguous Face HDPT.");
            }
        }
        var headTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleHeadTexturePath,
            race?.FemaleHeadTexturePath);
        var leftEyeModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleEyeLeftModelPath,
            race?.FemaleEyeLeftModelPath);
        var rightEyeModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleEyeRightModelPath,
            race?.FemaleEyeRightModelPath);
        var earModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleEarModelPath,
            race?.FemaleEarModelPath);
        var earTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleEarTexturePath,
            race?.FemaleEarTexturePath) ?? EarTextureFallback(headTexturePath);
        var mouthModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleMouthModelPath,
            race?.FemaleMouthModelPath);
        var lowerTeethModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleLowerTeethModelPath,
            race?.FemaleLowerTeethModelPath);
        var upperTeethModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleUpperTeethModelPath,
            race?.FemaleUpperTeethModelPath);
        var tongueModelPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleTongueModelPath,
            race?.FemaleTongueModelPath);
        var mouthTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleMouthTexturePath,
            race?.FemaleMouthTexturePath);
        var lowerTeethTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleLowerTeethTexturePath,
            race?.FemaleLowerTeethTexturePath);
        var upperTeethTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleUpperTeethTexturePath,
            race?.FemaleUpperTeethTexturePath);
        var tongueTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleTongueTexturePath,
            race?.FemaleTongueTexturePath);
        var upperBodyPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleUpperBodyPath,
            race?.FemaleUpperBodyPath);
        var lowerBodyPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleLowerBodyPath,
            race?.FemaleLowerBodyPath);
        var handPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleHandPath,
            race?.FemaleHandPath);
        var footPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleFootPath,
            race?.FemaleFootPath);
        var tailPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleTailPath,
            race?.FemaleTailPath);
        var leftHandPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleLeftHandPath,
            race?.FemaleLeftHandPath);
        var rightHandPath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleRightHandPath,
            race?.FemaleRightHandPath);
        var bodyTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleBodyTexturePath,
            race?.FemaleBodyTexturePath);
        var lowerBodyTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleLowerBodyTexturePath,
            race?.FemaleLowerBodyTexturePath);
        var raceHandTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleHandTexturePath,
            race?.FemaleHandTexturePath);
        var footTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleFootTexturePath,
            race?.FemaleFootTexturePath);
        var tailTexturePath = SelectGenderValue(
            npc.IsFemale,
            race?.MaleTailTexturePath,
            race?.FemaleTailTexturePath);
        var hair = ResolveHair(npc.HairFormId);
        var eyeTexturePath = ResolveEyeTexture(
            ResolveEffectiveEyesFormId(npc.EyesFormId, race, headModelPath), race);
        var skyrimInventory = picks is null ? null
            : SkyrimTemplateSource.Find(_index, formId, person, SkyrimTemplateSource.Inventory, picks, sourceIssues);
        var skyrimInventorySource = skyrimInventory?.Npc;
        var inventorySourceActor = skyrimInventory?.FormId ?? formId;
        var invalidSkyrimPreview = _index.Game == BethesdaGame.Skyrim && generation is not null &&
            (generation.DefaultOutfitItems is null || generation.SourceActorFormId != formId || skyrimInventorySource is null ||
                (generation.InventorySourceActorFormId ?? formId) != inventorySourceActor ||
                generation.SourceActorVersion != _index.Sources.GetValueOrDefault(formId) ||
                generation.InventorySourceVersion != _index.Sources.GetValueOrDefault(inventorySourceActor) ||
                (generation.DefaultOutfitFormId ?? 0) != (skyrimInventorySource.DefaultOutfitFormId ?? 0));
        if (invalidSkyrimPreview) sourceIssues.Add("The Skyrim tool preview does not match this actor and its resolved inventory/default-outfit source; generated equipment is withheld.");
        List<InventoryItem>? inventoryItems = invalidSkyrimPreview ? [] : generation is null
            ? picks is not null ? picks.Items(skyrimInventorySource?.InventoryItems ?? []) : _inventoryResolver.ResolveInventoryItems(npc)
            : generation.Items.ToList();
        List<EquippedItem>? equippedItems = _index.Game == BethesdaGame.Skyrim
            ? invalidSkyrimPreview ? [] : generation?.DefaultOutfitItems is { } outfit
                ? SkyrimNpcSourceResolver.ResolveGeneratedOutfit(_index, npc, outfit, sourceIssues)
                : skyrimInventorySource is null ? [] : SkyrimNpcSourceResolver.ResolveOutfit(_index, npc, sourceIssues,
                    skyrimInventorySource.DefaultOutfitFormId, useEffectiveOutfit: true,
                    effectiveInventory: inventoryItems, picks: picks)
            : _equipmentResolver.Resolve(inventoryItems, npc.IsFemale,
                concreteInventoryOnly: generation is not null);
        var skinParts = _index.Game == BethesdaGame.Skyrim
            ? SkyrimNpcSourceResolver.ResolveSkin(_index, npc, race, sourceIssues)
            : [];
        var abilities = picks is null ? null
            : SkyrimTemplateSource.Find(_index, formId, person, SkyrimTemplateSource.Spells, picks, sourceIssues)?.Npc.AbilityFormIds;
        var scripts = picks is null ? null : SkyrimTemplateSource.ScriptsOf(_index, formId, person, picks, sourceIssues);
        var weaponVisual = _weaponResolver.Resolve(
            person,
            inventoryItems,
            previewPlayerLevel: generation?.Level ?? previewPlayerLevel,
            concreteInventoryOnly: generation is not null);
        var ammunitionIssues = new List<string>();
        var ammunition = OriginalSkyrimAmmunitionResolver.Resolve(_index, inventoryItems,
            weaponVisual, generation is not null, ammunitionIssues);
        if (ammunition is not null) ammunition = ammunition with { InventoryActorFormId = inventorySourceActor };
        var symmetricCoefficients = NpcFaceGenCoefficientMerger.Merge(
            npc.FaceGenSymmetric,
            SelectGenderValue(
                npc.IsFemale,
                race?.MaleFaceGenSymmetric,
                race?.FemaleFaceGenSymmetric));
        var asymmetricCoefficients = NpcFaceGenCoefficientMerger.Merge(
            npc.FaceGenAsymmetric,
            SelectGenderValue(
                npc.IsFemale,
                race?.MaleFaceGenAsymmetric,
                race?.FemaleFaceGenAsymmetric));
        var raceTextureCoefficients = SelectGenderValue(
            npc.IsFemale,
            race?.MaleFaceGenTexture,
            race?.FemaleFaceGenTexture);
        var textureCoefficients = NpcFaceGenCoefficientMerger.Merge(
            npc.FaceGenTexture,
            raceTextureCoefficients);
        var handTexturePath = NpcAppearancePathDeriver.AsTexturePath(raceHandTexturePath) ??
                              NpcAppearancePathDeriver.DeriveHandTexturePath(
                                  bodyTexturePath,
                                  npc.IsFemale);
        var bodyEgtPaths = NpcAppearancePathDeriver.DeriveBodyEgtPaths(
            headModelPath,
            npc.IsFemale);
        if (handPath != null)
        {
            // TES4 uses one both-hands mesh and ships no FO3-style left/right hand EGTs.
            bodyEgtPaths = (bodyEgtPaths.BodyEgt, null, null);
        }

        var baseHeadNifPath = NpcAppearancePathDeriver.AsMeshPath(headModelPath);
        var tailNifPath = NpcAppearancePathDeriver.AsMeshPath(tailPath);
        var skeletonNifPath = ResolveSkeletonNifPath(tailNifPath, race, npc.IsFemale);
        if (_index.Game == BethesdaGame.Skyrim && skeletonNifPath is null)
        {
            sourceIssues.Add("Skyrim RACE has no authored skeleton for the selected sex.");
        }

        // Fallout 3 and New Vegas name the shipped FaceGenMap0 after the face owner's last master file; Oblivion
        // keeps its textures\faces path. The file itself is probed when the head texture is composed.
        FalloutFaceModResolution? faceMod = FalloutFaceModPathResolver.AppliesTo(_index.Game)
            ? FalloutFaceModPathResolver.ResolveForAppearance(_index, formId, pluginName)
            : null;
        var authoredFaceGenMap0Path = faceMod is { } resolvedFaceMod
            ? (resolvedFaceMod.Outcome == FalloutFaceModOutcome.Authored ? resolvedFaceMod.Path : null)
            : NpcAppearancePathDeriver.BuildAuthoredFaceGenMap0Path(
                _index.Game,
                assetPlugin,
                assetFormId);

        var appearance = new NpcAppearance
        {
            Game = _index.Game,
            NpcFormId = formId,
            EditorId = person.EditorId,
            FullName = person.FullName,
            IsFemale = npc.IsFemale,
            UsesOppositeGenderAnimations = usesOppositeGenderAnimations,
            BehaviorProjectPath = behaviorProject.Path,
            BehaviorProjectIssues = behaviorProject.Issues,
            BaseHeadNifPath = baseHeadNifPath,
            BaseHeadTriPath = _index.Game == BethesdaGame.Skyrim
                ? authoredHeadTriPath
                : NpcAppearancePathDeriver.DeriveHeadTriPath(baseHeadNifPath),
            HeadDiffuseOverride = headTexturePath,
            FaceGenNifPath = NpcAppearancePathDeriver.BuildFaceGenNifPath(
                assetPlugin,
                assetFormId,
                _index.Game),
            AuthoredFaceGenMap0Path = authoredFaceGenMap0Path,
            FaceGenMap0Outcome = faceMod,
            HairNifPath = NpcAppearancePathDeriver.AsMeshPath(hair?.ModelPath),
            HairTexturePath = NpcAppearancePathDeriver.AsTexturePath(hair?.TexturePath),
            LeftEyeNifPath = NpcAppearancePathDeriver.AsMeshPath(leftEyeModelPath),
            RightEyeNifPath = NpcAppearancePathDeriver.AsMeshPath(rightEyeModelPath),
            EyeTexturePath = NpcAppearancePathDeriver.AsTexturePath(eyeTexturePath),
            EarNifPath = NpcAppearancePathDeriver.AsMeshPath(earModelPath),
            EarTexturePath = NpcAppearancePathDeriver.AsTexturePath(earTexturePath),
            MouthNifPath = NpcAppearancePathDeriver.AsMeshPath(mouthModelPath),
            LowerTeethNifPath = NpcAppearancePathDeriver.AsMeshPath(lowerTeethModelPath),
            UpperTeethNifPath = NpcAppearancePathDeriver.AsMeshPath(upperTeethModelPath),
            TongueNifPath = NpcAppearancePathDeriver.AsMeshPath(tongueModelPath),
            MouthTexturePath = NpcAppearancePathDeriver.AsTexturePath(mouthTexturePath),
            LowerTeethTexturePath = NpcAppearancePathDeriver.AsTexturePath(lowerTeethTexturePath),
            UpperTeethTexturePath = NpcAppearancePathDeriver.AsTexturePath(upperTeethTexturePath),
            TongueTexturePath = NpcAppearancePathDeriver.AsTexturePath(tongueTexturePath),
            HeadPartNifPaths = _index.Game == BethesdaGame.Skyrim
                ? headParts.Where(part => part.MeshPath is not null).Select(part => part.MeshPath!).ToList()
                : _headPartPathResolver.Resolve(npc.HeadPartFormIds),
            HeadParts = headParts,
            BaseHeadPartFormId = baseHeadPartFormId,
            SkyrimHeadSlots = race?.SkyrimHeadSlots,
            DefaultHeadParts = defaultHeadParts,
            SourcePreparationIssues = sourceIssues.AsReadOnly(),
            SkinFormId = npc.SkinFormId is > 0 ? npc.SkinFormId : race?.SkinFormId,
            DefaultOutfitFormId = _index.Game == BethesdaGame.Skyrim ? skyrimInventorySource?.DefaultOutfitFormId : npc.DefaultOutfitFormId,
            Weight = npc.Weight,
            BodyTint = npc.BodyTint,
            SkinParts = skinParts,
            SkyrimAbilities = abilities is null ? SkyrimAbility.None : SkyrimAbilityResolver.Resolve(_index, npc, race, abilities),
            SkyrimScripts = scripts is null ? [] : SkyrimAbilityResolver.ResolveOwn(_index, npc, scripts),
            HairColor = npc.HairColor,
            HairLength = npc.HairLength,
            FaceGenSymmetricCoeffs = symmetricCoefficients,
            FaceGenAsymmetricCoeffs = asymmetricCoefficients,
            FaceGenTextureCoeffs = textureCoefficients,
            NpcFaceGenTextureCoeffs = npc.FaceGenTexture,
            RaceFaceGenTextureCoeffs = raceTextureCoefficients,
            EquippedItems = equippedItems,
            WeaponVisual = weaponVisual,
            Ammunition = ammunition,
            AmmunitionIssues = ammunitionIssues.AsReadOnly(),
            UpperBodyNifPath = NpcAppearancePathDeriver.AsMeshPath(upperBodyPath),
            LowerBodyNifPath = NpcAppearancePathDeriver.AsMeshPath(lowerBodyPath),
            HandNifPath = NpcAppearancePathDeriver.AsMeshPath(handPath),
            FootNifPath = NpcAppearancePathDeriver.AsMeshPath(footPath),
            TailNifPath = tailNifPath,
            LeftHandNifPath = NpcAppearancePathDeriver.AsMeshPath(leftHandPath),
            RightHandNifPath = NpcAppearancePathDeriver.AsMeshPath(rightHandPath),
            BodyTexturePath = NpcAppearancePathDeriver.AsTexturePath(bodyTexturePath),
            LowerBodyTexturePath = NpcAppearancePathDeriver.AsTexturePath(lowerBodyTexturePath),
            HandTexturePath = handTexturePath,
            FootTexturePath = NpcAppearancePathDeriver.AsTexturePath(footTexturePath),
            TailTexturePath = NpcAppearancePathDeriver.AsTexturePath(tailTexturePath),
            SkeletonNifPath = skeletonNifPath,
            BodyEgtPath = _index.Game == BethesdaGame.Skyrim ? null : bodyEgtPaths.BodyEgt,
            LeftHandEgtPath = _index.Game == BethesdaGame.Skyrim ? null : bodyEgtPaths.LeftHandEgt,
            RightHandEgtPath = _index.Game == BethesdaGame.Skyrim ? null : bodyEgtPaths.RightHandEgt
        };
        var effectiveEyes = ResolveEffectiveEyesFormId(npc.EyesFormId, race, headModelPath) ?? race?.DefaultEyesFormId;
        appearance.AssetUses = NpcAssetUseFactory.Build(_index, appearance, pluginName, npc.RaceFormId,
            npc.HairFormId, effectiveEyes, npc.HeadPartFormIds, faceOwnerId: lookId);
        return appearance;
    }

    internal NpcAppearance BuildFromDmpRecord(
        NpcRecord npcRecord,
        string pluginName,
        NpcWeaponResolver.RuntimeWeaponSelection? runtimeWeaponSelection = null,
        NpcEquipmentResolver.RuntimeEquipmentSelection? runtimeEquipmentSelection = null,
        ushort? previewPlayerLevel = null)
    {
        var isFemale = npcRecord.Stats != null && (npcRecord.Stats.Flags & 1) != 0;
        var race = ResolveRace(npcRecord.Race);
        var usesOppositeGenderAnimations = _index.Game == BethesdaGame.Skyrim &&
            npcRecord.Stats is { } stats && (stats.Flags & 0x80000) != 0;
        var behaviorProject = ResolveBehaviorProject(race, isFemale, usesOppositeGenderAnimations);
        var headModelPath = SelectGenderValue(
            isFemale,
            race?.MaleHeadModelPath,
            race?.FemaleHeadModelPath);
        var headTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleHeadTexturePath,
            race?.FemaleHeadTexturePath);
        var leftEyeModelPath = SelectGenderValue(
            isFemale,
            race?.MaleEyeLeftModelPath,
            race?.FemaleEyeLeftModelPath);
        var rightEyeModelPath = SelectGenderValue(
            isFemale,
            race?.MaleEyeRightModelPath,
            race?.FemaleEyeRightModelPath);
        var earModelPath = SelectGenderValue(
            isFemale,
            race?.MaleEarModelPath,
            race?.FemaleEarModelPath);
        var earTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleEarTexturePath,
            race?.FemaleEarTexturePath) ?? EarTextureFallback(headTexturePath);
        var mouthModelPath = SelectGenderValue(
            isFemale,
            race?.MaleMouthModelPath,
            race?.FemaleMouthModelPath);
        var lowerTeethModelPath = SelectGenderValue(
            isFemale,
            race?.MaleLowerTeethModelPath,
            race?.FemaleLowerTeethModelPath);
        var upperTeethModelPath = SelectGenderValue(
            isFemale,
            race?.MaleUpperTeethModelPath,
            race?.FemaleUpperTeethModelPath);
        var tongueModelPath = SelectGenderValue(
            isFemale,
            race?.MaleTongueModelPath,
            race?.FemaleTongueModelPath);
        var mouthTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleMouthTexturePath,
            race?.FemaleMouthTexturePath);
        var lowerTeethTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleLowerTeethTexturePath,
            race?.FemaleLowerTeethTexturePath);
        var upperTeethTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleUpperTeethTexturePath,
            race?.FemaleUpperTeethTexturePath);
        var tongueTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleTongueTexturePath,
            race?.FemaleTongueTexturePath);
        var upperBodyPath = SelectGenderValue(
            isFemale,
            race?.MaleUpperBodyPath,
            race?.FemaleUpperBodyPath);
        var lowerBodyPath = SelectGenderValue(
            isFemale,
            race?.MaleLowerBodyPath,
            race?.FemaleLowerBodyPath);
        var handPath = SelectGenderValue(
            isFemale,
            race?.MaleHandPath,
            race?.FemaleHandPath);
        var footPath = SelectGenderValue(
            isFemale,
            race?.MaleFootPath,
            race?.FemaleFootPath);
        var tailPath = SelectGenderValue(
            isFemale,
            race?.MaleTailPath,
            race?.FemaleTailPath);
        var leftHandPath = SelectGenderValue(
            isFemale,
            race?.MaleLeftHandPath,
            race?.FemaleLeftHandPath);
        var rightHandPath = SelectGenderValue(
            isFemale,
            race?.MaleRightHandPath,
            race?.FemaleRightHandPath);
        var bodyTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleBodyTexturePath,
            race?.FemaleBodyTexturePath);
        var lowerBodyTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleLowerBodyTexturePath,
            race?.FemaleLowerBodyTexturePath);
        var raceHandTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleHandTexturePath,
            race?.FemaleHandTexturePath);
        var footTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleFootTexturePath,
            race?.FemaleFootTexturePath);
        var tailTexturePath = SelectGenderValue(
            isFemale,
            race?.MaleTailTexturePath,
            race?.FemaleTailTexturePath);
        var hair = ResolveHair(npcRecord.HairFormId);
        var eyeFormId = ResolveEffectiveEyesFormId(
            npcRecord.EyesFormId ?? race?.DefaultEyesFormId, race, headModelPath);
        var eyeTexturePath = ResolveEyeTexture(eyeFormId, race, false);
        var (hairColor, headPartIds) = ResolveDmpFallbacks(npcRecord);
        _index.Npcs.TryGetValue(npcRecord.FormId, out var esmNpc);
        var weaponResolutionNpc = BuildWeaponResolutionNpc(npcRecord, esmNpc, isFemale);
        var inventoryItems = npcRecord.Inventory.Count > 0
            ? npcRecord.Inventory
            : _inventoryResolver.ResolveInventoryItems(weaponResolutionNpc);
        var symmetricCoefficients = NpcFaceGenCoefficientMerger.Merge(
            npcRecord.FaceGenGeometrySymmetric,
            SelectGenderValue(
                isFemale,
                race?.MaleFaceGenSymmetric,
                race?.FemaleFaceGenSymmetric));
        var asymmetricCoefficients = NpcFaceGenCoefficientMerger.Merge(
            npcRecord.FaceGenGeometryAsymmetric,
            SelectGenderValue(
                isFemale,
                race?.MaleFaceGenAsymmetric,
                race?.FemaleFaceGenAsymmetric));
        var raceTextureCoefficients = SelectGenderValue(
            isFemale,
            race?.MaleFaceGenTexture,
            race?.FemaleFaceGenTexture);
        // In-game, an ESM NPC's face TEXTURE comes from the GECK prebake of the
        // AUTHORED coefficients (bLoadFaceGenHeadEGTFiles=0 â†’ FaceMods\<id>_0.dds);
        // the engine never re-bakes ESM NPCs from the live TESNPC arrays, and those
        // live arrays drift at runtime (per-NPC materialization/reseeding â€” see
        // docs/facegen_head_rendering_pipeline.md "runtime FGTS drift"). Baking from
        // the drifted live values produces face textures the game never displays
        // (displaced nose-corner shading, tinted lips, brow bands). Prefer authored
        // FGTS when the NPC exists in the ESM; keep live values for the player
        // (FormID 0x7), whose in-game texture IS runtime-baked from live state, and
        // for runtime-only actors with no authored record.
        var npcTextureCoefficients = npcRecord.FaceGenTextureSymmetric;
        if (npcRecord.FormId != PlayerBaseFormId &&
            esmNpc?.FaceGenTexture is { Length: > 0 } authoredTextureCoefficients)
        {
            npcTextureCoefficients = authoredTextureCoefficients;
        }

        var textureCoefficients = NpcFaceGenCoefficientMerger.Merge(
            npcTextureCoefficients,
            raceTextureCoefficients);
        // Runtime worn armor (from the dump's BipedAnim slots) replaces the base
        // record's inventory when the target and worn-state read are authoritative.
        // A known-empty list means the actor is naked; null means worn state was unavailable.
        // The weapon path below keeps using the base inventory regardless.
        List<InventoryItem>? authoritativeEquipmentSource = null;
        if (runtimeEquipmentSelection is
            { HasRuntimeTarget: true, WornArmorFormIds: { } wornArmorFormIds })
        {
            authoritativeEquipmentSource = wornArmorFormIds
                .Select(id => new InventoryItem(id, 1))
                .ToList();
        }

        var equipmentSource = authoritativeEquipmentSource ?? inventoryItems;
        var equipmentResolutionMode = authoritativeEquipmentSource != null
            ? NpcEquipmentResolver.ResolutionMode.AuthoritativeWorn
            : NpcEquipmentResolver.ResolutionMode.StaticDefault;
        var equippedItems = _equipmentResolver.Resolve(
            equipmentSource,
            isFemale,
            equipmentResolutionMode);
        var weaponVisual = _weaponResolver.Resolve(
            weaponResolutionNpc,
            inventoryItems,
            runtimeWeaponSelection,
            previewPlayerLevel);
        var handTexturePath = NpcAppearancePathDeriver.AsTexturePath(raceHandTexturePath) ??
                              NpcAppearancePathDeriver.DeriveHandTexturePath(
                                  bodyTexturePath,
                                  isFemale);
        var bodyEgtPaths = NpcAppearancePathDeriver.DeriveBodyEgtPaths(
            headModelPath,
            isFemale);
        if (handPath != null)
        {
            bodyEgtPaths = (bodyEgtPaths.BodyEgt, null, null);
        }

        var baseHeadNifPath = NpcAppearancePathDeriver.AsMeshPath(headModelPath);
        var tailNifPath = NpcAppearancePathDeriver.AsMeshPath(tailPath);

        // Fallout 3 and New Vegas: a dump actor with a plugin record uses its facemod like any other; the player and
        // runtime-only actors generate (FalloutFaceModPathResolver). Oblivion keeps its textures\faces path.
        FalloutFaceModResolution? faceMod = FalloutFaceModPathResolver.AppliesTo(_index.Game)
            ? FalloutFaceModPathResolver.ResolveForAppearance(
                _index,
                npcRecord.FormId,
                pluginName,
                isRuntimeOnly: esmNpc == null)
            : null;
        var authoredFaceGenMap0Path = faceMod is { } resolvedFaceMod
            ? (resolvedFaceMod.Outcome == FalloutFaceModOutcome.Authored ? resolvedFaceMod.Path : null)
            : npcRecord.FormId != PlayerBaseFormId && esmNpc != null
                ? NpcAppearancePathDeriver.BuildAuthoredFaceGenMap0Path(
                    _index.Game,
                    pluginName,
                    npcRecord.FormId)
                : null;

        var appearance = new NpcAppearance
        {
            Game = _index.Game,
            NpcFormId = npcRecord.FormId,
            EditorId = npcRecord.EditorId,
            FullName = npcRecord.FullName,
            IsFemale = isFemale,
            UsesOppositeGenderAnimations = usesOppositeGenderAnimations,
            BehaviorProjectPath = behaviorProject.Path,
            BehaviorProjectIssues = behaviorProject.Issues,
            BaseHeadNifPath = baseHeadNifPath,
            BaseHeadTriPath = NpcAppearancePathDeriver.DeriveHeadTriPath(baseHeadNifPath),
            HeadDiffuseOverride = headTexturePath,
            FaceGenNifPath = NpcAppearancePathDeriver.BuildFaceGenNifPath(
                pluginName,
                npcRecord.FormId),
            AuthoredFaceGenMap0Path = authoredFaceGenMap0Path,
            FaceGenMap0Outcome = faceMod,
            HairNifPath = NpcAppearancePathDeriver.AsMeshPath(hair?.ModelPath),
            HairTexturePath = NpcAppearancePathDeriver.AsTexturePath(hair?.TexturePath),
            LeftEyeNifPath = NpcAppearancePathDeriver.AsMeshPath(leftEyeModelPath),
            RightEyeNifPath = NpcAppearancePathDeriver.AsMeshPath(rightEyeModelPath),
            EyeTexturePath = NpcAppearancePathDeriver.AsTexturePath(eyeTexturePath),
            EarNifPath = NpcAppearancePathDeriver.AsMeshPath(earModelPath),
            EarTexturePath = NpcAppearancePathDeriver.AsTexturePath(earTexturePath),
            MouthNifPath = NpcAppearancePathDeriver.AsMeshPath(mouthModelPath),
            LowerTeethNifPath = NpcAppearancePathDeriver.AsMeshPath(lowerTeethModelPath),
            UpperTeethNifPath = NpcAppearancePathDeriver.AsMeshPath(upperTeethModelPath),
            TongueNifPath = NpcAppearancePathDeriver.AsMeshPath(tongueModelPath),
            MouthTexturePath = NpcAppearancePathDeriver.AsTexturePath(mouthTexturePath),
            LowerTeethTexturePath = NpcAppearancePathDeriver.AsTexturePath(lowerTeethTexturePath),
            UpperTeethTexturePath = NpcAppearancePathDeriver.AsTexturePath(upperTeethTexturePath),
            TongueTexturePath = NpcAppearancePathDeriver.AsTexturePath(tongueTexturePath),
            HeadPartNifPaths = _headPartPathResolver.Resolve(headPartIds),
            HairColor = hairColor,
            HairLength = npcRecord.HairLength,
            FaceGenSymmetricCoeffs = symmetricCoefficients,
            FaceGenAsymmetricCoeffs = asymmetricCoefficients,
            FaceGenTextureCoeffs = textureCoefficients,
            NpcFaceGenTextureCoeffs = npcTextureCoefficients,
            RaceFaceGenTextureCoeffs = raceTextureCoefficients,
            EquippedItems = equippedItems,
            WeaponVisual = weaponVisual,
            UpperBodyNifPath = NpcAppearancePathDeriver.AsMeshPath(upperBodyPath),
            LowerBodyNifPath = NpcAppearancePathDeriver.AsMeshPath(lowerBodyPath),
            HandNifPath = NpcAppearancePathDeriver.AsMeshPath(handPath),
            FootNifPath = NpcAppearancePathDeriver.AsMeshPath(footPath),
            TailNifPath = tailNifPath,
            LeftHandNifPath = NpcAppearancePathDeriver.AsMeshPath(leftHandPath),
            RightHandNifPath = NpcAppearancePathDeriver.AsMeshPath(rightHandPath),
            BodyTexturePath = NpcAppearancePathDeriver.AsTexturePath(bodyTexturePath),
            LowerBodyTexturePath = NpcAppearancePathDeriver.AsTexturePath(lowerBodyTexturePath),
            HandTexturePath = handTexturePath,
            FootTexturePath = NpcAppearancePathDeriver.AsTexturePath(footTexturePath),
            TailTexturePath = NpcAppearancePathDeriver.AsTexturePath(tailTexturePath),
            SkeletonNifPath = ResolveSkeletonNifPath(tailNifPath),
            BodyEgtPath = bodyEgtPaths.BodyEgt,
            LeftHandEgtPath = bodyEgtPaths.LeftHandEgt,
            RightHandEgtPath = bodyEgtPaths.RightHandEgt
        };
        appearance.AssetUses = NpcAssetUseFactory.Build(_index, appearance, pluginName, npcRecord.Race,
            npcRecord.HairFormId, eyeFormId, headPartIds, runtimeNpc: true);
        return appearance;
    }

    /// <summary>Selects an authored animation project without changing skeletal geometry or ordinary preparation failures.</summary>
    private (string? Path, IReadOnlyList<string> Issues) ResolveBehaviorProject(
        RaceScanEntry? race, bool isFemale, bool usesOppositeGenderAnimations)
    {
        if (_index.Game != BethesdaGame.Skyrim)
        {
            return (null, []);
        }
        if (race?.BehaviorProjectIssues is { Count: > 0 } issues)
        {
            return (null, issues);
        }
        // TESV Actor::PopulateGraphProjectsToLoad selects the animation side using ACBS bits 0 XOR 19.
        var femaleProject = isFemale ^ usesOppositeGenderAnimations;
        var project = femaleProject ? race?.FemaleBehaviorProjectPath : race?.MaleBehaviorProjectPath;
        if (string.IsNullOrWhiteSpace(project))
        {
            return (null, [$"Skyrim RACE has no authored {(femaleProject ? "female" : "male")} behavior project for this actor's animation flags."]);
        }
        var relativePath = project.Replace('/', '\\');
        if (relativePath.StartsWith('\\') || relativePath.Contains(':') ||
            relativePath.EndsWith('\\') || relativePath.Any(char.IsControl) ||
            relativePath.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0 ||
            relativePath.Split('\\').Any(segment => segment.Length == 0 || segment is "." or ".." ||
                segment.EndsWith('.') || segment.EndsWith(' ')))
        {
            return (null, ["Skyrim RACE behavior project must be a relative mesh path without rooted, traversal, empty or invalid components."]);
        }
        return (NpcAppearancePathDeriver.AsMeshPath(relativePath), []);
    }

    private string? ResolveSkeletonNifPath(string? tailNifPath, RaceScanEntry? race = null, bool isFemale = false)
    {
        if (_index.Game == BethesdaGame.Skyrim)
        {
            var authoredSkeleton = isFemale
                ? race?.FemaleSkeletonModelPath
                : race?.MaleSkeletonModelPath;
            return string.IsNullOrWhiteSpace(authoredSkeleton)
                ? null
                : NpcAppearancePathDeriver.AsMeshPath(authoredSkeleton);
        }

        // TES4 ships race tails as external NiSkin meshes bound to Bip01 Tail01..Tail08.
        // Those bones exist only in skeletonbeast.nif; the ordinary humanoid skeleton cannot
        // attach or deform an otherwise correctly resolved Argonian/Khajiit tail.
        return _index.Game == BethesdaGame.Oblivion && tailNifPath != null
            ? Tes4BeastSkeletonNifPath
            : HumanoidSkeletonNifPath;
    }

    private RaceScanEntry? ResolveRace(uint? raceFormId)
    {
        if (raceFormId.HasValue &&
            _index.Races.TryGetValue(raceFormId.Value, out var race))
        {
            return race;
        }

        return null;
    }

    private HairScanEntry? ResolveHair(uint? hairFormId)
    {
        if (hairFormId.HasValue &&
            _index.Hairs.TryGetValue(hairFormId.Value, out var hair))
        {
            return hair;
        }

        return null;
    }

    /// <summary>
    ///     For non-human races (e.g. ghouls), always prefer the race's default EYES record.
    ///     Many ghoul NPCs have a human-type EYES FormID in their NPC_ data, but at runtime
    ///     the game renders race-appropriate eyes. Without this override, ghoul NPCs would
    ///     get human iris textures applied to their eye meshes.
    /// </summary>
    private static uint? ResolveEffectiveEyesFormId(
        uint? npcEyesFormId,
        RaceScanEntry? race,
        string? headModelPath)
    {
        if (race?.DefaultEyesFormId != null &&
            headModelPath != null &&
            headModelPath.Contains("ghoul", StringComparison.OrdinalIgnoreCase))
        {
            return race.DefaultEyesFormId;
        }

        return npcEyesFormId;
    }

    /// <summary>
    ///     The ear texture when the RACE names no ear ICON: the head texture, except on Fallout 3 and New Vegas.
    ///     BSFaceGenManager::CreateFaceGenHead skips a face part whose ICON is empty, the ears included
    ///     (facegen_shader_binding_decompiled_pdb_xenon.txt:2271-2295), so those ears get no texture and are not
    ///     built. Every retail Fallout 3 and New Vegas race names an ear ICON.
    /// </summary>
    /// <param name="headTexturePath">The race head texture for the actor's sex.</param>
    /// <returns>The ear texture to use when the RACE names none.</returns>
    private string? EarTextureFallback(string? headTexturePath)
    {
        return _index.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas ? null : headTexturePath;
    }

    private string? ResolveEyeTexture(
        uint? eyesFormId,
        RaceScanEntry? race,
        bool useRaceDefault = true)
    {
        var effectiveEyesFormId = eyesFormId;
        if (!effectiveEyesFormId.HasValue && useRaceDefault)
        {
            effectiveEyesFormId = race?.DefaultEyesFormId;
        }

        if (effectiveEyesFormId.HasValue &&
            _index.Eyes.TryGetValue(effectiveEyesFormId.Value, out var eyesRecord))
        {
            return eyesRecord.TexturePath;
        }

        return null;
    }

    private (uint? HairColor, List<uint>? HeadPartIds) ResolveDmpFallbacks(
        NpcRecord npcRecord)
    {
        var hairColor = npcRecord.HairColor;
        var headPartIds = npcRecord.HeadPartFormIds;

        if ((hairColor != null && headPartIds != null) ||
            !_index.Npcs.TryGetValue(npcRecord.FormId, out var esmEntry))
        {
            return (hairColor, headPartIds);
        }

        hairColor ??= esmEntry.HairColor;
        headPartIds ??= esmEntry.HeadPartFormIds;
        return (hairColor, headPartIds);
    }

    private static NpcScanEntry BuildWeaponResolutionNpc(
        NpcRecord npcRecord,
        NpcScanEntry? esmNpc,
        bool isFemale)
    {
        return new NpcScanEntry
        {
            EditorId = esmNpc?.EditorId ?? npcRecord.EditorId,
            FullName = esmNpc?.FullName ?? npcRecord.FullName,
            RaceFormId = esmNpc?.RaceFormId ?? npcRecord.Race,
            IsFemale = isFemale,
            SpecialStats = npcRecord.SpecialStats ?? esmNpc?.SpecialStats,
            Skills = npcRecord.Skills ?? esmNpc?.Skills,
            PackageFormIds = npcRecord.Packages.Count > 0
                ? npcRecord.Packages
                : esmNpc?.PackageFormIds,
            InventoryItems = esmNpc?.InventoryItems,
            TemplateFormId = esmNpc?.TemplateFormId,
            TemplateFlags = esmNpc?.TemplateFlags ?? 0
        };
    }

    private static T? SelectGenderValue<T>(
        bool isFemale,
        T? maleValue,
        T? femaleValue)
    {
        return isFemale ? femaleValue : maleValue;
    }
}
