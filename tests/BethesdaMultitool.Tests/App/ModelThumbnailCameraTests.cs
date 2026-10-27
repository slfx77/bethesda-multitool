// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Checks the exact camera used by native model tiles against projection and framing requirements.</summary>
public sealed class ModelThumbnailCameraTests
{
    [Theory]
    [InlineData(1f, 1f, 1f, 0f)]
    [InlineData(150f, 4f, 2f, 0f)]
    [InlineData(0.1f, 0.2f, 180f, 12000f)]
    [InlineData(0f, 0f, 0f, 0f)]
    public void CompleteBoundsStayInsideOrthographicFrame(float x, float y, float z, float origin)
    {
        var center = new Vector3(origin, -origin, origin);
        var bounds = new BethesdaViewerBounds(center - new Vector3(x, y, z), center + new Vector3(x, y, z));
        var frame = BethesdaSceneViewerCamera.CreateModelThumbnailFrame(bounds);
        Assert.Equal(0f, frame.Projection.M34);
        Assert.Equal(1f, frame.Projection.M44);
        for (var i = 0; i < 8; i++)
        {
            var point = new Vector4((i & 1) == 0 ? bounds.Minimum.X : bounds.Maximum.X,
                (i & 2) == 0 ? bounds.Minimum.Y : bounds.Maximum.Y,
                (i & 4) == 0 ? bounds.Minimum.Z : bounds.Maximum.Z, 1);
            var clip = Vector4.Transform(point, frame.ViewProjection);
            Assert.InRange(clip.X / clip.W, -1f, 1f);
            Assert.InRange(clip.Y / clip.W, -1f, 1f);
            Assert.InRange(clip.Z / clip.W, 0f, 1f);
        }
    }

    [Fact]
    public void FrontProjectsLowerLeftWithEqualAxisForeshorteningAndReversedDepth()
    {
        var frame = BethesdaSceneViewerCamera.CreateModelThumbnailFrame(new(new(-2), new(2)));
        Vector3 Project(Vector3 point) => Vector3.Transform(point, frame.ViewProjection);
        var center = Project(Vector3.Zero);
        var front = Project(Vector3.UnitY) - center;
        Assert.True(front.X < 0);
        Assert.True(front.Y < 0); // NDC up is positive; screen down is negative.
        var lengths = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }
            .Select(axis => { var d = Project(axis) - center; return new Vector2(d.X, d.Y).Length(); }).ToArray();
        Assert.InRange(MathF.Abs(lengths[0] - lengths[1]), 0, 0.00001f);
        Assert.InRange(MathF.Abs(lengths[1] - lengths[2]), 0, 0.00001f);
        var near = Project(frame.Position + frame.Forward * frame.NearPlane);
        var far = Project(frame.Position + frame.Forward * frame.FarPlane);
        Assert.InRange(near.Z, 0.9999f, 1.0001f);
        Assert.InRange(far.Z, -0.0001f, 0.0001f);
    }

    [Fact]
    public void MissingBoundsDoNotInventATileCamera() =>
        Assert.Throws<ArgumentException>(() => BethesdaSceneViewerCamera.CreateModelThumbnailFrame(null));
}
