using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerRenderSession12SourceContractTests
{
    /// <summary>Windows capture pins the existing material clock after scene setup and retains zero-delta settlement.</summary>
    [Fact]
    public void MaterialCaptureClockIsPinnedAfterSceneSetupWithoutChangingPosterDefaults()
    {
        // The D3D12 owner is Windows-only; behavioral command tests cover admission and native samples cover pixels.
        var capture = SourceContract.ReadSource("src", "BethesdaMultitool", "CLI", "Rendering", "Npc", "NpcNativeCapture12.cs");
        Assert.Contains("float? materialTime = null", capture, StringComparison.Ordinal);
        Assert.Contains("owner._materialTime = materialTime;", capture, StringComparison.Ordinal);
        var captureScene = SourceContract.Extract(capture,
            "private SpriteResult CaptureScene(BethesdaViewerScene scene, ActorSpeechScenePreparation? speech,",
            "private void SetCaptureScene(");
        SourceContract.AssertOrder(captureScene, "SetCaptureScene(scene, token);",
            "session.PrepareCaptureBounds(_animationTime,", "materialTimeSeconds: _materialTime)",
            "CaptureSettledFrame(scene, captureBounds, cameraFrame, speech, playback, speechPosition, token)");
        var setCaptureScene = SourceContract.Extract(capture, "private void SetCaptureScene(",
            "private BethesdaSceneViewerCameraFrame CreateCaptureCamera(");
        SourceContract.AssertOrder(setCaptureScene, "session.SetScene(scene);", "RequireReady(session);");
        var settleFrame = SourceContract.Extract(capture, "private SpriteResult CaptureSettledFrame(",
            "private void LogAnimationHistory(");
        SourceContract.AssertOrder(settleFrame, "while (true)", "graphics.Recorder.FrameIndex, 0f, SceneDepth: target)");
        Assert.DoesNotContain("SetCaptureScene(", settleFrame, StringComparison.Ordinal);
        Assert.DoesNotContain("session.SetScene(", settleFrame, StringComparison.Ordinal);
        Assert.DoesNotContain("session.PrepareCaptureBounds(", settleFrame, StringComparison.Ordinal);
        Assert.DoesNotContain("session.PrepareNeutralPoseCaptureBounds(", settleFrame, StringComparison.Ordinal);
        var bounds = SourceContract.Extract(SessionSource(), "internal BethesdaViewerBounds? PrepareCaptureBounds(",
            "private static BethesdaViewerBounds PrepareAnimatedBounds(");
        SourceContract.AssertOrder(bounds, "if (materialTimeSeconds is { } materialSeconds)",
            "!float.IsFinite(materialSeconds) || materialSeconds < 0", "_elapsedSeconds = materialSeconds;",
            "SetAnimationPlaying(false);", "SeekAnimation(timeSeconds);");
        var command = SourceContract.ReadAppSource("NativeModelCaptureRunner.cs");
        Assert.Contains("animation is null ? null : time, materialTime: time", command, StringComparison.Ordinal);
        SourceContract.AssertOrder(command, "var selected = binding.AcceptedClips[clipIndex];",
            "ValidateAnimationTimeWithinClip(time,", "scene.AnimationClips.Clear();", "scene.AnimationClips.Add(selected);");
        var renderer = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "D3D12", "Viewer", "BethesdaViewerStaticRenderer12.cs");
        Assert.Contains("ResolveTargetAlpha(elapsedSeconds, animationsEnabled: true)", renderer, StringComparison.Ordinal);
        Assert.Contains("ResolveDiffuseIndex(elapsedSeconds, animationsEnabled: true, referenceFormId: 0)", renderer, StringComparison.Ordinal);
        Assert.Contains("WrapUv(submesh.UvScrollVelocity.X, elapsedSeconds)", renderer, StringComparison.Ordinal);
        Assert.Contains("WrapUv(submesh.UvScrollVelocity.Y, elapsedSeconds)", renderer, StringComparison.Ordinal);
    }

    private static string SessionSource()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerRenderSession12.cs");
    }

    private static string GraphicsContextSource()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "BethesdaSceneViewer",
            "BethesdaSceneViewerGraphicsContext12.cs");
    }

    /// <summary>Windows render-loop wiring never reactivates a neutral evaluator at an automatic display boundary.</summary>
    [Fact]
    public void NeutralTransportPreservesEvaluatorAcrossAutomaticWrapAndPauseResume()
    {
        var source = SessionSource();
        var neutralUpdate = SourceContract.Extract(source,
            "if (_animationPlaying && _selectedNeutralClip is not null", "else if (_animationPlaying && SelectedClip");
        Assert.DoesNotContain("SelectNeutralPosePlayback(", neutralUpdate, StringComparison.Ordinal);
        Assert.Contains("neutralPose.AdvanceSource(frame.DeltaSeconds)", neutralUpdate, StringComparison.Ordinal);
        Assert.Contains("!_animationLooping", neutralUpdate, StringComparison.Ordinal);
        Assert.Contains("_animationStopClockSeconds", neutralUpdate, StringComparison.Ordinal);
        Assert.Contains("NeutralPosePlaybackEndExclusive", neutralUpdate, StringComparison.Ordinal);
        var playing = SourceContract.Extract(source, "public void SetAnimationPlaying(", "public void SeekAnimation(");
        Assert.Contains("if (playing && _selectedNeutralClip is null &&", playing, StringComparison.Ordinal);
        Assert.Contains("_selectedNeutralClip is not null && _animationPlaybackEnded", playing, StringComparison.Ordinal);
        var seek = SourceContract.Extract(source, "public void SeekAnimation(", "public void AttachSpeechPlayback(");
        SourceContract.AssertOrder(seek, "if (timeSeconds != 0)", "SelectNeutralPosePlayback();", "_animationPlaying = wasPlaying;");
        Assert.Contains("float.IsFinite(NeutralPosePlaybackDuration)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("float.IsFinite(NeutralPosePlaybackEndExclusive)", source, StringComparison.Ordinal);
    }

    /// <summary>Only an owned Actors publication requests automatic playback; refresh, speech and capture cannot opt in.</summary>
    [Fact]
    public void ActorsStartPreparedPlaybackOnceForTheCurrentReadyPublication()
    {
        // This is WinUI-only event wiring. Existing neutral-pose and original-actor tests execute the binding itself.
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var control = SourceContract.ReadSource("src", "BethesdaMultitool", "App", "Controls",
            "BethesdaSceneViewer", "BethesdaSceneViewerControl.Animation.cs");
        var load = SourceContract.Extract(browser, "private async Task LoadNpcIntoViewerAsync(NpcListItem npc)",
            "private async void NpcRenderOption_Changed(");
        SourceContract.AssertOrder(load, "_npcStartAuthoredIdle = !options.HeadOnly && !options.BindPose && !options.HasHavokSelection",
            "ReferenceEquals(scene, _npcViewerScene)",
            "IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken)",
            "NpcSceneViewer.TryStartAuthoredActorPlayback(scene);", "NpcSceneViewer.SetScene(scene);");
        // A retained-session replacement withholds Ready until commit. Consume its idle request
        // only after the candidate's presentation and both native and selection ownership commits.
        SourceContract.AssertOrder(load, "await replacement.Completion.WaitAsync(cancellationToken)",
            "if (!IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken))",
            "nativeState == BethesdaSceneViewerRenderState.Ready &&",
            "(replacement is null || replacement.TryCommit()) &&",
            "_npcHavokSelection.TryCommit(request, scene, nativeReady: true)", "TryStartNpcAuthoredIdle();");
        var consume = SourceContract.Extract(browser, "private void TryStartNpcAuthoredIdle()",
            "private void NpcSceneViewer_RenderStateChanged(");
        SourceContract.AssertOrder(consume, "NpcSceneViewer.RenderState != BethesdaSceneViewerRenderState.Ready",
            "var start = _npcStartAuthoredIdle;", "_npcStartAuthoredIdle = null;", "start?.Invoke();");
        var ready = SourceContract.Extract(browser, "private void NpcSceneViewer_RenderStateChanged(",
            "private void CompleteNpcViewerNativeOutcome(");
        SourceContract.AssertOrder(ready, "e.State == BethesdaSceneViewerRenderState.Ready",
            "TryStartNpcAuthoredIdle();", "CompleteNpcViewerNativeOutcome(e.State);");
        var cancel = SourceContract.Extract(browser, "private async Task CancelNpcViewerLoadAndDrainAsync()",
            "private void CancelNpcRenderOptionDebounce()");
        SourceContract.AssertOrder(cancel, "_npcStartAuthoredIdle = null;", "await cancellation.CancelAsync();");
        var dispose = browser[browser.IndexOf("private void DisposeNpcViewerResources()", StringComparison.Ordinal)..];
        SourceContract.AssertOrder(dispose, "_npcStartAuthoredIdle = null;", "NpcSceneViewer.Dispose();");

        var activate = SourceContract.Extract(control, "internal bool TryStartAuthoredActorPlayback(",
            "private void SynchronizeAnimationControls()");
        foreach (var guard in new[] { "ReferenceEquals(expectedScene, _scene)", "!_hasPresentedFrame", "_speechAttachment is not null",
                     "_animationKfLoadInProgress", "expectedScene.AnimationClips.Count != 0",
                     "!float.IsFinite(initial.NeutralPosePlaybackDuration)", "session.SelectedAnimationClipIndex >= 0" })
        {
            SourceContract.AssertOrder(activate, guard, "session.SelectAnimationClip(0);");
        }

        var speech = SourceContract.ReadSource("src", "BethesdaMultitool", "App", "Controls",
            "DialogueAudioControl.Speech.cs");
        Assert.Contains("_speechViewer = new BethesdaSceneViewerControl { UsesDialogueTransport = true };", speech,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(speech, "EnsureSpeechViewer();", "_speechViewer.SetScene(prepared.Scene);",
            "_speechViewer.AttachSpeechPlayback(");
        Assert.DoesNotContain("TryStartAuthoredActorPlayback", speech, StringComparison.Ordinal);
        var session = SessionSource();
        var setScene = SourceContract.Extract(session, "public void SetScene(", "internal bool TryGetActorPortraitBounds(");
        Assert.Contains("_selectedAnimationClipIndex = _decodedScene.AnimationClips.Count > 0 ? 0 : -1;", setScene,
            StringComparison.Ordinal);
        Assert.DoesNotContain("SelectNeutralPosePlayback();", setScene, StringComparison.Ordinal);
    }

    [Fact]
    public void SpeechHidesOnlyNeutralPlaybackAndStaleUiSelectionIsRecoverable()
    {
        var session = SessionSource();
        var control = SourceContract.ReadSource("src", "BethesdaMultitool", "App", "Controls",
            "BethesdaSceneViewer", "BethesdaSceneViewerControl.Animation.cs");
        Assert.Contains("AnimationClipNames => _speech is not null && HasPreparedNeutralPlayback", session,
            StringComparison.Ordinal);
        Assert.Contains("? Array.Empty<string>() : _animationClipNames", session, StringComparison.Ordinal);
        Assert.Contains("HasNeutralPlayback => _speech is null && HasPreparedNeutralPlayback", session,
            StringComparison.Ordinal);
        Assert.Contains("HasPreparedNeutralPlayback => _decodedScene?.AnimationClips.Count == 0", session,
            StringComparison.Ordinal);
        Assert.Contains("Viewer_NeutralPoseSpeechUnavailable", session, StringComparison.Ordinal);
        var selection = SourceContract.Extract(control,
            "private async void AnimationClipComboBox_SelectionChanged(", "private void AnimationTimeline_ValueChanged(");
        // The box lists each animation once (AnimationChoiceList, tested for real in AnimationChoiceListTests), so
        // the picked row is turned into what it stands for before a session clip is selected.
        SourceContract.AssertOrder(selection,
            "var picked = _animationChoices.TargetAt(AnimationClipComboBox.SelectedIndex);",
            "var sessionClipIndex = picked.Index;",
            "_renderSession.SelectAnimationClip(sessionClipIndex);",
            "catch (Exception error) when (error is NotSupportedException or ArgumentOutOfRangeException)",
            "Strings.Get(\"Viewer_AnimationSelectionUnavailable\")",
            "SynchronizeAnimationControls();");
        var refresh = SourceContract.Extract(control,
            "private void UpdateAnimationTimeUiThrottled(", "private void AnimationPlayPauseButton_Click(");
        Assert.Contains("TimeSpan.FromMilliseconds(100)", refresh, StringComparison.Ordinal);
        Assert.Contains("SynchronizeAnimationControls();", refresh, StringComparison.Ordinal);
        Assert.DoesNotContain("AnimationClipNames.Count == 0", refresh, StringComparison.Ordinal);
    }

    [Fact]
    public void SteadyPlaybackFramesUpdateTheTimelineWithoutRebindingAnimationChoices()
    {
        var frame = SourceContract.Extract(SourceContract.ReadAppSource("BethesdaSceneViewerControl.NativeViewport.cs"),
            "private void OnViewportFrameCompleted(", "private void OnViewportPresentationSuspended(");
        SourceContract.AssertOrder(frame, "SynchronizeRenderState();", "UpdateAnimationTimeUiThrottled(");
        Assert.DoesNotContain("SynchronizeAnimationControls();", frame, StringComparison.Ordinal);

        var lifecycle = SourceContract.ReadAppSource("BethesdaSceneViewerControl.Lifecycle.cs");
        var sync = SourceContract.Extract(lifecycle, "private void SynchronizeRenderState(", "private void PublishRenderState(");
        Assert.DoesNotContain("SynchronizeAnimationControls();", sync, StringComparison.Ordinal);
        var publish = SourceContract.Extract(lifecycle, "private void PublishRenderState(", "private void NotifyObservableRenderStateChanged(");
        SourceContract.AssertOrder(publish, "if (changed)", "SynchronizeAnimationControls();", "}");

        var animation = SourceContract.ReadAppSource("BethesdaSceneViewerControl.Animation.cs");
        var clock = SourceContract.Extract(animation, "private void UpdateAnimationTimeUiThrottled(", "private void UpdateAnimationTimeUi(");
        SourceContract.AssertOrder(clock, "if (_isAnimationPlaying != session.IsAnimationPlaying)",
            "SynchronizeAnimationControls();", "return;", "_lastAnimationUiTimestamp = now;",
            "_synchronizingAnimationControls = true;", "UpdateAnimationTimeUi(session);");
        Assert.DoesNotContain("SynchronizeAnimationControls", clock[clock.IndexOf("_lastAnimationUiTimestamp = now;", StringComparison.Ordinal)..],
            StringComparison.Ordinal);
        var timeline = SourceContract.Extract(animation, "private void UpdateAnimationTimeUi(", "private void AnimationPlayPauseButton_Click(");
        Assert.Contains("AnimationTimeline.Value = time;", timeline, StringComparison.Ordinal);
        Assert.DoesNotContain("AnimationClipComboBox", timeline, StringComparison.Ordinal);
    }

    [Fact]
    public void SessionMaterializesBeforeReadyAndRendersWaterBetweenDepthAndTransparentGeometry()
    {
        var source = SessionSource();
        var build = SourceContract.Extract(
            source,
            "private void BuildGpuScene()",
            "private void ConfigureWaterRenderer(");
        var render = SourceContract.Extract(
            source,
            "public void Render(in BethesdaSceneViewerFrame12 frame)",
            "public void Dispose()");

        SourceContract.AssertOrder(
            build,
            "ReferenceMeshCache12.UploadDecodedMesh(",
            "ConfigureRawSkyRenderer(graphics, posed)",
            "graphics.GetOrCreateReferencePipelines(posed.Source.Game)",
            "new BethesdaViewerStaticRenderer12(",
            "ConfigureWaterRenderer(graphics, posed)",
            "BethesdaSceneViewerRenderState.Ready");
        SourceContract.AssertOrder(
            render,
            "_textureCache.ResetFrameStats()",
            "RefreshRawSkyLayers();",
            "_skyGeometry.Render(",
            "RenderDepthWriting(",
            "HasVisibleWaterToPartition(",
            "RenderTransparentBelowWater(",
            "_waterRenderer.Render(",
            "RenderTransparentAtOrAboveWater(");
        Assert.Contains("WaterTransparencyPartition.IsWhollyBelow(", StaticRendererSource(),
            StringComparison.Ordinal);
        Assert.Contains("posedScene.Mesh.Submeshes[sourceIndex].Vertices", StaticRendererSource(),
            StringComparison.Ordinal);
        Assert.Contains("RenderOrder is the primary authored layer boundary", StaticRendererSource(),
            StringComparison.Ordinal);
        var water = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "WaterRenderer12.cs");
        Assert.Contains("geometry.TryGetHeightAtXY(worldX, worldY, out var nifHeight)", water,
            StringComparison.Ordinal);
        Assert.Contains("!TexturesSettled", source, StringComparison.Ordinal);
        Assert.Contains("Standalone water has no record-level WATR context", source, StringComparison.Ordinal);
        Assert.Contains("constants[(1 * 4) + 3] = 1f", source, StringComparison.Ordinal);
        Assert.Contains("neutral studio lighting", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ReferencePipelinesAreBorrowedFromTheAppScopedGameCache()
    {
        var session = SessionSource();
        var context = GraphicsContextSource();

        Assert.Contains("graphics.GetOrCreateReferencePipelines(posed.Source.Game)", session,
            StringComparison.Ordinal);
        Assert.DoesNotContain("DisposeSceneResourceNoThrow(pipelines, \"pipeline factory\")", session,
            StringComparison.Ordinal);
        Assert.Contains("Dictionary<BethesdaGame, ReferencePipelineFactory12>", context,
            StringComparison.Ordinal);
        Assert.Contains("_referencePipelines.TryGetValue(game, out var existing)", context,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            context,
            "_retiredResources.Add(pipelines, $\"{game} reference pipelines\", 1)",
            "_retiredResources.Add(RootSignature, \"root signature\", 2)");
    }

    /// <summary>Preserves dedicated raw-sky routing, texture readiness, retirement order and constructor-owned pipelines.</summary>
    [Fact]
    public void RawNifSkyUsesDedicatedRendererBeforeGeometryWithoutPlaceholderTextures()
    {
        var session = SessionSource();
        var renderer = StaticRendererSource();
        var pose = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerScenePoseMaterializer12.cs");
        var skyRenderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "SkyGeometryRenderer12.cs");
        var render = SourceContract.Extract(
            session,
            "public void Render(in BethesdaSceneViewerFrame12 frame)",
            "public void Dispose()");
        var release = SourceContract.Extract(
            session,
            "private void ReleaseGpuScene(bool waitForIdle)",
            "private void PublishState(");

        SourceContract.AssertOrder(
            render,
            "BindViewerAtmosphere(",
            "RefreshRawSkyLayers();",
            "_skyGeometry.Render(",
            "radiusOverride: ResolveRawSkyRadius(frame.Camera)",
            "_staticRenderer?.RenderDepthWriting(",
            "frame.Camera.ViewProjection");
        Assert.Contains("BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer", session,
            StringComparison.Ordinal);
        Assert.Contains("type is SkyObjectType.Stars or SkyObjectType.Clouds", session,
            StringComparison.Ordinal);
        Assert.Contains("candidate.AuthoredTexture.IsResident", session,
            StringComparison.Ordinal);
        Assert.Contains("candidate.Layer.Type == SkyObjectType.Clouds", session,
            StringComparison.Ordinal);
        Assert.Contains("authoredTexture?.BindlessIndex ?? uint.MaxValue", session,
            StringComparison.Ordinal);
        Assert.Contains("AtmosphereState.Resolve(", session, StringComparison.Ordinal);
        Assert.Contains("RawSkyPreviewHour = 12f", session, StringComparison.Ordinal);
        Assert.Contains("neutral clear-noon atmosphere", session, StringComparison.Ordinal);
        Assert.Contains("star visibility are held at neutral inspection strength", session,
            StringComparison.Ordinal);
        Assert.Contains("radiusOverride: ResolveRawSkyRadius(frame.Camera)", session,
            StringComparison.Ordinal);
        Assert.Contains("var insideFarPlane = camera.FarPlane * 0.9f;", session,
            StringComparison.Ordinal);
        Assert.Contains("insideFarPlane > camera.NearPlane", session, StringComparison.Ordinal);
        Assert.Contains("float? radiusOverride = null", skyRenderer, StringComparison.Ordinal);
        Assert.Contains("requestedRadius > 0f", skyRenderer, StringComparison.Ordinal);
        Assert.DoesNotContain("ProbeFirstExisting", session, StringComparison.Ordinal);
        Assert.Contains("ResolveAggregateBounds(scene, verticesByPart, supported, initialVisibility)", pose,
            StringComparison.Ordinal);
        Assert.Contains("BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(", pose,
            StringComparison.Ordinal);
        Assert.Contains("BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(", renderer,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            release,
            "var skyGeometry = _skyGeometry;",
            "QueueRetiredSceneResource(skyGeometry, \"raw sky renderer\");",
            "_rawSkyCandidates.Clear();",
            "var mesh = _mesh;",
            "QueueRetiredSceneResource(mesh, \"mesh cache entry\");",
            "QueueRetiredSceneResource(textureCache, \"texture cache\", 1);");
        SourceContract.AssertOrder(
            release,
            "_graphics.WaitForGpuIdle();",
            "catch (Exception exception)",
            "var skyGeometry = _skyGeometry;");

        // The shared family is retained before any pipeline allocation. Ordinary constructor failure
        // releases that family before BuildGpuScene can publish Faulted; borrowed handles are not released twice.
        SourceContract.AssertOrder(
            skyRenderer,
            "_pipelineResources = rootSignature.CreatePipelineResources(3);",
            "SkyPipelineFactory12.CreateGeometryPipelines(gpu, _pipelineResources)",
            "_psoGradient = gradient;",
            "catch",
            "_pipelineResources.Dispose();");
    }

    [Fact]
    public void RawSkyReadinessDistinguishesPendingResidentAndTerminalUnavailableTextures()
    {
        var session = SessionSource();
        var render = SourceContract.Extract(
            session,
            "public void Render(in BethesdaSceneViewerFrame12 frame)",
            "public void Dispose()");
        var refresh = SourceContract.Extract(
            session,
            "private bool RefreshRawSkyLayers()",
            "private void RefreshRawSkyReadyState()");
        var readyState = SourceContract.Extract(
            session,
            "private void RefreshRawSkyReadyState()",
            "private static SkyGeometryLayer BuildRawSkyLayer(");

        SourceContract.AssertOrder(
            render,
            "_textureCache.ResetFrameStats()",
            "var rawSkyAvailabilityChanged = RefreshRawSkyLayers();",
            "RefreshRawSkyReadyState();",
            "if (_state != BethesdaSceneViewerRenderState.Ready)",
            "_skyGeometry.Render(");
        SourceContract.AssertOrder(
            refresh,
            "candidate.AuthoredTexture.IsResident",
            "candidate.AuthoredTexture.IsReady",
            "unavailableTextureCount++;",
            "var activeLayersChanged =",
            "_skyGeometry.SetLayers(",
            "_rawSkyPendingTextureCount = pendingTextureCount;",
            "_rawSkyUnavailableTextureCount = unavailableTextureCount;");
        Assert.Contains("_rawSkyResidentLayerCount == 0", readyState, StringComparison.Ordinal);
        Assert.Contains("_rawSkyPendingTextureCount == 0", readyState, StringComparison.Ordinal);
        Assert.Contains("_rawSkyUnavailableTextureCount > 0", readyState, StringComparison.Ordinal);
        Assert.Contains("BethesdaSceneViewerRenderState.Faulted", readyState, StringComparison.Ordinal);
        Assert.Contains("BuildTerminalRawSkyFailureStatus(posed)", readyState, StringComparison.Ordinal);
        Assert.Contains("var hasRawSkyCandidates = _rawSkyCandidates.Count > 0;", session,
            StringComparison.Ordinal);
        Assert.Contains("_rawSkyClassifiedPartCount > 0", session, StringComparison.Ordinal);
        Assert.Contains("are still resolving; those layers remain withheld until resident", session,
            StringComparison.Ordinal);
        Assert.Contains("resolved unavailable and were omitted; no white placeholder was substituted", session,
            StringComparison.Ordinal);
        Assert.Contains("has no drawable layer", session, StringComparison.Ordinal);
    }

    [Fact]
    public void DepthWritingPassKeepsRenderOrderPrimaryAcrossOpaqueAndBlendKinds()
    {
        var renderer = StaticRendererSource();

        SourceContract.AssertOrder(
            renderer,
            "_depthOrdered = depthOrdered",
            ".OrderBy(static entry => entry.Draw.NativeSemantics.RenderOrder)",
            ".ThenBy(static entry => entry.Kind)",
            "foreach (var entry in _depthOrdered)",
            "RenderTransparentCore(");
        Assert.Contains("DepthDrawKind.Opaque", renderer, StringComparison.Ordinal);
        Assert.Contains("DepthDrawKind.DepthWritingBlend", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("foreach (var draw in _opaque)", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("foreach (var draw in _depthWriting)", renderer, StringComparison.Ordinal);
    }

    [Fact]
    public void PerSceneViewerUsesItsOwnNeutralDescriptorInsteadOfProcessSlotZero()
    {
        var renderer = StaticRendererSource();
        var session = SessionSource();
        var textureIndices = SourceContract.Extract(
            renderer,
            "TexIndices = new TexIndexQuad(",
            "Specular = MaterialGlowConstants12.Specular(");

        Assert.Contains("uint neutralTextureIndex", renderer, StringComparison.Ordinal);
        Assert.Contains("_neutralTextureIndex = neutralTextureIndex;", renderer, StringComparison.Ordinal);
        Assert.Contains("_textureCache.WhitePixel.BindlessIndex", session, StringComparison.Ordinal);
        Assert.Contains("submesh.ResolveAuxiliaryTextureIndex(_neutralTextureIndex)", textureIndices,
            StringComparison.Ordinal);
        var cached = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "CachedSubmesh12.cs");
        var auxiliaryIndex = SourceContract.Extract(
            cached, "    public uint ResolveAuxiliaryTextureIndex(uint fallbackIndex)", "    /// <summary>");
        SourceContract.AssertOrder(auxiliaryIndex,
            "StarfieldOpacity?.BindlessIndex ?? ClassicParallaxHeightMap?.BindlessIndex ??",
            "ClassicEnvMask?.BindlessIndex ?? SpecularMap?.BindlessIndex ??",
            "HasResidentOblivionHairLayer ? OblivionHairLayer!.BindlessIndex : fallbackIndex");
        Assert.DoesNotContain("?? 0", auxiliaryIndex, StringComparison.Ordinal);
        Assert.Contains("submesh.FourthTexture?.BindlessIndex ?? _neutralTextureIndex", textureIndices,
            StringComparison.Ordinal);
        Assert.Contains("FourthTexture => GradientMap ?? FalloutHairAniso ?? Lighting30GlowMap ?? SkyrimLightMask;", cached,
            StringComparison.Ordinal);
        Assert.DoesNotContain("?? 0", textureIndices, StringComparison.Ordinal);
    }

    [Fact]
    public void DirectModernSpecializationsAreClassifiedOnceAndFailClosedToTheUberPipeline()
    {
        var renderer = StaticRendererSource();
        var session = SessionSource();

        var classify = SourceContract.Extract(
            renderer,
            "private static OpaqueSpecializationRoute ResolveOpaqueSpecialization(",
            "private static DecodedBethesdaViewerSubmeshSemantics12 ResolveNativeSemantics(");
        foreach (var excludedAxis in new[]
                 {
                     "draw.NativeSemantics.SkyType is not null",
                     "submesh.AlphaBlend",
                     "submesh.IsDecal",
                     "submesh.DepthTestOff",
                     "NifAlphaRenderMode.AlphaToCoverage",
                     "submesh.MaterialAlphaController is not null"
                 })
        {
            Assert.Contains(excludedAxis, classify, StringComparison.Ordinal);
        }

        SourceContract.AssertOrder(
            renderer,
            "ResolveOpaqueSpecialization(",
            "_depthOrdered = depthOrdered",
            "foreach (var entry in _depthOrdered)",
            "entry.SpecializedPipeline is { } specializedPipeline",
            "_pipelines.GetDirectOpaquePipeline(");
        SourceContract.AssertOrder(
            classify,
            "ModernStandardOpaqueShaderPolicy.Resolve(in facts)",
            "TryGetDirectStarfieldDiffuseLitPso(",
            "TryGetDirectModernStandardOpaquePso(",
            "return default;");
        Assert.Contains("DescribeOpaqueSpecialization()", session, StringComparison.Ordinal);
        Assert.Contains("DirectModernStandardOpaqueRequested", renderer, StringComparison.Ordinal);
        Assert.Contains("DirectModernStandardOpaqueAvailable", renderer, StringComparison.Ordinal);
        Assert.Contains("DirectStarfieldDiffuseLitRequested", renderer, StringComparison.Ordinal);
        Assert.Contains("DirectStarfieldDiffuseLitOpaqueAvailable", renderer, StringComparison.Ordinal);
        Assert.Contains("eligible opaque part(s) use the direct", renderer, StringComparison.Ordinal);
    }

    private static string StaticRendererSource()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerStaticRenderer12.cs");
    }

    [Fact]
    public void ViewerRetainsNativeAlphaToCoverageSemanticsAndHasAnExplicitSingleSampleFallback()
    {
        var decoder = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerSceneDecoder12.cs");
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerStaticRenderer12.cs");
        var pipelines = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferencePipelineFactory12.cs");

        Assert.Contains("NifAlphaRenderMode NativeAlphaRenderMode", decoder, StringComparison.Ordinal);
        Assert.Contains("NifAlphaClassifier.Classify(source, null).RenderMode", decoder,
            StringComparison.Ordinal);
        Assert.Contains("_pipelines.GetDirectAlphaToCoveragePipeline", renderer, StringComparison.Ordinal);
        Assert.Contains("submesh.IsDecal,\n                    submesh.DepthTestOff)", renderer,
            StringComparison.Ordinal);
        Assert.Contains("if (nativeAlphaToCoverage && submesh.AlphaTest)", renderer,
            StringComparison.Ordinal);
        Assert.Contains("alphaState.X = submesh.AlphaTestThreshold;", renderer,
            StringComparison.Ordinal);
        Assert.Contains("_alphaToCoverageFallbackCount", renderer, StringComparison.Ordinal);
        var recipe = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferencePipelineRecipe12.cs");
        Assert.Contains("AlphaToCoverageEnable = state.AlphaToCoverage", recipe, StringComparison.Ordinal);
        Assert.Contains("AlphaToCoverageAvailable = _gpu.SceneSampleCount > 1", pipelines,
            StringComparison.Ordinal);
        Assert.Contains("(true, true, true) => DirectOpaqueDoubleDecalNoDepthA2CPso", pipelines,
            StringComparison.Ordinal);
        Assert.Contains("(false, true, false) => DirectOpaqueBackDecalA2CPso", pipelines,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CurrentPoseTintSeamsAndControllerTimeAreMaterializedBeforeUpload()
    {
        var pose = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerScenePoseMaterializer12.cs");
        var session = SessionSource();

        SourceContract.AssertOrder(
            pose,
            "SkinCurrentPose(scene, partIndex, part.Name, skin, vertices, modelBasis, initialWorlds)",
            "ApplyNativeTint(",
            "var stitchedVertexCount = ApplyBoundaryStitchGroups(",
            "var posedBounds = ResolveAggregateBounds(",
            "new DecodedNifMesh12(");
        Assert.Contains("NifSkinningMath.ApplySkinningPositionsDqs(", pose, StringComparison.Ordinal);
        Assert.Contains("(vertices[index].VertexColorRgba & 0xFF000000u) | 0x00FFFFFFu", pose,
            StringComparison.Ordinal);
        Assert.Contains("submesh.StarfieldMaterialColor.IsVertexLerp", pose, StringComparison.Ordinal);
        Assert.Contains("return effectTint * encoded;", pose, StringComparison.Ordinal);
        Assert.Contains("EffectTintSpecified = source.EffectTintSpecified ||", pose,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            session,
            "_posedScene = BethesdaViewerScenePoseMaterializer12.Materialize(_decodedScene);",
            "scene.Bounds = _posedScene.Bounds;",
            "BuildGpuScene();");
        SourceContract.AssertOrder(
            session,
            "_elapsedSeconds += deltaSeconds;",
            "RenderDepthWriting(",
            "_elapsedSeconds,",
            "RenderTransparent(");
    }

    [Fact]
    public void NativeAnimationUsesSnapshottedClipsAtomicUploadsAndSharedAccessibleControls()
    {
        var session = SessionSource();
        var animatedPose = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerAnimatedPose12.cs");
        var browser = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "NifBrowserService.cs");
        var control = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "BethesdaSceneViewer",
            "BethesdaSceneViewerControl.Animation.cs");
        var kfBinder = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Viewer",
            "BethesdaViewerKfAnimationBinder.cs");
        var xaml = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "BethesdaSceneViewer",
            "BethesdaSceneViewerControl.xaml");
        var lifecycle = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "BethesdaSceneViewer",
            "BethesdaSceneViewerControl.Lifecycle.cs");

        SourceContract.AssertOrder(
            session,
            "_decodedScene = BethesdaViewerSceneDecoder12.Decode(scene);",
            "_animationClipNames = _decodedScene.AnimationClips",
            "_posedScene = BethesdaViewerScenePoseMaterializer12.Materialize(_decodedScene);");
        Assert.Contains("_decodedScene.AnimationClips[_selectedAnimationClipIndex]", session,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            SourceContract.Extract(
                session,
                "private void ConfigureAnimationPlayer()",
                "private void ClearAnimatedVertexBufferViews()"),
            "ClearAnimatedVertexBufferViews();",
            "_animatedPose = null;",
            "new BethesdaViewerAnimatedPose12(");
        SourceContract.AssertOrder(
            SourceContract.Extract(
                session,
                "public void Render(in BethesdaSceneViewerFrame12 frame)",
                "public void Dispose()"),
            "animatedPose.Update(",
            "RefreshRawSkyLayers();",
            "RenderDepthWriting(");

        Assert.Contains("BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(", animatedPose,
            StringComparison.Ordinal);
        Assert.Contains("out var upload,", animatedPose, StringComparison.Ordinal);
        Assert.DoesNotContain("RingAllocation[]", animatedPose, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            animatedPose,
            "if (!ring.TryAllocate(",
            "part.WorkingVertices.AsSpan().CopyTo(destination);",
            "part.CachedSubmesh.AnimatedVertexBufferView = new VertexBufferView");

        SourceContract.AssertOrder(
            browser,
            "NifNodeKeyframeTrackCollector.Collect(",
            "embedded node animation",
            "if (animation is null)",
            "NifControllerSequenceTrackCollector.Collect(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "NifNodeKeyframeTrackCollector.Collect(parsedData, parsedNif, true)", browser);

        Assert.Contains("AnimationPlayPauseButton_Click", control, StringComparison.Ordinal);
        Assert.Contains("AnimationPlayPauseIcon.Glyph", control, StringComparison.Ordinal);
        Assert.Contains("private const string AnimationPlayGlyph = \"\\uE768\";", control,
            StringComparison.Ordinal);
        Assert.Contains("private const string AnimationPauseGlyph = \"\\uE769\";", control,
            StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AnimationPlayPauseIcon\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Glyph=\"&#xE769;\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("&#x23F8;", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u23F8", control, StringComparison.Ordinal);
        Assert.Contains("AnimationLoadKfButton_Click", control, StringComparison.Ordinal);
        Assert.Contains("BethesdaViewerKfAnimationBinder.ParseAndBind(data, targetScene, file.Name)", control,
            StringComparison.Ordinal);
        Assert.Contains("NifControllerSequenceNameTrackReader.ReadAll(data, nif)", kfBinder,
            StringComparison.Ordinal);
        Assert.Contains("BethesdaViewerNameTargetedAnimationAdapter.TryCreateClip(", kfBinder,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            control,
            "var firstAppendedClipIndex = targetScene.AnimationClips.Count;",
            "targetScene.AnimationClips.Add(clip with { Name = uniqueName });",
            "ReloadSessionAfterAnimationMutation(targetScene, firstAppendedClipIndex)",
            "_renderSession.SetScene(null);",
            "_renderSession.SetScene(targetScene);",
            "_renderSession.SelectAnimationClip(preferredClipIndex);");
        Assert.Contains("AnimationClipComboBox_SelectionChanged", control, StringComparison.Ordinal);
        Assert.Contains("AnimationTimeline_ValueChanged", control, StringComparison.Ordinal);
        Assert.Contains("TimeSpan.FromMilliseconds(100)", control, StringComparison.Ordinal);
        var resources = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        foreach (var resourceId in new[]
                 { "Viewer_AnimationClip", "Viewer_AnimationTimeline", "Viewer_LoadKf", "Viewer_AnimationLoadStatus" })
        {
            Assert.Contains($"l10n:RuntimeLocalization.Uid=\"{resourceId}\"", xaml, StringComparison.Ordinal);
            Assert.Contains($"name=\"{resourceId}.AutomationProperties.Name\"", resources, StringComparison.Ordinal);
        }
        Assert.Contains("Viewport.IsEffectivelyVisible()", lifecycle, StringComparison.Ordinal);
        Assert.DoesNotContain("CompositionTarget.Rendering", lifecycle, StringComparison.Ordinal);
        var sharedViewport = SourceContract.ReadSource("shared", "Multitool.Shared", "src",
            "Slfx77.Multitool.WinUI", "Rendering", "NativeViewport.cs");
        Assert.Contains("CompositionTarget.Rendering -= OnRendering", sharedViewport, StringComparison.Ordinal);
    }
}
