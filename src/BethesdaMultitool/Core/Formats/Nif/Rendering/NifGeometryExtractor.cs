using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using Fo76Flags = BethesdaMultitool.Core.Modeling.Nif.NifFallout76ShaderFlags;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     Extracts all renderable geometry from a NIF file with scene graph transforms applied.
///     Handles NiTriShapeData (explicit triangles) and NiTriStripsData (triangle strips).
///     Delegates to <see cref="NifSceneGraphWalker" /> for scene graph traversal,
///     <see cref="NifSkinningExtractor" /> for skeletal skinning, and
///     <see cref="NifBlockParsers" /> for NIF block parsing.
/// </summary>
internal static class NifGeometryExtractor
{
    /// <summary>
    ///     Reserved key for the root node's world transform in bone transform dictionaries.
    /// </summary>
    public const string RootTransformKey = "__root__";

    /// <summary>
    ///     The engine's default environment cubemap, substituted when a material enables
    ///     environment mapping without shipping a slot-4 path (fo76utils render.cpp's
    ///     defaultEnvMap). The texture resolver prefixes <c>textures\</c> like every material path.
    /// </summary>
    private const string DefaultEnvironmentCubemapPath = @"shared\cubemaps\mipblur_defaultoutside1.dds";

    /// <summary>
    ///     Env-gated shape-drop diagnostic (<c>FALLOUT_VIEWER_NIF_DROP_DIAG=1</c>): every heuristic
    ///     that removes a shape from the render set logs the shape name + reason. The heuristics are
    ///     otherwise silent, so a mesh missing parts (e.g. HeliosOne_SolarTower) can't be attributed
    ///     to a specific rule without this.
    /// </summary>
    private static readonly bool DropDiagnosticsEnabled =
        Environment.GetEnvironmentVariable("FALLOUT_VIEWER_NIF_DROP_DIAG") == "1";

    /// <summary>
    ///     A regular (non-effect) BGSM's additive emission: the slot-2 glow path and emissive color x scale, when the
    ///     material's emission is on and the product is finite, non-negative and not black.
    /// </summary>
    private static bool TryResolveBgsmEmission(BgsmMaterial bgsm, out string? glowPath, out Vector3 emission)
    {
        var emissiveScale = bgsm.EmissiveScale;
        var effectiveEmission = bgsm.EmissiveColor * emissiveScale;
        if (bgsm.EmissiveEnabled &&
            float.IsFinite(emissiveScale) && emissiveScale > 0f &&
            float.IsFinite(effectiveEmission.X) &&
            float.IsFinite(effectiveEmission.Y) &&
            float.IsFinite(effectiveEmission.Z) &&
            effectiveEmission.X >= 0f && effectiveEmission.Y >= 0f &&
            effectiveEmission.Z >= 0f &&
            (effectiveEmission.X > 0f || effectiveEmission.Y > 0f ||
             effectiveEmission.Z > 0f))
        {
            glowPath = bgsm.GetTexturePath(2);
            emission = effectiveEmission;
            return true;
        }

        glowPath = null;
        emission = Vector3.Zero;
        return false;
    }

    private static void LogShapeDrop(byte[] data, NifInfo nif, int shapeIndex, string reason)
    {
        if (!DropDiagnosticsEnabled)
        {
            return;
        }

        var name = shapeIndex >= 0 && shapeIndex < nif.Blocks.Count
            ? NifBlockParsers.ReadBlockName(data, nif.Blocks[shapeIndex], nif) ?? "<unnamed>"
            : "<out-of-range>";
        Console.WriteLine($"[nif-drop] block {shapeIndex} '{name}': {reason}");
    }

    /// <summary>
    ///     Extracts the full skeleton hierarchy including parent-child bone links.
    ///     Used for skeleton-only debug visualization.
    /// </summary>
    public static SkeletonHierarchy? ExtractSkeletonHierarchy(byte[] data, NifInfo nif,
        Dictionary<string, NifAnimationParser.AnimPoseOverride>? animOverrides = null)
    {
        var nodeChildren = new Dictionary<int, List<int>>();
        var nodeTransforms = new Dictionary<int, Matrix4x4>();
        var shapeDataMap = new Dictionary<int, int>();
        var shapeSkinInstanceMap = new Dictionary<int, int>();

        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, shapeDataMap, null, shapeSkinInstanceMap);
        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, nodeChildren, nodeTransforms, animOverrides);

        var bones = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        var blockToName = new Dictionary<int, string>();

        foreach (var (blockIndex, worldTransform) in nodeTransforms)
        {
            if (blockIndex < 0 || blockIndex >= nif.Blocks.Count) continue;
            var block = nif.Blocks[blockIndex];
            if (!NifSceneGraphWalker.NodeTypes.Contains(block.TypeName)) continue;
            var name = NifBlockParsers.ReadBlockName(data, block, nif);
            if (name == null) continue;
            bones[name] = worldTransform;
            blockToName[blockIndex] = name;
        }

        var links = new List<(string Parent, string Child)>();
        foreach (var (parentIdx, children) in nodeChildren)
        {
            if (!blockToName.TryGetValue(parentIdx, out var parentName)) continue;
            foreach (var childIdx in children)
            {
                if (blockToName.TryGetValue(childIdx, out var childName))
                    links.Add((parentName, childName));
            }
        }

        return bones.Count > 0 ? new SkeletonHierarchy(bones, links) : null;
    }

    /// <summary>
    ///     Walks the NIF scene graph and returns each named node's world transform, optionally applying
    ///     animation pose overrides.
    /// </summary>
    public static Dictionary<string, Matrix4x4> ExtractNamedBoneTransforms(byte[] data, NifInfo nif,
        Dictionary<string, NifAnimationParser.AnimPoseOverride>? animOverrides = null)
    {
        var nodeChildren = new Dictionary<int, List<int>>();
        var nodeTransforms = new Dictionary<int, Matrix4x4>();
        var shapeDataMap = new Dictionary<int, int>();
        var shapeSkinInstanceMap = new Dictionary<int, int>();

        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, shapeDataMap, null, shapeSkinInstanceMap);
        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, nodeChildren, nodeTransforms, animOverrides);

        var result = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        foreach (var (blockIndex, worldTransform) in nodeTransforms)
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

            var name = NifBlockParsers.ReadBlockName(data, block, nif);
            if (name != null)
            {
                result[name] = worldTransform;
            }
        }

        // Include root node transform under a reserved key for root-to-root mapping
        if (nif.Blocks.Count > 0 && nodeTransforms.TryGetValue(0, out var rootTransform))
        {
            result[RootTransformKey] = rootTransform;
        }

        return result;
    }

    /// <summary>
    ///     Extract all renderable geometry from a parsed NIF file.
    /// </summary>
    /// <param name="data">Raw NIF file bytes.</param>
    /// <param name="nif">Parsed NIF header info.</param>
    /// <param name="textureResolver">Optional texture resolver for extracting diffuse texture paths.</param>
    /// <param name="bindPoseOnly">
    ///     When true, skip skeletal skinning and node hierarchy transforms — return vertices in raw
    ///     bind-pose space. Useful for determining the mesh-local coordinate origin when compositing
    ///     multiple NIFs that need alignment.
    /// </param>
    public static NifRenderableModel? Extract(byte[] data, NifInfo nif,
        NifTextureResolver? textureResolver = null, bool bindPoseOnly = false,
        bool skipSkinning = false,
        Dictionary<string, Matrix4x4>? externalBoneTransforms = null,
        string? filterShapeName = null,
        Dictionary<string, Matrix4x4>? externalPoseDeltas = null,
        bool useDualQuaternionSkinning = false,
        float[]? preSkinMorphDeltas = null,
        HashSet<int>? excludeBlockIndices = null,
        Dictionary<string, NifAnimationParser.AnimPoseOverride>? animOverrides = null,
        bool treatRootsAsIdentity = false,
        bool collectBillboards = false,
        bool dropBoneAttachedShapes = false,
        MaterialSwapTable? materialSwaps = null,
        Vector3? externalEmittanceColor = null,
        bool preserveEmptyModel = false,
        Func<string, byte[]?>? externalMeshLoader = null,
        Action<string>? onExternalMeshDecodeFailure = null,
        NifPreSkinMorphTarget? preSkinMorphTarget = null,
        PrecombinedModelGeometry? precombinedGeometry = null,
        string? hourGroupModelPath = null)
    {
        // Starfield asks its material database about ten questions for each shape: one database for the model.
        using var materialDatabase = textureResolver?.PinStarfieldMaterialDatabase();
        preSkinMorphTarget?.ValidateSource(data, preSkinMorphDeltas);
        if (nif.Blocks.Count == 0)
        {
            return null;
        }

        // Build the scene graph: for each node, find its children and its transform
        var nodeTransforms = new Dictionary<int, Matrix4x4>();
        var nodeChildren = new Dictionary<int, List<int>>();
        var shapeDataMap = new Dictionary<int, int>(); // shape block → data block
        var shapePropertyMap = new Dictionary<int, List<int>>();

        var shapeSkinInstanceMap = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, shapeDataMap, shapePropertyMap,
            shapeSkinInstanceMap);
        var treeAnimationShapes = NifSceneGraphWalker.CollectTreeAnimationShapes(nif, nodeChildren);

        // Remove specific block indices (e.g., shapes under NiVisController-targeted nodes)
        if (excludeBlockIndices is { Count: > 0 })
        {
            foreach (var idx in excludeBlockIndices)
            {
                if (shapeDataMap.Remove(idx))
                {
                    LogShapeDrop(data, nif, idx, "excluded (NiVisController-hidden subtree)");
                }

                shapePropertyMap.Remove(idx);
                shapeSkinInstanceMap.Remove(idx);
            }
        }

        // Drop shapes the engine culls via the NiAVObject Hidden flag (Flags bit 0 = APP_CULLED). Bethesda
        // ships hidden proxy/template geometry inside otherwise-visible NIFs — e.g. NV_FencePickCleanGate's
        // untextured "C_gatepost" posts (Flags 0x0F vs the visible shapes' 0x0E) — which the game never
        // renders but the extractor otherwise bakes as stray white "duplicate" geometry.
        var hiddenShapes = shapeDataMap.Keys
            .Where(idx => NifBlockParsers.IsHiddenShape(data, nif.Blocks[idx], nif))
            .ToList();
        foreach (var idx in hiddenShapes)
        {
            LogShapeDrop(data, nif, idx, "hidden (NiAVObject APP_CULLED flag)");
            shapeDataMap.Remove(idx);
            shapePropertyMap.Remove(idx);
            shapeSkinInstanceMap.Remove(idx);
        }

        // Filter shapes by name if requested (e.g., "NoHat" for hair NIFs to exclude "Hat" variant).
        // Hair NIFs may contain both "NoHat" (full hair) and "Hat" (trimmed for headgear) shapes,
        // and the engine only attaches one based on equipment state.
        // Some hair NIFs have only one shape with no hat/nohat naming, so keep all shapes in that case.
        if (filterShapeName != null)
        {
            var shapeNames = shapeDataMap.Keys
                .Select(idx => (idx, name: NifBlockParsers.ReadBlockName(data, nif.Blocks[idx], nif) ?? ""))
                .ToList();

            // Shape matching: "NoHat" matches shapes containing "NoHat"; "Hat" matches shapes
            // containing "Hat" but NOT "NoHat" (since "NoHat" contains "Hat" as a substring).
            bool MatchesFilter(string name)
            {
                return filterShapeName.Equals("Hat", StringComparison.OrdinalIgnoreCase)
                    ? name.Contains("Hat", StringComparison.OrdinalIgnoreCase) &&
                      !name.Contains("NoHat", StringComparison.OrdinalIgnoreCase)
                    : name.Contains(filterShapeName, StringComparison.OrdinalIgnoreCase);
            }

            var hasMatchingShape = shapeNames.Any(s => MatchesFilter(s.name));
            if (hasMatchingShape)
            {
                var toRemove = shapeNames
                    .Where(s => !MatchesFilter(s.name))
                    .Select(s => s.idx)
                    .ToList();
                foreach (var idx in toRemove)
                {
                    LogShapeDrop(data, nif, idx, $"filtered (does not match shape filter '{filterShapeName}')");
                    shapeDataMap.Remove(idx);
                    shapePropertyMap.Remove(idx);
                    shapeSkinInstanceMap.Remove(idx);
                }
            }
        }

        // Drop embedded LOD geometry. Full NIFs (e.g. clutter\farm\windmill.nif) bundle a low-detail
        // "*_lod" subtree alongside the full-detail geometry for the engine's distance-LOD fade; the
        // viewer always wants full detail, so when BOTH a "_lod" shape and a non-"_lod" shape are
        // present we drop the "_lod" ones (otherwise the low- and high-detail meshes render on top of
        // each other). Standalone "*_lod.nif" files have only "_lod" shapes and are kept intact.
        var lodShapeNames = shapeDataMap.Keys
            .Select(idx => (idx, name: NifBlockParsers.ReadBlockName(data, nif.Blocks[idx], nif) ?? ""))
            .ToList();

        static bool IsLodShape(string name)
        {
            return name.Contains("_lod", StringComparison.OrdinalIgnoreCase);
        }

        if (lodShapeNames.Any(s => IsLodShape(s.name)) && lodShapeNames.Any(s => !IsLodShape(s.name)))
        {
            foreach (var (idx, _) in lodShapeNames.Where(s => IsLodShape(s.name)))
            {
                LogShapeDrop(data, nif, idx, "embedded LOD (name contains '_lod' and non-LOD siblings exist)");
                shapeDataMap.Remove(idx);
                shapePropertyMap.Remove(idx);
                shapeSkinInstanceMap.Remove(idx);
            }
        }

        // Drop rig-helper / physics-proxy geometry hung directly off skinning bones (e.g. the per-bone
        // boxes on FNV animated flags — clutter\flags\NV_NCR_Flag.NIF's TTail*/MTail*/Root boxes). The
        // worldspace reference path bakes bind pose, so without this the untextured bone boxes render as
        // stray "physics" blocks beside the flag. Only the worldspace path opts in — the NPC/weapon paths
        // legitimately attach geometry to bones. The proxy signature is an UNSKINNED, UNTEXTURED shape
        // whose direct parent node is a skin bone. Texture presence is load-bearing: TES4 crowd/character
        // meshes rig heads/forearms/hands as TEXTURED rigid shapes parented to Bip01 bones (only the
        // torso is skinned — arenaspectator*01.nif), and dropping those decapitated the figure. The
        // skinned mesh itself carries its own skin instance and is never dropped.
        if (dropBoneAttachedShapes && shapeSkinInstanceMap.Count > 0)
        {
            var boneNodes = NifSceneGraphWalker.CollectSkinBoneNodeIndices(data, nif, shapeSkinInstanceMap);
            if (boneNodes.Count > 0)
            {
                var parentOf = new Dictionary<int, int>();
                foreach (var (parentIdx, kids) in nodeChildren)
                {
                    foreach (var kid in kids)
                    {
                        parentOf[kid] = parentIdx;
                    }
                }

                // Expand to the skeleton-ancestor nodes between each weighted bone and the Scene Root: a
                // cloth rig hangs a proxy box off the NonAccum "Root" too, which is an ancestor of the tail
                // bones rather than a weighted bone itself. Walk up to — but never including — block 0 (the
                // Scene Root), where the real static geometry lives.
                foreach (var bone in boneNodes.ToList())
                {
                    var cur = bone;
                    while (parentOf.TryGetValue(cur, out var parent) && parent != 0 && boneNodes.Add(parent))
                    {
                        cur = parent;
                    }
                }

                var boneAttached = shapeDataMap.Keys
                    .Where(shapeIdx => !shapeSkinInstanceMap.ContainsKey(shapeIdx) &&
                                       parentOf.TryGetValue(shapeIdx, out var parent) && boneNodes.Contains(parent) &&
                                       !HasTextureBearingProperty(nif, shapePropertyMap.GetValueOrDefault(shapeIdx)))
                    .ToList();
                foreach (var idx in boneAttached)
                {
                    LogShapeDrop(data, nif, idx,
                        "bone-attached proxy (unskinned, untextured shape parented to a skin bone)");
                    shapeDataMap.Remove(idx);
                    shapePropertyMap.Remove(idx);
                    shapeSkinInstanceMap.Remove(idx);
                }
            }
        }

        static bool HasTextureBearingProperty(NifInfo nif, List<int>? propertyRefs)
        {
            if (propertyRefs is null) return false;
            foreach (var propertyRef in propertyRefs)
            {
                if (propertyRef < 0 || propertyRef >= nif.Blocks.Count) continue;
                if (nif.Blocks[propertyRef].TypeName
                    is "NiTexturingProperty" or "BSShaderPPLightingProperty"
                    or "BSShaderNoLightingProperty" or "BSLightingShaderProperty"
                    or "BSEffectShaderProperty")
                {
                    return true;
                }
            }

            return false;
        }

        // Compute world transforms by walking the scene graph from root.
        // Static NIF transforms represent the rest pose — animation overrides are not applied
        // since NiControllerSequence keyframes define runtime motion, not the initial pose.
        // When collectBillboards is set, shapes under a NiBillboardNode bake with the node's rotation
        // dropped (translation kept) and retain the authored per-frame camera-facing mode. TES4 rotate-about-up
        // shapes (modes 1 and 5) also keep the node's unstripped model-space frame, which Oblivion.exe faces in
        // (design FIRE-1 part C).
        var billboardShapes = collectBillboards ? new Dictionary<int, NifBillboardMode>() : null;
        var billboardNodeFrames = collectBillboards ? new Dictionary<int, Matrix4x4>() : null;
        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, nodeChildren, nodeTransforms, animOverrides,
            treatRootsAsIdentity, billboardShapes, billboardNodeFrames: billboardNodeFrames);

        Dictionary<int, ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)>
            shapeSkinning;

        if (bindPoseOnly || skipSkinning)
        {
            // Skip skinning — vertices stay in bind-pose space
            shapeSkinning = [];
        }
        else
        {
            // Build skinning data for each skinned shape
            // NiSkinData has HasVertexWeights=true after NIF conversion (vertex weights are
            // written from BSPackedAdditionalGeometryData during the NiSkinData expansion)
            shapeSkinning = NifSkinningExtractor.BuildShapeSkinningData(data, nif, shapeSkinInstanceMap, shapeDataMap,
                nodeTransforms, externalBoneTransforms, externalPoseDeltas);
        }

        // Skyrim SE: the vertices of a skinned shape are in its skin partition, posed by the nodes of the file itself.
        var partitionMeshes = bindPoseOnly || skipSkinning ? null : SkyrimSePartitionMeshReader.TryCreate(data, nif);

        // bindPoseOnly: strip ALL transforms (vertices in raw mesh-local space) — used for alignment offset
        // skipSkinning: skip bone skinning but KEEP scene graph transforms — used for eye meshes
        var effectiveTransforms = bindPoseOnly ? new Dictionary<int, Matrix4x4>() : nodeTransforms;

        // Extract geometry from each shape block
        var model = new NifRenderableModel();
        var fadeByMaterial = NifMaterialAlphaControllerCollector.Collect(data, nif);
        var glowByMaterial = NifMaterialGlowCollector.Collect(data, nif);
        if (hourGroupModelPath is not null)
        {
            NifHourGroupCollector.Extend(data, nif, hourGroupModelPath, ref glowByMaterial, ref fadeByMaterial);
        }

        // TES3/TES4-era scene-graph NiTextureEffect environment sphere maps (glass-armor chrome,
        // authored window reflections). Null for the overwhelmingly common NIF with no effects —
        // the resolver pre-scans block types before doing any work.
        var textureEffectEnvMaps = NifTextureEffectEnvironmentPolicy.ResolveShapeEnvironmentMaps(
            data, nif, nodeChildren, shapeDataMap.Keys, nodeTransforms);

        var bodySkinSources = NifOblivionBodySkinSourceReader.Create(data, nif);
        var ordinarySources = NifOblivionOrdinarySourceReader.Create(data, nif);
        foreach (var (shapeIndex, dataIndex) in shapeDataMap)
        {
            var isTreeAnimationShape = treeAnimationShapes.Contains(shapeIndex);
            // Resolve texture paths and shader flags from shader properties
            var shapeName = NifBlockParsers.ReadBlockName(
                data,
                nif.Blocks[shapeIndex],
                nif);
            NifShaderTextureMetadata? shaderMetadata = null;
            string? diffusePath = null;
            string? normalMapPath = null;
            var isEmissive = false;
            var legacyEmissiveSource = NifLegacyEmissiveSource.None;
            var starfieldColorPolicy = default(StarfieldMaterialColorPolicy);
            var starfieldAlphaPolicy = default(StarfieldMaterialAlphaPolicy);
            // SF-LAYERS Part B (item 9): the material's CE2 layer stack and whether its base layer scrolls, resolved
            // beside the Starfield policies below and decided after the scroll block (B1).
            StarfieldLayerStack? starfieldLayerStack = null;
            var starfieldBaseUvAnimated = false;
            // Default true: in practice, both hair and environment NIFs ship with BSShaderFlags2
            // bit 5 (Vertex_Colors) cleared, yet the engine applies vertex colors when present
            // (e.g., rust shading on nv_prospectorsaloon's metal sheets). Treat the flag as
            // advisory, not gating. (Skyrim+ BSLightingShaderProperty overrides this below — its
            // SLSF flags ARE authoritative.)
            var useVertexColors = true;
            // TREE_ANIM shapes use vertex alpha as wind-deformation data. Graph ancestry supplies
            // the initial fallback; readable SLSF2_Tree_Anim is folded in after metadata parsing.
            // Keep the raw byte stream, but do not feed that channel into surface coverage.
            var useVertexAlpha = !isTreeAnimationShape;
            string? specularMapPath = null;
            string? lightingMapPath = null;
            string? gradientMapPath = null;
            var gradientMapUse = EffectPaletteUse.Color;
            var gradientMapV = 0.5f;
            float? swapGradientMapV = null;
            string? bgsmGlowMapTexturePath = null;
            var bgsmEmissionColor = Vector3.Zero;
            string? environmentMapPath = null;
            var environmentMapScale = 0f;
            var environmentMapSmoothness = 0f;
            string? classicEnvironmentMapPath = null;
            string? classicEnvironmentMaskPath = null;
            var classicEnvironmentMapScale = 0f;
            var classicEnvironmentMapUsesWindowReflection = false;
            var classicEnvironmentMapIsSphereMap = false;
            var classicEnvironmentMapTakesLight = false;
            Quaternion? morrowindSphereRotation = null;
            string? classicParallaxHeightMapPath = null;
            var isDoubleSided = false;
            var hasAlphaBlend = false;
            var hasAlphaTest = false;
            byte alphaTestThreshold = 128;
            byte alphaTestFunction = 4; // GREATER
            byte srcBlendMode = 6; // SRC_ALPHA
            byte dstBlendMode = 7; // INV_SRC_ALPHA
            var materialAlpha = 1f;
            var materialGlossiness = 10f;
            var specularColor = (R: 0f, G: 0f, B: 0f);
            (float R, float G, float B)? materialDiffuse = null;
            string? legacyMaterialName = null;
            var isEyeEnvmap = false;
            var envMapScale = 0f;
            var isDecal = false;
            var effectTint = (R: 1f, G: 1f, B: 1f);
            var staticUvOffset = Vector2.Zero;
            var staticUvScale = Vector2.One;
            var materialUvScrollVelocity = Vector2.Zero;
            var clampTextureU = false;
            var clampTextureV = false;
            (float, float, float, float)? effectFalloff = null;
            var softParticleFalloffDepth = 0f;
            var hasUnsupportedRefraction = false;
            SkyObjectType? skyType = null;
            ushort? tes3ZBufferFlags = null;
            List<int>? propRefs = null;
            Fallout4ResolvedLightingMaterial? fallout4Material = null;
            var isFallout76Skin = false;
            var hasHairLight = false;
            string? hairStrandTexturePath = null;
            if (shapePropertyMap.TryGetValue(shapeIndex, out propRefs))
            {
                // Shader metadata drives vertex color modulation, emissive, and eye envmap flags
                // independently of whether textures can be resolved — read it unconditionally so
                // rendering without a texture BSA still respects these flags.
                shaderMetadata = NifTextureResolver.ReadShaderMetadata(data, nif, propRefs);
                if (shaderMetadata is not null)
                {
                    isTreeAnimationShape = NifVertexColorPolicy.IsTreeAnimation(
                        shaderMetadata,
                        isTreeAnimationShape);
                    staticUvOffset = shaderMetadata.UvOffset;
                    staticUvScale = shaderMetadata.UvScale;
                    softParticleFalloffDepth = shaderMetadata.SoftEffectFalloffDepth ?? 0f;
                    useVertexAlpha = NifVertexColorPolicy.UsesAlphaForOpacity(
                        shaderMetadata,
                        isTreeAnimationShape);
                    if (shaderMetadata.PropertyType == "TallGrassShaderProperty")
                    {
                        // FO3/FNV grass parity: TallGrassShader::PresetStages (0x82A9A810) sets the
                        // diffuse stage via BSShader::SetupDefaultStage(stage, 0, /*mode*/ 2, 1, 0),
                        // and SetupDefaultStage (0x82AD6420) maps mode==2 to NiD3D clamp byte 0 =
                        // CLAMP_S_CLAMP_T (tools/GhidraProject/tallgrass_stages_decompiled.txt).
                        // Grass card UVs intentionally overshoot the atlas (grasswasteland07 has 6
                        // corner verts at u up to 1.2324); a WRAP sampler wraps those corners onto
                        // the opposite atlas islands — stray wrong-island fragments on the cards.
                        clampTextureU = true;
                        clampTextureV = true;
                    }
                }

                // Self-illuminated (unlit) shaders: FO3/FNV BSShaderNoLightingProperty AND the Skyrim/
                // SE/FO4 BSEffectShaderProperty (fire, magic, glow, light shafts). Without the effect
                // case, every Skyrim effect shape was N·L-lit and rendered as a faceted, shaded "gem"
                // instead of a flat self-lit billboard.
                var isEffectShader = shaderMetadata?.PropertyType == "BSEffectShaderProperty";
                isEmissive = shaderMetadata?.PropertyType is "BSShaderNoLightingProperty"
                    or "BSEffectShaderProperty";

                // TES4 fixed-function lighting (design FIRE-1 part A): Oblivion.exe's render-state apply
                // 0x00776880 draws a lighting-mode-0 NiVertexColorProperty unlit, source 1 or 3 with the vertex
                // color and 0 or 2 with the material emissive (Read). That these shader-property-less shapes reach
                // that fixed-function apply is Inferred (O-9), so the route is a stated approximation.
                legacyEmissiveSource = NifLegacyEmissiveLightingPolicy.Resolve(
                    nif.BinaryVersion, shaderMetadata, NifBlockParsers.ReadVertexColorProperty(data, nif, propRefs));
                if (legacyEmissiveSource != NifLegacyEmissiveSource.None)
                {
                    isEmissive = true;
                    useVertexColors = NifLegacyEmissiveLightingPolicy.UsesVertexColorRgb(legacyEmissiveSource);
                    useVertexAlpha = useVertexAlpha &&
                                     NifLegacyEmissiveLightingPolicy.UsesVertexAlpha(legacyEmissiveSource);
                }

                // Morrowind fixed-function rules (MW-K8 R1, R2; NifTes3FixedFunctionPolicy): an effective
                // NiVertexColorProperty routes the vertex colors as Morrowind.exe's apply 0x6bb200 does ((0, 1) ignores
                // them, (1, 0) draws them unlit), and the effective NiZBufferProperty's Flags reach the transparency
                // stream. No property keeps the world root's draw (design D-1, D-2). The TES4 route above never fires
                // for 4.0.0.2, so the two cannot both apply.
                if (NifTes3FixedFunctionPolicy.Applies(nif.BinaryVersion) && shaderMetadata is null)
                {
                    var tes3Route = NifTes3FixedFunctionPolicy.VertexColorRoute(
                        NifBlockParsers.ReadVertexColorProperty(data, nif, propRefs));
                    if (tes3Route.Source != NifLegacyEmissiveSource.None)
                    {
                        legacyEmissiveSource = tes3Route.Source;
                        isEmissive = true;
                    }

                    useVertexColors = tes3Route.UseRgb;
                    useVertexAlpha = useVertexAlpha && tes3Route.UseAlpha;
                    tes3ZBufferFlags = NifRenderPropertyReader.ReadTes3ZBufferFlags(data, nif, propRefs);
                }

                // FO3/FNV no-lighting view-angle falloff — same engine term the FO4 BGEM path feeds
                // below (reference.frag |N·V| opacity ramp). Dust-storm shells, light-ray cones, and
                // glow-dome fills all author it; without it they render as solid silhouettes (the
                // "effects are largely opaque" report).
                if (shaderMetadata is { NoLightingFalloff: { } nlFalloff })
                {
                    effectFalloff = nlFalloff;
                }

                // Classic Skyrim inline BSEffect material terms. TESV's retail effect path computes
                // base = texture * vertexColor * (BaseColor.rgb * BaseColorScale), with optional
                // |N·V| falloff. Do NOT scene-light SLSF2_Effect_Lighting here: DetermineTechniqueID
                // gates its 0x20000 "Lit" permutation on BSEffectShaderProperty::bLightingEnabled,
                // and that retail static is zero-initialized with no writer in TESV.exe. Thus
                // WRLODWindowGlow01 actually selects 0x883 (Vc/Tex/Additive), not the available
                // 0x20883 permutation. Its packed LightingInfluence blends toward the per-placement
                // external-emittance color in that unlit shader; XEMI plumbing is placement work,
                // not a reason to incorrectly apply directional scene lighting to the cached mesh.
                if (shaderMetadata is { PropertyType: "BSEffectShaderProperty" } effectMetadata)
                {
                    var look = SkyrimEffectLook.Of(effectMetadata);
                    effectTint = look.Tint;
                    materialAlpha *= look.Opacity;
                    effectFalloff = look.Falloff ?? effectFalloff;
                    if (look.Strip is { } strip)
                    {
                        gradientMapPath = strip.Path;
                        gradientMapUse = strip.Use;
                        gradientMapV = look.StripRow;
                    }
                }

                // Defer this metadata flag until after external-material resolution. Most such
                // shapes are framebuffer-distortion helpers and remain omitted, but FO4 also sets
                // Fire_Refraction on an ordinary material-backed Nuka bottle surface.
                hasUnsupportedRefraction = NifRefractionShapePolicy.ShouldSkipUnsupportedDistortion(
                    nif.BsVersion,
                    shaderMetadata);

                // BSShaderFlags bit 17 = Eye_Environment_Mapping + EnvMapScale for eye specular
                if (shaderMetadata?.ShaderFlags is uint shaderFlags &&
                    shaderMetadata.EnvMapScale is float resolvedEnvMapScale)
                {
                    isEyeEnvmap = (shaderFlags & 0x20000u) != 0;
                    envMapScale = resolvedEnvMapScale;
                }

                // FO3/FNV BSShaderFlags bit 7 selects the separate SLS environment pass. Retail
                // SLS2057 samples slot 4 as a cube and uses slot 5 RED when present, otherwise the
                // normal map ALPHA, then multiplies that mask by the authored EnvMapScale. Keep this
                // payload separate from FO4's BGSM cubemap + _s.R/_s.G route.
                if (NifClassicEnvironmentMapPolicy.Resolve(shaderMetadata) is { } classicEnvironment)
                {
                    classicEnvironmentMapPath = classicEnvironment.CubeMapTexturePath;
                    classicEnvironmentMaskPath = classicEnvironment.MaskTexturePath;
                    classicEnvironmentMapScale = classicEnvironment.Scale;
                    classicEnvironmentMapUsesWindowReflection = classicEnvironment.UsesWindowReflection;
                    classicEnvironmentMapTakesLight = classicEnvironment.TakesSurfaceLight;
                }

                if (NifClassicParallaxPolicy.Resolve(shaderMetadata) is { } classicParallax)
                {
                    classicParallaxHeightMapPath = classicParallax.HeightMapTexturePath;
                }

                // Decal / Dynamic_Decal — bits 26/27 in both the FO3/FNV BSShaderFlags
                // (Decal_Single_Pass / Dynamic_Decal_Single_Pass) and the Skyrim+/FO4 SLSF1 enum.
                // The engine draws these coplanar overlays (grime, cracks, posters) with a depth
                // bias; the renderer keys a biased PSO off this flag.
                if (shaderMetadata?.ShaderFlags is uint decalFlags && (decalFlags & 0x0C000000u) != 0)
                {
                    isDecal = true;
                }

                // Skyrim+/FO4/FO76 BSLightingShaderProperty declares vertex-channel usage explicitly:
                // SLSF2_Vertex_Colors (flags2 bit 5) gates the RGB tint and SLSF1_Vertex_Alpha
                // (flags1 bit 3) gates the alpha channel. FO4 foliage stores WIND WEIGHT in vertex
                // alpha (trunk / thick branches = 0) with Vertex_Alpha CLEAR — multiplying that
                // alpha into the cutout test discards the entire trunk (TreeElmFree01) — and ships
                // non-visual data in RGB with Vertex_Colors clear (VineHanging05 tinting black).
                if (shaderMetadata is
                    { PropertyType: "BSLightingShaderProperty", ShaderFlags: not null, ShaderFlags2: { } lsf2 })
                {
                    useVertexColors = (lsf2 & 0x20u) != 0;
                }

                // Fall back to a legacy NiTexturingProperty base map (e.g. effects\ambient\
                // fxvulturesNV.nif) when no BSShader* property supplied a diffuse path — without
                // this the mesh resolves no texture and renders as the 1x1 white pixel.
                // Populated regardless of textureResolver: it is a pure string read, and callers
                // WITHOUT a resolver (the sky-dome NIF loader) still need the baked paths — the
                // resolver-gated version left TES4 sky shapes (SEStars.NIF) pathless, so Shivering
                // Isles rendered the generic star fallback instead of its purple SESky* layers.
                diffusePath = shaderMetadata?.DiffusePath
                              ?? NifTexturingPropertyReader.ResolveBaseTexturePath(data, nif, propRefs);
                normalMapPath = shaderMetadata?.NormalMapPath;

                // Starfield BSGeometry whose shader carries an EMPTY material name: nothing can ever
                // texture it — Starfield has no inline texture sets, the shader's .mat name is the
                // only route — and retail uses these as auxiliary/proxy shapes (flora and shrub
                // stand-ins, catwalk sub-shapes, warning-stripe glow strips; measured 12.5k placed
                // instances in Akila City). Rendering them bound to the white fallback painted bright
                // white geometry over otherwise-correct scenes, so the shape is skipped entirely.
                if (diffusePath is null && nif.BsVersion >= 170 &&
                    nif.Blocks[shapeIndex].TypeName == "BSGeometry")
                {
                    continue;
                }

                // NiStencilProperty DrawMode: DRAW_BOTH (3) = double-sided (no backface culling)
                isDoubleSided = NifDoubleSidedPolicy.Resolve(
                    NifBlockParsers.ReadIsDoubleSided(data, nif, propRefs),
                    shaderMetadata);

                // NiAlphaProperty: alpha blend/test flags, threshold, comparison function, and blend modes
                NifBlockParsers.ReadAlphaProperty(data, nif, propRefs, out hasAlphaBlend, out hasAlphaTest,
                    out alphaTestThreshold, out alphaTestFunction, out srcBlendMode, out dstBlendMode);

                if (isEffectShader && !hasAlphaBlend)
                {
                    if (nif is { BsVersion: 83 or 100, UserVersion: 12, IsBigEndian: false } &&
                        shaderMetadata!.EffectBaseColor is { } effectColor)
                    {
                        // Skyrim's ordinary batch allows blending when the effective property alpha is below one.
                        // For an unfaded static reference this is the effect material's BaseColor.A.
                        if (effectColor.A < 1f)
                        {
                            hasAlphaBlend = true;
                            srcBlendMode = 6;
                            dstBlendMode = 7;
                        }
                    }
                    else if (!hasAlphaTest)
                    {
                        hasAlphaBlend = true;
                    }
                }

                // NiMaterial alpha composes with the distinct inline BSEffect BaseColor.A term.
                // Assigning here discarded the effect opacity recovered above, making Skyrim's
                // blowing-snow planes (authored 0.4/0.6) render at alpha 1.
                materialAlpha *= NifBlockParsers.ReadMaterialAlpha(data, nif, propRefs);
                materialGlossiness = NifBlockParsers.ReadMaterialGlossiness(data, nif, propRefs);
                legacyMaterialName = NifBlockParsers.ReadMaterialName(data, nif, propRefs);
                specularColor = NifBlockParsers.ReadMaterialSpecularColor(data, nif, propRefs);
                // Legacy (BsVersion < 26) ambient/diffuse lanes only; FO3+ streams yield null here,
                // which keeps the untextured white-fallback bind inert for those games.
                materialDiffuse = NifMaterialDiffusePolicy.Carry(
                    nif.BsVersion, NifBlockParsers.ReadMaterialDiffuse(data, nif, propRefs));

                // BS155 empty-Name shaders carry their own typed data, including FaceGen's generated textures.
                // These are CRC flag lists, never Skyrim/FO4 bit fields. Use the existing static renderer's material
                // terms; the metadata retains the original values and any features this viewer does not implement.
                if (shaderMetadata?.Fallout76InlineShader is { } inline76)
                {
                    useVertexColors = inline76.Has(Fo76Flags.VertexColors);
                    useVertexAlpha = !isTreeAnimationShape && useVertexColors &&
                                     (!inline76.IsLighting || inline76.Has(Fo76Flags.VertexAlpha));
                    isDoubleSided |= inline76.Has(Fo76Flags.TwoSided);
                    isDecal |= inline76.Has(Fo76Flags.Decal) || inline76.Has(Fo76Flags.DynamicDecal);
                    clampTextureU = (inline76.TextureClampMode & 2) == 0;
                    clampTextureV = (inline76.TextureClampMode & 1) == 0;
                    if (inline76.IsLighting)
                    {
                        materialAlpha *= inline76.Alpha;
                        var strength = Math.Clamp(inline76.SpecularStrength, 0f, 1f);
                        specularColor = (inline76.SpecularColor.X * strength,
                            inline76.SpecularColor.Y * strength, inline76.SpecularColor.Z * strength);
                        var smooth = Math.Clamp(inline76.Smoothness, 0f, 1f);
                        materialGlossiness = 4f + smooth * smooth * 124f;
                        specularMapPath = shaderMetadata.GetTextureSlot(9) ?? shaderMetadata.GetTextureSlot(6);
                        lightingMapPath = shaderMetadata.GetTextureSlot(9) is null ? null : shaderMetadata.GetTextureSlot(10);
                        if (inline76.Has(Fo76Flags.ModelSpaceNormals))
                        {
                            normalMapPath = null; // Do not bind a model-space source as a tangent-space normal map.
                        }
                        isFallout76Skin = inline76.Has(Fo76Flags.SkinTint);
                        if (inline76.Has(Fo76Flags.GrayscaleToPaletteColor))
                        {
                            gradientMapPath = shaderMetadata.GetTextureSlot(3);
                            gradientMapV = inline76.GrayscaleToPaletteScale;
                        }
                        if (inline76.Has(Fo76Flags.HairTint))
                        {
                            hasHairLight = true;
                            hairStrandTexturePath = shaderMetadata.GetTextureSlot(11);
                        }
                        if (inline76.Has(Fo76Flags.EmitEnabled))
                        {
                            bgsmEmissionColor = inline76.EmissiveColor * inline76.EmissiveMultiple;
                            bgsmGlowMapTexturePath = inline76.Has(Fo76Flags.GlowMap)
                                ? shaderMetadata.GetTextureSlot(2) : null;
                        }
                    }
                    else
                    {
                        isEmissive = !inline76.Has(Fo76Flags.EffectLighting);
                        if (inline76.Has(Fo76Flags.Falloff))
                        {
                            effectFalloff = (inline76.Falloff.X, inline76.Falloff.Y,
                                inline76.Falloff.Z, inline76.Falloff.W);
                        }
                        softParticleFalloffDepth = inline76.Has(Fo76Flags.SoftEffect)
                            ? inline76.SoftFalloffDepth : 0f;
                    }
                }

                // FO4/FO76 external material (.bgsm/.bgem): the engine gives the material's render state
                // priority over the NIF's inline NiAlphaProperty/NiStencilProperty — the NIF commonly
                // authors threshold 128 while the material lowers it (Vine.BGSM = 92) and enables
                // two-sided, so trusting the inline state alpha-erodes foliage and backface-culls half
                // its leaf cards. Also expand the material's texture slots to their real .dds paths:
                // the normal map (slot 1) otherwise never reaches the submesh (the material path rode in
                // the diffuse slot only) — this is what enables FO4 bump mapping downstream.
                // FO4-MATERIALS: a Fallout 4 BSLightingShaderProperty binds its material by Fallout4.exe's rule (R1):
                // the raw Name, no extension test, through BSResource::PrepareName. Only with a texture resolver: the
                // resolver-less callers (sky loaders, deferred material readers) keep the earlier route.
                var fallout4Facts = textureResolver is not null ? shaderMetadata?.Fallout4Lighting : null;
                var materialPath = fallout4Facts is not null
                    ? Fallout4MaterialName.Prepare(fallout4Facts.MaterialName)
                    : shaderMetadata?.MaterialPath
                      ?? (diffusePath is not null &&
                          (diffusePath.EndsWith(".bgsm", StringComparison.OrdinalIgnoreCase) ||
                           diffusePath.EndsWith(".bgem", StringComparison.OrdinalIgnoreCase))
                          ? diffusePath
                          : null);
                BgsmMaterial? externalMaterial = null;

                // FO4/FO76 material swap (MSWP): substitute the replacement material BEFORE reading render
                // state, so alpha/two-sided/specular/gradient and the texture-slot expansion below all come
                // from the swap target. Normalizing here makes the lookup match the swap table's
                // pre-normalized paths regardless of the NIF's baked casing/absolute-build-path form.
                // Covers both the shader-declared MaterialPath and the raw-.bgsm-in-diffuse fallback,
                // since both merge into this one local. The palette row belongs to the original's name,
                // so a swap may change only the row.
                string? originalSwapMaterialPath = null;
                if (materialPath is not null && materialSwaps is not null)
                {
                    var swapKey = NifTexturePathUtility.Normalize(materialPath);
                    swapGradientMapV = materialSwaps.ColorRemappingIndex(swapKey);
                    if (materialSwaps.Replace(swapKey) is { } swapped)
                    {
                        originalSwapMaterialPath = materialPath;
                        materialPath = swapped;
                    }
                }

                // Starfield's external .mesh colour stream is shader data whose base-surface use is
                // declared only in materialsbeta.cdb. Resolve the effective lowest-layer policy once
                // beside the texture/material path; NifSubmeshExtractor then fails closed if the
                // database/path chain is unavailable or the supported composition is not selected.
                if (materialPath is not null && textureResolver is not null &&
                    MaterialTexturePathResolver.IsStarfieldMaterialPath(materialPath))
                {
                    starfieldColorPolicy = textureResolver.ResolveStarfieldBaseColorPolicy(materialPath);
                    starfieldAlphaPolicy = textureResolver.ResolveStarfieldAlphaPolicy(materialPath);
                    var materialAnimation =
                        textureResolver.ResolveStarfieldBaseLayerUvAnimation(materialPath);
                    // SF-LAYERS Part B (item 9): the stack through the selected-source database (item 5), and B1 d's
                    // base fact: the base layer's UV-offset loop resolved with a nonzero velocity.
                    starfieldLayerStack = textureResolver.ResolveStarfieldLayerStack(materialPath);
                    starfieldBaseUvAnimated = materialAnimation.IsResolved &&
                                              materialAnimation.Velocity != Vector2.Zero;
                    if (materialAnimation.IsResolved)
                    {
                        var starfieldUv = textureResolver.ResolveStarfieldOrmPolicy(materialPath);
                        if (starfieldUv.IsResolved &&
                            !starfieldUv.HasMalformedStaticComponents &&
                            starfieldUv.UvChannel == StarfieldMaterialUvChannel.One &&
                            starfieldUv.TextureAddressMode == StarfieldMaterialTextureAddressMode.Wrap)
                        {
                            // BSBind::Float2DCurveController replaces UVOffset at runtime. The
                            // bounded material reader admits only linear loops, which map exactly to
                            // the renderer's existing per-draw UV-scroll constant. Scale still comes
                            // from the bound layer-zero UV stream; the controller supplies its offset.
                            staticUvScale = starfieldUv.UvScale;
                            staticUvOffset = materialAnimation.InitialOffset;
                            materialUvScrollVelocity = materialAnimation.Velocity;
                        }
                    }

                    // CE2 root ParamBool and the authored shader model both write Flag_TwoSided.
                    // A positive resolved material value can safely widen inline NIF state; an
                    // unresolved/false value does not erase an independently authored stencil flag.
                    isDoubleSided |= textureResolver.ResolveStarfieldRootTwoSided(materialPath) == true;

                    // CE2 ShaderRoute::Water is the material-authored equivalent of the classic
                    // WaterShaderProperty classification below. Carry it through the existing
                    // sentinel so World Viewer diverts the real external-mesh triangles into
                    // WaterRenderer12 and Mesh Viewer/GLB retains the translucent fallback.
                    _ = StarfieldWaterMaterialRoute.TryApply(
                        materialPath,
                        textureResolver,
                        ref diffusePath,
                        ref starfieldColorPolicy,
                        ref starfieldAlphaPolicy,
                        ref hasAlphaBlend,
                        ref hasAlphaTest,
                        ref materialAlpha);
                }

                var resolvedMaterial = materialPath is not null ? textureResolver?.TryGetMaterial(materialPath) : null;
                // A swap that resolves to no material leaves the original whole BGSM/BGEM state in place, not just
                // its later diffuse lookup (BGSModelMaterialSwap::Apply skips the shape when BSMaterialDB::Demand
                // fails). Null is the resolver's existing absent/unparseable result; exceptions and cancellation
                // still propagate. CE2 .mat stays separate.
                if (resolvedMaterial is null && textureResolver is not null && nif.BsVersion is >= 130 and <= 155 &&
                    originalSwapMaterialPath is not null &&
                    (originalSwapMaterialPath.EndsWith(".bgsm", StringComparison.OrdinalIgnoreCase) ||
                     originalSwapMaterialPath.EndsWith(".bgem", StringComparison.OrdinalIgnoreCase)))
                {
                    materialPath = originalSwapMaterialPath;
                    resolvedMaterial = textureResolver.TryGetMaterial(materialPath);
                }
                if (fallout4Facts is not null && resolvedMaterial is not { IsEffect: true })
                {
                    // FO4-MATERIALS rules R2 to R6 and R11 (Fallout4MaterialPrecedence): the material file's WHOLE
                    // texture set with engine defaults (no per-slot block fallback), the alpha property it creates,
                    // edits or removes, the shaders' a < t test (its byte form here, the float t carried by the decoder),
                    // its opacity and flag bits REPLACING the block's, and the light-pass scalars.
                    var fallout4 = Fallout4MaterialPrecedence.Resolve(fallout4Facts, resolvedMaterial, materialPath);
                    fallout4Material = fallout4;
                    externalMaterial = resolvedMaterial;
                    if (fallout4.HasMaterial)
                    {
                        var alpha = fallout4.Alpha.State;
                        hasAlphaBlend = alpha?.BlendEnabled ?? false;
                        hasAlphaTest = alpha?.TestEnabled ?? false;
                        srcBlendMode = alpha?.SourceFactor ?? (byte)6;
                        dstBlendMode = alpha?.DestinationFactor ?? (byte)7;
                        isDoubleSided = fallout4.IsDoubleSided;
                        isDecal = fallout4.IsDecal;
                    }

                    // C24: the shaders discard a < t whatever the stored function. The submesh carries its exact
                    // 8-bit form, GREATER against the largest discarded byte, for the byte consumers (CPU rasterizer,
                    // alpha classifier, GLB packer; review PB-2); the D3D12 decoder compares GEQUAL against the float t.
                    alphaTestFunction = 4;
                    alphaTestThreshold = Fallout4MaterialPrecedence.AlphaTestGreaterThreshold(
                        fallout4.Alpha.State?.Threshold ?? (byte)0);
                    materialAlpha = fallout4.Opacity;
                    diffusePath = fallout4.Slot(0);
                    normalMapPath = fallout4.Slot(1);
                    // With the switch off constant 1.y is 0, so the mask (and the environment weight) is 0 whatever
                    // _s holds: the map is not bound then, which draws the same pixels.
                    specularMapPath = fallout4.SpecularScale > 0f ? fallout4.Slot(7) : null;
                    // R10: like _s above, the cube is bound only where its weight can be other than zero.
                    if (fallout4.EnvironmentContributes && fallout4.EnvironmentCubePath is { } cubePath)
                    {
                        environmentMapPath = cubePath;
                        environmentMapScale = fallout4.EnvironmentScale;
                        environmentMapSmoothness = fallout4.Smoothness;
                    }

                    hasHairLight = (fallout4.Flags1 & Fallout4MaterialPrecedence.HairFlag1) != 0;
                    hairStrandTexturePath = hasHairLight ? fallout4.Slot(2) : null;
                    staticUvOffset = fallout4.UvOffset;
                    staticUvScale = fallout4.UvScale;
                    if (fallout4.WrapU is { } wrapU)
                    {
                        clampTextureU = !wrapU;
                    }

                    if (fallout4.WrapV is { } wrapV)
                    {
                        clampTextureV = !wrapV;
                    }

                    if (resolvedMaterial is { } fallout4File)
                    {
                        if (TryResolveBgsmEmission(fallout4File, out var glowPath, out var emission))
                        {
                            bgsmGlowMapTexturePath = glowPath;
                            bgsmEmissionColor = emission;
                        }

                        // R11: the palette lookup keeps BMT's gradient gate (file byte 62; Inferred).
                        if (!string.IsNullOrEmpty(fallout4File.GradientMap))
                        {
                            gradientMapPath = fallout4File.GradientMap;
                            gradientMapV = fallout4File.GradientMapV;
                        }
                    }
                }
                else if (resolvedMaterial is { } bgsm)
                {
                    externalMaterial = bgsm;
                    isFallout76Skin = nif.BsVersion == 155 && bgsm is { IsEffect: false, StoredSkinTint: true };
                    hasHairLight = nif.BsVersion == 155 && bgsm is { IsEffect: false, StoredHair: true };
                    hairStrandTexturePath = hasHairLight ? bgsm.StrandMap : null;
                    if (bgsm.IsEffect)
                    {
                        if (nif is { BsVersion: 130, IsBigEndian: false } && bgsm.Version == 2)
                        {
                            // ApplyMaterialData handles the shape's alpha property before the draw chooses a blend mode.
                            var shapeAlpha = NifShaderTexturePropertyReader.ReadFallout4AlphaProperty(data, nif, propRefs);
                            var alpha = Fallout4MaterialPrecedence.ResolveAlpha(shapeAlpha, bgsm).State;
                            var blendsByOpacity = alpha?.BlendEnabled != true && bgsm.Alpha < 1f;
                            hasAlphaBlend = alpha?.BlendEnabled == true || blendsByOpacity;
                            hasAlphaTest = alpha?.TestEnabled == true;
                            srcBlendMode = blendsByOpacity ? (byte)6 : alpha?.SourceFactor ?? (byte)6;
                            dstBlendMode = blendsByOpacity ? (byte)7 : alpha?.DestinationFactor ?? (byte)7;
                            if (hasAlphaTest)
                            {
                                alphaTestThreshold = alpha!.Value.Threshold;
                                alphaTestFunction = 4;
                            }
                        }
                        else if (bgsm.AlphaBlendEnabled || bgsm.AlphaTestEnabled)
                        {
                            hasAlphaBlend = bgsm.AlphaBlendEnabled;
                            hasAlphaTest = bgsm.AlphaTestEnabled;
                            alphaTestThreshold = bgsm.AlphaTestThreshold;
                            alphaTestFunction = 4; // GREATER — material thresholding implies greater mode
                            srcBlendMode = bgsm.SourceBlendMode;
                            dstBlendMode = bgsm.DestinationBlendMode;
                        }

                        // Scene-light two classes of effect material the blanket effect-shader
                        // emissive otherwise renders full-bright at night:
                        //  • "Effect Lighting" — the material explicitly asks to be lit;
                        //  • decals (HitTechStain.BGEM on HitExtAStainsWall2x2 authors effect-
                        //    lighting OFF + decal ON) — in-engine these read dark at night only
                        //    because the global night imagespace/tonemap dims unlit surfaces too,
                        //    which this viewer doesn't model. A decal is a surface overlay, so
                        //    shading it with the scene is the faithful approximation; genuinely
                        //    glowing effects (fires, beams) are not decals and stay emissive.
                        if (bgsm.EffectLightingEnabled || bgsm.Decal)
                        {
                            isEmissive = false;
                        }

                        // The effect-fragment terms the engine multiplies into every pixel
                        // (fo76utils getDiffuseColor_Effect): rgb ×= baseColor × scale, and — when
                        // falloff is enabled — alpha ramps by |N·V| between the start/stop angles.
                        // Without these, crossed-plane mist blobs (MistLargeRoundDusty01) rendered
                        // every plane at full white opacity and additively clipped whole scenes.
                        var tintScale = bgsm.BaseColorScale;
                        effectTint = (
                            bgsm.BaseColor.X * tintScale,
                            bgsm.BaseColor.Y * tintScale,
                            bgsm.BaseColor.Z * tintScale);
                        if (bgsm.FalloffEnabled)
                        {
                            effectFalloff = (
                                bgsm.FalloffStartAngle, bgsm.FalloffStopAngle,
                                bgsm.FalloffStartOpacity, bgsm.FalloffStopOpacity);
                        }
                    }
                    else
                    {
                        hasAlphaBlend = bgsm.AlphaBlendEnabled;
                        hasAlphaTest = bgsm.AlphaTestEnabled;
                        alphaTestThreshold = bgsm.AlphaTestThreshold;
                        alphaTestFunction = 4;
                        srcBlendMode = bgsm.SourceBlendMode;
                        dstBlendMode = bgsm.DestinationBlendMode;
                        if (bgsm.SpecularEnabled && bgsm.SpecularStrength > 0f)
                        {
                            var s = Math.Min(bgsm.SpecularStrength, 1f);
                            specularColor = (bgsm.SpecularColor.X * s, bgsm.SpecularColor.Y * s,
                                bgsm.SpecularColor.Z * s);
                            // Smoothness is 0–1 (not an exponent); map to the Blinn-Phong exponent the
                            // shader expects — rough ≈ 4, mirror-smooth ≈ 128.
                            var smooth = Math.Clamp(bgsm.SpecularSmoothness, 0f, 1f);
                            materialGlossiness = 4f + smooth * smooth * 124f;
                            // Per-texel mask: FO4 SmoothSpec (slot 6) / FO76 reflectance (slot 8).
                            // Without it the shader keeps specular OFF for BC5 normal maps — a
                            // uniform mask blows out whole scenes.
                            specularMapPath = bgsm.GetTexturePath(6) ?? bgsm.GetTexturePath(8);
                        }

                        // FO4 cubemap environment mapping (slot 4 + scale): the dominant "shiny"
                        // term for metal/gloss materials (2,381 of FO4's 6,616 BGSMs enable it).
                        // The scale already folds in the RAW specular strength (fo76utils computes
                        // it before the specular-enable normalization), so a specular-DISABLED
                        // material can still reflect — which is why the _s mask is requested here
                        // independently of the specular block above (the shader masks the env term
                        // by _s.R and mods smoothness by _s.G; fo76utils draws no env term without
                        // textureS). A handful of materials enable the term with an EMPTY slot 4 —
                        // the engine (and fo76utils render.cpp) substitutes the default outdoor
                        // cube for those.
                        if (bgsm.EnvironmentMapScale > 0f)
                        {
                            environmentMapPath = string.IsNullOrEmpty(bgsm.EnvironmentMap)
                                ? DefaultEnvironmentCubemapPath
                                : bgsm.EnvironmentMap;
                            environmentMapScale = bgsm.EnvironmentMapScale;
                            environmentMapSmoothness = Math.Clamp(bgsm.SpecularSmoothness, 0f, 1f);
                            specularMapPath ??= bgsm.GetTexturePath(6) ?? bgsm.GetTexturePath(8);
                        }

                        // Fallout 76 lights a surface by its reflectance and lighting textures alone. The numbers
                        // read above stand in only for the few hundred materials that name neither texture.
                        lightingMapPath = null;
                        if (nif.BsVersion == 155 && bgsm.GetTexturePath(8) is { } reflectancePath &&
                            bgsm.GetTexturePath(9) is { } lightingPath)
                        {
                            specularMapPath = reflectancePath;
                            lightingMapPath = lightingPath;
                        }

                        // Regular BGSM emission is an additive material term, not the legacy
                        // NoLighting/BGEM IsEmissive route. Preserve it independently so a later
                        // FO4/FO76 shader can sample slot 2 without changing the base pass identity.
                        if (TryResolveBgsmEmission(bgsm, out var glowPath, out var emission))
                        {
                            bgsmGlowMapTexturePath = glowPath;
                            bgsmEmissionColor = emission;
                        }
                    }

                    isDoubleSided |= bgsm.TwoSided;
                    isDecal |= bgsm.Decal;
                    materialAlpha = nif is { BsVersion: 130, IsBigEndian: false } && bgsm is { IsEffect: true, Version: 2 }
                        ? bgsm.Alpha : materialAlpha * bgsm.Alpha;
                    // External materials override the inline shader-property transform in the engine.
                    staticUvOffset = bgsm.UvOffset;
                    staticUvScale = bgsm.UvScale;
                    // BGSM/BGEM store independent tiling enables. The old renderer retained the bits
                    // in BgsmMaterial but always sampled WRAP, which made non-tiled effect sheets bleed
                    // across their opposite edge after applying an authored UV transform.
                    clampTextureU = !bgsm.TileU;
                    clampTextureV = !bgsm.TileV;
                    if (!string.IsNullOrEmpty(bgsm.Diffuse))
                    {
                        diffusePath = bgsm.Diffuse;
                    }

                    if (!string.IsNullOrEmpty(bgsm.Normal))
                    {
                        normalMapPath = bgsm.Normal;
                    }

                    if (!string.IsNullOrEmpty(bgsm.GradientMap))
                    {
                        gradientMapPath = bgsm.GradientMap;
                        gradientMapV = bgsm.GradientMapV;
                    }
                }

                if (hasUnsupportedRefraction &&
                    NifRefractionShapePolicy.ShouldSkipUnsupportedDistortion(
                        nif.BsVersion,
                        shaderMetadata,
                        externalMaterial is { IsEffect: false } ? externalMaterial.Diffuse : null))
                {
                    LogShapeDrop(data, nif, shapeIndex,
                        "unsupported refraction helper (no parsed FO4 BGSM diffuse surface)");
                    continue;
                }

                // WaterShaderProperty: placeable water (waterp*, cave/pool/reflecting-pool water) ships
                // NO diffuse texture — the engine renders it through its dedicated water system. Tag it
                // with the water-surface sentinel + force alpha-blend so it reads as a see-through water
                // surface. In the D3D12 worldspace viewer, ReferenceMeshCache12 recognizes this sentinel
                // and DIVERTS the submesh to the dedicated WaterRenderer12 (real Fresnel/ripple/depth-
                // fade shader, same as cell water) — it never draws as a reference slab. Other paths
                // (standalone NIF render/export) have no water renderer, so the sentinel maps to the
                // built-in translucent water-blue tile; without it the submesh would fall back to the
                // 1×1 white pixel and render as an opaque white slab.
                foreach (var propRef in propRefs)
                {
                    if (propRef < 0 || propRef >= nif.Blocks.Count)
                    {
                        continue;
                    }

                    // "WaterShaderProperty" is the Oblivion/legacy type; Skyrim/FO3/FNV placeable water ships
                    // the BS-prefixed "BSWaterShaderProperty" (nif.xml: "different from WaterShaderProperty").
                    // Match both, or Skyrim water (Water\Tundra*…WaterA.nif) misses the water path and renders
                    // as an opaque white slab.
                    var waterType = nif.Blocks[propRef].TypeName;
                    if (string.Equals(waterType, "WaterShaderProperty", StringComparison.Ordinal) ||
                        string.Equals(waterType, "BSWaterShaderProperty", StringComparison.Ordinal))
                    {
                        diffusePath = RenderableSubmesh.WaterSurfaceTexturePath;
                        hasAlphaBlend = true;
                        if (materialAlpha >= 0.999f) materialAlpha = 0.5f;
                        break;
                    }
                }

                // SkyShaderProperty (FO3/FNV) / BSSkyShaderProperty (Skyrim+): a layer of a climate sky
                // NIF (atmosphere / stars / clouds). Classify it by its Sky Object Type and take the baked
                // texture from the sky-shader's own FileName (the gradient atmosphere layer has none). The
                // sky renderer keys blend + texture-source off SkyType — version-driven, not a heuristic.
                foreach (var propRef in propRefs)
                {
                    if (propRef < 0 || propRef >= nif.Blocks.Count)
                    {
                        continue;
                    }

                    var typeName = nif.Blocks[propRef].TypeName;
                    if (typeName is not ("SkyShaderProperty" or "BSSkyShaderProperty"))
                    {
                        continue;
                    }

                    var block = nif.Blocks[propRef];
                    skyType = SkyNifTextureHarvester.ReadSkyObjectType(data, block.DataOffset, block.Size,
                        nif.IsBigEndian);
                    if (SkyNifTextureHarvester.TryReadSkyShaderProperty(
                            data, block.DataOffset, block.Size, nif.IsBigEndian, out _, out var skyFile) &&
                        !string.IsNullOrWhiteSpace(skyFile))
                    {
                        diffusePath = skyFile;
                    }

                    break;
                }
            }

            // Scene-graph NiTextureEffect ENVIRONMENT_MAP (TES3 chrome, TES4-era authored window
            // reflections): rides the classic env payload as a 2D SPHERE map. Applied regardless
            // of NiTexturingProperty ApplyMode (investigation 2026-08-19: retail authors plain
            // MODULATE beside these effects — the effect itself is the entire signal) and
            // independent of propRefs (TES3 chrome shapes often carry no texturing property at
            // all). An authored BSShader classic env pass would win; the two never co-occur in
            // practice (BSShader* is FO3+, NiTextureEffect authoring is TES3/TES4-era).
            if (textureEffectEnvMaps is not null && classicEnvironmentMapPath is null &&
                textureEffectEnvMaps.TryGetValue(shapeIndex, out var sphereSource))
            {
                classicEnvironmentMapPath = sphereSource.TexturePath;
                if (sphereSource.Tes3Rotation is { } rotation && !hasAlphaBlend && !hasAlphaTest &&
                    NifTexturingPropertyReader.HasTes3BaseOnlyMap(data, nif, propRefs))
                {
                    morrowindSphereRotation = rotation;
                }
                classicEnvironmentMapScale = NifTextureEffectEnvironmentPolicy.DefaultScale;
                // TES4 window env effects use the window sign convention (SLS2058-equivalent
                // reflect(V,N)); it also lets the "Window reflections" video toggle gate them.
                classicEnvironmentMapUsesWindowReflection = true;
                classicEnvironmentMapIsSphereMap = true;
            }

            // Look up skinning data for this shape (null if not skinned or bind-pose mode)
            ((int BoneIdx, float Weight)[][] PerVertexInfluences, Matrix4x4[] BoneSkinMatrices)? skinning =
                shapeSkinning.TryGetValue(shapeIndex, out var sd) ? sd : null;

            // A verified target owns these deltas; callers without proof retain the legacy first-skinned route.
            float[]? shapeMorphDeltas = null;
            if (preSkinMorphDeltas != null && skinning != null &&
                (preSkinMorphTarget is null || preSkinMorphTarget.Matches(shapeIndex, dataIndex)))
            {
                shapeMorphDeltas = preSkinMorphDeltas;
                preSkinMorphDeltas = null;
            }

            var submesh = NifBlockParsers.ExtractSubmesh(data, nif, shapeIndex, dataIndex, effectiveTransforms,
                shapeName, shaderMetadata, diffusePath, normalMapPath, isEmissive, skinning, useVertexColors,
                isDoubleSided,
                hasAlphaBlend, hasAlphaTest, alphaTestThreshold, alphaTestFunction,
                isEyeEnvmap, envMapScale, srcBlendMode, dstBlendMode, materialAlpha, materialGlossiness,
                specularColor, useDualQuaternionSkinning, shapeMorphDeltas, externalMeshLoader,
                onExternalMeshDecodeFailure, starfieldColorPolicy, starfieldAlphaPolicy, precombinedGeometry,
                partitionMeshes);
            if (submesh != null)
            {
                submesh.SourceBlockIndex = shapeIndex;
                submesh.SkyType = skyType;
                submesh.Tes3ZBufferFlags = tes3ZBufferFlags;
                submesh.EngineSpecularOff = NifTes3FixedFunctionPolicy.Applies(nif.BinaryVersion);
                submesh.Fallout4Material = fallout4Material;
                submesh.IsFallout76Skin = isFallout76Skin;
                submesh.HasHairLight = hasHairLight;
                submesh.HairStrandTexturePath = hairStrandTexturePath;
                if (billboardShapes?.TryGetValue(shapeIndex, out var billboardMode) == true)
                {
                    submesh.IsBillboard = true;
                    submesh.BillboardMode = billboardMode;
                    // The frame describes the bake's stripped billboard frame, which a bind-pose bake lacks.
                    if (!bindPoseOnly && billboardNodeFrames?.TryGetValue(shapeIndex, out var nodeFrame) == true)
                    {
                        submesh.BillboardNodeFrame = nodeFrame;
                    }
                }

                submesh.MaterialDiffuse = materialDiffuse;
                submesh.LegacyMaterialName = legacyMaterialName;
                submesh.AuthoredOblivionBodySkinAmbientColor = bodySkinSources?.ReadAmbientColor(shapeIndex);
                submesh.HasAuthoredOblivionBodySkinInputs = submesh.AuthoredOblivionBodySkinAmbientColor is not null;
                submesh.AuthoredOblivionBodySkinDiffusePath =
                    submesh.HasAuthoredOblivionBodySkinInputs ? diffusePath : null;
                submesh.AuthoredOblivionOrdinaryDiffusePath =
                    ordinarySources?.ReadDiffusePath(shapeIndex);
                submesh.HasAuthoredOblivionOrdinaryInputs = submesh.AuthoredOblivionOrdinaryDiffusePath is not null;
                submesh.HasAuthoredOblivionHairLayerInputs =
                    NifOblivionHairSourceReader.IsEligible(data, nif, shapeIndex);
                submesh.FalloutHair = FalloutHairMaterialPolicy.Resolve(nif, shaderMetadata);
                submesh.SpecularMapTexturePath = specularMapPath;
                submesh.LightingMapTexturePath = lightingMapPath;
                submesh.GradientMapTexturePath = gradientMapPath;
                submesh.GradientMapUse = gradientMapUse;
                submesh.GradientMapV = swapGradientMapV ?? gradientMapV;
                submesh.HasSwapGradientMapV = swapGradientMapV is not null;
                submesh.BgsmGlowMapTexturePath = bgsmGlowMapTexturePath;
                submesh.BgsmEmissionColor = bgsmEmissionColor;
                if (shaderMetadata?.SkyrimGlow is { } glow)
                {
                    (submesh.BgsmEmissionColor, submesh.BgsmGlowMapTexturePath, submesh.EmissionTakesColor) =
                        (glow.Color, glow.TexturePath, true);
                }

                submesh.EnvironmentMapTexturePath = environmentMapPath;
                submesh.EnvironmentMapScale = environmentMapScale;
                submesh.EnvironmentMapSmoothness = environmentMapSmoothness;
                submesh.ClassicEnvironmentMapTexturePath = classicEnvironmentMapPath;
                submesh.ClassicEnvironmentMaskTexturePath = classicEnvironmentMaskPath;
                submesh.ClassicEnvironmentMapScale = classicEnvironmentMapScale;
                submesh.ClassicEnvironmentMapUsesWindowReflection =
                    classicEnvironmentMapUsesWindowReflection;
                submesh.ClassicEnvironmentMapIsSphereMap = classicEnvironmentMapIsSphereMap;
                submesh.ClassicEnvironmentMapTakesLight = classicEnvironmentMapTakesLight;
                submesh.MorrowindSphereRotation = morrowindSphereRotation;
                submesh.ClassicParallaxHeightMapTexturePath =
                    classicParallaxHeightMapPath is not null &&
                    NifClassicParallaxPolicy.HasUsableGeometry(submesh)
                        ? classicParallaxHeightMapPath
                        : null;
                submesh.IsDecal = isDecal;
                submesh.EffectTint = effectTint;
                submesh.EffectFalloff = effectFalloff;
                submesh.SoftParticleFalloffDepth = softParticleFalloffDepth;
                submesh.UseVertexAlphaForOpacity =
                    nif.Blocks[shapeIndex].TypeName != "BSGeometry" && useVertexAlpha;
                submesh.LegacyEmissiveSource = isEmissive ? legacyEmissiveSource : NifLegacyEmissiveSource.None;
                submesh.IsTreeAnimation = isTreeAnimationShape;
                submesh.ClampTextureU = clampTextureU;
                submesh.ClampTextureV = clampTextureV;
                var isLighting30 = NifFalloutEmission.MarkLighting30(nif, shaderMetadata, submesh);
                NifMaterialAlphaControllerCollector.Apply(propRefs, fadeByMaterial, submesh);

                if (submesh.UVs is { } staticUvs &&
                    (staticUvOffset != Vector2.Zero || staticUvScale != Vector2.One))
                {
                    for (var ui = 0; ui + 1 < staticUvs.Length; ui += 2)
                    {
                        staticUvs[ui] = staticUvs[ui] * staticUvScale.X + staticUvOffset.X;
                        staticUvs[ui + 1] = staticUvs[ui + 1] * staticUvScale.Y + staticUvOffset.Y;
                    }
                }

                if (propRefs != null &&
                    submesh.UVs != null &&
                    NifTextureAnimationEvaluator.TryResolveBaseUvTransform(data, nif, propRefs, out var uvTransform))
                {
                    NifTextureAnimationEvaluator.ApplyInPlace(submesh.UVs, uvTransform);
                }

                // TES3-era NiUVController on the SHAPE (waterfalls, lava): a constant looping UV
                // ramp becomes a per-submesh scroll velocity the renderer animates via a per-draw
                // constant. Distinct from the NiTexturingProperty/NiTextureTransformController
                // static bake above — that path never handled NiUVController.
                if (submesh.UVs != null &&
                    NifUvScrollResolver.TryResolve(data, nif, shapeIndex, out var uvScroll))
                {
                    submesh.UvScrollVelocity = uvScroll;
                }
                else if (materialUvScrollVelocity != Vector2.Zero)
                {
                    submesh.UvScrollVelocity = materialUvScrollVelocity;
                }

                // SF-LAYERS Part B (items 7 and 9; B1, B13, B17): decided once, here, after the static UV bake,
                // the texture-transform bake and the scroll block above, so the base facts see what they did to
                // the mesh UVs. A candidate is a Starfield .mat whose stack has at least two authored layers (Part
                // A's Layers.Count, RESOLUTIONS U8): 0x10A and 0x6727 reach TryBuild and are refused there with
                // one-layer:, so their refusal is recorded. The refusal is not logged here: it travels through
                // the decoded mesh to the mesh cache, which records it.
                if (starfieldLayerStack is { Layers.Count: >= 2 } layerStack)
                {
                    var meshUvTransformed =
                        (submesh.UVs is not null && (staticUvOffset != Vector2.Zero || staticUvScale != Vector2.One))
                        || (propRefs != null && submesh.UVs != null
                            && NifTextureAnimationEvaluator.TryResolveBaseUvTransform(data, nif, propRefs, out _))
                        || submesh.UvScrollVelocity != Vector2.Zero;
                    var meshVertexColors = submesh.StarfieldMeshVertexColors;
                    var vertexCount = submesh.VertexCount;
                    var hasCompleteColors = meshVertexColors is not null &&
                                            meshVertexColors.LongLength == (long)vertexCount * 4;
                    // B1 g: only a BSGeometry has a .mesh COLOR stream to judge; any other shape fails g. A .mesh
                    // without one draws white paint, as the game's buffer does (part-b2, 8.9). B1 u: the second-set
                    // fact comes from the .mesh too (its second UV array); without one, channel Two reads the game's
                    // default (0, 1) (part-b2, 8.4). BaseFactsFor reads both from this submesh (review BR-1).
                    var baseFacts = StarfieldBlenderParameterMap.BaseFactsFor(
                        submesh,
                        isBsGeometry: nif.Blocks[shapeIndex].TypeName == "BSGeometry",
                        meshUvTransformed: meshUvTransformed,
                        baseUvAnimated: starfieldBaseUvAnimated);
                    submesh.StarfieldLayers =
                        StarfieldBlenderParameterMap.TryBuild(layerStack, baseFacts, out var layerDraw,
                            out var layerRefusal)
                            ? new StarfieldLayerStackSource(layerDraw, null, meshVertexColors,
                                starfieldColorPolicy.ResolveLayerStackFallbackState(vertexCount, hasCompleteColors))
                            : new StarfieldLayerStackSource(null, layerRefusal, null, default);
                }

                if (submesh.StarfieldLayers is not { Draw: not null })
                {
                    submesh.StarfieldMeshVertexColors = null;
                }

                // External_Emittance (classic BSShaderFlags bit 29 and Skyrim BSEffect). Lighting30
                // replaces only the raw emission RGB with the placed reference's XEMI color: its HDR
                // path still applies NiMaterial's emission multiplier, and an unresolved XEMI falls
                // back to the material RGB. Keep that lit route separate from the existing NoLighting/
                // BSEffect approximation below, where resolved XEMI modulates the full-bright tint and
                // an unresolved placement remains neutral.
                var externalEmittance = NifFalloutEmission.UsesExternalColor(shaderMetadata);
                submesh.UsesExternalEmittance = externalEmittance;
                submesh.ExternalEmittanceInfluence = externalEmittance &&
                                                     shaderMetadata!.PropertyType == "BSEffectShaderProperty"
                    ? shaderMetadata.EffectLightingInfluence ?? 1f
                    : 1f;

                if (isLighting30)
                {
                    NifFalloutEmission.ApplyLighting30(
                        data, nif, propRefs, externalEmittance, externalEmittanceColor, submesh);
                }

                if (!isLighting30 && externalEmittance && externalEmittanceColor is { } resolvedEmittance)
                {
                    var modulation = ExternalEmittanceResolver.Modulation(
                        resolvedEmittance, submesh.ExternalEmittanceInfluence);
                    submesh.EffectTint = (
                        submesh.EffectTint.R * modulation.X,
                        submesh.EffectTint.G * modulation.Y,
                        submesh.EffectTint.B * modulation.Z);
                }

                // Read animated emissive color from NiMaterialColorController chain
                if (propRefs != null && !externalEmittance && !isLighting30)
                {
                    var animEmissive = NifBlockParsers.ReadAnimatedEmissiveColor(data, nif, propRefs);
                    if (animEmissive.HasValue)
                    {
                        submesh.AnimatedEmissiveColor = animEmissive;
                        submesh.IsEmissive = true;
                    }
                }

                // Static material emissive: for self-illuminated shapes the NiMaterialProperty's
                // Emissive Color (× FO3+ Emissive Mult) IS the glow color the engine renders — the
                // diffuse is often just a white gradient sheet it tints. Read it whenever the shape
                // ended up emissive so the renderer can modulate (null = no material = draw as-is).
                if (propRefs != null && submesh.IsEmissive && !externalEmittance)
                {
                    submesh.EmissiveColor = NifBlockParsers.ReadMaterialEmissive(data, nif, propRefs);
                }

                NifFalloutEmission.ApplyPlaying(propRefs, glowByMaterial, externalEmittance, submesh);

                // Morrowind predates WaterShaderProperty. Its placed Vivec surface is an ordinary
                // legacy textured shape, so recognize only the combined retail material + animation
                // + horizontal-geometry signature. No model/shape/material name participates: a
                // broad "water" name heuristic would divert ordinary TES3 meshes and waterfalls.
                if (Tes3PlacedWaterClassifier.IsWaterSurface(nif.BinaryVersion, submesh))
                {
                    submesh.DiffuseTexturePath = RenderableSubmesh.WaterSurfaceTexturePath;
                }

                if (skinning != null) model.WasSkinned = true;
                model.Submeshes.Add(submesh);
                model.ExpandBounds(submesh.Positions);
            }
        }

        // Bake NiParticleSystem effects (NV whirlwinds, Oblivion Gates, FXDust) into camera-facing quad
        // clouds. Only on the worldspace/reference path (collectBillboards) — the same path that drives the
        // leaf-billboard VS these reuse; NPC/export paths don't render ambient particle systems. Skipped in
        // bind-pose alignment mode (no scene-graph transforms there).
        if (collectBillboards && !bindPoseOnly)
        {
            NifParticleSystemExtractor.Append(
                data, nif, model, nodeTransforms, nodeChildren, treatRootsAsIdentity,
                fadeByMaterial);
        }

        return model.HasGeometry || preserveEmptyModel ? model : null;
    }

    /// <summary>
    ///     Skeleton hierarchy: named bone transforms plus parent→child links.
    /// </summary>
    internal sealed record SkeletonHierarchy(
        Dictionary<string, Matrix4x4> BoneTransforms,
        List<(string Parent, string Child)> BoneLinks);
}
