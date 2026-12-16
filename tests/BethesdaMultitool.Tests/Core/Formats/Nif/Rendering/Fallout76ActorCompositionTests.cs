using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

public sealed class Fallout76ActorCompositionTests
{
    [Fact]
    public void SelectedSkinRetainsAllTenSlotsAndUsesTheExistingReflectanceBinding()
    {
        var mesh = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f], Triangles = [],
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "BSLightingShaderProperty", MaterialPath = "body.bgsm"
            },
            DiffuseTexturePath = "old_d.dds", SpecularMapTexturePath = "old_r.dds",
            GradientMapTexturePath = "old_palette.dds", GradientMapV = 0.75f,
            HasAlphaBlend = true,
            MaterialAlpha = 0.5f,
            IsFallout76Skin = true
        };
        var texture = new TextureSetRecord
        {
            DiffuseTexture = "hands_d.dds", NormalTexture = "hands_n.dds",
            Texture07 = "hands_s.dds", Texture08 = "hands_r.dds", Texture09 = "hands_l.dds"
        };
        using var textures = new NifTextureResolver();

        var source = mesh;
        mesh = Fallout76ActorSkinTexture.Apply(source, Fallout76ActorSkinTexture.Read(texture, textures));
        var originalMetadata = Assert.IsType<NifShaderTextureMetadata>(source.ShaderMetadata);
        var selectedMetadata = Assert.IsType<NifShaderTextureMetadata>(mesh.ShaderMetadata);

        Assert.NotSame(source, mesh);
        Assert.NotSame(source.Positions, mesh.Positions);
        Assert.NotSame(source.ShaderMetadata, mesh.ShaderMetadata);
        Assert.Equal("old_d.dds", source.DiffuseTexturePath);
        Assert.Null(originalMetadata.GetTextureSlot(8));
        Assert.Equal("hands_d.dds", mesh.DiffuseTexturePath);
        Assert.Equal("hands_n.dds", mesh.NormalMapTexturePath);
        Assert.Equal("hands_r.dds", mesh.SpecularMapTexturePath);
        Assert.Equal("hands_s.dds", selectedMetadata.GetTextureSlot(7));
        Assert.Equal("hands_r.dds", selectedMetadata.GetTextureSlot(8));
        Assert.Equal("hands_l.dds", selectedMetadata.GetTextureSlot(9));
        Assert.Equal("body.bgsm", selectedMetadata.MaterialPath);
        Assert.Null(mesh.GradientMapTexturePath);
        Assert.Equal(0.75f, mesh.GradientMapV);
        Assert.True(mesh.HasAlphaBlend);
        Assert.Equal(0.5f, mesh.MaterialAlpha);
        Assert.Null(mesh.Fallout4Material);
    }

    /// <summary>The leather of a glove whose set names the skin of the hands in the same file.</summary>
    [Fact]
    public void ASurfaceThatIsNotSkinKeepsItsTextures()
    {
        var leather = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f],
            Triangles = [],
            DiffuseTexturePath = "glove_d.dds"
        };

        Assert.Same(leather, Fallout76ActorSkinTexture.Apply(leather, new string?[10]));
        Assert.Equal("glove_d.dds", leather.DiffuseTexturePath);
    }

    [Fact]
    public void ASetWhoseMaterialFileIsMissingIsRefused()
    {
        using var textures = new NifTextureResolver();

        Assert.Throws<NotSupportedException>(() =>
            Fallout76ActorSkinTexture.Read(new TextureSetRecord { MaterialPath = "ghoulfemalebody.bgsm" }, textures));
    }

    /// <summary>A ghoul in a dress: the dress brings a human neckline, which takes the skin of her body.</summary>
    [Fact]
    public void ClothesShowTheSkinOfTheirWearer()
    {
        var bodySkin = new TextureSetRecord { DiffuseTexture = "ghoulbody_d.dds" };
        var handSkin = new TextureSetRecord { DiffuseTexture = "ghoulhands_d.dds" };
        var gloveSkin = new TextureSetRecord { DiffuseTexture = "dirtyhands_d.dds" };
        var body = new[] { Part("hands.nif", 0x30, handSkin), Part("body.nif", 0x00C00008, bodySkin) };
        var dress = Part("dress.nif", 0x4800F808);

        Assert.Same(bodySkin, Worn(dress).TextureSet);
        Assert.Same(bodySkin, Worn(Part("suit.nif", 0x38)).TextureSet);
        Assert.Same(handSkin, Worn(Part("gloves.nif", 0x30)).TextureSet);
        Assert.Same(gloveSkin, Worn(Part("gloves.nif", 0x30, gloveSkin)).TextureSet);
        Assert.Null(Worn(Part("hat.nif", 0x1)).TextureSet);
        Assert.Null(dress.FalloutArmature!.TextureSet);

        FalloutActorArmature Worn(EquippedItem piece) => FalloutActorParts.Select(new NpcAppearance
        {
            Game = BethesdaGame.Fallout76,
            EquippedItems = [piece],
            SkinParts = body
        }, equipment: true).Single(part => part.MeshPath == piece.MeshPath &&
                                           part.BipedFlags == piece.BipedFlags).FalloutArmature!;
    }

    [Fact]
    public void ClothingAndItsHandsSuppressOnlyOverlappingNakedParts()
    {
        var clothes = Part("clothes.nif", 0x4800F808);
        var hands = Part("hands.nif", 0x30);
        var nakedBody = Part("body.nif", 0x00C00008);
        var nakedHands = Part("hands.nif", 0x30);
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Fallout76,
            EquippedItems = [hands, clothes], SkinParts = [nakedHands, nakedBody]
        };

        Assert.Equal(new[] { hands, clothes }, FalloutActorParts.Select(appearance, equipment: true));
        Assert.Equal(new[] { nakedHands, nakedBody }, FalloutActorParts.Select(appearance, equipment: false));
    }

    private static EquippedItem Part(string path, uint slots, TextureSetRecord? skin = null) => new()
    {
        MeshPath = path, BipedFlags = slots,
        FalloutArmature = new FalloutActorArmature(1, 2, skin is null ? null : 3u, skin)
    };
}
