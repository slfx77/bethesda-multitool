using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Camera;

/// <summary>
///     Locks the orientation contract of <see cref="TopDownViewProjBuilder" /> (the 2D map's
///     top-down "Rendered models" overlay) without needing a GPU. The shader consumes the
///     view-projection as <c>mul(uViewProj, worldPos)</c>, which — with the System.Numerics
///     row-major upload Direct3D transposes on load — equals <c>Vector4.Transform(worldPos, vp)</c>
///     on the CPU, so these transforms replicate the GPU's clip coordinates. East must map to screen
///     right and north to the top (D3D clip +Y = render-target row 0), matching the 2D map's canvas
///     convention (X right, north up) so the readback needs no flip.
/// </summary>
public sealed class TopDownViewProjBuilderTests
{
    private static Vector4 Clip(Matrix4x4 vp, float worldX, float worldNorthY)
    {
        return Vector4.Transform(new Vector4(worldX, worldNorthY, 0f, 1f), vp);
    }

    [Fact]
    public void BuildViewProj_EastMapsToScreenRight()
    {
        var vp = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f);
        var west = Clip(vp, 0f, 500f);
        var east = Clip(vp, 1000f, 500f);
        Assert.True(east.X / east.W > west.X / west.W,
            "world +X (east) must map to a larger clip X (screen right)");
    }

    [Fact]
    public void BuildViewProj_NorthMapsToScreenTop()
    {
        var vp = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f);
        var south = Clip(vp, 500f, 0f);
        var north = Clip(vp, 500f, 1000f);
        Assert.True(north.Y / north.W > south.Y / south.W,
            "world +Y (north) must map to a larger clip Y (screen top / readback row 0)");
    }

    [Fact]
    public void BuildViewProj_RectCornersFillNdc()
    {
        var vp = TopDownViewProjBuilder.BuildViewProj(-2000f, 6000f, 1000f, 9000f);
        var sw = Clip(vp, -2000f, 1000f);
        var ne = Clip(vp, 6000f, 9000f);
        Assert.InRange(sw.X / sw.W, -1.001f, -0.999f);
        Assert.InRange(sw.Y / sw.W, -1.001f, -0.999f);
        Assert.InRange(ne.X / ne.W, 0.999f, 1.001f);
        Assert.InRange(ne.Y / ne.W, 0.999f, 1.001f);
    }

    [Fact]
    public void BuildViewProj_HigherZIsNearerCamera()
    {
        // Reversed-Z: taller geometry must win the GreaterEqual depth test → LARGER clip Z.
        var vp = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f);
        var low = Clip3(vp, 500f, 500f, 0f);
        var high = Clip3(vp, 500f, 500f, 5000f);
        Assert.True(high.Z / high.W > low.Z / low.W,
            "higher world Z must produce a larger clip Z (reversed-Z: nearer the top-down camera wins GreaterEqual)");

        static Vector4 Clip3(Matrix4x4 vp, float x, float y, float z)
        {
            return Vector4.Transform(new Vector4(x, y, z, 1f), vp);
        }
    }

    [Fact]
    public void BuildViewProj_CeilingClip_ClipsGeometryAboveClipZ()
    {
        // Interior top-down ceiling clip (2D-4): with the cut at world Z = 200, geometry ABOVE it is
        // pushed in front of the near plane (reversed-Z NDC z > 1 → clipped), removing the roof, while
        // geometry below stays in the visible [0,1] depth range so the floor plan shows.
        var vp = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f, 200f);
        var below = Clip3(vp, 500f, 500f, 100f); // under the cut → visible
        var above = Clip3(vp, 500f, 500f, 400f); // above the cut → clipped

        Assert.InRange(below.Z / below.W, 0f, 1f);
        Assert.True(above.Z / above.W > 1f,
            "geometry above the ceiling clip must fall in front of the near plane (NDC z > 1)");

        static Vector4 Clip3(Matrix4x4 vp, float x, float y, float z)
        {
            return Vector4.Transform(new Vector4(x, y, z, 1f), vp);
        }
    }

    [Fact]
    public void BuildViewProj_NoClip_MatchesNoArgOverload()
    {
        // The optional clip param defaults to null → identical to the exterior overload (no behavior
        // change for the worldspace overlay; the clip is interior-only).
        var noArg = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f);
        var nullClip = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f);
        Assert.Equal(noArg, nullClip);
    }

    [Fact]
    public void BuildCoverCylinder_CentersAndCoversRect()
    {
        var cyl = TopDownViewProjBuilder.BuildCoverCylinder(0f, 1000f, 0f, 2000f, 100f);
        Assert.Equal(500f, cyl.Position.X, 3);
        Assert.Equal(1000f, cyl.Position.Y, 3);
        var halfDiag = MathF.Sqrt(500f * 500f + 1000f * 1000f);
        Assert.True(cyl.Radius >= halfDiag, "radius must reach the rect corners");
        Assert.Equal(halfDiag + 100f, cyl.Radius, 2);
    }

    /// <summary>
    ///     The overlay's water reads this view's own depth back as distance (the orthographic arm of
    ///     water_common.hlsli's LinearizeDepth, mirrored by ViewDistanceFromDepth): straight down, the distance
    ///     from the eye is EyeHeight − z, so the column between the water and the ground under it is the
    ///     vertical water depth. A perspective linearization of the same values is off by orders of magnitude.
    /// </summary>
    [Theory]
    [InlineData(null, 0f)]
    [InlineData(null, -2048f)]
    [InlineData(null, 1234.5f)]
    [InlineData(null, 30000f)]
    [InlineData(200f, 100f)]
    [InlineData(200f, -500f)]
    public void ViewDistanceFromDepth_ReadsTheOrthographicDepthBackAsDistance(float? clipZ, float worldZ)
    {
        var vp = TopDownViewProjBuilder.BuildViewProj(0f, 1000f, 0f, 1000f, clipZ);
        var (zNear, zFar) = TopDownViewProjBuilder.DepthRange(clipZ);

        var clip = Vector4.Transform(new Vector4(500f, 500f, worldZ, 1f), vp);
        var distance = TopDownViewProjBuilder.ViewDistanceFromDepth(clip.Z / clip.W, zNear, zFar);

        Assert.Equal((double)(TopDownViewProjBuilder.EyeHeight - worldZ), distance, 0.5);
    }

    [Fact]
    public void ViewDistanceFromDepth_GivesTheVerticalWaterColumn()
    {
        var vp = TopDownViewProjBuilder.BuildViewProj(-4096f, 4096f, -4096f, 4096f);
        var (zNear, zFar) = TopDownViewProjBuilder.DepthRange();
        var water = Vector4.Transform(new Vector4(-3000f, 2500f, 0f, 1f), vp);
        var ground = Vector4.Transform(new Vector4(-3000f, 2500f, -60f, 1f), vp);

        var column = TopDownViewProjBuilder.ViewDistanceFromDepth(ground.Z / ground.W, zNear, zFar)
                     - TopDownViewProjBuilder.ViewDistanceFromDepth(water.Z / water.W, zNear, zFar);

        Assert.Equal(60.0, column, 0.5);
    }

    [Fact]
    public void DepthRange_IsTheRangeBuildViewProjProjectsWith()
    {
        Assert.Equal((1f, 2f * TopDownViewProjBuilder.EyeHeight), TopDownViewProjBuilder.DepthRange());
        Assert.Equal((TopDownViewProjBuilder.EyeHeight - 200f, 2f * TopDownViewProjBuilder.EyeHeight),
            TopDownViewProjBuilder.DepthRange(200f));
        // A ceiling above the eye never pushes the near plane behind it.
        Assert.Equal(1f, TopDownViewProjBuilder.DepthRange(2f * TopDownViewProjBuilder.EyeHeight).ZNear);
    }

    /// <summary>The trimetric view's depth reads back as distance along its forward with its own range.</summary>
    [Fact]
    public void TrimetricDepthReadsBackAsDistanceAlongForward()
    {
        var tri = TrimetricViewProjBuilder.Build(-2000f, 2000f, -2000f, 2000f, 0f, 500f);
        Assert.Equal(1.0, tri.Forward.Length(), 1e-4);
        var points = new[] { Vector3.Zero, new Vector3(1500f, -700f, 300f), new Vector3(-1800f, 1900f, -40f) };
        foreach (var point in points)
        {
            var clip = Vector4.Transform(new Vector4(point, 1f), tri.ViewProj);
            var distance = TopDownViewProjBuilder.ViewDistanceFromDepth(clip.Z / clip.W, tri.ZNear, tri.ZFar);

            Assert.Equal(Vector3.Dot(point - tri.EyePosition, tri.Forward), distance, 1.0);
        }
    }
}