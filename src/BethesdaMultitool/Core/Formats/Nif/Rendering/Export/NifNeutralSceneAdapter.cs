using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Snapshots an assembled <see cref="GlbScene" /> as a shared <see cref="SceneDocument" />, or reports the
///     Bethesda capability that keeps <see cref="GlbWriter" /> responsible for it.
/// </summary>
/// <remarks>
///     <para>
///         This sits at the <see cref="GlbWriter" /> boundary rather than in front of it, so it observes the same
///         prepared geometry the native writer does. It reuses the writer's winding, normal and no-draw rules
///         instead of restating them, which is what makes the neutral and native paths provably agree rather than
///         agree by inspection.
///     </para>
///     <para>
///         <b>Everything crosses the Z-up to Y-up basis.</b> Positions, normals, tangent directions, node local
///         transforms and every inverse bind matrix pass through <see cref="GltfCoordinateAdapter" />. An earlier
///         attempt adapted the writer's <i>input</i> and skipped this, which is a silent 90-degree rotation on
///         every export; that attempt is kept under <c>docs/failed-attempts/</c>.
///     </para>
///     <para>
///         Per-vertex skin influences are carried in full. The native writer caps them at four through its packed
///         joint vertex; <see cref="SceneSkinInfluences" /> has no such limit, so this path is strictly more
///         faithful on that axis and must not be written down to match the cap.
///     </para>
/// </remarks>
internal static class NifNeutralSceneAdapter
{
    /// <summary>Copies an eligible scene or reports the Bethesda capability that requires the existing writer.</summary>
    /// <param name="source">The assembled scene graph, already prepared by the exporter.</param>
    /// <param name="textureResolver">Resolves the same source textures and material policy used by the native writer.</param>
    /// <param name="name">The document label, normally the source stem.</param>
    /// <param name="scene">The neutral snapshot when this returns true.</param>
    /// <param name="unsupportedReason">The declining capability when this returns false.</param>
    /// <param name="cancellationToken">Cancels a large graph walk.</param>
    /// <returns>True when the scene was snapshotted; false when the native writer retains it.</returns>
    internal static bool TryAdapt(
        GlbScene source,
        NifTextureResolver textureResolver,
        string name,
        [NotNullWhen(true)] out SceneDocument? scene,
        out string? unsupportedReason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(name);
        cancellationToken.ThrowIfCancellationRequested();

        scene = null;
        unsupportedReason = UnsupportedReason(source, textureResolver, cancellationToken);
        if (unsupportedReason is not null) return false;

        var preparedCache = new Dictionary<NifMaterialCacheKey, NifPreparedMaterial>();
        var preparedBySubmesh = new Dictionary<RenderableSubmesh, NifPreparedMaterial>(ReferenceEqualityComparer.Instance);
        foreach (var part in Drawable(source, textureResolver))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var projection = StarfieldGlbVertexLerpProjection.Resolve(part.Submesh);
            if (projection.IsUnsupported || projection.RequiresViewerShader)
            {
                unsupportedReason = "A specialized vertex-color projection retains the native material writer.";
                return false;
            }
            var prepared = NifMaterialPreparation.Prepare(part.Submesh, textureResolver, preparedCache, projection);
            cancellationToken.ThrowIfCancellationRequested();
            if (PreparedMaterialReason(prepared) is { } reason)
            {
                unsupportedReason = reason;
                return false;
            }
            preparedBySubmesh[part.Submesh] = prepared;
        }

        // One mesh per owning node holding that node's parts as primitives. Grouping by node rather than
        // emitting a mesh per part keeps a node that draws several submeshes a single instance, which is
        // what the hierarchy means.
        var partsByNode = new SortedDictionary<int, List<GlbMeshPart>>();
        foreach (var part in Drawable(source, textureResolver))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!partsByNode.TryGetValue(part.NodeIndex!.Value, out var list))
            {
                list = [];
                partsByNode[part.NodeIndex.Value] = list;
            }

            list.Add(part);
        }

        var images = new List<SceneImage>();
        var samplers = new List<SceneSampler>();
        var materials = new List<SceneMaterial>();
        var imageByIdentity = new Dictionary<NifPreparedImage, int>(ReferenceEqualityComparer.Instance);
        var materialByKey = new Dictionary<NifMaterialCacheKey, int>();
        var meshes = new List<SceneMesh>(partsByNode.Count);
        var skins = new List<SceneSkin>();
        var meshIndexByNode = new Dictionary<int, int>(partsByNode.Count);
        var skinIndexByNode = new Dictionary<int, int>();

        foreach (var entry in partsByNode)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nodeIndex = entry.Key;
            var primitives = new List<ScenePrimitive>(entry.Value.Count);
            foreach (var part in entry.Value)
            {
                cancellationToken.ThrowIfCancellationRequested();
                GlbWriter.NormalizeWinding(part.Submesh);
                var prepared = preparedBySubmesh[part.Submesh];
                var materialIndex = Material(prepared, images, samplers, materials,
                    imageByIdentity, materialByKey, cancellationToken);
                primitives.Add(Primitive(part, prepared, materialIndex, cancellationToken));

                if (part.Skin is { } binding && !skinIndexByNode.ContainsKey(nodeIndex))
                {
                    skinIndexByNode[nodeIndex] = skins.Count;
                    skins.Add(new SceneSkin(
                        part.Name,
                        binding.JointNodeIndices,
                        binding.InverseBindMatrices.Select(GltfCoordinateAdapter.ConvertMatrix),
                        GlbScene.RootNodeIndex));
                }
            }

            meshIndexByNode[nodeIndex] = meshes.Count;
            meshes.Add(new SceneMesh(source.Nodes[nodeIndex].Name, primitives));
        }

        var nodes = Nodes(source, meshIndexByNode, skinIndexByNode, cancellationToken);
        scene = new SceneDocument(
            "nif",
            name,
            [new SceneDefinition(name, [GlbScene.RootNodeIndex])],
            nodes,
            meshes,
            materials,
            images,
            samplers,
            skins: skins);
        SceneValidation.Validate(scene, cancellationToken);
        return true;
    }

    /// <summary>Enumerates the parts the native writer would draw, applying its own no-draw rule.</summary>
    private static List<GlbMeshPart> Drawable(GlbScene source, NifTextureResolver textureResolver)
    {
        var drawable = new List<GlbMeshPart>(source.MeshParts.Count);
        foreach (var part in source.MeshParts)
        {
            if (part.Submesh.TriangleCount == 0 || part.Submesh.VertexCount == 0) continue;
            if (GlbWriter.ShouldSkipStarfieldNoDrawSubmesh(part.Submesh, textureResolver)) continue;
            drawable.Add(part);
        }

        return drawable;
    }

    /// <summary>Mirrors the source hierarchy, inverting parent pointers into ordered child lists.</summary>
    private static SceneNode[] Nodes(
        GlbScene source,
        Dictionary<int, int> meshIndexByNode,
        Dictionary<int, int> skinIndexByNode,
        CancellationToken cancellationToken)
    {
        var children = new List<int>[source.Nodes.Count];
        for (var index = 0; index < source.Nodes.Count; index++) children[index] = [];
        for (var index = 0; index < source.Nodes.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (source.Nodes[index].ParentIndex is { } parent && (uint)parent < (uint)source.Nodes.Count)
            {
                children[parent].Add(index);
            }
        }

        var nodes = new SceneNode[source.Nodes.Count];
        for (var index = 0; index < source.Nodes.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            nodes[index] = new SceneNode(
                source.Nodes[index].Name,
                GltfCoordinateAdapter.ConvertMatrix(source.Nodes[index].LocalTransform),
                children[index],
                meshIndexByNode.TryGetValue(index, out var mesh) ? mesh : null,
                skinIndex: skinIndexByNode.TryGetValue(index, out var skin) ? skin : null);
        }

        return nodes;
    }

    /// <summary>Copies one part's geometry across the basis, carrying tangents and full skin influences.</summary>
    private static ScenePrimitive Primitive(GlbMeshPart part, NifPreparedMaterial prepared, int? materialIndex,
        CancellationToken cancellationToken)
    {
        var submesh = part.Submesh;
        var vertexCount = submesh.Positions.Length / 3;
        var vertices = new SceneVertex[vertexCount];
        for (var index = 0; index < vertexCount; index++)
        {
            if ((index & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            var offset = index * 3;
            vertices[index] = new SceneVertex(
                GltfCoordinateAdapter.ConvertPosition(new Vector3(
                    submesh.Positions[offset],
                    submesh.Positions[offset + 1],
                    submesh.Positions[offset + 2])),
                GlbWriter.ReadNormal(submesh, index),
                GlbWriter.ReadVertexColor(submesh, index, prepared.Key.StarfieldVertexLerpProjection),
                TexCoord(submesh, index));
        }

        var indices = new int[submesh.Triangles.Length];
        for (var index = 0; index < submesh.Triangles.Length; index++)
        {
            indices[index] = submesh.Triangles[index];
        }

        return new ScenePrimitive(
            part.Name,
            vertices,
            indices,
            materialIndex,
            SceneColorEncoding.FloatingPoint,
            skinInfluences: Influences(part, vertexCount, cancellationToken),
            tangents: prepared.NormalImage is not null
                ? LitTangents(submesh, vertexCount, cancellationToken)
                : Tangents(submesh, vertexCount, cancellationToken));
    }

    /// <summary>Uses the legacy tangent builder and output basis for newly admitted normal-mapped surfaces.</summary>
    private static SceneTangents LitTangents(RenderableSubmesh submesh, int vertexCount, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var built = NpcGlbTangentBuilder.BuildTangents(submesh);
        var values = new Vector4[vertexCount];
        for (var index = 0; index < vertexCount; index++)
        {
            if ((index & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            values[index] = GlbWriter.ReadTangent(submesh, built, index);
        }
        return new SceneTangents(values);
    }

    /// <summary>Reads a UV pair, defaulting to the origin when the source authored none.</summary>
    private static Vector2 TexCoord(RenderableSubmesh submesh, int vertexIndex)
    {
        if (submesh.UVs == null) return Vector2.Zero;
        var offset = vertexIndex * 2;
        if (offset + 1 >= submesh.UVs.Length) return Vector2.Zero;
        return new Vector2(submesh.UVs[offset], submesh.UVs[offset + 1]);
    }

    /// <summary>
    ///     Carries authored tangents across the basis. glTF stores handedness in w, and a source that authored no
    ///     bitangent has a sign chosen here rather than smuggled through as zero, which the validator rejects.
    /// </summary>
    private static SceneTangents? Tangents(RenderableSubmesh submesh, int vertexCount,
        CancellationToken cancellationToken)
    {
        if (submesh.Tangents == null) return null;
        var values = new Vector4[vertexCount];
        for (var index = 0; index < vertexCount; index++)
        {
            if ((index & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            var offset = index * 3;
            var tangent = new Vector3(
                submesh.Tangents[offset],
                submesh.Tangents[offset + 1],
                submesh.Tangents[offset + 2]);
            var direction = tangent.LengthSquared() > 0.0001f
                ? GltfCoordinateAdapter.ConvertDirection(Vector3.Normalize(tangent))
                : Vector3.UnitX;
            values[index] = new Vector4(direction, Handedness(submesh, index, direction));
        }

        return new SceneTangents(values);
    }

    /// <summary>Derives the bitangent sign from the authored bitangent, defaulting to +1 when absent.</summary>
    private static float Handedness(RenderableSubmesh submesh, int vertexIndex, Vector3 tangent)
    {
        if (submesh.Bitangents == null) return 1f;
        var offset = vertexIndex * 3;
        if (offset + 2 >= submesh.Bitangents.Length) return 1f;
        var bitangent = new Vector3(
            submesh.Bitangents[offset],
            submesh.Bitangents[offset + 1],
            submesh.Bitangents[offset + 2]);
        if (bitangent.LengthSquared() <= 0.0001f) return 1f;
        var normal = GlbWriter.ReadNormal(submesh, vertexIndex);
        var expected = Vector3.Cross(normal, tangent);
        var authored = GltfCoordinateAdapter.ConvertDirection(Vector3.Normalize(bitangent));
        return Vector3.Dot(expected, authored) < 0f ? -1f : 1f;
    }

    /// <summary>Carries every authored influence. The native writer's four-influence cap is not reproduced here.</summary>
    private static SceneSkinInfluences? Influences(GlbMeshPart part, int vertexCount,
        CancellationToken cancellationToken)
    {
        if (part.Skin is not { } binding) return null;
        var perVertex = binding.PerVertexInfluences;
        var widest = 0;
        foreach (var influences in perVertex) widest = Math.Max(widest, influences.Length);
        if (widest == 0) return null;

        var joints = new int[vertexCount * widest];
        var weights = new float[vertexCount * widest];
        for (var vertex = 0; vertex < vertexCount; vertex++)
        {
            if ((vertex & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            var influences = vertex < perVertex.Length ? perVertex[vertex] : [];
            for (var slot = 0; slot < influences.Length; slot++)
            {
                joints[(vertex * widest) + slot] = influences[slot].BoneIdx;
                weights[(vertex * widest) + slot] = influences[slot].Weight;
            }
        }

        return new SceneSkinInfluences(widest, joints, weights);
    }

    /// <summary>Transports the already prepared surface into shared channels using the legacy cache identity.</summary>
    private static int Material(
        NifPreparedMaterial prepared,
        List<SceneImage> images,
        List<SceneSampler> samplers,
        List<SceneMaterial> materials,
        Dictionary<NifPreparedImage, int> imageByIdentity,
        Dictionary<NifMaterialCacheKey, int> materialByKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (materialByKey.TryGetValue(prepared.Key, out var existing)) return existing;
        var samplerIndex = samplers.Count;
        if (prepared.BaseColorImage is not null || prepared.NormalImage is not null ||
            prepared.MetallicRoughnessImage is not null || prepared.SpecularImage is not null ||
            prepared.OcclusionImage is not null)
        {
            samplers.Add(new SceneSampler(
                prepared.ClampU ? SceneTextureWrap.ClampToEdge : SceneTextureWrap.Repeat,
                prepared.ClampV ? SceneTextureWrap.ClampToEdge : SceneTextureWrap.Repeat,
                SceneTextureFilter.Linear, SceneTextureFilter.Linear));
        }
        var material = new SceneMaterial(prepared.Name, prepared.BaseColor,
            Binding(prepared.BaseColorImage, samplerIndex, images, imageByIdentity),
            prepared.AlphaMode, prepared.AlphaCutoff, prepared.DoubleSided, prepared.Unlit,
            prepared.Extras?.ToJsonString())
        {
            NormalTexture = Binding(prepared.NormalImage, samplerIndex, images, imageByIdentity),
            NormalScale = prepared.NormalScale,
            MetallicRoughnessTexture = Binding(prepared.MetallicRoughnessImage, samplerIndex, images, imageByIdentity),
            MetallicFactor = prepared.MetallicFactor,
            RoughnessFactor = prepared.RoughnessFactor,
            SpecularTexture = Binding(prepared.SpecularImage, samplerIndex, images, imageByIdentity),
            SpecularFactor = prepared.SpecularFactor,
            OcclusionTexture = Binding(prepared.OcclusionImage, samplerIndex, images, imageByIdentity),
            OcclusionStrength = prepared.OcclusionStrength
        };
        var index = materials.Count;
        materials.Add(material);
        materialByKey.Add(prepared.Key, index);
        return index;
    }

    /// <summary>Retains exact prepared image occurrences; equal display names never alias different image bytes.</summary>
    private static SceneTextureBinding? Binding(NifPreparedImage? image, int samplerIndex,
        List<SceneImage> images, Dictionary<NifPreparedImage, int> imageByIdentity)
    {
        if (image is null) return null;
        if (!imageByIdentity.TryGetValue(image, out var imageIndex))
        {
            imageIndex = images.Count;
            images.Add(new SceneImage(image.Name, image.Png));
            imageByIdentity.Add(image, imageIndex);
        }
        return new SceneTextureBinding(imageIndex, samplerIndex);
    }

    /// <summary>Declines actual prepared channels that the pinned shared material contract cannot carry.</summary>
    private static string? PreparedMaterialReason(NifPreparedMaterial prepared)
    {
        if (prepared.HasEmission)
            return "Emissive material channels retain the native material writer.";
        if (prepared.IndexOfRefraction is not null || prepared.Transmission is not null ||
            prepared.ClearCoat is not null || prepared.ClearCoatRoughness is not null)
            return "Water optical material channels retain the native material writer.";
        if (prepared.Extras is { Count: > 0 })
            return "A specialized material viewer extension retains the native material writer.";
        var effect = prepared.Key.StarfieldEffectPolicy;
        if (effect.IsResolved && effect.HasEffectSettings && effect.IsGlass && !prepared.Key.HasStarfieldEffectAlpha)
            return "Unrepresented Starfield effect composition retains the native material writer.";
        return null;
    }

    /// <summary>
    ///     Identifies unsupported semantics before any source array is copied or discarded. Every Bethesda state the
    ///     neutral document cannot express is a decline reason here, never a silently dropped field.
    /// </summary>
    private static string? UnsupportedReason(GlbScene source, NifTextureResolver textureResolver,
        CancellationToken cancellationToken)
    {
        if (source.Nodes.Count == 0) return "An empty scene retains the native empty-result behavior.";

        var drawable = Drawable(source, textureResolver);
        if (drawable.Count == 0) return "Empty geometry retains the native empty-result behavior.";

        foreach (var part in drawable)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (part.NodeIndex is not { } nodeIndex || (uint)nodeIndex >= (uint)source.Nodes.Count)
                return "A mesh part with no resolved owning node retains the native writer.";

            var submesh = part.Submesh;
            if (submesh.Positions.Length % 3 != 0)
                return "A position array that is not a whole number of vertices retains the native writer.";

            var vertexCount = submesh.Positions.Length / 3;
            if (submesh.Normals is { } normals && normals.Length != vertexCount * 3)
                return "A normal array that disagrees with the position count retains the native writer.";
            if (submesh.UVs is { } uvs && uvs.Length != vertexCount * 2)
                return "A UV array that disagrees with the position count retains the native writer.";
            if (submesh.VertexColors is { } colors && colors.Length != vertexCount * 4)
                return "A vertex-color array that disagrees with the position count retains the native writer.";
            if (submesh.Tangents is { } tangents && tangents.Length != vertexCount * 3)
                return "A tangent array that disagrees with the position count retains the native writer.";
            if (submesh.Triangles.Length % 3 != 0)
                return "An index array that is not a whole number of triangles retains the native writer.";

            foreach (var index in submesh.Triangles)
            {
                if (index >= vertexCount)
                    return "An index outside the vertex range retains the native writer.";
            }

            if (part.Skin is { } binding)
            {
                if (binding.JointNodeIndices.Length != binding.InverseBindMatrices.Length)
                    return "A joint palette that disagrees with its inverse binds retains the native writer.";
                if (binding.PerVertexInfluences.Length != vertexCount)
                    return "A skin influence table that disagrees with the vertex count retains the native writer.";
                foreach (var influences in binding.PerVertexInfluences)
                {
                    foreach (var influence in influences)
                    {
                        if ((uint)influence.BoneIdx >= (uint)binding.JointNodeIndices.Length)
                            return "A skin influence outside the joint palette retains the native writer.";
                    }
                }
            }

            if (VegetationReason(submesh) is { } vegetation) return vegetation;
            if (MaterialReason(submesh) is { } reason) return reason;
        }

        return null;
    }

    /// <summary>
    ///     The SpeedTree vegetation semantics a neutral document cannot express.
    /// </summary>
    /// <remarks>
    ///     These are runtime behaviours rather than geometry: a billboard is oriented per frame against the camera,
    ///     wind speeds drive a vertex animation the exporter does not bake, and a LOD set is a choice made at draw
    ///     time. A neutral scene has no place to put any of them. Synthesising a still approximation so the numbers
    ///     look complete would be a placeholder, which the program's rules forbid, so each one declines instead and
    ///     the native writer keeps the shape.
    /// </remarks>
    private static string? VegetationReason(RenderableSubmesh submesh)
    {
        if (submesh.IsBillboard || submesh.IsLeafBillboard)
            return "SpeedTree billboard orientation is a per-frame runtime behavior and retains the native writer.";
        if (submesh.IsSpeedTreeBranch && submesh.SpeedTreeWindSpeeds != Vector2.One)
            return "SpeedTree wind-rig speeds drive an unbaked vertex animation and retain the native writer.";
        if (submesh.SpeedTreeLod is not null)
            return "SpeedTree level-of-detail selection is a draw-time choice and retains the native writer.";
        if (submesh.IsFarLodFallback)
            return "A far-LOD fallback shape retains the native writer.";
        return null;
    }

    /// <summary>
    ///     Source semantics that remain outside the shared material contract. The prepared-output check also
    ///     rejects channels resolved from metadata, including emission and specialized water optics.
    /// </summary>
    private static string? MaterialReason(RenderableSubmesh submesh)
    {
        if (submesh.SpecularMapTexturePath is not null ||
            submesh.GradientMapTexturePath is not null ||
            submesh.BgsmGlowMapTexturePath is not null ||
            submesh.EnvironmentMapTexturePath is not null ||
            submesh.ClassicEnvironmentMapTexturePath is not null ||
            submesh.ClassicEnvironmentMaskTexturePath is not null ||
            submesh.ClassicParallaxHeightMapTexturePath is not null)
            return "Maps beyond diffuse retain the native material writer.";
        if (submesh.UsesExternalEmittance || submesh.BgsmEmissionColor != Vector3.Zero)
            return "Emissive and external-emittance state retains the native material writer.";
        if (submesh.IsDecal)
            return "Decal behavior retains the native material writer.";
        if (submesh.EffectFalloff is not null)
            return "Falloff material behavior retains the native material writer.";
        if (submesh.EffectTint != (1f, 1f, 1f))
            return "Effect tint retains the native material writer.";
        if (submesh.HasAuthoredOblivionBodySkinInputs || submesh.HasAuthoredOblivionOrdinaryInputs)
            return "Authored Oblivion shader inputs retain the native material writer.";
        if (submesh.StarfieldMaterialColor != default || submesh.StarfieldMaterialAlpha != default)
            return "Starfield material render state retains the native material writer.";
        return null;
    }
}
