using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

/// <summary>
///     The zone floor plan (<see cref="ShadowkeyZoneFloorPlan" />, design section 6 with review M3 and S5 applied) on a
///     6 x 6 synthetic zone at 1 and 8 pixels a tile, every expected pixel derived by hand below (and reproduced by the
///     package's scalar Python transliteration). The zone: every cell lit 0x800 (row 8), the recognizable light table
///     (entry i of row r is ((r &amp; 31) &lt;&lt; 7) | (i &amp; 127), so row 8 shows index i as (4 x 17, (i &gt;&gt; 4) x 17,
///     (i &amp; 15) x 17)), texture 0 storing each texel as its column and texture 1 as its stored row + 128.
/// </summary>
/// <remarks>
///     Surfaces: 0 (1, 1, 0, 0, 0, t0) two texels a tile; 1 (1, 1, 0, 128, 0, t1) half a tile on in v; 2 hidden (0x20);
///     3 (1, 1, 32, 0, 0, t0), whose u carries the half-texel quantization d = (32 x 2) mod 128 = 64; 4 (7, 7, 0, 0, 0, t0)
///     128 texels a tile. Interior cells: (2, 1) blocked with top surface 1; (3, 1) floor 0xFF; (4, 1) floor surface 2;
///     (1, 2) k = 2 (flags 0x20); (2, 2) floor surface 3; (3, 2) floor surface 4; (4, 4) floor surface 1 with nudge 3,
///     moving grid corner (4, 4) by (-128, -128) to (3.5, 3.5); every other cell floor surface 0.
/// </remarks>
public sealed class ShadowkeyZoneFloorPlanTests
{
    /// <summary>
    ///     The plan zone (see the type remarks); <paramref name="firstSurfaceTexture" /> replaces surface 0's texture
    ///     (2 or more names a texture the two-texture <c>.ztx</c> lacks, which the floor plan refuses).
    /// </summary>
    internal static ShadowkeyTestBuilder.Zone PlanZone(byte cornerNudge = 3, byte firstSurfaceTexture = 0)
    {
        var flat = ShadowkeyTestBuilder.Prototype.Flat;
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 36).ToArray();
        cells[1 * 6 + 2] = (ShadowkeyMapCell.BlockedFlag, 1);
        cells[1 * 6 + 3] = (0, 2);
        cells[1 * 6 + 4] = (0, 3);
        cells[2 * 6 + 1] = (0x20, 0);
        cells[2 * 6 + 2] = (0, 4);
        cells[2 * 6 + 3] = (0, 5);
        cells[4 * 6 + 4] = (0, 6);
        return new ShadowkeyTestBuilder.Zone
        {
            Stem = "plan",
            Width = 6,
            Height = 6,
            Cells = cells,
            Lights = Enumerable.Repeat((ushort)0x800, 36).ToArray(),
            Prototypes =
            [
                flat, flat with { Top = 1 }, flat with { FloorSurface = ShadowkeyCellPrototype.NoSurface },
                flat with { FloorSurface = 2 }, flat with { FloorSurface = 3 }, flat with { FloorSurface = 4 },
                flat with { FloorSurface = 1, Nudge = cornerNudge }
            ],
            Surfaces =
            [
                new ShadowkeyTestBuilder.Surface(1, 1, 0, 0, 0, firstSurfaceTexture),
                new ShadowkeyTestBuilder.Surface(1, 1, 0, 128, 0, 1),
                new ShadowkeyTestBuilder.Surface(1, 1, 0, 0, ShadowkeySurface.HiddenFlag, 0),
                new ShadowkeyTestBuilder.Surface(1, 1, 32, 0, 0, 0), new ShadowkeyTestBuilder.Surface(7, 7, 0, 0, 0, 0)
            ],
            TextureContent = [Coded(static (_, column) => column), Coded(static (row, _) => row + 128)],
            RecognizableLightTable = true
        };
    }

    /// <summary>
    ///     One pixel a tile: each pixel averages the texels whose centers its footprint holds, rounded half up. Cell (1, 1):
    ///     u and v run x / 128 over [2, 4), texels 2 and 3, so the mean of B 2 x 17 and 3 x 17 is 42.5, 43: (68, 0, 43).
    ///     Control: the texel under the pixel center (texel 3) is (68, 0, 51). The blocked cell (2, 1) shows its TOP through
    ///     surface 1: v (R + 128) / 128 over [3, 5), stored rows 3 and 4, (51 + 68) / 2 = 59.5, 60: (68, 0, 60). The hole
    ///     (3, 1), the hidden surface (4, 1) and the border cell (0, 0) are black. Cell (1, 2) with k = 2 draws row 10
    ///     (R 5 x 17): (85, 0, 43). Cell (3, 2) at 128 texels a tile averages 16,384 texels, columns 0..127: G 59.5 and B
    ///     127.5 round to (68, 60, 128).
    /// </summary>
    [Fact]
    public void AtOnePixelATile_EachPixelAveragesItsTexels()
    {
        var render = Render(PlanZone(), 1);

        Assert.Equal((6, 6), (render.Width, render.Height));
        Assert.Equal((68, 0, 43), Pixel(render, 1, 1));
        Assert.NotEqual((68, 0, 51), Pixel(render, 1, 1));
        Assert.Equal((68, 0, 60), Pixel(render, 2, 1));
        Assert.Equal((0, 0, 0), Pixel(render, 3, 1));
        Assert.Equal((0, 0, 0), Pixel(render, 4, 1));
        Assert.Equal((0, 0, 0), Pixel(render, 0, 0));
        Assert.Equal((85, 0, 43), Pixel(render, 1, 2));
        Assert.Equal((68, 60, 128), Pixel(render, 3, 2));
        Assert.All(Enumerable.Range(0, 36), i => Assert.Equal(255, render.Rgba[i * 4 + 3]));
    }

    /// <summary>
    ///     Eight pixels a tile (32 units a pixel, a quarter texel on a two-texel surface, so most footprints hold no texel
    ///     center and show the texel under the pixel center). Pixel (8, 8), cell (1, 1): u center 272 / 128 = 2.125, texel
    ///     2: (68, 0, 34). Pixel (16, 8), the blocked top: v (272 + 128) / 128 = 3.125, stored row 3: (68, 0, 51). Pixel
    ///     (8, 16), k = 2: (85, 0, 34). Pixel (24, 16), cell (3, 2) at 128 texels a tile: x / 2 over [384, 400), columns
    ///     0..15, B 127.5: (68, 0, 128); control: the texel under its center, column 8, is B 136. Pixels (28, 8) and (36, 8),
    ///     the hole and the hidden surface, are black.
    /// </summary>
    [Fact]
    public void AtEightPixelsATile_APixelShowsItsTexelsOrTheOneUnderItsCenter()
    {
        var render = Render(PlanZone(), 8);

        Assert.Equal((48, 48), (render.Width, render.Height));
        Assert.Equal((68, 0, 34), Pixel(render, 8, 8));
        Assert.Equal((68, 0, 51), Pixel(render, 16, 8));
        Assert.Equal((85, 0, 34), Pixel(render, 8, 16));
        Assert.Equal((68, 0, 128), Pixel(render, 24, 16));
        Assert.NotEqual((68, 0, 136), Pixel(render, 24, 16));
        Assert.Equal((0, 0, 0), Pixel(render, 28, 8));
        Assert.Equal((0, 0, 0), Pixel(render, 36, 8));
    }

    /// <summary>
    ///     The half-texel quantization: surface 3's u is (x + 32) &lt;&lt; 1, quantized by d = 64, so t = 2 x / 256 = x / 128.
    ///     Pixel (19, 19) (center x 624): t = 4.875, texel 4, (68, 0, 68). Control: the unquantized t (624 + 32) / 128 =
    ///     5.125 would show texel 5, (68, 0, 85).
    /// </summary>
    [Fact]
    public void TheHalfTexelQuantization_ShiftsTheTexelGrid()
    {
        var render = Render(PlanZone(), 8);

        Assert.Equal((68, 0, 68), Pixel(render, 19, 19));
        Assert.NotEqual((68, 0, 85), Pixel(render, 19, 19));
    }

    /// <summary>
    ///     A nudged corner moves the faces' boundaries: cell (4, 4)'s nudge 3 moves grid corner (4, 4) to (3.5, 3.5), so the
    ///     pixel (29, 29) (center (3.6875, 3.6875)) leaves cell (3, 3), whose first triangle is now flat on the diagonal,
    ///     and falls in (4, 4)'s second triangle ((4, 5), (5, 4), (3.5, 3.5)): its surface 1 shows stored row (944 + 128) /
    ///     128 = 8.375, row 8: (68, 0, 136). Control: un-nudged, the pixel is cell (3, 3)'s column 7, (68, 0, 119).
    /// </summary>
    [Fact]
    public void ANudgedCorner_MovesWhichFaceAPixelShows()
    {
        var nudged = Render(PlanZone(), 8);
        var plain = Render(PlanZone(cornerNudge: 0), 8);

        Assert.Equal((68, 0, 136), Pixel(nudged, 29, 29));
        Assert.Equal((68, 0, 119), Pixel(plain, 29, 29));
    }

    /// <summary>
    ///     ⚑ Design review M3: the row is floor((n0 La + n1 Lb + n2 Lc) / (256 det)) in integers. Pixel (36, 29) lies in cell
    ///     (4, 3)'s first triangle, slots 0 (the nudged (3.5, 3.5)), 1 (5, 4) and 2 (5, 3), scaled by 2S = 16: a = (14,336,
    ///     14,336), b = (20,480, 16,384), c = (20,480, 12,288); center (18,688, 15,104); det = -25,165,824, so n0 =
    ///     7,340,032, n1 = 13,631,488, n2 = 4,194,304 after the sign. Uniform light 0x800 gives exactly row 8, and texel 9
    ///     (center 1,168 / 128 = 9.125): (68, 0, 153). Control: the float64 blend l0 0x800 + l1 0x800 + (1 - l0 - l1) 0x800
    ///     is 2,047.9999999999998, row 7, (51, 136, 153).
    /// </summary>
    [Fact]
    public void TheRow_IsExactIntegerArithmetic_WhereAFloatBlendDropsARow()
    {
        var render = Render(PlanZone(), 8);
        const long ax = 14_336, ar = 14_336, bx = 20_480, br = 16_384, cx = 20_480, cr = 12_288;
        const long x = (2 * 36 + 1) * 256, r = (2 * 29 + 1) * 256;
        var det = (br - cr) * (ax - cx) + (cx - bx) * (ar - cr);
        var n0 = -((br - cr) * (x - cx) + (cx - bx) * (r - cr));
        var n1 = -((cr - ar) * (x - cx) + (ax - cx) * (r - cr));
        var d = -det;
        var n2 = d - n0 - n1;

        Assert.Equal((7_340_032L, 13_631_488L, 4_194_304L, 25_165_824L), (n0, n1, n2, d));
        Assert.Equal(8, (n0 * 0x800 + n1 * 0x800 + n2 * 0x800) / (256 * d));
        Assert.Equal((68, 0, 153), Pixel(render, 36, 29));
        double l0 = n0 / (double)d, l1 = n1 / (double)d;
        var l2 = 1.0 - l0 - l1;
        var blended = l0 * 0x800 + l1 * 0x800 + l2 * 0x800;
        Assert.Equal(7, (int)Math.Floor(blended / 256.0));
        Assert.NotEqual((51, 136, 153), Pixel(render, 36, 29));
    }

    /// <summary>
    ///     The 2D pane draws the floor plan as its floor layer when it is given the three files, and the height ramp when it
    ///     is not; a prototype naming a missing <c>.sur</c> row refuses the floor plan input.
    /// </summary>
    [Fact]
    public void TheLevel2DSource_DrawsTheFloorPlanAsItsFloorLayer_WhenGivenTheFiles()
    {
        var zone = PlanZone();
        var (map, prototypes, input) = Read(zone);

        var token = TestContext.Current.CancellationToken;
        var source = ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, 8, input, token);
        var ramp = ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, 8, cancellationToken: token);

        Assert.True(source.HasFloorPlan);
        Assert.False(ramp.HasFloorPlan);
        var floor = source.Render(Level2DLayer.Floor)!.Value;
        Assert.Equal(Render(zone, 8).Rgba, floor.Rgba);
        Assert.NotEqual(ramp.Render(Level2DLayer.Floor)!.Value.Rgba, floor.Rgba);
        var truncated = new ShadowkeyFloorPlanInput(input.Surfaces.Take(4).ToList(), input.StoredTextures, input.LightTable);
        Assert.Throws<InvalidDataException>(() =>
            ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, 8, truncated, token));
    }

    /// <summary>
    ///     ⚑ Package review SF2: the source renders the floor plan ONCE, in <c>ForZone</c> under the caller's token
    ///     (the Assets pane builds it off the UI thread), and every floor-layer <c>Render</c> hands over a copy of
    ///     that picture, equal pixels in a new buffer. A canceled token cancels <c>ForZone</c> given the files;
    ///     control: without them nothing renders there, so the same token passes and the floor layer is the ramp.
    /// </summary>
    [Fact]
    public void TheLevel2DSource_RendersTheFloorPlanOnceInForZone_AndHandsOverCopies()
    {
        var zone = PlanZone();
        var (map, prototypes, input) = Read(zone);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, 8, input, canceled.Token));
        Assert.False(ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, 8, cancellationToken: canceled.Token)
            .HasFloorPlan);
        var source = ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, 8, input,
            TestContext.Current.CancellationToken);
        var first = source.Render(Level2DLayer.Floor)!.Value;
        var second = source.Render(Level2DLayer.Floor)!.Value;

        Assert.Equal(Render(zone, 8).Rgba, first.Rgba);
        Assert.Equal(first.Rgba, second.Rgba);
        Assert.NotSame(first.Rgba, second.Rgba);
    }

    /// <summary>
    ///     The input readers refuse what does not read, naming the file: a <c>.ztx</c> that does not tile and a texture of
    ///     the wrong length; the render checks the token once per face.
    /// </summary>
    [Fact]
    public void TheInputs_RefuseWhatDoesNotRead_AndTheRenderCanBeCanceled()
    {
        var zone = PlanZone();
        var files = zone.Build();
        var (map, prototypes, input) = Read(zone);
        var surfaces = ShadowkeyZoneFiles.ParseSur(files["plan.sur"], "plan.sur");
        var broken = ShadowkeyTestBuilder.Envelope(new byte[1 + 16384 + 1]);

        var error = Assert.Throws<InvalidDataException>(() =>
            ShadowkeyFloorPlanInput.Read(surfaces, broken, "plan.ztx", files["plan.zlu"], "plan.zlu"));
        Assert.Contains("plan.ztx", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => ShadowkeyZoneFloorPlan.Render(map, prototypes, input.Surfaces,
            [new byte[100], input.StoredTextures[1]], input.LightTable, 1, TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => ShadowkeyZoneFloorPlan.Render(map, prototypes, input.Surfaces,
            input.StoredTextures, input.LightTable, 1, canceled.Token));
        Assert.Equal("shadowkey.zone.floor-plan/1", ShadowkeyZoneFloorPlan.RuleId);
    }

    /// <summary>Unbounded texel footprints are refused; ARM shifts at least 32 still produce coordinate zero.</summary>
    [Theory]
    [InlineData(8, 1, true)]
    [InlineData(1, 31, true)]
    [InlineData(31, 31, true)]
    [InlineData(32, 255, false)]
    public void TextureShifts_CannotCreateUnboundedFootprints(byte u, byte v, bool refused)
    {
        var (map, prototypes, input) = Read(PlanZone());
        var surfaces = input.Surfaces.ToArray();
        surfaces[0] = surfaces[0] with { Log2U = u, Log2V = v };
        Level2DRender Draw() => ShadowkeyZoneFloorPlan.Render(map, prototypes, surfaces, input.StoredTextures,
            input.LightTable, 1, TestContext.Current.CancellationToken);

        if (refused)
        {
            Assert.Contains("floor-plan texture shifts", Assert.Throws<InvalidDataException>(() => Draw()).Message,
                StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal((68, 0, 0), Pixel(Draw(), 1, 1));
        }
    }

    private static Level2DRender Render(ShadowkeyTestBuilder.Zone zone, int scale)
    {
        var (map, prototypes, input) = Read(zone);
        return ShadowkeyZoneFloorPlan.Render(map, prototypes, input.Surfaces, input.StoredTextures, input.LightTable,
            scale);
    }

    /// <summary>A built zone's grid, prototypes and floor-plan input, parsed by the production readers.</summary>
    internal static (ShadowkeyZoneMap Map, ShadowkeyCellPrototypes Prototypes, ShadowkeyFloorPlanInput Input) Read(
        ShadowkeyTestBuilder.Zone zone)
    {
        var files = zone.Build();
        var (map, prototypes, surfaces) = ShadowkeyTileQuadsTests.Parse(zone);
        var input = ShadowkeyFloorPlanInput.Read(surfaces, files[zone.Stem + ".ztx"], zone.Stem + ".ztx",
            files[zone.Stem + ".zlu"], zone.Stem + ".zlu");
        return (map, prototypes, input);
    }

    private static (int R, int G, int B) Pixel(Level2DRender render, int x, int y)
    {
        var offset = (y * render.Width + x) * 4;
        return (render.Rgba[offset], render.Rgba[offset + 1], render.Rgba[offset + 2]);
    }

    /// <summary>A stored 128 x 128 texture (bottom row first) whose texel at (stored row, column) is <paramref name="texel" />.</summary>
    private static byte[] Coded(Func<int, int, int> texel)
    {
        var bytes = new byte[ShadowkeyTextureBank.TextureLength];
        for (var row = 0; row < 128; row++)
        {
            for (var column = 0; column < 128; column++)
            {
                bytes[row * 128 + column] = (byte)texel(row, column);
            }
        }

        return bytes;
    }
}
