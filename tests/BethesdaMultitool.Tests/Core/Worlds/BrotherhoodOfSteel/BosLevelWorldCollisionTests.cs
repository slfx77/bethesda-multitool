using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Brotherhood of Steel walk collision (<see cref="BosLevelWorldCollision" />): the floor search as the ground, the
///     swept circle with its slide and the floor-rise stop as the walls, on the synthetic bands
///     (<see cref="BosGroundBandFixture" />) and the S7 ground fixture. The walker's eye stands 49.5 above its feet.
/// </summary>
public sealed class BosLevelWorldCollisionTests
{
    private static readonly Vector3 Up = Vector3.UnitZ;

    /// <summary>
    ///     ⚑ The ground at (106, 41) of the S7 fixture is the floor search's 25 (record 1's corner, within 22.68 though its
    ///     rectangle does not hold the column) whatever the eye's height: far above, between the heights and below them.
    ///     ⛔ Control: the point query, which the staged adapter once stood on, answers record 0's 13 there.
    /// </summary>
    [Fact]
    public void SampleGround_IsTheFloorSearch_WhateverTheEyeHeight()
    {
        var world = BosLevelSceneGroundFixture.ParsedWorld();
        var collision = new BosLevelWorldCollision(world);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(25f, collision.SampleGround(new Vector3(106, 41, 5_000), Up, token));
        Assert.Equal(25f, collision.SampleGround(new Vector3(106, 41, 15), Up, token));
        Assert.Equal(25f, collision.SampleGround(new Vector3(106, 41, -100), Up, token));
        Assert.Equal(25f, BosLevelWorldCollision.Ground(world, 106, 41));
        Assert.Null(collision.SampleGround(new Vector3(10, 20, 0), Up, token));
        Assert.Null(collision.SampleGround(new Vector3(float.NaN, 41, 0), Up, token));

        // ⛔ The point query at the same column.
        Assert.Equal(13, BosGroundQuery.Highest(world, 106, 41));
    }

    /// <summary>
    ///     ⚑ Walking +60 from the origin (feet 0): over a rise of 11 the whole move is allowed; a rise of 12 stops the body at
    ///     its contact, 40 - 22.68, set back the contact offset, x 17.22; an obstruction band at 0 the same. The answer is
    ///     horizontal and never longer than the request.
    /// </summary>
    [Fact]
    public void ResolveHorizontal_PassesARiseOfEleven_StopsAtTwelveAndAtAnObstruction()
    {
        var token = TestContext.Current.CancellationToken;
        var eye = new Vector3(0, 0, BosLevelWorldWalkMotion.EyeHeight);
        var move = new Vector3(60, 0, 0);

        var eleven = new BosLevelWorldCollision(BosGroundBandFixture.Band(11)).ResolveHorizontal(eye, move, Up, token);
        var twelve = new BosLevelWorldCollision(BosGroundBandFixture.Band(12)).ResolveHorizontal(eye, move, Up, token);
        var wall = new BosLevelWorldCollision(BosGroundBandFixture.Band(0, BosGroundQuery.ObstructionBit))
            .ResolveHorizontal(eye, move, Up, token);

        Assert.Equal(move, eleven);
        var stop = BosGroundBandFixture.BandX - BosLevelWorldWalkMotion.Radius - BosLevelWorldCollision.ContactOffset;
        Assert.Equal(stop, twelve.X, 1e-4f);
        Assert.Equal(0f, twelve.Y);
        Assert.Equal(0f, twelve.Z);
        Assert.Equal(stop, wall.X, 1e-4f);
    }

    /// <summary>
    ///     ⚑ A move into an obstruction at an angle slides along it: +30, +30 from the origin first touches the band's corner
    ///     at row 4 (y 16), then the rest of the move, its part into the wall removed, carries the body on along the wall to
    ///     (17.25, 18.84), never nearer the band than its radius. ⛔ Control: with no band in the way the whole move is
    ///     allowed.
    /// </summary>
    [Fact]
    public void ResolveHorizontal_SlidesAlongAnObstruction()
    {
        var token = TestContext.Current.CancellationToken;
        var eye = new Vector3(0, 0, BosLevelWorldWalkMotion.EyeHeight);
        var move = new Vector3(30, 30, 0);
        var world = BosGroundBandFixture.Band(0, BosGroundQuery.ObstructionBit);

        var slid = new BosLevelWorldCollision(world).ResolveHorizontal(eye, move, Up, token);
        var contact = BosGroundSweep.Sweep(world, BosLevelWorldWalkMotion.Radius, Vector3.Zero, move);

        Assert.NotNull(contact);
        Assert.Equal(BosGroundBandFixture.BandColumn, contact.Value.Column);
        Assert.Equal(4, contact.Value.Row);
        Assert.Equal(17.2498f, slid.X, 1e-3f);
        Assert.Equal(18.8357f, slid.Y, 1e-3f);
        Assert.True(slid.X < BosGroundBandFixture.BandX - BosLevelWorldWalkMotion.Radius);
        Assert.True(slid.Y > 30 * contact.Value.Fraction, "the body slid past its first contact");
        Assert.True(slid.Length() <= move.Length());

        // ⛔ No band at the same move.
        Assert.Equal(move, new BosLevelWorldCollision(BosGroundBandFixture.Band(0)).ResolveHorizontal(eye, move, Up, token));
    }

    /// <summary>
    ///     ⚑ The floor-rise stop: feet at 0 beside one raised sample (its corner at (4, 0), within the radius of the start, so
    ///     the sweep sees no contact ahead), a move of +2 ends on a floor of 13, more than 12 above the feet, and is refused
    ///     whole. ⛔ Control: a raised sample of 12 is not more than 12 above, so the same move is allowed; the sweep alone
    ///     finds no contact in either world, so the stop is what refuses the 13.
    /// </summary>
    [Fact]
    public void ResolveHorizontal_RefusesAMoveOntoAFloorMoreThanTwelveAboveTheFeet()
    {
        var token = TestContext.Current.CancellationToken;
        var eye = new Vector3(0, 0, BosLevelWorldWalkMotion.EyeHeight);
        var move = new Vector3(2, 0, 0);

        var thirteen = BosGroundBandFixture.Raised(13);
        var twelve = BosGroundBandFixture.Raised(12);

        Assert.Equal(Vector3.Zero, new BosLevelWorldCollision(thirteen).ResolveHorizontal(eye, move, Up, token));
        Assert.Equal(move, new BosLevelWorldCollision(twelve).ResolveHorizontal(eye, move, Up, token));
        Assert.Equal(13, BosGroundFloorSearch.Floor(thirteen, 2, 0, BosLevelWorldWalkMotion.Radius));
        Assert.Null(BosGroundSweep.Sweep(thirteen, BosLevelWorldWalkMotion.Radius, Vector3.Zero, move));
        Assert.Null(BosGroundSweep.Sweep(twelve, BosLevelWorldWalkMotion.Radius, Vector3.Zero, move));
    }

    /// <summary>
    ///     The provider samples ground and resolves walls but has no ceiling (no movement routine of the engine tests one); a
    ///     zero request is answered with zero, and a canceled query is refused.
    /// </summary>
    [Fact]
    public void Provider_HasGroundAndWalls_NoCeiling()
    {
        var collision = new BosLevelWorldCollision(BosGroundBandFixture.Band(11));
        var token = TestContext.Current.CancellationToken;

        Assert.True(collision.CanSampleGround);
        Assert.True(collision.CanResolveHorizontal);
        Assert.False(collision.CanSampleCeiling);
        Assert.Null(collision.SampleCeiling(new Vector3(0, 0, 49.5f), Up, token));
        Assert.Equal(Vector3.Zero, collision.ResolveHorizontal(new Vector3(0, 0, 49.5f), Vector3.Zero, Up, token));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            collision.SampleGround(new Vector3(0, 0, 49.5f), Up, canceled.Token));
        Assert.Throws<OperationCanceledException>(() =>
            collision.ResolveHorizontal(new Vector3(0, 0, 49.5f), new Vector3(1, 0, 0), Up, canceled.Token));
    }
}
