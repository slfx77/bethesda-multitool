using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosGroundFixture;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The start rules of a Brotherhood of Steel scene (<see cref="BosLevelWorldSceneBuilder.Start" />), each against the
///     rival rule that would choose differently on the same placements, the start pose, the walk metrics, the frame and the
///     screen background.
/// </summary>
public sealed class BosLevelWorldSceneTests
{
    /// <summary>
    ///     ⚑ The Player1 placement with a <c>default</c> property opens the scene (spec 14.4: the game's start with no previous
    ///     level), its feet where the engine's spawn re-snap puts them, the floor search at 22.68: placement 2 at (106, 41),
    ///     stored z 3, stands on 25 (record 1's corner, within the radius), the eye 49.5 above, facing its heading (angle
    ///     16384, a quarter turn: +y).
    ///     ⛔ Controls: the first Player1 (placement 0, at (10, 20)) is the FirstPlayer rule's start; the stored z (3) and the
    ///     point query's 13 (record 0's sample under the column) are other feet.
    /// </summary>
    [Fact]
    public void DefaultPlayer_OpensOnTheFloorSearch()
    {
        var world = BosLevelSceneGroundFixture.ParsedWorld();

        var start = BosLevelWorldSceneBuilder.Start(world, Placements(BosLevelWorldTestData.Placements));

        Assert.Equal(BosLevelWorldStartKind.DefaultPlayer, start.Kind);
        Assert.Equal(2, start.Placement);
        Assert.Equal(new Vector3(106, 41, 3), start.Position);
        Assert.Equal(25f, start.Feet);
        Assert.True(start.GroundAnswered);
        Assert.Equal((short)16384, start.Angle);
        var pose = BosLevelWorldSceneBuilder.StartPose(start, BosLevelWorldWalkMotion.EyeHeight);
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(106, 41, 74.5f), pose.Position);
        Assert.Equal(0f, pose.Forward.X, 1e-6f);
        Assert.Equal(1f, pose.Forward.Y, 1e-6f);
        Assert.Equal(0f, pose.Forward.Z);
        Assert.Contains("placement 2, the Player1 entry with a default property", start.Describe(),
            StringComparison.Ordinal);
        Assert.Contains("the engine's floor search at radius 22.68", start.Describe(), StringComparison.Ordinal);

        // ⛔ The rivals.
        Assert.NotEqual(new Vector3(10, 20, 30), start.Position);
        Assert.NotEqual(3f, start.Feet);
        Assert.Equal(13, BosGroundQuery.Highest(world, 106, 41));
    }

    /// <summary>
    ///     Without a <c>default</c> property the first Player1 opens the scene (Assumed): placement 0 at (10, 20), where the
    ///     floor search finds no walkable sample, so the feet stay at its stored z, 30 (Assumed; no retail default start). The
    ///     property must be the key <c>default</c>: a property merely containing the word does not count.
    /// </summary>
    [Fact]
    public void WithoutADefault_TheFirstPlayerOpens_AtItsStoredHeightWhereThereIsNoGround()
    {
        var world = BosLevelSceneGroundFixture.ParsedWorld();
        IReadOnlyList<Fixture.Placement> placements =
        [
            new("waypoint", 0, 206f, 55f, 16f, []),
            new("Player1", 1024, 10f, 20f, 30f, ["team=1", "nodefault=1"]),
            new("Player1", 0, 101f, 41f, 3f, ["from=OTHER_1"])
        ];

        var start = BosLevelWorldSceneBuilder.Start(world, Placements(placements));

        Assert.Equal(BosLevelWorldStartKind.FirstPlayer, start.Kind);
        Assert.Equal(1, start.Placement);
        Assert.Equal(30f, start.Feet);
        Assert.False(start.GroundAnswered);
        var pose = BosLevelWorldSceneBuilder.StartPose(start, BosLevelWorldWalkMotion.EyeHeight);
        Assert.NotNull(pose);
        Assert.Equal(79.5f, pose.Position.Z);
        Assert.Contains("the first Player1 entry (Assumed", start.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     With no Player1 the scene opens at the center of the world elements' extent on the floor search there (Assumed):
    ///     the S1 world's elements span (0, 0, 0) to (60, 30, 8), center (30, 15, 4), where one appended record's sample
    ///     corner stands 15 high, facing the compass North (+y). On the S4 world no record's rectangle comes within the radius
    ///     of the center (77.1, 162.2), so there is no start pose and the presenter frames the whole level.
    /// </summary>
    [Fact]
    public void WithoutAPlayer_TheCenterOpens_ElseAnOverview()
    {
        var centered = BosWorldFile.Parse(Append(BosWorldFixture.Build(BosPlatform.Ps2).Bytes,
                new Ground(0, 0, 1, 1, [new Patch(0, 0, 1, 1, [Sample(12)])],
                    [new BosGroundFixture.Record(28, 13, 32, 17, 0, 0, 28, 13, 3)], [[0]])).Section,
            BosPlatform.Ps2, "centered");

        var center = BosLevelWorldSceneBuilder.Start(centered, null);
        var overview = BosLevelWorldSceneBuilder.Start(BosLevelSceneGroundFixture.ParsedWorld(), null);

        Assert.Equal(BosLevelWorldStartKind.Center, center.Kind);
        Assert.Equal(-1, center.Placement);
        Assert.Equal(new Vector3(30, 15, 4), center.Position);
        Assert.Equal(15f, center.Feet);
        Assert.Null(center.Angle);
        Assert.Equal(Vector3.UnitY, center.Forward);
        Assert.Equal(new Vector3(30, 15, 64.5f),
            BosLevelWorldSceneBuilder.StartPose(center, BosLevelWorldWalkMotion.EyeHeight)?.Position);
        Assert.Equal(BosLevelWorldStartKind.Overview, overview.Kind);
        Assert.Null(BosLevelWorldSceneBuilder.StartPose(overview, BosLevelWorldWalkMotion.EyeHeight));
    }

    /// <summary>
    ///     The bounds hold every element box, every position placement and the start's eye, widened by the margin; a light
    ///     name's x, y, z (a color) is not a position and is left out.
    /// </summary>
    [Fact]
    public void Bounds_HoldTheElementsThePositionsAndTheEye()
    {
        var world = BosLevelSceneGroundFixture.ParsedWorld();
        var placements = Placements(BosLevelWorldTestData.Placements);
        var start = BosLevelWorldSceneBuilder.Start(world, placements);

        var bounds = BosLevelWorldSceneBuilder.Bounds(world, placements, start);

        var margin = BosLevelWorldSceneBuilder.BoundsMargin;
        Assert.Equal(new Vector3(-66 - margin, 4 - margin, 1 - margin), bounds.Minimum);
        Assert.Equal(new Vector3(220.2f + margin, 320.4f + margin, 74.5f + margin), bounds.Maximum);
    }

    /// <summary>
    ///     The walk is Nadia's, read from SLUS_205.39, in world units (the unit scale 1), +Z up: the eye 49.5 (0.75 x her
    ///     height 66), the radius 22.68 (bits 0x41B570A4), 180 a second at full stick, no boost, slow 0.5, gravity 771.6528
    ///     (bits 0x4440E9C7), a jump at 300; every drop a fall (threshold 0.01) and an instant step (rate 1,000,000); the
    ///     headroom above the eye, 16.5, unused. The Inspection lines carry the addresses and what is not reproduced.
    /// </summary>
    [Fact]
    public void Walk_IsNadiasInWorldUnits()
    {
        var options = BosLevelWorldWalkMotion.Options;

        Assert.Equal("Nadia", BosLevelWorldWalkMotion.Character);
        Assert.Equal(Vector3.UnitZ, options.WorldUp);
        Assert.Equal(1f, options.UnitScale);
        Assert.Equal(49.5f, options.EyeHeight);
        Assert.Equal(0.75f * BosLevelWorldWalkMotion.Height, options.EyeHeight);
        Assert.Equal(0x41B570A4, BitConverter.SingleToInt32Bits(BosLevelWorldWalkMotion.Radius));
        Assert.Equal(180f, options.WalkSpeed);
        Assert.Equal(1f, options.BoostMultiplier);
        Assert.Equal(0.5f, options.SlowMultiplier);
        Assert.Equal(0x4440E9C7, BitConverter.SingleToInt32Bits(options.Gravity));
        Assert.Equal(300f, options.JumpSpeed);
        Assert.Equal(0.01f, options.FallThreshold);
        Assert.Equal(1_000_000f, options.StepSmoothingRate);
        Assert.Equal(16.5f, options.CeilingHeadroom);
        Assert.Contains("0x0013E870", BosLevelWorldWalkMotion.Summary, StringComparison.Ordinal);
        Assert.Contains("0x0018229C", BosLevelWorldWalkMotion.Summary, StringComparison.Ordinal);
        Assert.Contains("45-per-update", BosLevelWorldWalkMotion.NotReproduced, StringComparison.Ordinal);
        Assert.Contains("bit-1 holes", BosLevelWorldWalkMotion.NotReproduced, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The frame: +Z up, the map's top +Y (the compass North), a map point (x, y) the document point (x, -y, 0); a heading
    ///     turns +x toward +y with the binary angle (16384 a quarter turn, -32768 a half).
    /// </summary>
    [Fact]
    public void Frame_IsTheStoredFrame()
    {
        var coordinates = BosLevelWorldFrame.Coordinates(BosLevelWorldTestData.LevelId);

        Assert.Equal(BosLevelWorldTestData.LevelId, coordinates.WorldId);
        Assert.True(coordinates.TryToWorld(new MapPoint(5, 7), out var world));
        Assert.Equal(new Vector3(5, -7, 0), world);
        Assert.Equal(new Vector3(1, 0, 0), BosLevelWorldFrame.Heading(0));
        var half = BosLevelWorldFrame.Heading(-32768);
        Assert.Equal(-1f, half.X, 1e-6f);
        Assert.Equal(0f, half.Y, 1e-6f);
    }

    /// <summary>
    ///     ⚑ The S4 fixture level's scene declares the consoles' frame clear as its screen background, the one
    ///     <see cref="BosLevelClearBackground" /> (black, no clock), which passes the clock check the presenter and the
    ///     capture run before they show it. ⛔ Near miss: no background (null), BMT's state before 2026-10-21, which leaves
    ///     the void past a level's edge in the presenter's linear 0.04 gray.
    /// </summary>
    [Fact]
    public async Task Scene_DeclaresTheFrameClearAsItsScreenBackground()
    {
        using var install = BosLevelWorldTestData.CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(BosLevelWorldTestData.LevelId, out var entry), BosLevelWorldTestData.LevelId);

        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        var background = scene.Document.ScreenBackground;
        Assert.NotNull(background);
        Assert.Same(BosLevelClearBackground.Instance, background);
        ScreenBackgroundClock.Validate(background);
    }

    /// <summary>A placement list built by the S4 writer and resolved against the S4 level file.</summary>
    private static BosPlacementList Placements(IReadOnlyList<Fixture.Placement> entries)
    {
        return BosPlacementList.Parse(Fixture.PlacementList(entries), BosDataFile.Parse(Fixture.DataFile(), "TST.DDF"),
            "placements");
    }
}
