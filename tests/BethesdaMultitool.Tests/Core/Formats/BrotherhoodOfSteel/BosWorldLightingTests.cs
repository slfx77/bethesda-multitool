using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldLightFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The S11 world vertex lighting (<see cref="BosWorldLighting" />, V-LIGHT 2026-10-12/13) on hand-computed values: the
///     quadratic falloff with A and B against its rivals (no lights, linear falloff, N.L, A = the boot default), the first
///     three LISTED lights against the nearest three, the +0xDC selection end, the element frame of every rotation code and
///     the cos/sin form under both EE roundings, the bit-exact recipe against the float64 formula on a shipped-code output,
///     MODULATE above 0x80 and the unlit color. Every expected value is written out here from the reports' arithmetic,
///     never read back from the code under test.
/// </summary>
public sealed class BosWorldLightingTests
{
    /// <summary>The level start state B and Af used by the formula checks.</summary>
    private static readonly BosWorldVertexColor Base = new(40, 60, 40, 0x80);

    /// <summary>A, the record's ambient slot.</summary>
    private static readonly (byte, byte, byte) Ambient = (20, 20, 10);

    /// <summary>A list of four, in list order.</summary>
    private static readonly int[] FourListed = [0, 1, 2, 3];

    /// <summary>The first three of it.</summary>
    private static readonly int[] FirstThree = [0, 1, 2];

    /// <summary>The nearest three, nearest first.</summary>
    private static readonly int[] NearestThree = [3, 2, 1];

    /// <summary>A list of two.</summary>
    private static readonly int[] TwoListed = [0, 1];

    /// <summary>A list of one.</summary>
    private static readonly int[] OneListed = [0];

    /// <summary>
    ///     ⚑ One light at the origin, radius 64, color (100, 50, 21, 8); a vertex 32 units away: att = 1 - 32^2 / 64^2 =
    ///     0.75 (every step exact in binary), so Cf = (40 + 20 + 75, 60 + 20 + floor(37.5), 40 + 10 + floor(15.75)) =
    ///     (135, 117, 65) and Af = 0x80 + 6 = 134 (alpha without A). At the radius the light adds nothing; beyond it the
    ///     attenuation clamps at 0.
    ///     ⛔ Controls: no lights (60, 80, 50, 128); a linear falloff (att 0.5) (110, 105, 60, 132); the Xbox's max(0, N.L)
    ///     with the vertex's +Z normal facing across the light (N.L = 0) (60, 80, 50, 128); A = the boot (32, 32, 32)
    ///     (147, 129, 87, 134): each differs from the rule's color.
    /// </summary>
    [Fact]
    public void Color_IsBPlusAPlusTheQuadraticFalloffSum()
    {
        var light = Light(Vector3.Zero, (100, 50, 21, 8), 64f);
        var packet = Packet([light]);

        var color = BosWorldLighting.Color(packet, new BosVifInt3(128, 0, 0), Base);

        Assert.Equal(new BosWorldVertexColor(135, 117, 65, 134), color);
        Assert.Equal(new BosWorldVertexColor(60, 80, 50, 128), BosWorldLighting.Color(packet, new BosVifInt3(256, 0, 0),
            Base));
        Assert.Equal(new BosWorldVertexColor(60, 80, 50, 128), BosWorldLighting.Color(packet, new BosVifInt3(512, 0, 0),
            Base));

        // ⛔ Controls: the rival formulas on the same vertex.
        Assert.NotEqual(new BosWorldVertexColor(60, 80, 50, 128), color);
        Assert.NotEqual(Rival(0.5, (20, 20, 10)), color);
        Assert.Equal(new BosWorldVertexColor(110, 105, 60, 132), Rival(0.5, (20, 20, 10)));
        var normalDotLight = Vector3.Dot(Vector3.UnitZ, Vector3.Normalize(-new Vector3(32, 0, 0)));
        Assert.Equal(new BosWorldVertexColor(60, 80, 50, 128), Rival(0.75 * Math.Max(0, normalDotLight), (20, 20, 10)));
        Assert.Equal(new BosWorldVertexColor(147, 129, 87, 134), Rival(0.75, (32, 32, 32)));
        Assert.NotEqual(Rival(0.75, (32, 32, 32)), color);
    }

    /// <summary>
    ///     ⚑ A sum past 255 saturates per channel, and the vertex color's alpha is B_a plus the lights' alpha (the ambient
    ///     slot's alpha is 0).
    ///     ⛔ Control: a byte that wrapped would read (135 + 200) - 256 = 79.
    /// </summary>
    [Fact]
    public void Color_SaturatesEachChannelAt255()
    {
        var light = Light(Vector3.Zero, (255, 255, 255, 255), 64f);
        var color = BosWorldLighting.Color(Packet([light]), new BosVifInt3(0, 0, 0), new BosWorldVertexColor(200, 100, 0, 200));

        Assert.Equal(new BosWorldVertexColor(255, 255, 255, 255), color);

        // ⛔ Control: wrapped.
        Assert.Equal(79, (135 + 200) & 0xFF);
    }

    /// <summary>
    ///     ⚑ Selection: the builder's key is constant within a call, so its "four smallest" are the list's first entries:
    ///     listed [L0 at 48, L1 at 40, L2 at 32, L3 at 0 units], the slots hold L0 (slot 3), L1 (slot 2), L2 (slot 1) and L3,
    ///     the NEAREST, is unused; at the origin (B 0, A 0) the color is (floor(16 x 0.4375), floor(16 x 0.609375),
    ///     floor(16 x 0.75), 128) = (7, 9, 12, 128).
    ///     ⛔ Control: the nearest three (L3, L2, L1) would add L3's full 100 to every channel: (100, 109, 112, 128).
    /// </summary>
    [Fact]
    public void Packet_UsesTheFirstThreeListedNotTheNearestThree()
    {
        BosWorldLight[] lights =
        [
            Light(new Vector3(48, 0, 0), (16, 0, 0, 0), 64f), Light(new Vector3(40, 0, 0), (0, 16, 0, 0), 64f),
            Light(new Vector3(32, 0, 0), (0, 0, 16, 0), 64f), Light(Vector3.Zero, (100, 100, 100, 0), 64f)
        ];
        var packet = BosWorldLighting.Packet(Identity(Vector3.Zero, Vector3.One), FourListed, lights, (0, 0, 0),
            BosGroundArithmetic.TowardZero);

        Assert.Equal(FirstThree, packet.Used);
        Assert.Equal(0, packet.Points[2]!.Light);
        Assert.Equal(2, packet.Points[0]!.Light);
        var black = new BosWorldVertexColor(0, 0, 0, 0x80);
        Assert.Equal(new BosWorldVertexColor(7, 9, 12, 128), BosWorldLighting.Color(packet, new BosVifInt3(0, 0, 0), black));

        // ⛔ Control: the nearest three.
        var nearest = BosWorldLighting.Packet(Identity(Vector3.Zero, Vector3.One), NearestThree, lights, (0, 0, 0),
            BosGroundArithmetic.TowardZero);
        Assert.Equal(new BosWorldVertexColor(100, 109, 112, 128),
            BosWorldLighting.Color(nearest, new BosVifInt3(0, 0, 0), black));
    }

    /// <summary>
    ///     ⚑ A listed light whose +0xDC is below 1 ends the selection (it takes slot 0, which the ambient overwrites), so
    ///     the light after it is not used either (latent: every retail light stores 1.0).
    ///     ⛔ Control: with +0xDC 1.0 both lights fill slots 3 and 2.
    /// </summary>
    [Fact]
    public void Packet_EndsTheSelectionAtALightWhoseNormalClampIsBelowOne()
    {
        BosWorldLight[] lights =
        [
            Light(Vector3.Zero, (50, 0, 0, 0), 64f, 0.5f), Light(Vector3.Zero, (0, 50, 0, 0), 64f)
        ];
        var packet = BosWorldLighting.Packet(Identity(Vector3.Zero, Vector3.One), TwoListed, lights, (0, 0, 0),
            BosGroundArithmetic.TowardZero);

        Assert.True(packet.EndedByNormalClamp);
        Assert.False(packet.HasPoints);

        // ⛔ Control: both selected when the clamp is 1.0.
        BosWorldLight[] steady = [Light(Vector3.Zero, (50, 0, 0, 0), 64f), lights[1]];
        var control = BosWorldLighting.Packet(Identity(Vector3.Zero, Vector3.One), TwoListed, steady, (0, 0, 0),
            BosGroundArithmetic.TowardZero);
        Assert.Equal(TwoListed, control.Used);
    }

    /// <summary>
    ///     ⚑ The light in the element frame is R^-1 (L) x 0.25 for every axis-aligned code (bit 0: x negated, bit 1: y
    ///     negated, bit 2: swapped, spec 5.3): rotating the result by the code and multiplying by 4 gives L back, on all
    ///     eight codes.
    ///     ⛔ Control: applying R instead of its inverse fails on the swapping codes with one sign (5 and 6).
    /// </summary>
    [Fact]
    public void ElementFrame_InvertsEveryAxisAlignedCode()
    {
        for (ushort code = 0; code < 8; code++)
        {
            var element = Element(BosWorldElement.AxisAlignedFlag, code, 0, (0, 0, 0), Vector3.Zero, Vector3.One);
            var (x, y) = BosWorldLighting.ElementFrame(element, 8f, 4f, BosGroundArithmetic.TowardZero);
            var (rx, ry) = Rotate(code, x, y);
            Assert.Equal((8f, 4f), (rx * 4, ry * 4));
        }

        // ⛔ Control: R applied forward on code 5 maps (8, 4) to (4 x 0.25, -8 x 0.25) = (1, -2), whose rotation by code 5
        // is (-2, -1) x 4, not (8, 4).
        var (fx, fy) = Rotate(5, 8f * 0.25f, 4f * 0.25f);
        var (bx, by) = Rotate(5, fx, fy);
        Assert.NotEqual((8f, 4f), (bx * 4, by * 4));
    }

    /// <summary>
    ///     ⚑ The cos/sin form scales the stored words by K = 0x38000100: for the quarter turn (cos 0, sin 32767) the EE's
    ///     32767 x K is 0.99999994 toward zero and 1.0 to nearest, so the light (8, 4) lands at x = 0.99999994 under the
    ///     default (toward zero) and 1.0 under the emulator's rounding (y = -2 under both).
    ///     ⛔ Control: the two roundings differ, which is why the EE rounding is stated.
    /// </summary>
    [Fact]
    public void ElementFrame_CosineSineFormRoundsAsTheEeDoes()
    {
        var element = Element(BosWorldElement.CosineSineFlag, 0, 32767, (0, 0, 0), Vector3.Zero, Vector3.One);

        var chop = BosWorldLighting.ElementFrame(element, 8f, 4f, BosGroundArithmetic.TowardZero);
        var nearest = BosWorldLighting.ElementFrame(element, 8f, 4f, BosGroundArithmetic.ToNearest);

        Assert.Equal(MathF.BitDecrement(1f), chop.X);
        Assert.Equal(1f, nearest.X);
        Assert.Equal(-2f, nearest.Y);

        // ⛔ Control.
        Assert.NotEqual(chop.X, nearest.X);
    }

    /// <summary>
    ///     ⚑ The bit-exact recipe reproduces the SHIPPED code's output (V-LIGHT's harness running the EE builder 0x00170290
    ///     and VU1 programs 521, 558 and 72; S11 scratch/out/emu_pins.json): PS2 DCKS_3 element 92 (cos/sin form, cos 30273,
    ///     sin -12539, position (3729, -3922, 32)), its two listed lights (LIGHT_green_medium at (487.04, -1445.36, 70.53) and
    ///     (483.54, -1257.82, 70.53), color (128, 255, 128, 0), radius 120), B (90, 90, 130, 0x80), A 0; batch 3's pool vertex
    ///     7 (stored (-58, -231, 0)) is (149, 207, 189, 128). The builder's slot 3 under the emulator's EE rounding (to
    ///     nearest) holds the light at (250.76714, -287.24222, 17.632133), R'^2 900, k -0.0011111111.
    ///     ⛔ Control: the float64 world-space formula over the same inputs gives (148, 207, 188, 128): it is the same rule
    ///     but rounds differently, which is why the recipe is computed in the element frame.
    /// </summary>
    [Fact]
    public void Color_IsBitExactAgainstTheShippedCodesOutput()
    {
        var element = Element(0x0012, 30273, unchecked((ushort)-12539), (3729, -3922, 32), Vector3.Zero, Vector3.One);
        BosWorldLight[] lights =
        [
            Light(new Vector3(487.04193115234375f, -1445.3565673828125f, 70.52853393554688f), (128, 255, 128, 0), 120f),
            Light(new Vector3(483.5423278808594f, -1257.817138671875f, 70.52721405029297f), (128, 255, 128, 0), 120f)
        ];
        var baseColor = new BosWorldVertexColor(90, 90, 130, 0x80);
        var vertex = new BosVifInt3(3729 - 58, -3922 - 231, 32);

        var packet = BosWorldLighting.Packet(element, TwoListed, lights, (0, 0, 0), BosGroundArithmetic.TowardZero);
        Assert.Equal(new BosWorldVertexColor(149, 207, 189, 128), BosWorldLighting.Color(packet, vertex, baseColor));
        var nearest = BosWorldLighting.Packet(element, TwoListed, lights, (0, 0, 0), BosGroundArithmetic.ToNearest);
        var slot = nearest.Points[2]!;
        Assert.Equal((250.7671356201172f, -287.2422180175781f, 17.63213348388672f), (slot.X, slot.Y, slot.Z));
        Assert.Equal((900f, -0.0011111111380159855f), (slot.RadiusSquared, slot.Falloff));

        // ⛔ Control: the float64 world formula.
        Assert.Equal(new BosWorldVertexColor(148, 207, 188, 128), World64(element, lights, vertex, baseColor));
    }

    /// <summary>
    ///     ⚑ The EE rounding matters at the margin: PS2 RESIDENCE_3 element 20 (cos/sin 23170, -23170, position (-2374, 16853,
    ///     0)), its light LIGHT_green_saveconsol at (2555.61, 3397.00, 91.34), color (54, 239, 170, 0), radius 90, B (30, 30,
    ///     40, 100); batch 4's pool vertex 14 (stored (-21, 51, 32)) is (35, 55, 58, 100) in the shipped code under the
    ///     emulator's EE rounding to nearest, and (35, 55, 57, 100) with the EE toward zero (the default, the EE FPU's
    ///     own rounding): one of 60 such vertices over the 54 PS2 levels (S11 census_s11.py).
    ///     ⛔ Control: the two roundings give different colors here.
    /// </summary>
    [Fact]
    public void Color_TakesTheEeRoundingOfTheBuilder()
    {
        var element = Element(0x0012, 23170, unchecked((ushort)-23170), (-2374, 16853, 0), Vector3.Zero, Vector3.One);
        BosWorldLight[] lights =
            [Light(new Vector3(2555.612548828125f, 3396.9990234375f, 91.33577728271484f), (54, 239, 170, 0), 90f)];
        var baseColor = new BosWorldVertexColor(30, 30, 40, 100);
        var vertex = new BosVifInt3(-2374 - 21, 16853 + 51, 32);

        var chop = BosWorldLighting.Color(
            BosWorldLighting.Packet(element, OneListed, lights, (0, 0, 0), BosGroundArithmetic.TowardZero), vertex,
            baseColor);
        var nearest = BosWorldLighting.Color(
            BosWorldLighting.Packet(element, OneListed, lights, (0, 0, 0), BosGroundArithmetic.ToNearest), vertex,
            baseColor);

        Assert.Equal(new BosWorldVertexColor(35, 55, 57, 100), chop);
        Assert.Equal(new BosWorldVertexColor(35, 55, 58, 100), nearest);

        // ⛔ Control.
        Assert.NotEqual(chop, nearest);
    }

    /// <summary>
    ///     ⚑ GS MODULATE is min(255, (Ct x Cf) >> 7): 0x80 is 1.0 (100 stays 100), 200 brightens 100 to 156, (200, 180)
    ///     saturates at 255 (281), (1, 127) truncates to 0.
    ///     ⛔ Control: a 0..1 vertex factor (Cf / 255, COLOR_0's range) cannot brighten: 100 x 200 / 255 = 78.
    /// </summary>
    [Fact]
    public void Modulate_IsTheGsByteProductOver128()
    {
        Assert.Equal(100, BosWorldLighting.Modulate(100, 0x80));
        Assert.Equal(156, BosWorldLighting.Modulate(100, 200));
        Assert.Equal(255, BosWorldLighting.Modulate(200, 180));
        Assert.Equal(0, BosWorldLighting.Modulate(1, 127));

        // ⛔ Control.
        Assert.Equal(78, 100 * 200 / 255);
    }

    /// <summary>
    ///     ⚑ An element no light reaches is min(255, B + A) per channel with B's alpha: B (250, 10, 0, 0x64) and A (20, 20, 10)
    ///     give (255, 30, 10, 0x64).
    ///     ⛔ Control: a byte that wrapped would read 14.
    /// </summary>
    [Fact]
    public void Unlit_IsBPlusAClamped()
    {
        var unlit = BosWorldLighting.Unlit(((byte)20, (byte)20, (byte)10), new BosWorldVertexColor(250, 10, 0, 0x64));

        Assert.Equal(new BosWorldVertexColor(255, 30, 10, 0x64), unlit);

        // ⛔ Control.
        Assert.Equal(14, (250 + 20) & 0xFF);
    }

    /// <summary>A packet over one or more lights listed in order, for an identity element at the origin.</summary>
    private static BosWorldLightPacket Packet(BosWorldLight[] lights)
    {
        return BosWorldLighting.Packet(Identity(Vector3.Zero, Vector3.One),
            Enumerable.Range(0, lights.Length).ToList(), lights, Ambient, BosGroundArithmetic.TowardZero);
    }

    /// <summary>The rule's arithmetic with another attenuation and A, for the controls (light color (100, 50, 21, 8)).</summary>
    private static BosWorldVertexColor Rival(double attenuation, (int R, int G, int B) ambient)
    {
        return new BosWorldVertexColor(
            (byte)Math.Min(255, 40 + ambient.R + (int)Math.Floor(100 * attenuation)),
            (byte)Math.Min(255, 60 + ambient.G + (int)Math.Floor(50 * attenuation)),
            (byte)Math.Min(255, 40 + ambient.B + (int)Math.Floor(21 * attenuation)),
            (byte)Math.Min(255, 0x80 + (int)Math.Floor(8 * attenuation)));
    }

    /// <summary>
    ///     The float64 world-space formula (the rival): P = R (v + p) / 4 with R the cos/sin rotation (c x - s y, s x + c y),
    ///     the first three lights' att = clamp(1 - d^2 / r^2, 0, 1), Cf = min(255, B + floor(sum)) (A 0).
    /// </summary>
    private static BosWorldVertexColor World64(BosWorldElement element, BosWorldLight[] lights, BosVifInt3 q,
        BosWorldVertexColor baseColor)
    {
        double c = element.Cosine / 32767.0, s = element.Sine / 32767.0;
        var p = new[] { (c * q.X - s * q.Y) / 4, (s * q.X + c * q.Y) / 4, q.Z / 4.0 };
        double r = 0, g = 0, b = 0, a = 0;
        foreach (var light in lights.Take(3))
        {
            var d2 = Math.Pow(light.X - p[0], 2) + Math.Pow(light.Y - p[1], 2) + Math.Pow(light.Z - p[2], 2);
            var att = Math.Clamp(1 - d2 / ((double)light.Radius * light.Radius), 0, 1);
            (r, g, b, a) = (r + light.Red * att, g + light.Green * att, b + light.Blue * att, a + light.Alpha * att);
        }

        return new BosWorldVertexColor((byte)Math.Min(255, baseColor.Red + Math.Floor(r)),
            (byte)Math.Min(255, baseColor.Green + Math.Floor(g)), (byte)Math.Min(255, baseColor.Blue + Math.Floor(b)),
            (byte)Math.Min(255, baseColor.Alpha + Math.Floor(a)));
    }

    /// <summary>An axis-aligned code's rotation (spec 5.3), written out: bit 2 clear (s0 x, s1 y), set (s1 y, s0 x).</summary>
    private static (float X, float Y) Rotate(int code, float x, float y)
    {
        float s0 = (code & 1) != 0 ? -1 : 1;
        float s1 = (code & 2) != 0 ? -1 : 1;
        return (code & 4) == 0 ? (s0 * x, s1 * y) : (s1 * y, s0 * x);
    }
}
