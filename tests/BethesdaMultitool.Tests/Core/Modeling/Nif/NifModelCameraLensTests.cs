using System.Numerics;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut 2, the pure camera conventions: <see cref="NifModelCameraLens" /> (the lens of a stored frustum, its refusals
///     and its dropped shift) and <see cref="NifModelCameraBasis" /> (R P as an exact column permutation, and P's
///     quaternion). Expected values are derived here from the reads' formulas, not from the production code; every test
///     carries a control that fails.
/// </summary>
public sealed class NifModelCameraLensTests
{
    /// <summary>
    ///     A symmetric frustum gives yfov = 2 atan(Top) and aspect Right / Top exactly in double (the unit-distance reading:
    ///     (T - B) / 2 = T and (R - L) / (T - B) = R / T without rounding), the stored near and far, and no shift. Control:
    ///     the near-plane reading 2 atan(Top / Near) differs once Near is not 1.
    /// </summary>
    [Fact]
    public void Symmetric_IsTheUnitDistanceLens()
    {
        var frustum = new NifModelCameraFrustum(-0.7673269f, 0.7673269f, 0.5754952f, -0.5754952f, 4f, 5000f, 0);
        var result = NifModelCameraLens.Map(frustum);

        Assert.True(result.IsMapped);
        Assert.False(result.HasShift);
        var lens = Assert.IsType<ScenePerspectiveCamera>(result.Perspective);
        Assert.Equal(2 * Math.Atan(0.5754952f), lens.VerticalFieldOfViewRadians);
        Assert.Equal((double)0.7673269f / 0.5754952f, lens.AspectRatio);
        Assert.Equal(4d, lens.NearPlane);
        Assert.Equal(5000d, lens.FarPlane);
        Assert.Null(result.Orthographic);
        Assert.True(frustum.IsSymmetric);

        Assert.NotEqual(2 * Math.Atan(0.5754952f / 4f), lens.VerticalFieldOfViewRadians);
    }

    /// <summary>
    ///     An orthographic frustum (any non-zero byte) gives xmag = (R - L) / 2 and ymag = (T - B) / 2, keeps a signed
    ///     (mirrored) extent as Shared's signed magnitude and admits a zero near plane. Control: the same extents as a
    ///     perspective frustum refuse the mirrored one.
    /// </summary>
    [Fact]
    public void Orthographic_IsTheHalfExtentLens()
    {
        var result = NifModelCameraLens.Map(new NifModelCameraFrustum(-30f, 50f, 10f, -20f, 0f, 400f, 7));
        var lens = Assert.IsType<SceneOrthographicCamera>(result.Orthographic);
        Assert.Equal(40d, lens.XMagnitude);
        Assert.Equal(15d, lens.YMagnitude);
        Assert.Equal(0d, lens.NearPlane);
        Assert.Equal(400d, lens.FarPlane);
        Assert.Equal(0.25, result.ShiftX);
        Assert.Equal(-1d / 3, result.ShiftY, 15);

        var mirrored = NifModelCameraLens.Map(new NifModelCameraFrustum(50f, -30f, 10f, -20f, 0f, 400f, 1));
        Assert.Equal(-40d, mirrored.Orthographic!.XMagnitude);

        var perspective = NifModelCameraLens.Map(new NifModelCameraFrustum(50f, -30f, 10f, -20f, 1f, 400f, 0));
        Assert.False(perspective.IsMapped);
        Assert.Contains("mirrored", perspective.Refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An off-center perspective frustum keeps its extents (tan(yfov / 2) = (T - B) / 2, aspect (R - L) / (T - B)) and
    ///     reports the shift ((R + L) / (R - L), (T + B) / (T - B)). Control: the total-angle reading atan(T) - atan(B),
    ///     which would also rescale the image, differs from the lens on this frustum (it agrees only when symmetric).
    /// </summary>
    [Fact]
    public void Asymmetric_KeepsTheExtentsAndReportsTheShift()
    {
        var result = NifModelCameraLens.Map(new NifModelCameraFrustum(-0.25f, 0.75f, 0.5f, -0.25f, 1f, 10f, 0));
        var lens = Assert.IsType<ScenePerspectiveCamera>(result.Perspective);
        Assert.True(result.HasShift);
        Assert.Equal(0.5, result.ShiftX);
        Assert.Equal(1d / 3, result.ShiftY, 15);
        Assert.Equal(0.375, Math.Tan(lens.VerticalFieldOfViewRadians / 2), 15);
        Assert.Equal(1d / 0.75, lens.AspectRatio!.Value, 15);

        Assert.True(Math.Abs(Math.Atan(0.5) - Math.Atan(-0.25) - lens.VerticalFieldOfViewRadians) > 1e-3);
    }

    /// <summary>
    ///     Every frustum outside the lens domain is refused with its reason, never clamped. Control: the in-domain frustum
    ///     next to each maps.
    /// </summary>
    [Theory]
    [InlineData(float.NaN, 1f, 1f, -1f, 1f, 10f, (byte)0, "not finite")]
    [InlineData(-1f, 1f, float.PositiveInfinity, -1f, 1f, 10f, (byte)0, "not finite")]
    [InlineData(-1f, 1f, 1f, 1f, 1f, 10f, (byte)0, "zero or mirrored")]
    [InlineData(-1f, 1f, 1f, -1f, 0f, 10f, (byte)0, "near plane is not positive")]
    [InlineData(-1f, 1f, 1f, -1f, -1f, 10f, (byte)0, "near plane is not positive")]
    [InlineData(-1f, 1f, 1f, -1f, 10f, 10f, (byte)0, "far plane is not beyond")]
    [InlineData(-1f, -1f, 1f, -1f, 0f, 10f, (byte)1, "orthographic extent is zero")]
    [InlineData(-1f, 1f, 1f, -1f, -0.5f, 10f, (byte)1, "orthographic near plane is negative")]
    [InlineData(-1f, 1f, 1f, -1f, 5f, 2f, (byte)1, "far plane is not beyond")]
    public void OutOfDomain_IsRefused(float left, float right, float top, float bottom, float near, float far,
        byte orthographic, string reason)
    {
        var result = NifModelCameraLens.Map(new NifModelCameraFrustum(left, right, top, bottom, near, far,
            orthographic));
        Assert.False(result.IsMapped);
        Assert.Null(result.Perspective);
        Assert.Null(result.Orthographic);
        Assert.Contains(reason, result.Refusal, StringComparison.Ordinal);

        var control = NifModelCameraLens.Map(new NifModelCameraFrustum(-1f, 1f, 1f, -1f, 1f, 10f, orthographic));
        Assert.True(control.IsMapped);
    }

    /// <summary>
    ///     R P has the columns (c2, c1, -c0) of R, element for element, and the exporter basis becomes the identity.
    ///     Control: the transposed change of basis, R P^T (columns (-c2, c1, c0)), leaves the exporter basis at
    ///     diag(-1, 1, -1), so the identity pins the direction of P.
    /// </summary>
    [Fact]
    public void PostMultiply_IsTheExactColumnPermutation()
    {
        var rotation = NifModelCameraFixtures.GeneralRotation;
        var product = NifModelCameraBasis.PostMultiply(rotation);
        for (var row = 0; row < 3; row++)
        {
            Assert.Equal(BitConverter.SingleToUInt32Bits(rotation[row * 3 + 2]),
                BitConverter.SingleToUInt32Bits(product[row * 3]));
            Assert.Equal(BitConverter.SingleToUInt32Bits(rotation[row * 3 + 1]),
                BitConverter.SingleToUInt32Bits(product[row * 3 + 1]));
            Assert.Equal(BitConverter.SingleToUInt32Bits(-rotation[row * 3]),
                BitConverter.SingleToUInt32Bits(product[row * 3 + 2]));
        }

        var exporter = NifModelCameraBasis.PostMultiply(NifTestCameraBlock.ExporterBasis);
        float[] identity = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];
        Assert.True(exporter.Zip(identity).All(pair => pair.First == pair.Second),
            $"R P of the exporter basis is [{string.Join(", ", exporter)}]");

        var basis = NifTestCameraBlock.ExporterBasis;
        var transposed = new float[9];
        for (var row = 0; row < 3; row++)
        {
            transposed[row * 3] = -basis[row * 3 + 2];
            transposed[row * 3 + 1] = basis[row * 3 + 1];
            transposed[row * 3 + 2] = basis[row * 3];
        }

        float[] diagonal = [-1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, -1f];
        Assert.True(transposed.Zip(diagonal).All(pair => pair.First == pair.Second),
            $"control: R P^T of the exporter basis is [{string.Join(", ", transposed)}]");
    }

    /// <summary>
    ///     P's quaternion turns the glTF camera axes onto the NiCamera ones: local -Z to +X (the view direction), +Y to +Y
    ///     (up), +X to +Z (right). Control: the inverse quaternion sends -Z to -X instead.
    /// </summary>
    [Fact]
    public void Rotation_TurnsTheGltfAxesOntoTheNiCameraAxes()
    {
        var p = NifModelCameraBasis.Rotation;
        Assert.Equal(0f, p.X);
        Assert.Equal((float)-Math.Sqrt(0.5), p.Y);
        Assert.Equal(0f, p.Z);
        Assert.Equal((float)Math.Sqrt(0.5), p.W);
        Assert.True(Vector3.Distance(Vector3.UnitX, Vector3.Transform(-Vector3.UnitZ, p)) <= 1e-6f);
        Assert.True(Vector3.Distance(Vector3.UnitY, Vector3.Transform(Vector3.UnitY, p)) <= 1e-6f);
        Assert.True(Vector3.Distance(Vector3.UnitZ, Vector3.Transform(Vector3.UnitX, p)) <= 1e-6f);

        Assert.True(Vector3.Distance(-Vector3.UnitX, Vector3.Transform(-Vector3.UnitZ, Quaternion.Inverse(p))) <= 1e-6f);
    }
}
