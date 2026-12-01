using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldLightFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The Xbox's own world vertex light chain (<see cref="BosXboxWorldLighting" />, rule
///     <c>bmt.bos.level.xbox-lighting/2</c>; builder 0x00074DE0 and world.xvu, docs/formats/bos-vertex-lighting-20261013.md
///     section 5) on hand-computed values: B / 256 plus C / 255 x clamp(1 - d^2 / r^2, 0, 1) x max(0, N.L) per channel,
///     capped at 1, carried as the PS2-scale byte 256 V; the four NEAREST lights by the element box's center against the
///     PS2's first three listed; no ambient slot; the light in the element's frame; the cap and the half-up code. Every
///     expected value is written out here from the reads' arithmetic, never read back from the code under test, and each
///     is checked against the rival reading it rules out.
/// </summary>
public sealed class BosXboxWorldLightingTests
{
    /// <summary>B (64, 0, 0) and B_a 0x80.</summary>
    private static readonly BosWorldVertexColor Base = new(64, 0, 0, 0x80);

    /// <summary>A stored NORMSHORT3 +X normal.</summary>
    private static readonly BosVifInt3 PlusX = new(32767, 0, 0);

    /// <summary>A stored NORMSHORT3 -X normal.</summary>
    private static readonly BosVifInt3 MinusX = new(-32767, 0, 0);

    /// <summary>A stored normal 60 degrees off +X toward +Z: N.L = 16,384 / 32,767 for a light on +X.</summary>
    private static readonly BosVifInt3 Sixty = new(16384, 0, 28377);

    private static readonly BosVifInt3 Origin = new(0, 0, 0);

    private static readonly int[] OneListed = [0];

    private static readonly int[] TwoListed = [0, 1];

    private static readonly int[] TwoReversed = [1, 0];

    private static readonly int[] FiveListed = [0, 1, 2, 3, 4];

    private static readonly int[] NoneListed = [];

    private static readonly BosWorldLight[] NoLights = [];

    /// <summary>The four nearest of <see cref="FiveListed" />, nearest first (slots 3, 2, 1, 0).</summary>
    private static readonly int?[] FourNearest = [4, 3, 2, 1];

    /// <summary>
    ///     ⚑ One light 8 world units along +X (32 quarter units), radius 64, color (102, 51, 255, 0); the vertex at the
    ///     origin facing it (N.L = 1): att = 1 - 32^2 / (64^2 x 16) = 0.984375, so V = (0.25 + 0.4 x 0.984375, 0.2 x
    ///     0.984375, 0.984375, 0.5) = (0.64375, 0.196875, 0.984375, 0.5) and the PS2-scale code 256 V rounded half up is
    ///     (165, 50, 252, 128).
    ///     ⛔ Controls: facing away (N.L = -1) the light adds nothing: B (64, 0, 0, 128); the PS2 rule (B + A + floor(C x
    ///     att) on the 0x80 scale, no normal term) would add the raw bytes: (64 + 100, 0 + 50, 251, 128).
    /// </summary>
    [Fact]
    public void Color_IsBOver256PlusTheFacingWeightedFalloff()
    {
        var lights = new[] { Light(new Vector3(8, 0, 0), (102, 51, 255, 0), 64f) };
        var packet = BosXboxWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), OneListed, lights);

        Assert.Equal(new BosWorldVertexColor(165, 50, 252, 128),
            BosXboxWorldLighting.Color(packet, Origin, PlusX, Base));
        Assert.Equal(Base, BosXboxWorldLighting.Color(packet, Origin, MinusX, Base));

        // ⛔ Control: the PS2 chain on the same light and vertex (no normal term, raw bytes on the 0x80 scale).
        var ps2 = BosWorldLighting.Color(
            BosWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), OneListed, lights, (0, 0, 0),
                BosGroundArithmetic.TowardZero), Origin, Base);
        Assert.Equal(new BosWorldVertexColor(164, 50, 251, 128), ps2);
        Assert.NotEqual(ps2, BosXboxWorldLighting.Color(packet, Origin, PlusX, Base));
    }

    /// <summary>
    ///     ⚑ N.L scales each light: at 60 degrees (N.L = 16,384 / 32,767) the weight is 0.984375 x 0.500015, V = (0.25 +
    ///     0.4 x 0.49220, 0.2 x 0.49220, 0.49220, 0.5), the code (114, 25, 126, 128). Beyond the radius the falloff is
    ///     negative and clamps to 0 whatever the facing.
    ///     ⛔ Control: without the normal term the same vertex reads (165, 50, 252, 128).
    /// </summary>
    [Fact]
    public void Color_ScalesEachLightByMaxZeroNDotL()
    {
        var lights = new[] { Light(new Vector3(8, 0, 0), (102, 51, 255, 0), 64f) };
        var packet = BosXboxWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), OneListed, lights);

        Assert.Equal(new BosWorldVertexColor(114, 25, 126, 128), BosXboxWorldLighting.Color(packet, Origin, Sixty, Base));
        var far = BosXboxWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), OneListed,
            new[] { Light(new Vector3(80, 0, 0), (102, 51, 255, 0), 64f) });
        Assert.Equal(Base, BosXboxWorldLighting.Color(far, Origin, PlusX, Base));

        // ⛔ Control: the facing ignored.
        Assert.NotEqual(BosXboxWorldLighting.Color(packet, Origin, PlusX, Base),
            BosXboxWorldLighting.Color(packet, Origin, Sixty, Base));
    }

    /// <summary>
    ///     ⚑ Selection: five lights listed farthest first along +X (40, 30, 20, 10 and 5 units from the box's center): the
    ///     slots hold the FOUR NEAREST, nearest in slot 3 (lights 4, 3, 2, 1), and light 0 (pure red, listed first) adds
    ///     nothing, so the red channel stays B's 64 at the origin.
    ///     ⛔ Control: the PS2's first three listed (lights 0, 1, 2) take light 0's red.
    /// </summary>
    [Fact]
    public void Packet_TakesTheFourNearestByTheBoxCenter()
    {
        BosWorldLight[] lights =
        [
            Light(new Vector3(40, 0, 0), (255, 0, 0, 0), 1000f), Light(new Vector3(30, 0, 0), (0, 0, 20, 0), 1000f),
            Light(new Vector3(20, 0, 0), (0, 0, 20, 0), 1000f), Light(new Vector3(10, 0, 0), (0, 0, 20, 0), 1000f),
            Light(new Vector3(5, 0, 0), (0, 0, 20, 0), 1000f)
        ];
        var element = Identity(new Vector3(-1, -1, -1), new Vector3(1, 1, 1));

        var packet = BosXboxWorldLighting.Packet(element, FiveListed, lights);

        Assert.Equal(FourNearest, packet.BySlot);
        Assert.Equal(64, BosXboxWorldLighting.Color(packet, Origin, PlusX, Base).Red);
        Assert.True(BosXboxWorldLighting.Color(packet, Origin, PlusX, Base).Blue > 0);

        // ⛔ Control: the PS2's first three listed.
        var ps2 = BosWorldLighting.Packet(element, FiveListed, lights, (0, 0, 0), BosGroundArithmetic.TowardZero);
        Assert.Contains(0, ps2.Used);
        Assert.True(BosWorldLighting.Color(ps2, Origin, Base).Red > 64);
    }

    /// <summary>
    ///     ⚑ Equal distances rank by list order, and two lights fill slots 3 and 2 with slots 1 and 0 empty.
    ///     ⛔ Control: reversed list order reverses the slots.
    /// </summary>
    [Fact]
    public void Packet_BreaksTiesByListOrderAndLeavesLowSlotsEmpty()
    {
        BosWorldLight[] lights =
        [
            Light(new Vector3(0, 10, 0), (1, 0, 0, 0), 100f), Light(new Vector3(10, 0, 0), (0, 1, 0, 0), 100f)
        ];
        var element = Identity(Vector3.Zero, Vector3.Zero);

        int?[] expected = [0, 1, null, null];
        Assert.Equal(expected, BosXboxWorldLighting.Packet(element, TwoListed, lights).BySlot);

        // ⛔ Control: the other list order.
        int?[] reversed = [1, 0, null, null];
        Assert.Equal(reversed, BosXboxWorldLighting.Packet(element, TwoReversed, lights).BySlot);
    }

    /// <summary>
    ///     ⚑ No ambient slot: a vertex no light reaches is B itself; CRB_1a's record A (20, 20, 10) never reaches it.
    ///     ⛔ Control: the PS2's unlit color adds A.
    /// </summary>
    [Fact]
    public void Unlit_IsBWithoutA()
    {
        var b = new BosWorldVertexColor(100, 100, 90, 128);
        var packet = BosXboxWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), NoneListed, NoLights);

        Assert.Equal(b, BosXboxWorldLighting.Unlit(b));
        Assert.Equal(b, BosXboxWorldLighting.Color(packet, Origin, PlusX, b));

        // ⛔ Control: the PS2's B + A.
        Assert.Equal(new BosWorldVertexColor(120, 120, 100, 128), BosWorldLighting.Unlit((20, 20, 10), b));
    }

    /// <summary>
    ///     ⚑ The light is in the element's frame: rotation code 1 negates x, so a light at world +X lies on the element's -X;
    ///     a vertex whose stored normal is -X faces it, one whose normal is +X does not.
    ///     ⛔ Control: read in the world frame the +X normal would be lit.
    /// </summary>
    [Fact]
    public void Color_TakesTheLightIntoTheElementFrame()
    {
        var lights = new[] { Light(new Vector3(8, 0, 0), (102, 51, 255, 0), 64f) };
        var mirrored = Element(BosWorldElement.AxisAlignedFlag, 1, 0, (0, 0, 0), Vector3.Zero, Vector3.Zero);
        var packet = BosXboxWorldLighting.Packet(mirrored, OneListed, lights);

        Assert.Equal(new Vector3(-32, 0, 0), packet.Slots[0].Position);
        Assert.Equal(new BosWorldVertexColor(165, 50, 252, 128),
            BosXboxWorldLighting.Color(packet, Origin, MinusX, Base));
        Assert.Equal(Base, BosXboxWorldLighting.Color(packet, Origin, PlusX, Base));

        // ⛔ Control: the identity frame lights the +X normal.
        var world = BosXboxWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), OneListed, lights);
        Assert.NotEqual(Base, BosXboxWorldLighting.Color(world, Origin, PlusX, Base));
    }

    /// <summary>
    ///     ⚑ A zero normal and a vertex on the light light nothing; V past 1 is capped (the code 256 kept as 255); the code
    ///     is 256 V rounded half up: 100.5 / 256 gives 101.
    ///     ⛔ Controls: rounding half to even would give 100 at that midpoint, which the code does not; just below it
    ///     (100.49 / 256) the code gives 100, so it rounds rather than taking the ceiling.
    /// </summary>
    [Fact]
    public void Color_CapsAtOneAndRoundsTheCodeHalfUp()
    {
        var lights = new[] { Light(new Vector3(8, 0, 0), (255, 255, 255, 255), 64f) };
        var packet = BosXboxWorldLighting.Packet(Identity(Vector3.Zero, Vector3.Zero), OneListed, lights);
        var bright = new BosWorldVertexColor(255, 255, 255, 255);

        Assert.Equal(bright, BosXboxWorldLighting.Color(packet, Origin, PlusX, bright));
        Assert.Equal(Base, BosXboxWorldLighting.Color(packet, Origin, Origin, Base));
        Assert.Equal(Base, BosXboxWorldLighting.Color(packet, new BosVifInt3(32, 0, 0), PlusX, Base));
        Assert.Equal(101, BosXboxWorldLighting.Code(100.5f / 256f));
        Assert.Equal(128, BosXboxWorldLighting.Code(0.5f));
        Assert.Equal(255, BosXboxWorldLighting.Code(1f));

        // ⛔ Controls: not half to even at the midpoint; not the ceiling just below it.
        Assert.NotEqual(100, BosXboxWorldLighting.Code(100.5f / 256f));
        Assert.Equal(100, BosXboxWorldLighting.Code(100.49f / 256f));
    }
}
