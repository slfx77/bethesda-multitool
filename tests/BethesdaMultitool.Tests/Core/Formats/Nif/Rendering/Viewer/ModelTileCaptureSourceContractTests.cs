// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     MODEL-PREVIEWS (design 6.1 tests 11 to 15). Source contracts are the last resort here and are allowed: the
///     capture, the session and the static renderer are D3D12 code inside <c>#if WINDOWS_GUI</c>, and the producer is
///     App code, none of which the net10.0 test project compiles. The pure parts (the light rig, the backdrop value,
///     the tile identity and the tile text) are tested by behavior elsewhere.
/// </summary>
public sealed class ModelTileCaptureSourceContractTests
{
    /// <summary>
    ///     The stated-backdrop reason keeps sky, the eye overlay, the alpha-to-coverage fallback and the active ADT
    ///     material refused and never looks at blend factors; the transparent reason adds the blend check. Near miss:
    ///     sky admitted to the backdrop mode, or a blend that neither covers nor adds light admitted to the transparent
    ///     tile.
    /// </summary>
    [Fact]
    public void StaticRendererRefusesEverythingButBlendsForTheBackdrop()
    {
        var renderer = ReadViewerSource("BethesdaViewerStaticRenderer12.cs");
        var backdrop = SourceContract.Extract(renderer, "internal string? StatedBackdropCaptureUnsupportedReason",
            "internal string? StraightAlphaCaptureUnsupportedReason");
        foreach (var refused in new[]
                 {
                     "_sky.Length > 0",
                     "_oblivionEyes.Length > 0",
                     "_alphaToCoverageFallbackCount > 0",
                     "RuntimeActiveAdtFlag"
                 })
        {
            Assert.Contains(refused, backdrop, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("IsCaptureBlend", backdrop, StringComparison.Ordinal);
        Assert.Contains("StatedBackdropCaptureUnsupportedReason ?? UnsupportedCaptureBlendReason", renderer,
            StringComparison.Ordinal);
        var blends = SourceContract.Extract(renderer, "private string? UnsupportedCaptureBlendReason",
            "private static bool IsCaptureBlend(");
        Assert.Contains("!IsCaptureBlend(entry.Draw.Submesh)", blends, StringComparison.Ordinal);
        Assert.Contains("!IsCaptureBlend(draw.Submesh)", blends, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The session keeps sky and water refused for the backdrop mode; the model gate admits only clip 0 paused with
    ///     no Havok pose and no pose failure, and the actor gate is untouched. A pose failure is recorded in both catch
    ///     paths and reset only when a clip is configured afresh. Near miss: a silent pose fallback stored as the
    ///     clip's frame, or the actor gate loosened.
    /// </summary>
    [Fact]
    public void SessionGatesModelTilesAndRecordsPoseFailures()
    {
        var session = ReadViewerSource("BethesdaViewerRenderSession12.cs");
        var backdrop = SourceContract.Extract(session, "internal string? StatedBackdropCaptureUnsupportedReason",
            "public bool RequiresContinuousFrames");
        Assert.Contains("WaterPlanesLocal.Count > 0", backdrop, StringComparison.Ordinal);
        Assert.Contains("_skyGeometry?.HasLayers == true", backdrop, StringComparison.Ordinal);
        Assert.Contains("return _staticRenderer.StatedBackdropCaptureUnsupportedReason;", backdrop,
            StringComparison.Ordinal);

        var modelGate = SourceContract.Extract(session, "internal bool HasDefaultModelTilePresentation =>",
            "internal bool SupportsStraightAlphaCapture");
        foreach (var condition in new[]
                 {
                     "!_animationPoseFailed",
                     "_selectedAnimationClipIndex == 0 && !_animationPlaying",
                     "EffectiveHavokPose is null",
                     "_selectedNeutralClip is null",
                     "_animationUploadFallbackCount == 0"
                 })
        {
            Assert.Contains(condition, modelGate, StringComparison.Ordinal);
        }

        var actorGate = SourceContract.Extract(session, "internal bool HasDefaultTilePresentation =>",
            "internal bool HasDefaultModelTilePresentation =>");
        Assert.Contains("_scene?.AnimationClips.Count == 0 && _speech is null && _animationUploadFallbackCount == 0",
            actorGate, StringComparison.Ordinal);
        Assert.DoesNotContain("_animationPoseFailed", actorGate, StringComparison.Ordinal);

        var configure = SourceContract.Extract(session, "private void ConfigureAnimationPlayer()",
            "private void ClearAnimatedVertexBufferViews()");
        SourceContract.AssertOrder(configure, "_animationPoseFailed = false;", "new BethesdaViewerAnimatedPose12(",
            "_animationPoseFailed = true;");
        var render = SourceContract.Extract(session, "public void Render(in BethesdaSceneViewerFrame12 frame)",
            "public void Dispose()");
        SourceContract.AssertOrder(render, "_animationPoseFailed = true;", "Animation clip '");
        var clear = SourceContract.Extract(session, "private void ClearAnimationCatalog()",
            "private static string BuildPreparationStatus(");
        Assert.Contains("_animationPoseFailed = false;", clear, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A model tile takes the backdrop mode only when the sole obstacle is blend factors, clears to the opaque
    ///     gray, draws through the live pipelines (no capture target, no straight alpha) and forces alpha opaque;
    ///     model tiles take the model gate and actor tiles keep theirs. Near miss: the backdrop mode routed through
    ///     the capture pipelines, or a refusal lost.
    /// </summary>
    [Fact]
    public void CaptureTakesTheBackdropOnlyWhenBlendsAreTheSoleObstacle()
    {
        var capture = SourceContract.ReadSource("src", "BethesdaMultitool", "CLI", "Rendering", "Npc",
            "NpcNativeCapture12.cs");
        var setScene = SourceContract.Extract(capture, "private void SetCaptureScene(",
            "private BethesdaSceneViewerCameraFrame CreateCaptureCamera(");
        SourceContract.AssertOrder(setScene, "_straightAlphaCapture = session.SupportsStraightAlphaCapture",
            "!_straightAlphaCapture && _modelThumbnail &&",
            "BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(target.TonemapSettings, canonical,",
            "GpuSceneFormats.SceneColor == Vortice.DXGI.Format.R16G16B16A16_Float) &&",
            "session.StatedBackdropCaptureUnsupportedReason is null",
            "if (!_straightAlphaCapture && !_statedBackdropCapture)", "throw new NotSupportedException(");

        var settle = SourceContract.Extract(capture, "private SpriteResult CaptureSettledFrame(",
            "private void LogAnimationHistory(");
        Assert.Contains("target.Bind(commandList, _statedBackdropCapture ? StatedBackdropClear : null);", settle,
            StringComparison.Ordinal);
        Assert.Contains("_straightAlphaCapture ? target : null)", settle, StringComparison.Ordinal);
        Assert.Contains("target.RecordReadback(graphics.Recorder, straightAlpha: _straightAlphaCapture, session.CaptureAddsLight);",
            settle, StringComparison.Ordinal);
        Assert.Contains("if (_statedBackdropCapture) pixels[offset + 3] = 255;", settle, StringComparison.Ordinal);

        var core = SourceContract.Extract(capture, "CapturePreparedCore(BethesdaViewerScene scene",
            "private static void RunOwned(");
        Assert.Contains(
            "modelThumbnail ? session.HasDefaultModelTilePresentation : session.HasDefaultTilePresentation", core,
            StringComparison.Ordinal);
        var actorRoute = SourceContract.Extract(capture, "CapturePreparedWithDependencies(BethesdaViewerScene scene",
            "/// <summary>Preserves the one capture and retirement body");
        Assert.DoesNotContain("modelThumbnail", actorRoute, StringComparison.Ordinal);
        // The gray follows the scene's canonical display transform (NPC-FACE-2 D4): set with each scene, never a
        // static GammaAces value.
        Assert.Contains("StatedBackdropClear =>", capture, StringComparison.Ordinal);
        Assert.Contains("new(_statedBackdropSceneValue, _statedBackdropSceneValue, _statedBackdropSceneValue, 1f)",
            capture, StringComparison.Ordinal);
        Assert.Contains(
            "_statedBackdropSceneValue = BethesdaViewerDisplayTransformPolicy.StatedBackdropSceneValue(canonical);",
            setScene, StringComparison.Ordinal);
        Assert.DoesNotContain("BethesdaViewerPresentationPolicy.StatedBackdropSceneGray", capture,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The session takes its light from the one policy and keeps no second copy of the old key. Near miss: a rig
    ///     left in the session that the policy and the tile rule no longer describe.
    /// </summary>
    [Fact]
    public void SessionTakesTheLightFromThePolicy()
    {
        var session = ReadViewerSource("BethesdaViewerRenderSession12.cs");
        Assert.Contains("BethesdaViewerPreviewLightPolicy.Resolve(", session, StringComparison.Ordinal);
        Assert.DoesNotContain("new Vector3(0.5f, 0.5f, 1f)", session, StringComparison.Ordinal);
        var bind = SourceContract.Extract(session, "private static unsafe void BindViewerAtmosphere(",
            "constants[(0 * 4) + 0] = studioSun.X;");
        Assert.Contains("BethesdaViewerPreviewLightRig rig)", bind, StringComparison.Ordinal);
        Assert.Contains("var keyStrength = rig.KeyStrength;", bind, StringComparison.Ordinal);
        Assert.Contains("var ambientStrength = rig.AmbientStrength;", bind, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The tile producer reads both identities before capturing, stores a backdrop tile under the backdrop identity
    ///     and labels a stored backdrop tile; the command prints the backdrop line. Near miss: a backdrop tile stored
    ///     under the transparent key, its label lost on a disk hit.
    /// </summary>
    [Fact]
    public void ProducerAndCommandKeepTheBackdropMode()
    {
        var producer = SourceContract.ReadAppSource("AssetModelThumbnailProducer.cs");
        SourceContract.AssertOrder(producer, "statedBackdrop: true", "TryLoadAny(",
            "CapturePreparedModelWithDependencies(", "captured.StatedBackdrop ? backdropIdentity : identity",
            "storeIdentity is not null && persistence.TryStore(storeIdentity,");
        // The transparent path keeps HEAD's persistence whenever its own identity fits (fix pass B6).
        Assert.DoesNotContain("identity is not null && backdropIdentity is not null", producer,
            StringComparison.Ordinal);
        Assert.Contains("AssetModelTileDiagnostic.For(hit.StatedBackdrop, prepared.ConversionWarning)", producer,
            StringComparison.Ordinal);
        Assert.Contains("prepared.ExternalGeometry.IncompleteWarningMessage ?? prepared.ConversionWarning", producer,
            StringComparison.Ordinal);
        Assert.Contains("AssetModelTileDiagnostic.For(captured.StatedBackdrop,", producer, StringComparison.Ordinal);

        var command = SourceContract.ReadAppSource("NativeModelCaptureRunner.cs");
        SourceContract.AssertOrder(command, "var capture = NpcNativeCapture12.CapturePreparedModel(",
            "var image = capture.Sprite;", "\"Cli_ModelNative_Complete\"",
            "if (capture.StatedBackdrop) Console.WriteLine(CliText.Get(\"Cli_ModelNative_StatedBackdrop\"));");
    }

    private static string ReadViewerSource(string fileName) => SourceContract.ReadSource("src", "BethesdaMultitool",
        "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer", fileName);
}
