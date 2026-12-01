namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>A world vertex color Cf as VU1 stores it in RGBAQ: four bytes, 0x80 = 1.0 under GS MODULATE.</summary>
/// <param name="Red">R.</param>
/// <param name="Green">G.</param>
/// <param name="Blue">B.</param>
/// <param name="Alpha">A (the vertex alpha Af).</param>
internal readonly record struct BosWorldVertexColor(byte Red, byte Green, byte Blue, byte Alpha)
{
    /// <summary>The color packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    public uint Packed => Red | ((uint)Green << 8) | ((uint)Blue << 16) | ((uint)Alpha << 24);

    /// <summary>True when R, G or B is above 0x80 (brightens a texel under MODULATE).</summary>
    public bool AboveUnit => Red > BosWorldAlpha.Unit || Green > BosWorldAlpha.Unit || Blue > BosWorldAlpha.Unit;
}

/// <summary>
///     One point-light slot of an element's light packet (<see cref="BosWorldLighting.Packet" />): the slot color and the
///     light in the element's own frame, as the builder 0x00170290 writes them for VU1.
/// </summary>
internal sealed class BosWorldLightSlot
{
    /// <summary>The light, an index into the registered lights.</summary>
    public required int Light { get; init; }

    /// <summary>R of the light's state-A color.</summary>
    public required float Red { get; init; }

    /// <summary>G.</summary>
    public required float Green { get; init; }

    /// <summary>B.</summary>
    public required float Blue { get; init; }

    /// <summary>A.</summary>
    public required float Alpha { get; init; }

    /// <summary>x of R^-1 (L) x 0.25, the light in the element frame (quarter units over 4).</summary>
    public required float X { get; init; }

    /// <summary>y of R^-1 (L) x 0.25.</summary>
    public required float Y { get; init; }

    /// <summary>z x 0.25.</summary>
    public required float Z { get; init; }

    /// <summary>r^2 x 0.0625 (vf5).</summary>
    public required float RadiusSquared { get; init; }

    /// <summary>-(1 / r^2) x 16 (vf15).</summary>
    public required float Falloff { get; init; }
}

/// <summary>An element's light packet: the ambient slot A and up to three point-light slots.</summary>
internal sealed class BosWorldLightPacket
{
    /// <summary>The ambient slot's R (slot 0, attenuation 1): the level record's <c>+0xC0</c>.</summary>
    public required byte AmbientRed { get; init; }

    /// <summary>The ambient slot's G (<c>+0xC1</c>).</summary>
    public required byte AmbientGreen { get; init; }

    /// <summary>The ambient slot's B (<c>+0xC2</c>); the ambient alpha is always 0.</summary>
    public required byte AmbientBlue { get; init; }

    /// <summary>The grid query's list for the element, in list order (indices into the registered lights).</summary>
    public required IReadOnlyList<int> Candidates { get; init; }

    /// <summary>Slots 1, 2 and 3 at indices 0, 1 and 2; null for an empty slot. Slot 3 holds the FIRST listed light.</summary>
    public required IReadOnlyList<BosWorldLightSlot?> Points { get; init; }

    /// <summary>True when a listed light's <c>+0xDC</c> below 1 ended the selection (none on retail).</summary>
    public bool EndedByNormalClamp { get; init; }

    /// <summary>True when any point slot holds a light.</summary>
    public bool HasPoints => Points.Any(static slot => slot is not null);

    /// <summary>The lights in slots 3, 2 and 1 (the first three listed), in that order.</summary>
    public IEnumerable<int> Used => Points.Reverse().Where(static slot => slot is not null).Select(static slot => slot!.Light);
}

/// <summary>
///     Fallout: Brotherhood of Steel world vertex lighting (slice S11; V-LIGHT investigator TestOutput/bos-vlight-20261012
///     and independent verifier TestOutput/bos-vlight-verify-20261012, binding): the PS2 light packet builder and the
///     VU1 per-vertex formula, bit-exact.
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Formula (read and emulated, SLUS_205.39 VU1 programs 70 and 72, 1411..1434 and 1664..1701): per RGB channel
///         Cf = min(255, B + A + floor(sum over the point slots of C x att)), alpha Af = min(255, B_a + floor(sum C_a x
///         att)) (the ambient slot's alpha is 0), att = clamp(1 - d^2 / r^2, 0, 1) over the true 3-D distance, no normal
///         term (every retail light's <c>+0xDC</c> is 1.0, so the N.L branch 1510..1530 is never entered). B is the level
///         object's <c>+0x134</c> (<see cref="BosLevelAmbient" />'s start state), A the record's <c>+0xC0..+0xC2</c>
///         written by the charDirectional_LightD placement (0x001511B0..0x00151238 into 0x0016EBD0), C a light's state-A
///         color <c>+0xB8</c> and r its radius <c>+0xC8</c>.
///     </para>
///     <para>
///         ⚑ Selection (0x00170290, read and emulated): the builder means to keep the four smallest keys int(d^2) &lt;&lt; 7
///         | index, but loads the d^2 float once before its loop (lwc1 at 0x00170340, stored by sqc2 at 0x0017038C), so
///         the key is constant within a call and the "four smallest" are the list's first four: listed lights with
///         <c>+0xDC</c> &gt;= 1 take slots 3, 2, 1; a fourth, or the first with <c>+0xDC</c> below 1, takes slot 0 and ends the
///         loop (0x00170670..0x0017069C), and the ambient overwrites slot 0. On retail the nearest three never differ (3
///         elements list four lights; 0 vertices change). The gate on the stale word (it fails only for values in
///         (2^21, 2^24)) never fails on retail (largest 347,184).
///     </para>
///     <para>
///         ⚑ Bit-exact recipe (the verifier's, 89,438 of 89,438 retail output slots): in the element's own frame, P =
///         (v + p) / 16 (ITOF4 of the VIF-offset position), the light at L' = R^-1 (L) x 0.25 (flag 0x1: the code's swap
///         and signs, exact; cos/sin form: c = cos x K and s = sin x K with K the float 0x38000100 at 0x00170454, then
///         (c Lx + s Ly) x 0.25 and (-s Lx + c Ly) x 0.25, 0x001705B4..0x00170600, the mirror flag 0x40 ignored; z x 0.25),
///         R'^2 = (r x r) x 0.0625 and k = -(1 / (r x r)) x 16 (0x00170630..0x0017064C, 1 / r^2 from the constructor
///         0x001708E0); per slot d = L' - P, d^2 = dx dx + dy dy + dz dz, att = min(max((d^2 - R'^2) k, 0), 1); the sum
///         slot 0 (A, att 1), then slots 1, 2, 3; then + (2^23 + B), min 2^23 + 255, the low byte. VU1 rounds every product
///         and sum toward zero (<see cref="BosFloat32" />); the EE half (L', R'^2, k) in the chosen
///         <see cref="BosGroundArithmetic" />.
///     </para>
///     <para>
///         ⚠ The float64 world-space formula (P = R (v + p) / 4 against the light's world position) is the same rule and
///         agrees on 99.08% of the verifier's slots, the rest within 1; over the 54 PS2 levels it gives another color on
///         933 of 16,799,441 pool vertices (S11 census_s11.py). The Xbox (builder 0x00074DE0, world.xvu) lights the same
///         candidates differently: the four NEAREST, no A, colors / 255 and max(0, N.L); the Xbox scene draws that chain
///         (<see cref="BosXboxWorldLighting" />, bmt.bos.level.xbox-lighting/2), and this PS2 rule over the Xbox data is
///         only the retail census's control.
///     </para>
/// </remarks>
internal static class BosWorldLighting
{
    /// <summary>Point-light slots (1, 2, 3); slot 0 is the ambient.</summary>
    public const int PointSlots = 3;

    /// <summary>The builder's x 0.25 (0x3E800000): world units to the element frame.</summary>
    public const float QuarterScale = 0.25f;

    /// <summary>The x 0.0625 that scales r^2 into the element frame (0x3D800000).</summary>
    public const float RadiusSquaredScale = 0.0625f;

    /// <summary>The x 16 that scales -1 / r^2 into the element frame (0x41800000).</summary>
    public const float FalloffScale = 16f;

    /// <summary>ITOF4: the VIF-offset position divided by 16.</summary>
    public const float PositionScale = 1f / 16f;

    /// <summary>2^23: VU1 adds it to the sum so the color is the float's low mantissa byte.</summary>
    private const float ColorBias = 8388608f;

    /// <summary>The largest byte value.</summary>
    private const int ByteMax = 255;

    /// <summary>The element's light packet (see the type remarks).</summary>
    /// <param name="element">The element (its flags, rotation words and nothing else).</param>
    /// <param name="candidates">The grid query's list for the element, in list order.</param>
    /// <param name="lights">The registered lights the candidates index.</param>
    /// <param name="ambient">A: the level record's <c>+0xC0..+0xC2</c>.</param>
    /// <param name="arithmetic">How the EE rounds the builder's arithmetic.</param>
    /// <returns>The packet.</returns>
    public static BosWorldLightPacket Packet(BosWorldElement element, IReadOnlyList<int> candidates,
        IReadOnlyList<BosWorldLight> lights, (byte Red, byte Green, byte Blue) ambient, BosGroundArithmetic arithmetic)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(lights);
        var points = new BosWorldLightSlot?[PointSlots];
        var next = PointSlots;
        var ended = false;
        for (var i = 0; i < candidates.Count && i <= PointSlots; i++)
        {
            var light = lights[candidates[i]];
            if (!(light.NormalClamp >= 1f))
            {
                ended = true;
                break;
            }

            if (next == 0)
            {
                break;
            }

            points[next - 1] = Slot(element, candidates[i], light, arithmetic);
            next--;
        }

        return new BosWorldLightPacket
        {
            AmbientRed = ambient.Red,
            AmbientGreen = ambient.Green,
            AmbientBlue = ambient.Blue,
            Candidates = candidates,
            Points = points,
            EndedByNormalClamp = ended
        };
    }

    /// <summary>
    ///     The color of a vertex at the VIF-offset position <paramref name="offsetPosition" /> = v + p (quarter units), by
    ///     the bit-exact recipe (see the type remarks).
    /// </summary>
    /// <param name="packet">The element's packet.</param>
    /// <param name="offsetPosition">The stored position plus the element position.</param>
    /// <param name="baseColor">B (R, G, B) and Af: the level's start state.</param>
    /// <returns>Cf.</returns>
    public static BosWorldVertexColor Color(BosWorldLightPacket packet, BosVifInt3 offsetPosition,
        BosWorldVertexColor baseColor)
    {
        ArgumentNullException.ThrowIfNull(packet);
        if (!packet.HasPoints)
        {
            return Unlit(packet, baseColor);
        }

        var px = offsetPosition.X * PositionScale;
        var py = offsetPosition.Y * PositionScale;
        var pz = offsetPosition.Z * PositionScale;
        float red = packet.AmbientRed;
        float green = packet.AmbientGreen;
        float blue = packet.AmbientBlue;
        var alpha = 0f;
        foreach (var slot in packet.Points)
        {
            if (slot is null)
            {
                continue;
            }

            var att = Attenuation(slot, px, py, pz);
            red = BosFloat32.AddChop(red, BosFloat32.MultiplyChop(slot.Red, att));
            green = BosFloat32.AddChop(green, BosFloat32.MultiplyChop(slot.Green, att));
            blue = BosFloat32.AddChop(blue, BosFloat32.MultiplyChop(slot.Blue, att));
            alpha = BosFloat32.AddChop(alpha, BosFloat32.MultiplyChop(slot.Alpha, att));
        }

        return new BosWorldVertexColor(Store(red, baseColor.Red), Store(green, baseColor.Green),
            Store(blue, baseColor.Blue), Store(alpha, baseColor.Alpha));
    }

    /// <summary>The color of every vertex of an element no light reaches: min(255, B + A), alpha B_a.</summary>
    /// <param name="packet">The element's packet (its ambient slot).</param>
    /// <param name="baseColor">B and Af.</param>
    /// <returns>Cf.</returns>
    public static BosWorldVertexColor Unlit(BosWorldLightPacket packet, BosWorldVertexColor baseColor)
    {
        ArgumentNullException.ThrowIfNull(packet);
        return Unlit((packet.AmbientRed, packet.AmbientGreen, packet.AmbientBlue), baseColor);
    }

    /// <summary>min(255, B + A) per RGB channel, alpha B_a.</summary>
    /// <param name="ambient">A.</param>
    /// <param name="baseColor">B and Af.</param>
    /// <returns>Cf.</returns>
    public static BosWorldVertexColor Unlit((byte Red, byte Green, byte Blue) ambient, BosWorldVertexColor baseColor)
    {
        return new BosWorldVertexColor((byte)Math.Min(ByteMax, baseColor.Red + ambient.Red),
            (byte)Math.Min(ByteMax, baseColor.Green + ambient.Green),
            (byte)Math.Min(ByteMax, baseColor.Blue + ambient.Blue), baseColor.Alpha);
    }

    /// <summary>GS TFX MODULATE of one channel: min(255, (texel x vertex) &gt;&gt; 7), 0x80 = 1.0 (up to 255 / 128).</summary>
    /// <param name="texel">The texel's channel, 0..255.</param>
    /// <param name="vertex">The vertex color's channel, 0..255.</param>
    /// <returns>The modulated channel.</returns>
    public static int Modulate(int texel, int vertex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(texel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(texel, ByteMax);
        ArgumentOutOfRangeException.ThrowIfNegative(vertex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(vertex, ByteMax);
        return Math.Min(ByteMax, (texel * vertex) >> 7);
    }

    /// <summary>One point slot: the light's color and its position, r^2 and falloff in the element frame.</summary>
    private static BosWorldLightSlot Slot(BosWorldElement element, int index, BosWorldLight light,
        BosGroundArithmetic arithmetic)
    {
        var (x, y) = ElementFrame(element, light.X, light.Y, arithmetic);
        var squared = BosFloat32.Multiply(light.Radius, light.Radius, arithmetic);
        var inverse = BosFloat32.Divide(1f, squared, arithmetic);
        return new BosWorldLightSlot
        {
            Light = index,
            Red = light.Red,
            Green = light.Green,
            Blue = light.Blue,
            Alpha = light.Alpha,
            X = x,
            Y = y,
            Z = BosFloat32.Multiply(light.Z, QuarterScale, arithmetic),
            RadiusSquared = BosFloat32.Multiply(squared, RadiusSquaredScale, arithmetic),
            Falloff = BosFloat32.Multiply(-inverse, FalloffScale, arithmetic)
        };
    }

    /// <summary>R^-1 (x, y) x 0.25 as the builder computes it (see the type remarks).</summary>
    internal static (float X, float Y) ElementFrame(BosWorldElement element, float x, float y,
        BosGroundArithmetic arithmetic)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.IsAxisAligned)
        {
            var code = element.RotationCode;
            var swapped = (code & 4) != 0;
            var first = (swapped ? y : x) * QuarterScale;
            var second = (swapped ? x : y) * QuarterScale;
            return ((code & 1) != 0 ? -first : first, (code & 2) != 0 ? -second : second);
        }

        var c = BosFloat32.Multiply(element.Cosine, BosGroundQuery.TrigScale, arithmetic);
        var s = BosFloat32.Multiply(element.Sine, BosGroundQuery.TrigScale, arithmetic);
        var frameX = BosFloat32.Multiply(BosFloat32.Add(BosFloat32.Multiply(c, x, arithmetic),
            BosFloat32.Multiply(s, y, arithmetic), arithmetic), QuarterScale, arithmetic);
        var frameY = BosFloat32.Multiply(BosFloat32.Add(BosFloat32.Multiply(-s, x, arithmetic),
            BosFloat32.Multiply(c, y, arithmetic), arithmetic), QuarterScale, arithmetic);
        return (frameX, frameY);
    }

    /// <summary>att = min(max((d^2 - R'^2) k, 0), 1), every step toward zero (VU1).</summary>
    private static float Attenuation(BosWorldLightSlot slot, float px, float py, float pz)
    {
        var dx = BosFloat32.SubtractChop(slot.X, px);
        var dy = BosFloat32.SubtractChop(slot.Y, py);
        var dz = BosFloat32.SubtractChop(slot.Z, pz);
        var sum = BosFloat32.MultiplyChop(dx, dx);
        sum = BosFloat32.AddChop(sum, BosFloat32.MultiplyChop(dy, dy));
        sum = BosFloat32.AddChop(sum, BosFloat32.MultiplyChop(dz, dz));
        var t = BosFloat32.MultiplyChop(BosFloat32.SubtractChop(sum, slot.RadiusSquared), slot.Falloff);
        return t < 0f ? 0f : Math.Min(t, 1f);
    }

    /// <summary>The stored byte: the sum + (2^23 + B) toward zero, min 2^23 + 255, the low byte.</summary>
    private static byte Store(float sum, byte baseValue)
    {
        var biased = BosFloat32.AddChop(sum, ColorBias + baseValue);
        return (byte)(Math.Min(biased, ColorBias + ByteMax) - ColorBias);
    }
}
