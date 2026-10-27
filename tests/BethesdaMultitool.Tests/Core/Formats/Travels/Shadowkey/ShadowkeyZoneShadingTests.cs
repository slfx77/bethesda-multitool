using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The per-vertex terms of 6R51.APP's zone drawer 0x1005D784 (<see cref="ShadowkeyZoneShading" />; read and emulated
///     by the investigator and the binding verifier 2026-10-26): the generated texture coordinates of every mode with
///     their controls, the 32-bit shift, the half-texel step, the drawn texture, the corner nudges, the corner light and
///     its clamp, the light row and the orientation of a triangle against its face. Every expected value is computed by
///     hand in the comments.
/// </summary>
public sealed class ShadowkeyZoneShadingTests
{
    /// <summary>s0 = 4, s1 = 5, offU = 100, offV = -60, no flags.</summary>
    private static readonly ShadowkeySurface Surface = new(4, 5, 100, -60, 0, 0);

    /// <summary>The vertex every mode is evaluated at: x 300, height 200, row 700.</summary>
    private static readonly ShadowkeyZonePoint Point = new(300, 200, 700);

    /// <summary>
    ///     Mode 0 (row, h): u = (700 + 100) &lt;&lt; 4 = 12,800, v = (200 - 60) &lt;&lt; 5 = 4,480; mode 1 (-row, h): u =
    ///     (-700 + 100) &lt;&lt; 4 = -9,600; mode 2 (x, h): u = 400 &lt;&lt; 4 = 6,400; mode 3 (-x, h): u = -200 &lt;&lt; 4 =
    ///     -3,200; modes 4 and 5 (x, row): u = 6,400, v = 640 &lt;&lt; 5 = 20,480.
    /// </summary>
    [Theory]
    [InlineData(ShadowkeyTileQuads.WestWallMode, 12800, 4480)]
    [InlineData(ShadowkeyTileQuads.EastWallMode, -9600, 4480)]
    [InlineData(ShadowkeyTileQuads.PlusRowWallMode, 6400, 4480)]
    [InlineData(ShadowkeyTileQuads.MinusRowWallMode, -3200, 4480)]
    [InlineData(ShadowkeyTileQuads.CeilingMode, 6400, 20480)]
    [InlineData(ShadowkeyTileQuads.FloorMode, 6400, 20480)]
    public void EveryMode_GivesTheHandComputedCoordinates(int mode, int u, int v)
    {
        Assert.Equal((u, v), ShadowkeyZoneShading.TexelCoordinates(Surface, mode, Point));
    }

    /// <summary>
    ///     Controls on mode 0, each a reading that fails the first assertion above: the offset added after the shift
    ///     ((700 &lt;&lt; 4) + 100 = 11,300), the source pair transposed ((200 + 100) &lt;&lt; 4 = 4,800) and mode 1 without
    ///     its sign (12,800 where the rule gives -9,600).
    /// </summary>
    [Fact]
    public void TheNearMisses_GiveOtherCoordinates()
    {
        var (u, _) = ShadowkeyZoneShading.TexelCoordinates(Surface, ShadowkeyTileQuads.WestWallMode, Point);
        var (east, _) = ShadowkeyZoneShading.TexelCoordinates(Surface, ShadowkeyTileQuads.EastWallMode, Point);

        Assert.NotEqual((Point.Row << 4) + 100, u);
        Assert.NotEqual((Point.Height + 100) << 4, u);
        Assert.NotEqual((Point.Row + 100) << 4, east);
    }

    /// <summary>Flag 0x02 negates u, 0x01 negates v, the scroll flags 0x40 and 0x80 change nothing at frame 0.</summary>
    [Fact]
    public void TheNegateFlags_NegateTheirAxis_AndTheScrollFlagsDoNot()
    {
        ShadowkeySurface Flagged(byte flags)
        {
            return Surface with { Flags = flags };
        }

        Assert.Equal((-12800, 4480),
            ShadowkeyZoneShading.TexelCoordinates(Flagged(ShadowkeySurface.NegateUFlag), ShadowkeyTileQuads.WestWallMode, Point));
        Assert.Equal((12800, -4480),
            ShadowkeyZoneShading.TexelCoordinates(Flagged(ShadowkeySurface.NegateVFlag), ShadowkeyTileQuads.WestWallMode, Point));
        Assert.Equal((12800, 4480), ShadowkeyZoneShading.TexelCoordinates(
            Flagged(ShadowkeySurface.ScrollUFlag | ShadowkeySurface.ScrollVFlag), ShadowkeyTileQuads.WestWallMode, Point));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyZoneShading.TexelCoordinates(Surface, 6, Point));
    }

    /// <summary>
    ///     The shift is an ARM register shift: 32 or more gives 0 (shift byte 0xFF included, Inferred from the loaded
    ///     signed byte's low eight bits), and the result wraps at 32 bits. Control: C#'s own shift masks the amount to five
    ///     bits, so 1 &lt;&lt; 32 is 1 there.
    /// </summary>
    [Fact]
    public void TheShift_IsThirtyTwoBit_AndAnAmountOf32OrMoreGivesZero()
    {
        var amount = 32;

        Assert.Equal(0, ShadowkeyZoneShading.ShiftLeft(1, 32));
        Assert.Equal(0, ShadowkeyZoneShading.ShiftLeft(5, 0xFF));
        Assert.Equal(int.MinValue, ShadowkeyZoneShading.ShiftLeft(1, 31));
        Assert.Equal(0, ShadowkeyZoneShading.ShiftLeft(0x10000, 16));
        Assert.Equal(1, 1 << amount);
    }

    /// <summary>
    ///     The rasterizers take u &gt;&gt; 7 per vertex: u = 1,600 (6.25 texels at 256 a texel) is 12 half texels, texel 6;
    ///     the shift is arithmetic, so -1 stays -1.
    /// </summary>
    [Fact]
    public void TheHalfTexelStep_IsAnArithmeticShiftBySeven()
    {
        Assert.Equal(12, ShadowkeyZoneShading.HalfTexel(1600));
        Assert.Equal(6, ShadowkeyZoneShading.HalfTexel(1600) >> 1);
        Assert.Equal(-1, ShadowkeyZoneShading.HalfTexel(-1));
    }

    /// <summary>
    ///     Byte 7 is loaded signed and clamped to 0 (V5): 0x80 and 0xFF draw texture 0, 0x7F draws 127. Control: read
    ///     unsigned, 128 and 255 would name textures no retail bank holds and the read would be refused.
    /// </summary>
    [Theory]
    [InlineData(0x00, 0)]
    [InlineData(0x05, 5)]
    [InlineData(0x7F, 127)]
    [InlineData(0x80, 0)]
    [InlineData(0xFF, 0)]
    public void TheDrawnTexture_IsByteSevenSignedClampedToZero(int stored, int drawn)
    {
        var surface = Surface with { TextureIndex = (byte)stored };

        Assert.Equal(drawn, surface.DrawnTextureIndex);
        Assert.Equal(stored, surface.TextureIndex);
    }

    [Theory]
    [InlineData(1, 128, 128)]
    [InlineData(2, -128, 128)]
    [InlineData(3, -128, -128)]
    [InlineData(4, 128, -128)]
    [InlineData(5, 128, 0)]
    [InlineData(6, -128, 0)]
    [InlineData(7, 0, 128)]
    [InlineData(8, 0, -128)]
    [InlineData(0, 0, 0)]
    [InlineData(9, 0, 0)]
    [InlineData(0xFF, 0, 0)]
    public void TheNudgeCodes_MoveACornerByHalfATile(int code, int dx, int dr)
    {
        Assert.Equal((dx, dr), ShadowkeyCellPrototype.NudgeOffset((byte)code));
    }

    /// <summary>
    ///     A face vertex at grid corner (i, j) takes cell (i, j)'s light, clamped, whichever face it belongs to, and keeps
    ///     it when its cell's byte 35 nudges it: cell (2, 2) nudges corner (2, 2) by (-128, -128) into cell (1, 1), and the
    ///     vertex still shows cell (2, 2)'s 0x1000. Controls: the face's own cell (1, 1) holds 0x2000 and the cell the
    ///     vertex moved into is that same (1, 1).
    /// </summary>
    [Fact]
    public void ACornerTakesItsOwnCellsLight_NudgedOrNot()
    {
        var lights = new ushort[16];
        lights[1 * 4 + 1] = 0x2000;
        lights[2 * 4 + 2] = 0x1000;
        lights[2 * 4 + 1] = 0;
        lights[1 * 4 + 2] = 0x4000;
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 16).ToArray();
        cells[2 * 4 + 2] = (0, 1);
        var (map, prototypes, _) = ShadowkeyTileQuadsTests.Parse(new ShadowkeyTestBuilder.Zone
        {
            Cells = cells,
            Lights = lights,
            Prototypes = [ShadowkeyTestBuilder.Prototype.Flat, ShadowkeyTestBuilder.Prototype.Flat with { Nudge = 3 }]
        });

        var vertex = ShadowkeyZoneShading.Vertex(map, prototypes, new ShadowkeyTileCorner(2, 2, 0));

        Assert.Equal(new ShadowkeyZonePoint(2 * 256 - 128, 0, 2 * 256 - 128), vertex);
        Assert.Equal(0x1000, ShadowkeyZoneShading.CornerLight(map, 2, 2));
        Assert.NotEqual(map.Cell(1, 1).Light, ShadowkeyZoneShading.CornerLight(map, 2, 2));
        Assert.Equal(ShadowkeyZoneShading.MinimumLight, ShadowkeyZoneShading.CornerLight(map, 1, 2));
        Assert.Equal(ShadowkeyZoneShading.MaximumLight, ShadowkeyZoneShading.CornerLight(map, 2, 1));
        Assert.Equal((0, 0), ShadowkeyZoneShading.Nudge(map, prototypes, 1, 1));
    }

    /// <summary>
    ///     The row is (L &gt;&gt; 8) + k after the clamp: light 0 reads row 4, 0x4000 row 63, and 0x3F00 with k = 3 row 66
    ///     (the dark start of the second bank). A triangle draws at its centroid light: (0x400 + 0x400 + 0x3F00) / 768 =
    ///     18,176 / 768 = 23 (23.67 truncated), plus k.
    /// </summary>
    [Fact]
    public void TheRow_IsTheClampedLightOver256_PlusK()
    {
        Assert.Equal(4, ShadowkeyZoneShading.Row(Math.Clamp(0, ShadowkeyZoneShading.MinimumLight,
            ShadowkeyZoneShading.MaximumLight), 0));
        Assert.Equal(63, ShadowkeyZoneShading.Row(Math.Clamp(0x4000, ShadowkeyZoneShading.MinimumLight,
            ShadowkeyZoneShading.MaximumLight), 0));
        Assert.Equal(66, ShadowkeyZoneShading.Row(0x3F00, 3));
        Assert.Equal(23, ShadowkeyZoneShading.TriangleRow(0x400, 0x400, 0x3F00, 0));
        Assert.Equal(25, ShadowkeyZoneShading.TriangleRow(0x400, 0x400, 0x3F00, 2));
    }

    /// <summary>
    ///     A floor triangle in the game's (x, height, row) frame, (0, 0, 256), (256, 0, 256), (256, 0, 0) (slots 0, 1, 2 of
    ///     cell (0, 0)), faces up; reversed it is inverted (and faces an underside's front); three points collinear in plan
    ///     but not in height are edge-on, three collinear points degenerate.
    /// </summary>
    [Fact]
    public void TheOrientation_FollowsTheCrossProductAgainstTheFront()
    {
        var a = new ShadowkeyZonePoint(0, 0, 256);
        var b = new ShadowkeyZonePoint(256, 0, 256);
        var c = new ShadowkeyZonePoint(256, 0, 0);

        Assert.Equal(ShadowkeyTriangleOrientation.Front,
            ShadowkeyZoneShading.Orientation(ShadowkeyTileQuadKind.Floor, null, a, b, c));
        Assert.Equal(ShadowkeyTriangleOrientation.Inverted,
            ShadowkeyZoneShading.Orientation(ShadowkeyTileQuadKind.Floor, null, c, b, a));
        Assert.Equal(ShadowkeyTriangleOrientation.Front,
            ShadowkeyZoneShading.Orientation(ShadowkeyTileQuadKind.Underside, null, c, b, a));
        Assert.Equal(ShadowkeyTriangleOrientation.EdgeOn, ShadowkeyZoneShading.Orientation(
            ShadowkeyTileQuadKind.Floor, null, a, new ShadowkeyZonePoint(128, 0, 128), new ShadowkeyZonePoint(256, 64, 0)));
        Assert.Equal(ShadowkeyTriangleOrientation.Degenerate, ShadowkeyZoneShading.Orientation(
            ShadowkeyTileQuadKind.Floor, null, a, new ShadowkeyZonePoint(128, 32, 128), new ShadowkeyZonePoint(256, 64, 0)));
    }

    /// <summary>
    ///     ⚑ Design review M2: a REAL triangle perpendicular to its face's front axis is edge-on, not degenerate. Cell (1, 1)
    ///     with floor (0, 0, 0x100, 0) and its corner (1, 1) nudged by (+128, +128) onto the slot 0 to slot 2 diagonal makes
    ///     the floor's second triangle (slot 0 (256, 0, 512), slot 2 (512, 256, 256), slot 3 (384, 0, 384)) a vertical
    ///     sliver: its cross product is (-32,768, 0, -32,768), not zero, with no component along the floor's front (0, 1, 0).
    ///     Control: the pre-review axis test (zero along the front axis = degenerate) would drop it.
    /// </summary>
    [Fact]
    public void AVerticalSliver_IsEdgeOn_NotDegenerate()
    {
        var slot0 = new ShadowkeyZonePoint(256, 0, 512);
        var slot2 = new ShadowkeyZonePoint(512, 256, 256);
        var slot3 = new ShadowkeyZonePoint(384, 0, 384);

        var orientation = ShadowkeyZoneShading.Orientation(ShadowkeyTileQuadKind.Floor, null, slot0, slot2, slot3);

        Assert.Equal(ShadowkeyTriangleOrientation.EdgeOn, orientation);
        long ux = slot2.X - slot0.X, uh = slot2.Height - slot0.Height, ur = slot2.Row - slot0.Row;
        long wx = slot3.X - slot0.X, wh = slot3.Height - slot0.Height, wr = slot3.Row - slot0.Row;
        var cross = (uh * wr - ur * wh, ur * wx - ux * wr, ux * wh - uh * wx);
        Assert.Equal((-32768L, 0L, -32768L), cross);
        // The axis test sees only the component along the front, which is 0.
        Assert.Equal(0L, cross.Item2);
    }
}
