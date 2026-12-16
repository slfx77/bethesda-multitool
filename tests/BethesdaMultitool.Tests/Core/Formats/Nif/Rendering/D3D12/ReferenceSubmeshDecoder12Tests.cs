using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class ReferenceSubmeshDecoder12Tests
{
    [Fact]
    public void DecodeAppliesTheExistingReferenceMaterialPolicyAndCallSiteOverrides()
    {
        var alphaController = new NifMaterialAlphaController(
            17,
            "Alpha",
            new NifMorphScalarCurve(NifKeyInterpolation.Linear, 1f, [new NifMorphScalarKey(0f, 0.75f)]),
            default);
        var particleRuntime = new ParticleRuntimeDefinition(
            new ParticleSystemDefinition { BlockIndex = 18, Capacity = 4 },
            Matrix4x4.CreateTranslation(1f, 2f, 3f));
        var skin = new NifSubmeshSkin(
            [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            [Matrix4x4.Identity],
            [0],
            [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
            [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f]);
        var source = new RenderableSubmesh
        {
            ShapeName = "ResolvedShape",
            Positions = [0f, 0f, 0f, 2f, 0f, 0f, 0f, 2f, 0f],
            LocalBounds = new NifLocalBounds(new Vector3(1f, 1f, 0f), 2f),
            Triangles = [0, 1, 2],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            VertexColors = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120],
            UseVertexColors = true,
            Tangents = [1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f],
            Bitangents = [0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f],
            DiffuseTexturePath = @"textures\source_d.dds",
            NormalMapTexturePath = @"textures\source_n.dds",
            SpecularMapTexturePath = @"textures\source_s.dds",
            GradientMapTexturePath = @"textures\source_g.dds",
            GradientMapV = 0.25f,
            EnvironmentMapTexturePath = @"textures\source_e.dds",
            EnvironmentMapScale = 1.5f,
            EnvironmentMapSmoothness = 0.6f,
            ClassicEnvironmentMapTexturePath = @"textures\classic_e.dds",
            ClassicEnvironmentMaskTexturePath = @"textures\classic_m.dds",
            ClassicEnvironmentMapScale = 0.7f,
            ClassicEnvironmentMapUsesWindowReflection = true,
            ClassicEnvironmentMapIsSphereMap = true,
            ClassicParallaxHeightMapTexturePath = @"textures\height.dds",
            IsDecal = true,
            // The classifier honours IsDecal only inside the arm that runs when shader flags are
            // present; a decal with no BSShader metadata falls to the legacy mirror and gets
            // EngineZWriteOff = !DepthWritingBlend instead. Minimal metadata puts this fixture on
            // the path its IsDecal is meant to exercise. Whether IsDecal should force ZWrite-off
            // for metadata-less NIFs too is an open engine-rule question, not settled here.
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "BSLightingShaderProperty",
                // Bit 0 = SLSF1_Specular. NifSpecularPolicy reads a PRESENT flag word literally
                // (only a null word keeps specular on), so the fixture must set the bit it asserts.
                ShaderFlags = 0x1u,
                ShaderFlags2 = 0u
            },
            EffectTint = (0.1f, 0.2f, 0.3f),
            EffectFalloff = (0.4f, 0.5f, 0.6f, 0.7f),
            SoftParticleFalloffDepth = 32f,
            HasAlphaBlend = true,
            HasAlphaTest = true,
            AlphaTestThreshold = 120,
            AlphaTestFunction = 4,
            SrcBlendMode = 6,
            DstBlendMode = 7,
            MaterialAlpha = 0.8f,
            MaterialAlphaController = alphaController,
            IsDoubleSided = true,
            MaterialGlossiness = 24f,
            SpecularColor = (0.8f, 0.7f, 0.6f),
            MaterialDiffuse = (0.5f, 0.4f, 0.3f),
            IsBillboard = true,
            BillboardMode = NifBillboardMode.AlwaysFaceCenter,
            IsLeafBillboard = true,
            IsParticleCloud = true,
            ParticleRuntime = particleRuntime,
            IsSpeedTreeBranch = true,
            SpeedTreeWindSpeeds = new Vector2(2f, 3f),
            SpeedTreeLod = new SpeedTreeLodMetadata(1, 2, 10f, 20f, SpeedTreeLodComponent.Leaf),
            IsLighting30 = true,
            Lighting30GlowMapTexturePath = @"textures\lighting30.dds",
            Lighting30EmissionColor = (0.2f, 0.3f, 0.4f),
            Lighting30EmissionMultiplier = 1.25f,
            UvScrollVelocity = new Vector2(0.01f, -0.02f),
            SourceBlockIndex = 19,
            ClampTextureU = true,
            ClampTextureV = true,
            StarfieldMaterialColor = new StarfieldMaterialColorRenderState(
                StarfieldMaterialColorRenderMode.ConstantLerp,
                new Vector4(0.2f, 0.3f, 0.4f, 0.5f)),
            StarfieldMaterialAlpha = new StarfieldMaterialAlphaRenderState(
                StarfieldMaterialAlphaRenderMode.Layer0OpacityCutout,
                0.42f),
            BgsmGlowMapTexturePath = @"textures\bgsm_glow.dds",
            BgsmEmissionColor = new Vector3(0.8f, 0.6f, 0.4f)
        };

        var decoded = ReferenceSubmeshDecoder12.Decode(
            source,
            new ReferenceSubmeshDecodeOptions12(
                @"textures\override_d.dds",
                @"textures\override_n.dds",
                0.9f,
                Skin: skin,
                IncludeParticleRuntime: true));

        Assert.Equal(@"textures\override_d.dds", decoded.DiffuseTexturePath);
        Assert.Equal(@"textures\override_n.dds", decoded.NormalMapTexturePath);
        Assert.True(decoded.HasBump);
        Assert.Equal(NifAlphaRenderMode.Blend, decoded.AlphaRenderMode);
        Assert.True(decoded.AlphaBlend);
        Assert.True(decoded.AlphaTest);
        Assert.Equal(0.42f, decoded.AlphaTestThreshold);
        Assert.True(decoded.DepthWritingBlend);
        Assert.True(decoded.EngineZWriteOff);
        Assert.True(decoded.DoubleSided);
        Assert.Equal(new Vector3(1f, 1f, 0f), decoded.LocalBoundsCenter);
        Assert.Equal(2f, decoded.LocalBoundsRadius);
        Assert.True(decoded.SpecularEnabled);
        Assert.Equal(source.SpecularMapTexturePath, decoded.SpecularMapTexturePath);
        Assert.Equal(0.9f, decoded.GradientMapV);
        Assert.Equal(source.EnvironmentMapTexturePath, decoded.EnvironmentMapTexturePath);
        Assert.Equal(source.EffectFalloff.Value.StartOpacity, decoded.EffectFalloffParams.Z);
        Assert.Equal(source.UvScrollVelocity, decoded.UvScrollVelocity);
        Assert.Same(skin, decoded.Skin);
        Assert.Same(alphaController, decoded.MaterialAlphaController);
        Assert.Same(particleRuntime, decoded.ParticleRuntime);
        Assert.Equal(source.SpeedTreeLod, decoded.SpeedTreeLod);
        Assert.Equal(source.ClassicEnvironmentMapTexturePath, decoded.ClassicEnvironmentMapTexturePath);
        Assert.True(decoded.ClassicEnvironmentMapIsSphereMap);
        Assert.Equal(source.StarfieldMaterialColor, decoded.StarfieldMaterialColor);
        Assert.Equal(source.StarfieldMaterialAlpha, decoded.StarfieldMaterialAlpha);
        Assert.Equal(source.BgsmGlowMapTexturePath, decoded.BgsmGlowMapTexturePath);
        Assert.Equal(source.BgsmEmissionColor, decoded.BgsmEmissionColor);
        Assert.NotNull(decoded.MaterialDiffuse);
        var sourceDiffuse = source.MaterialDiffuse.GetValueOrDefault();
        Assert.Equal(sourceDiffuse.R, decoded.MaterialDiffuse.Value.X);
        Assert.Equal(sourceDiffuse.G, decoded.MaterialDiffuse.Value.Y);
        Assert.Equal(sourceDiffuse.B, decoded.MaterialDiffuse.Value.Z);
        Assert.Equal(source.Positions[3], decoded.Vertices[1].Position.X);
        Assert.Equal(source.VertexColors[0] / 255f, decoded.Vertices[0].VertexColor.X, 6);
    }

    // Design OB-FIRE2: the flipbook and the flame attachment ordinal are discovered beside extraction and ride the
    // call-site options, like the animation routes; the defaults keep every other submesh unchanged.
    [Fact]
    public void DecodeCarriesTheFlipbookAndFlameOrdinalFromTheOptions()
    {
        var source = new RenderableSubmesh
        {
            ShapeName = "FlameCard",
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            DiffuseTexturePath = @"textures\fire\a.dds"
        };
        var flipbook = new NifFlipbook(
            [@"textures\fire\a.dds", @"textures\fire\b.dds"],
            new NifFlipControllerPlayback(0x8, 1f, 0f, 0f, 1f, NifKeyInterpolation.Constant,
                [new NifFloatKey(0f, 0f), new NifFloatKey(0.5f, 1f), new NifFloatKey(1f, 1f)], null, 2));

        var carried = ReferenceSubmeshDecoder12.Decode(
            source,
            new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, null, Flipbook: flipbook,
                FlameAttachmentOrdinal: 3));
        var plain = ReferenceSubmeshDecoder12.Decode(
            source, new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, null));

        Assert.Same(flipbook, carried.Flipbook);
        Assert.Equal(3, carried.FlameAttachmentOrdinal);
        Assert.Null(plain.Flipbook);
        Assert.Equal(-1, plain.FlameAttachmentOrdinal);
        Assert.Equal(carried with { Flipbook = null, FlameAttachmentOrdinal = -1, Vertices = plain.Vertices }, plain);
    }

    [Fact]
    public void DecodePreservesWaterSentinelAndKeepsLiveParticleGraphExplicitlyGated()
    {
        var runtime = new ParticleRuntimeDefinition(
            new ParticleSystemDefinition { BlockIndex = 1, Capacity = 1 },
            Matrix4x4.Identity);
        var source = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f],
            Triangles = [],
            DiffuseTexturePath = RenderableSubmesh.WaterSurfaceTexturePath,
            ParticleRuntime = runtime
        };

        var decoded = ReferenceSubmeshDecoder12.Decode(
            source,
            new ReferenceSubmeshDecodeOptions12(
                source.DiffuseTexturePath,
                source.NormalMapTexturePath));

        Assert.Equal(RenderableSubmesh.WaterSurfaceTexturePath, decoded.DiffuseTexturePath);
        Assert.Null(decoded.ParticleRuntime);
    }

    [Fact]
    public void DecodeKeepsClassicHairNormalMapWhileSuppressingGenericWhiteSpecular()
    {
        const string normalPath = @"textures\characters\hair\short_n.dds";
        var source = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f],
            Triangles = [],
            Normals = [0f, 0f, 1f],
            Tangents = [1f, 0f, 0f],
            Bitangents = [0f, 1f, 0f],
            NormalMapTexturePath = normalPath,
            MaterialGlossiness = 10f,
            SpecularColor = (0.9f, 0.9f, 0.9f),
            TintColor = (124f / 255f, 102f / 255f, 82f / 255f),
            UsesClassicHairMaterial = true
        };

        var decoded = ReferenceSubmeshDecoder12.Decode(
            source,
            new ReferenceSubmeshDecodeOptions12(null, normalPath));

        Assert.True(decoded.HasBump);
        Assert.Equal(normalPath, decoded.NormalMapTexturePath);
        Assert.False(decoded.SpecularEnabled);
        Assert.Equal(10f, decoded.Glossiness);
    }

    // FIRE-1 part A: the glow lane of a TES4 lighting-mode-0 shape follows its fixed-function route.
    [Fact]
    public void DecodeGivesLegacyEmissiveRoutesTheirFixedFunctionGlow()
    {
        var blackMaterial = EmissiveSubmesh(NifLegacyEmissiveSource.MaterialEmissive, (0f, 0f, 0f));
        var vertexRoute = EmissiveSubmesh(NifLegacyEmissiveSource.VertexColors, (0.3f, 0.3f, 0.3f));

        var decodedBlack = Decode(blackMaterial);
        var decodedVertex = Decode(vertexRoute);

        Assert.True(decodedBlack.IsEmissive);
        Assert.Equal(Vector3.Zero, decodedBlack.SpecularColor);
        Assert.True(decodedVertex.IsEmissive);
        Assert.Equal(Vector3.One, decodedVertex.SpecularColor);
    }

    // Near miss, pinned unchanged: without a legacy route the shader-property rule turns black white and keeps tints.
    [Fact]
    public void DecodeKeepsTheShaderPropertyGlowRuleWithoutALegacyRoute()
    {
        Assert.Equal(Vector3.One, Decode(EmissiveSubmesh(NifLegacyEmissiveSource.None, (0f, 0f, 0f))).SpecularColor);
        Assert.Equal(new Vector3(0.3f, 0.3f, 0.3f),
            Decode(EmissiveSubmesh(NifLegacyEmissiveSource.None, (0.3f, 0.3f, 0.3f))).SpecularColor);
    }

    // FIRE-1 part C: only a billboard of a node-frame mode carries the frame into the decoded payload.
    [Fact]
    public void DecodeCarriesTheBillboardNodeFrameOnlyForNodeFrameModes()
    {
        var frame = Matrix4x4.CreateRotationZ(0.5f) * Matrix4x4.CreateTranslation(5f, 0f, 2f);

        var rotateAboutUp = Decode(BillboardSubmesh(true, NifBillboardMode.RotateAboutUp, frame));
        var bethesdaRotateAboutUp = Decode(BillboardSubmesh(true, NifBillboardMode.BsRotateAboutUp, frame));
        var rigid = Decode(BillboardSubmesh(true, NifBillboardMode.RigidFaceCenter, frame));
        var faceCenter = Decode(BillboardSubmesh(true, NifBillboardMode.AlwaysFaceCenter, frame));
        var notBillboard = Decode(BillboardSubmesh(false, NifBillboardMode.RotateAboutUp, frame));

        Assert.Equal(frame, rotateAboutUp.BillboardNodeFrame);
        Assert.Equal(frame, bethesdaRotateAboutUp.BillboardNodeFrame);
        Assert.Equal(frame, rigid.BillboardNodeFrame);
        Assert.Null(faceCenter.BillboardNodeFrame);
        Assert.Null(notBillboard.BillboardNodeFrame);
    }

    /// <summary>
    ///     FO4-MATERIALS 3.8 and design review FM-3: a Fallout 4 submesh whose block clears the Specular bit while its
    ///     .bgsm turns the switch on decodes with its smooth/spec map, constant 1 = (smoothness, scale, backlight,
    ///     rolloff) and the float threshold t of C24 under GEQUAL. Near miss: HEAD's NifSpecularPolicy dropped the _s map
    ///     and the specular (28,152 retail shapes), and GEQUAL against 128/255 would pass byte 128 that the engine
    ///     discards. The submesh carries the extractor's 8-bit form (GREATER 128, review PB-2), which the control without
    ///     a resolved material keeps.
    /// </summary>
    [Fact]
    public void DecodeCarriesTheFallout4SurfaceTheSmoothSpecMapAndTheFloatThreshold()
    {
        var file = Assert.IsType<BgsmMaterial>(BgsmMaterial.Parse(NifK6MaterialFiles.Bgsm(
            new NifK6MaterialHeader { Test = true, TestThreshold = 128 },
            specularMult: 1.1f, smoothness: 0.6f)));
        var facts = new Fallout4LightingBlockFacts { Flags1 = 0x80400000u, Flags2 = 1u };
        var resolved = Fallout4MaterialPrecedence.Resolve(facts, file, @"materials\k6\shape.bgsm");
        var source = Fallout4Submesh(resolved);

        var decoded = Decode(source);
        var control = Decode(Fallout4Submesh(null));

        Assert.True(decoded.SpecularEnabled);
        Assert.Equal(NifK6MaterialFiles.SmoothSpec, decoded.SpecularMapTexturePath);
        Assert.Equal(new Vector4(0.6f, 1.1f, 0f, 0f), decoded.Fallout4Lighting);
        Assert.Equal((byte)6, decoded.AlphaTestFunction);
        Assert.Equal(0x3F018181, BitConverter.SingleToInt32Bits(decoded.AlphaTestThreshold));
        Assert.NotEqual(128f / 255f, decoded.AlphaTestThreshold);

        Assert.False(control.SpecularEnabled);
        Assert.Null(control.SpecularMapTexturePath);
        Assert.Null(control.Fallout4Lighting);
        Assert.Equal(128f / 255f, control.AlphaTestThreshold);
        Assert.Equal((byte)4, control.AlphaTestFunction);
    }

    /// <summary>
    ///     A Fallout 76 surface keeps both light textures without the material's specular switch and reflects the
    ///     surroundings instead of the material's cube. Without the second texture the cube stays.
    /// </summary>
    /// <param name="lighting">The smoothness and occlusion texture.</param>
    [Theory]
    [InlineData(@"textures\k7\mat_l.dds")]
    [InlineData(null)]
    public void DecodeKeepsTheFallout76LightTexturesInPlaceOfTheMaterialsCube(string? lighting)
    {
        var source = Fallout4Submesh(null);
        source.SpecularMapTexturePath = @"textures\k7\mat_r.dds";
        source.LightingMapTexturePath = lighting;
        source.EnvironmentMapTexturePath = @"textures\shared\cube.dds";
        source.EnvironmentMapScale = 1f;

        var decoded = Decode(source);

        Assert.Equal(source.SpecularMapTexturePath, decoded.SpecularMapTexturePath);
        Assert.Equal(lighting, decoded.LightingMapTexturePath);
        Assert.Equal(lighting is null ? source.EnvironmentMapTexturePath : null, decoded.EnvironmentMapTexturePath);
    }

    /// <summary>
    ///     SF-LAYERS Part B, test 18 (B13, B17): a drawn layer-stack candidate's vertices carry the raw .mesh COLOR
    ///     (alpha 0x40 stays 0x40), its state is the base-layer fallback and it carries the draw; without a COLOR stream
    ///     every vertex is white. Near miss: today's policy stream, the constant Multiply color (13, 55, 133) at alpha
    ///     255, with today's state (None).
    /// </summary>
    [Fact]
    public void DecodeGivesALayerStackCandidateTheRawColorAndTheFallbackState()
    {
        byte[] raw = [10, 20, 30, 0x40, 40, 50, 60, 0x40, 70, 80, 90, 0x40];
        var draw = new StarfieldLayerStackDraw(2, [], [], ["linear-merge: loaded-texture view Inferred"]);
        var fallback = new StarfieldMaterialColorRenderState(
            StarfieldMaterialColorRenderMode.ConstantMultiply,
            new Vector4(13f / 255f, 55f / 255f, 133f / 255f, 1f));
        var source = StarfieldStackSubmesh();
        var today = Decode(source);
        source.StarfieldMeshVertexColors = raw;
        source.StarfieldLayers = new StarfieldLayerStackSource(draw, null, raw, fallback);

        var decoded = Decode(source);

        Assert.Equal(0x401E140Au, decoded.Vertices[0].VertexColorRgba);
        Assert.Equal(0x403C3228u, decoded.Vertices[1].VertexColorRgba);
        Assert.Equal(0x405A5046u, decoded.Vertices[2].VertexColorRgba);
        Assert.Equal(0x40 / 255f, decoded.Vertices[0].VertexColor.W);
        Assert.Equal(fallback, decoded.StarfieldMaterialColor);
        Assert.Same(draw, decoded.StarfieldLayers);
        Assert.Null(decoded.StarfieldLayerRefusal);
        Assert.Equal(0xFF85370Du, today.Vertices[0].VertexColorRgba);
        Assert.Equal(default, today.StarfieldMaterialColor);
        Assert.Null(today.StarfieldLayers);
        // The rest of the decode is today's: only the vertices, the state and the draw differ.
        Assert.Equal(
            today with { Vertices = decoded.Vertices, StarfieldMaterialColor = fallback, StarfieldLayers = draw },
            decoded);

        var white = StarfieldStackSubmesh();
        white.StarfieldLayers = new StarfieldLayerStackSource(draw, null, null, fallback);
        var whiteDecoded = Decode(white);
        Assert.Equal(3, whiteDecoded.Vertices.Length);
        Assert.All(whiteDecoded.Vertices, static vertex => Assert.Equal(0xFFFFFFFFu, vertex.VertexColorRgba));
        Assert.Equal(fallback, whiteDecoded.StarfieldMaterialColor);
        Assert.Same(draw, whiteDecoded.StarfieldLayers);
    }

    /// <summary>
    ///     SF-LAYERS Part B, test 18: a refused stack keeps today's vertices and state and carries its refusal text.
    ///     Near miss: a decoder that took the raw-color route or the fallback state for a refusal, or dropped the text.
    /// </summary>
    [Fact]
    public void DecodeKeepsTodaysVerticesAndStateForARefusedLayerStack()
    {
        var source = StarfieldStackSubmesh();
        var today = Decode(source);
        source.StarfieldLayers = new StarfieldLayerStackSource(
            null,
            "uv-second-set: test",
            null,
            new StarfieldMaterialColorRenderState(StarfieldMaterialColorRenderMode.VertexMultiply, Vector4.Zero));

        var decoded = Decode(source);

        Assert.Equal("uv-second-set: test", decoded.StarfieldLayerRefusal);
        Assert.Null(decoded.StarfieldLayers);
        Assert.Equal(today.Vertices.ToArray(), decoded.Vertices.ToArray());
        Assert.Equal(0xFF85370Du, decoded.Vertices[0].VertexColorRgba);
        Assert.Equal(today with { Vertices = decoded.Vertices, StarfieldLayerRefusal = "uv-second-set: test" },
            decoded);
    }

    // Today's extraction of a Starfield constant-Multiply submesh: the policy stream holds the constant's bytes at
    // alpha 255 and the state is None (StarfieldMaterialColorPolicy's ResolveSupportedVertexColors for 0.25, 0.5, 0.75).
    private static RenderableSubmesh StarfieldStackSubmesh()
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            VertexColors = [13, 55, 133, 255, 13, 55, 133, 255, 13, 55, 133, 255],
            UseVertexColors = true,
            DiffuseTexturePath = @"textures\test\stack_color.dds"
        };
    }

    private static RenderableSubmesh Fallout4Submesh(Fallout4ResolvedLightingMaterial? material)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            DiffuseTexturePath = NifK6MaterialFiles.Diffuse,
            SpecularMapTexturePath = NifK6MaterialFiles.SmoothSpec,
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "BSLightingShaderProperty",
                ShaderFlags = 0x80400000u,
                ShaderFlags2 = 1u
            },
            HasAlphaTest = true,
            AlphaTestThreshold = Fallout4MaterialPrecedence.AlphaTestGreaterThreshold(128),
            AlphaTestFunction = 4,
            Fallout4Material = material
        };
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh source)
    {
        return ReferenceSubmeshDecoder12.Decode(
            source,
            new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, source.NormalMapTexturePath));
    }

    private static RenderableSubmesh EmissiveSubmesh(
        NifLegacyEmissiveSource source,
        (float R, float G, float B) stored)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            IsEmissive = true,
            LegacyEmissiveSource = source,
            EmissiveColor = stored
        };
    }

    private static RenderableSubmesh BillboardSubmesh(bool isBillboard, NifBillboardMode mode, Matrix4x4 frame)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            IsBillboard = isBillboard,
            BillboardMode = mode,
            BillboardNodeFrame = frame
        };
    }
}