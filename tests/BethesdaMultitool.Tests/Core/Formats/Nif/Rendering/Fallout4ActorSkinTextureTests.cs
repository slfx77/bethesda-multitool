using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>Which surfaces take an actor's skin texture set and what they keep.</summary>
public sealed class Fallout4ActorSkinTextureTests
{
    private static readonly string?[] Skin = ["body_d.dds", "body_n.dds", null, null, null, null, null, "body_s.dds"];

    [Fact]
    public void ASkinSurfaceTakesTheTexturesAndKeepsItsOtherValues()
    {
        var mesh = Mesh(Fallout4MaterialPrecedence.SkinTintFlag1 | Fallout4MaterialPrecedence.SpecularFlag1);

        Assert.True(Fallout4ActorSkinTexture.Apply(mesh, Skin));
        Assert.Equal("body_d.dds", mesh.DiffuseTexturePath);
        Assert.Equal("body_n.dds", mesh.NormalMapTexturePath);
        Assert.Equal("body_s.dds", mesh.SpecularMapTexturePath);
        var material = Assert.IsType<Fallout4ResolvedLightingMaterial>(mesh.Fallout4Material);
        Assert.Equal(.6f, material.Smoothness);
        Assert.Equal(.7f, material.SpecularScale);
        Assert.Equal("body_s.dds", material.Slot(7));
    }

    /// <summary>The cloth of a shirt, beside the arms in the same file.</summary>
    [Fact]
    public void ASurfaceThatIsNotSkinKeepsItsTextures()
    {
        var mesh = Mesh(Fallout4MaterialPrecedence.SpecularFlag1);

        Assert.False(Fallout4ActorSkinTexture.Apply(mesh, Skin));
        Assert.Equal("old_d.dds", mesh.DiffuseTexturePath);
        Assert.Equal("old_d.dds", mesh.Fallout4Material!.Slot(0));
    }

    private static RenderableSubmesh Mesh(uint flags) => new()
    {
        Positions = [1, 2, 3],
        Triangles = [0, 0, 0],
        DiffuseTexturePath = "old_d.dds",
        Fallout4Material = Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts
        {
            Flags1 = flags,
            Smoothness = .6f,
            SpecularStrength = .7f,
            TextureSet = ["old_d.dds", "old_n.dds"]
        }, null)
    };
}
