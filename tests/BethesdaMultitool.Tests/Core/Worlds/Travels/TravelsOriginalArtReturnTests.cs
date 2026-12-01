using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The return from Original Art to the 3D view (<see cref="TravelsOriginalArtReturn" />, design d20 D26).
/// </summary>
public sealed class TravelsOriginalArtReturnTests
{
    private static readonly CameraNavigationState Recorded = new(new Vector3(1000, 90, -500),
        new Vector3(1000, 90, -600), Vector3.UnitY, CameraLens.Perspective(1, 1, 100_000),
        new CameraNavigationLimits(0.01, 100_000, 0.01f, 100_000));

    private static readonly TravelsWalkState Start = new(BethesdaGame.Stormhold, 2, 17, 34, 1);

    /// <summary>
    ///     Entered from 3D in map 2's scene in Fly and left in that scene at the place and facing the walk began at:
    ///     the exact recorded camera and Fly. After a step (17, 33), or a turn (17, 34 facing east): the walk's pose
    ///     (no camera) and Fly, not Walk; entered in Walk, Walk. With nothing recorded: the walk's pose and the mode
    ///     left alone. Controls that must fail: the old return switches to Walk after steps; a return that always
    ///     restored the camera gives it after the step.
    /// </summary>
    [Fact]
    public void Plan_RestoresTheCameraWithoutAStep_AndKeepsTheMode()
    {
        var entry = new TravelsOriginalArtEntry(Recorded, CameraMotionMode.Fly, 2, Start);

        var still = TravelsOriginalArtReturn.Plan(entry, Start, 2);
        Assert.Same(Recorded, still.Camera);
        Assert.Equal(CameraMotionMode.Fly, still.Mode);

        var stepped = TravelsOriginalArtReturn.Plan(entry, Start with { Y = 33 }, 2);
        Assert.Null(stepped.Camera);
        Assert.Equal(CameraMotionMode.Fly, stepped.Mode);

        var turned = TravelsOriginalArtReturn.Plan(entry, Start with { Facing = 2 }, 2);
        Assert.Null(turned.Camera);
        Assert.Equal(CameraMotionMode.Fly, turned.Mode);

        var walking = TravelsOriginalArtReturn.Plan(entry with { Mode = CameraMotionMode.Walk },
            Start with { Y = 33 }, 2);
        Assert.Equal(CameraMotionMode.Walk, walking.Mode);

        var unrecorded = TravelsOriginalArtReturn.Plan(null, Start with { Y = 33 }, 2);
        Assert.Null(unrecorded.Camera);
        Assert.Null(unrecorded.Mode);
    }

    /// <summary>
    ///     A walk back at its start in another scene than the one recorded (it crossed into map 3, whose entry the pane
    ///     opened, and came back): the walk's pose, not the recorded camera, which belongs to map 2's scene; the mode
    ///     kept. Control that must fail: a plan that compared only the walk's states restores the camera.
    /// </summary>
    [Fact]
    public void Plan_InAnotherScene_StandsAtTheWalk()
    {
        var entry = new TravelsOriginalArtEntry(Recorded, CameraMotionMode.Fly, 2, Start);

        var elsewhere = TravelsOriginalArtReturn.Plan(entry, Start, 3);
        Assert.Null(elsewhere.Camera);
        Assert.Equal(CameraMotionMode.Fly, elsewhere.Mode);
        Assert.Null(TravelsOriginalArtReturn.Plan(entry, Start, null).Camera);
    }

    /// <summary>
    ///     A walk that never began (no start recorded and no state now): it never moved, so the recorded camera and
    ///     mode come back. A start not recorded but a state now (the beginning was not seen): the walk's pose with the
    ///     recorded mode. A start recorded but no state now: the walk's pose. Controls that must fail: a plan that
    ///     restored only for two equal states gives no camera for the walk that never began; one that treated a missing
    ///     start as "unmoved" restores the camera beside a state.
    /// </summary>
    [Fact]
    public void Plan_WithoutAWalkState_RestoresOnlyAWalkThatNeverBegan()
    {
        var unstarted = new TravelsOriginalArtEntry(Recorded, CameraMotionMode.Orbit, 2, null);

        var never = TravelsOriginalArtReturn.Plan(unstarted, null, 2);
        Assert.Same(Recorded, never.Camera);
        Assert.Equal(CameraMotionMode.Orbit, never.Mode);

        var unseen = TravelsOriginalArtReturn.Plan(unstarted, Start, 2);
        Assert.Null(unseen.Camera);
        Assert.Equal(CameraMotionMode.Orbit, unseen.Mode);

        var started = new TravelsOriginalArtEntry(Recorded, CameraMotionMode.Orbit, 2, Start);
        Assert.Null(TravelsOriginalArtReturn.Plan(started, null, 2).Camera);
    }
}
