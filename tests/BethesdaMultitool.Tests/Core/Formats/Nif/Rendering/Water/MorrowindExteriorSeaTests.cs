using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Pins <see cref="MorrowindExteriorSea" />: Morrowind's exterior sea in the 3D view is one plane at -1 on the tile
///     lattice of 0x51e240, anchored at the camera's cell as 0x51ba20 anchors it at the player's, covering the draw
///     distance plus one tile (the game covers its 3 x 3 cells; the rest is the allowed draw-distance increase), with
///     the texture register the pixel shader reads (map-3.md section 4).
/// </summary>
public sealed class MorrowindExteriorSeaTests
{
    private const float Sea = -1f;

    // The shipped ini (SurfaceTileCount=10, TileTextureDivisor=4.75 read as 4) with water00's 128 texels.
    private static readonly MorrowindSeaLattice Shipped = MorrowindSeaLattice.TryCreate(10, 4, 128)!;

    [Fact]
    public void TheSeaCoversTheDrawDistancePlusATileOnTheCamerasLattice()
    {
        // A camera off Seyda Neen, in cell (-3, -10). Near misses: per-CELL quads that stop where the CELL records stop,
        // and rectangles aligned to world (0, 0) rather than to the anchor's lattice origin.
        var sea = new MorrowindExteriorSea(Shipped, Sea);
        var camera = new Vector3(-17000f, -80000f, 500f);
        const float drawRadius = 32768f;
        var visible = new List<WorldWaterCell>();

        var added = sea.AppendVisible(camera, drawRadius, visible);

        Assert.Equal(visible.Count, added);
        Assert.InRange(added, 1, 34 * 34);
        var origin = MorrowindSeaLattice.Origin(-3, -10);
        foreach (var water in visible)
        {
            Assert.Equal(Sea, water.Height);
            Assert.Equal(0f, water.FootprintSize % Shipped.TileSide);
            Assert.Equal(0f, (water.OriginXY.X - origin.X) % Shipped.TileSide);
            Assert.Equal(0f, (water.OriginXY.Y - origin.Y) % Shipped.TileSide);
        }

        var minX = visible.Min(static w => w.OriginXY.X);
        var minY = visible.Min(static w => w.OriginXY.Y);
        var maxX = visible.Max(static w => w.OriginXY.X + w.FootprintSize);
        var maxY = visible.Max(static w => w.OriginXY.Y + w.FootprintSize);
        var reach = drawRadius + Shipped.TileSide;
        Assert.True(minX <= camera.X - reach && maxX >= camera.X + reach);
        Assert.True(minY <= camera.Y - reach && maxY >= camera.Y + reach);
    }

    [Fact]
    public void TheRectanglesFollowTheCamerasCellNotTheCamera()
    {
        // Two cameras in cell (2, 5) get the same rectangles (the Water Node sits at the cell's centre, 0x51ba20);
        // one cell east re-anchors, so the lattice phase moves by 8192 mod 2456 = 824 units.
        var sea = new MorrowindExteriorSea(Shipped, Sea);
        var first = new List<WorldWaterCell>();
        var second = new List<WorldWaterCell>();
        var nextCell = new List<WorldWaterCell>();

        sea.AppendVisible(new Vector3(16400f, 41000f, 0f), 40000f, first);
        sea.AppendVisible(new Vector3(24500f, 49100f, 0f), 40000f, second);
        sea.AppendVisible(new Vector3(24600f, 41000f, 0f), 40000f, nextCell);

        Assert.Equal(first, second);
        var phase = ((nextCell[0].OriginXY.X - first[0].OriginXY.X) % Shipped.TileSide + Shipped.TileSide) %
                    Shipped.TileSide;
        Assert.Equal(824f, phase);
    }

    [Fact]
    public void ANearViewStillCoversTheGamesOwnThreeByThreeCells()
    {
        // The game's tiles span +-12288 about the anchor cell's centre (0x484120 passes 12288 to 0x51e240).
        var sea = new MorrowindExteriorSea(Shipped, Sea);
        var visible = new List<WorldWaterCell>();

        sea.AppendVisible(new Vector3(100f, 100f, 0f), 0f, visible);

        Assert.Equal(MorrowindSeaLattice.HalfExtent, sea.CoverageHalfSide(0f));
        Assert.True(visible.Min(static w => w.OriginXY.X) <= 4096f - 12288f);
        Assert.True(visible.Max(static w => w.OriginXY.X + w.FootprintSize) >= 4096f + 12288f);
        Assert.True(visible.Min(static w => w.OriginXY.Y) <= 4096f - 12288f);
        Assert.True(visible.Max(static w => w.OriginXY.Y + w.FootprintSize) >= 4096f + 12288f);
    }

    [Fact]
    public void AFarViewGroupsWholeTilesAndStaysBounded()
    {
        // The 3D view's maximum distance (800000): whole tiles grouped into at most 34 rectangles a side.
        var sea = new MorrowindExteriorSea(Shipped, Sea);
        var visible = new List<WorldWaterCell>();

        sea.AppendVisible(new Vector3(0f, 0f, 3000f), 800_000f, visible);

        Assert.InRange(visible.Count, 1, 34 * 34);
        Assert.All(visible, static w => Assert.Equal(0f, w.FootprintSize % Shipped.TileSide));
        Assert.True(visible[0].FootprintSize > Shipped.TileSide);
    }

    [Fact]
    public void NoCameraPositionAddsNothing()
    {
        var sea = new MorrowindExteriorSea(Shipped, Sea);
        var visible = new List<WorldWaterCell>();

        Assert.Equal(0, sea.AppendVisible(new Vector3(float.NaN, 0f, 0f), 1000f, visible));
        Assert.Empty(visible);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MorrowindExteriorSea(Shipped, float.NaN));
    }

    [Fact]
    public void TheShaderRegisterCarriesTheAnchorsOriginAndThe1228UnitPeriod()
    {
        // A live perspective view follows the camera's cell; a top-down view, an export or an interior keeps BMT's
        // fixed map anchor, cell (0, 0), so its pattern does not move while panning. Near miss: the old world-origin
        // UV over 819 units (MW-WAT-TILE).
        var camera = new Vector3(-17000f, -80000f, 0f);

        Assert.Equal(new Vector4(-32768f, -90112f, 1228f, 0f),
            MorrowindExteriorSea.ShaderLattice(Shipped, camera, followsCamera: true));
        Assert.Equal(new Vector4(-8192f, -8192f, 1228f, 0f),
            MorrowindExteriorSea.ShaderLattice(Shipped, camera, followsCamera: false));
        var defaults = MorrowindSeaLattice.TryCreate(MorrowindWaterIni.DefaultSurfaceTileCount,
            MorrowindWaterIni.DefaultTileTextureDivisor, 128)!;
        Assert.Equal(512f, MorrowindExteriorSea.ShaderLattice(defaults, camera, followsCamera: false).Z);
    }

    [Fact]
    public void ALatticeNeedsFrame00sWidthAndATile()
    {
        // Without frame 00's width the tile repeat (0x51e697) is unknown: no lattice and a stated reason, never a
        // guessed period. Near miss: drawing at an assumed 128 texels.
        var shipped = MorrowindWaterIni.ReadFromIniText("[Water]\nSurfaceTileCount=10\nTileTextureDivisor=4.75\n");

        Assert.Null(MorrowindExteriorSea.TryCreateLattice(shipped, null, out var noFrame));
        Assert.Contains("water00", noFrame, StringComparison.Ordinal);

        var tooMany = MorrowindWaterIni.ReadFromIniText("[Water]\nSurfaceTileCount=20000\n");
        Assert.Null(MorrowindExteriorSea.TryCreateLattice(tooMany, 128, out var noTile));
        Assert.Contains("SurfaceTileCount=20000", noTile, StringComparison.Ordinal);

        var lattice = MorrowindExteriorSea.TryCreateLattice(shipped, 128, out var none);
        Assert.Null(none);
        Assert.Equal(1228f, lattice!.TexturePeriod);
    }
}
