// SPDX-License-Identifier: 0BSD
using System.Collections;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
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
    ///     NPC-FACE-2 test (f): a tile persists only under its scene's canonical display transform. A Fallout 3 actor
    ///     captured under its plain clamp is admitted; the same actor under GammaAcesDefaults is refused (catches the
    ///     old comparison with GammaAcesDefaults), and so is an Oblivion actor under the clamp (catches a test of the
    ///     mode alone, such as the straight-alpha LegacyClamp-or-GammaAces admission). An exposure override that keeps
    ///     the clamp is refused too (catches a comparison of the mode with the canonical's mode). No environment
    ///     variable is read: the settings are passed in.
    /// </summary>
    [Fact]
    public void TheTileTransformIsTheScenesCanonical()
    {
        var clamp = GpuTonemapSettings.GammaAcesDefaults with { Mode = GpuTonemapMode.LegacyClamp };
        var aces = GpuTonemapSettings.GammaAcesDefaults;
        var npc = BethesdaViewerScenePurpose.NpcAppearance;

        Assert.True(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp, BethesdaGame.Fallout3, npc));
        Assert.True(NativeActorTilePersistencePolicy.AdmitsTarget(4, true,
            NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp, BethesdaGame.Fallout3, npc), true));
        Assert.True(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp, BethesdaGame.FalloutNewVegas,
            BethesdaViewerScenePurpose.CreatureAppearance));

        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(aces, BethesdaGame.Fallout3, npc));
        Assert.False(NativeActorTilePersistencePolicy.AdmitsTarget(4, true,
            NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(aces, BethesdaGame.Fallout3, npc), true));
        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp, BethesdaGame.Oblivion, npc));
        Assert.False(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(clamp with { Exposure = 2f },
            BethesdaGame.Fallout3, npc));

        Assert.True(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(aces, BethesdaGame.Oblivion, npc));
        Assert.True(NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(aces, BethesdaGame.Fallout3,
            BethesdaViewerScenePurpose.RawNif));
    }
}
