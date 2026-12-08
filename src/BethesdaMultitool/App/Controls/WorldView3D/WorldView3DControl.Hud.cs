using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Games;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    // Auto-dismiss timer for transient notifications (e.g. "not a teleport door"). Persistent status
    // (load progress, fatal-init errors) passes autoDismiss=false and stays until HideStatus().
    private DispatcherTimer? _statusDismissTimer;

    private void UpdateHud(int visible, int total, int visibleWater, int visibleReferences, int visibleNavMesh,
        string? skyPreviewLabel)
    {
        if (!_hudHidden && StatusOverlay.Visibility != Visibility.Visible && HudPanel.Visibility != Visibility.Visible)
        {
            HudPanel.Visibility = Visibility.Visible;
        }

        var now = Stopwatch.GetTimestamp();
        if (_lastHudUpdateTimestamp != 0 &&
            Stopwatch.GetElapsedTime(_lastHudUpdateTimestamp, now).TotalMilliseconds < HudUpdateIntervalMilliseconds)
        {
            return;
        }

        _lastHudUpdateTimestamp = now;

        var mode = _controller.Mode == CameraMode.Walk ? "walk" : "fly";
        // Time-of-day readout — the slider drives _gameHour; show it as HH:MM.
        var hour = (int)_gameHour;
        var minute = (int)((_gameHour - hour) * 60f);
        var pacing = _performanceSampler.Snapshot();
        var pacingText = pacing.SampleCount == 0
            ? "-- fps"
            : $"{pacing.MedianFps:0} fps · p99 {pacing.Percentile99Milliseconds:0.0} ms";
        var pointerHint = ProjectionActive ? "Drag pan · Shift+drag rotate" : "Drag look";
        var text = pacingText +
            $" · {visible}/{total} cells · {visibleReferences} objects · {mode} · {hour:00}:{minute:00}\n" +
            pointerHint + " · Click an object to inspect / repeat to cycle · Esc clear · F1 shortcuts";

        if (skyPreviewLabel is not null) text += "\n" + skyPreviewLabel;
        if (_gpu12 is null) text += "\nD3D12 unavailable";

        if (_showFrameStats)
        {
            var backend = _gpu12 is not null ? $"D3D12 {_gpu12.FeatureLevel}" : "D3D12 unavailable";
            // A disabled reference pass has no current result; retained renderer counters are stale.
            var belowWaterBlendedDraws = _showReferences ? _references?.LastBelowWaterBlendedDraws ?? 0 : 0;
            var partitionedBlendedCandidates = _showReferences ? _references?.LastPartitionedBlendedCandidates ?? 0 : 0;
            text += $"\n[{backend}]";
            if (pacing.SampleCount > 0)
                text += $" · median {pacing.MedianMilliseconds:0.0} ms · 1% low {pacing.OnePercentLowFps:0} fps";
            text += $" · nav {visibleNavMesh} · lights {_framePlacedLights.Count}" +
                    $" · submerged {belowWaterBlendedDraws}/{partitionedBlendedCandidates}\n" +
                    $"pos ({_camera.Position.X:0}, {_camera.Position.Y:0}, {_camera.Position.Z:0})" +
                    $" · yaw {NormalizedYawDegrees():0}° · pitch {_camera.Pitch * (180f / MathF.PI):0}°" +
                    $" · speed {_controller.MoveSpeed:0} · distance {_renderDistance / _cellSize:0.#} cells";
        }

        if (_memoryDistanceAdaptationEnabled && !ProjectionActive && _fullDetailMemoryPolicy.IsLimited)
        {
            text += "\n" + Localization.Strings.GetFormat("WorldView_MemoryLimit",
                (_renderDistance / _cellSize).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture));
        }

        // The Fallout 76 ground's memory step (addendum B10): under the same conditions, while the grids draw.
        if (_memoryDistanceAdaptationEnabled && !ProjectionActive && _terrainClipmapLiveFrameDrawn &&
            _groundDetailMemoryPolicy.IsLimited)
        {
            var groundCells = _groundDetailMemoryPolicy.EffectiveCells;
            text += "\n" + Localization.Strings.GetFormat("WorldView_GroundMemoryLimit",
                groundCells.ToString("0", System.Globalization.CultureInfo.CurrentCulture));
        }

        // Draw-cap signal: when a dense frame can't fit every per-draw CB in the shared ring slot,
        // the renderer skips the overflow (instead of throwing + blanking the scene). Surface it so
        // the soft cap is visible — raise FALLOUT_VIEWER_RING_BUFFER_MB if this is persistently > 0.
        var truncatedDraws = _showReferences
            ? _references?.LastFrameDrawsTruncated ?? 0
            : 0;
        if (truncatedDraws > 0)
        {
            var ringTotalMib = _ringBuffer12 is not null ? _ringBuffer12.BytesPerFrame / (1024.0 * 1024.0) : 0;
            text += $"\n⚠ DRAW-CAP: {truncatedDraws} draws skipped this frame " +
                    $"(ring {ringTotalMib:0}MiB full — raise FALLOUT_VIEWER_RING_BUFFER_MB)";
        }

        // A dead reference pipeline means terrain still draws while every placed object silently
        // vanishes — indistinguishable from an empty cell. Keep the reason on screen rather than
        // only in the log (a transient ShowStatus would be overwritten by the worldspace load).
        if (_data?.UnwatchedAssetRoots.Count > 0)
            text += "\nAsset watching unavailable; reload to refresh.";

        if (_referencePipelineInitError is { Length: > 0 } referenceError)
        {
            text += $"\n⚠ PLACED OBJECTS UNAVAILABLE: {referenceError}";
        }

        if (_showFrameStats && _showTerrain && _terrain is not null)
        {
            // In a frame that drew the ground grids the near renderer did not run: its counters are retained, not
            // current, so they are not shown (review K25-4). The grids' own line follows.
            if (!_terrainClipmapLiveFrameDrawn)
            {
                var stats = _terrain.LastStats;
                text +=
                    $"\nstats cand:{stats.VisibleCandidates} draw:{stats.TerrainDraws} " +
                    $"up:{stats.NewUploads} texMiss:{stats.TextureCacheMisses} " +
                    $"water:{visibleWater} cpu:{stats.CpuFrameMilliseconds:0.0}ms";
            }
        }

        // The Fallout 76 ground grids (FO76-CLIPMAP-DRAW design 6.2): only while the last live frame drew them (null
        // field for every other game; a projection frame or hidden terrain leaves their counters retained, not
        // current). "Ground: 5 grids" at the game's width, "Ground: full to N cells" above it, then the levels
        // pending, the patches the live color pass drew and the far value its cut took ("BMT's far plane", 5.7).
        if (_terrainClipmapLiveFrameDrawn && _terrainClipmap is { IsLoaded: true } terrainClipmap)
        {
            var ground = terrainClipmap.Level0Width > Core.WorldData.Detail.GroundDetail.GameLevel0Width
                ? $"full to {terrainClipmap.Level0Width / Core.WorldData.Detail.GroundDetail.TexelsPerCell} cells"
                : $"{terrainClipmap.DrawnLevelCount} grids";
            text += $"\nGround: {ground}, {terrainClipmap.LastStats.TerrainClipmapLevelsPending} pending, " +
                    $"{terrainClipmap.LastStats.TerrainDraws} patches, far {terrainClipmap.LastFarPlane:N0}";
        }

        // Reference stats are independent of Terrain; hiding LAND must not hide a current Meshes
        // diagnostic, and hiding Meshes must not display the renderer's retained prior frame.
        if (_showFrameStats && _showReferences && _references is not null)
        {
            var rstats = _references.LastStats;
            text +=
                $"\nrefs cand:{rstats.ReferenceCandidates} drawn:{rstats.ReferenceDrawn} " +
                $"sub:{rstats.ReferenceSubmeshDraws} batch:{rstats.ReferenceBatches} inst:{rstats.ReferenceInstances} " +
                $"instDraw:{rstats.ReferenceInstancedDraws} blendDraw:{rstats.ReferenceBlendedDraws} " +
                $"opaque:{rstats.ReferenceOpaqueActiveDraws}/{rstats.ReferenceOpaqueSurvivingDraws} " +
                $"pso:{rstats.ReferenceOpaqueUniquePsos}/{rstats.ReferenceOpaquePsoTransitions} " +
                $"lanes:{rstats.ReferenceOpaqueOrdinaryDraws}/{rstats.ReferenceOpaqueDecalDraws}/" +
                $"{rstats.ReferenceOpaqueGrassCutoutDraws}/{rstats.ReferenceOpaqueGrassDepthWriteDraws} " +
                $"srvBinds:{rstats.ReferenceSrvBinds} meshMiss:{rstats.ReferenceMeshCacheMisses} " +
                $"qDec:{rstats.ReferenceQueuedDecodes} actDec:{rstats.ReferenceActiveDecodes} " +
                $"texPend:{rstats.ReferenceTexturePending} " +
                $"cpuHit:{rstats.ReferenceCpuDecodedMeshCacheHits} bcTex:{rstats.ReferenceCompressedTextureUploads} rgbaTex:{rstats.ReferenceRgbaTextureUploads} " +
                $"cull:{rstats.ReferenceCullMilliseconds:0.0} batch:{rstats.ReferenceBatchBuildMilliseconds:0.0} " +
                $"cpu:{rstats.CpuFrameMilliseconds:0.0} opaque:{rstats.ReferenceOpaqueSubmissionMilliseconds:0.0} " +
                $"blend:{rstats.ReferenceBlendedSubmissionMilliseconds:0.0}ms";
        }

        if (!string.Equals(_lastHudText, text, StringComparison.Ordinal))
        {
            _lastHudText = text;
            HudText.Text = text;
        }

        if (!_hudHidden && StatusOverlay.Visibility != Visibility.Visible)
        {
            HudPanel.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Camera yaw in display degrees, wrapped to [0, 360).</summary>
    private float NormalizedYawDegrees()
    {
        var yawDegrees = _camera.Yaw * (180f / MathF.PI) % 360f;
        return yawDegrees < 0f ? yawDegrees + 360f : yawDegrees;
    }

    /// <summary>
    ///     Copies the current camera pose to the clipboard as ready-to-run
    ///     <c>BethesdaRendererProfiler --capture-frame</c> arguments, so a spot found in the live
    ///     viewer can be replayed headlessly (bug repros, A/B captures). The mapping is 1:1 with the
    ///     profiler's aimed-capture path: center-x/y/z are raw world units into
    ///     <c>Profiler_SetCameraPose</c>, yaw/pitch are degrees × π/180 into the camera's
    ///     radian fields (pitch positive looks up). FOV (--capture-fov) and the live panel size
    ///     (--capture-width/height) are emitted too so the replay matches the on-screen zoom + aspect —
    ///     omitting them silently reframed the capture at the profiler's 60° / default-size defaults,
    ///     which looked like a different camera angle. The profiler text remains the exact clipboard
    ///     prefix; a game-specific console teleport block (or an explicit unsupported explanation) is
    ///     appended. Also logged, in case the clipboard is lost.
    /// </summary>
    private void CopyCameraPoseToClipboard()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var yawDegrees = NormalizedYawDegrees();
        var pitchDegrees = _camera.Pitch * (180f / MathF.PI);
        // FOV and the panel aspect are NOT part of the camera position/orientation, but they change the
        // apparent framing — a capture that omits them (the profiler's 60° / 1.6:1 defaults) reproduces
        // the same look direction at a different zoom/width, which reads as "the angle isn't the same".
        // Emit both so a replayed pose matches what the live viewer showed.
        var fovDegrees = _camera.FovYRadians * (180f / MathF.PI);
        var panelW = (int)Math.Round(RenderPanel.ActualWidth);
        var panelH = (int)Math.Round(RenderPanel.ActualHeight);
        var sizeArg = panelW > 0 && panelH > 0
            ? string.Format(inv, " --capture-width {0} --capture-height {1}", panelW, panelH)
            : string.Empty;

        // Interior captures target the cell; exterior captures target the worldspace by EditorID.
        string target;
        if (_selectedInterior is { } interior)
        {
            var cellId = string.IsNullOrEmpty(interior.EditorId)
                ? string.Format(inv, "0x{0:X8}", interior.FormId)
                : interior.EditorId;
            target = string.Format(inv, "--capture-interior {0}", cellId);
        }
        else
        {
            target = string.Format(
                inv, "--capture-worldspace-name {0}", Profiler_SelectedWorldspaceEditorId ?? "(none)");
        }

        var weather = !_weatherSelectionIsClimateDefault && _selectedWeather?.EditorId is { Length: > 0 } w
            ? string.Format(inv, " --capture-weather {0}", w)
            : string.Empty;

        var pose = string.Format(
            inv,
            "{0} --capture-center-x {1:0.#} --capture-center-y {2:0.#} --capture-z {3:0.#} " +
            "--capture-yaw {4:0.#} --capture-pitch {5:0.#} --capture-fov {6:0.#} " +
            "--capture-hour {7:0.##}{8}{9}",
            target,
            _camera.Position.X,
            _camera.Position.Y,
            _camera.Position.Z,
            yawDegrees,
            pitchDegrees,
            fovDegrees,
            _gameHour,
            weather,
            sizeArg);

        var game = _data?.Game ?? BethesdaGame.Unknown;
        // TES3 CELL NAME is the console target and is retained as FullName. Later games require the
        // EditorID; never feed their localized display name (or our synthetic FormID fallback) to COC.
        var interiorConsoleTarget = game == BethesdaGame.Morrowind
            ? _selectedInterior?.FullName
            : _selectedInterior?.EditorId;
        var teleport = InGameTeleportCommandFormatter.Format(new InGameTeleportRequest(
            game,
            _camera.Position,
            yawDegrees,
            pitchDegrees,
            _selectedInterior is not null,
            interiorConsoleTarget,
            Profiler_SelectedWorldspaceEditorId,
            _cellSize));
        var clipboardText = InGameTeleportCommandFormatter.AppendToProfilerPose(pose, teleport);

        ClipboardHelper.CopyText(clipboardText);
        Log.Info("[CameraPose] {0}", pose);
        Log.Info("[CameraTeleport] {0}", teleport.Text);
        ShowStatus("Camera pose and teleport help copied.", autoDismiss: true);
    }

    private void HudToggleButton_Changed(object sender, RoutedEventArgs e)
    {
        _hudHidden = (sender as ToggleButton)?.IsChecked != true;
        // Fires DURING XAML load: IsChecked="True" raises Checked as the markup assigns it, and the
        // toggle now sits in the toolbar, which the parser builds BEFORE the viewport panels below
        // it. The x:Name fields for those are still null at that point, and the exception thrown
        // out of a property assignment surfaces only as "Failed to assign to property
        // ToggleButton.IsChecked" — so guard rather than reorder the markup. ApplyHudVisibility on
        // the next HUD update reconciles whatever this call skipped.
        if (HudPanel is null || StatusOverlay is null) return;
        HudPanel.Visibility = !_hudHidden && StatusOverlay.Visibility != Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ShowStatus(string message, bool autoDismiss = false)
    {
        StatusOverlay.Text = message;
        StatusOverlay.Visibility = Visibility.Visible;
        HudPanel.Visibility = Visibility.Collapsed;

        // A new status (transient or persistent) cancels any pending auto-dismiss so a stale timer
        // can't hide a later persistent message (e.g. a door warning's timer hiding "Loading…").
        _statusDismissTimer?.Stop();
        if (autoDismiss)
        {
            _statusDismissTimer ??= CreateStatusDismissTimer();
            _statusDismissTimer.Start();
        }
    }

    private DispatcherTimer CreateStatusDismissTimer()
    {
        // Short dismiss: these are transient hints ("Selected object is not a teleport door"); the
        // former 4-second interval read as a lingering error banner (part9 feedback).
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            _statusDismissTimer?.Stop();
            if (StatusOverlay.Visibility == Visibility.Visible)
            {
                HideStatus();
            }
        };
        return timer;
    }

    private void HideStatus()
    {
        _statusDismissTimer?.Stop();
        StatusOverlay.Visibility = Visibility.Collapsed;
        HudPanel.Visibility = _hudHidden ? Visibility.Collapsed : Visibility.Visible;
        _lastHudUpdateTimestamp = 0;
    }
}
