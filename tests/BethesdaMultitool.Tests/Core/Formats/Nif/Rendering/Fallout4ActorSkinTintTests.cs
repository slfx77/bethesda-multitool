using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>R19 of docs/formats/fallout4-bslighting-materials-20261029.md: a Fallout 4 actor's body color.</summary>
public sealed class Fallout4ActorSkinTintTests
{
    private static readonly Vector4 Tint = new(247f / 255f, 238f / 255f, 237f / 255f, 1f);

    /// <summary>The game truncates each stored float to a byte; rounding would give 248, 239 and 238.</summary>
    [Fact]
    public void TheStoredColorIsTruncatedToBytes()
    {
        Assert.Equal(Tint, Fallout4ActorSkinTint.FromRecord(new Vector4(247.9f / 255f, 238.6f / 255f, 237.7f / 255f, 1f)));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-0.1f)]
    [InlineData(1.5f)]
    public void AComponentOutsideTheColorRangeIsNotAColor(float component)
    {
        Assert.Null(Fallout4ActorSkinTint.FromRecord(new Vector4(0.5f, component, 0.5f, 1f)));
    }

    [Fact]
    public void SkinTakesTheActorsColorThroughTheCopyAndTheDecoder()
    {
        var mesh = Mesh(Fallout4MaterialPrecedence.SkinTintShaderType);

        Assert.True(Fallout4ActorSkinTint.Apply(mesh, new NpcAppearance { Fallout4BodyTint = Tint }));

        var decoded = Decode(RenderableSubmeshCloner.DeepClone(mesh));
        Assert.Equal(Tint, decoded.Fallout4SkinTint);
        Assert.NotNull(decoded.Fallout4Lighting);
        Assert.Equal(Vector3.One, decoded.EffectTint);
        Assert.Equal("body_d.dds", decoded.DiffuseTexturePath);
    }

    /// <summary>A coat, a baked face and an actor without a stored color all keep their own material.</summary>
    [Fact]
    public void OtherSurfacesAndActorsWithoutAColorAreLeftAlone()
    {
        var face = Mesh(4);
        var skin = Mesh(Fallout4MaterialPrecedence.SkinTintShaderType);

        Assert.False(Fallout4ActorSkinTint.Apply(face, new NpcAppearance { Fallout4BodyTint = Tint }));
        Assert.False(Fallout4ActorSkinTint.Apply(skin, new NpcAppearance()));

        Assert.Null(Decode(face).Fallout4SkinTint);
        Assert.Null(Decode(skin).Fallout4SkinTint);
    }

    /// <summary>Fallout 76 skin has no read light pass, and gives the color up where the surface glows or fades.</summary>
    /// <param name="skin">Whether the material file marks the surface as skin.</param>
    /// <param name="glows">Whether the surface glows.</param>
    /// <param name="colored">Whether it must take the color.</param>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void Fallout76SkinTakesTheActorsColorToo(bool skin, bool glows, bool colored)
    {
        var mesh = new RenderableSubmesh
        {
            Positions = [0, 0, 0],
            Triangles = [0, 0, 0],
            DiffuseTexturePath = "body_d.dds",
            IsFallout76Skin = skin,
            BgsmEmissionColor = glows ? Vector3.One : Vector3.Zero
        };

        Assert.Equal(colored, Fallout4ActorSkinTint.Apply(mesh, new NpcAppearance { Fallout4BodyTint = Tint }));

        var decoded = Decode(RenderableSubmeshCloner.DeepClone(mesh));
        Assert.Equal(colored ? Tint : null, decoded.Fallout4SkinTint);
        Assert.Null(decoded.Fallout4Lighting);
    }

    [Fact]
    public void AnAppearanceVariantKeepsTheColor()
    {
        var appearance = new NpcAppearance { Fallout4BodyTint = Tint };

        Assert.Equal(Tint, appearance.CloneWithTextureVariant(null, "variant").Fallout4BodyTint);
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh mesh) =>
        ReferenceSubmeshDecoder12.Decode(mesh, new ReferenceSubmeshDecodeOptions12(mesh.DiffuseTexturePath, null));

    private static RenderableSubmesh Mesh(uint shaderType) => new()
    {
        Positions = [0, 0, 0],
        Triangles = [0, 0, 0],
        DiffuseTexturePath = "body_d.dds",
        Fallout4Material = Fallout4MaterialPrecedence.Resolve(
            new Fallout4LightingBlockFacts { ShaderType = shaderType, TextureSet = ["body_d.dds"] }, null)
    };
}
