namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     Central copy policy for <see cref="RenderableSubmesh" />. Export, preview, and NPC assembly
///     mutate geometry buffers while applying transforms and morphs, so every geometry array is
///     owned by the returned submesh. Extracted descriptor objects are shared deliberately: strings
///     are immutable, value-type render state is copied, and <see cref="NifShaderTextureMetadata" />,
///     material-controller, and particle-runtime graphs are consumed as read-only source descriptors.
///     Flipbook frame-path and key arrays are independently owned by the returned submesh. The Starfield
///     layer-stack source and the raw .mesh COLOR array it holds (also
///     <see cref="RenderableSubmesh.StarfieldMeshVertexColors" />) are read-only render state, shared by
///     reference so the two stay one array.
/// </summary>
internal static class RenderableSubmeshCloner
{
    /// <summary>Creates an independent geometry copy while preserving every render semantic.</summary>
    internal static RenderableSubmesh DeepClone(RenderableSubmesh source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return CloneCore(source, source);
    }

    /// <summary>
    ///     Keeps hierarchy/skin geometry and identity while replacing its render state with the
    ///     fully resolved renderer extraction. Geometry and bind-pose arrays are still deep-cloned;
    ///     callers may therefore transform the result without mutating either input scene.
    ///     Shape name, bounds, source block, and every vertex/index buffer come from
    ///     <paramref name="geometry" />. Source path and typed sky classification prefer
    ///     <paramref name="renderState" /> but retain the geometry value when resolution supplied
    ///     no override. Hair raw-color and eye provenance require both inputs, because the copied
    ///     vertex stream belongs to geometry. Every other writable property is owned by <paramref name="renderState" />.
    /// </summary>
    internal static RenderableSubmesh CloneGeometryWithRenderState(
        RenderableSubmesh geometry,
        RenderableSubmesh renderState)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(renderState);
        return CloneCore(geometry, renderState);
    }

    /// <summary>Owns a selected index domain without mutating source geometry or skin vertex order.</summary>
    internal static RenderableSubmesh DeepCloneWithTriangles(RenderableSubmesh source, ushort[] triangles)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(triangles);
        return CloneCore(source, source, triangles);
    }

    /// <summary>Copies owned geometry while replacing only its immutable shader descriptor.</summary>
    /// <param name="source">Borrowed source submesh; no property or buffer is modified.</param>
    /// <param name="metadata">Read-only replacement descriptor retained by the copy.</param>
    /// <returns>A new submesh owning every geometry buffer.</returns>
    /// <exception cref="ArgumentNullException">Either input is null.</exception>
    /// <remarks>Time and additional storage are linear in the copied geometry buffers.</remarks>
    internal static RenderableSubmesh DeepCloneWithShaderMetadata(RenderableSubmesh source, NifShaderTextureMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(metadata);
        return CloneCore(source, source, metadata: metadata);
    }

    /// <summary>Copies owned geometry while applying the requested renderer state and descriptor overrides.</summary>
    /// <param name="geometry">Borrowed source of geometry buffers and hierarchy identity.</param>
    /// <param name="renderState">Borrowed source of renderer properties and immutable descriptors.</param>
    /// <param name="triangles">Optional replacement indices, copied before retention.</param>
    /// <param name="metadata">Optional immutable shader descriptor, retained by reference.</param>
    /// <returns>A new submesh owning copied geometry and flipbook arrays, with read-only descriptors shared.</returns>
    /// <remarks>Time and additional storage are linear in the copied buffers and flipbook arrays; scalar policy fields
    /// do not add geometry copies.</remarks>
    private static RenderableSubmesh CloneCore(
        RenderableSubmesh geometry,
        RenderableSubmesh renderState,
        ushort[]? triangles = null,
        NifShaderTextureMetadata? metadata = null)
    {
        return new RenderableSubmesh
        {
            // Geometry/identity belongs to the hierarchy-preserving source.
            ShapeName = geometry.ShapeName,
            Positions = (float[])geometry.Positions.Clone(),
            LocalBounds = geometry.LocalBounds,
            OblivionEyeBounds = geometry.OblivionEyeBounds,
            Triangles = (ushort[])(triangles ?? geometry.Triangles).Clone(),
            Normals = geometry.Normals is null ? null : (float[])geometry.Normals.Clone(),
            UVs = geometry.UVs is null ? null : (float[])geometry.UVs.Clone(),
            VertexColors = geometry.VertexColors is null ? null : (byte[])geometry.VertexColors.Clone(),
            Tangents = geometry.Tangents is null ? null : (float[])geometry.Tangents.Clone(),
            Bitangents = geometry.Bitangents is null ? null : (float[])geometry.Bitangents.Clone(),
            BindPosePositions = geometry.BindPosePositions is null
                ? null
                : (float[])geometry.BindPosePositions.Clone(),
            SourceBlockIndex = geometry.SourceBlockIndex,
            SourceNifPath = renderState.SourceNifPath ?? geometry.SourceNifPath,

            // Everything below is renderer state. Read-only descriptor references are shared;
            // flipbooks snapshot their mutable frame-path and key arrays below.
            StarfieldMaterialColor = renderState.StarfieldMaterialColor,
            StarfieldMaterialAlpha = renderState.StarfieldMaterialAlpha,
            StarfieldMeshVertexColors = renderState.StarfieldMeshVertexColors,
            StarfieldMeshHasSecondUvSet = renderState.StarfieldMeshHasSecondUvSet,
            StarfieldLayers = renderState.StarfieldLayers,
            DiffuseTexturePath = renderState.DiffuseTexturePath,
            ClampTextureU = renderState.ClampTextureU,
            ClampTextureV = renderState.ClampTextureV,
            NormalMapTexturePath = renderState.NormalMapTexturePath,
            SpecularMapTexturePath = renderState.SpecularMapTexturePath,
            GradientMapTexturePath = renderState.GradientMapTexturePath,
            GradientMapV = renderState.GradientMapV,
            GradientMapUse = renderState.GradientMapUse,
            HasSwapGradientMapV = renderState.HasSwapGradientMapV,
            BgsmGlowMapTexturePath = renderState.BgsmGlowMapTexturePath,
            EmissionTakesColor = renderState.EmissionTakesColor,
            BgsmEmissionColor = renderState.BgsmEmissionColor,
            LightingMapTexturePath = renderState.LightingMapTexturePath,
            HasHairLight = renderState.HasHairLight,
            HairStrandTexturePath = renderState.HairStrandTexturePath,
            EnvironmentMapTexturePath = renderState.EnvironmentMapTexturePath,
            EnvironmentMapScale = renderState.EnvironmentMapScale,
            EnvironmentMapSmoothness = renderState.EnvironmentMapSmoothness,
            ClassicEnvironmentMapTexturePath = renderState.ClassicEnvironmentMapTexturePath,
            ClassicEnvironmentMaskTexturePath = renderState.ClassicEnvironmentMaskTexturePath,
            ClassicEnvironmentMapScale = renderState.ClassicEnvironmentMapScale,
            ClassicEnvironmentMapUsesWindowReflection = renderState.ClassicEnvironmentMapUsesWindowReflection,
            ClassicEnvironmentMapIsSphereMap = renderState.ClassicEnvironmentMapIsSphereMap,
            ClassicEnvironmentMapTakesLight = renderState.ClassicEnvironmentMapTakesLight,
            MorrowindSphereRotation = renderState.MorrowindSphereRotation,
            ClassicParallaxHeightMapTexturePath = renderState.ClassicParallaxHeightMapTexturePath,
            IsDecal = renderState.IsDecal,
            EffectTint = renderState.EffectTint,
            UsesExternalEmittance = renderState.UsesExternalEmittance,
            ExternalEmittanceInfluence = renderState.ExternalEmittanceInfluence,
            EffectFalloff = renderState.EffectFalloff,
            SoftParticleFalloffDepth = renderState.SoftParticleFalloffDepth,
            ShaderMetadata = metadata ?? renderState.ShaderMetadata,
            IsEmissive = renderState.IsEmissive,
            LegacyEmissiveSource = renderState.LegacyEmissiveSource,
            UseVertexColors = renderState.UseVertexColors,
            Tes3ZBufferFlags = renderState.Tes3ZBufferFlags,
            EngineSpecularOff = renderState.EngineSpecularOff,
            Fallout4Material = renderState.Fallout4Material,
            IsFallout76Skin = renderState.IsFallout76Skin,
            Fallout4SkinTint = renderState.Fallout4SkinTint,
            UseVertexAlphaForOpacity = renderState.UseVertexAlphaForOpacity,
            IsTreeAnimation = renderState.IsTreeAnimation,
            IsDoubleSided = renderState.IsDoubleSided,
            HasAlphaBlend = renderState.HasAlphaBlend,
            HasAlphaTest = renderState.HasAlphaTest,
            AlphaTestThreshold = renderState.AlphaTestThreshold,
            AlphaTestFunction = renderState.AlphaTestFunction,
            SrcBlendMode = renderState.SrcBlendMode,
            DstBlendMode = renderState.DstBlendMode,
            MaterialAlpha = renderState.MaterialAlpha,
            MaterialAlphaController = renderState.MaterialAlphaController,
            Flipbook = renderState.Flipbook?.Snapshot(),
            MaterialGlossiness = renderState.MaterialGlossiness,
            SpecularColor = renderState.SpecularColor,
            MaterialDiffuse = renderState.MaterialDiffuse,
            LegacyMaterialName = renderState.LegacyMaterialName,
            HasAuthoredOblivionBodySkinInputs = renderState.HasAuthoredOblivionBodySkinInputs,
            AuthoredOblivionBodySkinAmbientColor = renderState.AuthoredOblivionBodySkinAmbientColor,
            AuthoredOblivionBodySkinDiffusePath = renderState.AuthoredOblivionBodySkinDiffusePath,
            HasAuthoredOblivionOrdinaryInputs = renderState.HasAuthoredOblivionOrdinaryInputs,
            AuthoredOblivionOrdinaryDiffusePath = renderState.AuthoredOblivionOrdinaryDiffusePath,
            IsEyeEnvmap = renderState.IsEyeEnvmap,
            HasReviewedOblivionEyeSource = geometry.HasReviewedOblivionEyeSource &&
                                           renderState.HasReviewedOblivionEyeSource,
            EnvMapScale = renderState.EnvMapScale,
            RenderOrder = renderState.RenderOrder,
            TintColor = renderState.TintColor,
            OriginalSkyrimSkin = renderState.OriginalSkyrimSkin,
            UsesClassicHairMaterial = renderState.UsesClassicHairMaterial,
            FalloutHair = renderState.FalloutHair,
            HasAuthoredOblivionHairLayerInputs = geometry.HasAuthoredOblivionHairLayerInputs &&
                                                 renderState.HasAuthoredOblivionHairLayerInputs,
            OblivionHairLayerDiffusePath = renderState.OblivionHairLayerDiffusePath,
            OblivionHairLayerTexturePath = renderState.OblivionHairLayerTexturePath,
            IsFaceGen = renderState.IsFaceGen,
            AuthoredSkinAlbedo = renderState.AuthoredSkinAlbedo,
            SubsurfaceColor = renderState.SubsurfaceColor,
            AnimatedEmissiveColor = renderState.AnimatedEmissiveColor,
            MaterialGlow = renderState.MaterialGlow,
            EmissiveColor = renderState.EmissiveColor,
            Lighting30EmissionColor = renderState.Lighting30EmissionColor,
            IsLighting30 = renderState.IsLighting30,
            Lighting30EmissionMultiplier = renderState.Lighting30EmissionMultiplier,
            Lighting30GlowMapTexturePath = renderState.Lighting30GlowMapTexturePath,
            UvScrollVelocity = renderState.UvScrollVelocity,
            SkyType = renderState.SkyType ?? geometry.SkyType,
            IsBillboard = renderState.IsBillboard,
            BillboardMode = renderState.BillboardMode,
            BillboardNodeFrame = renderState.BillboardNodeFrame,
            IsLeafBillboard = renderState.IsLeafBillboard,
            IsParticleCloud = renderState.IsParticleCloud,
            ParticleRuntime = renderState.ParticleRuntime,
            IsSpeedTreeBranch = renderState.IsSpeedTreeBranch,
            SpeedTreeWindSpeeds = renderState.SpeedTreeWindSpeeds,
            SpeedTreeLod = renderState.SpeedTreeLod
        };
    }
}
