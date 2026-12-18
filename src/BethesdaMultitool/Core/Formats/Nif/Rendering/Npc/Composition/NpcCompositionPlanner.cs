using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     Builds an <see cref="NpcCompositionPlan" /> from a resolved appearance and options, resolving head parts, body
///     meshes, skeleton, and weapon.
/// </summary>
internal static class NpcCompositionPlanner
{
    // TES4 BMDT bit 15 is the tail slot. Armor that explicitly occupies it replaces the race tail.
    internal const uint Tes4TailSlot = 0x8000u;

    private static readonly Logger Log = Logger.Instance;

    internal static NpcCompositionPlan CreatePlan(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches caches,
        NpcCompositionOptions options)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(meshArchives);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(caches);
        ArgumentNullException.ThrowIfNull(options);

        var skeleton = options.HeadOnly
            ? null
            : BuildSkeletonComposition(npc, meshArchives, caches, options);

        var coveredSlots = ResolveCoveredSlots(npc, options);

        var bodyTextures = NpcBodyTextureSet.FromAppearance(npc);
        if (!options.HeadOnly &&
            npc.Game != BethesdaGame.Skyrim &&
            options.ApplyEgt &&
            npc.FaceGenTextureCoeffs != null)
        {
            FaceGenTextureMorpher.DebugLabel = NpcTextureHelpers.BuildNpcRenderName(npc);
            if (npc.Game == BethesdaGame.Oblivion)
            {
                bodyTextures = OblivionNpcBodyTextureComposer.Compose(
                    npc, meshArchives, textureResolver, caches.EgtFiles);
            }
            else
            {
                var effectiveBodyTex = bodyTextures.UpperBody;
                var effectiveHandTex = bodyTextures.Hands;
                ApplyBodyEgtMorphs(
                    npc,
                    meshArchives,
                    textureResolver,
                    caches.EgtFiles,
                    ref effectiveBodyTex,
                    ref effectiveHandTex);
                bodyTextures = bodyTextures with { UpperBody = effectiveBodyTex, Hands = effectiveHandTex };
            }
        }

        var attachmentBoneTransforms = skeleton?.BodySkinningBones;
        var bonelessAttachmentTransform = skeleton != null
            ? NpcRenderHelpers.BuildBonelessHeadAttachmentTransform(
                skeleton.BodySkinningBones,
                skeleton.PoseDeltas)
            : null;

        if (options.HeadOnly &&
            npc.BaseHeadNifPath != null)
        {
            var headRaw = NpcMeshHelpers.LoadNifRawFromBsa(npc.BaseHeadNifPath, meshArchives);
            if (headRaw != null)
            {
                attachmentBoneTransforms = NifGeometryExtractor.ExtractNamedBoneTransforms(
                    headRaw.Value.Data,
                    headRaw.Value.Info);
            }

            bonelessAttachmentTransform ??=
                NpcRenderHelpers.BuildBonelessHeadAttachmentTransform(attachmentBoneTransforms, null);
        }

        IReadOnlyList<EquippedItem> bodyEquipment = ResolveBodyEquipment(npc, options);
        IReadOnlyList<string> wornEffects = [];
        BethesdaGhostLook? ghostLook = null;
        if (!options.HeadOnly)
        {
            (var clothes, wornEffects, ghostLook) = SkyrimAbilityEffects.Start(npc, meshArchives, caches, bodyEquipment);
            bodyEquipment = options.IncludeEquipment ? clothes : bodyEquipment;
        }

        var headPlan = BuildHeadPlan(
            npc,
            meshArchives,
            textureResolver,
            caches,
            options,
            attachmentBoneTransforms,
            bonelessAttachmentTransform);

        var weapon = BuildWeaponPlan(npc, meshArchives, skeleton, options);
        LogWeaponPreviewProvenance(npc, skeleton);

        return new NpcCompositionPlan
        {
            Appearance = npc,
            Options = options,
            Skeleton = skeleton,
            Head = headPlan,
            BodyParts = BuildBodyParts(npc, options, coveredSlots, bodyTextures),
            BodyEquipment = bodyEquipment,
            WornEffects = wornEffects,
            GhostLook = ghostLook,
            CoveredSlots = coveredSlots,
            EffectiveBodyTexturePath = bodyTextures.UpperBody,
            EffectiveHandTexturePath = bodyTextures.Hands,
            EffectiveLowerBodyTexturePath = bodyTextures.LowerBody,
            EffectiveFootTexturePath = bodyTextures.Feet,
            EffectiveTailTexturePath = bodyTextures.Tail,
            Weapon = weapon
        };
    }

    internal static NpcSkeletonComposition? BuildSkeletonComposition(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NpcCompositionCaches caches,
        NpcCompositionOptions options)
    {
        if (npc.SkeletonNifPath == null)
        {
            return null;
        }

        var bodyPoseKfPath = ResolveBodyPoseKfPath(npc, options);
        var cacheKey = BuildSkeletonCacheKey(npc.SkeletonNifPath, options, bodyPoseKfPath);
        if (!caches.SkeletonPlans.TryGetValue(cacheKey, out var cached))
        {
            using var reads = meshArchives.Selection.CaptureReads();
            cached = LoadSkeletonPlan(
                npc.SkeletonNifPath,
                meshArchives,
                options.BindPose || npc.Game == BethesdaGame.Skyrim,
                bodyPoseKfPath);
            if (cached is not null) cached = cached with { SourceReads = reads.Receipts };
            caches.SkeletonPlans[cacheKey] = cached;
        }
        else if (cached is not null)
        {
            // The deferred idle scene reuses these bones. Its catalog must validate the same physical skeleton.
            meshArchives.Selection.ObserveCached(cached.SourceReads);
        }

        if (cached == null)
        {
            return null;
        }

        var bodyBones = cached.BodySkinningBones;
        var weaponBones = bodyBones;
        if (ShouldUseHandToHandEquippedArmPose(npc, options))
        {
            var h2hBones = NpcSkeletonLoader.BuildHandToHandEquippedArmBones(
                cached.SkeletonNifPath,
                meshArchives,
                bodyBones,
                npc.WeaponVisual);
            // Use h2h arm bones for ALL consumers (body, outfit, addon, weapon)
            // so the sleeve, arm, and weapon share the same equipped arm pose.
            bodyBones = h2hBones;
            weaponBones = h2hBones;
        }

        return new NpcSkeletonComposition
        {
            SkeletonNifPath = cached.SkeletonNifPath,
            BodySkinningBones = bodyBones,
            WeaponAttachmentBones = weaponBones,
            PoseDeltas = cached.PoseDeltas,
            AnimationOverrides = cached.AnimationOverrides,
            BodyPoseKfPath = cached.BodyPoseKfPath,
            IdlePose = cached.IdlePose
        };
    }

    private static NpcCompositionCaches.CachedNpcSkeletonPlan? LoadSkeletonPlan(
        string skeletonNifPath,
        MeshArchiveSet meshArchives,
        bool bindPose,
        string? bodyPoseKfPath)
    {
        var skelRaw = NpcMeshHelpers.LoadNifRawFromBsa(skeletonNifPath, meshArchives);
        if (skelRaw == null)
        {
            Log.Warn("Failed to load skeleton for composition planning: {0}", skeletonNifPath);
            return null;
        }

        var idleLoad = bindPose
            ? default
            : NpcSkeletonLoader.LoadIdleAnimationOverridesWithSource(
                skeletonNifPath,
                meshArchives,
                skelRaw,
                bodyPoseKfPath);
        var animationOverrides = idleLoad.Overrides;

        var bodyBones = NifGeometryExtractor.ExtractNamedBoneTransforms(
            skelRaw.Value.Data,
            skelRaw.Value.Info,
            animationOverrides);
        var bindPoseBones = NifGeometryExtractor.ExtractNamedBoneTransforms(
            skelRaw.Value.Data,
            skelRaw.Value.Info);
        var poseDeltas = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, posedWorld) in bodyBones)
        {
            if (!bindPoseBones.TryGetValue(name, out var bindWorld) ||
                !Matrix4x4.Invert(bindWorld, out var inverseBind))
            {
                continue;
            }

            poseDeltas[name] = inverseBind * posedWorld;
        }

        return new NpcCompositionCaches.CachedNpcSkeletonPlan(
            skeletonNifPath,
            bodyBones,
            poseDeltas,
            animationOverrides,
            bodyPoseKfPath,
            idleLoad.Pose);
    }

    private static NpcHeadCompositionPlan BuildHeadPlan(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches caches,
        NpcCompositionOptions options,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform)
    {
        if (npc.Game == BethesdaGame.Skyrim)
        {
            // The original FaceGen file is already shaped and textured. Applying the FO3 EGM/EGT
            // route or re-emitting its HDPT base meshes would deform or duplicate that content.
            return new NpcHeadCompositionPlan
            {
                BaseHeadNifPath = npc.BaseHeadNifPath,
                FaceGenNifPath = npc.FaceGenNifPath,
                HeadPartNifPaths = npc.HeadPartNifPaths ?? []
            };
        }

        float[]? headPreSkinMorphDeltas = null;
        if (options.ApplyEgm &&
            npc.BaseHeadNifPath != null &&
            (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
        {
            var egmPath = Path.ChangeExtension(npc.BaseHeadNifPath, ".egm");
            var egm = NpcMeshHelpers.LoadAndCacheEgm(egmPath, meshArchives, caches.EgmFiles);
            if (egm != null)
            {
                headPreSkinMorphDeltas = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(
                    egm,
                    npc.FaceGenSymmetricCoeffs,
                    npc.FaceGenAsymmetricCoeffs,
                    egm.VertexCount);
            }
        }

        var baseHeadTexturePath = npc.HeadDiffuseOverride != null
            ? "textures\\" + npc.HeadDiffuseOverride
            : null;
        var effectiveHeadTexturePath = baseHeadTexturePath;
        if (options.ApplyEgt)
        {
            FaceGenTextureMorpher.DebugLabel = NpcTextureHelpers.BuildNpcRenderName(npc);
            FaceGenTextureMorpher.ExportDebugAppearanceCoefficients(npc);
        }

        string? generatedEgtPath = null;

        EgtDocument? LoadGeneratedEgt()
        {
            if (npc.BaseHeadNifPath == null)
            {
                return null;
            }

            generatedEgtPath = Path.ChangeExtension(npc.BaseHeadNifPath, ".egt");
            return NpcMeshHelpers.LoadAndCacheEgt(generatedEgtPath, meshArchives, caches.EgtFiles);
        }

        var headTexture = NpcHeadTextureComposer.Resolve(
            npc,
            textureResolver,
            effectiveHeadTexturePath,
            options.ApplyEgt,
            LoadGeneratedEgt, npc.BaseHeadNifPath is null ? null : Path.ChangeExtension(npc.BaseHeadNifPath, ".egt"));
        effectiveHeadTexturePath = headTexture.EffectiveTexturePath;
        var sourcePath = headTexture.Source switch
        {
            NpcHeadTextureSource.AuthoredMap0 => npc.AuthoredFaceGenMap0Path,
            NpcHeadTextureSource.GeneratedEgt => generatedEgtPath,
            NpcHeadTextureSource.GeneratedEgtFaceModMissing => generatedEgtPath,
            _ => baseHeadTexturePath
        };
        Log.Info(
            "NPC head texture selected formId=0x{0:X8} source={1} sourcePath={2} effectivePath={3} " +
            "map1Source={4} map1EffectivePath={5}",
            npc.NpcFormId,
            headTexture.Source,
            sourcePath ?? "(none)",
            effectiveHeadTexturePath ?? "(none)",
            headTexture.FaceGenMap1Source,
            headTexture.FaceGenMap1EffectivePath ?? "(none)");
        // The composer's lookup, probed by its own load of the facemod, wins over the record-side candidate, so a
        // missing file logs MissingFile beside the GeneratedEgtFaceModMissing head source.
        if ((headTexture.FaceGenMap0Outcome ?? npc.FaceGenMap0Outcome) is { } faceMod)
        {
            Log.Info(
                "NPC facemod lookup formId=0x{0:X8} outcome={1} path={2} reason={3}",
                npc.NpcFormId,
                faceMod.Outcome,
                faceMod.Path ?? "(none)",
                faceMod.Reason);
        }

        var effectiveEarTexturePath = npc.EarTexturePath;
        // Oblivion bakes the ear EGT and its default Map1; Fallout 3 and New Vegas bake the default Map1 tile only.
        if ((npc.Game == BethesdaGame.Oblivion || FaceGenDetailMapResolver.AppliesTo(npc.Game)) &&
            npc.EarNifPath != null &&
            npc.EarTexturePath != null)
        {
            var earEgtPath = Path.ChangeExtension(npc.EarNifPath, ".egt");

            EgtDocument? LoadEarEgt()
            {
                return NpcMeshHelpers.LoadAndCacheEgt(earEgtPath, meshArchives, caches.EgtFiles);
            }

            var earTexture = NpcEarTextureComposer.Resolve(
                npc,
                textureResolver,
                npc.EarTexturePath,
                options.ApplyEgt,
                LoadEarEgt, earEgtPath);
            effectiveEarTexturePath = earTexture.EffectiveTexturePath;
            Log.Info(
                "NPC ear texture selected formId=0x{0:X8} source={1} sourcePath={2} effectivePath={3} " +
                "map1Source={4} map1EffectivePath={5}",
                npc.NpcFormId,
                earTexture.Source,
                earTexture.Source == NpcHeadTextureSource.GeneratedEgt ? earEgtPath : npc.EarTexturePath,
                effectiveEarTexturePath ?? "(none)",
                earTexture.FaceGenMap1Source,
                earTexture.FaceGenMap1EffectivePath ?? "(none)");
        }

        var raceFacePartPaths = new[]
            {
                npc.EarNifPath,
                npc.MouthNifPath,
                npc.LowerTeethNifPath,
                npc.UpperTeethNifPath,
                npc.TongueNifPath
            }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Cast<string>()
            .ToArray();
        var eyeNifPaths = new[] { npc.LeftEyeNifPath, npc.RightEyeNifPath }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Cast<string>()
            .ToArray();
        var headEquipment = options.IncludeEquipment && npc.EquippedItems != null
            ? npc.EquippedItems
                .Where(item => NpcTextureHelpers.IsHeadEquipment(item.BipedFlags))
                .ToArray()
            : Array.Empty<EquippedItem>();

        return new NpcHeadCompositionPlan
        {
            BaseHeadNifPath = npc.BaseHeadNifPath,
            FaceGenNifPath = npc.FaceGenNifPath,
            HeadPreSkinMorphDeltas = headPreSkinMorphDeltas,
            HeadPreSkinMorphTarget = npc.BaseHeadNifPath is { } headPath
                ? NpcHeadMorphTargetLoader.Load(headPath, npc.BaseHeadTriPath, headPreSkinMorphDeltas, meshArchives)
                : null,
            EffectiveHeadTexturePath = effectiveHeadTexturePath,
            EffectiveHeadTextureSource = headTexture.Source,
            AuthoredSkinAlbedo = headTexture.AuthoredAlbedo,
            EffectiveEarTexturePath = effectiveEarTexturePath,
            HairFilter = options.IncludeEquipment && NpcTextureHelpers.HasHatEquipment(npc.EquippedItems)
                ? "Hat"
                : null,
            AttachmentBoneTransforms = attachmentBoneTransforms,
            BonelessAttachmentTransform = bonelessAttachmentTransform,
            RaceFacePartPaths = raceFacePartPaths,
            HairNifPath = npc.HairNifPath,
            HeadPartNifPaths = npc.HeadPartNifPaths ?? [],
            EyeNifPaths = eyeNifPaths,
            HeadEquipment = headEquipment
        };
    }

    internal static IReadOnlyList<NpcBodyMeshPlan> BuildBodyParts(
        NpcAppearance npc,
        NpcCompositionOptions options,
        uint coveredSlots,
        string? effectiveBodyTex,
        string? effectiveHandTex)
    {
        return BuildBodyParts(npc, options, coveredSlots,
            NpcBodyTextureSet.FromAppearance(npc) with { UpperBody = effectiveBodyTex, Hands = effectiveHandTex });
    }

    internal static IReadOnlyList<NpcBodyMeshPlan> BuildBodyParts(
        NpcAppearance npc,
        NpcCompositionOptions options,
        uint coveredSlots,
        NpcBodyTextureSet textures)
    {
        if (options.HeadOnly)
        {
            return Array.Empty<NpcBodyMeshPlan>();
        }

        if (npc.Game == BethesdaGame.Skyrim)
        {
            // Keep the actual source for each skin armature. Clothing hides individual
            // BSDismember partitions through the occupied model table, not whole ARMA masks.
            return npc.SkinParts
                .Select(part => new NpcBodyMeshPlan { MeshPath = part.MeshPath, SkyrimSource = part, RenderOrder = 0 })
                .ToArray();
        }

        var parts = new List<NpcBodyMeshPlan>(7);
        if ((coveredSlots & 0x04) == 0 &&
            npc.UpperBodyNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.UpperBodyNifPath,
                TextureOverride = textures.UpperBody,
                RenderOrder = 0
            });
        }

        // TES4/Oblivion authors the lower body, both hands, and both feet as three
        // combined meshes. Their BMDT slots are 0x08, 0x10, and 0x20 respectively;
        // keeping them distinct from the later left/right-hand fields prevents
        // hand.nif from being emitted twice.
        if ((coveredSlots & 0x08) == 0 &&
            npc.LowerBodyNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.LowerBodyNifPath,
                TextureOverride = textures.LowerBody,
                RenderOrder = 0
            });
        }

        if ((coveredSlots & 0x10) == 0 &&
            npc.HandNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.HandNifPath,
                TextureOverride = textures.Hands,
                RenderOrder = 0
            });
        }

        if ((coveredSlots & 0x20) == 0 &&
            npc.FootNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.FootNifPath,
                TextureOverride = textures.Feet,
                RenderOrder = 0
            });
        }

        if ((coveredSlots & 0x08) == 0 &&
            npc.LeftHandNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.LeftHandNifPath,
                TextureOverride = textures.Hands,
                RenderOrder = 0
            });
        }

        if ((coveredSlots & 0x10) == 0 &&
            npc.RightHandNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.RightHandNifPath,
                TextureOverride = textures.Hands,
                RenderOrder = 0
            });
        }

        if ((coveredSlots & Tes4TailSlot) == 0 &&
            npc.TailNifPath != null)
        {
            parts.Add(new NpcBodyMeshPlan
            {
                MeshPath = npc.TailNifPath,
                TextureOverride = textures.Tail,
                RenderOrder = 0
            });
        }

        return parts;
    }

    private static EquippedItem[] ResolveBodyEquipment(
        NpcAppearance npc,
        NpcCompositionOptions options)
    {
        if (!options.IncludeEquipment || npc.EquippedItems == null)
        {
            return Array.Empty<EquippedItem>();
        }

        if (npc.Game == BethesdaGame.Skyrim)
        {
            // All authored Skyrim armatures are handled as skinned parts, including helmets.
            // FO3's head-slot mask and Bip01 attachment heuristics are not Skyrim bindings.
            return npc.EquippedItems.ToArray();
        }

        var suppressedEquipmentSlots = 0u;
        if (options.IncludeWeapon &&
            npc.WeaponVisual is
            {
                IsVisible: true,
                AttachmentMode: WeaponAttachmentMode.EquippedHandMounted,
                AddonMeshes: { Count: > 0 }
            })
        {
            foreach (var addon in npc.WeaponVisual.AddonMeshes)
            {
                suppressedEquipmentSlots |= addon.BipedFlags;
            }
        }

        return npc.EquippedItems
            .Where(item =>
                !NpcTextureHelpers.IsHeadEquipment(item.BipedFlags) &&
                (item.BipedFlags & suppressedEquipmentSlots) == 0)
            .ToArray();
    }

    private static uint ResolveCoveredSlots(
        NpcAppearance npc,
        NpcCompositionOptions options)
    {
        var coveredSlots = 0u;
        if (options.IncludeEquipment && npc.EquippedItems != null)
        {
            foreach (var item in npc.EquippedItems)
            {
                coveredSlots |= item.BipedFlags;
            }
        }

        if (options.IncludeWeapon &&
            npc.WeaponVisual?.AddonMeshes is { Count: > 0 })
        {
            foreach (var addon in npc.WeaponVisual.AddonMeshes)
            {
                coveredSlots |= addon.BipedFlags;
            }
        }

        return coveredSlots;
    }

    private static void ApplyBodyEgtMorphs(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgtRenderSource> egtCache,
        ref string? effectiveBodyTex,
        ref string? effectiveHandTex)
    {
        var recipe = FaceGenEngineTextureRecipe.For(npc.Game);
        if (npc.BodyEgtPath != null && npc.BodyTexturePath != null)
        {
            var key = NpcMeshHelpers.ApplyBodyEgtMorph(
                npc.BodyEgtPath,
                npc.BodyTexturePath,
                npc.FaceGenTextureCoeffs!,
                recipe,
                npc.NpcFormId,
                "upperbody",
                npc.RenderVariantLabel,
                meshArchives,
                textureResolver,
                egtCache);
            if (key != null)
            {
                effectiveBodyTex = key;
            }
        }

        if (npc.LeftHandEgtPath != null && npc.HandTexturePath != null)
        {
            var key = NpcMeshHelpers.ApplyBodyEgtMorph(
                npc.LeftHandEgtPath,
                npc.HandTexturePath,
                npc.FaceGenTextureCoeffs!,
                recipe,
                npc.NpcFormId,
                "lefthand",
                npc.RenderVariantLabel,
                meshArchives,
                textureResolver,
                egtCache);
            if (key != null)
            {
                effectiveHandTex = key;
            }
        }

        if (npc.RightHandEgtPath != null && npc.HandTexturePath != null)
        {
            _ = NpcMeshHelpers.ApplyBodyEgtMorph(
                npc.RightHandEgtPath,
                npc.HandTexturePath,
                npc.FaceGenTextureCoeffs!,
                recipe,
                npc.NpcFormId,
                "righthand",
                npc.RenderVariantLabel,
                meshArchives,
                textureResolver,
                egtCache);
        }
    }

    internal static NpcWeaponCompositionPlan? BuildWeaponPlan(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NpcSkeletonComposition? skeleton,
        NpcCompositionOptions options)
    {
        if ((npc.Game == BethesdaGame.Skyrim && options.HeadOnly) || !options.IncludeWeapon ||
            npc.WeaponVisual?.IsVisible != true)
        {
            return null;
        }

        var weaponVisual = npc.WeaponVisual;
        if (npc.Game == BethesdaGame.Skyrim)
        {
            return OriginalSkyrimWeaponAttachment.CreatePlan(weaponVisual, skeleton);
        }

        if (OblivionSheathedWeaponAttachment.AppliesTo(npc.Game))
        {
            // The weapon sheathed at its model's Prn node, as the game's standing actor shows it; no holster KF.
            return skeleton?.WeaponAttachmentBones is { } oblivionBones && weaponVisual.MeshPath != null
                ? OblivionSheathedWeaponAttachment.CreatePlan(weaponVisual, oblivionBones, meshArchives)
                : new NpcWeaponCompositionPlan { WeaponVisual = weaponVisual, IsOblivionSheathed = true };
        }

        var plan = new NpcWeaponCompositionPlan
        {
            WeaponVisual = weaponVisual,
            UseSkinnedMainWeaponWhenPossible =
                weaponVisual.AttachmentMode == WeaponAttachmentMode.EquippedHandMounted,
            AddonMeshes = weaponVisual.AddonMeshes ?? []
        };

        if (skeleton?.WeaponAttachmentBones == null ||
            weaponVisual.MeshPath == null)
        {
            return plan;
        }

        Matrix4x4? mainAttachmentTransform;
        string? attachmentNodeName;
        string? attachmentSourceLabel;
        string? omitReason = null;
        string? followBoneName = null;
        NpcWeaponAttachmentResolver.WeaponHolsterPose? holsterPose = null;

        switch (weaponVisual.AttachmentMode)
        {
            case WeaponAttachmentMode.EquippedHandMounted:
                if (!NpcWeaponAttachmentResolver.TryResolveEquippedWeaponAttachmentTransform(
                        weaponVisual,
                        skeleton.WeaponAttachmentBones,
                        skeleton.SkeletonNifPath,
                        meshArchives,
                        out var equippedNodeName,
                        out var equippedFollowBoneName,
                        out var equippedTransform,
                        out omitReason))
                {
                    return new NpcWeaponCompositionPlan
                    {
                        WeaponVisual = weaponVisual,
                        UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
                        AddonMeshes = plan.AddonMeshes,
                        AttachmentOmitReason = omitReason
                    };
                }

                mainAttachmentTransform = equippedTransform;
                attachmentNodeName = equippedNodeName;
                // The node name can be a description ("Weapon via Bip01 R ForeTwist"); the idle follows the real bone.
                followBoneName = equippedFollowBoneName;
                attachmentSourceLabel = " (equipped hand mount)";
                break;

            case WeaponAttachmentMode.HolsterPose:
                if (string.IsNullOrWhiteSpace(weaponVisual.HolsterProfileKey))
                {
                    return new NpcWeaponCompositionPlan
                    {
                        WeaponVisual = weaponVisual,
                        UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
                        AddonMeshes = plan.AddonMeshes,
                        AttachmentOmitReason = "missing holster profile"
                    };
                }

                if (!NpcWeaponAttachmentResolver.TryResolveWeaponAttachmentNode(
                        weaponVisual,
                        out var resolvedAttachmentNodeName,
                        out omitReason))
                {
                    return new NpcWeaponCompositionPlan
                    {
                        WeaponVisual = weaponVisual,
                        UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
                        AddonMeshes = plan.AddonMeshes,
                        AttachmentOmitReason = omitReason
                    };
                }

                var usePowerArmorHolster = NpcWeaponAttachmentResolver.HasPowerArmorTorso(npc.EquippedItems);
                holsterPose = NpcWeaponAttachmentResolver.LoadWeaponHolsterPose(
                    skeleton.SkeletonNifPath,
                    meshArchives,
                    weaponVisual.HolsterProfileKey!,
                    usePowerArmorHolster,
                    weaponVisual.AttachmentPoseKfPath);
                mainAttachmentTransform = holsterPose != null
                    ? NpcWeaponAttachmentResolver.ResolveWeaponHolsterAttachmentTransform(
                        holsterPose,
                        resolvedAttachmentNodeName)
                    : null;
                attachmentNodeName = resolvedAttachmentNodeName;
                attachmentSourceLabel = usePowerArmorHolster
                    ? " (power armor holster KF)"
                    : " (holster KF)";
                if (weaponVisual.AttachmentPoseKfPath is { } posePath)
                {
                    attachmentSourceLabel = $" (game-native attachment KF '{posePath}')";
                }

                if (!mainAttachmentTransform.HasValue)
                {
                    return new NpcWeaponCompositionPlan
                    {
                        WeaponVisual = weaponVisual,
                        AttachmentNodeName = attachmentNodeName,
                        AttachmentSourceLabel = attachmentSourceLabel,
                        HolsterPose = holsterPose,
                        UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
                        AddonMeshes = plan.AddonMeshes,
                        AttachmentOmitReason = holsterPose == null
                            ? "missing holster pose"
                            : $"no attachment node '{attachmentNodeName}' in holster pose"
                    };
                }

                break;

            default:
                return new NpcWeaponCompositionPlan
                {
                    WeaponVisual = weaponVisual,
                    UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
                    AddonMeshes = plan.AddonMeshes,
                    AttachmentOmitReason = $"unsupported attachment mode {weaponVisual.AttachmentMode}"
                };
        }

        var weaponRaw = NpcMeshHelpers.LoadNifRawFromBsa(weaponVisual.MeshPath, meshArchives);
        if (weaponRaw == null)
        {
            return new NpcWeaponCompositionPlan
            {
                WeaponVisual = weaponVisual,
                MainAttachmentTransform = mainAttachmentTransform,
                AttachmentNodeName = attachmentNodeName,
                AttachmentSourceLabel = attachmentSourceLabel,
                HolsterPose = holsterPose,
                UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
                AddonMeshes = plan.AddonMeshes,
                AttachmentOmitReason = $"failed to load weapon '{weaponVisual.MeshPath}'"
            };
        }

        HashSet<int>? mainWeaponExcludedShapes = null;
        List<NifSceneGraphWalker.ParentBoneShapeGroup> holsterAttachmentGroups = [];
        if (weaponVisual.AttachmentMode == WeaponAttachmentMode.HolsterPose)
        {
            var visAnalysis = NifSceneGraphWalker.AnalyzeVisControllers(
                weaponRaw.Value.Data,
                weaponRaw.Value.Info);
            holsterAttachmentGroups = visAnalysis.ParentBoneGroups;
            if (visAnalysis.VisControlledShapeIndices.Count > 0 || holsterAttachmentGroups.Count > 0)
            {
                mainWeaponExcludedShapes = new HashSet<int>(visAnalysis.VisControlledShapeIndices);
                foreach (var group in holsterAttachmentGroups)
                {
                    mainWeaponExcludedShapes.UnionWith(group.ShapeIndices);
                }
            }
        }

        Dictionary<string, NifAnimationParser.AnimPoseOverride>? holsterModelPoseOverrides = null;
        var renderOnlyExplicitHolsterAttachmentGroups =
            weaponVisual.AttachmentMode == WeaponAttachmentMode.HolsterPose &&
            holsterAttachmentGroups.Count > 0;
        if (renderOnlyExplicitHolsterAttachmentGroups)
        {
            holsterModelPoseOverrides = NifNodeControllerPoseReader.Parse(
                weaponRaw.Value.Data,
                weaponRaw.Value.Info,
                true);
        }

        return new NpcWeaponCompositionPlan
        {
            WeaponVisual = weaponVisual,
            MainAttachmentTransform = mainAttachmentTransform,
            AttachmentNodeName = attachmentNodeName,
            AttachmentSourceLabel = attachmentSourceLabel,
            HolsterPose = holsterPose,
            MainWeaponExcludedShapes = mainWeaponExcludedShapes,
            HolsterAttachmentGroups = holsterAttachmentGroups,
            HolsterModelPoseOverrides = holsterModelPoseOverrides,
            RenderOnlyExplicitHolsterAttachmentGroups = renderOnlyExplicitHolsterAttachmentGroups,
            UseSkinnedMainWeaponWhenPossible = plan.UseSkinnedMainWeaponWhenPossible,
            AddonMeshes = plan.AddonMeshes,
            FollowBoneName = followBoneName
        };
    }

    private static bool ShouldUseHandToHandEquippedArmPose(
        NpcAppearance npc,
        NpcCompositionOptions options)
    {
        return !options.BindPose &&
               options.AnimOverride == null &&
               npc.WeaponVisual?.IsVisible == true &&
               npc.WeaponVisual.AttachmentMode == WeaponAttachmentMode.EquippedHandMounted &&
               npc.WeaponVisual.WeaponType == WeaponType.HandToHandMelee;
    }

    /// <summary>
    ///     The KF the body is posed with: null (the skeleton folder's base idle) unless the caller asked for another
    ///     animation; a bind pose has none. No weapon chooses the body's idle: an Oblivion actor that is not in combat
    ///     stands with its weapon sheathed and plays the plain idle (Oblivion.exe 005E5690 adds a weapon prefix only
    ///     while the weapon is drawn or wanted drawn); Fallout 3 and New Vegas pose the body with mtidle.kf.
    /// </summary>
    internal static string? ResolveBodyPoseKfPath(
        NpcAppearance npc,
        NpcCompositionOptions options)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(options);
        if (options.BindPose)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(options.AnimOverride) ? null : options.AnimOverride;
    }

    private static string BuildSkeletonCacheKey(
        string skeletonNifPath,
        NpcCompositionOptions options,
        string? bodyPoseKfPath)
    {
        return $"{skeletonNifPath}|bind:{options.BindPose}|anim:{bodyPoseKfPath ?? string.Empty}";
    }

    private static void LogWeaponPreviewProvenance(
        NpcAppearance npc,
        NpcSkeletonComposition? skeleton)
    {
        var weapon = npc.WeaponVisual;
        if (weapon == null ||
            (weapon.LeveledListTrace == null && string.IsNullOrWhiteSpace(weapon.AttachmentPoseKfPath)))
        {
            return;
        }

        var trace = weapon.LeveledListTrace;
        Log.Debug(
            "NPC 0x{0:X8} weapon preview: source={1}, visible={2}, weapon={3}, LVLI={4}, previewLevel={5}, selectedTier={6}, LVLF={7}, bodyKF={8}, attachmentKF={9}",
            npc.NpcFormId,
            weapon.SourceKind,
            weapon.IsVisible,
            weapon.WeaponFormId.HasValue ? $"0x{weapon.WeaponFormId.Value:X8}" : "(none)",
            trace != null ? $"0x{trace.ListFormId:X8}" : "(direct)",
            trace?.PreviewPlayerLevel?.ToString() ?? "(required)",
            trace?.SelectedEntryLevel?.ToString() ?? "(none)",
            trace != null ? $"0x{trace.Flags:X2}" : "(n/a)",
            skeleton?.BodyPoseKfPath ?? (skeleton == null ? "(none)" : "(default idle)"),
            weapon.AttachmentPoseKfPath ?? "(none)");
    }
}
