using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Effects;

/// <summary>The constants by which an effect finds the depth of the solid parts and how far it fades before them.</summary>
public sealed class NifSceneDepthViewTests
{
    private static readonly NifSoftParticleSettings Smoke =
        new(NifSoftParticleSource.AuthoredSoftEffect, NifSoftParticleFadeTarget.Alpha, 10f);

    [Fact]
    public void Smoke_fades_its_opacity_over_its_own_distance() =>
        Assert.Equal(new Vector4(8f, 0.5f, 900f, 10f), new NifSceneDepthView(7, 1, 0.5f, 900f).Lane(Smoke));

    [Fact]
    public void Added_light_fades_its_color() =>
        Assert.Equal(-10f, new NifSceneDepthView(7, 1, 0.5f, 900f)
            .Lane(Smoke with { FadeTarget = NifSoftParticleFadeTarget.ColorTowardZero }).W);

    [Fact]
    public void A_parallel_view_is_marked_by_its_far_plane() =>
        Assert.Equal(new Vector4(8f, 0.5f, -900f, 10f), new NifSceneDepthView(7, 1, 0.5f, 900f, true).Lane(Smoke));

    [Fact]
    public void A_depth_with_several_samples_is_marked_by_its_slot() =>
        Assert.Equal(-8f, new NifSceneDepthView(7, 4, 0.5f, 900f).Lane(Smoke).X);

    [Fact]
    public void Other_surfaces_do_not_read_the_depth() =>
        Assert.Equal(Vector4.Zero, new NifSceneDepthView(7, 1, 0.5f, 900f).Lane(NifSoftParticleSettings.Disabled));
}
