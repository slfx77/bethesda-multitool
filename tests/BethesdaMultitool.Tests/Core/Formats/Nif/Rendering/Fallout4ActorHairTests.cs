using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

public sealed class Fallout4ActorHairTests
{
    [Fact]
    public void ActorPaletteIndexReachesNativeDecodeWithoutReplacingHairPixelsOrCoverage()
    {
        byte[] colors = [80, 90, 100, 120];
        var mesh = new RenderableSubmesh
        {
            ShapeName = "HairFemale01", Positions = [0, 0, 0], Triangles = [0, 0, 0],
            VertexColors = colors, UseVertexColors = true, DiffuseTexturePath = "hair_d.dds",
            GradientMapTexturePath = "hairpalette.dds", GradientMapV = .5f,
            HasAlphaBlend = true, HasAlphaTest = true, AlphaTestThreshold = 70
        };
        Fallout4ActorHair.Apply(mesh, Appearance("HairFemale01", SkyrimHeadPartType.Hair));
        var decoded = ReferenceSubmeshDecoder12.Decode(mesh,
            new ReferenceSubmeshDecodeOptions12(mesh.DiffuseTexturePath, null));
        Assert.Equal(.675f, decoded.GradientMapV);
        Assert.Equal("hairpalette.dds", decoded.GradientMapTexturePath);
        Assert.Equal("hair_d.dds", mesh.DiffuseTexturePath);
        Assert.Same(colors, mesh.VertexColors);
        Assert.Equal(new byte[] { 80, 90, 100, 120 }, mesh.VertexColors);
        Assert.True(mesh.HasAlphaBlend);
        Assert.True(mesh.HasAlphaTest);
        Assert.Equal((byte)70, mesh.AlphaTestThreshold);
        Assert.Null(mesh.TintColor);
    }

    /// <summary>Nat's record names no hair, so her head holds the standard hair of her race.</summary>
    [Fact]
    public void TheStandardHairOfTheRaceTakesTheColorToo()
    {
        var mesh = new RenderableSubmesh
        {
            ShapeName = "HairFemale01",
            Positions = [0, 0, 0],
            Triangles = [],
            GradientMapV = .5f,
            GradientMapTexturePath = "hairpalette.dds"
        };
        var appearance = Appearance("HairFemale01", SkyrimHeadPartType.Hair, raceOnly: true);
        Assert.True(Fallout4ActorHair.Apply(mesh, appearance));
        Assert.Equal(.675f, mesh.GradientMapV);
        Assert.Equal(["HairFemale01"], Fallout4ActorHair.PartNames(appearance));
        Assert.Empty(Fallout4ActorHair.PartNames(appearance, ownOnly: true));
    }

    [Fact]
    public void NonSelectedPartsKeepTheirAuthoredMaterial()
    {
        var mesh = new RenderableSubmesh
        {
            ShapeName = "HairFemale01",
            Positions = [0, 0, 0],
            Triangles = [],
            GradientMapV = .5f,
            GradientMapTexturePath = "hairpalette.dds"
        };
        Fallout4ActorHair.Apply(mesh, Appearance("UnselectedHair", SkyrimHeadPartType.Hair));
        Assert.Equal(.5f, mesh.GradientMapV);
    }

    [Fact]
    public void ABeardTakesTheHairColorButIsNotHidden()
    {
        var mesh = new RenderableSubmesh
        {
            ShapeName = "Beard22",
            Positions = [0, 0, 0],
            Triangles = [],
            GradientMapV = .5f,
            GradientMapTexturePath = "hairpalette.dds"
        };
        var appearance = Appearance("Beard22", SkyrimHeadPartType.FacialHair);
        Assert.True(Fallout4ActorHair.Apply(mesh, appearance));
        Assert.Equal(.675f, mesh.GradientMapV);
        Assert.Empty(Fallout4ActorHair.PartNames(appearance));
    }

    [Fact]
    public void MissingPaletteLeavesTheStoredPreviewAvailableWithoutGuessingATexture()
    {
        var mesh = new RenderableSubmesh { ShapeName = "HairFemale01", Positions = [0, 0, 0], Triangles = [] };
        Assert.False(Fallout4ActorHair.Apply(mesh, Appearance("HairFemale01", SkyrimHeadPartType.Hair)));
        Assert.Null(mesh.GradientMapTexturePath);
        Assert.Null(mesh.TintColor);
    }

    [Fact]
    public void InlinePaletteAlsoBindsAnExplicitMiscExtraOfTheSelectedHair()
    {
        var mesh = new RenderableSubmesh
        {
            ShapeName = "HairLong01_hairline", Positions = [0, 0, 0], Triangles = [],
            Fallout4Material = Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts
            {
                TextureSet = ["gray.dds", null, null, "authored-palette.dds"]
            }, null)
        };
        var appearance = new NpcAppearance
        {
            Fallout4HairColor = new Fallout4HairColorSource(1, "color", null, .675f, false),
            HeadParts =
            [
                new NpcHeadPartSource(2, AssetRecordOwner.Unavailable("HDPT", 2),
                    new HdptScanEntry { EditorId = "HairFemale01", PartType = SkyrimHeadPartType.Hair, ExtraPartFormIds = [3] }, null),
                new NpcHeadPartSource(3, AssetRecordOwner.Unavailable("HDPT", 3),
                    new HdptScanEntry { EditorId = "HairLong01_hairline", PartType = SkyrimHeadPartType.Misc }, null)
            ]
        };
        Assert.True(Fallout4ActorHair.Apply(mesh, appearance));
        Assert.Equal("authored-palette.dds", mesh.GradientMapTexturePath);
        Assert.Equal(.675f, mesh.GradientMapV);
        Assert.Null(mesh.Fallout4Material.MaterialPath);
    }

    [Fact]
    public void AppearanceVariantRetainsTheTypedColorWithoutReinterpretingItAsRgb()
    {
        var appearance = Appearance("HairFemale01", SkyrimHeadPartType.Hair);
        var retained = appearance.CloneWithTextureVariant(null, "retained");
        Assert.Same(appearance.Fallout4HairColor, retained.Fallout4HairColor);
        Assert.Null(retained.HairColor);
    }

    private static NpcAppearance Appearance(string name, SkyrimHeadPartType role, bool raceOnly = false) => new()
    {
        Fallout4HairColor = new Fallout4HairColorSource(0x19ee5e, "HairColor11WarmBlack", null, .675f, false),
        HeadParts =
        [
            new NpcHeadPartSource(1, AssetRecordOwner.Unavailable("HDPT", 1),
                new HdptScanEntry { EditorId = name, PartType = role }, "hair.nif")
            { IsRaceDefaultOnly = raceOnly }
        ]
    };
}
