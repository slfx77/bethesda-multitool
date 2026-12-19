using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Body and equipment assembly methods for NPC export scene construction.
/// </summary>
internal static class NpcExportBodyAssembler
{
    private static readonly Logger Log = Logger.Instance;

    internal static void AddBodyEquipment(
        GlbScene scene,
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcExportSceneBuilder.SkeletonContext skeletonContext)
    {
        var pipBoyVisible = EquippedItem.AnyPipBoy(plan.BodyEquipment);
        foreach (var item in plan.BodyEquipment)
        {
            if (item.AttachmentMode != EquipmentAttachmentMode.None)
            {
                var raw = NpcMeshHelpers.LoadNifRawFromBsa(item.MeshPath, meshArchives);
                if (raw != null &&
                    NpcEquipmentAttacher.IsRigidEquipmentModel(raw.Value.Data, raw.Value.Info) &&
                    NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
                        item,
                        raw.Value.Data,
                        raw.Value.Info,
                        skeletonContext.BoneTransforms,
                        out var attachmentNodeName,
                        out var attachmentTransform,
                        out _))
                {
                    var extracted = NpcExportSceneBuilder.LoadExtractedNif(item.MeshPath, meshArchives);
                    if (extracted != null && extracted.MeshParts.Count > 0)
                    {
                        // Fallout 3 / New Vegas armor alternate textures, resolved on the same model's bytes.
                        var swap = FalloutArmorAlternateTexturePolicy.Resolve(raw.Value.Data, raw.Value.Info, item);
                        foreach (var part in extracted.MeshParts)
                        {
                            if (IsExcludedPipBoyShape(part.Name, pipBoyVisible))
                            {
                                continue;
                            }

                            var submesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
                            FalloutArmorAlternateTexturePolicy.Apply(submesh, swap);
                            var composedTransform = part.ShapeWorldTransform * attachmentTransform;
                            NpcRenderHelpers.TransformSubmesh(submesh, composedTransform);
                            ApplyEquipmentTextureOverride(
                                submesh,
                                plan.Appearance,
                                textureResolver,
                                plan.EffectiveBodyTextures);
                            NpcExportSceneBuilder.AddRigidSubmesh(scene, item.MeshPath, submesh, attachmentNodeName);
                        }

                        continue;
                    }
                }

                if (item.AttachmentMode == EquipmentAttachmentMode.AuthoredParentRigid)
                {
                    Log.Warn("Authored-parent equipment omitted: rigid geometry, Prn or its named parent is unavailable: {0}",
                        item.MeshPath);
                    continue;
                }
            }

            NpcExportSceneBuilder.AddSkinnedNif(
                scene,
                item.MeshPath,
                meshArchives,
                skeletonContext.NodeIndicesByBoneName,
                submesh => ApplyEquipmentTextureOverride(
                    submesh,
                    plan.Appearance,
                    textureResolver,
                    plan.EffectiveBodyTextures),
                excludeShape: name => IsExcludedPipBoyShape(name, pipBoyVisible),
                alternateTextureSource: item);
        }
    }

    internal static void AddBodyEquipment(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, int> nodeIndicesByBoneName,
        Dictionary<string, Matrix4x4> boneTransforms,
        string? effectiveBodyTex,
        string? effectiveHandTex,
        NpcExportSettings settings)
    {
        if (settings.NoEquip || npc.EquippedItems == null)
        {
            return;
        }

        var pipBoyVisible = EquippedItem.AnyPipBoy(npc.EquippedItems);
        foreach (var item in npc.EquippedItems)
        {
            if (NpcTextureHelpers.IsHeadEquipment(item.BipedFlags))
            {
                continue;
            }

            if (item.AttachmentMode != EquipmentAttachmentMode.None)
            {
                var raw = NpcMeshHelpers.LoadNifRawFromBsa(item.MeshPath, meshArchives);
                if (raw != null && NpcEquipmentAttacher.IsRigidEquipmentModel(raw.Value.Data, raw.Value.Info) &&
                    NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
                        item, raw.Value.Data, raw.Value.Info, boneTransforms,
                        out _, out var attachmentTransform, out _))
                {
                    var extracted = NpcExportSceneBuilder.LoadExtractedNif(item.MeshPath, meshArchives);
                    if (extracted != null && extracted.MeshParts.Count > 0)
                    {
                        foreach (var part in extracted.MeshParts)
                        {
                            if (IsExcludedPipBoyShape(part.Name, pipBoyVisible))
                            {
                                continue;
                            }

                            var submesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
                            var composedTransform = part.ShapeWorldTransform * attachmentTransform;
                            NpcRenderHelpers.TransformSubmesh(submesh, composedTransform);
                            ApplyEquipmentTextureOverride(submesh, npc, textureResolver, effectiveBodyTex,
                                effectiveHandTex);
                            NpcExportSceneBuilder.AddRigidSubmesh(scene, item.MeshPath, submesh);
                        }

                        continue;
                    }
                }

                if (item.AttachmentMode == EquipmentAttachmentMode.AuthoredParentRigid)
                {
                    Log.Warn("Authored-parent equipment omitted: rigid geometry, Prn or its named parent is unavailable: {0}",
                        item.MeshPath);
                    continue;
                }
            }

            NpcExportSceneBuilder.AddSkinnedNif(
                scene,
                item.MeshPath,
                meshArchives,
                nodeIndicesByBoneName,
                submesh => ApplyEquipmentTextureOverride(submesh, npc, textureResolver, effectiveBodyTex,
                    effectiveHandTex),
                excludeShape: name => IsExcludedPipBoyShape(name, pipBoyVisible));
        }
    }

    private static void ApplyEquipmentTextureOverride(
        RenderableSubmesh submesh,
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string? effectiveBodyTex,
        string? effectiveHandTex)
    {
        ApplyEquipmentTextureOverride(submesh, npc, textureResolver,
            NpcBodyTextureSet.FromAppearance(npc) with { UpperBody = effectiveBodyTex, Hands = effectiveHandTex });
    }

    private static void ApplyEquipmentTextureOverride(
        RenderableSubmesh submesh,
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        NpcBodyTextureSet textures)
    {
        OblivionNpcNormalMapResolver.ApplyMissingNormalMap(submesh, npc.Game, textureResolver);
        var skinTexture = NpcTextureHelpers.ResolveEquipmentSkinTextureOverride(
            npc, submesh, textures);
        if (skinTexture != null)
        {
            OblivionNpcBodySkinMaterialResolver.ApplyTextureOverride(submesh, npc, textureResolver, skinTexture);
        }
    }

    /// <summary>
    ///     Pip-Boy shapes that must not appear in a static render/export: the dynamic
    ///     screen/glare shapes (always), and the PipBoyOn/PipBoyOff sleeve variant that
    ///     does not match the current Pip-Boy state.
    /// </summary>
    private static bool IsExcludedPipBoyShape(string? shapeName, bool pipBoyVisible)
    {
        return NifBlockParsers.IsPipBoyScreenShape(shapeName) ||
               NifBlockParsers.IsSuppressedPipBoyVariantShape(shapeName, pipBoyVisible);
    }

    internal static void AddWeapon(
        GlbScene scene,
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcExportSceneBuilder.SkeletonContext skeletonContext,
        NpcExportSettings settings)
    {
        if (!settings.IncludeWeapon ||
            settings.NoEquip ||
            npc.WeaponVisual?.IsVisible != true ||
            npc.WeaponVisual.MeshPath == null)
        {
            return;
        }

        if (!NpcWeaponAttachmentResolver.TryResolveWeaponAttachmentNode(npc.WeaponVisual, out var attachmentNodeName,
                out _))
        {
            return;
        }

        Matrix4x4? attachmentTransform = null;
        NpcWeaponAttachmentResolver.WeaponHolsterPose? holsterPose = null;
        if (settings.BindPose || string.IsNullOrWhiteSpace(npc.WeaponVisual.HolsterProfileKey))
        {
            attachmentTransform = skeletonContext.BoneTransforms.TryGetValue(attachmentNodeName, out var bindAttachment)
                ? bindAttachment
                : null;
        }
        else
        {
            holsterPose = LoadHolsterPose(npc, meshArchives);
            attachmentTransform = holsterPose != null
                ? NpcWeaponAttachmentResolver.ResolveWeaponHolsterAttachmentTransform(holsterPose, attachmentNodeName)
                : null;
        }

        if (!attachmentTransform.HasValue)
        {
            return;
        }

        var weaponRaw = NpcMeshHelpers.LoadNifRawFromBsa(npc.WeaponVisual.MeshPath, meshArchives);
        if (weaponRaw == null)
        {
            return;
        }

        HashSet<int>? mainWeaponExcludedShapes = null;
        List<NifSceneGraphWalker.ParentBoneShapeGroup> holsterAttachmentGroups = [];
        if (npc.WeaponVisual.AttachmentMode == WeaponAttachmentMode.HolsterPose)
        {
            var visAnalysis = NifSceneGraphWalker.AnalyzeVisControllers(weaponRaw.Value.Data, weaponRaw.Value.Info);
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
            npc.WeaponVisual.AttachmentMode == WeaponAttachmentMode.HolsterPose &&
            holsterAttachmentGroups.Count > 0;
        if (renderOnlyExplicitHolsterAttachmentGroups)
        {
            holsterModelPoseOverrides = NifNodeControllerPoseReader.Parse(
                weaponRaw.Value.Data,
                weaponRaw.Value.Info,
                true);
            Log.Debug(
                "Export weapon '{0}': holster mode - suppressing remaining root-attached geometry; rendering explicit attachment groups only",
                npc.WeaponVisual.MeshPath);
        }

        var weaponModel = renderOnlyExplicitHolsterAttachmentGroups
            ? null
            : NifGeometryExtractor.Extract(
                weaponRaw.Value.Data,
                weaponRaw.Value.Info,
                textureResolver,
                excludeBlockIndices: mainWeaponExcludedShapes);
        if (weaponModel != null && weaponModel.HasGeometry)
        {
            if (NpcSkinningResolver.TryResolveModelAttachmentCompensation(
                    weaponRaw.Value.Data,
                    weaponRaw.Value.Info,
                    "Weapon",
                    out var modelAnchorCompensation,
                    out var compensationKind) &&
                NpcSkinningResolver.ShouldApplyWeaponModelAttachmentCompensation(
                    npc.WeaponVisual.AttachmentMode,
                    compensationKind))
            {
                NpcRenderHelpers.TransformModel(weaponModel, modelAnchorCompensation);
            }

            NpcRenderHelpers.TransformModel(weaponModel, attachmentTransform.Value);
            NpcExportSceneBuilder.AddRigidModel(scene, npc.WeaponVisual.MeshPath, weaponModel);
        }

        if (npc.WeaponVisual.AttachmentMode != WeaponAttachmentMode.HolsterPose ||
            holsterAttachmentGroups.Count == 0 ||
            holsterPose == null)
        {
            return;
        }

        // Extract ALL geometry once, then partition by SourceBlockIndex (O(G*N) → O(N))
        var fullModel = NifGeometryExtractor.Extract(
            weaponRaw.Value.Data,
            weaponRaw.Value.Info,
            textureResolver,
            animOverrides: holsterModelPoseOverrides);
        if (fullModel is not { HasGeometry: true })
        {
            return;
        }

        var submeshByBlock = new Dictionary<int, List<RenderableSubmesh>>();
        foreach (var sub in fullModel.Submeshes)
        {
            if (!submeshByBlock.TryGetValue(sub.SourceBlockIndex, out var list))
            {
                list = [];
                submeshByBlock[sub.SourceBlockIndex] = list;
            }

            list.Add(sub);
        }

        foreach (var group in holsterAttachmentGroups)
        {
            var groupAttachmentTransform = NpcWeaponAttachmentResolver.ResolveWeaponHolsterAttachmentTransform(
                holsterPose,
                group.BoneName);
            if (!groupAttachmentTransform.HasValue)
            {
                Log.Warn(
                    "Export weapon attachment group omitted for NPC 0x{0:X8}: no holster attachment node '{1}' for weapon '{2}'",
                    npc.NpcFormId,
                    group.BoneName,
                    npc.WeaponVisual.MeshPath);
                continue;
            }

            var groupSubmeshes = new List<RenderableSubmesh>();
            foreach (var shapeIdx in group.ShapeIndices)
            {
                if (submeshByBlock.TryGetValue(shapeIdx, out var subs))
                {
                    groupSubmeshes.AddRange(subs);
                }
            }

            if (groupSubmeshes.Count == 0)
            {
                continue;
            }

            // Build a temporary model for the group's submeshes
            var groupModel = new NifRenderableModel();
            foreach (var sub in groupSubmeshes)
            {
                groupModel.Submeshes.Add(sub);
                groupModel.ExpandBounds(sub.Positions);
            }

            NpcRenderHelpers.TransformModel(groupModel, groupAttachmentTransform.Value);
            NpcExportSceneBuilder.AddRigidModel(scene, $"{npc.WeaponVisual.MeshPath}:{group.SourceNodeName}",
                groupModel);
        }
    }

    internal static void AddWeapon(
        GlbScene scene,
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcExportSceneBuilder.SkeletonContext skeletonContext)
    {
        var weaponPlan = plan.Weapon;
        if (weaponPlan?.WeaponVisual is not { IsVisible: true, MeshPath: not null } weaponVisual)
        {
            return;
        }

        // Every entry of a weapon's biped model list is worn like armor, skinned to the skeleton, beside the weapon's
        // own model (New Vegas X360 2010-08-22: TESNPC::InitWornObject 0x8243EE28 adds each BIPL entry through
        // TESBipedModelForm::AddToBiped 0x822D0CC8, and LoadBipedParts binds it by bone name). The Power Fist's and the
        // Ballistic Fist's glove is such an entry; it fills the right-hand slot, so the race's hand is left out.
        foreach (var addon in weaponPlan.AddonMeshes)
        {
            NpcExportSceneBuilder.AddSkinnedNif(
                scene,
                addon.MeshPath,
                meshArchives,
                skeletonContext.NodeIndicesByBoneName,
                submesh => ApplyEquipmentTextureOverride(
                    submesh,
                    plan.Appearance,
                    textureResolver,
                    plan.EffectiveBodyTextures));
        }

        // A weapon whose own model is its list's glove (the boxing gloves) is drawn once, as the glove.
        if (!weaponVisual.RenderStandaloneMesh || !weaponPlan.MainAttachmentTransform.HasValue)
        {
            return;
        }

        var weaponRaw = NpcMeshHelpers.LoadNifRawFromBsa(weaponVisual.MeshPath, meshArchives);
        if (weaponRaw == null)
        {
            return;
        }

        if (weaponPlan.IsOblivionSheathed)
        {
            // The blade and the scabbard are two pieces on the same node; both follow it during the idle.
            var (blade, scabbard) = OblivionSheathedWeaponAttachment.ExtractPlacedModels(weaponPlan,
                weaponRaw.Value.Data, weaponRaw.Value.Info, textureResolver);
            if (blade != null)
            {
                NpcExportSceneBuilder.AddRigidModel(scene, weaponVisual.MeshPath, blade, weaponPlan.FollowBoneName,
                    weaponPlan);
            }

            if (scabbard != null)
            {
                NpcExportSceneBuilder.AddRigidModel(scene,
                    weaponVisual.MeshPath + ":" + OblivionSheathedWeaponAttachment.ScabbardName, scabbard,
                    weaponPlan.FollowBoneName);
            }

            return;
        }

        if (weaponPlan.UseSkinnedMainWeaponWhenPossible &&
            plan.Skeleton != null)
        {
            var extracted = NpcExportSceneBuilder.LoadExtractedNif(weaponVisual.MeshPath, meshArchives);
            if (extracted != null)
            {
                var addedSkinnedMesh = false;
                foreach (var part in extracted.MeshParts)
                {
                    if (part.Skin == null)
                    {
                        continue;
                    }

                    NpcExportSceneBuilder.AddSkinnedPart(
                        scene,
                        part,
                        skeletonContext.NodeIndicesByBoneName,
                        weaponVisual.MeshPath);
                    addedSkinnedMesh = true;
                }

                if (addedSkinnedMesh)
                {
                    return;
                }
            }
        }

        var weaponModel = weaponPlan.RenderOnlyExplicitHolsterAttachmentGroups
            ? null
            : NifGeometryExtractor.Extract(
                weaponRaw.Value.Data,
                weaponRaw.Value.Info,
                textureResolver,
                excludeBlockIndices: weaponPlan.MainWeaponExcludedShapes);
        if (weaponModel != null && weaponModel.HasGeometry)
        {
            if (NpcSkinningResolver.TryResolveModelAttachmentCompensation(
                    weaponRaw.Value.Data,
                    weaponRaw.Value.Info,
                    "Weapon",
                    out var modelAnchorCompensation,
                    out var compensationKind) &&
                NpcSkinningResolver.ShouldApplyWeaponModelAttachmentCompensation(
                    weaponVisual.AttachmentMode,
                    compensationKind))
            {
                NpcRenderHelpers.TransformModel(weaponModel, modelAnchorCompensation);
            }

            NpcRenderHelpers.TransformModel(weaponModel, weaponPlan.MainAttachmentTransform.Value);
            NpcExportSceneBuilder.AddRigidModel(scene, weaponVisual.MeshPath, weaponModel,
                weaponPlan.FollowBoneName ??
                NpcWeaponAttachmentResolver.ResolveHolsterFollowBoneName(
                    weaponPlan.HolsterPose?.ParentOverrideBone,
                    weaponPlan.HolsterPose?.HolsterOverrides,
                    weaponPlan.AttachmentNodeName));
        }

        if (weaponVisual.AttachmentMode != WeaponAttachmentMode.HolsterPose ||
            weaponPlan.HolsterAttachmentGroups.Count == 0 ||
            weaponPlan.HolsterPose == null)
        {
            return;
        }

        var allShapeIndices = NpcSkinningResolver.FindShapeBlockIndices(weaponRaw.Value.Data, weaponRaw.Value.Info);
        foreach (var group in weaponPlan.HolsterAttachmentGroups)
        {
            var groupAttachmentTransform = NpcWeaponAttachmentResolver.ResolveWeaponHolsterAttachmentTransform(
                weaponPlan.HolsterPose,
                group.BoneName);
            if (!groupAttachmentTransform.HasValue)
            {
                Log.Warn(
                    "Export weapon attachment group omitted for NPC 0x{0:X8}: no holster attachment node '{1}' for weapon '{2}'",
                    plan.Appearance.NpcFormId,
                    group.BoneName,
                    weaponVisual.MeshPath);
                continue;
            }

            var groupExcludedShapes = new HashSet<int>(allShapeIndices);
            groupExcludedShapes.ExceptWith(group.ShapeIndices);

            var groupModel = NifGeometryExtractor.Extract(
                weaponRaw.Value.Data,
                weaponRaw.Value.Info,
                textureResolver,
                excludeBlockIndices: groupExcludedShapes,
                animOverrides: weaponPlan.HolsterModelPoseOverrides);
            if (groupModel == null || !groupModel.HasGeometry)
            {
                continue;
            }

            NpcRenderHelpers.TransformModel(groupModel, groupAttachmentTransform.Value);
            NpcExportSceneBuilder.AddRigidModel(scene, $"{weaponVisual.MeshPath}:{group.SourceNodeName}", groupModel,
                NpcWeaponAttachmentResolver.ResolveHolsterFollowBoneName(
                    weaponPlan.HolsterPose.ParentOverrideBone,
                    weaponPlan.HolsterPose.HolsterOverrides,
                    group.BoneName));
        }
    }

    internal static void ApplyBodyEgtMorphs(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgtRenderSource> egtCache,
        ref string? effectiveBodyTex,
        ref string? effectiveHandTex)
    {
        var recipe = FaceGenEngineTextureRecipe.For(npc.Game);
        if (npc.BodyEgtPath != null && npc.BodyTexturePath != null && npc.FaceGenTextureCoeffs != null)
        {
            effectiveBodyTex = NpcMeshHelpers.ApplyBodyEgtMorph(
                npc.BodyEgtPath,
                npc.BodyTexturePath,
                npc.FaceGenTextureCoeffs,
                recipe,
                npc.NpcFormId,
                "upperbody",
                npc.RenderVariantLabel,
                meshArchives,
                textureResolver,
                egtCache) ?? effectiveBodyTex;
        }

        if (npc.LeftHandEgtPath != null && npc.HandTexturePath != null && npc.FaceGenTextureCoeffs != null)
        {
            effectiveHandTex = NpcMeshHelpers.ApplyBodyEgtMorph(
                npc.LeftHandEgtPath,
                npc.HandTexturePath,
                npc.FaceGenTextureCoeffs,
                recipe,
                npc.NpcFormId,
                "lefthand",
                npc.RenderVariantLabel,
                meshArchives,
                textureResolver,
                egtCache) ?? effectiveHandTex;
        }

        if (npc.RightHandEgtPath != null && npc.HandTexturePath != null && npc.FaceGenTextureCoeffs != null)
        {
            _ = NpcMeshHelpers.ApplyBodyEgtMorph(
                npc.RightHandEgtPath,
                npc.HandTexturePath,
                npc.FaceGenTextureCoeffs,
                recipe,
                npc.NpcFormId,
                "righthand",
                npc.RenderVariantLabel,
                meshArchives,
                textureResolver,
                egtCache);
        }
    }

    internal static Dictionary<string, NifAnimationParser.AnimPoseOverride>? LoadAnimationOverrides(
        string skeletonNifPath,
        MeshArchiveSet meshArchives,
        (byte[] Data, NifInfo Info) skeletonRaw,
        string? animOverride)
    {
        var skeletonDirectory = skeletonNifPath.Replace("skeleton.nif", "", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(animOverride))
        {
            var customRaw = NpcMeshHelpers.LoadNifRawFromBsa(skeletonDirectory + animOverride, meshArchives, true);
            if (customRaw != null)
            {
                return NifAnimationParser.ParseIdlePoseOverrides(customRaw.Value.Data, customRaw.Value.Info);
            }
        }

        var idleRaw = NpcMeshHelpers.LoadNifRawFromBsa(
            skeletonDirectory + "locomotion\\mtidle.kf",
            meshArchives,
            true);
        if (idleRaw == null &&
            skeletonDirectory.Contains("_female", StringComparison.OrdinalIgnoreCase))
        {
            idleRaw = NpcMeshHelpers.LoadNifRawFromBsa(
                skeletonDirectory.Replace("_female", "_male", StringComparison.OrdinalIgnoreCase) +
                "locomotion\\mtidle.kf",
                meshArchives,
                true);
        }

        return idleRaw != null
            ? NifAnimationParser.ParseIdlePoseOverrides(idleRaw.Value.Data, idleRaw.Value.Info)
            : NifAnimationParser.ParseIdlePoseOverrides(skeletonRaw.Data, skeletonRaw.Info);
    }

    private static NpcWeaponAttachmentResolver.WeaponHolsterPose? LoadHolsterPose(
        NpcAppearance npc,
        MeshArchiveSet meshArchives)
    {
        if (npc.SkeletonNifPath == null || npc.WeaponVisual?.HolsterProfileKey == null)
        {
            return null;
        }

        var kfRelPath = HasPowerArmorTorso(npc.EquippedItems)
            ? $"PA{npc.WeaponVisual.HolsterProfileKey}Holster.kf"
            : $"{npc.WeaponVisual.HolsterProfileKey}Holster.kf";
        var skeletonDirectory = npc.SkeletonNifPath.Replace("skeleton.nif", "", StringComparison.OrdinalIgnoreCase);
        var holsterRaw = NpcMeshHelpers.LoadNifRawFromBsa(skeletonDirectory + kfRelPath, meshArchives, true);
        if (holsterRaw == null &&
            skeletonDirectory.Contains("_female", StringComparison.OrdinalIgnoreCase))
        {
            holsterRaw = NpcMeshHelpers.LoadNifRawFromBsa(
                skeletonDirectory.Replace("_female", "_male", StringComparison.OrdinalIgnoreCase) + kfRelPath,
                meshArchives,
                true);
        }

        if (holsterRaw == null)
        {
            return null;
        }

        var holsterOverrides = NifAnimationParser.ParseIdlePoseOverrides(holsterRaw.Value.Data, holsterRaw.Value.Info);
        if (holsterOverrides == null || holsterOverrides.Count == 0)
        {
            return null;
        }

        var skeletonRaw = NpcMeshHelpers.LoadNifRawFromBsa(npc.SkeletonNifPath, meshArchives);
        if (skeletonRaw == null)
        {
            return null;
        }

        var baseIdle = LoadAnimationOverrides(npc.SkeletonNifPath, meshArchives, skeletonRaw.Value, null);
        var merged = new Dictionary<string, NifAnimationParser.AnimPoseOverride>(StringComparer.OrdinalIgnoreCase);
        if (baseIdle != null)
        {
            foreach (var (boneName, pose) in baseIdle)
            {
                merged[boneName] = pose;
            }
        }

        foreach (var (boneName, pose) in holsterOverrides)
        {
            merged[boneName] = pose;
        }

        var worldTransforms = NifGeometryExtractor.ExtractNamedBoneTransforms(
            skeletonRaw.Value.Data,
            skeletonRaw.Value.Info,
            merged);
        var parentOverrideBone = NpcSkeletonLoader.TryParseSequenceParentBoneName(holsterRaw.Value.Info);
        return new NpcWeaponAttachmentResolver.WeaponHolsterPose(
            worldTransforms,
            holsterOverrides,
            skeletonRaw.Value.Data,
            skeletonRaw.Value.Info,
            parentOverrideBone);
    }

    private static bool HasPowerArmorTorso(IEnumerable<EquippedItem>? equippedItems)
    {
        return equippedItems != null &&
               equippedItems.Any(item => (item.BipedFlags & 0x04) != 0 && item.IsPowerArmor);
    }
}
