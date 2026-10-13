using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldLightFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The S11 light grid and query (<see cref="BosWorldLightGrid" />, SLUS_205.39 0x0016EFF8 and 0x0016E500 as V-LIGHT
///     read them) on hand-placed lights: the cell by truncation then an arithmetic shift, the head-inserted lists, rows
///     outer and columns inner, the 300-unit padding of the visited cells against the unpadded per-axis overlap, the
///     31-entry capacity, radius 0 and the group byte, and the float32 rounding the EE does. Expected values are written
///     out here, never read back from the code under test.
/// </summary>
public sealed class BosWorldLightGridTests
{
    private static readonly int[] MostRecentFirst = [2, 1, 0];

    private static readonly int[] RowsOuter = [1, 0];

    private static readonly int[] NearOnly = [1];

    private static readonly int[] FirstOnly = [0];

    private static readonly int[] RegistrationOrder = [0, 1];

    /// <summary>
    ///     ⚑ A cell is ((int)x + 0xF00) >> 7: the origin is cell 30; -3840 is 0, -3840.5 truncates to -3840 and is 0;
    ///     -3841 and 3840 fall outside; 3839.9 is 59; -3900 shifts arithmetically to -1, outside.
    ///     ⛔ Control: rounding down (floor) would put -3840.5 at -3841, outside the grid, and a logical shift would put
    ///     -3900 at a huge positive cell.
    /// </summary>
    [Fact]
    public void CellOf_TruncatesThenShiftsArithmetically()
    {
        Assert.Equal<(int X, int Y)?>((30, 30), BosWorldLightGrid.CellOf(0f, 0f));
        Assert.Equal<(int X, int Y)?>((0, 30), BosWorldLightGrid.CellOf(-3840f, 0f));
        Assert.Equal<(int X, int Y)?>((0, 30), BosWorldLightGrid.CellOf(-3840.5f, 0f));
        Assert.Null(BosWorldLightGrid.CellOf(-3841f, 0f));
        Assert.Equal<(int X, int Y)?>((59, 30), BosWorldLightGrid.CellOf(3839.9f, 0f));
        Assert.Null(BosWorldLightGrid.CellOf(3840f, 0f));
        Assert.Null(BosWorldLightGrid.CellOf(-3900f, 0f));

        // ⛔ Controls.
        Assert.Equal(-1, ((int)Math.Floor(-3840.5) + 0xF00) >> 7);
        Assert.True((int)(unchecked((uint)(-3900 + 0xF00)) >> 7) > 59);
    }

    /// <summary>
    ///     ⚑ Registration inserts at the head: three lights registered 0, 1, 2 in one cell list 2, 1, 0.
    ///     ⛔ Control: the registration order is the reverse.
    /// </summary>
    [Fact]
    public void Grid_ListsACellMostRecentlyRegisteredFirst()
    {
        BosWorldLight[] lights =
        [
            Light(Vector3.Zero, (1, 0, 0, 0), 50f), Light(new Vector3(10, 0, 0), (2, 0, 0, 0), 50f),
            Light(new Vector3(20, 0, 0), (3, 0, 0, 0), 50f)
        ];
        var grid = new BosWorldLightGrid(lights);

        Assert.Equal(MostRecentFirst, grid.Cell(30, 30));

        // ⛔ Control.
        Assert.NotEqual(MostRecentFirst, Enumerable.Range(0, 3));
    }

    /// <summary>
    ///     ⚑ The query walks rows (y) outer and columns (x) inner: light 0 in cell (x 30, y 31) and light 1 in cell (x 31,
    ///     y 30) list as [1, 0], row 30 first.
    ///     ⛔ Control: columns outer would list [0, 1], the registration order too.
    /// </summary>
    [Fact]
    public void Query_WalksRowsOuterColumnsInner()
    {
        BosWorldLight[] lights = [Light(new Vector3(0, 128, 0), (1, 0, 0, 0), 200f), Light(new Vector3(128, 0, 0), (2, 0, 0, 0), 200f)];
        Assert.Equal<(int X, int Y)?>((30, 31), lights[0].Cell);
        Assert.Equal<(int X, int Y)?>((31, 30), lights[1].Cell);
        var grid = new BosWorldLightGrid(lights);

        var listed = grid.Query(new Vector3(100, 100, -10), new Vector3(110, 110, 10), BosGroundArithmetic.TowardZero);

        Assert.Equal(RowsOuter, listed);

        // ⛔ Control: columns outer.
        Assert.NotEqual(RowsOuter, RegistrationOrder);
    }

    /// <summary>
    ///     ⚑ The visited cells are the element box padded by 300 units ((int)min + 0xDD4 to (int)max + 0x102C, >> 7): for
    ///     the box 0..16 cells 27 to 32. A light at x 280 (cell 32, radius 300) is listed; one at x 700 (cell 35) is not,
    ///     though its radius of 1,000 reaches the box.
    ///     ⛔ Control: a sphere test without the grid lists both.
    /// </summary>
    [Fact]
    public void Query_VisitsOnlyThePaddedCells()
    {
        BosWorldLight[] lights =
        [
            Light(new Vector3(700, 0, 0), (1, 0, 0, 0), 1000f), Light(new Vector3(280, 0, 0), (2, 0, 0, 0), 300f)
        ];
        var grid = new BosWorldLightGrid(lights);

        var listed = grid.Query(Vector3.Zero, new Vector3(16, 16, 0), BosGroundArithmetic.TowardZero);

        Assert.Equal(NearOnly, listed);
        Assert.Equal(27, (0 + BosWorldLightGrid.QueryLowBias) >> 7);
        Assert.Equal(32, (16 + BosWorldLightGrid.QueryHighBias) >> 7);

        // ⛔ Control: both spheres reach the box.
        Assert.All(lights, light => Assert.True(light.X - light.Radius <= 16f));
    }

    /// <summary>
    ///     ⚑ The overlap is per axis against the UNPADDED box: a light at (40, 40) of radius 30 passes on x and on y for the
    ///     box 0..16 and is listed.
    ///     ⛔ Control: its true distance to the box corner (16, 16) is 33.9, past its radius, so a sphere-box test would drop
    ///     it; and a light at (50, 0) of radius 30 misses x (50 - 30 = 20 above 16) and is not listed.
    /// </summary>
    [Fact]
    public void Query_TestsTheSphereAgainstTheBoxPerAxis()
    {
        BosWorldLight[] lights =
        [
            Light(new Vector3(40, 40, 0), (1, 0, 0, 0), 30f), Light(new Vector3(50, 0, 0), (2, 0, 0, 0), 30f)
        ];
        var grid = new BosWorldLightGrid(lights);

        var listed = grid.Query(Vector3.Zero, new Vector3(16, 16, 0), BosGroundArithmetic.TowardZero);

        Assert.Equal(FirstOnly, listed);

        // ⛔ Control: the true distance.
        Assert.True(Vector2.Distance(new Vector2(16, 16), new Vector2(40, 40)) > 30f);
    }

    /// <summary>
    ///     ⚑ The query lists at most 31 lights (the builder's capacity 0x20 less one): of 40 overlapping lights in one cell
    ///     the 31 registered last, most recent first.
    ///     ⛔ Control: 40 lights overlap.
    /// </summary>
    [Fact]
    public void Query_StopsAt31()
    {
        var lights = Enumerable.Range(0, 40).Select(i => Light(Vector3.Zero, ((byte)i, 0, 0, 0), 50f)).ToArray();
        var grid = new BosWorldLightGrid(lights);

        var listed = grid.Query(Vector3.Zero, Vector3.One, BosGroundArithmetic.TowardZero);

        Assert.Equal(31, listed.Count);
        Assert.Equal(39, listed[0]);
        Assert.Equal(9, listed[^1]);

        // ⛔ Control.
        Assert.Equal(40, grid.Cell(30, 30).Count);
    }

    /// <summary>
    ///     ⚑ A light of radius 0 or of a group byte other than the level's 0 is never listed.
    ///     ⛔ Control: the same light with a radius and group 0 is.
    /// </summary>
    [Fact]
    public void Query_SkipsRadiusZeroAndAnotherGroup()
    {
        var grouped = BosWorldLight.Read(LightRecord(1, (5, 5, 5, 0), 50f, group: 1), 1, 0,
            new BosWorldLightOrigin(0, "grouped", null, 0, 0, false), (0f, 0f, 0f));
        BosWorldLight[] lights = [Light(Vector3.Zero, (1, 0, 0, 0), 0f), grouped];
        var grid = new BosWorldLightGrid(lights);

        Assert.Empty(grid.Query(Vector3.Zero, Vector3.One, BosGroundArithmetic.TowardZero));

        // ⛔ Control.
        var control = new BosWorldLightGrid([Light(Vector3.Zero, (1, 0, 0, 0), 50f)]);
        Assert.Single(control.Query(Vector3.Zero, Vector3.One, BosGroundArithmetic.TowardZero));
    }

    /// <summary>
    ///     ⚑ The EE float arithmetic (<see cref="BosFloat32" />): 2^24 + 3 is 2^24 + 4 to nearest (ties to even) and
    ///     2^24 + 2 toward zero; 32767 x K (K = 0x38000100) is 1.0 to nearest and 0.99999994 toward zero; 1 / 3600 toward
    ///     zero is at or below the nearest.
    ///     ⛔ Control: the two roundings differ on the first two.
    /// </summary>
    [Fact]
    public void Float32_RoundsAsTheEeMode()
    {
        Assert.Equal(16777220f, BosFloat32.Add(16777216f, 3f, BosGroundArithmetic.ToNearest));
        Assert.Equal(16777218f, BosFloat32.Add(16777216f, 3f, BosGroundArithmetic.TowardZero));
        Assert.Equal(1f, BosFloat32.Multiply(32767f, BosGroundQuery.TrigScale, BosGroundArithmetic.ToNearest));
        Assert.Equal(MathF.BitDecrement(1f),
            BosFloat32.Multiply(32767f, BosGroundQuery.TrigScale, BosGroundArithmetic.TowardZero));
        var chop = BosFloat32.Divide(1f, 3600f, BosGroundArithmetic.TowardZero);
        Assert.True((double)chop * 3600 <= 1d);
        Assert.True((double)MathF.BitIncrement(chop) * 3600 > 1d);
        Assert.Equal(-2f, BosFloat32.SubtractChop(1f, 3f));

        // ⛔ Control.
        Assert.NotEqual(BosFloat32.Add(16777216f, 3f, BosGroundArithmetic.ToNearest),
            BosFloat32.Add(16777216f, 3f, BosGroundArithmetic.TowardZero));
    }
}
