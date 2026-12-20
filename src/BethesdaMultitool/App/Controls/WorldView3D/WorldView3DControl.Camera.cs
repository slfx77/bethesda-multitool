using System.Numerics;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    /// <summary>
    ///     Captures the current location + selection as a <see cref="WorldViewFocus" /> so the 2D map can
    ///     resume at the visible ground point when switching views, including the loaded interior.
    /// </summary>
    internal WorldViewFocus CaptureViewFocus()
    {
        var pos = ProjectionActive ? _projectionFocus : PerspectiveViewCenter();
        if (_selectedInterior is { } interior)
        {
            return new WorldViewFocus(-1, true, interior, pos.X, pos.Y, _selectedReference, CellList.SortMode);
        }

        return new WorldViewFocus(
            WorldspaceComboBox.SelectedIndex, false, null, pos.X, pos.Y, _selectedReference, CellList.SortMode);
    }

    /// <summary>
    ///     Resumes the view at a <see cref="WorldViewFocus" /> captured from the 2D map: switches to the
    ///     same worldspace synchronously (no camera reset), moves the camera to the shared world XY
    ///     (preserving its height + look angle), and restores the selection + cell-list sort. Interiors
    ///     load the captured cell.
    /// </summary>
    internal void ApplyViewFocus(WorldViewFocus focus)
    {
        if (_data is null) return;
        ApplyInteriorSortMode(focus.SortMode);

        if (focus.IsInterior && focus.InteriorCell is { } interior)
        {
            if (_selectedInterior?.FormId != interior.FormId) NavigateToCell(interior);
            ApplySharedCenter(focus);
            SelectObject(focus.Selected);
            return;
        }

        if (focus.WorldspaceComboIndex >= 0 && focus.WorldspaceComboIndex <= _data.Worldspaces.Count)
        {
            // index < Count → a worldspace; index == Count → the unlinked-exterior tail (FormId null).
            var worldspaceFormId = focus.WorldspaceComboIndex < _data.Worldspaces.Count
                ? (uint?)_data.Worldspaces[focus.WorldspaceComboIndex].FormId
                : null;
            if (EnsureActiveExteriorWorldspace(worldspaceFormId))
            {
                ApplySharedCenter(focus);
            }
        }

        SelectObject(focus.Selected);
    }

    private void ApplySharedCenter(WorldViewFocus focus)
    {
        var groundZ = ProjectionActive && _selectedInterior is not null
            ? _projectionFocus.Z : GroundHeightAt(focus.WorldX, focus.WorldY);
        var center = _camera.ViewCenterAtHeight(groundZ);
        _camera.Position += new Vector3(focus.WorldX - center.X, focus.WorldY - center.Y, 0f);
        if (ProjectionActive)
        {
            _projectionFocus = new Vector3(focus.WorldX, focus.WorldY, groundZ);
        }
    }

    private float GroundHeightAt(float x, float y)
    {
        if (_selectedInterior is not null) return _camera.Position.Z - _controller.EyeHeight;
        return _cellGridLookup is null ? 0f : TerrainHeightSampler.Sample(_cellGridLookup, x, y, _data?.RenderCache, _cellSize) ?? 0f;
    }

    /// <summary>Frames a named TES3 exterior place at settlement scale.</summary>
    internal bool TryFrameMorrowindPlace(float x, float y)
    {
        if (_data?.Game != BethesdaGame.Morrowind || !float.IsFinite(x) || !float.IsFinite(y) ||
            !EnsureActiveExteriorWorldspace(WorldspaceRecord.Tes3SyntheticExteriorFormId)) return false;

        _pendingReferenceFrame = null;
        HideInteriorBrowser();
        SetCameraMode(CameraMode.Fly);
        var ground = GroundHeightAt(x, y);
        var south = y - _cellSize * 0.35f;
        var eyeZ = MathF.Max(ground, GroundHeightAt(x, south)) + _cellSize * 0.22f;
        _camera.Position = new Vector3(x, south, eyeZ);
        _camera.Yaw = 0f;
        _camera.Pitch = -MathF.Atan2(eyeZ - ground, y - south);
        if (ProjectionActive)
        {
            _projectionFocus = new Vector3(x, y, ground);
            _orthoHalfHeight = Math.Clamp(_cellSize / 4f, MinOrthoHalfHeight, MaxOrthoHalfHeight);
        }
        SelectObject(null);
        return true;
    }

    private Vector3 PerspectiveViewCenter()
    {
        var center = _camera.ViewCenterAtHeight(GroundHeightAt(_camera.Position.X, _camera.Position.Y));
        return _selectedInterior is not null ? center : _camera.ViewCenterAtHeight(GroundHeightAt(center.X, center.Y));
    }

    // The CellListControl owns the sort state + combo; its setter syncs both and re-sorts in place.
    private void ApplyInteriorSortMode(CellSortMode mode) => CellList.SortMode = mode;

    private PendingReferenceFrame? _pendingReferenceFrame;

    private sealed record PendingReferenceFrame(
        PlacedReference Reference, uint MeshId, int SceneGeneration,
        Vector3 Position, float Yaw, float Pitch, float Fov, CameraMode CameraMode,
        ProjectionMode ProjectionMode, Vector3 ProjectionFocus, float Azimuth, float OrthoHalfHeight);

    // A cold actor initially has only the placement fallback. Once its assembled mesh is resident,
    // finish this navigation once, provided the user has not moved or selected another scene/object.
    private void CompletePendingReferenceFrame()
    {
        if (_pendingReferenceFrame is not { } pending) return;
        if (pending.SceneGeneration != _sceneSelectionGeneration ||
            !ReferenceEquals(pending.Reference, _selectedReference) ||
            pending.Position != _camera.Position || pending.Yaw != _camera.Yaw || pending.Pitch != _camera.Pitch ||
            pending.Fov != _camera.FovYRadians || pending.CameraMode != _controller.Mode ||
            pending.ProjectionMode != _projectionMode || pending.ProjectionFocus != _projectionFocus ||
            pending.Azimuth != _azimuthDeg || pending.OrthoHalfHeight != _orthoHalfHeight)
        {
            _pendingReferenceFrame = null;
            return;
        }

        if (_references is null || !_references.TryGetMeshLocalBounds(pending.MeshId, out var min, out var max) || min == max)
            return;
        _pendingReferenceFrame = null;
        NavigateToObject(pending.Reference);
    }

    /// <summary>
    ///     Frames a reference in its owning scene without changing authored visibility or renderer
    ///     eligibility. The caller owns the inspector event; unavailable meshes retain fallback
    ///     framing. Framing does not promise an unobstructed view through a room.
    /// </summary>
    internal void NavigateToObject(PlacedReference obj)
    {
        _pendingReferenceFrame = null;
        if (_data is null || !_data.PlacedRefs.TryGetCell(obj.FormId, out var cell)) return;
        if (!float.IsFinite(obj.X) || !float.IsFinite(obj.Y) || !float.IsFinite(obj.Z) ||
            !float.IsFinite(obj.RotX) || !float.IsFinite(obj.RotY) || !float.IsFinite(obj.RotZ) ||
            !float.IsFinite(obj.Scale)) return;

        var center = new Vector3(obj.X, obj.Y, obj.Z);
        var scale = obj.DrawnScale > 0f ? obj.DrawnScale : 1f;
        var radius = RenderableReference.SelectionFallbackRadiusFor(_cellSize) * scale;
        Vector3? localMin = null;
        Vector3? localMax = null;
        var renderable = RenderableReference.TryBuild(obj, game: _data.Game, actorCatalog: _data.ActorCatalog);
        if (obj.Bounds is { IsDegenerate: false } bounds)
        {
            localMin = new Vector3(bounds.X1, bounds.Y1, bounds.Z1);
            localMax = new Vector3(bounds.X2, bounds.Y2, bounds.Z2);
        }
        else if (_references is not null && renderable is { } framed &&
                 _references.TryGetMeshLocalBounds(framed.MeshId, out var meshMin, out var meshMax) &&
                 meshMin != meshMax)
        {
            localMin = meshMin;
            localMax = meshMax;
        }

        if (localMin is { } min && localMax is { } max)
        {
            var world = PlacedReferenceTransform.ComposeWorldMatrix(
                obj.X, obj.Y, obj.Z, obj.RotX, obj.RotY, obj.RotZ, obj.DrawnScale);
            center = Vector3.Transform((min + max) * 0.5f, world);
            radius = (max - min).Length() * 0.5f * scale;
        }

        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radius) || radius <= 0f) return;
        var interior = cell.GridX is not int || cell.GridY is not int;
        if (interior)
        {
            if (!EnsureActiveInteriorCell(cell.FormId)) return;
        }
        else
        {
            var index = _data.ExteriorWorldspaceIndex(cell);
            if (index < 0 || !EnsureActiveExteriorWorldspace(index < _data.Worldspaces.Count ? _data.Worldspaces[index].FormId : null)) return;
        }
        HideInteriorBrowser();

        // Use the tighter viewport angle so a narrow inspection pane cannot crop the framed bounds.
        var aspect = (float)(Math.Max(1d, RenderPanel.ActualWidth) / Math.Max(1d, RenderPanel.ActualHeight));
        var halfFov = Math.Clamp(_camera.FovYRadians * 0.5f, 0.05f, 1.5f);
        var limitingAngle = MathF.Min(halfFov, MathF.Atan(MathF.Tan(halfFov) * aspect));
        var distance = MathF.Max(radius * 1.15f / MathF.Sin(limitingAngle), radius + _camera.NearPlane * 2f);
        if (!float.IsFinite(distance)) return;
        SetCameraMode(CameraMode.Fly);
        _camera.Yaw = 0f;
        _camera.Pitch = -MathF.PI / 12f;
        _camera.Position = center - _camera.Forward * distance;
        if (ProjectionActive)
        {
            _projectionFocus = center;
            _orthoHalfHeight = Math.Clamp(radius * 1.15f / MathF.Min(1f, aspect), MinOrthoHalfHeight, MaxOrthoHalfHeight);
        }

        SelectObject(obj);
        if (localMin is null && renderable is { } pending)
            _pendingReferenceFrame = new PendingReferenceFrame(obj, pending.MeshId, _sceneSelectionGeneration,
                _camera.Position, _camera.Yaw, _camera.Pitch, _camera.FovYRadians, _controller.Mode,
                _projectionMode, _projectionFocus, _azimuthDeg, _orthoHalfHeight);
    }

    /// <summary>
    ///     Navigates the 3D scene to a specific cell — the 3D counterpart of
    ///     <see cref="WorldMapControl.NavigateToCell" />, used when a door-destination / linked-cell
    ///     link is clicked while the 3D view is the active one. Interiors load as a single-cell scene;
    ///     exteriors select the parent worldspace (when it isn't already shown) and frame the camera on
    ///     the cell's grid position.
    /// </summary>
    internal void NavigateToCell(CellRecord cell, (Vector3 pos, float yaw)? warpPose = null)
    {
        _pendingReferenceFrame = null;
        if (_data is null) return;

        // Interiors have no grid coords — same single-cell load path as a cell-browser pick.
        if (cell.GridX is not int || cell.GridY is not int)
        {
            var selectionGeneration = BeginSceneSelection();
            _pendingNavigateCell = null;
            _pendingNavigateWarpPose = null;
            _selectedInterior = cell;
            _suppressWorldspaceSelectionEvent = true;
            WorldspaceComboBox.SelectedIndex = -1;
            _suppressWorldspaceSelectionEvent = false;
            HideInteriorBrowser();
            TryBuildCellGrid();
            if (warpPose is { } pose) ApplyWarpPose(pose);
            else ResetCameraToInteriorBounds(cell);
            RefreshAtmosphereForCurrentWorldspace();
            MarkSceneSelectionReady(selectionGeneration);
            HideStatus();
            return;
        }

        // Exterior: switch to the parent worldspace if we're not already showing it (or we're in
        // interior mode). The async SelectionChanged handler rebuilds the grid and would reset the
        // camera to the worldspace centroid, so stash the target (and any warp pose) for it to
        // re-frame on instead.
        var wsIndex = _data.ExteriorWorldspaceIndex(cell);
        if (wsIndex >= 0 && (wsIndex != WorldspaceComboBox.SelectedIndex || _selectedInterior is not null))
        {
            _pendingNavigateCell = cell;
            _pendingNavigateWarpPose = warpPose;
            WorldspaceComboBox.SelectedIndex = wsIndex;
            return;
        }

        // Already showing the right exterior worldspace — just move the camera.
        if (warpPose is { } p) ApplyWarpPose(p);
        else CenterCameraOnCell(cell);
    }

    /// <summary>
    ///     Places the camera at a door's XTEL arrival pose: standing at the teleport point, looking
    ///     level along the recorded yaw (first-person). The next walk-mode <c>SnapToGround</c> corrects
    ///     Z to the actual floor beneath the arrival X/Y.
    /// </summary>
    private void ApplyWarpPose((Vector3 pos, float yaw) pose)
    {
        _camera.Position = pose.pos;
        _camera.Yaw = pose.yaw;
        _camera.Pitch = 0f;
        if (ProjectionActive) _projectionFocus = new Vector3(pose.pos.X, pose.pos.Y, pose.pos.Z - _controller.EyeHeight);
    }

    /// <summary>
    ///     Enter-key handler: if the current selection is a teleport door, navigates to its destination
    ///     cell and places the camera at the door's XTEL arrival pose. Brief status (no-op) when nothing
    ///     is selected or the selection carries no teleport link.
    /// </summary>
    private void WarpToSelectedDoor()
    {
        if (_data is null) return;
        if (_selectedReference is not { } door)
        {
            ShowStatus("No object selected — pick a door first (click, or press E in walk mode).", autoDismiss: true);
            return;
        }

        if (door.DestinationCellFormId is not uint destFormId ||
            !_data.CellByFormId.TryGetValue(destFormId, out var destCell))
        {
            ShowStatus("Selected object is not a teleport door.", autoDismiss: true);
            return;
        }

        // XTEL position is the arrival point in the destination cell's space (same frame as placed-ref
        // X/Y/Z). Raise by eye height; yaw from the recorded Z rotation (negated to match the engine's
        // placement convention). Null pose → just frame the destination cell.
        (Vector3 pos, float yaw)? warpPose = door.TeleportPosRot is { } t
            ? (new Vector3(t.X, t.Y, t.Z + _controller.EyeHeight), -t.RotZ)
            : null;
        NavigateToCell(destCell, warpPose);
    }

    /// <summary>
    ///     Frames the camera on a single exterior cell's grid position, reusing the same
    ///     pitched-down posture as <see cref="ResetCameraToDataCentroid" />.
    /// </summary>
    private void CenterCameraOnCell(CellRecord cell)
    {
        if (cell.GridX is not int gx || cell.GridY is not int gy) return;
        var worldX = (gx + 0.5f) * _cellSize;
        var worldY = (gy + 0.5f) * _cellSize;
        _camera.FrameExterior(new Vector2(worldX, worldY), _cellSize);
        if (ProjectionActive) _projectionFocus = new Vector3(worldX, worldY, GroundHeightAt(worldX, worldY));
    }

    private void ResetCameraToDataCentroid()
    {
        if (_data is null) return;

        // Interiors have no grid coords (GridX/GridY null) — frame on the placed-object bounds
        // instead, and never run the GridX!.Value dereference below.
        if (_selectedInterior is { } interior)
        {
            ResetCameraToInteriorBounds(interior);
            return;
        }

        // Centroid of the currently selected worldspace's exterior cells. The worldspace picker
        // always scopes to one worldspace, so the camera frames the chosen
        // one rather than the union of every worldspace in the file.
        double sumX = 0, sumY = 0;
        var count = 0;
        foreach (var cell in GetSelectedWorldspaceCells(_data).Cells)
        {
            sumX += cell.GridX!.Value;
            sumY += cell.GridY!.Value;
            count++;
        }

        if (count == 0) return;

        var avgGridX = sumX / count;
        var avgGridY = sumY / count;

        var worldX = (float)(avgGridX * _cellSize);
        var worldY = (float)(avgGridY * _cellSize);

        _camera.FrameExterior(new Vector2(worldX, worldY), _cellSize);
        if (ProjectionActive) _projectionFocus = new Vector3(worldX, worldY, GroundHeightAt(worldX, worldY));
    }

    /// <summary>
    ///     Frames the camera on an interior cell's contents. Interiors are sealed shells, so the
    ///     camera is placed INSIDE the room rather than pulled back from it — the original framing
    ///     sat the camera outside and 4096 units above the bounding box, which for any enclosed
    ///     interior meant staring at the outside of the walls (and, with fog, at nothing at all).
    ///     <para>
    ///         Position comes from robust statistics over placement ORIGINS, deliberately not from a
    ///         min/max box: an intermediate version of this method min/maxed the OBND bounding
    ///         <em>spheres</em> (centre ± radius), and a single room-shell or trigger placement with a
    ///         multi-thousand-unit radius blew the box out far enough to push the camera back outside
    ///         the shell again. Measured on NovacMotelLobby, whose contents sit at Z≈8960-9214 and
    ///         Y≈859-1456, that produced a camera at Y=-1483, Z=4976 and a 100%-frustum-culled frame.
    ///         A mean centre with a low-percentile floor cannot be dragged that way by one outlier.
    ///     </para>
    /// </summary>
    private void ResetCameraToInteriorBounds(CellRecord interior)
    {
        // Prefer the render cache's resolved world-space placements; fall back to the raw record
        // origins when the cell has not been baked yet. Radii are read for the extent only.
        // The centers are the per-reference bake's (FO4-PRECOMBINE 3.29): a Fallout 4 cell's precombined renderables are
        // left out and the references they hide are kept, so the initial interior camera does not depend on the art
        // source. For every other game they are the placement list's own centers.
        var origins = new List<Vector3>();
        var framingCenters = new List<Vector3>();
        _data?.RenderCache?.CollectFramingCenters(interior, framingCenters);
        foreach (var c in framingCenters)
        {
            if (float.IsFinite(c.X) && float.IsFinite(c.Y) && float.IsFinite(c.Z))
            {
                origins.Add(c);
            }
        }

        if (origins.Count == 0)
        {
            foreach (var o in interior.PlacedObjects)
            {
                if (float.IsFinite(o.X) && float.IsFinite(o.Y) && float.IsFinite(o.Z))
                {
                    origins.Add(new Vector3(o.X, o.Y, o.Z));
                }
            }
        }

        if (origins.Count == 0) return;

        // Mean X/Y puts the camera among the room's contents rather than at the centre of whatever
        // box the outliers describe (markers, triggers and audio emitters are routinely placed well
        // outside the visible room and would otherwise pull the framing off the playable space).
        var centerX = 0f;
        var centerY = 0f;
        foreach (var o in origins)
        {
            centerX += o.X;
            centerY += o.Y;
        }

        centerX /= origins.Count;
        centerY /= origins.Count;

        // Floor = a low percentile of Z, not the minimum: interiors commonly carry a marker or
        // sound emitter far below the walkable floor, and standing eye-height above THAT is still
        // beneath the room. The 25th percentile lands on the floor clutter that rests on the floor.
        var zs = origins.Select(o => o.Z).Order().ToArray();
        var floorZ = zs[Math.Clamp((int)(zs.Length * 0.25f), 0, zs.Length - 1)];

        // Level gaze from inside — an interior reads far better at eye level than from a pitched-down
        // overhead vantage, and there is no back-off: any offset risks leaving the shell.
        _camera.Position = new Vector3(centerX, centerY, floorZ + _controller.EyeHeight);
        if (ProjectionActive) _projectionFocus = new Vector3(centerX, centerY, floorZ);
        _camera.Yaw = 0f;
        _camera.Pitch = 0f;
    }

    private int SelectInitialWorldspaceIndex(WorldViewData data)
    {
        // Debug/repro hook: FALLOUT_VIEWER_WORLDSPACE=<substring> forces the initial worldspace
        // by EditorID/FullName match (e.g. "Strip"), so the profiler can target a specific
        // worldspace headlessly. Falls through to the normal selection when unset or unmatched.
        var forced = EnvironmentVariables.Get(EnvironmentVariables.Viewer.Worldspace);
        if (!string.IsNullOrWhiteSpace(forced))
        {
            // Exact EditorID/FullName match first so e.g. "TheStripWorld" does not match
            // "TheStripWorldNew"; only fall back to a substring match if nothing is exact.
            for (var i = 0; i < data.Worldspaces.Count; i++)
            {
                var ws = data.Worldspaces[i];
                if (string.Equals(ws.EditorId, forced, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ws.FullName, forced, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Info("WorldView3DControl: forced worldspace '{0}' → [{1}] '{2}'.", forced, i, ws.EditorId);
                    return i;
                }
            }

            for (var i = 0; i < data.Worldspaces.Count; i++)
            {
                var ws = data.Worldspaces[i];
                if (ContainsWorldspaceToken(ws.EditorId, forced) || ContainsWorldspaceToken(ws.FullName, forced))
                {
                    Log.Info("WorldView3DControl: forced worldspace '{0}' ~→ [{1}] '{2}'.", forced, i, ws.EditorId);
                    return i;
                }
            }

            // The forced name matched nothing — dump what IS available so headless repro scripts can
            // see why (merged load orders can leave override records with empty EditorIds).
            Log.Warn(
                "WorldView3DControl: forced worldspace '{0}' matched none of [{1}].",
                forced,
                string.Join(", ", data.Worldspaces.Select(w => $"{w.EditorId ?? "(null)"}/{w.FullName ?? "(null)"}")));
        }

        if (!IsWastelandNvHeavyStressScene())
        {
            return data.DefaultWorldspaceIndex;
        }

        // Prefer the exact "WastelandNV" worldspace (FNV's full Mojave). The loose
        // WorldspaceLooksLikeWastelandNv match below also matches near-names like "WastelandNVMini",
        // which would silently pick a far lighter scene than the stress test intends.
        for (var i = 0; i < data.Worldspaces.Count; i++)
        {
            if (string.Equals(data.Worldspaces[i].EditorId, "WastelandNV", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        for (var i = 0; i < data.Worldspaces.Count; i++)
        {
            if (WorldspaceLooksLikeWastelandNv(data.Worldspaces[i]))
            {
                return i;
            }
        }

        return 0;
    }

    private void ApplyStressSceneBookmarkIfRequested()
    {
        if (_stressBookmarkApplied || !IsWastelandNvHeavyStressScene())
        {
            return;
        }

        if (_data is null || _spatialIndex is null)
        {
            return;
        }

        // WastelandNVHeavy is an FNV/Mojave workload, not a generic dense-scene finder. Running its
        // all-cell placement search against Appalachia or New Atlantis populates the append-only
        // WorldRenderCache for an irrelevant world before frame 1. Fail closed before the finder can
        // materialize anything; explicit profiler worldspaces also suppress the implicit default.
        var selectedWorldspace = CurrentSelectedExteriorWorldspace();
        if (selectedWorldspace is null || !WorldspaceLooksLikeWastelandNv(selectedWorldspace))
        {
            _stressBookmarkApplied = true;
            Log.Warn(
                "WorldView3DControl: WastelandNV Heavy stress bookmark ignored for non-Mojave worldspace '{0}'.",
                selectedWorldspace?.EditorId ?? "(none)");
            return;
        }

        var bookmark = WorldViewStressBookmarkFinder.FindWastelandNvHeavyBookmark(
            _spatialIndex,
            _data.RenderCache,
            DefaultRenderDistanceCells * _cellSize);
        _stressBookmarkApplied = true;
        if (bookmark is not { } heavy)
        {
            Log.Warn(
                "WorldView3DControl: WastelandNV Heavy stress bookmark requested, but no renderable reference cluster was found.");
            return;
        }

        SetRenderDistance(DefaultRenderDistanceCells * _cellSize);
        var gameY = -heavy.CanvasCenter.Y;
        _camera.FrameExterior(new Vector2(heavy.CanvasCenter.X, gameY), _cellSize);

        Log.Info(
            "WorldView3DControl: applied WastelandNV Heavy stress bookmark at ({0:0}, {1:0}); nearby renderable refs={2}.",
            heavy.CanvasCenter.X,
            gameY,
            heavy.Score);
    }

    private bool IsWastelandNvHeavyStressScene() =>
        string.Equals(_stressScene, "WastelandNVHeavy", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(_stressScene, "WastelandNV", StringComparison.OrdinalIgnoreCase);

    private static bool WorldspaceLooksLikeWastelandNv(WorldspaceRecord worldspace) =>
        ContainsWorldspaceToken(worldspace.EditorId, "WastelandNV") ||
        ContainsWorldspaceToken(worldspace.FullName, "WastelandNV") ||
        ContainsWorldspaceToken(worldspace.FullName, "Mojave");

    private static bool ContainsWorldspaceToken(string? value, string token) =>
        value?.Contains(token, StringComparison.OrdinalIgnoreCase) == true;
}
