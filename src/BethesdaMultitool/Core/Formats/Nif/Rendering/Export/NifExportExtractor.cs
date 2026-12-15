using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Walks a NIF and extracts its node hierarchy, mesh parts, and skin bindings into a basis-neutral scene for
///     export.
/// </summary>
internal static class NifExportExtractor
{
    /// <summary>Extracts owned scene buffers while preserving original node and geometry block identities.</summary>
    /// <param name="data">Borrowed original NIF bytes, never modified or retained.</param>
    /// <param name="nif">Borrowed metadata describing those bytes.</param>
    /// <param name="animOverrides">Optional borrowed local animation overrides.</param>
    /// <param name="filterShapeName">Optional shape-name filter applied after visibility decisions.</param>
    /// <param name="preSkinMorphDeltas">Optional borrowed source-vertex deltas applied before skinning.</param>
    /// <param name="preSkinMorphTarget">Optional identity contract for the morph deltas.</param>
    /// <param name="preserveDismemberPartitions">Whether extraction retains dismember-partition geometry.</param>
    /// <param name="sourceShapeVisibilityOverrides">Optional borrowed map keyed by classified original shape block.
    /// True restores APP_CULLED geometry; false omits it. Missing keys retain ordinary authored visibility.</param>
    /// <param name="collectBillboards">Whether the existing scene walk strips billboard rotations and retains
    /// their camera-facing modes and node frames for native preview. False preserves authored export transforms.</param>
    /// <param name="storedActorBindPose">Use native FO76 weights for a static actor bind bake;
    /// validate optional runtime scales without applying them, and fail on unsupported skin.</param>
    /// <returns>A detached hierarchy and its extracted mesh parts.</returns>
    /// <exception cref="InvalidDataException">A visibility key refers to an unclassified or excluded shape,
    /// or source extraction detects malformed data.</exception>
    /// <remarks>Visibility policy never admits excluded collision/helper blocks or changes source bytes.
    /// Its additional work is linear in override keys and classified shapes; temporary storage is bounded
    /// by classified shapes, in addition to ordinary hierarchy and geometry extraction.</remarks>
    internal static ExtractedScene Extract(
        byte[] data,
        NifInfo nif,
        Dictionary<string, NifAnimationParser.AnimPoseOverride>? animOverrides = null,
        string? filterShapeName = null,
        float[]? preSkinMorphDeltas = null,
        NifPreSkinMorphTarget? preSkinMorphTarget = null,
        bool preserveDismemberPartitions = false,
        IReadOnlyDictionary<int, bool>? sourceShapeVisibilityOverrides = null,
        bool collectBillboards = false,
        bool storedActorBindPose = false)
    {
        preSkinMorphTarget?.ValidateSource(data, preSkinMorphDeltas);
        var nodeChildren = new Dictionary<int, List<int>>();
        var shapeDataMap = new Dictionary<int, int>();
        var shapePropertyMap = new Dictionary<int, List<int>>();
        var shapeSkinInstanceMap = new Dictionary<int, int>();
        var worldTransforms = new Dictionary<int, Matrix4x4>();
        var localTransforms = new Dictionary<int, Matrix4x4>();

        NifSceneGraphWalker.ClassifyBlocks(
            data,
            nif,
            nodeChildren,
            shapeDataMap,
            shapePropertyMap,
            shapeSkinInstanceMap,
            preserveDismemberPartitions);
        var treeAnimationShapes = NifSceneGraphWalker.CollectTreeAnimationShapes(nif, nodeChildren);

        RemoveHiddenShapes(data, nif, shapeDataMap, shapePropertyMap, shapeSkinInstanceMap,
            sourceShapeVisibilityOverrides);
        ApplyShapeFilter(data, nif, shapeDataMap, shapePropertyMap, shapeSkinInstanceMap, filterShapeName);
        var billboardShapes = collectBillboards ? new Dictionary<int, NifBillboardMode>() : null;
        var billboardNodeFrames = collectBillboards ? new Dictionary<int, Matrix4x4>() : null;
        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, nodeChildren, worldTransforms, animOverrides,
            billboardShapes: billboardShapes, localTransforms: localTransforms,
            billboardNodeFrames: billboardNodeFrames);

        var nodes = ExtractNodes(data, nif, nodeChildren, worldTransforms, localTransforms);
        var meshParts = ExtractMeshParts(
            data,
            nif,
            nodeChildren,
            shapeDataMap,
            shapePropertyMap,
            shapeSkinInstanceMap,
            treeAnimationShapes,
            worldTransforms,
            localTransforms,
            preSkinMorphDeltas,
            preSkinMorphTarget,
            storedActorBindPose);

        if (billboardShapes is not null)
        {
            foreach (var part in meshParts)
            {
                if (billboardShapes.TryGetValue(part.Submesh.SourceBlockIndex, out var mode))
                {
                    part.Submesh.IsBillboard = true;
                    part.Submesh.BillboardMode = mode;
                    if (billboardNodeFrames!.TryGetValue(part.Submesh.SourceBlockIndex, out var frame))
                    {
                        part.Submesh.BillboardNodeFrame = frame;
                    }
                }
            }
        }

        return new ExtractedScene
        {
            Nodes = nodes,
            MeshParts = meshParts,
            NamedNodeWorldTransforms = BuildNamedNodeWorldTransforms(nodes)
        };
    }

    /// <summary>Removes draw-bearing shapes using optional final source visibility and then authored flags.</summary>
    /// <param name="data">Borrowed immutable source bytes.</param>
    /// <param name="nif">Borrowed original block metadata.</param>
    /// <param name="shapeDataMap">Owned classified geometry map, pruned in place.</param>
    /// <param name="shapePropertyMap">Owned property map, pruned alongside geometry.</param>
    /// <param name="shapeSkinInstanceMap">Owned skin map, pruned alongside geometry.</param>
    /// <param name="sourceShapeVisibilityOverrides">Borrowed original-block map; true restores a classified
    /// shape, false removes it, and absent entries retain ordinary source-flag behavior.</param>
    /// <exception cref="InvalidDataException">An override key is not a classified shape.</exception>
    /// <remarks>Does not mutate source bytes, nodes or the borrowed override map. Work is linear in
    /// override keys plus classified shapes, with a temporary list bounded by classified shapes.</remarks>
    private static void RemoveHiddenShapes(
        byte[] data,
        NifInfo nif,
        Dictionary<int, int> shapeDataMap,
        Dictionary<int, List<int>> shapePropertyMap,
        Dictionary<int, int> shapeSkinInstanceMap,
        IReadOnlyDictionary<int, bool>? sourceShapeVisibilityOverrides)
    {
        // The hierarchy-preserving export/native-viewer path must honor the same NiAVObject
        // APP_CULLED contract as NifGeometryExtractor. Keeping the nodes is intentional: hidden
        // helper geometry may sit below animated bones whose transforms are still required by a
        // visible skinned mesh. Only its draw-bearing shape is omitted.
        // An opt-in source policy supplies final visibility by original shape block index. It may
        // restore APP_CULLED geometry, but cannot admit collision/editor/helper blocks excluded by
        // classification. Missing entries retain the ordinary source flag behavior.
        if (sourceShapeVisibilityOverrides is not null)
        {
            foreach (var index in sourceShapeVisibilityOverrides.Keys)
            {
                if (!shapeDataMap.ContainsKey(index))
                {
                    throw new InvalidDataException("Source visibility overrides require classified shape block identities.");
                }
            }
        }
        var hiddenShapes = shapeDataMap.Keys
            .Where(index => sourceShapeVisibilityOverrides is not null &&
                            sourceShapeVisibilityOverrides.TryGetValue(index, out var visible)
                ? !visible
                : NifBlockParsers.IsHiddenShape(data, nif.Blocks[index], nif))
            .ToArray();
        foreach (var index in hiddenShapes)
        {
            shapeDataMap.Remove(index);
            shapePropertyMap.Remove(index);
            shapeSkinInstanceMap.Remove(index);
        }
    }

    private static void ApplyShapeFilter(
        byte[] data,
        NifInfo nif,
        Dictionary<int, int> shapeDataMap,
        Dictionary<int, List<int>> shapePropertyMap,
        Dictionary<int, int> shapeSkinInstanceMap,
        string? filterShapeName)
    {
        if (filterShapeName == null)
        {
            return;
        }

        var shapeNames = shapeDataMap.Keys
            .Select(index => (index, Name: NifBlockParsers.ReadBlockName(data, nif.Blocks[index], nif) ?? string.Empty))
            .ToList();

        static bool MatchesFilter(string filter, string name)
        {
            return filter.Equals("Hat", StringComparison.OrdinalIgnoreCase)
                ? name.Contains("Hat", StringComparison.OrdinalIgnoreCase) &&
                  !name.Contains("NoHat", StringComparison.OrdinalIgnoreCase)
                : name.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }

        if (!shapeNames.Any(entry => MatchesFilter(filterShapeName, entry.Name)))
        {
            return;
        }

        foreach (var entry in shapeNames.Where(entry => !MatchesFilter(filterShapeName, entry.Name)))
        {
            shapeDataMap.Remove(entry.index);
            shapePropertyMap.Remove(entry.index);
            shapeSkinInstanceMap.Remove(entry.index);
        }
    }

    private static List<ExtractedNode> ExtractNodes(
        byte[] data,
        NifInfo nif,
        Dictionary<int, List<int>> nodeChildren,
        Dictionary<int, Matrix4x4> worldTransforms,
        Dictionary<int, Matrix4x4> localTransforms)
    {
        var childToParent = new Dictionary<int, int>();
        var ambiguousParents = new HashSet<int>();
        foreach (var (parentIndex, children) in nodeChildren)
        {
            foreach (var childIndex in children)
            {
                if (childToParent.TryGetValue(childIndex, out var previous) && previous != parentIndex)
                {
                    ambiguousParents.Add(childIndex);
                }
                childToParent[childIndex] = parentIndex;
            }
        }

        var nodes = new List<ExtractedNode>();
        foreach (var (blockIndex, worldTransform) in worldTransforms.OrderBy(entry => entry.Key))
        {
            if (blockIndex < 0 || blockIndex >= nif.Blocks.Count)
            {
                continue;
            }

            var block = nif.Blocks[blockIndex];
            if (!NifSceneGraphWalker.NodeTypes.Contains(block.TypeName))
            {
                continue;
            }

            var lookupName = NifBlockParsers.ReadBlockName(data, block, nif);
            var displayName = string.IsNullOrWhiteSpace(lookupName)
                ? $"Node_{blockIndex}"
                : lookupName;

            // Retain the walker's effective local, including any selected animation override.
            // World * inverse(parent) adds rounding and loses locals below singular parents.
            var localTransform = localTransforms[blockIndex];
            if (ambiguousParents.Contains(blockIndex))
            {
                // The legacy export graph chooses the last listed parent, while traversal may
                // have reached the node through another parent. Preserve that reconstruction.
                localTransform = worldTransform;
                if (worldTransforms.TryGetValue(childToParent[blockIndex], out var parentWorld) &&
                    Matrix4x4.Invert(parentWorld, out var inverseParent))
                {
                    localTransform = worldTransform * inverseParent;
                }
            }

            nodes.Add(new ExtractedNode(
                blockIndex,
                displayName,
                lookupName,
                childToParent.TryGetValue(blockIndex, out var parentIndex) ? parentIndex : null,
                localTransform,
                worldTransform));
        }

        return nodes;
    }

    private static List<ExtractedMeshPart> ExtractMeshParts(
        byte[] data,
        NifInfo nif,
        Dictionary<int, List<int>> nodeChildren,
        Dictionary<int, int> shapeDataMap,
        Dictionary<int, List<int>> shapePropertyMap,
        Dictionary<int, int> shapeSkinInstanceMap,
        HashSet<int> treeAnimationShapes,
        Dictionary<int, Matrix4x4> worldTransforms,
        Dictionary<int, Matrix4x4> localTransforms,
        float[]? preSkinMorphDeltas,
        NifPreSkinMorphTarget? preSkinMorphTarget,
        bool storedActorBindPose)
    {
        var meshParts = new List<ExtractedMeshPart>();
        var parentByChild = new Dictionary<int, int>();
        var ambiguousParents = new HashSet<int>();
        foreach (var (parentIndex, children) in nodeChildren)
        {
            foreach (var childIndex in children)
            {
                if (parentByChild.TryGetValue(childIndex, out var previous) && previous != parentIndex)
                {
                    ambiguousParents.Add(childIndex);
                }
                parentByChild.TryAdd(childIndex, parentIndex);
            }
        }

        var ssePartitions = !nif.IsBigEndian && nif.BinaryVersion == 0x14020007 &&
                            nif.UserVersion == 12 && nif.BsVersion == 100
            ? new SkyrimSePartitionMeshReader(data, nif)
            : null;
        var bodySkinSources = NifOblivionBodySkinSourceReader.Create(data, nif);
        var ordinarySources = NifOblivionOrdinarySourceReader.Create(data, nif);
        var glowByMaterial = NifMaterialGlowCollector.Collect(data, nif);
        var fadeByMaterial = NifMaterialAlphaControllerCollector.Collect(data, nif);
        foreach (var (shapeIndex, dataIndex) in shapeDataMap)
        {
            var shapeBlock = nif.Blocks[shapeIndex];
            var dataBlock = nif.Blocks[dataIndex];
            var shapeName = NifBlockParsers.ReadBlockName(data, shapeBlock, nif) ?? $"Shape_{shapeIndex}";
            var properties = ResolveShapeProperties(
                data,
                nif,
                shapePropertyMap,
                shapeIndex,
                treeAnimationShapes.Contains(shapeIndex));

            // FO76 self-contained shapes never enter shapeSkinInstanceMap: the walker maps them
            // shape-to-self and deliberately skips the legacy NiGeometry skin parser. Read their
            // inline SkinRef through the bounded BSSkin path. A candidate with an unsupported scale,
            // skeleton, or vertex layout is omitted rather than exported as a plausible rigid mesh in
            // raw skin space.
            var fo76Skin = Fo76BsSkinBindingExtractor.Extract(data, nif, shapeIndex, nodeChildren, storedActorBindPose);
            if (fo76Skin.IsHardFailure)
            {
                if (storedActorBindPose)
                {
                    throw new InvalidDataException(fo76Skin.Diagnostic);
                }
                continue;
            }

            var sseMesh = ssePartitions?.Read(shapeIndex, worldTransforms);
            var skin = sseMesh?.Skin ?? (fo76Skin.Binding is { } binding
                ? new ExtractedSkinBinding
                {
                    BoneBlockIndices = binding.BoneBlockIndices,
                    BoneNames = binding.BoneNames,
                    InverseBindMatrices = binding.InverseBindMatrices,
                    PerVertexInfluences = binding.PerVertexInfluences
                }
                : TryExtractSkinBinding(data, nif, shapeSkinInstanceMap, shapeIndex, dataIndex));

            float[]? shapeMorphDeltas = null;
            if (preSkinMorphDeltas is not null && skin is not null &&
                (preSkinMorphTarget is null || preSkinMorphTarget.Matches(shapeIndex, dataIndex)))
            {
                if (sseMesh is not null)
                {
                    throw new NotSupportedException("Skyrim SE pre-skin morphs require a separately qualified source binding.");
                }
                shapeMorphDeltas = preSkinMorphDeltas;
                preSkinMorphDeltas = null;
            }
            var submesh = ExtractRawSubmesh(
                data,
                nif,
                shapeIndex,
                dataBlock,
                shapeName,
                properties,
                shapeMorphDeltas,
                bodySkinSources?.ReadAmbientColor(shapeIndex),
                sseMesh?.Geometry);
            if (submesh == null)
            {
                continue;
            }

            // Retain the same admitted shape-controller scroll as the world extractor. The native
            // viewer advances this carrier; authored UVs and static export geometry stay unchanged.
            if (submesh.UVs is not null &&
                NifUvScrollResolver.TryResolve(data, nif, shapeIndex, out var uvScroll))
            {
                submesh.UvScrollVelocity = uvScroll;
            }

            var propertyRefs = shapePropertyMap.GetValueOrDefault(shapeIndex);
            NifFalloutEmission.ApplyToModel(data, nif, propertyRefs, glowByMaterial, submesh);
            NifMaterialAlphaControllerCollector.Apply(propertyRefs, fadeByMaterial, submesh);
            submesh.SourceBlockIndex = shapeIndex;
            submesh.AuthoredOblivionOrdinaryDiffusePath = ordinarySources?.ReadDiffusePath(shapeIndex);
            submesh.HasAuthoredOblivionOrdinaryInputs = submesh.AuthoredOblivionOrdinaryDiffusePath is not null;
            submesh.HasAuthoredOblivionHairLayerInputs =
                NifOblivionHairSourceReader.IsEligible(data, nif, shapeIndex);
            submesh.FalloutHair = FalloutHairMaterialPolicy.Resolve(nif, submesh.ShaderMetadata);

            var shapeWorldTransform = worldTransforms.TryGetValue(shapeIndex, out var shapeWorld)
                ? shapeWorld
                : Matrix4x4.Identity;
            var parentNodeBlockIndex = parentByChild.TryGetValue(shapeIndex, out var parentIndex) &&
                                       NifSceneGraphWalker.NodeTypes.Contains(nif.Blocks[parentIndex].TypeName)
                ? parentIndex
                : (int?)null;
            var shapeLocalTransform = localTransforms.GetValueOrDefault(shapeIndex, shapeWorldTransform);
            if (ambiguousParents.Contains(shapeIndex))
            {
                shapeLocalTransform = shapeWorldTransform;
                if (parentNodeBlockIndex is { } storedParent &&
                    worldTransforms.TryGetValue(storedParent, out var parentWorld) &&
                    Matrix4x4.Invert(parentWorld, out var inverseParent))
                {
                    shapeLocalTransform = shapeWorldTransform * inverseParent;
                }
            }

            meshParts.Add(new ExtractedMeshPart
            {
                Name = shapeName,
                Submesh = submesh,
                ShapeLocalTransform = shapeLocalTransform,
                ShapeWorldTransform = shapeWorldTransform,
                ParentNodeBlockIndex = parentNodeBlockIndex,
                Skin = skin
            });
        }

        return meshParts;
    }

    private static ExtractedSkinBinding? TryExtractSkinBinding(
        byte[] data,
        NifInfo nif,
        Dictionary<int, int> shapeSkinInstanceMap,
        int shapeIndex,
        int dataIndex)
    {
        if (!shapeSkinInstanceMap.TryGetValue(shapeIndex, out var skinInstanceIndex))
        {
            return null;
        }

        var skinInstance = NifSkinBlockParser.ParseNiSkinInstance(data, nif.Blocks[skinInstanceIndex], nif.IsBigEndian,
            nif.BinaryVersion);
        if (skinInstance == null ||
            skinInstance.DataRef < 0 ||
            skinInstance.DataRef >= nif.Blocks.Count ||
            nif.Blocks[skinInstance.DataRef].TypeName != "NiSkinData")
        {
            return null;
        }

        var skinData = NifSkinBlockParser.ParseNiSkinData(data, nif.Blocks[skinInstance.DataRef], nif.IsBigEndian,
            nif.BinaryVersion);
        if (skinData == null || skinData.Bones.Length == 0)
        {
            return null;
        }

        var numVertices =
            NifBlockParsers.ReadVertexCount(data, nif.Blocks[dataIndex], nif.IsBigEndian, nif.BinaryVersion);
        if (numVertices <= 0)
        {
            return null;
        }

        var influences = skinData.HasVertexWeights
            ? NifSkinInfluenceBuilder.BuildPerVertexInfluences(skinData, numVertices)
            : NifSkinInfluenceBuilder.BuildPerVertexInfluencesFromPartitions(
                data,
                nif,
                skinInstance,
                numVertices,
                out _);
        if (influences == null)
        {
            return null;
        }

        var boneNames = new string[skinData.Bones.Length];
        var boneBlockIndices = new int[skinData.Bones.Length];
        for (var i = 0; i < boneNames.Length; i++)
        {
            var boneBlockIndex = i < skinInstance.BoneRefs.Length &&
                                 skinInstance.BoneRefs[i] >= 0 &&
                                 skinInstance.BoneRefs[i] < nif.Blocks.Count
                ? skinInstance.BoneRefs[i]
                : -1;
            boneBlockIndices[i] = boneBlockIndex;
            boneNames[i] = boneBlockIndex >= 0
                ? NifBlockParsers.ReadBlockName(data, nif.Blocks[boneBlockIndex], nif) ?? $"Bone_{i}"
                : $"Bone_{i}";
        }

        return new ExtractedSkinBinding
        {
            BoneBlockIndices = boneBlockIndices,
            BoneNames = boneNames,
            InverseBindMatrices = skinData.Bones.Select(bone => bone.InverseBindPose).ToArray(),
            PerVertexInfluences = influences
        };
    }

    private static RenderableSubmesh? ExtractRawSubmesh(
        byte[] data,
        NifInfo nif,
        int shapeIndex,
        BlockInfo dataBlock,
        string shapeName,
        ShapeProperties properties,
        float[]? preSkinMorphDeltas,
        (float R, float G, float B)? authoredBodySkinAmbient,
        RenderableSubmesh? sourceGeometry = null)
    {
        // TES3's NetImmerse 4.0.0.2 NiTri*Data layout predates the shared Gamebryo reader used by
        // later games. The world renderer already routes these blocks through the bounded legacy
        // reader; keep the hierarchy-preserving Mesh Viewer/export path on that same source of truth.
        var raw = sourceGeometry ?? (NifVersions.IsLegacyNetImmerse(nif.BinaryVersion) &&
                  dataBlock.TypeName is "NiTriShapeData" or "NiTriStripsData"
            ? NifSubmeshExtractor.ExtractLegacyNetImmerseGeometryData(
                data,
                dataBlock,
                nif.IsBigEndian,
                Matrix4x4.Identity,
                null,
                false,
                preSkinMorphDeltas,
                shapeName)
            : dataBlock.TypeName switch
            {
                "NiTriShapeData" => NifSubmeshExtractor.ExtractTriShapeData(
                    data,
                    dataBlock,
                    nif.IsBigEndian,
                    nif.BsVersion,
                    nif.BinaryVersion,
                    Matrix4x4.Identity,
                    null,
                    false,
                    preSkinMorphDeltas,
                    sourceNif: nif,
                    sourceShapeIndex: shapeIndex),
                "NiTriStripsData" => NifSubmeshExtractor.ExtractTriStripsData(
                    data,
                    dataBlock,
                    nif.IsBigEndian,
                    nif.BsVersion,
                    nif.BinaryVersion,
                    Matrix4x4.Identity,
                    null,
                    false,
                    preSkinMorphDeltas,
                    sourceNif: nif,
                    sourceShapeIndex: shapeIndex),
                "BSTriShape" or "BSSubIndexTriShape" or "BSMeshLODTriShape" or "BSDynamicTriShape" =>
                    NifSubmeshExtractor.ExtractBsTriShape(
                        data,
                        dataBlock,
                        nif.IsBigEndian,
                        nif.BsVersion,
                        nif.BinaryVersion,
                        Matrix4x4.Identity,
                        shapeName),
                _ => null
            });

        if (raw == null)
        {
            return null;
        }

        var hasAuthoredBodySkinInputs = authoredBodySkinAmbient is not null;
        return new RenderableSubmesh
        {
            ShapeName = shapeName,
            LegacyMaterialName = properties.LegacyMaterialName,
            HasAuthoredOblivionBodySkinInputs = hasAuthoredBodySkinInputs,
            AuthoredOblivionBodySkinAmbientColor = authoredBodySkinAmbient,
            AuthoredOblivionBodySkinDiffusePath = hasAuthoredBodySkinInputs ? properties.DiffusePath : null,
            Positions = raw.Positions,
            Triangles = raw.Triangles,
            Normals = raw.Normals,
            UVs = raw.UVs,
            VertexColors = raw.VertexColors,
            Tangents = raw.Tangents,
            Bitangents = raw.Bitangents,
            ShaderMetadata = properties.ShaderMetadata,
            DiffuseTexturePath = properties.DiffusePath,
            NormalMapTexturePath = properties.NormalMapPath,
            IsEmissive = properties.IsEmissive,
            LegacyEmissiveSource = properties.LegacyEmissiveSource,
            Tes3ZBufferFlags = properties.Tes3ZBufferFlags,
            EngineSpecularOff = NifTes3FixedFunctionPolicy.Applies(nif.BinaryVersion),
            UseVertexColors = properties.UseVertexColors,
            UseVertexAlphaForOpacity = properties.UseVertexAlphaForOpacity,
            IsTreeAnimation = properties.IsTreeAnimation,
            IsDoubleSided = properties.IsDoubleSided,
            HasAlphaBlend = properties.HasAlphaBlend,
            HasAlphaTest = properties.HasAlphaTest,
            AlphaTestThreshold = properties.AlphaTestThreshold,
            AlphaTestFunction = properties.AlphaTestFunction,
            SrcBlendMode = properties.SrcBlendMode,
            DstBlendMode = properties.DstBlendMode,
            MaterialAlpha = properties.MaterialAlpha,
            MaterialGlossiness = properties.MaterialGlossiness,
            SpecularColor = properties.SpecularColor,
            MaterialDiffuse = properties.MaterialDiffuse,
            IsEyeEnvmap = properties.IsEyeEnvmap,
            EnvMapScale = properties.EnvMapScale
        };
    }

    private static ShapeProperties ResolveShapeProperties(
        byte[] data,
        NifInfo nif,
        Dictionary<int, List<int>> shapePropertyMap,
        int shapeIndex,
        bool isTreeAnimationShape)
    {
        if (!shapePropertyMap.TryGetValue(shapeIndex, out var propRefs))
        {
            if (!NifTes3FixedFunctionPolicy.Applies(nif.BinaryVersion))
            {
                return isTreeAnimationShape
                    ? ShapeProperties.TreeAnimationDefault
                    : ShapeProperties.Default;
            }
            propRefs = [];
        }

        var shaderMetadata = NifTextureResolver.ReadShaderMetadata(data, nif, propRefs);
        var isTreeAnimation = NifVertexColorPolicy.IsTreeAnimation(
            shaderMetadata,
            isTreeAnimationShape);
        NifBlockParsers.ReadAlphaProperty(
            data,
            nif,
            propRefs,
            out var hasAlphaBlend,
            out var hasAlphaTest,
            out var alphaTestThreshold,
            out var alphaTestFunction,
            out var srcBlendMode,
            out var dstBlendMode);

        // Default true: the BSShaderFlags2 Vertex_Colors bit is advisory, not gating — shipped
        // NIFs frequently have vertex color data with the bit cleared yet the engine applies
        // them (e.g., rust shading on environment meshes).
        var useVertexColors = true;
        var useVertexAlpha = NifVertexColorPolicy.UsesAlphaForOpacity(shaderMetadata, isTreeAnimation);
        var legacyEmissiveSource = NifLegacyEmissiveSource.None;
        ushort? tes3ZBufferFlags = null;
        // ClassifyBlocks already resolved inherited properties. Apply the world extractor's exact-version
        // MW-K8 policy here too, before the hierarchy builder clones the native material carrier.
        if (NifTes3FixedFunctionPolicy.Applies(nif.BinaryVersion) && shaderMetadata is null)
        {
            var route = NifTes3FixedFunctionPolicy.VertexColorRoute(
                NifBlockParsers.ReadVertexColorProperty(data, nif, propRefs));
            legacyEmissiveSource = route.Source;
            useVertexColors = route.UseRgb;
            useVertexAlpha = useVertexAlpha && route.UseAlpha;
            tes3ZBufferFlags = NifRenderPropertyReader.ReadTes3ZBufferFlags(data, nif, propRefs);
        }
        var isEyeEnvmap = false;
        var envMapScale = 0f;

        if (shaderMetadata?.ShaderFlags is uint shaderFlags &&
            shaderMetadata.EnvMapScale is float resolvedEnvMapScale)
        {
            isEyeEnvmap = (shaderFlags & 0x20000u) != 0;
            envMapScale = resolvedEnvMapScale;
        }

        return new ShapeProperties
        {
            ShaderMetadata = shaderMetadata,
            // Pre-BSShader NIFs (Morrowind/Oblivion) texture through a legacy NiTexturingProperty →
            // NiSourceTexture chain that ReadShaderMetadata ignores; without this fallback every
            // TES3/TES4 shape exports untextured. Mirrors NifGeometryExtractor's raster-path rule.
            DiffusePath = shaderMetadata?.DiffusePath
                          ?? NifTexturingPropertyReader.ResolveBaseTexturePath(data, nif, propRefs),
            NormalMapPath = shaderMetadata?.NormalMapPath,
            // Self-illuminated (unlit): FO3/FNV BSShaderNoLightingProperty + Skyrim/SE/FO4
            // BSEffectShaderProperty (fire/magic/glow). Mirrors NifGeometryExtractor's emissive rule.
            IsEmissive = legacyEmissiveSource != NifLegacyEmissiveSource.None ||
                         shaderMetadata?.PropertyType is "BSShaderNoLightingProperty" or "BSEffectShaderProperty",
            LegacyEmissiveSource = legacyEmissiveSource,
            Tes3ZBufferFlags = tes3ZBufferFlags,
            UseVertexColors = useVertexColors,
            UseVertexAlphaForOpacity = useVertexAlpha,
            IsTreeAnimation = isTreeAnimation,
            IsDoubleSided = NifDoubleSidedPolicy.Resolve(
                NifBlockParsers.ReadIsDoubleSided(data, nif, propRefs),
                shaderMetadata),
            HasAlphaBlend = hasAlphaBlend,
            HasAlphaTest = hasAlphaTest,
            AlphaTestThreshold = alphaTestThreshold,
            AlphaTestFunction = alphaTestFunction,
            SrcBlendMode = srcBlendMode,
            DstBlendMode = dstBlendMode,
            MaterialAlpha = NifBlockParsers.ReadMaterialAlpha(data, nif, propRefs),
            LegacyMaterialName = NifBlockParsers.ReadMaterialName(data, nif, propRefs),
            MaterialGlossiness = NifBlockParsers.ReadMaterialGlossiness(data, nif, propRefs),
            SpecularColor = NifBlockParsers.ReadMaterialSpecularColor(data, nif, propRefs),
            MaterialDiffuse = NifMaterialDiffusePolicy.Carry(
                nif.BsVersion, NifBlockParsers.ReadMaterialDiffuse(data, nif, propRefs)),
            IsEyeEnvmap = isEyeEnvmap,
            EnvMapScale = envMapScale
        };
    }

    private static Dictionary<string, Matrix4x4> BuildNamedNodeWorldTransforms(IEnumerable<ExtractedNode> nodes)
    {
        var result = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            if (!string.IsNullOrWhiteSpace(node.LookupName) && !result.ContainsKey(node.LookupName))
            {
                result.Add(node.LookupName, node.WorldTransform);
            }
        }

        return result;
    }

    /// <summary>A single extracted scene-graph node: its NIF block index, name, parent, and local/world transforms.</summary>
    internal sealed record ExtractedNode(
        int BlockIndex,
        string Name,
        string? LookupName,
        int? ParentBlockIndex,
        Matrix4x4 LocalTransform,
        Matrix4x4 WorldTransform);

    /// <summary>The result of extracting a NIF: its nodes, mesh parts, and a lookup of named node world transforms.</summary>
    internal sealed class ExtractedScene
    {
        public required List<ExtractedNode> Nodes { get; init; }

        public required List<ExtractedMeshPart> MeshParts { get; init; }

        public required Dictionary<string, Matrix4x4> NamedNodeWorldTransforms { get; init; }
    }

    /// <summary>An extracted mesh shape: its submesh geometry, world transform, and optional skin binding.</summary>
    internal sealed class ExtractedMeshPart
    {
        public required string Name { get; init; }

        public required RenderableSubmesh Submesh { get; init; }

        public required Matrix4x4 ShapeLocalTransform { get; init; }

        public required Matrix4x4 ShapeWorldTransform { get; init; }

        public int? ParentNodeBlockIndex { get; init; }

        public ExtractedSkinBinding? Skin { get; init; }
    }

    /// <summary>Extracted skinning for a mesh part: its bone names, inverse bind matrices, and per-vertex influences.</summary>
    internal sealed class ExtractedSkinBinding
    {
        public required int[] BoneBlockIndices { get; init; }

        public required string[] BoneNames { get; init; }

        public required Matrix4x4[] InverseBindMatrices { get; init; }

        public required (int BoneIdx, float Weight)[][] PerVertexInfluences { get; init; }

        /// <summary>Original SSE partition block identity, when the partition supplies geometry.</summary>
        public int? SourcePartitionBlockIndex { get; init; }

        /// <summary>Validated source partition ordinals, maps and palettes, without welding or reordering.</summary>
        public IReadOnlyList<NifSkinPartitionView>? SourcePartitions { get; init; }

        /// <summary>Original dismember flags and body-part IDs, parallel to source partitions.</summary>
        public IReadOnlyList<NifSkinBodyPart>? SourceBodyParts { get; init; }
    }

    private sealed class ShapeProperties
    {
        internal static readonly ShapeProperties Default = new();

        internal static readonly ShapeProperties TreeAnimationDefault = new()
        {
            UseVertexAlphaForOpacity = false,
            IsTreeAnimation = true
        };

        public NifShaderTextureMetadata? ShaderMetadata { get; init; }

        public string? DiffusePath { get; init; }

        public string? LegacyMaterialName { get; init; }

        public string? NormalMapPath { get; init; }

        public bool IsEmissive { get; init; }

        /// <summary>The admitted TES3 fixed-function source; other versions keep their existing shader route.</summary>
        public NifLegacyEmissiveSource LegacyEmissiveSource { get; init; }

        /// <summary>The inherited TES3 depth flags, or null when no applicable property is present.</summary>
        public ushort? Tes3ZBufferFlags { get; init; }

        public bool UseVertexColors { get; init; }

        public bool UseVertexAlphaForOpacity { get; init; } = true;

        public bool IsTreeAnimation { get; init; }

        public bool IsDoubleSided { get; init; }

        public bool HasAlphaBlend { get; init; }

        public bool HasAlphaTest { get; init; }

        public byte AlphaTestThreshold { get; init; } = 128;

        public byte AlphaTestFunction { get; init; } = 4;

        public byte SrcBlendMode { get; init; } = 6;

        public byte DstBlendMode { get; init; } = 7;

        public float MaterialAlpha { get; init; } = 1f;

        public float MaterialGlossiness { get; init; } = 10f;

        public (float R, float G, float B) SpecularColor { get; init; }

        public (float R, float G, float B)? MaterialDiffuse { get; init; }

        public bool IsEyeEnvmap { get; init; }

        public float EnvMapScale { get; init; }
    }
}
