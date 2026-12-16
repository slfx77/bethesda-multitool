using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Orchestrates NPC export scene construction. Body assembly lives in
///     <see cref="NpcExportBodyAssembler" /> and head assembly in
///     <see cref="NpcExportHeadAssembler" />.
/// </summary>
internal static class NpcExportSceneBuilder
{
    private static readonly Logger Log = Logger.Instance;

    internal static GlbScene? Build(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        Dictionary<string, EgtRenderSource> egtCache,
        NpcExportSettings settings)
    {
        var compositionCaches = new NpcCompositionCaches(
            egmCache,
            egtCache,
            new Dictionary<string, NpcCompositionCaches.CachedNpcSkeletonPlan?>(
                StringComparer.OrdinalIgnoreCase));
        var plan = NpcCompositionPlanner.CreatePlan(
            npc,
            meshArchives,
            textureResolver,
            compositionCaches,
            NpcCompositionOptions.From(settings));
        return NpcCompositionExportAdapter.BuildNpc(plan, meshArchives, textureResolver, compositionCaches);
    }

    internal static Dictionary<string, int> AddNodes(
        GlbScene scene,
        IEnumerable<NifExportExtractor.ExtractedNode> nodes,
        GlbNodeKind kind)
    {
        // Share the raw-NIF parent-first builder. NPC skeletons can also store a child before its
        // parent block, and their node identity must survive into the native viewer for animation.
        // Its name index also rejects duplicate names instead of whichever duplicate appeared first.
        return NifExportSceneBuilder.AddNodes(scene, nodes, kind).ByName;
    }

    internal static void AddSkinnedNif(
        GlbScene scene,
        string nifPath,
        MeshArchiveSet meshArchives,
        Dictionary<string, int> nodeIndicesByBoneName,
        Action<RenderableSubmesh>? mutateSubmesh = null,
        string? filterShapeName = null,
        float[]? preSkinMorphDeltas = null,
        Func<string?, bool>? excludeShape = null,
        EquippedItem? alternateTextureSource = null)
    {
        // LoadExtractedNif inlined (with no pre-skin morph target, as it was called from here) so the Fallout 3 /
        // New Vegas armor alternate-texture swap resolves on the same bytes the parts are extracted from.
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(nifPath, meshArchives);
        if (raw == null)
        {
            return;
        }

        var extracted = NifExportExtractor.Extract(raw.Value.Data, raw.Value.Info, filterShapeName: filterShapeName,
            preSkinMorphDeltas: preSkinMorphDeltas);
        var swap = alternateTextureSource is null
            ? FalloutArmorTextureSwap.None
            : FalloutArmorAlternateTexturePolicy.Resolve(raw.Value.Data, raw.Value.Info, alternateTextureSource);

        foreach (var part in extracted.MeshParts)
        {
            if (excludeShape?.Invoke(part.Name) == true)
            {
                continue;
            }

            FalloutArmorAlternateTexturePolicy.Apply(part.Submesh, swap);
            mutateSubmesh?.Invoke(part.Submesh);
            if (part.Skin != null)
            {
                AddSkinnedPart(scene, part, nodeIndicesByBoneName, nifPath);
            }
            else
            {
                AddExtractedRigidPart(scene, part, part.ShapeWorldTransform, nifPath);
            }
        }
    }

    internal static void AddSkinnedPart(
        GlbScene scene,
        NifExportExtractor.ExtractedMeshPart part,
        Dictionary<string, int> nodeIndicesByBoneName,
        string sourceNifPath)
    {
        var jointNodeIndices = new int[part.Skin!.BoneNames.Length];
        for (var index = 0; index < part.Skin.BoneNames.Length; index++)
        {
            if (!nodeIndicesByBoneName.TryGetValue(part.Skin.BoneNames[index], out var jointNodeIndex))
            {
                Log.Warn("Skipping skinned mesh '{0}': missing joint '{1}'", part.Name, part.Skin.BoneNames[index]);
                return;
            }

            jointNodeIndices[index] = jointNodeIndex;
        }

        var submesh = CloneSubmesh(part.Submesh);
        submesh.SourceNifPath = sourceNifPath;
        submesh.BindPosePositions = part.Submesh.BindPosePositions is { } extractedBindPose
            ? (float[])extractedBindPose.Clone()
            : NifGeometryTransformUtils.TransformPositions(
                (float[])part.Submesh.Positions.Clone(),
                part.ShapeWorldTransform);

        scene.MeshParts.Add(new GlbMeshPart
        {
            Name = part.Name,
            Submesh = submesh,
            Skin = new GlbSkinBinding
            {
                JointNodeIndices = jointNodeIndices,
                InverseBindMatrices = part.Skin.InverseBindMatrices,
                PerVertexInfluences = part.Skin.PerVertexInfluences
            }
        });
    }

    /// <summary>
    ///     Adds original Skyrim LE source geometry through the existing skin assembler. Every
    ///     joint must bind explicitly; absent skin/geometry never falls back to a guessed head
    ///     attachment. The baked FaceGen rest and material streams are not regenerated. Headwear takes away what it covers
    ///     of a head.
    /// </summary>
    internal static void AddOriginalSkyrimSkinnedNif(
        GlbScene scene,
        string nifPath,
        MeshArchiveSet meshArchives,
        Dictionary<string, int> nodeIndicesByBoneName,
        EquippedItem? source = null,
        OriginalSkyrimBipedState? biped = null,
        Vector3? bodyTint = null,
        SkyrimActorSourceProfile sourceProfile = SkyrimActorSourceProfile.OriginalSkyrim,
        SkyrimActorHeadwear? headwear = null)
    {
        // LoadBipedParts loads occupied models only. At an admitted model's own slot,
        // HideShowSkinParts' own-slot shortcut already has the same model identity.
        if (source is not null && biped is not null && !biped.IsModelSelected(source))
        {
            return;
        }
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(nifPath, meshArchives)
            ?? throw new InvalidDataException($"Required Skyrim actor source is unavailable: {nifPath}");
        SkyrimActorSource.Require(raw.Info, nifPath, sourceProfile);
        raw = SkyrimModelStart.Apply(nifPath, raw, meshArchives.Selection);
        var sse = sourceProfile == SkyrimActorSourceProfile.SkyrimSpecialEdition;
        var sseInterior = sse && source?.SkyrimArmature is { RequiredCompanionPath: not null, AuthoredWeight: > 0f and < 100f };
        if (sse && source?.SkyrimArmature is { NormalizedWeight: not null, AuthoredWeight: null })
        {
            throw new NotSupportedException("SSE interior body weights require the original actor weight.");
        }
        NifExportExtractor.ExtractedScene? companionScene = null;
        byte[]? companionBytes = null;
        BethesdaMultitool.Core.Formats.Nif.Parser.NifInfo? companionInfo = null;
        if (source?.SkyrimArmature is { RequiredCompanionPath: { } companion } armature)
        {
            // LoadBipedParts loads both authored endpoints before cloning either exact endpoint.
            var other = NpcMeshHelpers.LoadNifRawFromBsa(companion, meshArchives)
                ?? throw new InvalidDataException($"Required Skyrim weight companion is unavailable: {companion}");
            SkyrimActorSource.Require(other.Info, companion, sourceProfile);
            if (armature.NormalizedWeight is not null || sseInterior)
            {
                companionBytes = other.Data;
                companionInfo = other.Info;
                companionScene = NifExportExtractor.Extract(other.Data, other.Info, preserveDismemberPartitions: true);
            }
        }
        var extracted = NifExportExtractor.Extract(raw.Data, raw.Info, preserveDismemberPartitions: true);
        if (extracted.MeshParts.Count == 0)
        {
            throw new InvalidDataException($"Required Skyrim actor source has no supported geometry: {nifPath}");
        }
        if (sseInterior || source?.SkyrimArmature?.NormalizedWeight is not null)
        {
            if (companionBytes is null || companionInfo is null || companionScene is null)
            {
                throw new InvalidDataException($"Intermediate Skyrim body weight has no prepared companion: {nifPath}");
            }
            extracted = sse
                ? SkyrimSeBodyMorph.Apply(raw.Data, raw.Info, extracted, companionBytes, companionInfo, companionScene,
                    source!.SkyrimArmature!.AuthoredWeight!.Value)
                : OriginalSkyrimBodyMorph.Apply(raw.Data, raw.Info, extracted, companionBytes, companionInfo, companionScene,
                    source!.SkyrimArmature!.NormalizedWeight!.Value);
        }

        if (source?.SkyrimArmature is { AlternateTextures.Count: > 0 } selectedArmature)
        {
            extracted = OriginalSkyrimAlternateTexturePolicy.Apply(raw.Data, raw.Info, extracted,
                selectedArmature.AlternateTextures);
            // A complete authored texture-set cull is valid and must not enter the rigid-shield route.
            if (extracted.MeshParts.Count == 0) return;
        }

        if (source is not null && extracted.MeshParts.All(part => part.Skin is null))
        {
            OriginalSkyrimShieldAttachment.Add(scene, raw.Data, raw.Info, extracted, nifPath,
                source, nodeIndicesByBoneName);
            return;
        }
        var joints = new Dictionary<string, int>(nodeIndicesByBoneName, nodeIndicesByBoneName.Comparer);
        var visible = new List<NifExportExtractor.ExtractedMeshPart>();
        var sseMaterial = sse ? new SkyrimSeActorMaterial(raw.Data, raw.Info) : null;
        foreach (var part in extracted.MeshParts)
        {
            if (part.Skin is null)
            {
                throw new NotSupportedException($"Skyrim actor part has no explicit skin binding: {nifPath} / {part.Name}");
            }
            AddOwnBones(scene, extracted, part.Skin, joints);
            IReadOnlyList<OriginalSkyrimBipedState.PartitionSelection> selections = source is not null && biped is not null
                ? biped.SelectPartitions(raw.Data, raw.Info, part.Submesh, source, part.Skin)
                : [new OriginalSkyrimBipedState.PartitionSelection(
                    headwear?.Show(part, nifPath, raw.Data, raw.Info) ?? part.Submesh.Triangles, source?.SkyrimArmature?.TextureSet)];
            foreach (var selection in selections)
            {
                if (selection.Triangles.Length == 0)
                {
                    continue;
                }
                var selectedPart = new NifExportExtractor.ExtractedMeshPart
                {
                    Name = part.Name, Skin = part.Skin,
                    ShapeLocalTransform = part.ShapeLocalTransform, ShapeWorldTransform = part.ShapeWorldTransform,
                    ParentNodeBlockIndex = part.ParentNodeBlockIndex,
                    Submesh = RenderableSubmeshCloner.DeepCloneWithTriangles(
                        sseMaterial?.Prepare(part.Submesh) ?? part.Submesh, selection.Triangles)
                };
                OriginalSkyrimSkinMaterialPolicy.Apply(selectedPart.Submesh, selection.TextureSet, bodyTint, sourceProfile);
                SkyrimEffectLook.Apply(selectedPart.Submesh);
                visible.Add(selectedPart);
            }
        }
        foreach (var part in visible)
        {
            AddSkinnedPart(scene, part, joints, nifPath);
        }
    }

    /// <summary>
    ///     Hangs the bones that only the piece has, such as one of the horker's, on the root of the scene, each at the place it
    ///     has in the piece (BipedAnim::AttachSkinnedObject attaches a bone that the skeleton does not have to the actor's root).
    /// </summary>
    private static void AddOwnBones(GlbScene scene, NifExportExtractor.ExtractedScene piece,
        NifExportExtractor.ExtractedSkinBinding skin, Dictionary<string, int> joints)
    {
        for (var index = 0; index < skin.BoneNames.Length; index++)
        {
            var bone = skin.BoneNames[index];
            if (joints.ContainsKey(bone))
            {
                continue;
            }
            var own = piece.Nodes.FirstOrDefault(node => node.BlockIndex == skin.BoneBlockIndices[index])
                ?? throw new InvalidDataException($"Skyrim actor part references a bone without a place: '{bone}'.");
            joints.Add(bone, scene.AddNode(bone, GlbScene.RootNodeIndex, own.LocalTransform, own.LocalTransform, GlbNodeKind.Attachment));
        }
    }

    /// <summary>Adds one extracted rigid part to the scene.</summary>
    /// <param name="followBoneName">The skeleton bone the part was placed on, recorded for an animated preview.</param>
    internal static void AddExtractedRigidPart(
        GlbScene scene,
        NifExportExtractor.ExtractedMeshPart part,
        Matrix4x4 worldTransform,
        string label,
        string? followBoneName = null)
    {
        var rigidSubmesh = CloneSubmesh(part.Submesh);
        rigidSubmesh.SourceNifPath = label;
        NpcRenderHelpers.TransformSubmesh(rigidSubmesh, worldTransform);
        AddRigidSubmesh(scene, label, rigidSubmesh, followBoneName);
    }

    /// <summary>Adds one rigid model to the scene.</summary>
    /// <param name="followBoneName">The skeleton bone the model was placed on, for an animated preview.</param>
    internal static void AddRigidModel(GlbScene scene, string label, NifRenderableModel model,
        string? followBoneName = null, NpcWeaponCompositionPlan? weaponPlan = null)
    {
        foreach (var submesh in model.Submeshes)
        {
            var copy = CloneSubmesh(submesh);
            copy.SourceNifPath = label;
            AddRigidSubmesh(scene, label, copy, followBoneName, weaponPlan?.GetWeaponStorageForShape(copy.SourceBlockIndex));
        }
    }

    /// <summary>
    ///     Adds a rigid submesh already baked into world space, hung from its own identity root-level node. The
    ///     follow bone is metadata only: it changes no node, transform or part order.
    /// </summary>
    internal static void AddRigidSubmesh(GlbScene scene, string label, RenderableSubmesh submesh,
        string? followBoneName = null, OblivionWeaponStorageBinding? weaponStorage = null)
    {
        submesh.SourceNifPath ??= label;
        var nodeIndex = scene.AddNode(
            $"{Path.GetFileNameWithoutExtension(label)}_{scene.MeshParts.Count}",
            GlbScene.RootNodeIndex,
            Matrix4x4.Identity,
            Matrix4x4.Identity,
            GlbNodeKind.Attachment);
        scene.MeshParts.Add(new GlbMeshPart
        {
            Name = Path.GetFileNameWithoutExtension(label),
            NodeIndex = nodeIndex,
            Submesh = submesh,
            FollowBoneName = followBoneName,
            OblivionWeaponStorage = weaponStorage
        });
    }

    internal static NifExportExtractor.ExtractedScene? LoadExtractedNif(
        string nifPath,
        MeshArchiveSet meshArchives,
        string? filterShapeName = null,
        float[]? preSkinMorphDeltas = null,
        NifPreSkinMorphTarget? preSkinMorphTarget = null)
    {
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(nifPath, meshArchives);
        return raw == null
            ? null
            : NifExportExtractor.Extract(raw.Value.Data, raw.Value.Info, filterShapeName: filterShapeName,
                preSkinMorphDeltas: preSkinMorphDeltas,
                preSkinMorphTarget: preSkinMorphTarget);
    }

    internal static RenderableSubmesh CloneSubmesh(RenderableSubmesh submesh)
    {
        return RenderableSubmeshCloner.DeepClone(submesh);
    }

    /// <summary>
    ///     Working state while building an NPC's GLB skeleton: the scene, bone transforms, optional pose deltas, and
    ///     bone-name-to-node-index map.
    /// </summary>
    internal sealed record SkeletonContext(
        GlbScene Scene,
        Dictionary<string, Matrix4x4> BoneTransforms,
        Dictionary<string, Matrix4x4>? PoseDeltas,
        Dictionary<string, int> NodeIndicesByBoneName,
        SkyrimActorSourceProfile SourceProfile = SkyrimActorSourceProfile.OriginalSkyrim);
}
