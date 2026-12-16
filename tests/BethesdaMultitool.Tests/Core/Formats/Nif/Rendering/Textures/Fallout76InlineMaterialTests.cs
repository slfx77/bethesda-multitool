using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>Exercises the inline BS155 source branch used by Duchess's shipped FaceGen, using field-written fixtures.</summary>
public sealed class Fallout76InlineMaterialTests
{
    private const string FaceDiffuse = @"Data\Textures\Actors\Character\FaceCustomization\SeventySix.esm\00405EA1_d.dds";
    private const string FaceNormal = @"Data\Textures\Actors\Character\FaceCustomization\SeventySix.esm\00405EA1_n.dds";
    private const string Reflectance = @"Actors\Character\BaseHumanFemale\basefemalehead_r.dds";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void EmptyMaterialNameRetainsGeneratedFaceTexturesAndInlineRenderState(string? name)
    {
        var mesh = Extract(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            Name = name, ShaderType = 3, Alpha = 0.625f, ClampMode = 1,
            Flags1 = [NifFallout76ShaderFlags.TwoSided], Flags2 = [],
            Slots = [FaceDiffuse, FaceNormal, "", "", "", "", "wrong_s.dds", "", "", Reflectance, "face_l.dds", "", "", "", ""]
        }));

        Assert.Equal(FaceDiffuse, mesh.DiffuseTexturePath);
        Assert.Equal(FaceNormal, mesh.NormalMapTexturePath);
        Assert.Equal(Reflectance, mesh.SpecularMapTexturePath);
        Assert.Equal(0.625f, mesh.MaterialAlpha);
        Assert.Equal(35f, mesh.MaterialGlossiness);
        Assert.Equal((0.5f, 0.25f, 1f), mesh.SpecularColor);
        Assert.True(mesh.IsDoubleSided);
        Assert.False(mesh.UseVertexColors);
        Assert.False(mesh.UseVertexAlphaForOpacity);
        Assert.True(mesh.ClampTextureU);
        Assert.False(mesh.ClampTextureV);
        var metadata = Assert.IsType<NifShaderTextureMetadata>(mesh.ShaderMetadata);
        Assert.Null(metadata.MaterialPath);
        Assert.Null(metadata.Fallout4Lighting);
        Assert.Null(metadata.ShaderFlags);
        Assert.Null(metadata.ShaderFlags2);
        Assert.Equal(15, metadata.TextureSlots.Count);
        Assert.Equal("face_l.dds", metadata.GetTextureSlot(10));
        Assert.Equal(@"textures\actors\character\facecustomization\seventysix.esm\00405ea1_d.dds",
            NifTexturePathUtility.Normalize(mesh.DiffuseTexturePath!));
    }

    [Theory]
    [InlineData(@"Actors\Character\Hair\HairColor_LGrad_d.dds")]
    [InlineData(@"Actors\Character\Hair\HairColor_LGrad_l.DDS")]
    public void HairUsesEachShapesOwnAuthoredPaletteAndCoordinate(string palette)
    {
        var mesh = Extract(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            ShaderType = 5,
            TypeFloats = [1f, 1f, 1f],
            Flags1 = [NifFallout76ShaderFlags.GrayscaleToPaletteColor, NifFallout76ShaderFlags.HairTint],
            Flags2 = [],
            GrayscaleToPaletteScale = 0.988f,
            Slots = ["HairLong01Grayscale_d.dds", "hair_n.dds", "", palette, "", "", "", "", "", "hair_r.dds", "hair_l.dds", "hair_f.dds", "", "", ""]
        }));

        Assert.Equal("HairLong01Grayscale_d.dds", mesh.DiffuseTexturePath);
        Assert.Equal(palette, mesh.GradientMapTexturePath);
        Assert.Equal(0.988f, mesh.GradientMapV);
        Assert.True(mesh.HasHairLight);
        Assert.Equal("hair_f.dds", mesh.HairStrandTexturePath);
        Assert.Equal("hair_r.dds", mesh.SpecularMapTexturePath);
        Assert.Equal("hair_l.dds", mesh.LightingMapTexturePath);
        Assert.Null(mesh.ShaderMetadata!.OriginalSkyrimHairTint);
        Assert.Null(mesh.Fallout4Material);
    }

    [Fact]
    public void UnselectedPaletteStaysUnboundAndModelSpaceNormalsAreNotTangentMapped()
    {
        var mesh = Extract(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            Flags1 = [NifFallout76ShaderFlags.ModelSpaceNormals], Flags2 = [],
            Slots = ["face_d.dds", "model_n.dds", "", "unselected.dds", "", "", "", "", "", "", "", "", "", "", ""]
        }));

        Assert.Null(mesh.NormalMapTexturePath);
        Assert.Null(mesh.GradientMapTexturePath);
        Assert.Null(mesh.LightingMapTexturePath);
        Assert.False(mesh.HasHairLight);
        Assert.Equal("model_n.dds", mesh.ShaderMetadata!.NormalMapPath);
        Assert.Equal("unselected.dds", mesh.ShaderMetadata.GetTextureSlot(3));
    }

    [Fact]
    public void InlineMouthShadowUsesOriginalTextureTintAndRetainsUnimplementedAlphaGradient()
    {
        var mesh = Extract(NifK7Fallout76Fixtures.EffectScene(new NifK7Effect
        {
            SourceTexture = "effects/ColorWhiteUtility.dds",
            GreyscaleTexture = "Effects/Gradients/MouthShadowGrad.dds",
            Flags1 = [NifFallout76ShaderFlags.Skinned, NifFallout76ShaderFlags.GrayscaleToPaletteAlpha],
            Flags2 = [NifFallout76ShaderFlags.SoftEffect],
            BaseColor = [0.050980397f, 0.015686275f, 0.015686275f, 1f], BaseColorScale = 1f,
            SoftFalloffDepth = 7f
        }));

        Assert.Equal("effects/ColorWhiteUtility.dds", mesh.DiffuseTexturePath);
        Assert.Equal((0.050980397f, 0.015686275f, 0.015686275f), mesh.EffectTint);
        Assert.True(mesh.IsEmissive);
        Assert.True(mesh.HasAlphaBlend);
        Assert.Equal(7f, mesh.SoftParticleFalloffDepth);
        Assert.Null(mesh.EffectFalloff);
        Assert.Null(mesh.GradientMapTexturePath); // Alpha remapping is not the renderer's color-palette operation.
        Assert.Equal("Effects/Gradients/MouthShadowGrad.dds",
            mesh.ShaderMetadata!.Fallout76InlineShader!.EffectString("Greyscale Texture")!.Text);
    }

    [Fact]
    public void InlineEyeOcclusionKeepsBlackColorAndAuthoredLitVertexChannelRoute()
    {
        var mesh = Extract(NifK7Fallout76Fixtures.EffectScene(new NifK7Effect
        {
            SourceTexture = "Shared/Black01_d.dds", NormalTexture = "Shared/FlatFlat_n.dds",
            Flags1 = [NifFallout76ShaderFlags.VertexColors, NifFallout76ShaderFlags.EffectLighting],
            Flags2 = [], BaseColor = [0f, 0f, 0f, 1.2f], BaseColorScale = 1f
        }));

        Assert.Equal("Shared/Black01_d.dds", mesh.DiffuseTexturePath);
        Assert.Equal("Shared/FlatFlat_n.dds", mesh.NormalMapTexturePath);
        Assert.Equal((0f, 0f, 0f), mesh.EffectTint);
        Assert.Equal(1.2f, mesh.MaterialAlpha);
        Assert.False(mesh.IsEmissive);
        Assert.True(mesh.UseVertexColors);
        Assert.True(mesh.UseVertexAlphaForOpacity);
    }

    /// <summary>The back of a stored head is marked as skin in the mesh itself; the face beside it has its color baked.</summary>
    /// <param name="marked">Whether the shape sets SkinTint.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoredSkinMarkReachesTheSurface(bool marked)
    {
        var mesh = Extract(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            Flags2 = marked ? [NifFallout76ShaderFlags.SkinTint] : [],
            Slots = [FaceDiffuse, FaceNormal, "", "", "", "", "", "", "", Reflectance, "", "", "", "", ""]
        }));

        Assert.Equal(marked, mesh.IsFallout76Skin);
    }

    [Fact]
    public void MaterialTransferPreservesBakedGeometryAndTheRecoveredFaceSource()
    {
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            Slots = [FaceDiffuse, FaceNormal, "", "", "", "", "", "", "", Reflectance, "", "", "", "", ""]
        });
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, info));
        var material = Assert.Single(model.Submeshes);
        var geometry = new RenderableSubmesh
        {
            ShapeName = material.ShapeName, Positions = [1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f],
            Triangles = [0, 1, 2], SourceBlockIndex = material.SourceBlockIndex
        };
        var scene = new GlbScene();
        scene.MeshParts.Add(new GlbMeshPart { Name = "Face", NodeIndex = 7, Submesh = geometry });

        NifExportSceneBuilder.ApplyModernMaterialState(scene, model);

        var part = Assert.Single(scene.MeshParts);
        Assert.Equal(7, part.NodeIndex);
        Assert.Equal(geometry.Positions, part.Submesh.Positions);
        Assert.Equal(FaceDiffuse, part.Submesh.DiffuseTexturePath);
        Assert.Equal(Reflectance, part.Submesh.SpecularMapTexturePath);
        Assert.Same(material.ShaderMetadata, part.Submesh.ShaderMetadata);
    }

    [Fact]
    public void MaterialTransferTakesTheTextureScaleAndOffset()
    {
        // A man's stubble repeats its texture three times; without the scale the dots are three times too large.
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            Slots = [FaceDiffuse, FaceNormal, "", "", "", "", "", "", "", Reflectance, "", "", "", "", ""],
            UvScale = (3f, 2f),
            UvOffset = (0.25f, 0.5f)
        });
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, info));
        var material = Assert.Single(model.Submeshes);
        var scaled = Assert.IsType<float[]>(material.UVs);
        var stored = new float[scaled.Length];
        for (var i = 0; i < stored.Length; i += 2)
        {
            stored[i] = (scaled[i] - 0.25f) / 3f;
            stored[i + 1] = (scaled[i + 1] - 0.5f) / 2f;
        }

        var geometry = new RenderableSubmesh
        {
            ShapeName = material.ShapeName,
            Positions = new float[material.Positions.Length],
            Triangles = (ushort[])material.Triangles.Clone(),
            UVs = stored,
            SourceBlockIndex = material.SourceBlockIndex
        };
        var scene = new GlbScene();
        scene.MeshParts.Add(new GlbMeshPart
        {
            Name = "Beard",
            NodeIndex = 7,
            Submesh = geometry
        });

        NifExportSceneBuilder.ApplyModernMaterialState(scene, model);

        var result = Assert.Single(scene.MeshParts).Submesh;
        Assert.Contains(scaled, static value => value != 0f);
        Assert.Equal(scaled, result.UVs);
        Assert.NotSame(material.UVs, result.UVs);
        Assert.Equal(geometry.Positions, result.Positions);
    }

    private static RenderableSubmesh Extract(byte[] bytes)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, info));
        return Assert.Single(model.Submeshes);
    }
}
