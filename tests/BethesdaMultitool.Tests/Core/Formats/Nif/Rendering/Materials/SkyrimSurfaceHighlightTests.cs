using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>The highlight of Skyrim's lit surfaces, read from blocks of both editions written field by field.</summary>
public sealed class SkyrimSurfaceHighlightTests
{
    private const uint ModelSpaceNormals = 1u << 12;

    [Theory]
    [InlineData(83u)]
    [InlineData(100u)]
    public void The_stored_color_strength_and_glossiness_make_the_highlight(uint edition)
    {
        var highlight = Read(edition, 1, 19f, 3f);

        Assert.Equal(new SkyrimSurfaceHighlight(new Vector3(1.5f, 3f, 0f), 19f), highlight);
        Assert.Equal(new Vector4(1.5f, 3f, 0f, -23f), highlight!.Value.Lane);
    }

    /// <summary>Near misses: no flag, a mask that only skin binds, no strength, no glossiness.</summary>
    [Theory]
    [InlineData(0u, 19f, 3f)]
    [InlineData(1u | ModelSpaceNormals, 19f, 3f)]
    [InlineData(1u, 19f, 0f)]
    [InlineData(1u, 0f, 3f)]
    [InlineData(1u, float.NaN, 3f)]
    public void Other_surfaces_stay_dull(uint flags, float power, float strength) =>
        Assert.Null(Read(100, flags, power, strength));

    [Fact]
    public void The_viewer_receives_it()
    {
        var highlight = new SkyrimSurfaceHighlight(Vector3.One, 30f);
        var surface = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "BSLightingShaderProperty",
                SkyrimHighlight = highlight
            }
        };

        Assert.Equal(highlight, ReferenceSubmeshDecoder12.Decode(surface, new(null, null)).SkyrimHighlight);
    }

    private static SkyrimSurfaceHighlight? Read(uint edition, uint flags, float power, float strength)
    {
        var builder = new NifTestFileBuilder(false, edition, 12);
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(0);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(flags).U32(0).F32s(0, 0, 1, 1).Ref(1);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, power).F32s(0.5f, 1, 0, strength).F32s(0.3f, 2);
        });
        builder.AddBlock("BSShaderTextureSet", static writer => NifTestBlockLayouts.TextureSet(writer,
            @"textures\bone.dds", @"textures\bone_n.dds", "", "", "", "", "", "", ""));
        var data = builder.Build();
        return NifTextureResolver.ReadShaderMetadata(data, NifParser.Parse(data)!, [0])!.SkyrimHighlight;
    }
}
