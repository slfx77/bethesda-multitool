using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The frames of the Daggerfall world documents, pinned against values worked out by hand from the stated rules: a
///     dungeon map point is (x + 2,048 X, 2,048 - z - 2,048 Z) in block units and its document point 256 times that (with
///     the height, -y, on +Y); the block grid numbers cells with the MAPS.BSA slot's (X, Z); the world map places a location
///     at the center of its map pixel.
/// </summary>
public sealed class DaggerfallWorldFrameTests
{
    /// <summary>Test Hold's three slots' grid cells.</summary>
    private static readonly (int X, int Z)[] HoldCells = [(0, 0), (1, -1), (0, 1)];

    /// <summary>
    ///     An object at block position (200, -64, 1,900) in the slot at grid (1, -1) is map point (2,248, 2,196) and document
    ///     point (575,488, 16,384, 562,176), exactly the scene reader's placement translation; the rival readings land
    ///     elsewhere: the grid row added unnegated gives map y 2,048 - 1,900 + 2,048 x (-1) = -1,900, and the engine's z
    ///     left unflipped gives 1,900 + 2,048 x (-1) = -148.
    /// </summary>
    [Fact]
    public void DungeonPoint_IsTheSceneReadersPlacement()
    {
        var point = DaggerfallWorldFrame.DungeonPoint(200, 1900, 1, -1);
        var document = DaggerfallWorldFrame.ToDocument(point, DaggerfallWorldFrame.Height(-64));

        Assert.Equal(new MapPoint(2248, 2196), point);
        Assert.Equal(new Vector3(575_488, 16_384, 562_176), document);
        Assert.Equal(DaggerfallSceneUnits.Translation(200, -64, 1900, 1, -1), document);
        Assert.NotEqual(new MapPoint(2248, -1900), point);
        Assert.NotEqual(new MapPoint(2248, -148), point);
    }

    /// <summary>
    ///     The coordinate space maps map (x, y) to document (256 x, 0, 256 y) and back, its plane normal is +Y (world up),
    ///     and two documents of one dungeon share a frame while another dungeon's does not.
    /// </summary>
    [Fact]
    public void DungeonCoordinates_MapTheMapPlaneOntoTheDocument()
    {
        var coordinates = DaggerfallWorldFrame.DungeonCoordinates("daggerfall/location/17/0/dungeon");

        Assert.True(coordinates.TryToWorld(new MapPoint(2248, 2196), out var world));
        Assert.Equal(new Vector3(575_488, 0, 562_176), world);
        Assert.True(coordinates.TryFromWorld(new Vector3(575_488, 16_384, 562_176), out var back));
        Assert.Equal(new MapPoint(2248, 2196), back);
        Assert.Equal(DaggerfallWorldFrame.BlockUnits, coordinates.Units);
        var normal = Vector3.Cross(coordinates.VerticalAxis.GetValueOrDefault(),
            coordinates.HorizontalAxis.GetValueOrDefault());
        Assert.Equal(Vector3.UnitY, Vector3.Normalize(normal));
        Assert.Equal(Vector3.UnitY, DaggerfallWorldFrame.WorldUp);
        Assert.True(coordinates.HasSameFrame(DaggerfallWorldFrame.DungeonCoordinates("daggerfall/location/17/0/dungeon")));
        Assert.False(coordinates.HasSameFrame(DaggerfallWorldFrame.DungeonCoordinates("daggerfall/location/0/1/dungeon")));
        Assert.Equal(new MapPoint(2248, 2196), DaggerfallWorldFrame.FromDocument(575_488, 562_176));
    }

    /// <summary>
    ///     The block in the slot at grid (1, -1) is the square (2,048, 2,048, 2,048, 2,048); the grid reports that square's
    ///     points as cell (1, -1) and lays the cell over the same square; the slot at (0, 1) is (0, -2,048).
    /// </summary>
    [Fact]
    public void BlockGrid_NumbersCellsWithTheSlotsOwnGridCell()
    {
        var grid = DaggerfallWorldFrame.DungeonGrid();

        Assert.Equal(new MapRectangle(2048, 2048, 2048, 2048), DaggerfallWorldFrame.BlockBounds(1, -1));
        Assert.Equal(new MapRectangle(0, -2048, 2048, 2048), DaggerfallWorldFrame.BlockBounds(0, 1));
        Assert.True(grid.TryGetCell(new MapPoint(2248, 2196), out var cell));
        Assert.Equal(new MapGridCell(1, -1), cell);
        Assert.Equal(new MapRectangle(2048, 2048, 2048, 2048), grid.GetCellBounds(cell));
        Assert.True(grid.TryGetCell(DaggerfallWorldFrame.DungeonPoint(100, 100, 0, 1), out var north));
        Assert.Equal(new MapGridCell(0, 1), north);
        Assert.Equal(new MapRectangle(0, -2048, 4096, 6144), DaggerfallWorldFrame.BlocksBounds(HoldCells));
        Assert.Null(DaggerfallWorldFrame.BlocksBounds(Array.Empty<(int X, int Z)>()));
    }

    /// <summary>
    ///     The world map's units are map pixels with no 3D mapping; a location's frame is its pixel padded by 12 and a
    ///     region's its locations' pixels padded by 4; an overlay's 1,001 x 500 pixels lie over (-1, 0, 1,001, 500), stored
    ///     column c over map pixel column c - 1 as FALL.EXE reads them (near miss: the former (0, 0, 1,001, 500), which drew
    ///     the political and climate borders one map pixel east of the locations), and the bounds are that rectangle. The
    ///     map-pixel grid is bounded to the heightmap's 1,000 x 500 pixels (the 1996 demos' world to its 28 x 25): it
    ///     still finds pixel (613, 382), but the overlays' stored column 0 at x = -1 lies in cell (-1, 0), outside the
    ///     bounds (near miss: the former unbounded grid drew and labeled column -1 and every margin cell).
    /// </summary>
    [Fact]
    public void WorldFrame_UsesMapPixels()
    {
        Assert.Equal(DaggerfallWorldFrame.MapPixelUnits, DaggerfallWorldFrame.WorldCoordinates.Units);
        Assert.False(DaggerfallWorldFrame.WorldCoordinates.HasWorldMapping);
        Assert.Equal(new MapRectangle(-1, 0, 1001, 500), DaggerfallWorldFrame.OverlayBounds);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, DaggerfallWorldFrame.WorldBounds);
        var grid = DaggerfallWorldFrame.WorldGrid(DaggerfallWorldDimensions.Retail);
        Assert.Equal(new MapGridCellRange(0, 0, 1000, 500), grid.CellBounds);
        Assert.True(grid.TryGetCell(new MapPoint(613.5, 382.5), out var pixel));
        Assert.Equal(new MapGridCell(613, 382), pixel);
        Assert.True(grid.Contains(pixel));
        Assert.True(grid.TryGetCell(new MapPoint(-0.5, 0.5), out var overlayColumn));
        Assert.Equal(new MapGridCell(-1, 0), overlayColumn);
        Assert.False(grid.Contains(overlayColumn));
        Assert.False(grid.Contains(new MapGridCell(1000, 499)));
        var demo = DaggerfallWorldFrame.WorldGrid(new DaggerfallWorldDimensions(28, 25));
        Assert.Equal(new MapGridCellRange(0, 0, 28, 25), demo.CellBounds);
        Assert.True(demo.Contains(new MapGridCell(27, 24)));
        Assert.False(demo.Contains(new MapGridCell(28, 0)));
    }

    /// <summary>
    ///     Identities are readable and come from MAPS.BSA's keys: region 17's location 179 is
    ///     <c>daggerfall/location/17/179</c> and its dungeon parses back to (17, 179); a location, the world, a region and
    ///     malformed keys do not parse as a dungeon.
    /// </summary>
    [Theory]
    [InlineData("daggerfall/location/17/179/dungeon", true, 17, 179)]
    [InlineData("daggerfall/location/17/179", false, -1, -1)]
    [InlineData("daggerfall/world", false, -1, -1)]
    [InlineData("daggerfall/region/17", false, -1, -1)]
    [InlineData("daggerfall/location/17/dungeon", false, -1, -1)]
    [InlineData("daggerfall/location//179/dungeon", false, -1, -1)]
    [InlineData("daggerfall/location/17/1/2/dungeon", false, -1, -1)]
    [InlineData("daggerfall/location/-1/2/dungeon", false, -1, -1)]
    public void DungeonIds_ParseBack(string key, bool parses, int region, int index)
    {
        Assert.Equal(parses, DaggerfallWorldIds.TryParseDungeon(key, out var parsedRegion, out var parsedIndex));
        Assert.Equal(region, parsedRegion);
        Assert.Equal(index, parsedIndex);
        Assert.Equal("daggerfall/location/17/179/dungeon", DaggerfallWorldIds.Dungeon(17, 179));
        Assert.Equal("daggerfall/region/17", DaggerfallWorldIds.Region(17));
    }
}
