using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     Which side of a triangle a top view takes as its front, and whether that front faces up: the 3D renderer's
///     reflection rule (textured 2D maps design, section 3.3 and finding 7), so the top view keeps exactly the faces the 3D
///     view fronts.
/// </summary>
/// <remarks>
///     <para>
///         Carried from Shared's internal <c>SceneWindingPolicy.CompensatesReflection</c> and
///         <c>SceneRigidOrientation.GetSign</c> (Slfx77.Multitool.WinUI.Direct3D12, pin 206d7629), which the 3D view culls
///         with; both are internal to that assembly. A rigid draw whose world transform reflects keeps its authored front, so
///         its front is the side opposite its drawn winding (sign -1); a document that declares
///         <see cref="SceneReflectedFaceRule.DrawnWinding" /> gets no compensation, and neither does a skinned draw (sign +1).
///         An exactly singular rigid transform has no orientation (sign 0) and its triangles are dropped. The sign is exact:
///         a Double filter decides separated signs and exact dyadic integer arithmetic decides the rest, never a rounded zero.
///     </para>
///     <para>
///         The top view evaluates in the document frame and applies no presentation correction: the 3D view multiplies in a
///         per-node correction that depends on the view (billboards and other camera-facing nodes), and the top view skips
///         those nodes.
///     </para>
/// </remarks>
internal static class TopDownFacing
{
    /// <summary>
    ///     The smallest up component of a kept triangle's front normal, as a fraction of the normal's length: anything up
    ///     to vertical, slopes and roofs included.
    /// </summary>
    public const double MinimumUpFraction = 1e-4;

    /// <summary>Sixteen Double unit roundoffs, the conservative error filter of the carried determinant sign.</summary>
    private const double ErrorFactor = 16d / 9007199254740992d;

    /// <summary>The front sign of a draw (see the type remarks).</summary>
    /// <param name="world">The draw's finite affine world transform.</param>
    /// <param name="skinned">Whether joint deformation positions the draw.</param>
    /// <param name="reflectedFaces">The model's declared reflection rule, or null.</param>
    /// <returns>+1 or -1, the sign that turns the drawn winding's normal into the front normal; 0 to drop the draw.</returns>
    public static int FrontSign(Matrix4x4 world, bool skinned, SceneReflectedFaces? reflectedFaces)
    {
        if (reflectedFaces?.Rule == SceneReflectedFaceRule.DrawnWinding || skinned)
        {
            return 1;
        }

        return DeterminantSign(world);
    }

    /// <summary>
    ///     The exact sign of a transform's linear determinant: -1 for a reflection, 0 for an exactly singular block, +1
    ///     otherwise (Shared's <c>SceneRigidOrientation.GetSign</c>, carried unchanged).
    /// </summary>
    /// <param name="matrix">A finite affine transform.</param>
    /// <returns>The sign.</returns>
    public static int DeterminantSign(Matrix4x4 matrix)
    {
        var a = (double)matrix.M11 * matrix.M22 * matrix.M33;
        var b = (double)matrix.M12 * matrix.M23 * matrix.M31;
        var c = (double)matrix.M13 * matrix.M21 * matrix.M32;
        var d = (double)matrix.M13 * matrix.M22 * matrix.M31;
        var e = (double)matrix.M12 * matrix.M21 * matrix.M33;
        var f = (double)matrix.M11 * matrix.M23 * matrix.M32;
        var determinant = a + b + c - d - e - f;
        var magnitude = Math.Abs(a) + Math.Abs(b) + Math.Abs(c) + Math.Abs(d) + Math.Abs(e) + Math.Abs(f);
        if (!(magnitude > 0))
        {
            return 0;
        }

        if (Math.Abs(determinant) > magnitude * ErrorFactor)
        {
            return Math.Sign(determinant);
        }

        var m11 = ScaledInteger(matrix.M11);
        var m12 = ScaledInteger(matrix.M12);
        var m13 = ScaledInteger(matrix.M13);
        var m21 = ScaledInteger(matrix.M21);
        var m22 = ScaledInteger(matrix.M22);
        var m23 = ScaledInteger(matrix.M23);
        var m31 = ScaledInteger(matrix.M31);
        var m32 = ScaledInteger(matrix.M32);
        var m33 = ScaledInteger(matrix.M33);
        return (m11 * (m22 * m33 - m23 * m32) - m12 * (m21 * m33 - m23 * m31) +
                m13 * (m21 * m32 - m22 * m31)).Sign;
    }

    /// <summary>
    ///     Whether a triangle's front faces up: its geometric normal (b - a) x (c - a), times the front sign, has an up
    ///     component of at least <see cref="MinimumUpFraction" /> of its length. With <paramref name="bothSides" /> either
    ///     side may face up (an adapter whose engine shows a double-sided surface's back from above).
    /// </summary>
    /// <param name="a">The first corner in document coordinates.</param>
    /// <param name="b">The second corner.</param>
    /// <param name="c">The third corner.</param>
    /// <param name="frontSign">The draw's front sign (<see cref="FrontSign" />); 0 never faces up.</param>
    /// <param name="up">The unit up direction.</param>
    /// <param name="bothSides">Whether the back counts as well.</param>
    /// <returns>True when the triangle is kept.</returns>
    public static bool FacesUp(Vector3 a, Vector3 b, Vector3 c, int frontSign, (double X, double Y, double Z) up,
        bool bothSides = false)
    {
        if (frontSign == 0)
        {
            return false;
        }

        var abx = (double)b.X - a.X;
        var aby = (double)b.Y - a.Y;
        var abz = (double)b.Z - a.Z;
        var acx = (double)c.X - a.X;
        var acy = (double)c.Y - a.Y;
        var acz = (double)c.Z - a.Z;
        var nx = aby * acz - abz * acy;
        var ny = abz * acx - abx * acz;
        var nz = abx * acy - aby * acx;
        var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (!(length > 0) || !double.IsFinite(length))
        {
            return false;
        }

        var along = frontSign * (nx * up.X + ny * up.Y + nz * up.Z);
        if (bothSides)
        {
            along = Math.Abs(along);
        }

        return along > 0 && along >= MinimumUpFraction * length;
    }

    /// <summary>One finite binary32 coefficient as its exact signed value times two to the power 149.</summary>
    private static BigInteger ScaledInteger(float value)
    {
        var bits = BitConverter.SingleToUInt32Bits(value);
        var exponent = (int)((bits >> 23) & 255);
        var significand = bits & 0x7FFFFF;
        if (exponent != 0)
        {
            significand |= 0x800000;
        }

        var integer = new BigInteger(significand) << Math.Max(0, exponent - 1);
        return (bits & 0x80000000) != 0 ? -integer : integer;
    }
}
