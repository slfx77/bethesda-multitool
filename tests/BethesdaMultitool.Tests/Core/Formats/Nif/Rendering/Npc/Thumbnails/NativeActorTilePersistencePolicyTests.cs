// SPDX-License-Identifier: 0BSD
using System.Collections;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>Persistent pixels require the exact native recipe, independent of a requested setting or an override's value.</summary>
public sealed class NativeActorTilePersistencePolicyTests
{
    /// <summary>Even default-looking or empty diagnostic overrides keep native tiles memory-only.</summary>
    /// <param name="name">The viewer override name.</param>
    /// <param name="value">Its explicit value, including a default-looking value.</param>
    [Theory]
    [InlineData("FALLOUT_VIEWER_HDR", "1")]
    [InlineData("FALLOUT_VIEWER_SCENE_SAMPLES", "4")]
    [InlineData("fallout_viewer_native_oblivion_eyes", "")]
    public void ViewerOverridesRefusePersistentPixels(string name, string value)
    {
        Assert.False(NativeActorTilePersistencePolicy.HasDefaultEnvironment(new Hashtable { [name] = value }));
    }

    /// <summary>Unrelated process variables do not change the stated renderer profile.</summary>
    [Fact]
    public void UnrelatedEnvironmentAdmitsTheCanonicalProfile()
    {
        Assert.True(NativeActorTilePersistencePolicy.HasDefaultEnvironment(new Hashtable { ["PATH"] = "tools" }));
    }

    /// <summary>Hardware sample fallbacks and effective target/session overrides cannot populate the canonical entry.</summary>
    /// <param name="samples">Effective native sample count.</param>
    /// <param name="hdr">Whether the actual HDR format is canonical.</param>
    /// <param name="tonemap">Whether output settings are canonical.</param>
    /// <param name="session">Whether the composed pose and session presentation are canonical.</param>
    /// <param name="expected">Expected persistence admission.</param>
    [Theory]
    [InlineData(4, true, true, true, true)]
    [InlineData(1, true, true, true, false)]
    [InlineData(4, false, true, true, false)]
    [InlineData(4, true, false, true, false)]
    [InlineData(4, true, true, false, false)]
    public void EffectiveTargetMustMatchTheRecipe(int samples, bool hdr, bool tonemap, bool session, bool expected)
    {
        Assert.Equal(expected, NativeActorTilePersistencePolicy.AdmitsTarget(samples, hdr, tonemap, session));
    }

    /// <summary>
    ///     NPC-FACE-2 test (f): a tile persists only under the canonical display transform, the plain clamp for every
    ///     scene since the owner ruling of December 17, 2026. ClampDefaults is admitted; an exposure or bloom override
    ///     that keeps the clamp is refused (catches a comparison of the mode alone), and so is another mode over the
    ///     clamp's other fields (catches a comparison that skips the mode), and a clamp built on another preset. No
    ///     environment variable is read: the settings are passed in.
    /// </summary>
    [Fact]
    public void TheTileTransformIsThePlainClamp()
    {
        var clamp = GpuTonemapSettings.ClampDefaults;

        Assert.True(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp));
        Assert.True(NativeActorTilePersistencePolicy.AdmitsTarget(4, true,
            NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp), true));

        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp with { Exposure = 2f }));
        Assert.False(NativeActorTilePersistencePolicy.AdmitsTarget(4, true,
            NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp with { Exposure = 2f }), true));
        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp with { BloomEnabled = true }));
        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(
            clamp with { Mode = GpuTonemapMode.EngineFo3Fnv }));
        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(
            clamp with { Mode = GpuTonemapMode.CinematicFo3Fnv }));
        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(
            GpuTonemapSettings.EngineExteriorDefaults with { Mode = GpuTonemapMode.LegacyClamp }));
    }
}
