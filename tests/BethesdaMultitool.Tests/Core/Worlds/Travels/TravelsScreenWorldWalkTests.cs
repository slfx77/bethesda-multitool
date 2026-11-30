using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The walk's members of <see cref="TravelsScreenWorld" />: the picture of a walked state
///     (<see cref="TravelsScreenWorld.ComposeWalked" />), the pose of a place in a scene
///     (<see cref="TravelsScreenWorld.ScenePose" />) and the scene's start (<see cref="TravelsScreenWorld.Start" />),
///     over the synthetic two-arm installs of <see cref="TravelsWorldTestData" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Installs.</b> The pictures of a stand test are the pattern pictures of
///         <see cref="TravelsViewTestPictures.WithPictures" /> (their art does not cut, and no member here cuts art for
///         them); the poses and the start cut art, so they use <see cref="TravelsSceneTestInstalls.StormholdJar" />,
///         whose plain pictures give a wall 139 high and the eye at 111.972.
///     </para>
///     <para>
///         <b>The camp's scene</b> (<c>TravelsScreenFollowerTests</c>): the camp at layout (8, 8), map 2 beyond its north
///         edge at (0, -27), map 20 beyond its east edge at (27, 0); map 2's scene: map 2 at (0, -35), the camp beyond its
///         south edge at (8, 0) (<c>TravelsScreenWorldTests.Neighbors_AreTheScenesNeighbors</c>). A cell's middle is
///         (144 (origin x + x) + 72, 144 (origin y + y) + 72); the start eye stands 72 - 25 = 47 units back from it
///         against the facing (<c>TravelsSceneCameraTests</c>).
///     </para>
/// </remarks>
public sealed class TravelsScreenWorldWalkTests
{
    // The person of Dawnstar's town at (12, 6) (TravelsScreenWorldTests.Compose_RefusesInTheExportsOrder, the town's
    // people of TRAVELS-3D S4).
    private const string TownPerson =
        "The player cannot stand on cell (12, 6) of map 1: it holds a person, and the game refuses a step onto rock, " +
        "a monster or a person.";

    // The camp's (9, 10) for facings 1 to 4: its middle (2520, 2664) moved 47 units back, as X and Z.
    private static readonly Vector2[] CampEyes = [new(2520, 2711), new(2473, 2664), new(2520, 2617), new(2567, 2664)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     W1: map 2's first monster cell (mx, my), found by a row-then-column scan of the object grid for bit 2 (a
    ///     consistency value, labeled so: the object step places map 2's monsters, Stormhold's first group): without
    ///     objects the walked picture stands there (176 x 156 x 4 = 109,824 bytes); with objects, and through
    ///     <see cref="TravelsScreenWorld.Compose" /> even without them, the export's refusal "it holds a monster".
    ///     Controls: a ComposeWalked that read the object grid without objects throws on the first picture; one that
    ///     changed Compose would not throw on the third call.
    /// </summary>
    [Fact]
    public void ComposeWalked_StandsOnAMonsterOnlyWithoutObjects()
    {
        using var install = TravelsWorldTestData.WriteJar(StormholdFilesWithTables());
        var world = TravelsScreenWorld.Open(BethesdaGame.Stormhold, install.Root, Token);
        var walker = world.Walker;
        Assert.NotNull(walker);
        var cell = FirstCell(walker, 2, TravelsCellBits.Monster, true);
        Assert.True(cell is not null, "map 2 of the synthetic install holds no monster in its object grid");
        var (mx, my) = cell.Value;
        var expected = string.Create(CultureInfo.InvariantCulture,
            $"The player cannot stand on cell ({mx}, {my}) of map 2: it holds a monster, and the game refuses a " +
            $"step onto rock, a monster or a person.");

        Assert.Equal(109824, world.ComposeWalked(2, mx, my, 1, false, Token).Rgba.Length);
        var shown = Assert.Throws<InvalidOperationException>(() => world.ComposeWalked(2, mx, my, 1, true, Token));
        Assert.Equal(expected, shown.Message);
        var export = Assert.Throws<InvalidOperationException>(() => world.Compose(2, mx, my, 1, false, Token));
        Assert.Equal(expected, export.Message);
    }

    /// <summary>
    ///     W1b: Dawnstar's town holds a person at (12, 6) (bit 32 in the walls' grid, the hub pattern's people): without
    ///     objects the walked picture stands there; with objects, and through Compose, the export's "it holds a person".
    ///     Control: a ComposeWalked whose stand test read bit 32 without objects throws on the first picture.
    /// </summary>
    [Fact]
    public void ComposeWalked_StandsOnAPersonOnlyWithoutObjects()
    {
        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        var world = TravelsScreenWorld.Open(BethesdaGame.Dawnstar, install.Root, Token);
        var walker = world.Walker;
        Assert.NotNull(walker);
        Assert.Equal(TravelsCellBits.Person, walker.Cell(1, 12, 6, false) & TravelsCellBits.Person);

        Assert.Equal(109824, world.ComposeWalked(1, 12, 6, 1, false, Token).Rgba.Length);
        var shown = Assert.Throws<InvalidOperationException>(() => world.ComposeWalked(1, 12, 6, 1, true, Token));
        Assert.Equal(TownPerson, shown.Message);
        var export = Assert.Throws<InvalidOperationException>(() => world.Compose(1, 12, 6, 1, false, Token));
        Assert.Equal(TownPerson, export.Message);
    }

    /// <summary>
    ///     W2, worked by hand (type remarks): in the camp's scene the camp's (9, 10) faces 1 to 4 from X, Z (2520, 2711),
    ///     (2473, 2664), (2520, 2617), (2567, 2664); map 2's (17, 34) north from (2520, 1127) (the middle Z -3888 + 4896 +
    ///     72 = 1080, plus 47); map 20's (0, 17) west from (4007, 2520) (the middle X 3888 + 72 = 3960, plus 47); each is
    ///     located back to its place; map 3 is not in the camp's scene: null. In map 2's scene the camp's (9, 0) south
    ///     stands at (2520, 25) (the middle Z 72, less 47) and is located back to (1, 9, 0, 3). Controls: the camp at its
    ///     layout origin (8, 8) in map 2's scene puts the eye at Z 1177 and locates (1, 9, 8, 3); east and west swapped
    ///     in the pose locates facing 2 for the west place.
    /// </summary>
    [Fact]
    public void ScenePose_IsLocatedBackToItsPlace()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var world = TravelsScreenWorld.Open(BethesdaGame.Stormhold, install.Root, Token);

        for (var facing = 1; facing <= 4; facing++)
        {
            AssertPose(world, 1, new TravelsScreenPlace(1, 9, 10, facing), CampEyes[facing - 1]);
        }

        AssertPose(world, 1, new TravelsScreenPlace(2, 17, 34, 1), new Vector2(2520, 1127));
        AssertPose(world, 1, new TravelsScreenPlace(20, 0, 17, 4), new Vector2(4007, 2520));
        Assert.Null(world.ScenePose(1, new TravelsScreenPlace(3, 17, 0, 1)));
        AssertPose(world, 2, new TravelsScreenPlace(1, 9, 0, 3), new Vector2(2520, 25));
    }

    /// <summary>
    ///     Under the game's depth scale a place's pose stands at the same eye and looks EXACTLY along its facing, level
    ///     and unturned, as the scene's start does under the scale: the camp's (9, 10) faces 1 to 4. A turned or tilted
    ///     pose makes the depth change across a wall ahead, and the scale's pixel stage then draws its side art there.
    ///     Control: the same places without the scale are turned and tilted (the real lens's start rule).
    /// </summary>
    [Fact]
    public void ScenePose_UnderTheGameLens_LooksLevelAlongTheFacing()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var world = TravelsScreenWorld.Open(BethesdaGame.Stormhold, install.Root, Token);

        for (var facing = 1; facing <= 4; facing++)
        {
            var place = new TravelsScreenPlace(1, 9, 10, facing);
            var lens = world.ScenePose(1, place, true);
            var real = world.ScenePose(1, place);
            Assert.NotNull(lens);
            Assert.NotNull(real);
            Assert.Equal(real.Position, lens.Position);
            Assert.Equal(TravelsWorldSceneBuilder.Forward(facing), lens.Forward);
            Assert.True(real.Forward.Y < 0f, "the real lens's pose looks down");
            var ahead = TravelsWorldSceneBuilder.Forward(facing);
            Assert.True(MathF.Abs(real.Forward.X * ahead.Z - real.Forward.Z * ahead.X) > 1e-3f,
                "the real lens's pose is turned off the facing");
        }
    }

    /// <summary>
    ///     W3: the camp's scene starts at the new-game cell (9, 10) facing north with the builder's Stormhold rule; map
    ///     2's at its return doorway's cell (17, 34) on the south edge, facing north. Control: Dawnstar's town start
    ///     (9, 9) for the camp.
    /// </summary>
    [Fact]
    public void Start_IsTheScenesStart()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var world = TravelsScreenWorld.Open(BethesdaGame.Stormhold, install.Root, Token);

        Assert.Equal(new TravelsSceneStart(9, 10, 1, TravelsWorldSceneBuilder.StormholdHubRule), world.Start(1));
        var dungeon = world.Start(2);
        Assert.Equal(17, dungeon.X);
        Assert.Equal(34, dungeon.Y);
        Assert.Equal(1, dungeon.Facing);
        Assert.StartsWith("the return doorway's cell on the south edge", dungeon.Rule, StringComparison.Ordinal);
    }

    /// <summary>A place's pose in a scene stands at an eye (X and Z exact) and is located back to the place.</summary>
    private static void AssertPose(TravelsScreenWorld world, int sceneMapId, TravelsScreenPlace place, Vector2 eye)
    {
        var pose = world.ScenePose(sceneMapId, place);
        Assert.NotNull(pose);
        Assert.Equal(eye.X, pose.Position.X);
        Assert.Equal(eye.Y, pose.Position.Z);
        Assert.Equal<TravelsScreenPlace?>(place, world.Locate(sceneMapId, pose.Position, pose.Forward));
    }

    /// <summary>The first cell of a map with a bit, rows outer and columns inner, or null.</summary>
    private static (int X, int Y)? FirstCell(TravelsWalker walker, int mapId, TravelsCellBits bit, bool objectsShown)
    {
        const int Size = 35;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if ((walker.Cell(mapId, x, y, objectsShown) & bit) != 0)
                {
                    return (x, y);
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     A Stormhold install with its two pattern view pictures and the three object tables loose (the tables of
    ///     <c>TravelsWorldObjectMarkersTests</c>).
    /// </summary>
    private static Dictionary<string, byte[]> StormholdFilesWithTables()
    {
        var files = TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.StormholdFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Stormhold);
        files[TravelsObjectTestData.ItemFile] = TravelsObjectTestData.Items();
        files[TravelsObjectTestData.DropFile] = TravelsObjectTestData.Drops();
        files[TravelsObjectTestData.MonsterFile] =
            TravelsObjectTestData.Monsters(TravelsObjectTestData.WorldMonsterTypes);
        return files;
    }

    /// <summary>A Dawnstar install's files with its five pattern view pictures in <c>imgfiles.lmp</c>.</summary>
    private static Dictionary<string, byte[]> DawnstarFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Dawnstar);
    }
}
