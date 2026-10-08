using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Walk collision from the voxel planes (<see cref="ArenaVoxelCollision" />) over a 4 x 3 city level with a known
///     wall, floor and ceiling. Heights are the assembler's, pinned here from their sources: the default wall height 100
///     (no <c>*CEILING</c>), the retail city platform tables (height index 2 = 32, thickness index 3 = 24, A.EXE's
///     BoxArrays), a one-storey MAP2 arch from 100 to 200, and a wet chasm at -83 + -50 = -133 in a city.
/// </summary>
/// <remarks>
///     Voxel centers (column c, row r): X = 128 (4 - c - 1/2), so column 0 is X 448 and column 3 is X 64; Z = 128 (r + 1/2).
///     The layout: a wall at (0, 0); a platform from 32 to 56 at (1, 0) (MAP1 0x1A01); a platform from 0 to 24 at (2, 0)
///     (0x1801); a MAP2 arch at (2, 1); a wet chasm at (3, 2).
/// </remarks>
public sealed class ArenaVoxelCollisionTests
{
    private static readonly Vector3 Up = Vector3.UnitY;

    /// <summary>
    ///     The ground is the highest floor or solid top at or below the eye: a wall's top when above it, a platform's top
    ///     when the eye is above that, the floor under a platform still overhead, the chasm's surface in a chasm, nothing off
    ///     the level.
    /// </summary>
    [Fact]
    public void SampleGround_FindsTheHighestSurfaceBelowTheEye()
    {
        var collision = Collision(ArenaMapKind.City);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(100f, collision.SampleGround(new Vector3(448, 150, 64), Up, token));
        Assert.Equal(56f, collision.SampleGround(new Vector3(320, 60, 64), Up, token));
        Assert.Equal(0f, collision.SampleGround(new Vector3(320, 40, 64), Up, token));
        Assert.Equal(24f, collision.SampleGround(new Vector3(192, 60, 64), Up, token));
        Assert.Equal(0f, collision.SampleGround(new Vector3(192, 60, 192), Up, token));
        Assert.Equal(-133f, collision.SampleGround(new Vector3(64, 60, 320), Up, token));
        Assert.Null(collision.SampleGround(new Vector3(-10, 60, 64), Up, token));
        Assert.Null(collision.SampleGround(new Vector3(448, 60, 400), Up, token));
    }

    /// <summary>
    ///     The ceiling is the lowest solid bottom above the eye: the MAP2 arch at the wall height, a platform's underside;
    ///     an open city voxel has none. An interior without MAP2 builds a ceiling at the wall height over every voxel that is
    ///     not a wall; the same voxel in a city has none.
    /// </summary>
    [Fact]
    public void SampleCeiling_FindsTheLowestSurfaceAboveTheEye()
    {
        var city = Collision(ArenaMapKind.City);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(100f, city.SampleCeiling(new Vector3(192, 60, 192), Up, token));
        Assert.Equal(32f, city.SampleCeiling(new Vector3(320, 20, 64), Up, token));
        Assert.Null(city.SampleCeiling(new Vector3(448, 60, 192), Up, token));

        var planes = ArenaWorldTestData.Planes(2, 1);
        ArenaWorldTestData.Set(planes.Map1, 2, 0, 0, 0x0101);
        var interior = new ArenaVoxelCollision(planes, ArenaMapKind.Interior, ArenaSceneInf.EmptyTextures());
        var open = new Vector3(64, 60, 64);
        Assert.Equal(100f, interior.SampleCeiling(open, Up, token));
        var outdoors = new ArenaVoxelCollision(planes, ArenaMapKind.City, ArenaSceneInf.EmptyTextures());
        Assert.Null(outdoors.SampleCeiling(open, Up, token));
    }

    /// <summary>
    ///     A move into the wall at column 0, row 0 (X 384 to 512, Z 0 to 128) is refused; the same move with a free X
    ///     component slides along X. With the columns mirrored the wall would sit at X 0 to 128 and the move would pass.
    /// </summary>
    [Fact]
    public void ResolveHorizontal_StopsAtTheWallAndSlides()
    {
        var collision = Collision(ArenaMapKind.City);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(Vector3.Zero, collision.ResolveHorizontal(new Vector3(448, 60, 192), new Vector3(0, 0, -128), Up,
            token));
        Assert.Equal(new Vector3(128, 0, 0), collision.ResolveHorizontal(new Vector3(320, 60, 192),
            new Vector3(128, 0, -128), Up, token));
        Assert.Equal(new Vector3(-128, 0, 0), collision.ResolveHorizontal(new Vector3(448, 60, 192),
            new Vector3(-128, 0, 0), Up, token));
    }

    /// <summary>
    ///     A platform whose top is above the feet plus the step height (56 &gt; 0 + 32) blocks the walker; one whose top is
    ///     below it (24) is stepped onto; walking along a wall's top is free; leaving the level is refused.
    /// </summary>
    [Fact]
    public void ResolveHorizontal_StepsOntoLowPlatformsOnly_AndKeepsTheWalkerOnTheLevel()
    {
        var collision = Collision(ArenaMapKind.City);
        var token = TestContext.Current.CancellationToken;
        var north = new Vector3(0, 0, -128);

        Assert.Equal(Vector3.Zero, collision.ResolveHorizontal(new Vector3(320, 60, 192), north, Up, token));
        Assert.Equal(north, collision.ResolveHorizontal(new Vector3(192, 60, 192), north, Up, token));
        Assert.Equal(new Vector3(-128, 0, 0),
            collision.ResolveHorizontal(new Vector3(448, 160, 64), new Vector3(-128, 0, 0), Up, token));
        Assert.Equal(Vector3.Zero,
            collision.ResolveHorizontal(new Vector3(448, 60, 192), new Vector3(128, 0, 0), Up, token));
    }

    /// <summary>
    ///     The bounds run from the chasm's surface to the arch's top over the whole level, and the provider admits walking
    ///     with ceiling and wall support; the eye height is A.EXE's 60.
    /// </summary>
    [Fact]
    public void Bounds_AndCapabilities()
    {
        var collision = Collision(ArenaMapKind.City);

        Assert.Equal(new Vector3(0, -133, 0), collision.Bounds.Minimum);
        Assert.Equal(new Vector3(512, 200, 384), collision.Bounds.Maximum);
        Assert.Equal(100f, collision.WallHeight);
        Assert.Equal(60f, collision.EyeHeight);
        Assert.True(collision.CanSampleGround);
        Assert.True(collision.CanSampleCeiling);
        Assert.True(collision.CanResolveHorizontal);
        Assert.True(collision.IsOpen(0, 1));
        Assert.False(collision.IsOpen(0, 0));
        Assert.False(collision.IsOpen(1, 0));
        Assert.True(collision.IsOpen(2, 0));
        Assert.False(collision.IsOpen(3, 2));
    }

    private static ArenaVoxelCollision Collision(ArenaMapKind kind)
    {
        const int width = 4;
        var planes = ArenaWorldTestData.Planes(width, 3);
        ArenaWorldTestData.Set(planes.Map1, width, 0, 0, 0x0101);
        ArenaWorldTestData.Set(planes.Map1, width, 1, 0, 0x1A01);
        ArenaWorldTestData.Set(planes.Map1, width, 2, 0, 0x1801);
        ArenaWorldTestData.Set(planes.Map2, width, 2, 1, 0x0001);
        ArenaWorldTestData.Set(planes.Floor, width, 3, 2, 0x0D00);
        return new ArenaVoxelCollision(planes, kind, ArenaSceneInf.EmptyTextures());
    }
}
