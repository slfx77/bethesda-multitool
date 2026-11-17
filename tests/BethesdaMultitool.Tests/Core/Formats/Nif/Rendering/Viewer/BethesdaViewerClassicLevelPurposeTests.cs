using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     A classic LEVEL scene is read exactly as a single classic model by every purpose reader that can run headless,
///     except the frame clear. The renderer's own readers (BethesdaViewerStaticRenderer12,
///     BethesdaViewerSceneDecoder12, BethesdaViewerScenePoseMaterializer12, BethesdaViewerAnimatedPose12,
///     BethesdaViewerRenderSession12) only pass the purpose to these policies; the live clear is the one difference.
/// </summary>
public sealed class BethesdaViewerClassicLevelPurposeTests
{
    /// <summary>
    ///     The light a classic preview takes does not move. Near miss: a level given the raw-NIF model rig.
    /// </summary>
    [Fact]
    public void LevelLightsExactlyAsAClassicModel()
    {
        Assert.Equal(
            BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.ClassicMesh, false),
            BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.ClassicLevel, false));
        // A qualified actor takes the studio rig before the purpose is read: this pair pins only that the flag
        // overrides every purpose; a change of purpose is caught by the pair above.
        Assert.Equal(
            BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.ClassicMesh, true),
            BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.ClassicLevel, true));
    }

    /// <summary>
    ///     Neither gets the raw-NIF sky pass. Near miss: a level admitted to the camera-centred sky as RawNif is.
    /// </summary>
    [Fact]
    public void LevelNeverTakesTheRawNifSkyPass()
    {
        Assert.True(BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
            BethesdaViewerScenePurpose.RawNif, SkyObjectType.Sky));
        Assert.False(BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
            BethesdaViewerScenePurpose.ClassicMesh, SkyObjectType.Sky));
        Assert.False(BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
            BethesdaViewerScenePurpose.ClassicLevel, SkyObjectType.Sky));
    }

    /// <summary>
    ///     Framing and the orbit are the classic model's. Near miss: a level framed as an actor (projected bounds,
    ///     head-on orbit), or an orbit refused for a purpose the pointer policy does not know.
    /// </summary>
    [Fact]
    public void LevelFramesAndOrbitsAsAClassicModel()
    {
        Assert.False(BethesdaViewerPerspectiveFramingPolicy.ShouldUseProjectedBoundsFit(
            BethesdaViewerScenePurpose.ClassicLevel));
        Assert.Equal(
            BethesdaViewerPresentationPolicy.ResolveInitialOrbit(BethesdaViewerScenePurpose.ClassicMesh, false),
            BethesdaViewerPresentationPolicy.ResolveInitialOrbit(BethesdaViewerScenePurpose.ClassicLevel, false));
        Assert.Equal(
            BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
                new System.Numerics.Vector2(20f, 10f), BethesdaViewerScenePurpose.ClassicMesh),
            BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
                new System.Numerics.Vector2(20f, 10f), BethesdaViewerScenePurpose.ClassicLevel));
        Assert.NotEqual(
            System.Numerics.Vector2.Zero,
            BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
                new System.Numerics.Vector2(20f, 10f), BethesdaViewerScenePurpose.ClassicLevel));
    }

    /// <summary>
    ///     The Oblivion eye comparison stays an NPC matter. Near miss: the gate widened to every non-raw purpose.
    /// </summary>
    [Fact]
    public void LevelNeverTakesTheOblivionEyePath()
    {
        Assert.True(BethesdaViewerOblivionEyePolicy.IsEnabledFor(
            true, BethesdaGame.Oblivion, BethesdaViewerScenePurpose.NpcAppearance, true, true, false));
        Assert.False(BethesdaViewerOblivionEyePolicy.IsEnabledFor(
            true, BethesdaGame.Oblivion, BethesdaViewerScenePurpose.ClassicMesh, true, true, false));
        Assert.False(BethesdaViewerOblivionEyePolicy.IsEnabledFor(
            true, BethesdaGame.Oblivion, BethesdaViewerScenePurpose.ClassicLevel, true, true, false));
    }

    /// <summary>
    ///     The one difference: the single classic model clears to the named navy, the level to the neutral
    ///     near-black. Near miss: both on one value (the black the owner saw, or a navy world).
    /// </summary>
    [Fact]
    public void OnlyTheClearTellsALevelFromAModel()
    {
        Assert.Equal(
            BethesdaViewerPresentationPolicy.NavySceneClearColor,
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(BethesdaViewerScenePurpose.ClassicMesh));
        Assert.Equal(
            new System.Numerics.Vector4(0.025f, 0.03f, 0.04f, 1f),
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(BethesdaViewerScenePurpose.ClassicLevel));
    }
}
