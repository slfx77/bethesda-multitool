using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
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

    /// <summary>
    ///     North up, east right: the MAP1 raster's top-right pixel is the wall (column 0 is the east edge, row 0 the north
    ///     edge) and its bottom-left pixel the door; the door's marker sits at the door voxel's center, map (64, 192), which
    ///     the shared coordinate space maps to the world point (64, 0, 192), the scene readers' center of that voxel.
    ///     Mirrored columns put the wall top-left and the door at map x 320; reversed rows put the wall bottom-right and the
    ///     door at map y 64; a transposition puts the door at (192, 64).
    /// </summary>
    [Fact]
    public void MapRasterAndMarkers_ShowNorthUpAndEastRight_InTheSceneFrame()
    {
        var planes = ArenaWorldTestData.Planes(Width, Depth);
        ArenaWorldTestData.Set(planes.Map1, Width, 0, 0, WallWord);
        ArenaWorldTestData.Set(planes.Map1, Width, 2, 1, DoorWord);
        var level = ArenaWorldTestData.Level(planes, ArenaMapKind.City);

        var map = ArenaWorldMapBuilder.Build(level, new object(), 0).Document;

        var raster = Assert.Single(map.Layers.Single(static layer => layer.Id == ArenaWorldMapBuilder.WallsLayerId)
            .Rasters);
        Assert.Equal(new MapRectangle(0, 0, 384, 256), raster.Bounds);
        Assert.Equal(Width, raster.Image.Width);
        Assert.Equal(Depth, raster.Image.Height);
        Assert.Equal(VoxelLayerRasterizer.ColorFor(WallWord), Pixel(raster.Image, 2, 0));
        Assert.Equal(VoxelLayerRasterizer.ColorFor(DoorWord), Pixel(raster.Image, 0, 1));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(raster.Image, 0, 0));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(raster.Image, 2, 1));

        var door = Assert.Single(map.Layers.SelectMany(static layer => layer.Markers),
            static marker => marker.CategoryIndex == ArenaWorldLegend.Door);
        Assert.Equal(new MapPoint(64, 192), door.Position);
        Assert.True(map.Coordinates.TryToWorld(door.Position, out var world));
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

    private static (byte R, byte G, byte B) Pixel(DecodedImage image, int x, int y)
    {
        var offset = (y * image.Width + x) * 4;
        var pixels = image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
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
