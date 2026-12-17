using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>The box that a placed decal is drawn with, and the material its texture set gives it.</summary>
public sealed class PlacedDecalMeshTests
{
    private static readonly TextureSetRecord Puddle = new()
    {
        FormId = 0x100,
        DiffuseTexture = "decals/puddle_d.dds",
        NormalTexture = "decals/puddle_n.dds",
        Texture07 = "decals/puddle_s.dds",
        Texture08 = "decals/puddle_r.dds",
        DecalData = new TxstDecalData { Shininess = 30f }
    };

    [Fact]
    public void EverySideOfTheBoxFacesOutward()
    {
        var box = Build(Puddle, BethesdaGame.Skyrim);

        Assert.Equal(36, box.Indices.Length);
        for (var i = 0; i < box.Indices.Length; i += 3)
        {
            var a = box.Vertices[box.Indices[i]].Position;
            var b = box.Vertices[box.Indices[i + 1]].Position;
            var c = box.Vertices[box.Indices[i + 2]].Position;
            Assert.True(Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) > 0f, $"triangle {i / 3}");
        }
    }

    [Fact]
    public void ACornerCarriesItsPlaceInTheBox()
    {
        var box = Build(Puddle, BethesdaGame.Skyrim);

        Assert.All(box.Vertices, static vertex =>
            Assert.Equal(vertex.Position + new Vector3(0.5f), new Vector3(vertex.TexCoord, vertex.VertexColor.X)));
    }

    [Theory]
    [InlineData(0, 1f, 0f, 0f)]
    [InlineData(1, 0.5f, 0f, 0f)]
    [InlineData(2, 0.5f, 0.5f, 0f)]
    [InlineData(3, 0.5f, 0f, 0.5f)]
    [InlineData(4, 0.5f, 0.5f, 0.5f)]
    public void AQuarterIsHalfOfTheTextureEachWay(int quarter, float scale, float across, float down)
    {
        Assert.Equal(new Vector4(scale, scale, across, down), PlacedDecalUv.OfQuarter(quarter));
    }

    [Fact]
    public void AStarfieldDecalKeepsWhereItsPicturesAre()
    {
        var surface = new StarfieldMaterialUvStream(new Vector2(2f), new Vector2(0.25f, 0f),
            StarfieldMaterialUvChannel.One, StarfieldMaterialTextureAddressMode.Clamp);
        var material = new StarfieldDecalMaterial(default, "textures/dirt_opacity.dds", 0.75f, 0.1f, surface,
            StarfieldMaterialUvStream.Identity);

        var box = Assert.Single(PlacedDecalMesh12.Build(@"materials\decals\dirt.mat", material).Submeshes);

        Assert.EndsWith("dirt.mat", box.DiffuseTexturePath, StringComparison.Ordinal);
        Assert.Equal("textures/dirt_opacity.dds", box.DecalOpacityTexturePath);
        Assert.Equal(new PlacedDecalUv(new Vector4(2f, 2f, 0.25f, 0f), new Vector4(1f, 1f, 0f, 0f), false), box.DecalUv);
        Assert.True(box is { ClampTextureU: true, ClampTextureV: true, AlphaTest: true, MaterialAlpha: 0.75f });
        Assert.Empty(PlacedDecalMesh12.Build(@"materials\decals\dirt.mat", null).Submeshes);
    }

    [Fact]
    public void ADecalIsBlendedWithItsPictureAndItsBumps()
    {
        var box = Build(Puddle, BethesdaGame.Skyrim);

        Assert.Equal(NifAlphaRenderMode.Blend, box.AlphaRenderMode);
        Assert.EndsWith("puddle_d.dds", box.DiffuseTexturePath, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("puddle_n.dds", box.NormalMapTexturePath, StringComparison.OrdinalIgnoreCase);
        Assert.True(box.HasBump);
        Assert.Equal(30f, box.Glossiness);
    }

    [Fact]
    public void Fallout4TakesTheGlossMap()
    {
        var box = Build(Puddle, BethesdaGame.Fallout4);

        Assert.EndsWith("puddle_s.dds", box.SpecularMapTexturePath, StringComparison.OrdinalIgnoreCase);
        Assert.Null(box.LightingMapTexturePath);
    }

    [Fact]
    public void Fallout76NeedsBothOfItsLightMaps()
    {
        Assert.Null(Build(Puddle, BethesdaGame.Fallout76).SpecularMapTexturePath);

        var box = Build(Puddle with { Texture09 = "decals/puddle_l.dds" }, BethesdaGame.Fallout76);
        Assert.EndsWith("puddle_r.dds", box.SpecularMapTexturePath, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("puddle_l.dds", box.LightingMapTexturePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ASetWithoutAPictureHasNothingToDraw()
    {
        var made = PlacedDecalMesh12.Build(
            new TextureSetRecord { FormId = 1 }, BethesdaGame.Fallout4, static _ => null);

        Assert.Empty(made.Submeshes);
    }

    private static DecodedSubmesh12 Build(TextureSetRecord set, BethesdaGame game)
    {
        return Assert.Single(PlacedDecalMesh12.Build(set, game, static _ => null).Submeshes);
    }
}
