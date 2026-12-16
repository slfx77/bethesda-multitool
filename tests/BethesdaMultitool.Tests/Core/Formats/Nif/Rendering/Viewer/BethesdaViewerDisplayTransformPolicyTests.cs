// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     NPC-FACE-2 test (a): the canonical display transform per game and purpose. Owner ruling of December 8, 2026:
///     Fallout 3 and New Vegas actor previews and portraits end with a plain clamp, and so do Skyrim's since its tone step
///     was read (December 16, 2026); every other game keeps GammaAces.
///     Canonical reads no environment variable, so these cases need no collection; the cases that set
///     FALLOUT_VIEWER_TONEMAP are BethesdaViewerDisplayTransformOverrideTests.
/// </summary>
public sealed class BethesdaViewerDisplayTransformPolicyTests
{
    /// <summary>
    ///     A Fallout 3, New Vegas or Skyrim NPC or creature takes the plain clamp, with every other field the GammaAces
    ///     default's (the form of GpuTonemapSettings.ForGame's Morrowind arm). Near miss: a clamp built on another
    ///     preset (the FO3/NV engine exterior defaults with the clamp mode) changes exposure and grade fields.
    /// </summary>
    /// <param name="game">The scene's game.</param>
    /// <param name="purposeValue">The scene's purpose, as its ordinal (the enum is internal).</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)BethesdaViewerScenePurpose.CreatureAppearance)]
    [InlineData(BethesdaGame.Fallout3, (int)BethesdaViewerScenePurpose.CreatureAppearance)]
    [InlineData(BethesdaGame.Skyrim, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.Skyrim, (int)BethesdaViewerScenePurpose.CreatureAppearance)]
    public void FalloutAndSkyrimActorsEndWithThePlainClamp(BethesdaGame game, int purposeValue)
    {
        var canonical = BethesdaViewerDisplayTransformPolicy.Canonical(game, (BethesdaViewerScenePurpose)purposeValue);

        Assert.Equal(GpuTonemapMode.LegacyClamp, canonical.Mode);
        Assert.Equal(GpuTonemapSettings.GammaAcesDefaults, canonical with { Mode = GpuTonemapMode.GammaAces });
        Assert.Equal(GpuTonemapSettings.GammaAcesDefaults with { Mode = GpuTonemapMode.LegacyClamp }, canonical);
        Assert.NotEqual(GpuTonemapSettings.EngineExteriorDefaults with { Mode = GpuTonemapMode.LegacyClamp },
            canonical);
    }

    /// <summary>
    ///     Every other pair keeps exactly GammaAcesDefaults. The Oblivion, Morrowind and Fallout 4 actors catch a
    ///     test of the purpose alone; a Skyrim and a Fallout 3 raw NIF and a New Vegas classic mesh, world reference, standalone
    ///     geometry and unspecified scene catch a test of the game alone.
    /// </summary>
    /// <param name="game">The scene's game.</param>
    /// <param name="purposeValue">The scene's purpose, as its ordinal (the enum is internal).</param>
    [Theory]
    [InlineData(BethesdaGame.Oblivion, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.Skyrim, (int)BethesdaViewerScenePurpose.RawNif)]
    [InlineData(BethesdaGame.Oblivion, (int)BethesdaViewerScenePurpose.CreatureAppearance)]
    [InlineData(BethesdaGame.Morrowind, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.Fallout4, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.Unknown, (int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaGame.Fallout3, (int)BethesdaViewerScenePurpose.RawNif)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)BethesdaViewerScenePurpose.ClassicMesh)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)BethesdaViewerScenePurpose.WorldReference)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)BethesdaViewerScenePurpose.StandaloneGeometry)]
    [InlineData(BethesdaGame.Fallout3, (int)BethesdaViewerScenePurpose.Unspecified)]
    public void EveryOtherSceneKeepsGammaAces(BethesdaGame game, int purposeValue)
    {
        Assert.Equal(GpuTonemapSettings.GammaAcesDefaults,
            BethesdaViewerDisplayTransformPolicy.Canonical(game, (BethesdaViewerScenePurpose)purposeValue));
    }

    /// <summary>
    ///     The two canonical transforms author the backdrop differently: GammaAces through its inverse, the plain clamp
    ///     as the display byte over 255 (BethesdaViewerPresentationPolicy.InvertsGammaAces).
    /// </summary>
    [Fact]
    public void OnlyThePlainClampSkipsTheGammaAcesInverse()
    {
        Assert.True(BethesdaViewerPresentationPolicy.InvertsGammaAces(GpuTonemapSettings.GammaAcesDefaults));
        Assert.False(BethesdaViewerPresentationPolicy.InvertsGammaAces(
            BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.FalloutNewVegas,
                BethesdaViewerScenePurpose.NpcAppearance)));
    }
}
