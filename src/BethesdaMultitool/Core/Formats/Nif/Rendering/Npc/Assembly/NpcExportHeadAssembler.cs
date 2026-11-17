using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Head, hair, eyes, and face part assembly methods for NPC export scene construction.
/// </summary>
internal static class NpcExportHeadAssembler
{
    internal static void AddHeadContent(
        GlbScene scene,
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches compositionCaches,
        Dictionary<string, int>? nodeIndicesByBoneName,
        ActorSpeechSceneCapture? speechCapture = null,
        SkyrimActorSourceProfile sourceProfile = SkyrimActorSourceProfile.OriginalSkyrim)
    {
        var npc = plan.Appearance;
        var headPlan = plan.Head;
        if (npc.Game == BethesdaGame.Skyrim)
        {
            if (!plan.Options.IncludeHair)
            {
                throw new NotSupportedException("Skyrim baked FaceGen parts cannot be filtered without an exact HDPT-to-shape binding.");
            }

            if (nodeIndicesByBoneName is null || headPlan.FaceGenNifPath is null)
            {
                throw new NotSupportedException("Skyrim FaceGen composition requires its authored skeleton and baked NPC source.");
            }

            NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, headPlan.FaceGenNifPath, meshArchives,
                nodeIndicesByBoneName, bodyTint: npc.BodyTint, sourceProfile: sourceProfile);
            return;
        }

        var usedBaseRaceMesh = false;

        if (headPlan.BaseHeadNifPath != null)
        {
            var extracted = NpcExportSceneBuilder.LoadExtractedNif(
                headPlan.BaseHeadNifPath,
                meshArchives,
                preSkinMorphDeltas: headPlan.HeadPreSkinMorphDeltas,
                preSkinMorphTarget: headPlan.HeadPreSkinMorphTarget);
            if (extracted != null)
            {
                var classicSkin2000 = npc.Game == BethesdaGame.Oblivion;
                var familySourceDiffusePath = npc.HeadDiffuseOverride == null
                    ? null
                    : "textures\\" + npc.HeadDiffuseOverride;

                NpcBaseHeadGeometryPolicy.PrepareForMaterial(
                    extracted.MeshParts.Select(static part => part.Submesh),
                    headPlan.HeadPreSkinMorphDeltas != null,
                    classicSkin2000);

                foreach (var part in extracted.MeshParts)
                {
                    if (classicSkin2000)
                    {
                        // Rebuild the material's tangent frame after every operation that can change
                        // positions or normals. Otherwise RecalculateNormals clears TBN and silently
                        // disables the normal map in the native decoder.
                        FaceGenHeadShaderFamilyResolver.ApplyClassicSkin2000Material(
                            [part.Submesh],
                            textureResolver,
                            familySourceDiffusePath,
                            headPlan.EffectiveHeadTexturePath);
                        part.Submesh.AuthoredSkinAlbedo = headPlan.AuthoredSkinAlbedo;
                    }
                    else if (headPlan.EffectiveHeadTexturePath != null)
                    {
                        part.Submesh.DiffuseTexturePath = headPlan.EffectiveHeadTexturePath;
                    }

                    // Map0/EGT is optional texture content; it does not select the material family.
                    // In particular, the no-EGT control must still enter SKIN2000 in the Actors tab.
                    part.Submesh.IsFaceGen = classicSkin2000;

                    if (part.Skin != null && nodeIndicesByBoneName != null)
                    {
                        NpcExportSceneBuilder.AddSkinnedPart(
                            scene,
                            part,
                            nodeIndicesByBoneName,
                            headPlan.BaseHeadNifPath);
                    }
                    else
                    {
                        NpcExportSceneBuilder.AddExtractedRigidPart(
                            scene,
                            part,
                            part.ShapeWorldTransform,
                            headPlan.BaseHeadNifPath,
                            BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
                    }
                }

                usedBaseRaceMesh = true;
            }
        }

        AddRaceFaceParts(
            scene,
            npc,
            meshArchives,
            textureResolver,
            compositionCaches.EgmFiles,
            usedBaseRaceMesh,
            headPlan.EffectiveEarTexturePath,
            headPlan.AttachmentBoneTransforms,
            headPlan.BonelessAttachmentTransform,
            speechCapture);
        if (plan.Options.IncludeHair)
        {
            AddHair(
                scene,
                npc,
                meshArchives,
                textureResolver,
                compositionCaches.EgmFiles,
                usedBaseRaceMesh,
                headPlan.HairFilter,
                headPlan.AttachmentBoneTransforms,
                headPlan.BonelessAttachmentTransform);
            AddHeadParts(
                scene,
                npc,
                meshArchives,
                textureResolver,
                compositionCaches.EgmFiles,
                usedBaseRaceMesh,
                headPlan.AttachmentBoneTransforms,
                headPlan.BonelessAttachmentTransform);
        }

        AddEyes(
            scene,
            npc,
            meshArchives,
            textureResolver,
            compositionCaches.EgmFiles,
            usedBaseRaceMesh,
            headPlan.AttachmentBoneTransforms,
            headPlan.BonelessAttachmentTransform,
            speechCapture);
        AddHeadEquipment(
            scene,
            npc,
            meshArchives,
            textureResolver,
            compositionCaches.EgmFiles,
            usedBaseRaceMesh,
            nodeIndicesByBoneName,
            headPlan.AttachmentBoneTransforms,
            headPlan.BonelessAttachmentTransform,
            headPlan.HeadEquipment.Count > 0);
    }

    internal static void AddHeadContent(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        Dictionary<string, EgtRenderSource> egtCache,
        NpcExportSettings settings,
        Dictionary<string, int>? nodeIndicesByBoneName,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform)
    {
        var usedBaseRaceMesh = false;
        string? fullHeadTexturePath = null;
        var headMeshStartIndex = scene.MeshParts.Count;
        var headMeshEndIndex = headMeshStartIndex;

        if (npc.BaseHeadNifPath != null)
        {
            var headPreSkinDeltas = ComputeHeadPreSkinDeltas(npc, meshArchives, egmCache, settings);
            var headMorphTarget = NpcHeadMorphTargetLoader.Load(npc.BaseHeadNifPath, npc.BaseHeadTriPath,
                headPreSkinDeltas, meshArchives);
            var extracted = NpcExportSceneBuilder.LoadExtractedNif(
                npc.BaseHeadNifPath,
                meshArchives,
                preSkinMorphDeltas: headPreSkinDeltas,
                preSkinMorphTarget: headMorphTarget);
            if (extracted != null)
            {
                fullHeadTexturePath = npc.HeadDiffuseOverride != null
                    ? "textures\\" + npc.HeadDiffuseOverride
                    : null;

                foreach (var part in extracted.MeshParts)
                {
                    if (fullHeadTexturePath != null)
                    {
                        part.Submesh.DiffuseTexturePath = fullHeadTexturePath;
                    }

                    // Morph + seam weld must run BEFORE scene-add since the scene-add
                    // deep-clones the submesh (see other AddHeadContent overload for full
                    // explanation). Post-add mutation never reaches the GLB.
                    if (headPreSkinDeltas != null)
                    {
                        FaceGenMeshMorpher.RecalculateNormals(part.Submesh);
                    }
                    else if (part.Submesh.Normals != null)
                    {
                        FaceGenMeshMorpher.WeldSeamNormals(
                            part.Submesh.Positions,
                            part.Submesh.Normals);
                    }

                    if (part.Skin != null && nodeIndicesByBoneName != null)
                    {
                        NpcExportSceneBuilder.AddSkinnedPart(
                            scene,
                            part,
                            nodeIndicesByBoneName,
                            npc.BaseHeadNifPath);
                    }
                    else
                    {
                        NpcExportSceneBuilder.AddExtractedRigidPart(scene, part, part.ShapeWorldTransform,
                            npc.BaseHeadNifPath, BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
                    }
                }

                usedBaseRaceMesh = true;
                headMeshEndIndex = scene.MeshParts.Count;
            }
        }

        if (!settings.NoEgt &&
            usedBaseRaceMesh &&
            npc.FaceGenTextureCoeffs != null &&
            fullHeadTexturePath != null)
        {
            var morphedTextureKey = ApplyHeadEgtMorph(
                npc,
                fullHeadTexturePath,
                meshArchives,
                textureResolver,
                egtCache);
            if (morphedTextureKey != null)
            {
                for (var index = headMeshStartIndex; index < headMeshEndIndex; index++)
                {
                    scene.MeshParts[index].Submesh.DiffuseTexturePath = morphedTextureKey;
                }
            }
        }

        string? hairFilter = null;
        if (!settings.NoEquip && NpcTextureHelpers.HasHatEquipment(npc.EquippedItems))
        {
            hairFilter = "Hat";
        }

        var effectiveEarTexturePath = npc.EarTexturePath;
        if (npc.Game == BethesdaGame.Oblivion &&
            npc.EarNifPath != null &&
            npc.EarTexturePath != null)
        {
            var earEgtPath = Path.ChangeExtension(npc.EarNifPath, ".egt");

            EgtDocument? LoadEarEgt()
            {
                return NpcMeshHelpers.LoadAndCacheEgt(earEgtPath, meshArchives, egtCache);
            }

            effectiveEarTexturePath = NpcEarTextureComposer.Resolve(
                npc,
                textureResolver,
                npc.EarTexturePath,
                !settings.NoEgt,
                LoadEarEgt, earEgtPath).EffectiveTexturePath;
        }

        AddRaceFaceParts(scene, npc, meshArchives, textureResolver, egmCache, usedBaseRaceMesh,
            effectiveEarTexturePath, attachmentBoneTransforms, bonelessAttachmentTransform);
        if (!settings.NoHair)
        {
            AddHair(scene, npc, meshArchives, textureResolver, egmCache, usedBaseRaceMesh,
                hairFilter, attachmentBoneTransforms, bonelessAttachmentTransform);
            AddHeadParts(scene, npc, meshArchives, textureResolver, egmCache, usedBaseRaceMesh,
                attachmentBoneTransforms, bonelessAttachmentTransform);
        }

        AddEyes(scene, npc, meshArchives, textureResolver, egmCache, usedBaseRaceMesh,
            attachmentBoneTransforms, bonelessAttachmentTransform);
        AddHeadEquipment(scene, npc, meshArchives, textureResolver, egmCache, usedBaseRaceMesh,
            nodeIndicesByBoneName, attachmentBoneTransforms, bonelessAttachmentTransform, !settings.NoEquip);
    }

    /// <summary>
    ///     Welds co-located vertex normals on every submesh of a renderable model.
    ///     Must be called before <see cref="NpcExportSceneBuilder.AddRigidModel" />
    ///     (and its peers) because those deep-clone the submesh — any normal mutation
    ///     afterwards never reaches the exported GLB. The weld is hemisphere-split, so
    ///     opposing seam partners (e.g. mouth interior vs face exterior) don't average
    ///     to zero. Idempotent: re-welding already-welded vertices is a no-op.
    /// </summary>
    private static void WeldSubmeshSeams(NifRenderableModel model)
    {
        foreach (var submesh in model.Submeshes)
        {
            if (submesh.Normals != null)
            {
                FaceGenMeshMorpher.WeldSeamNormals(submesh.Positions, submesh.Normals);
            }
        }
    }

    private static void AddHair(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        bool usedBaseRaceMesh,
        string? hairFilter,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform)
    {
        if (npc.HairNifPath == null)
        {
            return;
        }

        var hairRaw = NpcMeshHelpers.LoadNifRawFromBsa(npc.HairNifPath, meshArchives);
        if (hairRaw == null)
        {
            return;
        }

        var hairModel = NifGeometryExtractor.Extract(
            hairRaw.Value.Data,
            hairRaw.Value.Info,
            textureResolver,
            filterShapeName: hairFilter ?? "NoHat");
        if (hairModel == null)
        {
            return;
        }

        if (usedBaseRaceMesh &&
            (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
        {
            var hairEgmPath = FaceGenHairEgmPathResolver.Build(
                npc.Game,
                npc.HairNifPath,
                hairFilter == "Hat");
            NpcMeshHelpers.LoadAndApplyEgm(
                hairEgmPath,
                hairModel,
                npc.FaceGenSymmetricCoeffs,
                npc.FaceGenAsymmetricCoeffs,
                meshArchives,
                egmCache,
                false);
        }

        if (attachmentBoneTransforms != null &&
            attachmentBoneTransforms.TryGetValue("Bip01 Head", out var headBone))
        {
            NpcRenderHelpers.ApplyHeadBoneCorrection(
                hairModel,
                hairRaw.Value.Data,
                hairRaw.Value.Info,
                headBone,
                bonelessAttachmentTransform,
                npc.HairNifPath);
        }

        var tint = NpcTextureHelpers.UnpackHairColor(npc.HairColor);
        NpcHairSubmeshPolicy.Apply(
            hairModel,
            npc.Game,
            tint,
            textureResolver,
            npc.HairTexturePath);

        NpcExportSceneBuilder.AddRigidModel(scene, npc.HairNifPath, hairModel,
            BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
    }

    private static void AddRaceFaceParts(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        bool usedBaseRaceMesh,
        string? effectiveEarTexturePath,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform,
        ActorSpeechSceneCapture? speechCapture = null)
    {
        foreach (var facePartPath in new[]
                 {
                     npc.EarNifPath,
                     npc.MouthNifPath,
                     npc.LowerTeethNifPath,
                     npc.UpperTeethNifPath,
                     npc.TongueNifPath
                 })
        {
            if (facePartPath == null)
            {
                continue;
            }

            var partRaw = NpcMeshHelpers.LoadNifRawFromBsa(facePartPath, meshArchives);
            if (partRaw == null)
            {
                continue;
            }

            var partModel = NifGeometryExtractor.Extract(partRaw.Value.Data, partRaw.Value.Info, textureResolver);
            if (partModel == null)
            {
                continue;
            }

            List<Matrix4x4>? appliedTransforms = speechCapture is null ? null : [];

            if (usedBaseRaceMesh &&
                (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
            {
                NpcMeshHelpers.LoadAndApplyEgm(
                    Path.ChangeExtension(facePartPath, ".egm"),
                    partModel,
                    npc.FaceGenSymmetricCoeffs,
                    npc.FaceGenAsymmetricCoeffs,
                    meshArchives,
                    egmCache,
                    false);
            }

            // Push mouth/teeth inward when FaceGen morphs are active to reduce clipping.
            if (usedBaseRaceMesh && npc.FaceGenSymmetricCoeffs != null &&
                NpcHeadBuilder.IsMouthPart(facePartPath))
            {
                var morphMagnitude =
                    NpcHeadBuilder.EstimateFaceGenMorphMagnitude(npc.FaceGenSymmetricCoeffs);
                if (morphMagnitude > 0.01f)
                {
                    var yOffset = -morphMagnitude * 0.15f;
                    foreach (var sub in partModel.Submeshes)
                    {
                        for (var i = 1; i < sub.Positions.Length; i += 3)
                        {
                            sub.Positions[i] += yOffset;
                        }
                    }
                }
            }

            if (attachmentBoneTransforms != null &&
                attachmentBoneTransforms.TryGetValue("Bip01 Head", out var headBone))
            {
                NpcRenderHelpers.ApplyHeadBoneCorrection(
                    partModel,
                    partRaw.Value.Data,
                    partRaw.Value.Info,
                    headBone,
                    bonelessAttachmentTransform,
                    facePartPath,
                    NpcRenderHelpers.HeadAttachmentRootPolicy.CompensateRotatedRoot,
                    appliedTransforms is null ? null : appliedTransforms.Add);
            }

            WeldSubmeshSeams(partModel);
            if (string.Equals(facePartPath, npc.EarNifPath, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var submesh in partModel.Submeshes)
                {
                    if (npc.Game == BethesdaGame.Oblivion)
                    {
                        _ = OblivionNpcFacePartMaterialResolver.ApplyClassicSkin2000(
                            submesh,
                            textureResolver,
                            npc.EarTexturePath,
                            effectiveEarTexturePath);
                    }
                    else if (npc.EarTexturePath != null)
                    {
                        submesh.DiffuseTexturePath = npc.EarTexturePath;
                    }
                }
            }

            speechCapture?.CaptureRigid(facePartPath, partRaw.Value.Data, partRaw.Value.Info, partModel,
                appliedTransforms!);
            NpcExportSceneBuilder.AddRigidModel(scene, facePartPath, partModel,
                BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
        }
    }

    private static void AddHeadParts(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        bool usedBaseRaceMesh,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform)
    {
        if (npc.HeadPartNifPaths == null)
        {
            return;
        }

        foreach (var headPartPath in npc.HeadPartNifPaths)
        {
            var partRaw = NpcMeshHelpers.LoadNifRawFromBsa(headPartPath, meshArchives);
            if (partRaw == null)
            {
                continue;
            }

            var partModel = NifGeometryExtractor.Extract(partRaw.Value.Data, partRaw.Value.Info, textureResolver);
            if (partModel == null)
            {
                continue;
            }

            if (usedBaseRaceMesh &&
                (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
            {
                NpcMeshHelpers.LoadAndApplyEgm(
                    Path.ChangeExtension(headPartPath, ".egm"),
                    partModel,
                    npc.FaceGenSymmetricCoeffs,
                    npc.FaceGenAsymmetricCoeffs,
                    meshArchives,
                    egmCache);
            }

            if (attachmentBoneTransforms != null &&
                attachmentBoneTransforms.TryGetValue("Bip01 Head", out var headBone))
            {
                NpcRenderHelpers.ApplyHeadBoneCorrection(
                    partModel,
                    partRaw.Value.Data,
                    partRaw.Value.Info,
                    headBone,
                    bonelessAttachmentTransform,
                    headPartPath);
            }

            var tint = NpcTextureHelpers.UnpackHairColor(npc.HairColor);
            foreach (var submesh in partModel.Submeshes)
            {
                submesh.TintColor = tint;
                submesh.IsDoubleSided = true;
            }

            WeldSubmeshSeams(partModel);
            NpcExportSceneBuilder.AddRigidModel(scene, headPartPath, partModel,
                BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
        }
    }

    private static void AddEyes(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        bool usedBaseRaceMesh,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform,
        ActorSpeechSceneCapture? speechCapture = null)
    {
        var eyeAttachmentTransform = bonelessAttachmentTransform;
        if (eyeAttachmentTransform == null &&
            attachmentBoneTransforms != null &&
            attachmentBoneTransforms.TryGetValue("Bip01 Head", out var headBone))
        {
            eyeAttachmentTransform = Matrix4x4.CreateTranslation(headBone.Translation);
        }

        foreach (var eyePath in new[] { npc.LeftEyeNifPath, npc.RightEyeNifPath })
        {
            if (eyePath == null)
            {
                continue;
            }

            var eyeRaw = NpcMeshHelpers.LoadNifRawFromBsa(eyePath, meshArchives);
            if (eyeRaw == null)
            {
                continue;
            }

            var eyeModel = NifGeometryExtractor.Extract(eyeRaw.Value.Data, eyeRaw.Value.Info, textureResolver);
            if (eyeModel == null)
            {
                continue;
            }

            List<Matrix4x4>? appliedTransforms = speechCapture is null ? null : [];

            var reviewedEye = BethesdaViewerOblivionEyePolicy.IsReviewedSource(npc.Game, eyeRaw.Value.Data);
            foreach (var submesh in eyeModel.Submeshes)
            {
                submesh.HasReviewedOblivionEyeSource = reviewedEye;
                submesh.OblivionEyeBounds = reviewedEye ? submesh.LocalBounds : null;
            }

            if (NpcRenderHelpers.TryGetRootRotationCompensation(eyeRaw.Value.Data, eyeRaw.Value.Info,
                    out var rootCompensation))
            {
                NpcRenderHelpers.TransformModel(eyeModel, rootCompensation);
                appliedTransforms?.Add(rootCompensation);
            }

            if (usedBaseRaceMesh &&
                (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
            {
                NpcMeshHelpers.LoadAndApplyEgm(
                    Path.ChangeExtension(eyePath, ".egm"),
                    eyeModel,
                    npc.FaceGenSymmetricCoeffs,
                    npc.FaceGenAsymmetricCoeffs,
                    meshArchives,
                    egmCache);
            }

            if (eyeAttachmentTransform.HasValue)
            {
                NpcRenderHelpers.TransformModel(eyeModel, eyeAttachmentTransform.Value);
                appliedTransforms?.Add(eyeAttachmentTransform.Value);
            }

            if (npc.EyeTexturePath != null)
            {
                foreach (var submesh in eyeModel.Submeshes)
                {
                    submesh.DiffuseTexturePath = npc.EyeTexturePath;
                }
            }

            WeldSubmeshSeams(eyeModel);
            speechCapture?.CaptureRigid(eyePath, eyeRaw.Value.Data, eyeRaw.Value.Info, eyeModel,
                appliedTransforms!);
            NpcExportSceneBuilder.AddRigidModel(scene, eyePath, eyeModel,
                BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
        }
    }

    private static void AddHeadEquipment(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        bool usedBaseRaceMesh,
        Dictionary<string, int>? nodeIndicesByBoneName,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform,
        bool includeEquipment)
    {
        if (!includeEquipment || npc.EquippedItems == null)
        {
            return;
        }

        foreach (var item in npc.EquippedItems.Where(item => NpcTextureHelpers.IsHeadEquipment(item.BipedFlags)))
        {
            var raw = NpcMeshHelpers.LoadNifRawFromBsa(item.MeshPath, meshArchives);
            if (raw == null)
            {
                continue;
            }

            var hasSkinning =
                raw.Value.Info.Blocks.Any(block => block.TypeName is "NiSkinInstance" or "BSDismemberSkinInstance");
            if (hasSkinning && nodeIndicesByBoneName != null)
            {
                NpcExportSceneBuilder.AddSkinnedNif(scene, item.MeshPath, meshArchives, nodeIndicesByBoneName,
                    alternateTextureSource: item);
                continue;
            }

            var model = NifGeometryExtractor.Extract(raw.Value.Data, raw.Value.Info, textureResolver);
            if (model == null)
            {
                continue;
            }

            // Fallout 3 / New Vegas armor alternate textures (empty list, no swap, for every other game).
            var swap = FalloutArmorAlternateTexturePolicy.Resolve(raw.Value.Data, raw.Value.Info, item);
            foreach (var sub in model.Submeshes)
            {
                FalloutArmorAlternateTexturePolicy.Apply(sub, swap);
            }

            if (usedBaseRaceMesh &&
                (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
            {
                NpcMeshHelpers.LoadAndApplyEgm(
                    Path.ChangeExtension(item.MeshPath, ".egm"),
                    model,
                    npc.FaceGenSymmetricCoeffs,
                    npc.FaceGenAsymmetricCoeffs,
                    meshArchives,
                    egmCache);
            }

            if (attachmentBoneTransforms != null &&
                attachmentBoneTransforms.TryGetValue("Bip01 Head", out var headBone))
            {
                NpcRenderHelpers.ApplyHeadBoneCorrection(
                    model,
                    raw.Value.Data,
                    raw.Value.Info,
                    headBone,
                    bonelessAttachmentTransform,
                    item.MeshPath,
                    NpcRenderHelpers.HeadAttachmentRootPolicy.CompensateRotatedRoot);
            }

            NpcExportSceneBuilder.AddRigidModel(scene, item.MeshPath, model,
                BethesdaViewerActorIdleAnimation.HeadFollowBoneName);
        }
    }

    private static float[]? ComputeHeadPreSkinDeltas(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        Dictionary<string, EgmRenderSource> egmCache,
        NpcExportSettings settings)
    {
        if (settings.NoEgm ||
            npc.BaseHeadNifPath == null ||
            (npc.FaceGenSymmetricCoeffs == null && npc.FaceGenAsymmetricCoeffs == null))
        {
            return null;
        }

        var egmPath = Path.ChangeExtension(npc.BaseHeadNifPath, ".egm");
        var egm = NpcMeshHelpers.LoadAndCacheEgm(egmPath, meshArchives, egmCache);
        return egm == null
            ? null
            : EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(
                egm,
                npc.FaceGenSymmetricCoeffs,
                npc.FaceGenAsymmetricCoeffs,
                egm.VertexCount);
    }

    private static string? ApplyHeadEgtMorph(
        NpcAppearance npc,
        string fullHeadTexturePath,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgtRenderSource> egtCache)
    {
        if (npc.BaseHeadNifPath == null || npc.FaceGenTextureCoeffs == null)
        {
            return null;
        }

        var egtPath = Path.ChangeExtension(npc.BaseHeadNifPath, ".egt");
        var egt = NpcMeshHelpers.LoadAndCacheEgt(egtPath, meshArchives, egtCache);
        var baseTexture = egt == null ? null : textureResolver.GetTexture(fullHeadTexturePath);
        if (egt == null || baseTexture == null)
        {
            return null;
        }

        var morphedTexture = FaceGenTextureMorpher.Apply(baseTexture, egt, npc.FaceGenTextureCoeffs);
        if (morphedTexture == null)
        {
            return null;
        }

        var textureKey = NpcTextureHelpers.BuildNpcFaceEgtTextureKey(npc);
        textureResolver.InjectTexture(textureKey, morphedTexture, new("FaceGen EGT", [fullHeadTexturePath, egtPath], true, [new(fullHeadTexturePath, [.. baseTexture.AssetReadReceipts])]));
        return textureKey;
    }
}
