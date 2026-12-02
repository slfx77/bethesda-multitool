using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Pins <see cref="MorrowindSeaLattice" /> to Morrowind.exe's tile build (0x51e240): h = 12288 / N in integers,
///     tiles 2h wide from the lattice origin ((gx - 1) x 8192, (gy - 1) x 8192), r = max(1, h / (divisor x W)) repeats a
///     tile with UVs from each tile's south-west corner (map-3.md section 1).
/// </summary>
public sealed class MorrowindSeaLatticeTests
{
    [Fact]
    public void ShippedIni_GivesThe1228UnitPeriod()
    {
        // SurfaceTileCount=10, TileTextureDivisor=4.75 (read as 4), water00 128 wide.
        var settings = MorrowindWaterIni.ReadFromIniText("[Water]\nSurfaceTileCount=10\nTileTextureDivisor=4.75\n");
        var lattice = MorrowindSeaLattice.TryCreate(settings, 128);
        Assert.NotNull(lattice);
        Assert.Equal(1228, lattice.HalfTile);
        Assert.Equal(2456, lattice.TileSide);
        Assert.Equal(2, lattice.RepeatsPerTile);
        Assert.Equal(1228f, lattice.TexturePeriod);
    }

    [Fact]
    public void EngineDefaults_GiveThe512UnitPeriod()
    {
        var lattice = MorrowindSeaLattice.TryCreate(MorrowindWaterIni.DefaultSurfaceTileCount,
            MorrowindWaterIni.DefaultTileTextureDivisor, 128);
        Assert.NotNull(lattice);
        Assert.Equal(1536, lattice.HalfTile);
        Assert.Equal(3072, lattice.TileSide);
        Assert.Equal(6, lattice.RepeatsPerTile);
        Assert.Equal(512f, lattice.TexturePeriod);
    }

    [Fact]
    public void RepeatsNeverDropBelowOne_AndNoTileMeansNoLattice()
    {
        // h 1228 over 1 x 2048 texels is 0 repeats, raised to 1.
        Assert.Equal(1, MorrowindSeaLattice.TryCreate(10, 1, 2048)!.RepeatsPerTile);
        Assert.Null(MorrowindSeaLattice.TryCreate(0, 4, 128));
        Assert.Null(MorrowindSeaLattice.TryCreate(20000, 4, 128));
        Assert.Null(MorrowindSeaLattice.TryCreate(10, 4, 0));
    }

    [Fact]
    public void Anchor_IsThePlayersRoundedCell_AndTheOriginItsSouthWestNeighboursCorner()
    {
        Assert.Equal((-2, 0), MorrowindSeaLattice.AnchorCellOf(new Vector2(-12000.4f, 5000f)));
        Assert.Equal((1, 0), MorrowindSeaLattice.AnchorCellOf(new Vector2(8191.6f, 8191.4f)));
        Assert.Equal(new Vector2(-8192f, -8192f),
            MorrowindSeaLattice.Origin(MorrowindSeaLattice.MapAnchorCellX, MorrowindSeaLattice.MapAnchorCellY));
        Assert.Equal(new Vector2(-24576f, -90112f), MorrowindSeaLattice.Origin(-2, -10));
    }

    [Fact]
    public void Uv_RunsEastAndNorthFromEachTilesSouthWestCorner()
    {
        var lattice = MorrowindSeaLattice.TryCreate(10, 4, 128)!;
        var origin = MorrowindSeaLattice.Origin(0, 0);

        Assert.Equal(Vector2.Zero, lattice.Uv(origin, 0, 0));
        var inFirstTile = lattice.Uv(origin + new Vector2(614f, 1842f), 0, 0);
        Assert.Equal(0.5f, inFirstTile.X, 1e-5f);
        Assert.Equal(1.5f, inFirstTile.Y, 1e-5f);

        // The next tile east starts again at 0; a point west of the origin sits near the end of tile -1.
        Assert.Equal(100f / 2456f * 2f, lattice.Uv(origin + new Vector2(2556f, 0f), 0, 0).X, 1e-5f);
        Assert.Equal(2356f / 2456f * 2f, lattice.Uv(origin - new Vector2(100f, 0f), 0, 0).X, 1e-5f);

        // Moving the anchor one cell moves the pattern by 8192 mod 1228 = 824 units (u x period is the offset
        // from the tile's corner; its remainder by the period is the texture phase).
        var here = lattice.Uv(new Vector2(1000f, 0f), 0, 0).X * lattice.TexturePeriod % 1228f;
        var nextCell = lattice.Uv(new Vector2(1000f, 0f), 1, 0).X * lattice.TexturePeriod % 1228f;
        Assert.Equal(824f, (here - nextCell + 1228f) % 1228f, 0.01f);
    }

    [Fact]
    public void TilesCovering_ListsLatticeAlignedRectangles()
    {
        var lattice = MorrowindSeaLattice.TryCreate(10, 4, 128)!;
        var origin = MorrowindSeaLattice.Origin(0, 0);
        var center = origin + new Vector2(1228f, 1228f);

        var one = lattice.TilesCovering(center, 1000f, 0, 0);
        Assert.Equal(new MorrowindSeaTile(0, 0, origin.X, origin.Y, origin.X + 2456f, origin.Y + 2456f),
            Assert.Single(one));

        var nine = lattice.TilesCovering(center, 1300f, 0, 0);
        Assert.Equal(9, nine.Count);
        Assert.Equal(new MorrowindSeaTile(-1, -1, origin.X - 2456f, origin.Y - 2456f, origin.X, origin.Y), nine[0]);

        // Two tiles a side, aligned to even tile indices: tiles -2..1 in two groups each way.
        var grouped = lattice.TilesCovering(center, 1300f, 0, 0, 2);
        Assert.Equal(4, grouped.Count);
        Assert.Equal(new MorrowindSeaTile(-2, -2, origin.X - 4912f, origin.Y - 4912f, origin.X, origin.Y),
            grouped[0]);
    }
}
