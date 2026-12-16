using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>Snapshot of one native scene node; indices remain identical to the source scene.</summary>
internal sealed record DecodedBethesdaViewerNode12(
    string Name,
    string? LookupName,
    int? SourceBlockIndex,
    int? ParentIndex,
    Matrix4x4 LocalTransform,
    Matrix4x4 WorldTransform,
    BethesdaViewerNodeRole Role);

/// <summary>
///     Joint-indexed skin retained beside the decoded GPU payload. It deliberately does not coerce
///     the viewer node graph into <see cref="NifSubmeshSkin" />, whose indices address a
///     different placed-mesh animation rig.
/// </summary>
internal sealed record DecodedBethesdaViewerSkinBinding12(
    int[] JointNodeIndices,
    Matrix4x4[] InverseBindMatrices,
    (int BoneIdx, float Weight)[][] PerVertexInfluences);

/// <summary>
///     Bethesda semantics that the existing placed-reference <see cref="DecodedSubmesh12" /> does
///     not need. Keeping these explicit and viewer-only avoids changing the persistent cache schema
///     while retaining NPC appearance, sky, inspection, and animation-ready seam state.
/// </summary>
internal sealed record DecodedBethesdaViewerSubmeshSemantics12(
    string? ShapeName,
    NifShaderTextureMetadata? ShaderMetadata,
    bool UseVertexColors,
    bool UseVertexAlphaForOpacity,
    NifAlphaRenderMode NativeAlphaRenderMode,
    (float R, float G, float B)? MaterialDiffuse,
    bool IsEyeEnvmap,
    float EyeEnvironmentMapScale,
    int RenderOrder,
    (float R, float G, float B)? TintColor,
    bool IsFaceGen,
    (float R, float G, float B) SubsurfaceColor,
    (float R, float G, float B)? AnimatedEmissiveColor,
    (float R, float G, float B)? EmissiveColor,
    float[]? BindPosePositions,
    string? SourceNifPath,
    SkyObjectType? SkyType,
    byte[]? AuthoredSkyVertexColors,
    ClassicSkinAuthoredAlbedo? AuthoredSkinAlbedo = null,
    bool HasReviewedOblivionEyeSource = false,
    NifLocalBounds? OblivionEyeBounds = null);

/// <summary>One stable scene mesh-part index and its GPU-ready/reference-native payloads.</summary>
internal sealed record DecodedBethesdaViewerMeshPart12(
    string Name,
    int? NodeIndex,
    DecodedSubmesh12 Submesh,
    DecodedBethesdaViewerSubmeshSemantics12 NativeSemantics,
    DecodedBethesdaViewerSkinBinding12? Skin);

/// <summary>Animation-time cross-mesh seam addresses, deep-copied from the scene.</summary>
internal sealed record DecodedBethesdaViewerBoundaryStitchGroup12(
    BethesdaViewerMeshVertexIndex[] Vertices);

/// <summary>
///     Pure CPU result consumed by the future native D3D12 viewport materializer. <see cref="Mesh" />
///     is the existing decoded-mesh payload in stable mesh-part order; the parallel scene collections
///     retain node, skin, animation, resource, and Bethesda-only material semantics that a placed
///     world reference does not carry.
/// </summary>
internal sealed record DecodedBethesdaViewerScene12(
    int ContractVersion,
    string SourceLabel,
    BethesdaViewerScenePurpose Purpose,
    BethesdaGame Game,
    BethesdaViewerBounds? Bounds,
    IReadOnlyList<string> TextureSourcePaths,
    IReadOnlyDictionary<string, DecodedTexture> GeneratedTextures,
    IReadOnlyList<DecodedBethesdaViewerNode12> Nodes,
    IReadOnlyList<DecodedBethesdaViewerMeshPart12> MeshParts,
    IReadOnlyList<BethesdaViewerAnimationClip> AnimationClips,
    IReadOnlyList<DecodedBethesdaViewerBoundaryStitchGroup12> BoundaryStitchGroups,
    DecodedNifMesh12 Mesh, AssetSourcePlan? TexturePlan = null,
    BethesdaViewerHavokAnimation? InitialHavokPose = null,
    int? RestMeshPartCount = null,
    BethesdaGhostLook? GhostLook = null);

/// <summary>
///     Converts the renderer-neutral native scene into the established D3D12 CPU payload without
///     creating devices, command lists, archive handles, or GPU resources.
/// </summary>
internal static class BethesdaViewerSceneDecoder12
{
    private static readonly Logger Log = Logger.Instance;

    internal static DecodedBethesdaViewerScene12 Decode(BethesdaViewerScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.ContractVersion != BethesdaViewerScene.CurrentContractVersion)
        {
            throw new NotSupportedException(
                $"Bethesda viewer scene contract v{scene.ContractVersion} is not supported.");
        }

        if (scene.RestMeshPartCount is { } restCount)
        {
            if (restCount <= 0 || restCount > scene.MeshParts.Count ||
                scene.Purpose != BethesdaViewerScenePurpose.ClassicMesh || scene.InitialHavokPose is not null ||
                scene.BoundaryStitchGroups.Count != 0 ||
                scene.AnimationClips.Any(clip => clip.MeshFrames is null) ||
                scene.MeshParts.Any(part => part.Skin is not null || part.Submesh.ParticleRuntime is not null ||
                    string.Equals(part.Submesh.DiffuseTexturePath, RenderableSubmesh.WaterSurfaceTexturePath,
                        StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Discrete frames require a rest range and ordinary static classic mesh parts.");
        }
        else if (scene.AnimationClips.Any(clip => clip.MeshFrames is not null))
        {
            throw new InvalidDataException("Discrete mesh frames require a rest range.");
        }

        var nodes = scene.Nodes
            .Select(static node => new DecodedBethesdaViewerNode12(
                node.Name,
                node.LookupName,
                node.SourceBlockIndex,
                node.ParentIndex,
                node.LocalTransform,
                node.WorldTransform,
                node.Role))
            .ToArray();

        // Never filter empty parts here: animation morph tracks and boundary-stitch groups address
        // scene mesh-part indices, so compacting the list would silently retarget those indices.
        var parts = new DecodedBethesdaViewerMeshPart12[scene.MeshParts.Count];
        var decodedSubmeshes = new DecodedSubmesh12[scene.MeshParts.Count];
        var containsParticleSource = false;
        for (var index = 0; index < scene.MeshParts.Count; index++)
        {
            var part = scene.MeshParts[index];
            var native = part.Submesh;
            var decoded = ReferenceSubmeshDecoder12.Decode(
                native,
                new ReferenceSubmeshDecodeOptions12(
                    native.DiffuseTexturePath,
                    native.NormalMapTexturePath,
                    IncludeParticleRuntime: true,
                    Flipbook: native.Flipbook?.Snapshot(),
                    UseModelSpaceNormals: native.ShaderMetadata?.UsesSkyrimSeModelSpaceNormals == true));
            if (native.ShaderMetadata is
                {
                    OriginalSkyrimHairTint: { } hairTint,
                    OriginalSkyrimLighting: { } lighting,
                    ShaderFlags: { } flags1,
                    ShaderFlags2: { } flags2
                } && NifSkyrimShaderTechnique.Select(flags1, flags2, lighting.Glossiness,
                    lighting.SpecularColor, lighting.SpecularStrength, part.Skin is not null).UniqueFeature ==
                NifSkyrimShaderTechnique.Hair)
            {
                // Bind only the assembled native scene. The separate persistent world-mesh
                // payload has no authored hair material arm and keeps its existing contract.
                decoded = decoded with { OriginalSkyrimHairTint = hairTint };
            }
            else if (native.ShaderMetadata is
            {
                SkyrimSeActorLighting: { HairTint: { } sseHairTint } sseLighting,
                ShaderFlags: { } sseFlags1,
                ShaderFlags2: { } sseFlags2
            } && NifSkyrimShaderTechnique.Select(sseFlags1, sseFlags2, sseLighting.Glossiness,
                    sseLighting.SpecularColor, sseLighting.SpecularStrength, part.Skin is not null).UniqueFeature ==
                NifSkyrimShaderTechnique.Hair)
            {
                // Explicit actor-only K5/TESV shader-math reuse; the source descriptor remains BS100.
                decoded = decoded with { OriginalSkyrimHairTint = sseHairTint };
            }
            decoded = WithSkyrimGlow(WithClassicReflection(decoded, native.ShaderMetadata), native.ShaderMetadata);
            if (OnlyBendsThePicture(native))
            {
                decoded = decoded with { Indices = [] };
            }

            decodedSubmeshes[index] = decoded;
            containsParticleSource |= native.ParticleRuntime is not null;
            parts[index] = new DecodedBethesdaViewerMeshPart12(
                part.Name,
                part.NodeIndex,
                decoded,
                SnapshotNativeSemantics(scene.Purpose, native),
                SnapshotSkin(part.Skin));
        }

        var generatedTextures = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, texture) in scene.GeneratedTextures)
        {
            // BethesdaViewerScene already owns a deep immutable snapshot. The decoded scene copies
            // dictionary ownership while intentionally sharing those read-only texture descriptors.
            generatedTextures.Add(path, texture);
        }

        var stitchGroups = scene.BoundaryStitchGroups
            .Select(static group => new DecodedBethesdaViewerBoundaryStitchGroup12(
                (BethesdaViewerMeshVertexIndex[])group.Vertices.Clone()))
            .ToArray();
        var mesh = new DecodedNifMesh12(
            decodedSubmeshes,
            ContainsParticleSource: containsParticleSource);
        var animationClips = SnapshotValidAnimationClips(
            scene.AnimationClips,
            nodes.Length,
            parts,
            scene.BoundaryStitchGroups.Count != 0,
            scene.SourceLabel);

        if (scene.InitialHavokPose is { } initial &&
            (!initial.IsInitialPose || initial.NodeCount != nodes.Length))
        {
            throw new InvalidDataException("The initial HKX pose must retain its exact prepared native graph.");
        }

        return new DecodedBethesdaViewerScene12(
            scene.ContractVersion,
            scene.SourceLabel,
            scene.Purpose,
            scene.Game,
            scene.Bounds,
            scene.TextureSourcePaths.ToArray(),
            generatedTextures,
            nodes,
            parts,
            animationClips,
            stitchGroups,
            mesh, scene.TexturePlan, scene.InitialHavokPose, scene.RestMeshPartCount, scene.GhostLook);
    }

    /// <summary>Adds the glow of a Skyrim surface. Skin uses the same constants for its own numbers, so it keeps those.</summary>
    private static DecodedSubmesh12 WithSkyrimGlow(DecodedSubmesh12 decoded, NifShaderTextureMetadata? metadata)
    {
        if (decoded.OriginalSkyrimSkin is not null)
        {
            return decoded with { BgsmEmissionColor = Vector3.Zero, BgsmGlowMapTexturePath = null, EmissionTakesColor = false };
        }

        return metadata?.SkyrimGlow is { } glow && !decoded.IsEmissive
            ? decoded with { BgsmEmissionColor = glow.Color, BgsmGlowMapTexturePath = glow.TexturePath, EmissionTakesColor = true }
            : decoded;
    }

    /// <summary>
    ///     Adds the Fallout 3, New Vegas and Skyrim environment pass of a material. The viewer's scenes share their
    ///     extractor with the exports, which state no reflection, so only the native scene binds it.
    /// </summary>
    private static DecodedSubmesh12 WithClassicReflection(DecodedSubmesh12 decoded, NifShaderTextureMetadata? metadata)
    {
        if (metadata?.SkyrimEyes is { } eyes && NifClassicEnvironmentMapPolicy.ResolveEyes(metadata) is { } gleam)
        {
            return Reflecting(decoded, gleam) with
            {
                Vertices = BethesdaViewerSkyrimEyes12.Aim(decoded.Vertices.AsSpan(), eyes),
                ReflectsAroundEyeball = true
            };
        }

        return decoded.ClassicEnvironmentMapTexturePath is null &&
               NifClassicEnvironmentMapPolicy.Resolve(metadata) is { } reflection
            ? Reflecting(decoded, reflection)
            : decoded;

        static DecodedSubmesh12 Reflecting(DecodedSubmesh12 decoded, NifClassicEnvironmentMapMaterial reflection) =>
            decoded with
            {
                ClassicEnvironmentMapTexturePath = reflection.CubeMapTexturePath,
                ClassicEnvironmentMaskTexturePath = reflection.MaskTexturePath,
                ClassicEnvironmentMapScale = reflection.Scale,
                ClassicEnvironmentMapUsesWindowReflection = reflection.UsesWindowReflection,
                ClassicEnvironmentMapTakesLight = reflection.TakesSurfaceLight
            };
    }

    /// <summary>
    ///     True for a shape that only bends the picture behind it, such as the hot air below a Mister Handy. The viewer
    ///     has no pass for that, and the world view leaves these shapes out too. The part stays in the list without
    ///     triangles, because animation tracks address parts by index.
    /// </summary>
    private static bool OnlyBendsThePicture(RenderableSubmesh native)
    {
        return NifRefractionShapePolicy.ShouldSkipUnsupportedDistortion(
            NifRefractionShapePolicy.Fallout4BsVersion, native.ShaderMetadata, native.DiffuseTexturePath);
    }

    private static BethesdaViewerAnimationClip[] SnapshotValidAnimationClips(
        IEnumerable<BethesdaViewerAnimationClip> sourceClips,
        int nodeCount,
        DecodedBethesdaViewerMeshPart12[] parts,
        bool hasBoundaryStitchGroups,
        string sourceLabel)
    {
        var snapshots = new List<BethesdaViewerAnimationClip>();
        foreach (var source in sourceClips)
        {
            try
            {
                if (!BethesdaViewerAnimationValidator.TryValidate(
                        source,
                        nodeCount,
                        parts.Length,
                        out var validationError))
                {
                    if (source.HavokAnimation is not null)
                    {
                        throw new InvalidDataException($"Explicit HKX animation is invalid: {validationError}.");
                    }
                    Log.Warn(
                        "BethesdaViewerSceneDecoder12: animation clip in '{0}' was ignored: {1}.",
                        sourceLabel,
                        validationError);
                    continue;
                }

                if (source.GeometryMorphTracks is { Length: > 0 } geometryMorphs &&
                    (hasBoundaryStitchGroups || geometryMorphs.Any(track =>
                        parts[track.MeshPartIndex].Skin is not null ||
                        !BethesdaViewerGeometryMorphPolicy.MatchesBase(
                            track.Morph, parts[track.MeshPartIndex].Submesh.Vertices))))
                {
                    Log.Warn(
                        "BethesdaViewerSceneDecoder12: geometry morph in '{0}' has an invalid decoded vertex binding.",
                        sourceLabel);
                    continue;
                }

                snapshots.Add(SnapshotAnimationClip(source));
            }
            catch (Exception ex) when (source.HavokAnimation is null && ex is not OutOfMemoryException and
                                           not StackOverflowException and
                                           not OperationCanceledException)
            {
                Log.Warn(
                    "BethesdaViewerSceneDecoder12: malformed optional animation in '{0}' was ignored: {1}.",
                    sourceLabel,
                    ex.Message);
            }
        }

        return snapshots.ToArray();
    }

    private static BethesdaViewerAnimationClip SnapshotAnimationClip(
        BethesdaViewerAnimationClip source)
    {
        var nodeTracks = source.NodeTracks
            .Select(static track => new BethesdaViewerNodeAnimationTrack(
                track.NodeIndex,
                track.Frequency,
                track.Phase,
                track.RotationInterpolation,
                (BethesdaViewerQuaternionKey[])track.RotationKeys.Clone(),
                track.TranslationInterpolation,
                (BethesdaViewerVector3Key[])track.TranslationKeys.Clone(),
                track.ScaleInterpolation,
                (BethesdaViewerFloatKey[])track.ScaleKeys.Clone(),
                track.EulerXKeys is null
                    ? null
                    : (BethesdaViewerFloatKey[])track.EulerXKeys.Clone(),
                track.EulerYKeys is null
                    ? null
                    : (BethesdaViewerFloatKey[])track.EulerYKeys.Clone(),
                track.EulerZKeys is null
                    ? null
                    : (BethesdaViewerFloatKey[])track.EulerZKeys.Clone(),
                SnapshotBsplineTransform(track.BsplineTransform)))
            .ToArray();
        var morphTracks = source.MorphWeightTracks
            .Select(static track => new BethesdaViewerMorphWeightTrack(
                track.MeshPartIndex,
                (string[])track.TargetNames.Clone(),
                track.Frequency,
                track.Phase,
                track.Interpolation,
                track.Keys
                    .Select(static key => new BethesdaViewerMorphWeightKey(
                        key.Time,
                        (float[])key.Weights.Clone()))
                    .ToArray()))
            .ToArray();

        return new BethesdaViewerAnimationClip(
            source.Name,
            source.StartTime,
            source.EndTime,
            source.Loops,
            nodeTracks,
            morphTracks,
            (BethesdaViewerTextKey[])source.TextKeys.Clone(),
            source.PingPongs,
            source.GeometryMorphTracks?.Select(static track => track with
            {
                Morph = track.Morph.Snapshot()
            }).ToArray(), source.HavokAnimation) { WeaponPose = source.WeaponPose, MeshFrames = source.MeshFrames };
    }

    private static NifBsplineTransformData? SnapshotBsplineTransform(NifBsplineTransformData? source)
    {
        return source is null
            ? null
            : source with
            {
                TranslationControlPoints = source.TranslationControlPoints?.ToArray(),
                RotationControlPoints = source.RotationControlPoints?.ToArray(),
                ScaleControlPoints = source.ScaleControlPoints?.ToArray()
            };
    }

    private static DecodedBethesdaViewerSubmeshSemantics12 SnapshotNativeSemantics(
        BethesdaViewerScenePurpose purpose,
        RenderableSubmesh source)
    {
        // Shader metadata and controller/runtime objects are extracted descriptor graphs shared by
        // the established decoded payload. Mutable geometry/bind arrays remain separately owned.
        return new DecodedBethesdaViewerSubmeshSemantics12(
            source.ShapeName,
            source.ShaderMetadata,
            source.UseVertexColors,
            source.UseVertexAlphaForOpacity,
            NifAlphaClassifier.Classify(source, null).RenderMode,
            source.MaterialDiffuse,
            source.IsEyeEnvmap,
            source.EnvMapScale,
            source.RenderOrder,
            source.TintColor,
            source.IsFaceGen,
            source.SubsurfaceColor,
            source.AnimatedEmissiveColor,
            source.EmissiveColor,
            source.BindPosePositions is null ? null : (float[])source.BindPosePositions.Clone(),
            source.SourceNifPath,
            source.SkyType,
            BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(purpose, source.SkyType) &&
            source.VertexColors is { } skyVertexColors
                ? (byte[])skyVertexColors.Clone()
                : null,
            source.AuthoredSkinAlbedo,
            source.HasReviewedOblivionEyeSource,
            source.OblivionEyeBounds);
    }

    private static DecodedBethesdaViewerSkinBinding12? SnapshotSkin(BethesdaViewerSkinBinding? source)
    {
        if (source is null)
        {
            return null;
        }

        var influences = new (int BoneIdx, float Weight)[source.PerVertexInfluences.Length][];
        for (var index = 0; index < influences.Length; index++)
        {
            influences[index] = ((int BoneIdx, float Weight)[])source.PerVertexInfluences[index].Clone();
        }

        return new DecodedBethesdaViewerSkinBinding12(
            (int[])source.JointNodeIndices.Clone(),
            (Matrix4x4[])source.InverseBindMatrices.Clone(),
            influences);
    }
}
