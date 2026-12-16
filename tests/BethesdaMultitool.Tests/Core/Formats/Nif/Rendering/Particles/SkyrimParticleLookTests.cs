using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Particles;

/// <summary>The cards of a Skyrim particle system get the colors of its effect shader, as its shapes do.</summary>
public sealed class SkyrimParticleLookTests
{
    [Fact]
    public void Cards_take_tint_opacity_and_strip_from_the_shader()
    {
        var strip = new EffectPalette("textures\\strip.dds", EffectPaletteUse.Color);
        var part = Cards(new SkyrimEffectLook((2f, 2f, 2f), 0.25f, null, strip, 0.75f));

        Assert.Equal((2f, 2f, 2f), part.EffectTint);
        Assert.Equal(0.25f, part.MaterialAlpha);
        Assert.Equal("textures\\strip.dds", part.GradientMapTexturePath);
        Assert.Equal(EffectPaletteUse.Color, part.GradientMapUse);
        Assert.Equal(0.75f, part.GradientMapV);
        Assert.True(part.IsLeafBillboard);
    }

    [Fact]
    public void Cards_of_another_game_stay_plain()
    {
        var part = Cards(null);
        var plain = new RenderableSubmesh { Positions = [], Triangles = [] };

        Assert.Equal(plain.EffectTint, part.EffectTint);
        Assert.Equal(1f, part.MaterialAlpha);
        Assert.Null(part.GradientMapTexturePath);
        Assert.Equal(plain.GradientMapUse, part.GradientMapUse);
        Assert.Equal(plain.GradientMapV, part.GradientMapV);
    }

    [Fact]
    public void Cards_fade_near_surfaces_only_as_far_as_the_shader_says()
    {
        var part = NifParticleSystemExtractor.BuildSubmesh([new BakedParticle(Vector3.Zero, 1f, Vector4.One)], Matrix4x4.Identity,
            new ParticleSystemDefinition { SoftFalloffDepth = 25f });

        Assert.Equal(25f, part!.SoftParticleFalloffDepth);
    }

    private static RenderableSubmesh Cards(SkyrimEffectLook? look) => NifParticleSystemExtractor.BuildSubmesh(
        [new BakedParticle(Vector3.Zero, 1f, Vector4.One, new Vector4(0f, 0f, 1f, 1f))], Matrix4x4.Identity,
        new ParticleSystemDefinition { EffectLook = look })!;
}
