// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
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

    /// <summary>
    ///     The one-argument frame is the stated-eye frame at (-1, 1, 1), the classic tile's default eye. Near miss: two
    ///     spellings of the default that drift apart.
    /// </summary>
    [Fact]
    public void TheDefaultFrameIsTheStatedFrameAtTheDefaultEye()
    {
        var bounds = new BethesdaViewerBounds(new(-3, -1, 0), new(5, 2, 7));
        var implicitEye = BethesdaSceneViewerCamera.CreateModelThumbnailFrame(bounds);
        var statedEye = BethesdaSceneViewerCamera.CreateModelThumbnailFrame(bounds,
            BethesdaSceneViewerCamera.ModelThumbnailEyeDirection);

        Assert.Equal(new Vector3(-1, 1, 1), BethesdaSceneViewerCamera.ModelThumbnailEyeDirection);
        Assert.Equal(ClassicMeshThumbnailEye.Default, BethesdaSceneViewerCamera.ModelThumbnailEyeDirection);
        Assert.Equal(implicitEye.ViewProjection, statedEye.ViewProjection);
        Assert.Equal(implicitEye.Position, statedEye.Position);
    }

    /// <summary>
    ///     A lower eye, (1, 1, -1): the camera sits below the center and looks up along (-1, -1, 1), the bounds stay
    ///     inside the frame, and +Z still projects screen-up (the model is looked up at, not rolled).
    /// </summary>
    [Fact]
    public void ALowerEyeLooksUpWithZStillScreenUp()
    {
        var bounds = new BethesdaViewerBounds(new(-2), new(2));
        var frame = BethesdaSceneViewerCamera.CreateModelThumbnailFrame(bounds, new Vector3(1, 1, -1));
        Vector3 Project(Vector3 point) => Vector3.Transform(point, frame.ViewProjection);

        Assert.True(frame.Position.Z < 0);
        var expectedForward = Vector3.Normalize(new Vector3(-1, -1, 1));
        Assert.InRange(Vector3.Dot(frame.Forward, expectedForward), 0.99999f, 1.00001f);
        Assert.True((Project(Vector3.UnitZ) - Project(Vector3.Zero)).Y > 0);
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector4((i & 1) == 0 ? -2 : 2, (i & 2) == 0 ? -2 : 2, (i & 4) == 0 ? -2 : 2, 1);
            var clip = Vector4.Transform(corner, frame.ViewProjection);
            Assert.InRange(clip.X / clip.W, -1f, 1f);
            Assert.InRange(clip.Y / clip.W, -1f, 1f);
            Assert.InRange(clip.Z / clip.W, 0f, 1f);
        }
    }

    /// <summary>An eye along the +Z up hint, or not finite, is refused before any framing.</summary>
    [Fact]
    public void AnEyeTheUpHintCannotOrientIsRefused()
    {
        var bounds = new BethesdaViewerBounds(new(-2), new(2));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BethesdaSceneViewerCamera.CreateModelThumbnailFrame(bounds, Vector3.UnitZ));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BethesdaSceneViewerCamera.CreateModelThumbnailFrame(bounds, new Vector3(float.NaN, 1, 1)));
    }
}
