using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.Redguard;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The frame a Redguard map and its scene share (<see cref="RedguardWorldFrame" />): map units are world units, map
///     (x, y) is world (x, 65,536 - z), and the document point is (256 x, 256 height, 256 y - 16,777,216). Each mapping is
///     pinned against a value computed by hand from the engine's rules (cellX = x &gt;&gt; 8, cellZ = (65,536 - z) &gt;&gt; 8;
///     the scene reader's Q = diag(1, -1, -1) at 256 units per world unit), not against another call of the frame.
/// </summary>
public sealed class RedguardWorldFrameTests
{
    /// <summary>
    ///     The coordinate space maps map (768, 1280), the top-left corner of cell (3, 5), to the document point
    ///     (196,608, 0, 1,280 x 256 - 16,777,216 = -16,449,536) and back; the plane normal is +Y. A rival frame that keeps the
    ///     WLD's z as map y would put the corner at y = 65,536 - 1,280 = 64,256, which the round trip refutes.
    /// </summary>
    [Fact]
    public void Coordinates_MapTheCellCornerToTheDocument()
    {
        var space = RedguardWorldFrame.Coordinates("Island");

        Assert.Equal("redguard/map/ISLAND", space.WorldId);
        Assert.Equal(RedguardWorldFrame.Units, space.Units);
        Assert.True(space.TryToWorld(new MapPoint(768, 1280), out var world));
        Assert.Equal(new Vector3(196_608, 0, -16_449_536), world);
        Assert.True(space.TryFromWorld(new Vector3(196_608, 12_345, -16_449_536), out var back));
        Assert.Equal(new MapPoint(768, 1280), back);
        Assert.NotEqual(64_256, back.Y);
        Assert.Equal(new Vector3(196_608, 0, -16_449_536), RedguardWorldFrame.ToDocument(new MapPoint(768, 1280), 0));
        Assert.Equal(new MapPoint(768, 1280), RedguardWorldFrame.FromDocument(196_608, -16_449_536));
    }

    /// <summary>
    ///     A world-unit row (MPSO at world (896, 7, 64128)) lands at map (896, 1408), in cell (3, 5) as the game computes it
    ///     (896 &gt;&gt; 8 = 3, (65,536 - 64,128) &gt;&gt; 8 = 5), and its document point is the scene reader's own MPSO
    ///     translation (256 x, -256 y, -256 z); an MPOB row at native (229,632, -1,792, 16,416,768) is drawn at
    ///     256 (pos &gt;&gt; 8): world (897, -7, 64128), map (897, 1408), the reader's MPOB translation.
    /// </summary>
    [Fact]
    public void Rows_LandInTheGamesCell_AtTheScenesTranslation()
    {
        var statics = new RedguardRgmVector(896, 7, 64128);
        var objects = new RedguardRgmVector(229_632, -1_792, 16_416_768);

        var staticPoint = RedguardWorldFrame.FromWorld(statics);
        var objectPoint = RedguardWorldFrame.FromObject(objects);

        Assert.Equal(new MapPoint(896, 1408), staticPoint);
        Assert.True(RedguardWorldFrame.TryGetCell(staticPoint, out var cellX, out var cellZ));
        Assert.Equal((3, 5), (cellX, cellZ));
        Assert.True(RedguardWldFile.TryMapWorldToCell(896, 64128, out var gameX, out var gameZ));
        Assert.Equal((3, 5), (gameX, gameZ));
        Assert.Equal(new Vector3(229_376, -1_792, -16_416_768), RedguardWorldFrame.ToDocument(staticPoint, -7));
        Assert.Equal(RedguardSceneUnits.WorldPosition(statics), RedguardWorldFrame.ToDocument(staticPoint, -7));
        Assert.Equal(new MapPoint(897, 1408), objectPoint);
        Assert.Equal(7.0, RedguardWorldFrame.ObjectHeight(objects));
        Assert.Equal(new Vector3(229_632, 1_792, -16_416_768),
            RedguardWorldFrame.ToDocument(objectPoint, RedguardWorldFrame.ObjectHeight(objects)));
        Assert.Equal(RedguardSceneUnits.ObjectPosition(objects),
            RedguardWorldFrame.ToDocument(objectPoint, RedguardWorldFrame.ObjectHeight(objects)));
    }

    /// <summary>
    ///     The grid numbers cells as the game does: map (896, 1408) is cell (3, 5), the terrain's bounds are the 256 cells of
    ///     256 units, and points off the grid have no cell.
    /// </summary>
    [Fact]
    public void Grid_NumbersCellsAsTheGame()
    {
        var grid = RedguardWorldFrame.Grid();

        Assert.True(grid.TryGetCell(new MapPoint(896, 1408), out var cell));
        Assert.Equal(new MapGridCell(3, 5), cell);
        Assert.Equal(new MapRectangle(768, 1280, 256, 256), RedguardWorldFrame.CellBounds(3, 5));
        Assert.Equal(new MapRectangle(0, 0, 65_536, 65_536), RedguardWorldFrame.TerrainBounds);
        Assert.False(RedguardWorldFrame.TryGetCell(new MapPoint(-1, 10), out _, out _));
        Assert.False(RedguardWorldFrame.TryGetCell(new MapPoint(10, 65_536), out _, out _));
    }

    /// <summary>
    ///     The surface raster puts cell (3, 5) at pixel (3, 5): a WLD whose only record-42 cell is (3, 5) draws
    ///     <see cref="VoxelLayerRasterizer.ColorFor" />(42) there and black (record 0) at pixel (3, 250), where a frame that
    ///     flipped the rows would have put it. Height pixels are the index doubled.
    /// </summary>
    [Fact]
    public void SurfaceRaster_PutsTheCellAtItsPixel()
    {
        var wld = RedguardWldFile.Parse(RedguardWorldTestData.Terrain(), "TEST.WLD");

        var surface = RedguardWldRasterizer.SurfaceIndex(wld, 1);
        var height = RedguardWldRasterizer.Height(wld, 1);

        Assert.Equal((256, 256), (surface.Width, surface.Height));
        var color = VoxelLayerRasterizer.ColorFor(42);
        Assert.Equal(new[] { color.R, color.G, color.B, (byte)255 }, Pixel(surface, 3, 5));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(surface, 3, 250));
        Assert.Equal(2, surface.DistinctValues);
        Assert.Equal(new byte[] { 20, 20, 20, 255 }, Pixel(height, 11, 21));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(height, 11, 22));
        Assert.False(RedguardWldRasterizer.HasScatter(wld));
    }

    private static byte[] Pixel(RedguardWldRaster raster, int x, int y)
    {
        return raster.Pixels.AsSpan((y * raster.Width + x) * 4, 4).ToArray();
    }
}
