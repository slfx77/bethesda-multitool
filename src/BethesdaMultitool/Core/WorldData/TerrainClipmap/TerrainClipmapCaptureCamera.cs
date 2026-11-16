using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.WorldData.Detail;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The camera of <c>render world-terrain --view perspective</c> (FO76-GROUND-CLI design D3), the one perspective
///     frame of Fallout 76's ground grids the command line draws: <see cref="CameraState" /> with its defaults (field
///     of view, near plane), <see cref="CameraState.FrameExterior" /> at the selected square's center with Fallout 76's
///     4,096-unit cell, then the whole camera raised by the ground height at the target (the largest terrain height of
///     the selected square), so it stands two cells south and eight cells above the ground it looks at and still aims
///     at the target at that height. Square image: aspect 1. Drawn in the absolute world frame (render origin zero), as
///     the orthographic capture is. The same inputs give the same camera every run. Pure.
/// </summary>
internal static class TerrainClipmapCaptureCamera
{
    /// <summary>Fallout 76's exterior cell size in world units (the capture admits no other).</summary>
    internal const float CellSize = 4096f;

    /// <summary>The square image's aspect (width / height).</summary>
    internal const float Aspect = 1f;

    /// <summary>
    ///     The farthest the 3D view draws full detail, in world units: WorldView3DControl's MaxRenderDistance, the
    ///     upper bound of its distance funnel (SetRenderDistance). Copied here because App/ does not compile in the
    ///     portable target; the lower bound is <see cref="RenderDistanceScale.MinCells" /> cells, as the funnel's.
    /// </summary>
    internal const float WindowMaxRenderDistanceUnits = 800_000f;

    /// <summary>The center of the selected square in world units: the camera's target in the XY plane.</summary>
    /// <param name="x">The square's west cell.</param>
    /// <param name="y">The square's south cell.</param>
    /// <param name="cells">Cells a side, 1 to 32.</param>
    /// <returns>((x + cells / 2) x 4,096, (y + cells / 2) x 4,096), computed in double and rounded once.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cells" /> is not 1 to 32.</exception>
    internal static Vector2 Target(int x, int y, int cells)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cells, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cells, 32);
        return new Vector2((float)((x + (cells / 2.0)) * CellSize), (float)((y + (cells / 2.0)) * CellSize));
    }

    /// <summary>
    ///     The capture's camera: <see cref="CameraState.FrameExterior" /> at <see cref="Target" />, then raised by
    ///     <paramref name="groundHeight" />; yaw and pitch stay as FrameExterior set them. The far plane is the
    ///     frame's to set (<see cref="TerrainClipmapViewPolicy.PerspectiveFarPlane" />, after the grids' refill).
    /// </summary>
    /// <param name="x">The square's west cell.</param>
    /// <param name="y">The square's south cell.</param>
    /// <param name="cells">Cells a side, 1 to 32.</param>
    /// <param name="groundHeight">The largest terrain height of the square, world units.</param>
    /// <returns>A new camera.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="cells" /> is not 1 to 32, or <paramref name="groundHeight" /> is not finite.
    /// </exception>
    internal static CameraState Create(int x, int y, int cells, float groundHeight)
    {
        if (!float.IsFinite(groundHeight))
        {
            throw new ArgumentOutOfRangeException(nameof(groundHeight), groundHeight,
                "The ground height must be finite.");
        }

        var camera = new CameraState();
        camera.FrameExterior(Target(x, y, cells), CellSize);
        camera.Position += new Vector3(0f, 0f, groundHeight);
        return camera;
    }

    /// <summary>
    ///     The frame's view-projection in the absolute world frame, drawn with a render origin of zero. Compose the
    ///     eye translation with the camera-relative rotation so large coordinates do not round its unit direction.
    ///     Call after the far plane is set.
    /// </summary>
    /// <param name="camera">The capture's camera.</param>
    /// <returns>The view-projection (reversed Z).</returns>
    internal static Matrix4x4 ViewProjection(CameraState camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        // At y = -268,288 a float step is 0.03125: adding Forward.Y (about 0.24254) to the eye rounds it to 0.25.
        // Derive the rotation at zero, then translate the world, rather than reconstructing a rounded direction.
        var view = Matrix4x4.CreateTranslation(-camera.Position) * camera.GetViewMatrixCameraRelative();
        return view * camera.GetProjectionMatrix(Aspect);
    }

    /// <summary>
    ///     The draw distance R the frame's far plane takes, in world units, by the 3D view's own conversion: the full
    ///     detail of <see cref="DetailDistances.For" /> at Fallout 76's cell (what ApplyResolvedView hands
    ///     SetRenderDistance), clamped as that funnel clamps it, to [<see cref="RenderDistanceScale.MinCells" /> cells,
    ///     <see cref="WindowMaxRenderDistanceUnits" />]. The view's temporary memory limits are not modeled.
    /// </summary>
    /// <param name="resolved">Values resolved for a perspective view.</param>
    /// <returns>R in world units.</returns>
    /// <exception cref="ArgumentException">Draw distance does not apply to <paramref name="resolved" />.</exception>
    internal static float RenderDistanceUnits(ResolvedViewerDetail resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var distances = DetailDistances.For(resolved, CellSize) ?? throw new ArgumentException(
            "The draw distance applies only to values resolved for a perspective view.", nameof(resolved));
        return Math.Clamp(distances.FullDetailUnits, RenderDistanceScale.MinCells * CellSize,
            WindowMaxRenderDistanceUnits);
    }
}
