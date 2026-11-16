using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainClipmap;

/// <summary>
///     The camera of <c>render world-terrain --view perspective</c> (FO76-GROUND-CLI design D3) and the draw distance
///     its far plane takes. Every expected value is worked by hand in the comments, never read back from
///     <c>CameraState.FrameExterior</c> or <c>DetailDistances.For</c>.
/// </summary>
public sealed class TerrainClipmapCaptureCameraTests
{
    // atan(32,768 / 8,192) = atan(4) = 1.3258176636680326 rad: the camera looks down at the target from two cells
    // south (8,192 units) and eight cells above (32,768 units).
    private const float ExpectedPitch = -1.3258177f;

    /// <summary>
    ///     The target is the square's center: ((x + cells / 2) x 4,096, (y + cells / 2) x 4,096). Near miss: the
    ///     square's south-west corner (x x 4,096), or the center of a one-cell square whatever the cells.
    /// </summary>
    [Theory]
    [InlineData(-16, -64, 1, -63488f, -260096f)] // (-15.5 x 4,096, -63.5 x 4,096)
    [InlineData(-16, -64, 4, -57344f, -253952f)] // (-14 x 4,096, -62 x 4,096)
    [InlineData(0, 0, 2, 4096f, 4096f)]
    [InlineData(3, -1, 3, 18432f, 2048f)] // (4.5 x 4,096, 0.5 x 4,096)
    public void Target_IsTheSquaresCenter(int x, int y, int cells, float expectedX, float expectedY)
    {
        Assert.Equal(new Vector2(expectedX, expectedY), TerrainClipmapCaptureCamera.Target(x, y, cells));
    }

    /// <summary>
    ///     The eye stands two cells south of the target and eight cells above the ground height; yaw 0 (north), pitch
    ///     -atan(4); the target AT the ground height projects to the image's center. Near misses: the height added to
    ///     the target only (eye at z 32,768, and the target at z 1,000 projects below the center), the offset in the
    ///     wrong axis (eye x moved by two cells), and no height at all (eye at z 32,768).
    /// </summary>
    [Theory]
    [InlineData(-16, -64, -63488f, -260096f)]
    [InlineData(0, 0, 2048f, 2048f)]
    public void Create_RaisesTheWholeCameraByTheGroundHeightAndAimsAtTheTargetThere(int x, int y,
        float targetX, float targetY)
    {
        var camera = TerrainClipmapCaptureCamera.Create(x, y, 1, 1000f);

        // Both a distant square and a near-origin control keep the same two-cell/eight-cell framing.
        Assert.Equal(new Vector3(targetX, targetY - 8192f, 33768f), camera.Position);
        Assert.Equal(0f, camera.Yaw);
        Assert.InRange(camera.Pitch, ExpectedPitch - 1e-6f, ExpectedPitch + 1e-6f);
        // CameraState's defaults are kept: 60 degrees and 16 units.
        Assert.Equal(MathF.PI / 3f, camera.FovYRadians);
        Assert.Equal(16f, camera.NearPlane);

        camera.FarPlane = 400_000f;
        var viewProjection = TerrainClipmapCaptureCamera.ViewProjection(camera);
        var center = Project(new Vector3(targetX, targetY, 1000f), viewProjection);
        Assert.InRange(center.X, -1e-3f, 1e-3f);
        Assert.InRange(center.Y, -1e-3f, 1e-3f);
        Assert.InRange(center.Z, 0f, 1f);
        // One cell east of the target lies right of the center (yaw 0: right is +X), and one cell north above it.
        Assert.True(Project(new Vector3(targetX + 4096f, targetY, 1000f), viewProjection).X > 0.01f);
        Assert.True(Project(new Vector3(targetX, targetY + 4096f, 1000f), viewProjection).Y > 0.01f);
    }

    /// <summary>
    ///     A different ground height moves only the eye's z; yaw and pitch stay as at height 0 (the target moves with
    ///     the eye). Two cameras from the same inputs are equal. Near miss: a pitch recomputed toward the unraised
    ///     target.
    /// </summary>
    [Fact]
    public void Create_IsTheSameForTheSameInputsAndKeepsItsAngles()
    {
        var low = TerrainClipmapCaptureCamera.Create(0, 0, 2, -700f);
        var high = TerrainClipmapCaptureCamera.Create(0, 0, 2, 25000f);
        var again = TerrainClipmapCaptureCamera.Create(0, 0, 2, 25000f);

        // Target (4,096, 4,096): eye (4,096, -4,096, 32,768 + h).
        Assert.Equal(new Vector3(4096f, -4096f, 32068f), low.Position);
        Assert.Equal(new Vector3(4096f, -4096f, 57768f), high.Position);
        Assert.Equal(low.Yaw, high.Yaw);
        Assert.Equal(low.Pitch, high.Pitch);
        Assert.Equal(high.Position, again.Position);
        Assert.Equal(high.Yaw, again.Yaw);
        Assert.Equal(high.Pitch, again.Pitch);
    }

    /// <summary>A non-finite ground height or a square outside 1 to 32 cells is refused.</summary>
    [Theory]
    [InlineData(1, float.NaN)]
    [InlineData(1, float.PositiveInfinity)]
    [InlineData(0, 0f)]
    [InlineData(33, 0f)]
    public void Create_RefusesAnUnusableRequest(int cells, float groundHeight)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainClipmapCaptureCamera.Create(0, 0, cells,
            groundHeight));
    }

    /// <summary>
    ///     The draw distance R the far plane takes is the 3D view's full detail at Fallout 76's 4,096-unit cell.
    ///     Faithful: LOD distance Game is 16 cells (ours) where the game has a draw distance value, so R is
    ///     min(65,536, 250,000) = 65,536. Saved Draw distance 40 cells with LOD distance Never: R = D = 163,840.
    ///     Saved 200 cells with Never: 819,200, clamped by the view's funnel to 800,000. Near misses: the draw distance
    ///     D taken for R (250,000 under Faithful), no clamp (819,200), and the cell of another game.
    /// </summary>
    [Fact]
    public void RenderDistanceUnits_IsTheViewsFullDetailClampedAsTheViewClampsIt()
    {
        var faithful = Resolve(new ViewerDetailSettings(), DetailMode.Defaults);
        Assert.Equal(65536f, TerrainClipmapCaptureCamera.RenderDistanceUnits(faithful));

        var forty = Resolve(new ViewerDetailSettings
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Never
        }, DetailMode.Saved);
        Assert.Equal(163840f, TerrainClipmapCaptureCamera.RenderDistanceUnits(forty));

        var farthest = Resolve(new ViewerDetailSettings
        {
            DrawDistance = DetailValue.Of(200f),
            LodDistance = DetailValue.Never
        }, DetailMode.Saved);
        Assert.Equal(800000f, TerrainClipmapCaptureCamera.RenderDistanceUnits(farthest));
    }

    /// <summary>
    ///     Values resolved for an orthographic capture carry no draw distance: refused, never a default distance. Near
    ///     miss: the window's default 16 cells returned in its place.
    /// </summary>
    [Fact]
    public void RenderDistanceUnits_RefusesValuesWithoutADrawDistance()
    {
        var orthographic = ViewerDetailResolver.Resolve(new ViewerDetailSettings(), DetailMode.Defaults,
            BethesdaGame.Fallout76, _ => null, DetailView.Orthographic);
        Assert.Throws<ArgumentException>(() => TerrainClipmapCaptureCamera.RenderDistanceUnits(orthographic));
    }

    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, DetailMode mode)
    {
        return ViewerDetailResolver.Resolve(settings, mode, BethesdaGame.Fallout76, _ => null,
            DetailView.Perspective);
    }

    private static Vector3 Project(Vector3 point, Matrix4x4 matrix)
    {
        var projected = Vector4.Transform(new Vector4(point, 1f), matrix);
        Assert.True(projected.W > 0f);
        return new Vector3(projected.X, projected.Y, projected.Z) / projected.W;
    }
}
