using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The terrain walk collision samples RG.EXE's ground (RG-F2): the plane of (00, 01, 11) when frac(65,536 - z) &gt;
///     frac(x), else (00, 11, 10). Expected heights are worked by hand from the height table's entry 10 (160 world units),
///     and each sample is chosen where the rival surfaces disagree: the other diagonal and the bilinear patch.
/// </summary>
public sealed class RedguardTerrainCollisionTests
{
    private static readonly Vector3 Up = Vector3.UnitY;

    /// <summary>
    ///     Quad (10, 20), only corner (11, 21) at 160: at fx 0.75, fz 0.25 (world (2752, 60352)) the engine's triangle
    ///     (00, 11, 10) gives 160 x 0.25 = 40; the other diagonal 0 and bilinear 30. Quad (30, 40), only corner (31, 40) at
    ///     160: at fx 0.75, fz 0.25 (world (7872, 55232)) 160 x 0.75 - 160 x 0.25 = 80 (other diagonal 120, bilinear 90),
    ///     and at fx 0.25, fz 0.75 (world (7744, 55104)) triangle (00, 01, 11) gives 0 (other diagonal 40, bilinear 10). The
    ///     document ground is 256 times the world height, reported whether the eye is above or below it.
    /// </summary>
    [Fact]
    public void Ground_IsTheEnginesDiagonalPlane()
    {
        var wld = RedguardWldFile.Parse(RedguardWorldTestData.Terrain(), "TEST.WLD");
        var collision = new RedguardTerrainCollision(wld);

        Assert.Equal(40.0, RedguardTerrainCollision.WorldGround(wld, 2752, 60352));
        Assert.Equal(80.0, RedguardTerrainCollision.WorldGround(wld, 7872, 55232));
        Assert.Equal(0.0, RedguardTerrainCollision.WorldGround(wld, 7744, 55104));
        Assert.Equal(10_240f, collision.Ground(2752 * 256f, -60352 * 256f));
        Assert.Equal(20_480f, collision.SampleGround(new Vector3(7872 * 256f, 1e6f, -55232 * 256f), Up,
            TestContext.Current.CancellationToken));
        Assert.Equal(20_480f, collision.SampleGround(new Vector3(7872 * 256f, -1e6f, -55232 * 256f), Up,
            TestContext.Current.CancellationToken));
        Assert.True(collision.CanSampleGround);
        Assert.False(collision.CanSampleCeiling);
        Assert.Null(collision.SampleCeiling(Vector3.Zero, Up, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The ground exists over the 255 x 255 quads only: world x 65,280 and z 0 (row 255) and a negative x have none.
    /// </summary>
    [Fact]
    public void Ground_IsAbsentOffTheQuads()
    {
        var wld = RedguardWldFile.Parse(RedguardWorldTestData.Terrain(), "TEST.WLD");

        Assert.Null(RedguardTerrainCollision.WorldGround(wld, 65_280, 30_000));
        Assert.Null(RedguardTerrainCollision.WorldGround(wld, 300, 200));
        Assert.Null(RedguardTerrainCollision.WorldGround(wld, -1, 30_000));
        Assert.Null(RedguardTerrainCollision.WorldGround(wld, 300, 65_537));
        Assert.Equal(0.0, RedguardTerrainCollision.WorldGround(wld, 65_279, 30_000));
    }

    /// <summary>
    ///     A move that stays on the terrain passes; one that would leave it across +X slides along Z; one that leaves it both
    ///     ways is stopped.
    /// </summary>
    [Fact]
    public void ResolveHorizontal_KeepsTheWalkerOnTheTerrain()
    {
        var wld = RedguardWldFile.Parse(RedguardWorldTestData.Terrain(), "TEST.WLD");
        var collision = new RedguardTerrainCollision(wld);
        var token = TestContext.Current.CancellationToken;
        var edge = new Vector3(65_270 * 256f, 0, -30_000 * 256f);

        var inside = new Vector3(256, 0, 256);
        Assert.Equal(inside, collision.ResolveHorizontal(edge - new Vector3(1_000_000, 0, 0), inside, Up, token));
        Assert.Equal(new Vector3(0, 0, 512),
            collision.ResolveHorizontal(edge, new Vector3(5_000, 0, 512), Up, token));
        Assert.Equal(Vector3.Zero,
            collision.ResolveHorizontal(new Vector3(65_270 * 256f, 0, -300 * 256f), new Vector3(5_000, 0, 5_000 * 256),
                Up, token));
    }
}
