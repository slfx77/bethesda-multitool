using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The wilderness's ground collision (<see cref="DaggerfallTerrainCollision" />): FALL.EXE's height query at the engine
///     position of a document point, in document units, over the drawn extent (map cells 0 to 254).
/// </summary>
public sealed class DaggerfallTerrainCollisionTests
{
    /// <summary>
    ///     ⚑ The ground at a document point (x, z) is 256 x Height(floor(X0 + x / 256), floor(Ztop0 - z / 256)): with the
    ///     block origin (0, Ztop) a vertex of index 44 stands at 256 x 680 = 174,080, and inside the hand quad (20, 30, 25,
    ///     40) at (fx, fz) = (100, 200) at 256 x 436 = 111,616 (FALL.EXE's integer plane, the query test's value). A point
    ///     off the drawn extent has no ground, and a step leaving it slides along the edge or stops. ⚠ Near miss: the plane
    ///     without the 0x80 rounding and the truncating divisions gives a fractional height.
    /// </summary>
    [Fact]
    public void GroundIsTheEngineHeight()
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        maps.Memory.AsSpan(DaggerfallTerrainMaps.Heights, DaggerfallTerrainMaps.MapLength).Fill(44);
        (maps.Memory[0], maps.Memory[1], maps.Memory[0x100], maps.Memory[0x101]) = (20, 30, 25, 40);
        var collision = new DaggerfallTerrainCollision(maps, 0, DaggerfallTerrainTables.Ztop);
        var token = TestContext.Current.CancellationToken;

        Assert.True(collision.CanSampleGround && collision.CanResolveHorizontal);
        Assert.False(collision.CanSampleCeiling);
        Assert.Equal(111_616f, collision.Ground(100 * 256f, 200 * 256f));
        Assert.Equal(256f * 680, collision.Ground(65_536f * 10, 65_536f * 10));
        Assert.Equal(256f * 680, collision.SampleGround(new Vector3(65_536f * 10, 0, 65_536f * 10), Vector3.UnitY, token));
        Assert.Null(collision.Ground(-1f, 100f));
        Assert.Null(collision.Ground(65_536f * 255, 100f));
        Assert.Null(collision.Ground(float.NaN, 100f));
        Assert.Null(collision.SampleCeiling(Vector3.Zero, Vector3.UnitY, token));

        var edge = new Vector3(65_536f * 255 - 100, 0, 65_536f * 100);
        Assert.Equal(new Vector3(0, 0, 50), collision.ResolveHorizontal(edge, new Vector3(500, 0, 50), Vector3.UnitY, token));
        Assert.Equal(Vector3.Zero, collision.ResolveHorizontal(edge, new Vector3(500, 0, 0), Vector3.UnitY, token));
        Assert.Equal(new Vector3(10, 0, 10), collision.ResolveHorizontal(edge, new Vector3(10, 0, 10), Vector3.UnitY, token));
    }
}
