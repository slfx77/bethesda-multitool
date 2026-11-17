namespace BethesdaMultitool.Core.Formats.Xngine.Mesh;

/// <summary>
///     One texture gradient of a Daggerfall plane (u or v) as FALL.EXE's 0x13FF65 stores it: three components in the
///     program's fixed point, where <c>G . (P - P0) / 2^33</c> is the change in stored units (1/16 texel) from corner 0
///     to the point <c>P</c> (native units). <see cref="DaggerfallPlaneTextureRule" /> builds it.
/// </summary>
/// <param name="X">The x component.</param>
/// <param name="Y">The y component.</param>
/// <param name="Z">The z component.</param>
internal readonly record struct DaggerfallGradientVector(long X, long Y, long Z)
{
    /// <summary>The exact dot product with a point difference in native units (no rounding, no overflow).</summary>
    /// <param name="dx">The x difference.</param>
    /// <param name="dy">The y difference.</param>
    /// <param name="dz">The z difference.</param>
    /// <returns>The dot product.</returns>
    public Int128 Dot(long dx, long dy, long dz)
    {
        return (Int128)X * dx + (Int128)Y * dy + (Int128)Z * dz;
    }
}

/// <summary>
///     A Daggerfall plane's two texture gradients as FALL.EXE keeps them (<see cref="U" />, <see cref="V" />: each
///     final component reduced modulo 2^32 to a signed dword) and the same arithmetic with that last reduction left out
///     (<see cref="UnwrappedU" />, <see cref="UnwrappedV" />: the gradient the plain differences describe).
/// </summary>
/// <param name="U">The u gradient the program stores (wrapped).</param>
/// <param name="V">The v gradient the program stores (wrapped).</param>
/// <param name="UnwrappedU">The u gradient without the final 32-bit reduction.</param>
/// <param name="UnwrappedV">The v gradient without the final 32-bit reduction.</param>
internal sealed record DaggerfallPlaneGradient(
    DaggerfallGradientVector U,
    DaggerfallGradientVector V,
    DaggerfallGradientVector UnwrappedU,
    DaggerfallGradientVector UnwrappedV)
{
    /// <summary>Whether the 32-bit reduction changed the u gradient.</summary>
    public bool UWraps => U != UnwrappedU;

    /// <summary>Whether the 32-bit reduction changed the v gradient.</summary>
    public bool VWraps => V != UnwrappedV;

    /// <summary>Whether the 32-bit reduction changed either gradient.</summary>
    public bool Wraps => UWraps || VWraps;
}

/// <summary>
///     One Daggerfall plane under FALL.EXE's texture rule: its gradients and, per stored corner in stored order, the u
///     and v the WRAPPED gradients give there, in stored units (1/16 texel).
/// </summary>
/// <param name="Gradient">The plane's gradients.</param>
/// <param name="Corners">The value at every corner, corner 0 first.</param>
internal sealed record DaggerfallPlaneUv(DaggerfallPlaneGradient Gradient, IReadOnlyList<(int U, int V)> Corners);

/// <summary>
///     FALL.EXE's texture rule for a Daggerfall model plane (DAGGERFALL ONLY: Battlespire and Redguard keep the
///     reference rule until their own programs are read). Read from FALL.EXE 1.07 on 2026-11-16
///     (<c>TestOutput/matrix-plan-20261116/DF-PLANE-UV/READ.md</c>, its section "For a writer") and confirmed by an
///     independent reader with its own loader, an emulation of the program's routine over all 10,251 ARCH3D records and
///     its own arithmetic (<c>DF-PLANE-UV/verify/VERIFY.md</c>, claims V1 to V7).
/// </summary>
/// <remarks>
///     <para>
///         When a model is loaded (sub_85407 -> 0x13FE15 -> 0x13FF0E), every plane whose texture word is 0x100 or more
///         gets, once, a texture gradient built from corners 0, 1 and 2 ONLY (0x13FF65): corner 1's stored u and v are
///         differences from corner 0, corner 2's from corner 1, and corners 3 and later are read by nothing on this
///         path. No object id is tested anywhere on it (the reference's packed-UV unfold for ids below 905 has no
///         counterpart). Intermediate products and divisions are 64-bit (<c>imul</c>/<c>adc</c>, <c>shld</c>,
///         <c>idiv</c>); the final multiply-and-add of each component is 32-bit: <c>imul r32, m32</c> and <c>add</c> at
///         0x140131..0x140145 (u.x, u.y), 0x14015F..0x14016F (u.z) and 0x14018C..0x1401C8 (v), so each component is
///         kept modulo 2^32 as a signed dword, and the draw reads only that dword (0x15BAC0). THAT WRAP is the
///         difference from the plain differences: on 5,182 of the 191,323 retail gradient planes, in 766 records (657
///         planes in 144 records below id 905).
///     </para>
///     <para>
///         The arithmetic below is READ.md's "For a writer", operation for operation, with <c>w32</c> the low 32 bits
///         as a signed value, divisions truncating toward zero as <c>idiv</c> does and <c>&gt;&gt;</c> an arithmetic
///         shift of the 64-bit value (only its low 32 bits are kept after it, which a 64-bit wrap of the sums cannot
///         change). The verifier's transcription of the same section matched its own on 200 of 200 planes. A quotient
///         the program would fault on (#DE) cannot be reproduced; no retail plane has one (VERIFY V3, V6).
///     </para>
///     <para>
///         The corner values (<see cref="ForPlane" />) evaluate the wrapped gradient exactly in 128-bit integers on the
///         DIFFERENCE <c>P - P0</c> (never on absolute coordinates, so a plane far from the origin loses nothing),
///         convert once to double (exact below 2^53) and round to the nearest stored unit, at most 1/32 texel off. The
///         units link between the gradient and corner 0's stored units through the draw is INFERRED by both reads (the
///         run-time patched multipliers at 0x15BBDB / 0x15BBE2 were not traced); corner 0's own 4-bit spill into v
///         (0x13FE78) moves less than 1/16 texel and is left out, as READ.md allows.
///     </para>
/// </remarks>
internal static class DaggerfallPlaneTextureRule
{
    /// <summary>
    ///     The stable identity of this rule, recorded in a Daggerfall document's <c>bmt.xngine.uv-rule</c> native row
    ///     beside the reference rule's id (which still names the values of the coordinates that do not wrap).
    /// </summary>
    public const string RuleId = "bmt.xngine.daggerfall-plane-gradient/1";

    /// <summary>The smallest texture word that gets a gradient (0x13FF42 <c>cmp word [ebx + 2], 0x100</c>).</summary>
    public const int MinimumTextureWord = 0x100;

    /// <summary>The fixed-point shift of a gradient: <c>G . (P - P0) / 2^33</c> is in stored units.</summary>
    public const int GradientShift = 33;

    private static readonly double GradientScale = Math.ScaleB(1.0, GradientShift);

    /// <summary>
    ///     The plane gradients 0x13FF65 builds from corners 0 to 2: the points in native units and corner 1's and 2's
    ///     stored u and v (signed 16-bit values, read with <c>movsx</c>). Null when the first edge or the
    ///     orthogonalized second edge has no length (L or M is 0), where the program computes nothing.
    /// </summary>
    /// <param name="p0">Corner 0's point.</param>
    /// <param name="p1">Corner 1's point.</param>
    /// <param name="p2">Corner 2's point.</param>
    /// <param name="u1">Corner 1's stored u.</param>
    /// <param name="v1">Corner 1's stored v.</param>
    /// <param name="u2">Corner 2's stored u.</param>
    /// <param name="v2">Corner 2's stored v.</param>
    /// <returns>The gradients, or null.</returns>
    public static DaggerfallPlaneGradient? Gradient(XnGineMeshPoint p0, XnGineMeshPoint p1, XnGineMeshPoint p2, int u1,
        int v1, int u2, int v2)
    {
        unchecked
        {
            var ax = W32((long)p1.X - p0.X);
            var ay = W32((long)p1.Y - p0.Y);
            var az = W32((long)p1.Z - p0.Z);
            var l = W32((ax * ax + ay * ay + az * az) >> 8);
            if (l == 0)
            {
                return null;
            }

            var bx = W32((long)p2.X - p1.X);
            var by = W32((long)p2.Y - p1.Y);
            var bz = W32((long)p2.Z - p1.Z);
            var t = W32(((ax * bx + ay * by + az * bz) << 8) / l);
            bx = W32(bx - W32((t * ax) >> 16));
            by = W32(by - W32((t * ay) >> 16));
            bz = W32(bz - W32((t * az) >> 16));
            var a = new DaggerfallGradientVector(W32((ax << 25) / l), W32((ay << 25) / l), W32((az << 25) / l));
            var m = W32((bx * bx + by * by + bz * bz) >> 8);
            if (m == 0)
            {
                return null;
            }

            var b = new DaggerfallGradientVector(W32((bx << 25) / m), W32((by << 25) / m), W32((bz << 25) / m));
            var u = Component((short)u1, (short)u2, t, a, b);
            var v = Component((short)v1, (short)v2, t, a, b);
            return new DaggerfallPlaneGradient(Wrap(u), Wrap(v), u, v);
        }
    }

    /// <summary>
    ///     A Daggerfall plane under the program's rule: null when the plane gets no gradient (texture word below
    ///     <see cref="MinimumTextureWord" />, fewer than three corners, or L or M zero); otherwise its gradients and
    ///     every corner's value from the WRAPPED gradients (corner 0 is its stored value exactly).
    /// </summary>
    /// <param name="mesh">The mesh, parsed with Daggerfall's 8-byte plane headers and its stored values.</param>
    /// <param name="plane">One of its planes.</param>
    /// <returns>The plane's values, or null.</returns>
    /// <exception cref="ArgumentException">The mesh was read with Battlespire's plane layout.</exception>
    public static DaggerfallPlaneUv? ForPlane(XnGineMesh mesh, XnGinePlane plane)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(plane);
        if (mesh.Layout != XnGineMeshLayout.Daggerfall)
        {
            throw new ArgumentException("FALL.EXE's plane texture rule is Daggerfall's; this mesh has another layout.",
                nameof(mesh));
        }

        if (plane.TextureBits < MinimumTextureWord || plane.Points.Count < 3)
        {
            return null;
        }

        var c0 = plane.Points[0];
        var c1 = plane.Points[1];
        var c2 = plane.Points[2];
        var p0 = mesh.Points[c0.PointIndex];
        var gradient = Gradient(p0, mesh.Points[c1.PointIndex], mesh.Points[c2.PointIndex], c1.U, c1.V, c2.U, c2.V);
        if (gradient is null)
        {
            return null;
        }

        var corners = new (int U, int V)[plane.Points.Count];
        for (var i = 0; i < corners.Length; i++)
        {
            var point = mesh.Points[plane.Points[i].PointIndex];
            long dx = (long)point.X - p0.X, dy = (long)point.Y - p0.Y, dz = (long)point.Z - p0.Z;
            corners[i] = (Evaluate(c0.U, gradient.U.Dot(dx, dy, dz)), Evaluate(c0.V, gradient.V.Dot(dx, dy, dz)));
        }

        return new DaggerfallPlaneUv(gradient, corners);
    }

    /// <summary>
    ///     One gradient from corner 1's and 2's stored values (0x140119..0x1401C8): <c>s = w32(c2 - w32((c1 t) &gt;&gt;
    ///     16))</c>, then <c>c1 A_i + s B_i</c> per component, WITHOUT the final reduction (the caller wraps).
    /// </summary>
    private static DaggerfallGradientVector Component(long c1, long c2, long t, DaggerfallGradientVector a,
        DaggerfallGradientVector b)
    {
        unchecked
        {
            var s = W32(c2 - W32((c1 * t) >> 16));
            return new DaggerfallGradientVector(c1 * a.X + s * b.X, c1 * a.Y + s * b.Y, c1 * a.Z + s * b.Z);
        }
    }

    /// <summary>
    ///     Each component reduced modulo 2^32 to a signed dword, as the program's 32-bit <c>add</c> leaves it.
    /// </summary>
    private static DaggerfallGradientVector Wrap(DaggerfallGradientVector g)
    {
        return new DaggerfallGradientVector(W32(g.X), W32(g.Y), W32(g.Z));
    }

    /// <summary>The low 32 bits of a value as a signed dword.</summary>
    private static long W32(long value)
    {
        return unchecked((int)value);
    }

    /// <summary>Corner 0's stored value plus the gradient's change, rounded to the nearest stored unit.</summary>
    private static int Evaluate(int origin, Int128 dot)
    {
        var value = Math.Round(origin + (double)dot / GradientScale, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }
}
