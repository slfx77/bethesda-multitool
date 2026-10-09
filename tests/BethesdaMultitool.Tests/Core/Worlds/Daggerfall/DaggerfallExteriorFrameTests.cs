using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The frame a Daggerfall exterior's map and scene share, pinned against values worked out by hand from the stated rules:
///     an engine point (x, z) past the location's origin is map (x, 4,096 - z) in block units and document 256 times that on
///     the ground plane; FALL.EXE places a sub-block at (4,096 column + slot.x, 4,096 (row + 1) - slot.z); block (column,
///     row) is the map square (4,096 column, -4,096 row, 4,096, 4,096), row 0 south at the bottom.
/// </summary>
public sealed class DaggerfallExteriorFrameTests
{
    private const string City = "daggerfall/location/17/1/exterior";

    /// <summary>
    ///     A sub-block stored at (2,048, 2,048) in block (1, 0) is engine (6,144, 2,048) past the origin, map (6,144, 2,048),
    ///     document (1,572,864, 0, 524,288), exactly the RMB scene reader's translation of the same engine point in its
    ///     location frame (block-local z 4,096 - 2,048); one stored at (100, 300) in block (0, 1) is map (100, -3,796). The
    ///     rival readings land elsewhere: z added instead of subtracted gives map y -2,048 for the first, and the row
    ///     unnegated gives map y 4,396 for the second.
    /// </summary>
    [Fact]
    public void SubBlockPoint_IsTheEnginesPlacement_AndTheReadersTranslation()
    {
        var point = DaggerfallExteriorFrame.SubBlockPoint(1, 0, 2048, 2048);
        var coordinates = DaggerfallExteriorFrame.Coordinates(City);

        Assert.Equal(new MapPoint(6144, 2048), point);
        Assert.True(coordinates.TryToWorld(point, out var document));
        Assert.Equal(new Vector3(1_572_864, 0, 524_288), document);
        Assert.Equal(DaggerfallRmbSceneUnits.Translation(2048, 0, 2048, 1, 0), document);
        Assert.Equal(new MapPoint(100, -3796), DaggerfallExteriorFrame.SubBlockPoint(0, 1, 100, 300));
        Assert.NotEqual(new MapPoint(6144, -2048), point);
        Assert.Equal(new MapPoint(6144, 2048), DaggerfallExteriorFrame.Point(6144, 2048));
    }

    /// <summary>
    ///     A block read alone and placed by its cell's transform lands where the reader's location composition puts it: the
    ///     transform of block (1, 0) is 256 (4,096, 0, 0) and of block (0, 1) 256 (0, 0, -4,096); a point of the block read
    ///     alone, translated so, equals the location translation of the same point.
    /// </summary>
    [Fact]
    public void BlockTransform_IsTheReadersBlockOffset()
    {
        Assert.Equal(new Vector3(1_048_576, 0, 0), DaggerfallExteriorFrame.BlockTransform(1, 0).Translation);
        Assert.Equal(new Vector3(0, 0, -1_048_576), DaggerfallExteriorFrame.BlockTransform(0, 1).Translation);
        var alone = DaggerfallRmbSceneUnits.Translation(1000, -64, 2596, 0, 0);
        Assert.Equal(DaggerfallRmbSceneUnits.Translation(1000, -64, 2596, 0, 1),
            Vector3.Transform(alone, DaggerfallExteriorFrame.BlockTransform(0, 1)));
        Assert.Equal(new Vector3(256_000, 16_384, 384_000), alone);
    }

    /// <summary>
    ///     The grid numbers cells with the game's (column, row), row 0 at the bottom: (100, 100) is cell (0, 0), (100, -100)
    ///     cell (0, 1), (5,000, -1,000) cell (1, 1), laid over block (1, 1)'s square (4,096, -4,096, 4,096, 4,096); the
    ///     composed automap of a 2 x 2 grid covers (0, -4,096, 8,192, 8,192) and of an 8 x 8 grid (0, -28,672, 32,768,
    ///     32,768).
    /// </summary>
    [Fact]
    public void Grid_NumbersRowZeroAtTheBottom()
    {
        var grid = DaggerfallExteriorFrame.Grid();

        Assert.True(grid.TryGetCell(new MapPoint(100, 100), out var south));
        Assert.Equal(new MapGridCell(0, 0), south);
        Assert.True(grid.TryGetCell(new MapPoint(100, -100), out var north));
        Assert.Equal(new MapGridCell(0, 1), north);
        Assert.True(grid.TryGetCell(new MapPoint(5000, -1000), out var corner));
        Assert.Equal(new MapGridCell(1, 1), corner);
        Assert.Equal(new MapRectangle(4096, -4096, 4096, 4096), grid.GetCellBounds(corner));
        Assert.Equal(new MapRectangle(4096, -4096, 4096, 4096), DaggerfallExteriorFrame.BlockBounds(1, 1));
        Assert.Equal(new MapRectangle(0, -4096, 8192, 8192), DaggerfallExteriorFrame.AutomapBounds(2, 2));
        Assert.Equal(new MapRectangle(0, -28672, 32768, 32768), DaggerfallExteriorFrame.AutomapBounds(8, 8));
        Assert.Equal(new MapRectangle(0, 0, 4096, 4096), DaggerfallExteriorFrame.AutomapBounds(1, 1));
    }

    /// <summary>
    ///     The top view is a proper image: east (+x) is map right and document +X, north (+z) is map up and document -Z, and
    ///     a camera looking down with right +X and up -Z has right x up = +Y, toward the viewer, the plane normal of the
    ///     coordinate space and the world up.
    /// </summary>
    [Fact]
    public void TopView_IsNotMirrored()
    {
        var coordinates = DaggerfallExteriorFrame.Coordinates(City);

        Assert.True(DaggerfallExteriorFrame.Point(100, 0).X > DaggerfallExteriorFrame.Point(0, 0).X);
        Assert.True(DaggerfallExteriorFrame.Point(0, 100).Y < DaggerfallExteriorFrame.Point(0, 0).Y);
        Assert.True(coordinates.TryToWorld(DaggerfallExteriorFrame.Point(0, 100), out var north));
        Assert.True(coordinates.TryToWorld(DaggerfallExteriorFrame.Point(0, 0), out var origin));
        Assert.Equal(DaggerfallWorldFrame.MapUp, Vector3.Normalize(north - origin));
        Assert.Equal(Vector3.UnitY, Vector3.Cross(Vector3.UnitX, DaggerfallWorldFrame.MapUp));
        var normal = Vector3.Cross(coordinates.VerticalAxis.GetValueOrDefault(),
            coordinates.HorizontalAxis.GetValueOrDefault());
        Assert.Equal(Vector3.UnitY, Vector3.Normalize(normal));
        Assert.Equal(DaggerfallWorldFrame.BlockUnits, coordinates.Units);
        Assert.True(coordinates.HasSameFrame(DaggerfallExteriorFrame.Coordinates(City)));
        Assert.False(coordinates.HasSameFrame(DaggerfallExteriorFrame.Coordinates("daggerfall/location/17/0/exterior")));
    }

    /// <summary>Exterior identities parse back; other identities do not.</summary>
    [Theory]
    [InlineData("daggerfall/location/17/1231/exterior", true, 17, 1231)]
    [InlineData("daggerfall/location/17/1231/dungeon", false, -1, -1)]
    [InlineData("daggerfall/location/17/1231", false, -1, -1)]
    [InlineData("daggerfall/location//1231/exterior", false, -1, -1)]
    public void ExteriorIds_ParseBack(string key, bool parses, int region, int index)
    {
        Assert.Equal(parses, DaggerfallWorldIds.TryParseExterior(key, out var parsedRegion, out var parsedIndex));
        Assert.Equal(region, parsedRegion);
        Assert.Equal(index, parsedIndex);
        Assert.Equal("daggerfall/location/17/1231/exterior", DaggerfallWorldIds.Exterior(17, 1231));
    }

    /// <summary>
    ///     Block model keys carry the climate set and, for a block whose ground FALL.EXE stamps one tile row south (the
    ///     northmost row of a location with 8 block rows, RE-31), the <c>ground-shifted</c> segment; both round trip, and the
    ///     same block with and without the shift are different keys.
    /// </summary>
    [Fact]
    public void BlockModelKeys_RoundTrip_WithAndWithoutTheGroundShift()
    {
        Assert.Equal("daggerfall/rmb/231-dry/RESIAL07.RMB",
            DaggerfallWorldIds.BlockModel("resiaL07.rmb", DaggerfallRmbClimate.Default));
        Assert.Equal("daggerfall/rmb/226-winter/RESIAL07.RMB", DaggerfallWorldIds.BlockModel("RESIAL07.RMB",
            new DaggerfallRmbClimate(226, DaggerfallRmbGroundVariant.Winter)));
        Assert.Equal("daggerfall/rmb/231-dry/ground-shifted/WALLAA04.RMB",
            DaggerfallWorldIds.BlockModel("wallaa04.rmb", DaggerfallRmbClimate.Default, true));
        Assert.Equal("daggerfall/rmb/231-dry/WALLAA04.RMB",
            DaggerfallWorldIds.BlockModel("WALLAA04.RMB", DaggerfallRmbClimate.Default, false));

        Assert.True(DaggerfallWorldIds.TryParseBlockModel("daggerfall/rmb/223-rain/RESIAL07.RMB", out var name,
            out var climate, out var shifted));
        Assert.Equal("RESIAL07.RMB", name);
        Assert.False(shifted);
        Assert.Equal(new DaggerfallRmbClimate(223, DaggerfallRmbGroundVariant.Rain), climate);
        var shiftedKey = DaggerfallWorldIds.BlockModel("WALLAA04.RMB",
            new DaggerfallRmbClimate(231, DaggerfallRmbGroundVariant.Winter), true);
        Assert.True(DaggerfallWorldIds.TryParseBlockModel(shiftedKey, out var shiftedName, out var shiftedClimate,
            out var groundShifted));
        Assert.Equal("WALLAA04.RMB", shiftedName);
        Assert.True(groundShifted);
        Assert.Equal(new DaggerfallRmbClimate(231, DaggerfallRmbGroundVariant.Winter), shiftedClimate);
        Assert.NotEqual(shiftedKey, DaggerfallWorldIds.BlockModel("WALLAA04.RMB",
            new DaggerfallRmbClimate(231, DaggerfallRmbGroundVariant.Winter)));
    }

    /// <summary>
    ///     The block model key parser is strict: no climate token, an RDB, an unknown climate, any other middle segment, the
    ///     segment in another case, twice, after the name or with no name after it, and a non-block identity are refused,
    ///     and a refused key reports no ground shift.
    /// </summary>
    [Theory]
    [InlineData("daggerfall/rmb/RESIAL07.RMB")]
    [InlineData("daggerfall/rmb/231-dry/N0000002.RDB")]
    [InlineData("daggerfall/rmb/233-dry/RESIAL07.RMB")]
    [InlineData("daggerfall/rmb/231-dry/a/B.RMB")]
    [InlineData("daggerfall/rmb/231-dry/shifted/WALLAA04.RMB")]
    [InlineData("daggerfall/rmb/231-dry/Ground-Shifted/WALLAA04.RMB")]
    [InlineData("daggerfall/rmb/231-dry/ground-shifted/ground-shifted/WALLAA04.RMB")]
    [InlineData("daggerfall/rmb/231-dry/WALLAA04.RMB/ground-shifted")]
    [InlineData("daggerfall/rmb/231-dry/ground-shifted/")]
    [InlineData("daggerfall/rmb/231-dry/ground-shifted")]
    [InlineData("daggerfall/rmb/ground-shifted/231-dry/WALLAA04.RMB")]
    [InlineData("daggerfall/location/17/1231/exterior")]
    public void BlockModelKeys_RefuseAnythingElse(string key)
    {
        Assert.False(DaggerfallWorldIds.TryParseBlockModel(key, out var name, out var climate, out var shifted));
        Assert.Null(name);
        Assert.Null(climate);
        Assert.False(shifted);
    }
}
