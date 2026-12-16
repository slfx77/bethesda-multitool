using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>The soft, rim and back light of Skyrim's surfaces, read from blocks of both editions written field by field.</summary>
public sealed class SkyrimSideLightTests
{
    private const string Mask = @"textures\leaf_sk.dds";
    private const string Back = @"textures\leaf_b.dds";
    private const uint Soft = 1u << 25;
    private const uint Rim = 1u << 26;
    private const uint Through = 1u << 27;
    private const uint ModelSpaceNormals = 1u << 12;

    [Theory]
    [InlineData(83u)]
    [InlineData(100u)]
    public void Each_flag_brings_its_number_and_its_texture(uint edition)
    {
        Assert.Equal(new SkyrimSideLight(0.4f, null, Mask, null), Read(edition, 0, Soft));
        Assert.Equal(new SkyrimSideLight(0f, 2.8f, Mask, null), Read(edition, 0, Rim));
        Assert.Equal(new SkyrimSideLight(0f, null, null, Back), Read(edition, 0, Through));
        Assert.Equal(new SkyrimSideLight(0.4f, 2.8f, Mask, Back), Read(edition, 0, Soft | Rim | Through));
    }

    /// <summary>Near misses: no flag, no textures, broken numbers, and the texture slot that skin uses for its highlight.</summary>
    [Fact]
    public void Other_surfaces_take_light_from_the_front_only()
    {
        Assert.Null(Read(100, 0, 0));
        Assert.Null(Read(100, 0, Soft | Rim | Through, mask: "", back: ""));
        Assert.Null(Read(100, 0, Soft, rolloff: float.NaN));
        Assert.Null(Read(100, 0, Soft, rolloff: 0f));
        Assert.Null(Read(100, 0, Rim, rimPower: float.PositiveInfinity));
        Assert.Null(Read(100, ModelSpaceNormals, Through));
    }

    /// <summary>The shader takes both numbers in hundredths out of one exact float.</summary>
    [Theory]
    [InlineData(0.4f, null, 40, 0)]
    [InlineData(0f, 2.8f, 0, 281)]
    [InlineData(1.29f, 0f, 129, 1)]
    [InlineData(500f, 500f, 4000, 4001)]
    public void The_lane_holds_both_numbers(float rolloff, float? rimPower, int expectedSoft, int expectedRim)
    {
        var lane = new SkyrimSideLight(rolloff, rimPower, Mask, null).Lane;

        Assert.True(lane <= -16f);
        var code = (uint)(-16f - lane);
        Assert.Equal((uint)expectedSoft, code & 4095u);
        Assert.Equal((uint)expectedRim, code >> 12);
    }

    /// <summary>Skin has the soft light of its own material, and an effect no light at all.</summary>
    [Fact]
    public void Surfaces_hand_it_on_but_skin_and_effects_do_not()
    {
        var light = new SkyrimSideLight(0.4f, null, Mask, null);

        Assert.Equal(light, Decode(Surface(light)));
        Assert.Null(Decode(Surface(light, isEmissive: true)));
        var skin = Surface(light);
        skin.OriginalSkyrimSkin = new OriginalSkyrimSkinMaterial("d.dds", "n.dds", "sk.dds", "s.dds", Vector3.One, false);
        Assert.Null(Decode(skin));
    }

    private static SkyrimSideLight? Decode(RenderableSubmesh surface) =>
        ReferenceSubmeshDecoder12.Decode(surface, new(null, null)).SkyrimSideLight;

    private static RenderableSubmesh Surface(SkyrimSideLight light, bool isEmissive = false) => new()
    {
        Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
        Triangles = [0, 1, 2],
        IsEmissive = isEmissive,
        ShaderMetadata = new NifShaderTextureMetadata
        {
            PropertyType = "BSLightingShaderProperty",
            SkyrimSideLight = light
        }
    };

    private static SkyrimSideLight? Read(uint edition, uint flags1, uint flags2, float rolloff = 0.4f, float rimPower = 2.8f,
        string mask = Mask, string back = Back)
    {
        var builder = new NifTestFileBuilder(false, edition, 12);
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(0);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(flags1).U32(flags2).F32s(0, 0, 1, 1).Ref(1);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(rolloff, rimPower);
        });
        builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer,
            @"textures\leaf.dds", @"textures\leaf_n.dds", mask, "", "", "", "", back, ""));
        var data = builder.Build();
        return NifTextureResolver.ReadShaderMetadata(data, NifParser.Parse(data)!, [0])!.SkyrimSideLight;
    }
}
