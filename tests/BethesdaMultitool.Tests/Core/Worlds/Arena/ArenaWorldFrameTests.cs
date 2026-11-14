using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The frame an Arena map and its scene share (<see cref="ArenaWorldFrame" />), pinned with an asymmetric level so that a
///     reversed column axis, a reversed row axis or a transposition each fails: a 3 x 2 level with a wall at column 0, row 0
///     (the north-east corner in the game) and a door at column 2, row 1 (the south-west corner).
/// </summary>
public sealed class ArenaWorldFrameTests
{
    private const int Width = 3;
    private const int Depth = 2;
    private const ushort WallWord = 0x0202;
    private const ushort DoorWord = 0xB001;

    /// <summary>The door voxel's four corners, sorted by x then y: map x 0 to 128, y 128 to 256.</summary>
    private static readonly MapPoint[] DoorRing = [new(0, 128), new(0, 256), new(128, 128), new(128, 256)];

    /// <summary>
    ///     North up, east right, in the textured top view (slice A3): a city level drawn at 64 pixels a voxel, in a padded 256 x 256 tile
    ///     over (0, 0, 512, 512), with content inside the map rectangle (0, 0, 384, 256). Its top-right block is the wall's
    ///     opaque black stand-in cap, preserving the owner-selected undefined-roof policy; every other block is a
    ///     floor, FLOOR.IMG (1 + x + y) by the floor rule (py, 63 - px), whose north-west pixel is 64, the door's bottom-left
    ///     one included. The door's four outer faces are one stroked ring over map x 0 to 128 and y 128 to 256; its marker
    ///     sits at the door voxel's center, map (64, 192), which the shared coordinate space maps to the world point
    ///     (64, 0, 192), the scene readers' center of that voxel. Mirrored columns put the black cap top-left instead of floor and
    ///     the ring at x 256 to 384; reversed rows put the cap bottom-right; a transposition makes the raster 128 x 192.
    /// </summary>
    [Fact]
    public async Task TopViewStrokesAndMarkers_ShowNorthUpAndEastRight_InTheSceneFrame()
    {
        var map = new ArenaSceneTestData.Map(Width, Depth);
        map.AddLevel(info: null).SetMap1Voxel(0, 0, WallWord).SetMap1Voxel(2, 1, DoorWord);
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaTopViewTestData.CityInfName] = ArenaSceneTestData.Inf();
        var built = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        Assert.Equal(ArenaMapKind.City, built.Kind);
        var level = ArenaWorldTestData.Level(built.Planes, ArenaMapKind.City);
        using var view = new TopDownTileSource(built.Set.Ladder, _ => Task.FromResult(built.Set),
            finestMinimumViewDensity: 1);

        var document = ArenaWorldMapBuilder.Build(level, new object(), 0, view).Document;

        var top = document.Layers.Single(static layer => layer.Id == ArenaTopView.TopLayerId);
        Assert.Empty(top.Rasters);
        var tiles = top.TileSource;
        Assert.NotNull(tiles);
        var raster = await tiles.LoadTileAsync(
            new MapTileKey(ArenaTopView.LevelOf(64), 0, 0), TestContext.Current.CancellationToken);
        Assert.NotNull(raster);
        Assert.Equal(new MapRectangle(0, 0, 512, 512), raster.Bounds);
        Assert.Equal((256, 256), (raster.Image.Width, raster.Image.Height));
        Assert.Equal(0, raster.Image.Pixels.Span[(200 * 256 + 200) * 4 + 3]);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, raster.Image.Pixels.Span.Slice(128 * 4, 4).ToArray());
        Assert.Equal(64, Red(raster.Image, 0, 0));
        Assert.Equal(64, Red(raster.Image, 128, 64));
        Assert.Equal(64, Red(raster.Image, 0, 64));
        Assert.Equal(1, ArenaTopView.Classify(built.Set, built.Planes, built.Kind).CityWallCaps);

        var ring = Assert.Single(document.Layers.Single(static layer => layer.Id == ArenaTopView.ThinWallsLayerId)
            .Shapes);
        Assert.Equal(MapShapeKind.Polygon, ring.Kind);
        Assert.Equal(DoorRing, ring.Points.OrderBy(static point => point.X).ThenBy(static point => point.Y));

        var door = Assert.Single(document.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == ArenaWorldLegend.Door);
        Assert.Equal(new MapPoint(64, 192), door.Position);
        Assert.True(document.Coordinates.TryToWorld(door.Position, out var world));
        Assert.Equal(new Vector3(64, 0, 192), world);
        Assert.Equal(ArenaSceneUnits.VoxelCenter(Width, 2, 1), world);
    }

    /// <summary>
    ///     The wall's 3D faces, as <see cref="ArenaSceneAssembler" /> builds them and the scene readers store them, cover
    ///     exactly the map rectangle of the wall's pixel: X 256 to 384 and Z 0 to 128. A mirrored map would draw the pixel
    ///     over X 0 to 128 while the geometry stays at 256 to 384.
    /// </summary>
    [Fact]
    public void WallPixel_CoversTheSameRectangleAsTheWallGeometry()
    {
        var planes = ArenaWorldTestData.Planes(Width, Depth);
        ArenaWorldTestData.Set(planes.Map1, Width, 0, 0, WallWord);
        var assembly = ArenaSceneAssembler.Assemble(planes, ArenaSceneInf.EmptyTextures(), ArenaMapKind.City, "T");
        var raised = assembly.Mesh.SubMeshes.SelectMany(static mesh => mesh.Vertices)
            .Select(static vertex => ArenaSceneUnits.FromAssembly(vertex.Position))
            .Where(static position => position.Y > 0).ToList();
        Assert.NotEmpty(raised);

        var pixel = ArenaWorldFrame.VoxelBounds(Width, 0, 0);

        Assert.Equal(new MapRectangle(256, 0, 128, 128), pixel);
        Assert.Equal(pixel.X, raised.Min(static position => position.X));
        Assert.Equal(pixel.Right, raised.Max(static position => position.X));
        Assert.Equal(pixel.Y, raised.Min(static position => position.Z));
        Assert.Equal(pixel.Bottom, raised.Max(static position => position.Z));
    }

    /// <summary>
    ///     The scene document of a level carries the same coordinate space as its map, so a focus moves between them.
    /// </summary>
    [Fact]
    public void SceneAndMap_HaveTheSameFrame()
    {
        var level = ArenaWorldTestData.Level(ArenaWorldTestData.Planes(Width, Depth));

        var map = ArenaWorldMapBuilder.Build(level, new object(), 0).Document;
        var scene = ArenaWorldSceneBuilder.Build(level, new NullContent());

        Assert.True(scene.Coordinates.HasSameFrame(map.Coordinates));
        Assert.Equal(Vector3.UnitY, scene.WorldUp);
        Assert.Equal(Vector3.UnitY, scene.MapPlaneNormal);
        Assert.Equal(level.Document.Id, map.Coordinates.WorldId);
    }

    /// <summary>
    ///     Heading 0 faces south (+Z, map down), 0x80 west (-X, map left), 0x100 north and 0x180 east, and each step turns
    ///     clockwise on the north-up map (a positive cross product in the map's y-down frame), as A.EXE's compass and
    ///     movement read (0000:4D7C, 0000:F8E1).
    /// </summary>
    [Fact]
    public void Heading_ZeroFacesSouth_AndIncreasesClockwise()
    {
        AssertNear(new Vector3(0, 0, 1), ArenaWorldFrame.HeadingForward(0));
        AssertNear(new Vector3(-1, 0, 0), ArenaWorldFrame.HeadingForward(0x80));
        AssertNear(new Vector3(0, 0, -1), ArenaWorldFrame.HeadingForward(ArenaWorldFrame.NorthHeading));
        AssertNear(new Vector3(1, 0, 0), ArenaWorldFrame.HeadingForward(0x180));
        AssertNear(ArenaWorldFrame.HeadingForward(0), ArenaWorldFrame.HeadingForward(0x200));
        for (var heading = 0; heading < 0x200; heading += 0x40)
        {
            var from = ArenaWorldFrame.HeadingForward(heading);
            var to = ArenaWorldFrame.HeadingForward(heading + 0x40);
            Assert.True(from.X * to.Z - from.Z * to.X > 0, $"heading {heading} turns counter-clockwise on the map");
        }
    }

    /// <summary>
    ///     The grid's cells are the game's own (column, row): its origin is the level's east edge and its columns are
    ///     inverted, so every voxel's center lies in the cell of the same numbers, that cell covers the voxel's
    ///     rectangle, and labels draw at the default threshold.
    /// </summary>
    /// <remarks>Control: an upright grid at the west edge numbers voxel (0, 0) as cell (2, 0).</remarks>
    [Fact]
    public void Grid_CellsAreTheGamesColumnsAndRows()
    {
        var grid = ArenaWorldFrame.Grid(Width);

        Assert.True(grid.InvertColumns);
        Assert.Equal(0d, grid.LabelMinimumScale);
        for (var row = 0; row < Depth; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                Assert.True(grid.TryGetCell(ArenaWorldFrame.VoxelCenter(Width, column, row), out var cell));
                Assert.Equal(new MapGridCell(column, row), cell);
                Assert.Equal(ArenaWorldFrame.VoxelBounds(Width, column, row), grid.GetCellBounds(cell));
            }
        }

        var upright = new MapGrid(new MapPoint(0, 0), ArenaWorldFrame.UnitsPerVoxel, ArenaWorldFrame.UnitsPerVoxel);
        Assert.True(upright.TryGetCell(ArenaWorldFrame.VoxelCenter(Width, 0, 0), out var uprightCell));
        Assert.Equal(new MapGridCell(Width - 1, 0), uprightCell);
    }

    /// <summary>
    ///     A document position finds its voxel, column 0 at the east (high X) edge; positions off the level do not.
    /// </summary>
    [Fact]
    public void TryGetVoxel_FindsTheVoxelUnderAPosition()
    {
        Assert.True(ArenaWorldFrame.TryGetVoxel(Width, Depth, 300, 10, out var column, out var row));
        Assert.Equal((0, 0), (column, row));
        Assert.True(ArenaWorldFrame.TryGetVoxel(Width, Depth, 10, 250, out column, out row));
        Assert.Equal((2, 1), (column, row));
        Assert.False(ArenaWorldFrame.TryGetVoxel(Width, Depth, 384, 10, out _, out _));
        Assert.False(ArenaWorldFrame.TryGetVoxel(Width, Depth, -1, 10, out _, out _));
        Assert.False(ArenaWorldFrame.TryGetVoxel(Width, Depth, 10, 256, out _, out _));
    }

    /// <summary>A pixel's red byte: the texel's index through the fixture palette.</summary>
    private static byte Red(DecodedImage image, int x, int y)
    {
        return image.Pixels.Span[(y * image.Width + x) * 4];
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-6f, $"expected {expected}, got {actual}");
    }

    /// <summary>A content provider that resolves nothing; the frame tests never load geometry.</summary>
    private sealed class NullContent : IWorldSceneContentProvider
    {
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
