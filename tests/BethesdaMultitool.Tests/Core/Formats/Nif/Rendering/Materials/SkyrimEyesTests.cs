using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>The reflection in Skyrim's eyes, which turns about the middles of the eyeballs.</summary>
public sealed class SkyrimEyesTests
{
    private const string Cube = @"textures\cubemaps\eyecubemap.dds";
    private static readonly SkyrimEyes Eyes = new(1.3f, new Vector3(-2f, 7f, 4f), new Vector3(2f, 7f, 4f));

    [Theory]
    [InlineData(83u)]
    [InlineData(100u)]
    public void The_eye_shader_stores_its_strength_and_both_eyeballs(uint edition)
    {
        Assert.Equal(Eyes, Read(edition, 16).SkyrimEyes);
        Assert.Null(Read(edition, 1).SkyrimEyes);
        Assert.Null(Read(edition, 16, float.NaN).SkyrimEyes);
    }

    /// <summary>Only a scene whose vertices know the eyeball may reflect around it, so the rule for maps says no.</summary>
    [Fact]
    public void The_reflection_has_a_rule_of_its_own()
    {
        var metadata = Metadata(Eyes);

        Assert.Equal(new NifClassicEnvironmentMapMaterial(Cube, "mask.dds", 1.3f, false, true),
            NifClassicEnvironmentMapPolicy.ResolveEyes(metadata));
        Assert.Null(NifClassicEnvironmentMapPolicy.Resolve(metadata));
        Assert.Null(NifClassicEnvironmentMapPolicy.ResolveEyes(Metadata(Eyes with { Reflection = 0f })));
        Assert.Null(NifClassicEnvironmentMapPolicy.ResolveEyes(null));
    }

    [Fact]
    public void Each_vertex_looks_away_from_the_nearer_eyeball()
    {
        var aimed = BethesdaViewerSkyrimEyes12.Aim(
            [Vertex(new Vector3(-2f, 8f, 4f), 1f), Vertex(new Vector3(3f, 7f, 4f), -1f), Vertex(Eyes.Right, 1f)], Eyes);

        Assert.Equal(Vector3.UnitY, aimed[0].Bitangent);
        Assert.Equal(Vector4.One, aimed[0].VertexColor);
        Assert.Equal(Vector3.UnitX, aimed[1].Bitangent);
        Assert.Equal(new Vector4(0f, 1f, 1f, 1f), aimed[1].VertexColor);
        Assert.Equal(Vector3.UnitZ, aimed[2].Bitangent);
    }

    [Fact]
    public void The_viewer_gives_eyes_their_reflection()
    {
        var scene = new BethesdaViewerScene("eyes", BethesdaViewerScenePurpose.RawNif);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "eyes",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = new RenderableSubmesh
            {
                Positions = [-2f, 8f, 4f, 2f, 8f, 4f, 2f, 7f, 5f],
                Triangles = [0, 1, 2],
                ShaderMetadata = Metadata(Eyes)
            }
        });

        var part = Assert.Single(BethesdaViewerSceneDecoder12.Decode(scene).MeshParts).Submesh;

        Assert.True(part.ReflectsAroundEyeball);
        Assert.True(part.ClassicEnvironmentMapTakesLight);
        Assert.Equal(Cube, part.ClassicEnvironmentMapTexturePath);
        Assert.Equal(1.3f, part.ClassicEnvironmentMapScale);
        Assert.Equal(Vector3.UnitY, part.Vertices[0].Bitangent);
        Assert.Equal(Vector3.UnitZ, part.Vertices[2].Bitangent);
    }

    private static GpuMeshUploader.GpuVertex Vertex(Vector3 position, float handedness) => new()
    {
        Position = position,
        Normal = Vector3.UnitZ,
        Tangent = Vector3.UnitX,
        Bitangent = Vector3.UnitY * handedness,
        VertexColor = Vector4.One
    };

    private static NifShaderTextureMetadata Metadata(SkyrimEyes eyes) => new()
    {
        PropertyType = "BSLightingShaderProperty",
        SkyrimEyes = eyes,
        TextureSlots = ["eye.dds", null, null, null, Cube, "mask.dds"]
    };

    private static NifShaderTextureMetadata Read(uint edition, uint type, float strength = 1.3f)
    {
        var builder = new NifTestFileBuilder(false, edition, 12);
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(type);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0).U32(0).F32s(0, 0, 1, 1).Ref(1);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(0, 0);
            writer.F32s(strength, -2, 7, 4, 2, 7, 4);
        });
        builder.AddBlock("BSShaderTextureSet", static writer => NifTestBlockLayouts.TextureSet(writer,
            "eye.dds", "", "", "", Cube, "mask.dds", "", "", ""));
        var data = builder.Build();
        return NifTextureResolver.ReadShaderMetadata(data, NifParser.Parse(data)!, [0])!;
    }
}
