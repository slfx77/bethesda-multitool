using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

public sealed class NifGeometryTransformUtilsTests
{
    [Fact]
    public void TransformNormals_RotatesAndRemovesUniformScaleWithoutDiscardingAuthoredMagnitude()
    {
        var source = new[]
        {
            0.25f, 0f, 0f,
            0f, 1f, 0f
        };
        var transform = Matrix4x4.CreateScale(4f) *
                        Matrix4x4.CreateRotationZ(MathF.PI / 2f);

        var transformed = NifGeometryTransformUtils.TransformNormals(source, transform);

        Assert.Equal(0.25f, Read(transformed, 0).Length(), 5);
        Assert.Equal(1f, Read(transformed, 1).Length(), 5);
        VectorAssert.Equal(Vector3.UnitY, Vector3.Normalize(Read(transformed, 0)), 1e-5f);
        VectorAssert.Equal(-Vector3.UnitX, Vector3.Normalize(Read(transformed, 1)), 1e-5f);
    }

    [Fact]
    public void TransformNormals_DegenerateVectorRemainsDegenerate()
    {
        var transformed = NifGeometryTransformUtils.TransformNormals(
            [0f, 0f, 0f],
            Matrix4x4.CreateScale(3f));

        VectorAssert.Equal(Vector3.Zero, Read(transformed, 0), 1e-5f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransformingInPlaceGivesTheSameValuesAsANewArray(bool identity)
    {
        var transform = identity
            ? Matrix4x4.Identity
            : Matrix4x4.CreateScale(1.37f) * Matrix4x4.CreateFromYawPitchRoll(0.3f, -1.1f, 2.2f) *
              Matrix4x4.CreateTranslation(4096.5f, -12.25f, 903f);
        float[] source = [0.25f, -0f, 7.5f, 0f, 0f, 0f, -113.125f, 0.0001f, 2048.75f];
        var points = (float[])source.Clone();
        var directions = (float[])source.Clone();

        NifGeometryTransformUtils.TransformPositions(points, transform, points);
        NifGeometryTransformUtils.TransformNormals(directions, transform, directions);

        Assert.Equal(NifGeometryTransformUtils.TransformPositions(source, transform), points);
        Assert.Equal(NifGeometryTransformUtils.TransformNormals(source, transform), directions);
    }

    private static Vector3 Read(float[] values, int vertex)
    {
        return new Vector3(values[vertex * 3], values[vertex * 3 + 1], values[vertex * 3 + 2]);
    }
}