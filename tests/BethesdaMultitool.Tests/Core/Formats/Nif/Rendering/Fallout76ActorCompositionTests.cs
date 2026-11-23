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
            HasAlphaBlend = true, MaterialAlpha = 0.5f
        };
        var texture = new TextureSetRecord
        {
            DiffuseTexture = "hands_d.dds", NormalTexture = "hands_n.dds",
            Texture07 = "hands_s.dds", Texture08 = "hands_r.dds", Texture09 = "hands_l.dds"
        };

        var source = mesh;
        mesh = FalloutActorParts.ApplyInlineSkin(source, texture, BethesdaGame.Fallout76);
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

    private static EquippedItem Part(string path, uint slots) => new()
    {
        MeshPath = path, BipedFlags = slots,
        FalloutArmature = new FalloutActorArmature(1, 2, null, null)
    };
}
