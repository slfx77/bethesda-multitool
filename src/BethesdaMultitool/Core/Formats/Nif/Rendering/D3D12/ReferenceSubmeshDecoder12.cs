using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Per-call context that is not intrinsic to one <see cref="RenderableSubmesh" />: placed-record
///     texture overrides, stream-version policy, and animation routes discovered beside extraction.
/// </summary>
internal readonly record struct ReferenceSubmeshDecodeOptions12(
    string? DiffuseTexturePath,
    string? NormalMapTexturePath,
    float? GradientMapVOverride = null,
    NifInfo? Nif = null,
    NifSubmeshSkin? Skin = null,
    PhysicsLiteSwayDescriptor? PhysicsLiteSway = null,
    NifRigidNodeAnimation? RigidNodeAnimation = null,
    bool IncludeParticleRuntime = false,
    NifFlipbook? Flipbook = null,
    int FlameAttachmentOrdinal = -1,
    // Scene-only RBG model-normal route; ordinary/world decode retains its persistent payload contract.
    bool UseModelSpaceNormals = false,
    // The world's loan of vertex arrays for this model; null gives every submesh an array of its own.
    DecodedVertexLease12? VertexLease = null);

/// <summary>
///     The single CPU mapping from Bethesda-native <see cref="RenderableSubmesh" /> semantics to
///     the D3D12 reference renderer's decoded payload. Both placed-world decode and the standalone
///     native viewer use this mapper so alpha, vertex, specular, emission, environment, and shader
///     routing cannot drift between the two entry points.
/// </summary>
internal static class ReferenceSubmeshDecoder12
{
    /// <summary>Packs the submesh's vertices into an array on loan when the caller lends them.</summary>
    private static DecodedVertices12 BuildVertices(
        RenderableSubmesh submesh,
        in ReferenceSubmeshDecodeOptions12 options,
        bool preserveAuthoredVertexAlpha = false,
        byte[]? rawColorOverride = null)
    {
        // The skinner reads a skinned part's vertices for as long as the model is drawn, so they are never on loan.
        if (options.Skin is not null || options.VertexLease is not { } lease)
        {
            return GpuMeshUploader.BuildVertices(submesh, preserveAuthoredVertexAlpha, rawColorOverride);
        }

        var vertices = lease.Rent(submesh.VertexCount, out var destination);
        GpuMeshUploader.FillVertices(submesh, destination, preserveAuthoredVertexAlpha, rawColorOverride);
        return vertices;
    }

    internal static DecodedSubmesh12 Decode(
        RenderableSubmesh submesh,
        in ReferenceSubmeshDecodeOptions12 options)
    {
        ArgumentNullException.ThrowIfNull(submesh);

        var skinMaterial = submesh.OriginalSkyrimSkin;
        var diffusePath = skinMaterial?.DiffuseTexturePath ?? options.DiffuseTexturePath;
        var normalPath = skinMaterial?.NormalTexturePath ?? options.NormalMapTexturePath;
        var alphaState = NifAlphaClassifier.Classify(submesh, null);
        var alphaRenderMode = alphaState.RenderMode == NifAlphaRenderMode.AlphaToCoverage
            ? NifAlphaRenderMode.Blend
            : alphaState.RenderMode;
        var modelSpaceNormals = skinMaterial?.ModelSpaceNormals == true || options.UseModelSpaceNormals;
        var hasBump = (modelSpaceNormals ||
                       submesh.Tangents != null && submesh.Bitangents != null) &&
                      !string.IsNullOrEmpty(normalPath);

        var specularColor = new Vector3(
            submesh.SpecularColor.R,
            submesh.SpecularColor.G,
            submesh.SpecularColor.B);
        // FO4-MATERIALS: a resolved Fallout 4 lighting surface draws the read light pass. Its specular is gated in the
        // math (constant 1.y is 0 with the switch off), never by NifSpecularPolicy's block-bit and tint gate (C32), and
        // its smooth/spec map is the resolved engine slot 7 (null for the White default).
        var fallout4 = submesh.Fallout4Material;
        var specularEnabled = fallout4 is not null || NifSpecularPolicy.IsEnabled(submesh);
        // Emissive (no-lighting/effect) shapes use the existing specular-color constant lane as
        // their material glow tint. Animated emissive wins; authored black is the engine's
        // "unmodulated" case and therefore falls back to white instead of blacking out the mesh.
        // A TES4 lighting-mode-0 shape takes its fixed-function glow instead (design FIRE-1 part A):
        // white on the vertex-color route, the emissive with black kept on the material route.
        if (submesh.IsEmissive && NifLegacyEmissiveLightingPolicy.ResolveGlow(submesh) is { } legacyGlow)
        {
            specularColor = legacyGlow;
        }
        else if (submesh.IsEmissive)
        {
            var glow = submesh.AnimatedEmissiveColor ?? submesh.EmissiveColor;
            specularColor = glow is { } value && (value.R > 0f || value.G > 0f || value.B > 0f)
                ? new Vector3(value.R, value.G, value.B)
                : Vector3.One;
        }

        // The environment term still needs the _s mask/smoothness map when ordinary specular is
        // disabled. This matches the existing reference shader's FO4/FO76 route.
        // A Fallout 76 surface with its light textures reflects the surroundings, never the material's own cube.
        var hasEnvironmentMap = !string.IsNullOrEmpty(submesh.EnvironmentMapTexturePath) &&
                                submesh.EnvironmentMapScale > 0f && submesh.LightingMapTexturePath is null;
        var isTallGrass = string.Equals(
            submesh.ShaderMetadata?.PropertyType,
            "TallGrassShaderProperty",
            StringComparison.Ordinal);
        var localBounds = NifLocalBoundsResolver.Resolve(submesh);
        var alphaTestFunction = alphaState.AlphaTestFunction;
        float alphaTestThreshold;
        if (submesh.StarfieldMaterialAlpha.IsLayer0OpacityCutout)
        {
            alphaTestThreshold = submesh.StarfieldMaterialAlpha.AlphaTestThreshold;
        }
        else if (fallout4 is not null && submesh.HasAlphaTest && alphaState.HasAlphaTest)
        {
            // FO4-MATERIALS R3 (design review FM-3, review PB-2): the float t of C24 with GEQUAL, never byte / 255. The
            // submesh carries the test's 8-bit form (GREATER against the largest discarded byte) for byte consumers.
            alphaTestFunction = 6;
            alphaTestThreshold = fallout4.AlphaTestThreshold;
        }
        else
        {
            alphaTestThreshold = alphaState.AlphaTestThreshold / 255f;
        }

        // SF-LAYERS Part B (B13, B17): a drawn Starfield CE2 layer-stack candidate uploads the raw .mesh COLOR stream
        // (white when the .mesh has none, passed explicitly) and carries its base-layer fallback state; a refused stack
        // keeps today's vertices and state and carries its first refusal's text. Every other submesh is unchanged.
        var drawnLayers = submesh.StarfieldLayers is { Draw: not null } layers ? layers : null;
        var decoded = new DecodedSubmesh12(
            // TallGrass, TREE_ANIM, and CE2 vertex-Lerp consume authored alpha as shader data,
            // never generic surface coverage. Their shader routes explicitly keep it out of the
            // pixel alpha test.
            drawnLayers is null
                ? BuildVertices(submesh, options, isTallGrass || submesh.IsTreeAnimation)
                : BuildVertices(
                    submesh,
                    options,
                    rawColorOverride: drawnLayers.RawVertexColors ?? WhiteVertexColors(submesh.VertexCount)),
            submesh.Triangles,
            diffusePath,
            hasBump ? normalPath : null,
            hasBump,
            alphaRenderMode,
            alphaState.HasAlphaBlend,
            alphaState.HasAlphaTest,
            alphaTestThreshold,
            alphaTestFunction,
            alphaState.SrcBlendMode,
            alphaState.DstBlendMode,
            alphaState.MaterialAlpha,
            submesh.IsDoubleSided,
            submesh.IsEmissive,
            localBounds.Center,
            localBounds.Radius,
            submesh.IsBillboard,
            specularColor,
            submesh.MaterialGlossiness,
            specularEnabled,
            submesh.IsLeafBillboard,
            alphaState.DepthWritingBlend,
            specularEnabled || hasEnvironmentMap || submesh.LightingMapTexturePath is not null
                ? submesh.SpecularMapTexturePath
                : null,
            submesh.GradientMapTexturePath,
            options.GradientMapVOverride is { } remapV && submesh.GradientMapTexturePath is not null &&
            !submesh.HasSwapGradientMapV
                ? remapV
                : submesh.GradientMapV,
            submesh.GradientMapUse,
            submesh.IsDecal,
            new Vector3(submesh.EffectTint.R, submesh.EffectTint.G, submesh.EffectTint.B),
            submesh.EffectFalloff is { } falloff
                ? new Vector4(
                    falloff.StartAngle,
                    falloff.StopAngle,
                    falloff.StartOpacity,
                    falloff.StopOpacity)
                : default,
            submesh.EffectFalloff is not null,
            hasEnvironmentMap
                ? submesh.EnvironmentMapTexturePath
                : null,
            hasEnvironmentMap ? submesh.EnvironmentMapScale : 0f,
            hasEnvironmentMap
                ? submesh.EnvironmentMapSmoothness
                : 0f,
            submesh.UvScrollVelocity,
            options.Skin,
            submesh.IsSpeedTreeBranch,
            submesh.SpeedTreeWindSpeeds,
            submesh.ClampTextureU,
            submesh.ClampTextureV,
            submesh.IsParticleCloud,
            submesh.SoftParticleFalloffDepth,
            submesh.MaterialAlphaController,
            options.PhysicsLiteSway,
            options.RigidNodeAnimation,
            options.IncludeParticleRuntime ? submesh.ParticleRuntime : null,
            submesh.SpeedTreeLod,
            submesh.IsLighting30,
            submesh.Lighting30GlowMapTexturePath,
            submesh.Lighting30EmissionColor is { } lighting30Emission
                ? new Vector3(lighting30Emission.R, lighting30Emission.G, lighting30Emission.B)
                : Vector3.Zero,
            submesh.Lighting30EmissionMultiplier,
            isTallGrass,
            submesh.ClassicEnvironmentMapTexturePath,
            submesh.ClassicEnvironmentMaskTexturePath,
            submesh.ClassicEnvironmentMapScale,
            submesh.ClassicEnvironmentMapUsesWindowReflection,
            ClassicEnvironmentMapIsSphereMap: submesh.ClassicEnvironmentMapIsSphereMap,
            MorrowindSphereRotation: submesh.MorrowindSphereRotation,
            ClassicParallaxHeightMapTexturePath: submesh.ClassicParallaxHeightMapTexturePath,
            ClassicBasicShaderMode: options.Nif is not null
                ? FnvClassicBasicShaderPolicy.Resolve(
                    options.Nif,
                    submesh,
                    diffusePath,
                    normalPath)
                : FnvClassicBasicShaderMode.None,
            SourceBlockIndex: submesh.SourceBlockIndex,
            // A surface starts with a white tint, so a black one was read from it: TESV SetupMaterial (0x00E697BD)
            // multiplies by the base color and its scale. Weapon_Blood has an equation of its own (DetermineTechniqueID).
            EffectTintSpecified: ((submesh.ShaderMetadata?.ShaderFlags2 ?? 0u) & (1u << 17)) == 0,
            BillboardMode: submesh.BillboardMode,
            EngineZWriteOff: alphaState.EngineZWriteOff,
            DepthTestOff: alphaState.DepthTestOff,
            // Emissive material output already uses the glow-tint constant above. Applying the
            // legacy diffuse lane too would incorrectly multiply that output.
            MaterialDiffuse: !submesh.IsEmissive && submesh.MaterialDiffuse is { } materialDiffuse
                ? new Vector3(materialDiffuse.R, materialDiffuse.G, materialDiffuse.B)
                : null,
            StarfieldMaterialColor: submesh.StarfieldMaterialColor,
            StarfieldMaterialAlpha: submesh.StarfieldMaterialAlpha,
            BgsmGlowMapTexturePath: submesh.BgsmGlowMapTexturePath,
            BgsmEmissionColor: submesh.BgsmEmissionColor,
            SkyrimHighlight: submesh.IsEmissive ? null : submesh.ShaderMetadata?.SkyrimHighlight,
            SkyrimSideLight: submesh.IsEmissive || skinMaterial is not null || submesh.GradientMapTexturePath is not null
                ? null
                : submesh.ShaderMetadata?.SkyrimSideLight,
            EmissionTakesColor: submesh.EmissionTakesColor,
            UsesExternalEmittance: submesh.UsesExternalEmittance,
            ExternalEmittanceInfluence: submesh.ExternalEmittanceInfluence,
            IsTreeAnimation: submesh.IsTreeAnimation,
            UsesOblivionOrdinarySpecularPolicy:
            OblivionOrdinarySpecularPolicy.IsEligible(submesh, diffusePath, normalPath),
            OblivionHairLayerTexturePath:
            OblivionHairLayerPolicy.ResolveTexturePath(submesh, diffusePath),
            // FO3/FNV hair: the flag from the shader block, its slot-2 layer, and the AnisoMap for SM3003 only.
            FalloutHair: submesh.FalloutHair,
            FalloutHairLayerTexturePath: submesh.FalloutHair?.LayerTexturePath,
            FalloutHairAnisoTexturePath: submesh.FalloutHair is { Specular: true }
                ? FalloutHairMaterialPolicy.AnisoTexturePath
                : null,
            OriginalSkyrimSkin: skinMaterial,
            UsesModelSpaceNormals: options.UseModelSpaceNormals && hasBump,
            MaterialGlow: submesh.MaterialGlow,
            // Only a billboard that turns about its node carries the frame.
            BillboardNodeFrame: submesh.IsBillboard && NifBillboardFacing.TurnsAboutNode(submesh.BillboardMode)
                ? submesh.BillboardNodeFrame
                : null,
            // The property type, not the emissive route: an animated emissive controller and TES4 lighting mode 0
            // also set IsEmissive (FNV-SKYFX SA-F0).
            IsNoLightingShader: ClassicFogRule.IsNoLightingShaderProperty(submesh.ShaderMetadata),
            HasClassicFalloutNoLightingPixels: options.Nif is
                { BinaryVersion: 0x14020007, IsBigEndian: false, UserVersion: 11, BsVersion: 34 }
                && ClassicFogRule.IsNoLightingShaderProperty(submesh.ShaderMetadata),
            // Discovered beside extraction (NifFlipbookReader, OblivionFlameAttachment), like the animation routes.
            Flipbook: options.Flipbook,
            FlameAttachmentOrdinal: options.FlameAttachmentOrdinal,
            // FO4-MATERIALS R6: constant 1 (smoothness, specular scale, backlight, rolloff) of the read light pass.
            Fallout4Lighting: fallout4 is null
                ? null
                : new Vector4(fallout4.Smoothness, fallout4.SpecularScale, fallout4.Backlight, fallout4.Rolloff),
            Fallout4SkinTint: fallout4 is null && !submesh.IsFallout76Skin ? null : submesh.Fallout4SkinTint,
            HasHairLight: submesh.HasHairLight,
            ClassicEnvironmentMapTakesLight: submesh.ClassicEnvironmentMapTakesLight,
            HairStrandTexturePath: submesh.HairStrandTexturePath,
            LightingMapTexturePath: submesh.LightingMapTexturePath);

        return submesh.StarfieldLayers switch
        {
            { Draw: { } draw } stack => decoded with
            {
                StarfieldMaterialColor = stack.BaseFallback,
                StarfieldLayers = draw
            },
            { Refusal: { } refusal } => decoded with { StarfieldLayerRefusal = refusal },
            _ => decoded
        };
    }

    /// <summary>
    ///     B13's white stream for a drawn stack whose .mesh has no COLOR stream: 4 bytes of 0xFF a vertex, the game's
    ///     default COLOR0 (white, exactly 1.0 a channel), which every drawn layer and mixer reads as its paint (8.9,
    ///     Read: SF-MESH-STREAMS, SF-VS-STANDARD).
    /// </summary>
    private static byte[] WhiteVertexColors(int vertexCount)
    {
        var white = new byte[Math.Max(0, vertexCount) * 4];
        Array.Fill(white, byte.MaxValue);
        return white;
    }
}
