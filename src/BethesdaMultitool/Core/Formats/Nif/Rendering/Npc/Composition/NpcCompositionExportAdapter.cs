using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>Turns an <see cref="NpcCompositionPlan" /> into a GLB scene for export.</summary>
internal static class NpcCompositionExportAdapter
{
    internal static GlbScene? BuildNpc(
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches compositionCaches,
        ActorSpeechSceneCapture? speechCapture = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(meshArchives);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(compositionCaches);

        if (plan.Appearance.Game == BethesdaGame.Skyrim && plan.Appearance.SourcePreparationIssues.Count > 0)
        {
            throw new NotSupportedException(string.Join(" ", plan.Appearance.SourcePreparationIssues));
        }
        if (plan.Appearance.Game == BethesdaGame.Skyrim && !plan.Options.HeadOnly &&
            plan.Options.IncludeWeapon && plan.Appearance.AmmunitionIssues.Count > 0)
        {
            throw new NotSupportedException(string.Join(" ", plan.Appearance.AmmunitionIssues));
        }

        var scene = plan.Options.HeadOnly
            ? BuildHeadOnlyScene(plan, meshArchives, textureResolver, compositionCaches)
            : BuildFullBodyScene(plan, meshArchives, textureResolver, compositionCaches, speechCapture);
        if (scene is not null)
        {
            scene.AssetUses = BethesdaMultitool.Core.Formats.Nif.Rendering.Scene.SceneAssetUses.WithMeshes(
                plan.Appearance.AssetUses, scene.MeshParts.Select(part => part.Submesh));
            scene.AssetUses = BethesdaMultitool.Core.Formats.Nif.Rendering.Scene.SceneAssetUses.WithGeneratedInputs(scene.AssetUses, textureResolver);
        }
        return scene;
    }

    internal static GlbScene? BuildCreature(
        CreatureCompositionPlan plan,
        MeshArchiveSet meshArchives)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(meshArchives);

        var skeletonRaw = NpcMeshHelpers.LoadNifRawFromBsa(plan.SkeletonNifPath, meshArchives);
        if (skeletonRaw == null)
        {
            return null;
        }

        var extractedSkeleton = NifExportExtractor.Extract(
            skeletonRaw.Value.Data,
            skeletonRaw.Value.Info,
            plan.AnimationOverrides);
        var scene = new GlbScene();
        var nodeIndicesByName = NpcExportSceneBuilder.AddNodes(
            scene,
            extractedSkeleton.Nodes,
            GlbNodeKind.Skeleton);

        var attachments = new CreaturePieceAttachments(plan);
        foreach (var bodyPath in plan.BodyModelPaths)
        {
            var bodyRaw = NpcMeshHelpers.LoadNifRawFromBsa(bodyPath, meshArchives);
            if (bodyRaw == null)
            {
                continue;
            }

            var bodyExtracted = NifExportExtractor.Extract(bodyRaw.Value.Data, bodyRaw.Value.Info);
            var place = bodyExtracted.MeshParts.Any(static part => part.Skin != null)
                ? null
                : attachments.Find(bodyRaw.Value.Data, bodyRaw.Value.Info);
            if (place is { Found: false })
            {
                continue;
            }

            foreach (var part in bodyExtracted.MeshParts)
            {
                if (part.Skin != null)
                {
                    NpcExportSceneBuilder.AddSkinnedPart(scene, part, nodeIndicesByName, bodyPath);
                    continue;
                }

                var rigidTransform = part.ShapeWorldTransform;
                string? followBoneName = null;
                if (place is { } node)
                {
                    rigidTransform *= node.World;
                    followBoneName = node.Bone;
                }
                else if (rigidTransform.Translation.LengthSquared() < 0.01f &&
                    plan.HeadAttachmentTransform.HasValue)
                {
                    rigidTransform = plan.HeadAttachmentTransform.Value;
                    followBoneName = BethesdaViewerActorIdleAnimation.HeadFollowBoneName;
                }

                NpcExportSceneBuilder.AddExtractedRigidPart(scene, part, rigidTransform, bodyPath, followBoneName);
            }
        }

        if (plan.Options.IncludeWeapon &&
            plan.WeaponMeshPath != null &&
            plan.WeaponAttachmentTransform.HasValue)
        {
            var weaponRaw = NpcMeshHelpers.LoadNifRawFromBsa(plan.WeaponMeshPath, meshArchives);
            if (weaponRaw != null)
            {
                var weaponExtracted = NifExportExtractor.Extract(weaponRaw.Value.Data, weaponRaw.Value.Info);
                foreach (var part in weaponExtracted.MeshParts)
                {
                    var weaponSubmesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
                    NpcRenderHelpers.TransformSubmesh(
                        weaponSubmesh,
                        plan.WeaponAttachmentTransform.Value * part.ShapeWorldTransform);
                    NpcExportSceneBuilder.AddRigidSubmesh(
                        scene, plan.WeaponMeshPath, weaponSubmesh, plan.WeaponFollowBoneName);
                }
            }
        }

        scene.AssetUses = BethesdaMultitool.Core.Formats.Nif.Rendering.Scene.SceneAssetUses.WithMeshes(
            plan.AssetUses, scene.MeshParts.Select(part => part.Submesh));
        return scene.MeshParts.Count > 0 ? scene : null;
    }

    private static GlbScene? BuildFullBodyScene(
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches compositionCaches,
        ActorSpeechSceneCapture? speechCapture)
    {
        var skeletonContext = CreateSkeletonContext(plan, meshArchives);
        if (skeletonContext == null)
        {
            return null;
        }

        var scene = skeletonContext.Scene;
        var skyrimBiped = plan.OriginalSkyrimBiped;
        foreach (var bodyPart in plan.BodyParts)
        {
            if (plan.Appearance.Game == BethesdaGame.Skyrim)
            {
                NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, bodyPart.MeshPath, meshArchives,
                    skeletonContext.NodeIndicesByBoneName, bodyPart.SkyrimSource, skyrimBiped, plan.Appearance.BodyTint, skeletonContext.SourceProfile);
                continue;
            }

            NpcExportSceneBuilder.AddSkinnedNif(
                scene,
                bodyPart.MeshPath,
                meshArchives,
                skeletonContext.NodeIndicesByBoneName,
                submesh =>
                {
                    OblivionNpcNormalMapResolver.ApplyMissingCombinedHandNormalMap(
                        submesh, plan.Appearance, bodyPart.MeshPath, textureResolver);
                    var resolvedTexture = NpcTextureHelpers.ResolveBodyPartTextureOverride(
                        plan.Appearance, submesh, plan.EffectiveBodyTextures, bodyPart.TextureOverride);
                    if (resolvedTexture != null)
                    {
                        OblivionNpcBodySkinMaterialResolver.ApplyTextureOverride(
                            submesh, plan.Appearance, textureResolver, resolvedTexture);
                    }
                });
        }

        if (plan.Appearance.Game == BethesdaGame.Skyrim)
        {
            foreach (var equipment in plan.BodyEquipment)
            {
                NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, equipment.MeshPath, meshArchives,
                    skeletonContext.NodeIndicesByBoneName, equipment, skyrimBiped, plan.Appearance.BodyTint, skeletonContext.SourceProfile);
            }

            if (plan.Options.IncludeWeapon && plan.Appearance.WeaponVisual is { IsVisible: true })
            {
                OriginalSkyrimWeaponAttachment.Add(scene,
                    plan.Weapon ?? throw new InvalidDataException("Original Skyrim actor has no weapon composition plan."),
                    meshArchives, skeletonContext.NodeIndicesByBoneName, skeletonContext.SourceProfile);
                if (plan.Appearance.Ammunition is { } ammunition)
                {
                    if (skeletonContext.SourceProfile == SkyrimActorSourceProfile.SkyrimSpecialEdition)
                    {
                        throw new NotSupportedException("SSE ammunition attachment is not yet qualified.");
                    }
                    OriginalSkyrimAmmunitionAttachment.Add(scene, ammunition, meshArchives, skeletonContext.NodeIndicesByBoneName);
                }
            }
        }
        else
        {
            NpcExportBodyAssembler.AddBodyEquipment(scene, plan, meshArchives, textureResolver, skeletonContext);
            NpcExportBodyAssembler.AddWeapon(scene, plan, meshArchives, textureResolver, skeletonContext);
        }
        NpcExportHeadAssembler.AddHeadContent(
            scene,
            plan,
            meshArchives,
            textureResolver,
            compositionCaches,
            skeletonContext.NodeIndicesByBoneName,
            speechCapture,
            skeletonContext.SourceProfile);
        return scene.MeshParts.Count > 0 ? scene : null;
    }

    private static GlbScene? BuildHeadOnlyScene(
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches compositionCaches)
    {
        if (plan.Head.BaseHeadNifPath == null && plan.Head.FaceGenNifPath == null)
        {
            return null;
        }

        var scene = new GlbScene();
        Dictionary<string, int>? nodeIndicesByBoneName = null;
        if (plan.Head.BaseHeadNifPath != null)
        {
            var headRaw = NpcMeshHelpers.LoadNifRawFromBsa(plan.Head.BaseHeadNifPath, meshArchives);
            if (headRaw != null)
            {
                var headNodes = NifExportExtractor.Extract(headRaw.Value.Data, headRaw.Value.Info);
                nodeIndicesByBoneName = NpcExportSceneBuilder.AddNodes(
                    scene,
                    headNodes.Nodes,
                    GlbNodeKind.Skeleton);
            }
        }

        NpcExportHeadAssembler.AddHeadContent(
            scene,
            plan,
            meshArchives,
            textureResolver,
            compositionCaches,
            nodeIndicesByBoneName);

        if (scene.MeshParts.Count == 0 && plan.Head.FaceGenNifPath != null)
        {
            var faceGenModel = NpcMeshHelpers.LoadNifFromBsa(
                plan.Head.FaceGenNifPath,
                meshArchives,
                textureResolver);
            if (faceGenModel != null)
            {
                NpcExportSceneBuilder.AddRigidModel(scene, plan.Head.FaceGenNifPath, faceGenModel);
            }
        }

        return scene.MeshParts.Count > 0 ? scene : null;
    }

    private static NpcExportSceneBuilder.SkeletonContext? CreateSkeletonContext(
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives)
    {
        if (plan.Skeleton?.SkeletonNifPath == null)
        {
            return null;
        }

        if (plan.Appearance.Game == BethesdaGame.Skyrim && plan.Options.AnimOverride is not null)
        {
            throw new NotSupportedException("Skyrim actor preparation uses the authored skeleton bind pose; KF overrides are not supported.");
        }

        if (plan.Skeleton.BodySkinningBones == null)
        {
            return null;
        }

        var skeletonRaw = NpcMeshHelpers.LoadNifRawFromBsa(plan.Skeleton.SkeletonNifPath, meshArchives);
        if (skeletonRaw == null)
        {
            return null;
        }

        var sourceProfile = plan.Appearance.Game == BethesdaGame.Skyrim
            ? SkyrimActorSource.Profile(skeletonRaw.Value.Info, plan.Skeleton.SkeletonNifPath)
            : SkyrimActorSourceProfile.OriginalSkyrim;

        var extractedSkeleton = NifExportExtractor.Extract(
            skeletonRaw.Value.Data,
            skeletonRaw.Value.Info,
            plan.Skeleton.AnimationOverrides);
        var scene = new GlbScene();
        var nodeIndicesByBoneName = NpcExportSceneBuilder.AddNodes(
            scene,
            extractedSkeleton.Nodes,
            GlbNodeKind.Skeleton);
        return new NpcExportSceneBuilder.SkeletonContext(
            scene,
            plan.Skeleton.BodySkinningBones,
            plan.Skeleton.PoseDeltas,
            nodeIndicesByBoneName,
            sourceProfile);
    }
}
