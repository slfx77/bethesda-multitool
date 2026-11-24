using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Camera;

/// <summary>
///     Covers the translation the tolerant reference cull applies to centre its envelope ahead of the camera (the
///     lead). The lead-centred establishment frustum must still contain every exact frustum the cull cache accepts,
///     so the last test is the geometric proof for the frustum term of that superset argument.
/// </summary>
public sealed class FrustumTranslateTests
{
    private const float FovY = MathF.PI / 3f; // 60 degrees, the CameraState default
    private const float Aspect = 16f / 9f;
    private const float Near = 16f;
    private const float Far = 400_000f;

    // Position of Frustum.Near in Planes(): under reversed Z, the world far plane.
    private const int NearPlaneIndex = 4;

    private static readonly Vector3 Eye = new(12_345f, -6_789f, 2_048f);
    private static readonly float[] Corners = [-511f, 0f, 511f];
    private static readonly float[] Fractions = [-0.9f, 0f, 0.9f];
    private static readonly float[] Distances = [100f, 1_000f, 10_000f, 30_000f, 90_000f];

    /// <summary>The live camera's reversed-Z remap (CameraState.GetProjectionMatrix), as in
    /// FrustumWidenAngularTests.</summary>
    private static readonly Matrix4x4 ReverseZ = new(
        1f, 0f, 0f, 0f,
        0f, 1f, 0f, 0f,
        0f, 0f, -1f, 0f,
        0f, 0f, 1f, 1f);

    [Fact]
    public void Translate_moves_every_point_by_the_offset()
    {
        var frustum = Frustum.FromViewProjection(PerspectiveViewProj(Eye, ForwardFromYawPitch(0.7f, -0.15f)));
        var offset = new Vector3(300f, -200f, 50f);
        var moved = frustum.Translate(offset);

        var inside = 0;
        var outside = 0;
        for (var i = 0; i < 343; i++)
        {
            var point = Eye + new Vector3(Grid(i % 7), Grid((i / 7) % 7), Grid(i / 49));
            if (TouchesAPlane(frustum, point))
            {
                // A sphere just touching a plane: the two sides round differently there.
                continue;
            }

            var expected = frustum.IntersectsSphere(point, 1f);
            Assert.Equal(expected, moved.IntersectsSphere(point + offset, 1f));
            if (expected)
            {
                inside++;
            }
            else
            {
                outside++;
            }
        }

        Assert.True(inside > 0 && outside > 0, $"the grid must straddle the frustum ({inside} in, {outside} out)");
    }

    /// <summary>
    ///     The planes of the translated frustum equal those of a camera moved by the offset. Under reversed Z the
    ///     plane extracted into Near is the world far plane, 400,000 units out: its depth coefficient is a difference
    ///     of two numbers near 1 (1.00004 - 1), so FromViewProjection itself rounds that D by a few units at this eye,
    ///     differently for each eye. That plane is compared within 5e-5 x |D| (20 units); the other five within
    ///     1e-6 x |D| + 1e-3.
    /// </summary>
    [Fact]
    public void Translate_equals_the_moved_camera()
    {
        var forward = ForwardFromYawPitch(0.7f, -0.15f);
        var offset = new Vector3(300f, -200f, 50f);
        var translated = Planes(Frustum.FromViewProjection(PerspectiveViewProj(Eye, forward)).Translate(offset));
        var movedCamera = Planes(Frustum.FromViewProjection(PerspectiveViewProj(Eye + offset, forward)));

        for (var i = 0; i < movedCamera.Length; i++)
        {
            Assert.Equal(movedCamera[i].Normal.X, translated[i].Normal.X, 1e-5f);
            Assert.Equal(movedCamera[i].Normal.Y, translated[i].Normal.Y, 1e-5f);
            Assert.Equal(movedCamera[i].Normal.Z, translated[i].Normal.Z, 1e-5f);
            var depth = MathF.Abs(movedCamera[i].D);
            var tolerance = i == NearPlaneIndex ? 5e-5f * depth : (1e-6f * depth) + 1e-3f;
            Assert.Equal(movedCamera[i].D, translated[i].D, tolerance);
        }
    }

    /// <summary>
    ///     The establishment cull of a re-cull led by <paramref name="x" />, <paramref name="y" />,
    ///     <paramref name="z" /> (each lead 384 long) contains, within the cull's frustum slack of 512 x 1.7321, every
    ///     point of every exact frustum the cull cache then accepts: cameras anywhere in the led box (the 27 corner,
    ///     edge and centre offsets of 511 per axis, plus the actual eye) turned by up to 3.9 degrees.
    /// </summary>
    [Theory]
    [InlineData(384f, 0f, 0f)]
    [InlineData(271.5f, -271.5f, 0f)]
    [InlineData(0f, 0f, -384f)]
    public void Lead_centred_establishment_contains_every_camera_in_its_envelope(float x, float y, float z)
    {
        const float slack = 4f * MathF.PI / 180f;
        const float turn = 3.9f * MathF.PI / 180f;
        var lead = new Vector3(x, y, z);
        var baseForward = ForwardFromYawPitch(0.7f, -0.15f);
        var establishment = Frustum
            .FromViewProjection(PerspectiveViewProj(Eye, baseForward))
            .Translate(lead)
            .WidenAngular(slack, 99_202f, out var widened);
        Assert.True(widened);

        var right = Vector3.Normalize(Vector3.Cross(baseForward, Vector3.UnitZ));
        var up = Vector3.Cross(right, baseForward);
        Vector3[] forwards =
        [
            baseForward,
            Rotated(baseForward, right, turn),
            Rotated(baseForward, up, turn),
            Rotated(baseForward, Vector3.Normalize(right + up), turn),
            Rotated(baseForward, Vector3.Normalize(right - up), turn)
        ];
        var cameras = new List<Vector3> { Eye };
        foreach (var dx in Corners)
        {
            foreach (var dy in Corners)
            {
                foreach (var dz in Corners)
                {
                    cameras.Add(Eye + lead + new Vector3(dx, dy, dz));
                }
            }
        }

        var checkedPoints = 0;
        foreach (var camera in cameras)
        {
            foreach (var forward in forwards)
            {
                checkedPoints += CheckRays(establishment, camera, forward);
            }
        }

        Assert.Equal(28 * 5 * 9 * 5, checkedPoints);
    }

    // Points along nine rays inside the exact frustum of (camera, forward), each asserted inside the establishment
    // frustum within the cull's frustum slack (FrustumCullMargin only adds to it).
    private static int CheckRays(Frustum establishment, Vector3 camera, Vector3 forward)
    {
        var exact = Frustum.FromViewProjection(PerspectiveViewProj(camera, forward));
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitZ));
        var up = Vector3.Cross(right, forward);
        var tanY = MathF.Tan(FovY / 2f);
        var tanX = tanY * Aspect;
        var count = 0;
        foreach (var fx in Fractions)
        {
            foreach (var fy in Fractions)
            {
                var direction = Vector3.Normalize(forward + (fx * tanX * right) + (fy * tanY * up));
                foreach (var distance in Distances)
                {
                    var point = camera + (direction * distance);
                    if (!exact.IntersectsSphere(point, 0f))
                    {
                        Assert.Fail($"sample {point} is not inside the exact frustum of camera {camera}");
                    }

                    if (!establishment.IntersectsSphere(point, 512f * 1.7321f))
                    {
                        Assert.Fail($"point {point} seen from camera {camera} facing {forward} is outside the "
                                    + "lead-centred establishment frustum");
                    }

                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///     The live convention of FrustumWidenAngularTests (same lens, same reversed-Z remap), built as translation
    ///     x rotation so that two eyes with one forward share bit-identical rotation rows. A look-at target of
    ///     eye + forward would be rounded at the eye's magnitude (up to 1e-3 at 12,345), differently for each eye.
    /// </summary>
    private static Matrix4x4 PerspectiveViewProj(Vector3 eye, Vector3 forward)
    {
        return Matrix4x4.CreateTranslation(-eye)
               * Matrix4x4.CreateLookAt(Vector3.Zero, forward, Vector3.UnitZ)
               * Matrix4x4.CreatePerspectiveFieldOfView(FovY, Aspect, Near, Far)
               * ReverseZ;
    }

    private static Vector3 ForwardFromYawPitch(float yaw, float pitch)
    {
        var cp = MathF.Cos(pitch);
        return new Vector3(MathF.Sin(yaw) * cp, MathF.Cos(yaw) * cp, MathF.Sin(pitch));
    }

    private static Vector3 Rotated(Vector3 vector, Vector3 axis, float radians)
    {
        return Vector3.Normalize(Vector3.Transform(vector, Matrix4x4.CreateFromAxisAngle(axis, radians)));
    }

    private static float Grid(int index) => -20_000f + (index * 40_000f / 6f);

    private static Plane[] Planes(Frustum frustum)
    {
        return [frustum.Left, frustum.Right, frustum.Bottom, frustum.Top, frustum.Near, frustum.Far];
    }

    // True when the signed distance to a plane is within 0.5 unit of -1, where a sphere of radius 1 just touches it.
    private static bool TouchesAPlane(Frustum frustum, Vector3 point)
    {
        foreach (var plane in Planes(frustum))
        {
            if (MathF.Abs(Vector3.Dot(plane.Normal, point) + plane.D + 1f) < 0.5f)
            {
                return true;
            }
        }

        return false;
    }
}
