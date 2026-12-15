using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Projection control for the 3D viewer: the "Projection" toolbar dropdown (None / Orthographic /
///     Isometric / Trimetric), the perspective-only FOV slider, and the ◄ ► 90°-snap buttons.
///     <para>
///         <see cref="ProjectionMode.None" /> is the live perspective camera (<see cref="_camera" /> +
///         <see cref="_controller" />, unchanged). In the orthographic modes the camera is interactive
///         but constrained: pitch is locked to the mode's elevation, the ◄ ► buttons snap the yaw to 90°
///         quadrants (Shift+drag rotates it freely; the next ◄ ► click re-snaps), left-drag pans the
///         focus point in the view plane, and the wheel zooms the ortho extent. The
///         matrices come from the shared <see cref="OrthoViewProjBuilder" /> (verified by
///         <c>OrthoViewProjBuilderTests</c>), so the live ortho view, picking, and the 3D export all
///         agree on orientation + depth.
///     </para>
/// </summary>
public sealed partial class WorldView3DControl
{
    // Degrees of free azimuth rotation per pixel of Shift+drag (~half a turn across a 450px drag).
    private const float AzimuthDragSensitivityDeg = 0.4f;

    // FOV slider bounds (perspective-only). Default 60° matches CameraState.FovYRadians (π/3).
    private const float MinFovDegrees = 30f;
    private const float MaxFovDegrees = 110f;

    // ---- Matrix + interaction helpers (shared by Frame.cs render + Input.cs picking) -------------

    // Wheel-zoom bounds, expressed in CELLS rather than world units: these were the literals 256 and
    // 64*4096, which silently assumed Fallout's 4096-unit cell. On Starfield's 100-unit cell the old
    // floor of 256 units was 2.5 cells, so the view could never zoom closer than a small block of cells.
    private const float MinOrthoHalfHeightCells = 1f / 16f;
    private const float MaxOrthoHalfHeightCells = 64f;

    private const float OrthoZoomPerTick = 0.85f; // wheel up shrinks the extent (zoom in)

    // An export Live preview frames the export's whole region with this much room around it.
    private const float ExportPreviewFramingMargin = 1.05f;

    // Live camera azimuth in DEGREES (continuous). The aligned positions are OrthoViewProjBuilder's
    // quadrants — base + k·90 (base 0 for orthographic / 45 for iso-tri). The ◄ ► buttons snap to those
    // (StepAzimuth); Shift+drag rotates freely off them (RotateProjectionAzimuth), after which the next
    // ◄ ► click snaps to the nearest aligned increment in the arrow's direction. Preserved (re-aligned
    // to the new base) across ortho↔iso/tri switches.
    private float _azimuthDeg;

    // Half the vertical world extent the ortho frustum covers (the zoom). Driven by the wheel.
    // Seeded here against the default cell size only so the field is never unset; SetProjectionMode
    // re-seeds it from the loaded worldspace's _cellSize before it is ever read (it is only used while
    // ProjectionActive), so a non-4096 game never sees this value.
    private float _orthoHalfHeight = 8f * WorldGridConstants.CellSize;

    // World point the ortho camera centers on (the look-at target). Seeded from the perspective
    // camera's ground intersection when a mode is first entered; moved by left-drag panning.
    private Vector3 _projectionFocus;
    private ProjectionMode _projectionMode = ProjectionMode.None;

    private bool ProjectionActive => _projectionMode != ProjectionMode.None;
    private float MinOrthoHalfHeight => MinOrthoHalfHeightCells * _cellSize;
    private float MaxOrthoHalfHeight => MaxOrthoHalfHeightCells * _cellSize;

    // ---- Toolbar handlers ------------------------------------------------------------------------

    private void ProjectionModeRadios_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        // RadioButtons item order matches the ProjectionMode enum (None=0, Orthographic=1, …).
        var index = ProjectionModeRadios.SelectedIndex;
        if (index < 0) return;
        SetProjectionMode((ProjectionMode)index);
    }

    private void FovSlider_ValueChanged(object sender,
        Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_initializing) return;
        var degrees = Math.Clamp((float)e.NewValue, MinFovDegrees, MaxFovDegrees);
        _camera.FovYRadians = degrees * (MathF.PI / 180f);
    }

    private void RotateLeftButton_Click(object sender, RoutedEventArgs e) => StepAzimuth(-1);
    private void RotateRightButton_Click(object sender, RoutedEventArgs e) => StepAzimuth(+1);

    // ---- State transitions -----------------------------------------------------------------------

    private void SetProjectionMode(ProjectionMode mode)
    {
        if (mode == _projectionMode) return;
        var wasActive = ProjectionActive;
        var prevMode = _projectionMode;
        _projectionMode = mode;

        if (ProjectionActive)
        {
            if (!wasActive)
            {
                // Entering an ortho mode from the perspective camera: frame what the camera was looking
                // at and start at the mode's first quadrant (north for ortho, NE for iso/tri).
                InitProjectionFocusFromCamera();
                _azimuthDeg = OrthoViewProjBuilder.AzimuthDegFor(mode, 0);
            }
            else
            {
                // Switching ortho↔iso/tri: preserve the current quadrant orientation, re-aligned to the
                // new mode's base (also clears any free Shift+drag rotation so the diamond reads cleanly).
                var prevBase = OrthoViewProjBuilder.AzimuthDegFor(prevMode, 0);
                var quadrant = (int)MathF.Round((_azimuthDeg - prevBase) / 90f);
                _azimuthDeg = OrthoViewProjBuilder.AzimuthDegFor(mode, quadrant);
            }

            ProjectionSnapPanel.Visibility = Visibility.Visible;
        }
        else
        {
            // Back to perspective: drop the free camera onto the focus so the transition isn't jarring.
            RestorePerspectiveFromProjection();
            ProjectionSnapPanel.Visibility = Visibility.Collapsed;
        }

        // FOV applies to the perspective camera only — disable + dim it in the ortho modes.
        FovSlider.IsEnabled = !ProjectionActive;
        FovLabel.Opacity = ProjectionActive ? 0.4 : 1.0;
    }

    /// <summary>
    ///     ◄ ► snap rotation. When the azimuth is already aligned to a 90° increment, steps a full 90°.
    ///     When it has been rotated off-axis by a Shift+drag, snaps to the nearest aligned increment in
    ///     the arrow's direction instead (right → the next increment above, left → the next below), so the
    ///     first click re-aligns and subsequent clicks are clean 90° steps.
    /// </summary>
    private void StepAzimuth(int direction)
    {
        if (!ProjectionActive) return;
        // Pivot around the ground at screen-centre: re-seat the focus onto the terrain first (image-
        // preserving, so no jump) so rotation orbits the point the user is actually looking at. With pan
        // now seating too, the focus is already grounded here — this is just insurance.
        _lastInteriorPivot = null;
        AnchorRotationAtViewCenter();
        _azimuthDeg = OrthoViewProjBuilder.SnapAzimuth(_azimuthDeg, _projectionMode, direction);
    }

    /// <summary>
    ///     Shift+drag free rotation: turns the camera azimuth by the horizontal drag, leaving it
    ///     off the 90° increments until the next ◄ ► click re-snaps. Horizontal only — pitch stays locked.
    /// </summary>
    private void RotateProjectionAzimuth(float pixelDeltaX)
    {
        if (!ProjectionActive) return;
        // Pivot around the ground at screen-centre (see StepAzimuth) — image-preserving re-seat, so the
        // free spin doesn't jump even right after a pan.
        AnchorRotationAtViewCenter();
        _azimuthDeg = NormalizeAzimuth(_azimuthDeg + (pixelDeltaX * AzimuthDragSensitivityDeg));
    }

    private Vector3? _lastInteriorPivot;
    private int _lastPivotScene;

    private void AnchorRotationAtViewCenter()
    {
        if (_selectedInterior is not { } cell || _data is null)
        {
            SeatFocusAlongView();
            return;
        }
        if (_lastPivotScene == _sceneSelectionGeneration && _lastInteriorPivot == _projectionFocus) return;

        // A room has no heightfield. Intersect the centre ray with resident collision geometry
        // once per pivot. Sliding the focus along that ray preserves the current screen centre.
        var elevation = OrthoViewProjBuilder.ElevationDegFor(_projectionMode);
        var eye = OrthoViewProjBuilder.EyePosition(_projectionFocus, _azimuthDeg, elevation);
        var direction = -OrthoViewProjBuilder.EyeDirection(_azimuthDeg, elevation);
        var nearest = float.PositiveInfinity;
        foreach (var placement in cell.PlacedObjects)
        {
            if (string.IsNullOrEmpty(placement.ModelPath)) continue;
            var category = _data.CategoryIndex.GetValueOrDefault(placement.BaseFormId, PlacedObjectCategory.Unknown);
            if (_hiddenCategories.Contains(category) ||
                !_referenceEnabledOverrides.IsVisible(placement.FormId,
                    placement.IsInitiallyDisabled || _data.XespDisabledRefs.Contains(placement.FormId), _showDisabled))
                continue;
            var mesh = _referenceMeshCache12?.ResolveCollisionMesh(placement.ModelPath, category).Mesh;
            if (mesh is null) continue;
            var transform = PlacedReferenceTransform.ComposeWorldMatrix(placement.X, placement.Y, placement.Z,
                placement.RotX, placement.RotY, placement.RotZ, placement.DrawnScale);
            if (Matrix4x4.Invert(transform, out var inverse) &&
                mesh.RaycastNearest(Vector3.Transform(eye, inverse), Vector3.TransformNormal(direction, inverse), out var t)
                && t >= 0 && t < nearest)
                nearest = t;
        }
        if (float.IsFinite(nearest)) _projectionFocus = eye + direction * nearest;
        _lastPivotScene = _sceneSelectionGeneration;
        _lastInteriorPivot = _projectionFocus;
    }

    private static float NormalizeAzimuth(float deg)
    {
        deg %= 360f;
        return deg < 0f ? deg + 360f : deg;
    }

    /// <summary>
    ///     Seeds the ortho focus from the visible area in the perspective camera and frames the
    ///     extent to the current streaming radius.
    /// </summary>
    private void InitProjectionFocusFromCamera()
    {
        _projectionFocus = PerspectiveViewCenter();
        // Frame ~ the streaming radius, but cap so a large render distance doesn't open with the whole
        // worldspace loading at once. Clamp into the wheel-zoom range.
        _orthoHalfHeight = Math.Clamp(
            MathF.Min(_renderDistance * 0.5f, 12f * _cellSize), MinOrthoHalfHeight, MaxOrthoHalfHeight);
    }

    /// <summary>
    ///     Re-seats the focus onto the terrain at screen-centre by sliding it ALONG the view ray, which
    ///     leaves the rendered image unchanged: translating an orthographic look-at (focus + eye together)
    ///     along the view direction only re-anchors depth, never the projected XY. Because it can't jump
    ///     the image, it runs on EVERY interactive gesture (pan / zoom / rotate), keeping the focus
    ///     continuously on the visible ground. That fixes the two coupled iso/tri bugs: zoom-in culling
    ///     from a corner (the focus-centred cull cylinder was off the parallax-shifted ground) and
    ///     rotate-after-pan "resnapping" (pan left the focus off the ground, so rotate's straight-up
    ///     re-seat shifted the image). Top-down is unaffected — tan(90°)=∞ ⇒ no parallax to correct.
    /// </summary>
    private void SeatFocusAlongView()
    {
        if (_cellGridLookup is null || !ProjectionActive) return;
        var elevation = OrthoViewProjBuilder.ElevationDegFor(_projectionMode);
        var sinEl = MathF.Sin(elevation * (MathF.PI / 180f));
        if (sinEl < 1e-3f) return; // degenerate; elevations here are 25.66–90°
        var toEye = OrthoViewProjBuilder.EyeDirection(_azimuthDeg, elevation);

        // Two passes converge the XY: each move shifts focus.XY by ΔZ·cot(el), changing the ground under
        // the focus. The image is preserved on every pass regardless, so any residual only nudges the cull
        // centre, which the radius slack absorbs.
        for (var i = 0; i < 2; i++)
        {
            if (TerrainHeightSampler.Sample(
                    _cellGridLookup, _projectionFocus.X, _projectionFocus.Y, _data?.RenderCache, _cellSize)
                is not { } groundZ)
            {
                return; // cell not streamed in yet — leave Z; the next gesture re-seats
            }

            var dz = groundZ - _projectionFocus.Z;
            if (MathF.Abs(dz) < 1f) return;
            _projectionFocus += toEye * (dz / sinEl); // slide along the view ray onto the ground
        }
    }

    /// <summary>
    ///     Places the perspective camera looking down at the ortho focus when the user switches
    ///     back to None, so the view doesn't jump back to wherever the free camera was parked.
    /// </summary>
    private void RestorePerspectiveFromProjection()
    {
        _camera.Position = new Vector3(
            _projectionFocus.X, _projectionFocus.Y - _orthoHalfHeight, _projectionFocus.Z + _orthoHalfHeight);
        _camera.Yaw = 0f;
        _camera.Pitch = -MathF.PI / 4f;
    }

    // ---- Export Live preview ---------------------------------------------------------------------

    /// <summary>The live camera's projection and pose, kept while an export's Live preview takes the camera over.</summary>
    private readonly record struct ProjectionView(
        ProjectionMode Mode,
        float AzimuthDeg,
        Vector3 Focus,
        float OrthoHalfHeight,
        Vector3 CameraPosition,
        float CameraYaw,
        float CameraPitch);

    private ProjectionView CaptureProjectionView() => new(
        _projectionMode, _azimuthDeg, _projectionFocus, _orthoHalfHeight, _camera.Position, _camera.Yaw, _camera.Pitch);

    /// <summary>
    ///     Puts the live camera in an export's projection: the plan's direction and focus (not re-seated, as the export
    ///     renders it), zoomed so the whole export fits the view whatever the view's aspect. The settings' projection
    ///     radios follow; their handler then finds the mode already set.
    /// </summary>
    private void ShowProjectionFraming(ProjectionMode mode, Export3DPlan plan)
    {
        SetProjectionMode(mode);
        if (ProjectionModeRadios.SelectedIndex != (int)mode)
        {
            ProjectionModeRadios.SelectedIndex = (int)mode;
        }

        _azimuthDeg = plan.Azimuth;
        _projectionFocus = plan.Focus;
        var width = (float)RenderPanel.ActualWidth;
        var height = (float)RenderPanel.ActualHeight;
        var viewAspect = width > 0f && height > 0f ? width / height : plan.Aspect;
        var fitted = plan.OrthoHalfHeight * MathF.Max(1f, plan.Aspect / viewAspect) * ExportPreviewFramingMargin;
        _orthoHalfHeight = Math.Clamp(fitted, MinOrthoHalfHeight, MaxOrthoHalfHeight);
    }

    /// <summary>Puts back the projection and pose the live camera had before an export's Live preview.</summary>
    private void RestoreProjectionView(ProjectionView view)
    {
        SetProjectionMode(view.Mode);
        if (ProjectionModeRadios.SelectedIndex != (int)view.Mode)
        {
            ProjectionModeRadios.SelectedIndex = (int)view.Mode;
        }

        _azimuthDeg = view.AzimuthDeg;
        _projectionFocus = view.Focus;
        _orthoHalfHeight = view.OrthoHalfHeight;
        _camera.Position = view.CameraPosition;
        _camera.Yaw = view.CameraYaw;
        _camera.Pitch = view.CameraPitch;
    }

    /// <summary>
    ///     Builds the ortho view-projection for the active mode/quadrant/focus/zoom and the matching
    ///     cull cylinder + shading eye position. The single source the render loop and picking both call
    ///     so they stay in lockstep. Only valid while <see cref="ProjectionActive" />.
    /// </summary>
    private Matrix4x4 BuildProjectionViewProj(float aspect, out VisibilityCylinder cylinder, out Vector3 eye)
    {
        var azimuth = _azimuthDeg;
        var elevation = OrthoViewProjBuilder.ElevationDegFor(_projectionMode);
        var viewProj =
            OrthoViewProjBuilder.BuildViewProj(_projectionFocus, azimuth, elevation, _orthoHalfHeight, aspect);

        // Cull radius = ground-footprint diagonal + terrain-relief parallax + slack — see
        // OrthoViewProjBuilder.CoverRadius for the geometry. The relief term is measured from the focus
        // plane to the loaded grid's Z extent: in a tilted (iso/tri) view a peak Δz above the focus
        // leans Δz·cot(el) toward the camera while still on screen, so without it high terrain culled
        // at cell granularity while visible (worst zoomed-in with the summit in the lower half of the
        // frame). Top-down is parallax-free and keeps the flat footprint radius.
        var (reliefUp, reliefDown) = _worldZExtent is { } zext
            ? (zext.zMax - _projectionFocus.Z, _projectionFocus.Z - zext.zMin)
            : (0f, 0f);
        var radius = OrthoViewProjBuilder.CoverRadius(
            _orthoHalfHeight, aspect, elevation, _cellSize, reliefUp, reliefDown);
        cylinder = OrthoViewProjBuilder.BuildCoverCylinder(_projectionFocus, radius);
        eye = OrthoViewProjBuilder.EyePosition(_projectionFocus, azimuth, elevation);
        return viewProj;
    }

    private (Vector3 Right, Vector3 Up) ProjectionCameraBasis() => OrthoViewProjBuilder.CameraBasis(
        _azimuthDeg, OrthoViewProjBuilder.ElevationDegFor(_projectionMode));

    /// <summary>
    ///     Grab-drag pan: moves the focus opposite the pixel drag so the world point under the
    ///     cursor stays put. Pans in the camera's right axis (always horizontal) and the ground projection
    ///     of its up axis, scaled so one screen height equals the visible world extent.
    /// </summary>
    private void PanProjectionFocus(Vector2 pixelDelta)
    {
        var height = (float)RenderPanel.ActualHeight;
        if (height <= 0f) return;
        var worldPerPixel = (2f * _orthoHalfHeight) / height;

        var (right, up) = ProjectionCameraBasis();
        // Project the up axis onto the ground so vertical drags pan across the map plane (for iso/tri
        // the camera up tilts out of plane); right is already horizontal.
        var upGround = new Vector3(up.X, up.Y, 0f);
        upGround = upGround.LengthSquared() > 1e-6f ? Vector3.Normalize(upGround) : Vector3.UnitY;

        _projectionFocus -= right * (pixelDelta.X * worldPerPixel);
        _projectionFocus += upGround * (pixelDelta.Y * worldPerPixel);
        // Re-seat the focus onto the terrain ALONG the view ray (image-preserving), so the focus stays on
        // the visible ground as you pan over slopes. Crucially this does NOT smear the pan: the seat moves
        // the focus along the view direction, which leaves the orthographic image fixed — the image moves
        // only by the horizontal drag above. Keeping the focus grounded every drag is what lets a later
        // rotate pivot in place instead of snapping (the old straight-up re-seat couldn't run here).
        SeatFocusAlongView();
    }

    /// <summary>
    ///     Wheel zoom for the ortho modes: scales the extent logarithmically (wheel up = zoom in),
    ///     clamped to the zoom range. Returns false when not in a projection mode (caller falls back to the
    ///     flythrough controller's scroll-speed handling).
    /// </summary>
    private bool TryZoomProjection(float wheelDelta)
    {
        if (!ProjectionActive) return false;
        // Re-seat the focus on the terrain (along the view ray, image-preserving) before zooming: the cull
        // cylinder is centred on focus.XY, so a focus off the visible ground parallax-shifts the terrain
        // out of the shrinking cull circle on zoom-in (the corner-culling bug). With pan seating too the
        // focus is usually already grounded; this guarantees it.
        SeatFocusAlongView();
        var ticks = wheelDelta / 120f; // one notch = 120 raw
        _orthoHalfHeight = Math.Clamp(
            _orthoHalfHeight * MathF.Pow(OrthoZoomPerTick, ticks), MinOrthoHalfHeight, MaxOrthoHalfHeight);
        return true;
    }
}
