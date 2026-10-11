using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     GAME.EXE's point lights on Battlespire mesh faces and flats (docs/formats/battlespire-bsi-lighting-20261008.md
///     sections 7 to 9), for <see cref="BattlespirePointLight" />s: which lights a placed mesh lists, which of those a face
///     registers, the light the face draws at, and the light a flat draws at.
/// </summary>
/// <remarks>
///     <para>
///         <b>Listing</b> (read, <c>sub_af582</c>): a light is on a placed mesh's list when
///         |P - O|^2 - (r + R)^2 &lt;= 0, O the placement's position and R the mesh header's radius / 256; the list keeps the
///         light list's order and holds each light in the mesh's frame, R^T (P - O) (R the placement rotation of RE-27).
///     </para>
///     <para>
///         <b>Registration</b> (read <c>sub_8d000</c>, <c>sub_8d071</c>, <c>sub_89354</c>; verifier v04 400 of 400, near
///         misses: no front test 269, no plane test 395, no five-light cap 256): only when the face's own light
///         L_face = min((b &lt;&lt; 8) + A, 0x3F00) is below 0x3F00; then, in list order and up to five, a light whose sphere
///         reaches the face's (((r + rp)^2 - dx^2) - dy^2) - dz^2 &gt;= 0, whose distance from the face's plane
///         |n . (l - C)| is below r, and that lies in front, n . (l - C) &gt; 0 (C, rp and n the face's
///         <see cref="BattlespireFaceSphere" />).
///     </para>
///     <para>
///         <b>Light</b> (read, emulated <c>sub_afa80</c>; verifier v06 2,000 of 2,000 under the control word 0x0C7F):
///         L = clamp(L_face + trunc(s), 0, 0x3F00), s the float32 sum, in registration order, of I' - slope x d^2 over the
///         registered lights with d^2 &lt;= r^2, where with exactly five registered the second and third exchange their d^2
///         (<c>sub_afe67</c> lacks the <c>fxch</c> its siblings have, 0xAFF01..0xAFF09). GAME.EXE takes that sample every
///         8 pixels along each span and interpolates the row pointer per pixel; <see cref="Sample" /> takes it once, at
///         the point it is given (a scene passes the face's centroid, a stated approximation; a face that registers no
///         light is exact).
///     </para>
///     <para>
///         <b>Flats</b> (read, emulated <c>sub_8bc56</c>; v06 1,500 of 1,500): L = A plus, for every light whose
///         d^2 &lt; r^2 (strictly) at the flat's position, trunc(I' - slope x d^2), saturating at 0x3F00; no list, no front
///         test and no cap.
///     </para>
///     <para>
///         Arithmetic: float32 rounded to nearest per operation, every float-to-integer step truncated, the model the
///         verifier scored against GAME.EXE's truncating x87 arithmetic; the order of every sum is GAME.EXE's.
///     </para>
/// </remarks>
internal static class BattlespirePointLighting
{
    /// <summary>The most lights one face registers.</summary>
    public const int MaximumRegistered = 5;

    /// <summary>The rule faces and flats are lit by.</summary>
    public const string RuleId = "bmt.battlespire.light.point-face-flat/1";

    /// <summary>The rule, in words.</summary>
    public const string Rule =
        "a placed mesh lists a light when |P - O|^2 <= (r + R)^2 (sub_af582); a face whose L_face is below 0x3F00 " +
        "registers, in list order and up to five, each listed light whose sphere reaches the face's bounding sphere, whose " +
        "distance from the face's plane is below r and that lies in front of it (sub_8d071, sub_89354); " +
        "L = clamp(L_face + trunc(sum of I' - slope x d^2 over registered lights with d^2 <= r^2), 0, 0x3F00), float32, " +
        "the second and third d^2 exchanged when five are registered (sub_afa80, sub_afe67); a flat adds " +
        "trunc(I' - slope x d^2) for every light with d^2 < r^2 at its position, saturating at 0x3F00 (sub_8bc56)";

    /// <summary>Where a scene samples a face's light, and why that is an approximation.</summary>
    public const string SampleNote =
        "each face's light is sampled once, at its centroid (the mean of its corners in BS6 units, which is also the " +
        "centre of the sphere GAME.EXE registers lights against); GAME.EXE samples L every 8 pixels along each span and " +
        "interpolates the row pointer per pixel, so a face a light reaches shades across its surface where this view " +
        "draws one row; a face that registers no light draws exactly the game's row";

    /// <summary>
    ///     Whether a placed mesh lists a light, and the light's position in the mesh's frame (<c>sub_af582</c>).
    /// </summary>
    /// <param name="light">The light.</param>
    /// <param name="origin">The placement's position, in BS6 units.</param>
    /// <param name="rotation">The placement rotation R (mesh frame to level), nine floats row by row.</param>
    /// <param name="meshRadius">The mesh header's radius / 256.</param>
    /// <param name="local">The light in the mesh's frame, R^T (P - O), when listed.</param>
    /// <returns>True when the light's sphere reaches the mesh's.</returns>
    public static bool TryList(BattlespirePointLight light, Vector3 origin, ReadOnlySpan<float> rotation,
        float meshRadius, out Vector3 local)
    {
        ArgumentNullException.ThrowIfNull(light);
        if (rotation.Length != 9)
        {
            throw new ArgumentException("A rotation is nine floats.", nameof(rotation));
        }

        var dx = light.Position.X - origin.X;
        var dy = light.Position.Y - origin.Y;
        var dz = light.Position.Z - origin.Z;
        var reach = light.Radius + meshRadius;
        var reachSquared = reach * reach;
        var excess = LengthSquared(dx, dy, dz) - reachSquared;
        if (excess > 0f)
        {
            local = default;
            return false;
        }

        local = new Vector3(Dot(dx, rotation[0], dy, rotation[3], dz, rotation[6]),
            Dot(dx, rotation[1], dy, rotation[4], dz, rotation[7]),
            Dot(dx, rotation[2], dy, rotation[5], dz, rotation[8]));
        return true;
    }

    /// <summary>
    ///     The lights a face registers (<c>sub_8d071</c>, <c>sub_89354</c>), in list order and at most five; the caller
    ///     calls this only for a face whose L_face is below 0x3F00, as <c>sub_8d000</c> does.
    /// </summary>
    /// <param name="listed">The placed mesh's light list.</param>
    /// <param name="face">The face's sphere and normal.</param>
    /// <param name="registered">Receives the registered lights' positions in <paramref name="listed" />.</param>
    /// <returns>How many lights registered, 0..5.</returns>
    public static int Register(ReadOnlySpan<BattlespireListedLight> listed, BattlespireFaceSphere face,
        Span<int> registered)
    {
        if (registered.Length < MaximumRegistered)
        {
            throw new ArgumentException("Room for five registered lights is required.", nameof(registered));
        }

        var count = 0;
        for (var i = 0; i < listed.Length && count < MaximumRegistered; i++)
        {
            var light = listed[i].Light;
            var dx = listed[i].Local.X - face.Center.X;
            var dy = listed[i].Local.Y - face.Center.Y;
            var dz = listed[i].Local.Z - face.Center.Z;
            if (!ReachesSphere(light.Radius, face.Radius, dx, dy, dz) ||
                !ReachesPlane(light.Radius, face.Normal, dx, dy, dz) || !InFront(face.Normal, dx, dy, dz))
            {
                continue;
            }

            registered[count] = i;
            count++;
        }

        return count;
    }

    /// <summary>
    ///     The light at one point of a face from its registered lights (<c>sub_afa80</c>, see the type remarks).
    /// </summary>
    /// <param name="listed">The placed mesh's light list.</param>
    /// <param name="registered">The registered lights' positions in <paramref name="listed" />, in registration order.</param>
    /// <param name="point">The sampled point, in the mesh's frame.</param>
    /// <param name="faceLight">The face's own light, L_face.</param>
    /// <returns>L, 0..0x3F00.</returns>
    public static int Sample(ReadOnlySpan<BattlespireListedLight> listed, ReadOnlySpan<int> registered, Vector3 point,
        int faceLight)
    {
        if (registered.Length > MaximumRegistered)
        {
            throw new ArgumentException("A face registers at most five lights.", nameof(registered));
        }

        Span<float> distances = stackalloc float[MaximumRegistered];
        for (var i = 0; i < registered.Length; i++)
        {
            var local = listed[registered[i]].Local;
            distances[i] = LengthSquared(local.X - point.X, local.Y - point.Y, local.Z - point.Z);
        }

        if (registered.Length == MaximumRegistered)
        {
            (distances[1], distances[2]) = (distances[2], distances[1]);
        }

        var sum = 0f;
        for (var i = 0; i < registered.Length; i++)
        {
            var light = listed[registered[i]].Light;
            if (distances[i] <= light.RadiusSquared)
            {
                var falloff = light.Slope * distances[i];
                var term = light.Intensity - falloff;
                sum = term + sum;
            }
        }

        return Math.Clamp((int)sum + faceLight, 0, BsiLightRamp.MaximumLight);
    }

    /// <summary>The light a drawn flat takes at its position (<c>sub_8bc56</c>, see the type remarks).</summary>
    /// <param name="lights">Every light, in list order.</param>
    /// <param name="position">The flat's position, in BS6 units.</param>
    /// <param name="ambient">The level ambient A, 0..0x3F00.</param>
    /// <returns>L, A..0x3F00.</returns>
    public static int FlatLight(IReadOnlyList<BattlespirePointLight> lights, Vector3 position, int ambient)
    {
        ArgumentNullException.ThrowIfNull(lights);
        var light = ambient;
        foreach (var source in lights)
        {
            var distance = LengthSquared(source.Position.X - position.X, source.Position.Y - position.Y,
                source.Position.Z - position.Z);
            if (distance < source.RadiusSquared)
            {
                var falloff = source.Slope * distance;
                var term = source.Intensity - falloff;
                light += (int)term;
                if (light >= BsiLightRamp.MaximumLight)
                {
                    return BsiLightRamp.MaximumLight;
                }
            }
        }

        return light;
    }

    /// <summary>x^2 + y^2 + z^2 in float32, summed in that order, each step rounded.</summary>
    /// <param name="x">The first component.</param>
    /// <param name="y">The second component.</param>
    /// <param name="z">The third component.</param>
    /// <returns>The squared length.</returns>
    public static float LengthSquared(float x, float y, float z)
    {
        var xx = x * x;
        var yy = y * y;
        var zz = z * z;
        var partial = xx + yy;
        return partial + zz;
    }

    /// <summary>The sphere test of <c>sub_8d071</c>: (((r + rp)^2 - dx^2) - dy^2) - dz^2 is not negative.</summary>
    private static bool ReachesSphere(float radius, float faceRadius, float dx, float dy, float dz)
    {
        var reach = radius + faceRadius;
        var value = reach * reach;
        var xx = dx * dx;
        value -= xx;
        var yy = dy * dy;
        value -= yy;
        var zz = dz * dz;
        value -= zz;
        return value >= 0f;
    }

    /// <summary><c>sub_89354</c>: r - |(dy ny + dx nx) + dz nz| is above zero.</summary>
    private static bool ReachesPlane(float radius, Vector3 normal, float dx, float dy, float dz)
    {
        var y = dy * normal.Y;
        var x = dx * normal.X;
        var z = dz * normal.Z;
        var partial = y + x;
        var distance = partial + z;
        if (distance > 0f)
        {
            distance = -distance;
        }

        var margin = distance + radius;
        return margin > 0f;
    }

    /// <summary>
    ///     The front test of <c>sub_8d071</c>: the light's direction from the face's centre, normalized (<c>sub_88d80</c>
    ///     uses a table square root; only the sign of the dot product is used), dotted with the normal, is above zero.
    /// </summary>
    private static bool InFront(Vector3 normal, float dx, float dy, float dz)
    {
        var lengthSquared = LengthSquared(dx, dy, dz);
        if (lengthSquared <= 0f)
        {
            return false;
        }

        var scale = (float)(1d / Math.Sqrt(lengthSquared));
        var ux = dx * scale;
        var uy = dy * scale;
        var uz = dz * scale;
        var x = ux * normal.X;
        var y = uy * normal.Y;
        var z = uz * normal.Z;
        var partial = x + y;
        var dot = partial + z;
        return dot > 0f;
    }

    /// <summary>(a x + b y) + c z in float32, each step rounded.</summary>
    private static float Dot(float a, float x, float b, float y, float c, float z)
    {
        var first = a * x;
        var second = b * y;
        var third = c * z;
        var partial = first + second;
        return partial + third;
    }
}
