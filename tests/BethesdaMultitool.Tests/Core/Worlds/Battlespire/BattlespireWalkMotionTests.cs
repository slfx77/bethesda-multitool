using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Pins GAME.EXE's walk as a Battlespire scene document carries it (docs/formats/battlespire-game-exe-walk-20261010.md
///     sections 2 to 4), every expected value the read figure in world units times 256 (the scene documents' native units),
///     and the eye-height agreement Shared's <c>WorldSceneDocument</c> enforces between the options and the body.
/// </summary>
public sealed class BattlespireWalkMotionTests
{
    /// <summary>
    ///     The options: unit scale 256; eye 72 ([0xDA610]) = 18,432; run 212 a second at Speed 50 = 54,272, the walk bit's
    ///     half as the slow modifier; jump 170 = 43,520; gravity 392 = 100,352; the 25-unit snap as the fall threshold, 6,400;
    ///     18 above the eye to a ceiling (90 above the feet), 4,608; dt capped at 142 ms; instant steps; +Y up.
    /// </summary>
    [Fact]
    public void Options_AreGameExesInNativeUnits()
    {
        var options = BattlespireWalkMotion.Options;

        Assert.Equal(256f, options.UnitScale);
        Assert.Equal(Vector3.UnitY, options.WorldUp);
        Assert.Equal(18_432f, options.EyeHeight);
        Assert.Equal(54_272f, options.WalkSpeed);
        Assert.Equal(0.5f, options.SlowMultiplier);
        Assert.Equal(43_520f, options.JumpSpeed);
        Assert.Equal(100_352f, options.Gravity);
        Assert.Equal(6_400f, options.FallThreshold);
        Assert.Equal(4_608f, options.CeilingHeadroom);
        Assert.Equal(0.142f, options.MaximumDeltaSeconds);
        Assert.Equal(1_000_000f, options.StepSmoothingRate);
    }

    /// <summary>
    ///     The body: the eye 72 above the feet; a step of 29 (risers under 30 climb, 30 never; 27 would refuse the 28 and 29
    ///     risers the game climbs on most 10 and 14-unit moves) = 7,424; the largest sphere's radius 16 = 4,096; 18 above the
    ///     eye = 4,608; a 0.25 retreat (a wall stops GAME.EXE's feet 16.25 to 16.5 short) = 64.
    /// </summary>
    [Fact]
    public void Body_IsGameExesInNativeUnits()
    {
        var body = BattlespireWalkMotion.Body;

        Assert.Equal(18_432f, body.EyeHeight);
        Assert.Equal(7_424f, body.MaximumStepHeight);
        Assert.Equal(4_096f, body.Radius);
        Assert.Equal(4_608f, body.HeadClearance);
        Assert.Equal(64f, body.ContactOffset);
        Assert.InRange(body.Radius + body.ContactOffset, 16.25f * 256, 16.5f * 256);
        Assert.True(body.MaximumStepHeight < 30 * 256 && body.MaximumStepHeight >= 29 * 256);
    }

    /// <summary>
    ///     A document carrying both resolves the walk to the body itself; the body alone, beside the options a view derives
    ///     at the reader's units (a 112-unit World-tab eye, about 26,218 native units), is refused, and so is setting a body
    ///     whose eye differs from the options', in either order: the agreement Shared enforces.
    /// </summary>
    [Fact]
    public void Document_EnforcesTheEyeHeightAgreement()
    {
        var document = new WorldSceneDocument(Frame(), Vector3.UnitY, Bs6SceneUnits.Units, Box())
        {
            MotionOptions = BattlespireWalkMotion.Options,
            WalkBody = BattlespireWalkMotion.Body
        };
        var bodyOnly = new WorldSceneDocument(Frame(), Vector3.UnitY, Bs6SceneUnits.Units, Box())
        {
            WalkBody = BattlespireWalkMotion.Body
        };
        var stranger = new SceneWalkBody(26_218f, 7_424f, 4_096f, 4_608f, 64f);

        Assert.Same(BattlespireWalkMotion.Body, document.ResolveWalkBody(document.MotionOptions));
        Assert.Throws<ArgumentException>(() =>
            bodyOnly.ResolveWalkBody(WorldSceneCameraPlan.CreateMotionOptions(bodyOnly, Vector3.UnitY)));
        Assert.Throws<ArgumentException>(() => new WorldSceneDocument(Frame(), Vector3.UnitY, Bs6SceneUnits.Units, Box())
        {
            MotionOptions = BattlespireWalkMotion.Options,
            WalkBody = stranger
        });
        Assert.Throws<ArgumentException>(() => new WorldSceneDocument(Frame(), Vector3.UnitY, Bs6SceneUnits.Units, Box())
        {
            WalkBody = stranger,
            MotionOptions = BattlespireWalkMotion.Options
        });
    }

    private static MapCoordinateSpace Frame()
    {
        return BattlespireWorldFrame.Coordinates("battlespire/level/TEST");
    }

    private static Bounds3 Box()
    {
        return new Bounds3(new Vector3(-1_000_000), new Vector3(1_000_000));
    }
}
