using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Brotherhood of Steel's walk driven headless through the Shared camera's own walk integrator
///     (<see cref="CameraMotion.Advance" />) with the package's options (<see cref="BosLevelWorldWalkMotion" />) over the
///     engine's collision (<see cref="BosLevelWorldCollision" />), 60 samples a second, as the game's design rate.
/// </summary>
/// <remarks>
///     The shipped chain's own walks (the walk verifier's out/walk_retail.txt: 30 frames at 60 Hz from six retail starts) are
///     NOT pinned: the Shared walk reaches full speed at once and stands exactly on the floor, where the game accelerates
///     over four updates under its 45-per-update clamp (0.75, 1.33, 2.08, 2.66, then 3 units a frame, 84.8 in 30 frames
///     against the Shared walk's 90) and hovers 0.2 to 0.4 above the floor, so neither the distance nor the end height can
///     agree by construction. What the two share, and what is pinned here, is where a walk stops and what it climbs.
/// </remarks>
public sealed class BosLevelWorldWalkTests
{
    private const float FrameSeconds = 1f / 60;

    /// <summary>
    ///     ⚑ Walking +x for 30 frames from the origin: a rise of 11 is climbed (the eye ends 11 + 49.5 above the band at
    ///     x 90, 3 a frame at 180 a second); a rise of 12 stops the walker at 17.22, its contact set back, the eye still 49.5,
    ///     as the shipped chain stops Nadia at a rise of 12 and climbs 11 (the verifier's walk_steps: 12 of 12 each).
    /// </summary>
    [Fact]
    public void Walk_ClimbsARiseOfEleven_AndStopsAtTwelve()
    {
        var token = TestContext.Current.CancellationToken;

        var eleven = Walk(BosGroundBandFixture.Band(11), 30, token);
        var twelve = Walk(BosGroundBandFixture.Band(12), 30, token);

        Assert.Equal(90f, eleven.X, 1e-3f);
        Assert.Equal(60.5f, eleven.Z);
        Assert.Equal(17.22f, twelve.X, 1e-3f);
        Assert.Equal(0f, twelve.Y);
        Assert.Equal(BosLevelWorldWalkMotion.EyeHeight, twelve.Z);
    }

    /// <summary>
    ///     ⚑ A jump from flat ground at 60 samples a second peaks 55.84 above the standing eye: the Shared walk integrates
    ///     velocity before position each sample, as the game does each frame, so 300 against 771.6528 gives the game's arc
    ///     (the shipped chain: 55.89, its hover included; 58.3 is the continuous limit). ⛔ Control: the Shared defaults (700
    ///     against 1,500) rise past 150.
    /// </summary>
    [Fact]
    public void Jump_FollowsTheGamesArc()
    {
        var token = TestContext.Current.CancellationToken;
        var collision = new BosLevelWorldCollision(BosGroundBandFixture.Band(0));

        var apex = JumpApex(BosLevelWorldWalkMotion.Options, collision, token);
        var shared = JumpApex(new CameraMotionOptions(Vector3.UnitZ, eyeHeight: BosLevelWorldWalkMotion.EyeHeight),
            collision, token);

        Assert.InRange(apex, 55.83f, 55.85f);
        Assert.True(shared > 150f, "the Shared default jump rises " + shared);
    }

    /// <summary>The eye after seating and <paramref name="samples" /> forward samples heading +x from (0, 0).</summary>
    private static Vector3 Walk(BosWorldFile world, int samples, CancellationToken token)
    {
        var collision = new BosLevelWorldCollision(world);
        var result = CameraMotion.Advance(Camera(new Vector3(0, 0, 100)),
            CameraMotion.Create(BosLevelWorldWalkMotion.Options, CameraMotionMode.Walk, collision), default, 0,
            collision, token);
        for (var sample = 0; sample < samples; sample++)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion, new CameraMotionInput(Vector3.UnitZ, default),
                FrameSeconds, collision, token);
        }

        return result.Camera.Pose.Position;
    }

    /// <summary>How far above the standing eye a held jump rises at 60 samples a second.</summary>
    private static float JumpApex(CameraMotionOptions options, BosLevelWorldCollision collision, CancellationToken token)
    {
        var result = CameraMotion.Advance(Camera(new Vector3(0, 0, 100)),
            CameraMotion.Create(options, CameraMotionMode.Walk, collision), default, 0, collision, token);
        var standing = result.Camera.Pose.Position.Z;
        var apex = standing;
        for (var sample = 0; sample < 600; sample++)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion, new CameraMotionInput(default, default, jump: true),
                FrameSeconds, collision, token);
            apex = Math.Max(apex, result.Camera.Pose.Position.Z);
            if (result.Motion.IsAirborne && result.Motion.VerticalVelocity <= 0)
            {
                break;
            }
        }

        return apex - standing;
    }

    /// <summary>A camera at an eye facing +x, +Z up.</summary>
    private static CameraNavigationState Camera(Vector3 eye)
    {
        return new CameraNavigationState(eye, eye + new Vector3(100, 0, 0), Vector3.UnitZ,
            CameraLens.Perspective(1, 1, 100_000), new CameraNavigationLimits(0.01, 100_000, 0.01f, 100_000));
    }
}
