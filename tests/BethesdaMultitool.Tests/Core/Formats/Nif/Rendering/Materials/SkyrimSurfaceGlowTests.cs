using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>The light that Skyrim's surfaces give off, read from blocks written field by field.</summary>
public sealed class SkyrimSurfaceGlowTests
{
    private const string Map = @"textures\actors\spriggan_g.dds";
    private const uint OwnGlow = 1u << 22;
    private const uint GlowMap = 1u << 6;

    /// <summary>A glow map counts for shader type 2 with its flag; every other surface glows all over.</summary>
    [Theory]
    [InlineData(2u, GlowMap, Map)]
    [InlineData(2u, 0u, null)]
    [InlineData(0u, GlowMap, null)]
    public void A_surface_glows_by_its_color_and_multiple(uint type, uint flags2, string? expected)
    {
        var mesh = Extract(type, OwnGlow, flags2, 4f);

        Assert.Equal(new Vector3(2f, 4f, 0f), mesh.BgsmEmissionColor);
        Assert.Equal(expected, mesh.BgsmGlowMapTexturePath);
        Assert.True(mesh.EmissionTakesColor);
    }

    /// <summary>Near misses: the color of the place (none here), no multiple, and a broken one.</summary>
    [Theory]
    [InlineData(0u, 4f)]
    [InlineData(OwnGlow, 0f)]
    [InlineData(OwnGlow, float.NaN)]
    [InlineData(OwnGlow, -1f)]
    public void Other_surfaces_give_off_nothing(uint flags1, float multiple)
    {
        var mesh = Extract(2, flags1, GlowMap, multiple);

        Assert.Equal(Vector3.Zero, mesh.BgsmEmissionColor);
        Assert.False(mesh.EmissionTakesColor);
    }

    /// <summary>The viewer's scenes come without it, and the viewer reads it from the material.</summary>
    [Fact]
    public void The_viewer_takes_the_glow_from_the_material()
    {
        var source = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "BSLightingShaderProperty",
                SkyrimGlow = new SkyrimSurfaceGlow(new Vector3(1f, 2f, 3f), Map),
                TextureSlots = [@"textures\actors\spriggan.dds", null, Map]
            }
        };
        var scene = new BethesdaViewerScene("glow", BethesdaViewerScenePurpose.RawNif);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "bark",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = source
        });

        var part = Assert.Single(BethesdaViewerSceneDecoder12.Decode(scene).MeshParts).Submesh;

        Assert.Equal(new Vector3(1f, 2f, 3f), part.BgsmEmissionColor);
        Assert.Equal(Map, part.BgsmGlowMapTexturePath);
        Assert.True(part.EmissionTakesColor);
    }

    private static RenderableSubmesh Extract(uint type, uint flags1, uint flags2, float multiple)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        builder.AddBlock("NiNode", static writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, [1]);
        });
        builder.AddBlock("NiTriShape", static writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0x0E).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            writer.Ref(2).Ref(-1).U32(0).I32(-1).Bool(false).Ref(3).Ref(-1);
        });
        builder.AddBlock("NiTriShapeData", static writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(type);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(flags1).U32(flags2).F32s(0, 0, 1, 1).Ref(4);
            writer.F32s(0.5f, 1, 0, multiple).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", static writer => NifTestBlockLayouts.TextureSet(writer,
            @"textures\actors\spriggan.dds", "", Map, "", "", "", "", "", ""));
        var data = builder.Build();
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        return Assert.Single(NifGeometryExtractor.Extract(data, nif)!.Submeshes);
    }
}
