using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The world scene of a Stormhold or Dawnstar map without any file: the walk collision over a hand-written grid, the
///     start cell by its rules (the hub's new-game cell, the return doorway, the onward doorway, the cell nearest the
///     center), the one instance at the layout offset and the facings.
/// </summary>
/// <remarks>
///     <para>
///         <b>Positions.</b> The scene's world point of map cell (x, y) is the map's origin (144 OriginX, 0,
///         144 OriginY) plus (144 x + 72, eye, 144 y + 72), the cell's middle (design 3.9); the start eye stands 47
///         units back from the middle along the facing, 25 inside the cell's back edge, looks down by the art's
///         slope (78 - horizon) / 267.3103 and turns 0.43 degrees left (TravelsSceneCamera, TRAVELS-3D D7 and D9).
///         On the two-arm graph
///         (<see cref="TravelsWorldTestData.TwoArmRows" />) map 2 lies in slot (0, -1), origin cell (0, -35), world
///         (0, 0, -5040); the hub in slot (0, 0), origin cell (8, 8) (the hub stands 8 cells in), world (1152, 0, 1152).
///     </para>
///     <para>
///         <b>Art.</b> <see cref="TravelsSceneTestPictures" />: Stormhold's wall 139 units high, the eye at
///         139 x 29 / 36 = 111.972; Dawnstar's town wall 133 high, the eye at 133 x 31 / 43 = 95.884. Their horizons,
///         9 + 139 x 7 / 36 = 36.028 and 10 + 133 x 12 / 43 = 47.116, give the slopes 0.1570169 and 0.1155350.
///     </para>
/// </remarks>
public sealed class TravelsWorldSceneTests
{
    private const int DungeonSize = 35;

    // The start's slope below level, (78 - horizon) / 267.3103, of the synthetic Stormhold art and of Dawnstar's town.
    private const double StormholdSlope = 0.1570169;

    private const double DawnstarTownSlope = 0.1155350;

    // The start's level directions (X, Z) facing north and facing south, each turned left by atan(2 / 267.3103):
    // (-sin, -cos) and (sin, cos) with sin 0.0074817 and cos 0.9999720, literals worked by hand (TRAVELS-3D D9).
    private static readonly Vector3 TurnedNorth = new(-0.0074817f, 0, -0.9999720f);

    private static readonly Vector3 TurnedSouth = new(0.0074817f, 0, 0.9999720f);

    // Map 2's return passage (S2 4.2: five cells from the south edge's middle cell 17) and one side cell.
    private static readonly (int X, int Y)[] ReturnPassage =
        [(17, 30), (17, 31), (17, 32), (17, 33), (17, 34), (16, 30)];

    // The same passage without its edge cell (17, 34), and the onward edge cell (17, 0) with the one below it.
    private static readonly (int X, int Y)[] OnwardOnly =
        [(17, 0), (17, 1), (17, 30), (17, 31), (17, 32), (17, 33)];

    // Squared distances to the center (17, 17): 9 and 9, a tie the smaller x wins.
    private static readonly (int X, int Y)[] TieCells = [(14, 17), (20, 17)];

    // Squared distances 9 and 8; Manhattan distances 3 and 4, the other order.
    private static readonly (int X, int Y)[] MetricCells = [(20, 17), (19, 19)];

    private static readonly (int X, int Y)[] NoCells = [];

    /// <summary>
    ///     Over fixture grid G (<see cref="TravelsSceneGeometryTests" />: open (0, 1) and (1, 0), a person at (1, 1), the
    ///     special cell at (1, 2)) placed at world (1440, 0, -720) with walls 100 high: the free 3D walk is blocked by
    ///     rock and outside cells only (the owner's "wall (but not door) collision", 2026-11-30): the person's cell and the
    ///     special cell are walkable, while the game's own refusal (<see cref="TravelsGridCollision.IsGameStandable" />,
    ///     the scene's start) still refuses the person. The ground is 0 and the ceiling 100 over an open cell, none over
    ///     rock or outside. A move is taken whole, else along X, else along Z, else not at all, the body's four corners
    ///     24 units out each in a walkable cell. Controls that must fail: a walk rule that kept the game's refusal blocks
    ///     the move into the person's cell; the same grid at the world origin has no ground under the point that lies in
    ///     (0, 1) at (1440, 0, -720), so a collision that ignored the origin is caught.
    /// </summary>
    [Fact]
    public void Collision_BlocksRockAndTheEdge_NeverPeople()
    {
        var token = TestContext.Current.CancellationToken;
        var collision = new TravelsGridCollision(TravelsSceneGeometryTests.FixtureGrid(), new Vector3(1440, 0, -720),
            100);

        Assert.Equal(new Vector3(1440, 0, -720), collision.Bounds.Minimum);
        Assert.Equal(new Vector3(1872, 100, -288), collision.Bounds.Maximum);
        Assert.True(collision.IsWalkable(0, 1));
        Assert.True(collision.IsWalkable(1, 0));
        Assert.True(collision.IsWalkable(1, 1));
        Assert.True(collision.IsWalkable(1, 2));
        Assert.False(collision.IsWalkable(0, 0));
        Assert.False(collision.IsWalkable(-1, 1));
        Assert.False(collision.IsWalkable(3, 0));
        Assert.True(collision.IsGameStandable(0, 1));
        Assert.False(collision.IsGameStandable(1, 1));
        Assert.True(collision.IsGameStandable(1, 2));
        Assert.False(collision.IsGameStandable(0, 0));
        Assert.False(collision.IsGameStandable(-1, 1));

        // (1512, -504) is the middle of (0, 1): x 1440 + 72, z -720 + 1.5 x 144.
        var middle = new Vector3(1512, 50, -504);
        Assert.Equal(0f, collision.SampleGround(middle, Vector3.UnitY, token));
        Assert.Null(collision.SampleGround(new Vector3(1512, 50, -648), Vector3.UnitY, token));
        Assert.Null(collision.SampleGround(new Vector3(1000, 50, 0), Vector3.UnitY, token));
        Assert.Equal(100f, collision.SampleCeiling(middle, Vector3.UnitY, token));
        // An eye above the ceiling has no ceiling above it.
        Assert.Null(collision.SampleCeiling(new Vector3(1512, 150, -504), Vector3.UnitY, token));

        // +144 lands in the person's cell (1, 1), which the free walk takes; +30 keeps the corners at x 1518 to 1566,
        // z -528 to -480, all in (0, 1); -144 along Z lands in the rock (0, 0), refused.
        Assert.Equal(new Vector3(144, 0, 0),
            collision.ResolveHorizontal(middle, new Vector3(144, 0, 0), Vector3.UnitY, token));
        Assert.Equal(new Vector3(30, 0, 0),
            collision.ResolveHorizontal(middle, new Vector3(30, 0, 0), Vector3.UnitY, token));
        Assert.Equal(Vector3.Zero, collision.ResolveHorizontal(middle, new Vector3(0, 0, -144), Vector3.UnitY, token));

        // From the middle of (1, 0): +100 along X reaches the rock (2, 0), the 10 along Z stays in (1, 0); -100 along Z
        // leaves the map.
        var second = new Vector3(1656, 50, -648);
        Assert.Equal(new Vector3(0, 0, 10),
            collision.ResolveHorizontal(second, new Vector3(100, 0, 10), Vector3.UnitY, token));
        Assert.Equal(Vector3.Zero, collision.ResolveHorizontal(second, new Vector3(0, 0, -100), Vector3.UnitY, token));
        // The whole move (10, -100) leaves the map at row -1; X alone keeps the corners at x 1642 to 1690, z -672 to
        // -624, all in (1, 0): the slide keeps X.
        Assert.Equal(new Vector3(10, 0, 0),
            collision.ResolveHorizontal(second, new Vector3(10, 0, -100), Vector3.UnitY, token));

        var unplaced = new TravelsGridCollision(TravelsSceneGeometryTests.FixtureGrid(), Vector3.Zero, 100);
        Assert.Null(unplaced.SampleGround(middle, Vector3.UnitY, token));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TravelsGridCollision(TravelsSceneGeometryTests.FixtureGrid(), Vector3.Zero, 0));
    }

    /// <summary>
    ///     Map 2 of the two-arm graph returns south to the hub: the start is its return doorway's edge cell (17, 34)
    ///     facing north, up the passage, with the return rule's text; the pose stands at world
    ///     (0 + 144 x 17 + 72, 111.972, -5040 + 144 x 34 + 72 + 47) = (2520, 111.972, -25), 25 units inside the south
    ///     edge, looking north turned 0.43 degrees left and down by the slope 0.1570169. Controls that must fail: the
    ///     cell's middle, Z -72, and a level forward.
    /// </summary>
    [Fact]
    public void Start_EntersThroughTheReturnDoorway()
    {
        var (layout, map) = Map(2);
        var result = Build(map, Grid(DungeonSize, ReturnPassage), layout, StormholdArt(2));

        Assert.Equal(new TravelsSceneStart(17, 34, TravelsWorldSceneBuilder.North,
            "the return doorway's cell on the south edge, facing north: where the game's step across that edge puts " +
            "a player arriving from the hub's side"), result.Start);
        AssertPose(result.Document, 2520, 111.972, -25, TurnedNorth, StormholdSlope);
    }

    /// <summary>
    ///     With the return doorway's cell (17, 34) rock, the onward doorway's cell (17, 0) facing south starts, at world
    ///     Z -5040 + 0 + 72 - 47 = -5015, looking south and down. With no doorway cell walkable, the walkable cell
    ///     nearest the center (17, 17) by squared distance, facing north: (14, 17) against (20, 17), both 9, keeps the
    ///     smaller x;
    ///     (19, 19) at 8 beats (20, 17) at 9, which a Manhattan metric would pick (3 against 4). No walkable cell is
    ///     refused with the map named.
    /// </summary>
    [Fact]
    public void Start_FallsBackToTheOnwardDoorway_ThenTheCenter()
    {
        var (layout, map) = Map(2);
        var art = StormholdArt(2);

        var onward = Build(map, Grid(DungeonSize, OnwardOnly), layout, art);
        Assert.Equal(new TravelsSceneStart(17, 0, TravelsWorldSceneBuilder.South,
            "the onward doorway's cell on the north edge, facing south: where the game's step across that edge puts " +
            "a player arriving from beyond"), onward.Start);
        AssertPose(onward.Document, 2520, 111.972, -5015, TurnedSouth, StormholdSlope);

        var tie = Build(map, Grid(DungeonSize, TieCells), layout, art);
        Assert.Equal(new TravelsSceneStart(14, 17, TravelsWorldSceneBuilder.North,
            TravelsWorldSceneBuilder.FallbackRule), tie.Start);

        var metric = Build(map, Grid(DungeonSize, MetricCells), layout, art);
        Assert.Equal((19, 19), (metric.Start.X, metric.Start.Y));

        var error = Assert.Throws<InvalidDataException>(() => Build(map, Grid(DungeonSize, NoCells), layout, art));
        Assert.Equal("Map 2 has no cell to stand in: every cell is rock or a person's.", error.Message);
    }

    /// <summary>
    ///     The hub starts where a new game starts (seen in both running games on 2026-11-15): Stormhold's camp cell
    ///     (9, 10) facing north at world (1152 + 144 x 9 + 72, 111.972, 1152 + 144 x 10 + 72 + 47) = (2520, 111.972,
    ///     2711), slope 0.1570169; Dawnstar's town center (9, 9) facing north at (2520, 95.884,
    ///     1152 + 144 x 9 + 72 + 47) = (2520, 95.884, 2567), slope 0.1155350; both turned 0.43 degrees left.
    ///     Controls that must fail: the same hubs with that one cell made rock take the fallback rule instead (Stormhold
    ///     (9, 9), at distance 0 from the center; Dawnstar (9, 8), the first cell at distance 1 in y-then-x order), so a
    ///     start that ignored walkability or always took the center rule is caught.
    /// </summary>
    [Fact]
    public void Start_TheHub_IsTheNewGamesCell()
    {
        var (layout, hub) = Map(1);
        var stormholdHub = TravelsHubPattern.For(BethesdaGame.Stormhold).Grid;
        var dawnstarHub = TravelsHubPattern.For(BethesdaGame.Dawnstar).Grid;
        Assert.NotNull(stormholdHub);
        Assert.NotNull(dawnstarHub);

        var stormhold = Build(hub, stormholdHub, layout, StormholdArt(1));
        Assert.Equal(new TravelsSceneStart(9, 10, TravelsWorldSceneBuilder.North,
            TravelsWorldSceneBuilder.StormholdHubRule), stormhold.Start);
        AssertPose(stormhold.Document, 2520, 111.972, 2711, TurnedNorth, StormholdSlope);

        var dawnstarArt = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 1);
        var dawnstar = TravelsWorldSceneBuilder.Build(BethesdaGame.Dawnstar, hub, dawnstarHub, layout, dawnstarArt,
            new RecordingContent());
        Assert.Equal(new TravelsSceneStart(9, 9, TravelsWorldSceneBuilder.North,
            TravelsWorldSceneBuilder.DawnstarHubRule), dawnstar.Start);
        AssertPose(dawnstar.Document, 2520, 95.884, 2567, TurnedNorth, DawnstarTownSlope);

        var stormholdBlocked = Build(hub, WithRock(stormholdHub, 9, 10), layout, StormholdArt(1));
        Assert.Equal(new TravelsSceneStart(9, 9, TravelsWorldSceneBuilder.North,
            TravelsWorldSceneBuilder.FallbackRule), stormholdBlocked.Start);
        var dawnstarBlocked = TravelsWorldSceneBuilder.Build(BethesdaGame.Dawnstar, hub, WithRock(dawnstarHub, 9, 9),
            layout, dawnstarArt, new RecordingContent());
        Assert.Equal(new TravelsSceneStart(9, 8, TravelsWorldSceneBuilder.North,
            TravelsWorldSceneBuilder.FallbackRule), dawnstarBlocked.Start);
    }

    /// <summary>
    ///     The scene's start stands only where the game lets the player stand, although the free 3D walk passes people
    ///     (2026-11-30): a person (32) on the camp's new-game cell (9, 10) takes the fallback (9, 9) as rock does; a
    ///     person on map 2's return doorway cell (17, 34), with the onward doorway (17, 0) open too, takes the onward
    ///     doorway facing south; a person on (14, 17), the nearer of the tie, takes (20, 17). Control that must fail: a
    ///     start that used the free walk's rock-only rule (<see cref="TravelsGridCollision.IsWalkable" />) stands on each
    ///     person's cell, which is walkable to the 3D body.
    /// </summary>
    [Fact]
    public void Start_NeverStandsOnAPerson()
    {
        var (layout, hub) = Map(1);
        var stormholdHub = TravelsHubPattern.For(BethesdaGame.Stormhold).Grid;
        Assert.NotNull(stormholdHub);
        var camp = Build(hub, WithBits(stormholdHub, 9, 10, TravelsCellBits.Person), layout, StormholdArt(1));
        Assert.Equal(new TravelsSceneStart(9, 9, TravelsWorldSceneBuilder.North,
            TravelsWorldSceneBuilder.FallbackRule), camp.Start);

        var (dungeonLayout, map) = Map(2);
        var art = StormholdArt(2);
        var doorways = WithBits(Grid(DungeonSize, [.. ReturnPassage, .. OnwardOnly]), 17, 34, TravelsCellBits.Person);
        var onward = Build(map, doorways, dungeonLayout, art);
        Assert.Equal((17, 0, TravelsWorldSceneBuilder.South), (onward.Start.X, onward.Start.Y, onward.Start.Facing));

        var tie = Build(map, WithBits(Grid(DungeonSize, TieCells), 14, 17, TravelsCellBits.Person), dungeonLayout, art);
        Assert.Equal((20, 17), (tie.Start.X, tie.Start.Y));

        var collision = new TravelsGridCollision(doorways, Vector3.Zero, 100);
        Assert.True(collision.IsWalkable(17, 34));
        Assert.False(collision.IsGameStandable(17, 34));
    }

    /// <summary>
    ///     The scene of map 2: one instance with the map marker's identity (family 1, id 2), model key
    ///     <c>travels/dungeon/2</c>, translated to (0, 0, -5040) with model bounds (0, 0, 0) to (5040, 139, 5040), which
    ///     the transform carries onto the document's bounds (0, 0, -5040) to (5040, 139, 0); the layout's own frame
    ///     object; 72 units a meter; walkable; the eye 111.972 above the floor; the black frame clear (D9); and
    ///     nothing asked
    ///     of the content provider while building.
    /// </summary>
    [Fact]
    public void Build_PlacesOneInstanceAtTheLayoutOffset_AndLoadsNoModel()
    {
        var (layout, map) = Map(2);
        var content = new RecordingContent();
        var result = TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map, Grid(DungeonSize, ReturnPassage),
            layout, StormholdArt(2), content);
        var document = result.Document;

        var instance = Assert.Single(document.Instances);
        Assert.Equal(0x0100000000000002UL, instance.Id);
        Assert.Equal("travels/dungeon/2", instance.ModelKey);
        Assert.Equal(Matrix4x4.CreateTranslation(0, 0, -5040), instance.Transform);
        Assert.NotNull(instance.LocalBounds);
        Assert.Equal(Vector3.Zero, instance.LocalBounds.Minimum);
        Assert.Equal(new Vector3(5040, 139, 5040), instance.LocalBounds.Maximum);
        Assert.Equal(new Vector3(0, 0, -5040), document.Bounds.Minimum);
        Assert.Equal(new Vector3(5040, 139, 0), document.Bounds.Maximum);
        Assert.Equal(document.Bounds.Maximum, Vector3.Transform(instance.LocalBounds.Maximum, instance.Transform));
        Assert.Same(TravelsWorldFrame.Coordinates, document.Coordinates);
        Assert.Equal(72d, document.UnitsPerMeter, 6);
        Assert.True(document.CanWalk);
        Assert.NotNull(document.MotionOptions);
        Assert.Equal(111.972, document.MotionOptions.EyeHeight, 1e-3);
        Assert.Same(TravelsWorldSceneBuilder.FrameClear, document.ScreenBackground);
        Assert.Same(content, document.Content);
        Assert.Empty(content.Keys);
        Assert.Equal((2, 35), (result.MapId, result.Size));
    }

    /// <summary>
    ///     The facings: 1 north (-Z), 2 east (+X), 3 south (+Z), 4 west (-X), named so; 0 and 5 are refused with the
    ///     rule's text.
    /// </summary>
    [Fact]
    public void Forward_MapsTheFacings()
    {
        Assert.Equal(-Vector3.UnitZ, TravelsWorldSceneBuilder.Forward(1));
        Assert.Equal(Vector3.UnitX, TravelsWorldSceneBuilder.Forward(2));
        Assert.Equal(Vector3.UnitZ, TravelsWorldSceneBuilder.Forward(3));
        Assert.Equal(-Vector3.UnitX, TravelsWorldSceneBuilder.Forward(4));
        Assert.Equal("north", TravelsWorldSceneBuilder.FacingName(1));
        Assert.Equal("east", TravelsWorldSceneBuilder.FacingName(2));
        Assert.Equal("south", TravelsWorldSceneBuilder.FacingName(3));
        Assert.Equal("west", TravelsWorldSceneBuilder.FacingName(4));
        var low = Assert.Throws<ArgumentOutOfRangeException>(() => TravelsWorldSceneBuilder.Forward(0));
        Assert.StartsWith("A facing is 1 to 4 (north, east, south, west).", low.Message, StringComparison.Ordinal);
        var high = Assert.Throws<ArgumentOutOfRangeException>(() => TravelsWorldSceneBuilder.FacingName(5));
        Assert.StartsWith("A facing is 1 to 4 (north, east, south, west).", high.Message, StringComparison.Ordinal);
    }

    /// <summary>The placed two-arm layout and one of its maps.</summary>
    private static (TravelsDungeonLayout Layout, TravelsPlacedMap Map) Map(int id)
    {
        var layout = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph());
        var map = layout.Map(id);
        Assert.NotNull(map);
        return (layout, map);
    }

    /// <summary>The synthetic Stormhold art of a map (every map cuts the same).</summary>
    private static TravelsSceneArt StormholdArt(int mapId)
    {
        return TravelsSceneArt.Cut(TravelsSceneTestPictures.Stormhold(), mapId);
    }

    /// <summary>A Stormhold scene with a content provider that records its requests.</summary>
    private static TravelsWorldSceneResult Build(TravelsPlacedMap map, TravelsInteriorGrid grid,
        TravelsDungeonLayout layout, TravelsSceneArt art)
    {
        return TravelsWorldSceneBuilder.Build(BethesdaGame.Stormhold, map, grid, layout, art, new RecordingContent());
    }

    /// <summary>A square grid of rock with the given cells open, in the engine's order (byte size x + y).</summary>
    private static TravelsInteriorGrid Grid(int size, (int X, int Y)[] open)
    {
        var cells = new byte[size * size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var (x, y) in open)
        {
            cells[TravelsInteriorGrid.Offset(size, x, y)] = (byte)TravelsCellBits.Open;
        }

        return new TravelsInteriorGrid(size, cells);
    }

    /// <summary>A copy of a grid with one cell's byte set to the given bits.</summary>
    private static TravelsInteriorGrid WithBits(TravelsInteriorGrid grid, int x, int y, TravelsCellBits bits)
    {
        var cells = grid.Cells.ToArray();
        cells[TravelsInteriorGrid.Offset(grid.Size, x, y)] = (byte)bits;
        return new TravelsInteriorGrid(grid.Size, cells);
    }

    /// <summary>A copy of a grid with one cell made rock.</summary>
    private static TravelsInteriorGrid WithRock(TravelsInteriorGrid grid, int x, int y)
    {
        var cells = grid.Cells.ToArray();
        cells[TravelsInteriorGrid.Offset(grid.Size, x, y)] = (byte)TravelsCellBits.Rock;
        return new TravelsInteriorGrid(grid.Size, cells);
    }

    /// <summary>
    ///     The document's start pose: its position (X and Z exact, the eye within 1e-3) and its forward
    ///     direction, whose level part is the facing's direction and whose slope below level is the art's (each
    ///     within 1e-6).
    /// </summary>
    private static void AssertPose(WorldSceneDocument document, float x, double eye, float z, Vector3 level,
        double slope)
    {
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(x, pose.Position.X);
        Assert.Equal(eye, pose.Position.Y, 1e-3);
        Assert.Equal(z, pose.Position.Z);
        var forward = pose.Forward;
        var flat = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        Assert.Equal(level.X, forward.X / flat, 1e-6);
        Assert.Equal(level.Z, forward.Z / flat, 1e-6);
        Assert.Equal(slope, -forward.Y / flat, 1e-6);
    }

    /// <summary>A content provider that records every key it is asked for and resolves none.</summary>
    private sealed class RecordingContent : IWorldSceneContentProvider
    {
        /// <summary>The keys asked for, in order.</summary>
        public List<string> Keys { get; } = [];

        /// <inheritdoc />
        public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
        {
            Keys.Add(modelKey);
            return ValueTask.FromResult<ModelDocument?>(null);
        }

        /// <inheritdoc />
        public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken)
        {
            Keys.Add(spriteKey);
            return ValueTask.FromResult<DecodedImage?>(null);
        }
    }
}
