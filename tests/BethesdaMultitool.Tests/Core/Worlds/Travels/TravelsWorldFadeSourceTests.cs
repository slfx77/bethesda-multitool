using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar world source with a palette light publisher attached (D9 ruling 14), over the
///     synthetic Dawnstar install that holds the plain view pictures (<see cref="TravelsSceneTestInstalls" />): one
///     environment for the source, published before the first scene returns, every model drawn twice with its own
///     sheet's fade, the black frame clear and the Fog row of the Inspection panel.
/// </summary>
/// <remarks>
///     The plain pictures darken to 0.8 three cells ahead and 0.5 four cells ahead on both Dawnstar sheets
///     (<c>TravelsSceneShadeTests</c>); the dungeon's wall face is <c>wallsi.png</c> columns 72 to 89, rows 30
///     to 93.
/// </remarks>
public sealed class TravelsWorldFadeSourceTests
{
    private const string MapTwo = "travels/dungeon/2";

    private const string MapOne = "travels/dungeon/1";

    // The stops print the camera's lens, F = 267.3103 pixels a cell (TravelsSceneCameraTests): F, 4 F / 3, 2 F and
    // 4 F are 267.3103, 356.4137, 534.6206 and 1069.2411 units, and 1069.2411 / 144 = 7.425 cells.
    private const string FogRow =
        "a fade to black with depth from the eye, fitted to how wallsi.png darkens its far walls and keyed to the " +
        "size on screen: full to 267 units, 0.8 at 356, 0.5 at 535, black from 1069, 7.4 cells, where the game " +
        "draws nothing past four cells (derived, bmt.travels.distance-fade/2; not the game's: it has no fog); the " +
        "Fog switch under Game's frame turns it off";

    private const string WallPictureRow =
        "wallsi.png columns 72 to 89, rows 30 to 93: the front face 4 cells ahead, repeated 4 times a cell (derived, " +
        "bmt.travels.wall-face/2)";

    private const string TownRow =
        "wallsr.png columns 72 to 89, rows 31 to 94: the front face 4 cells ahead, repeated 4 times a cell (derived, " +
        "bmt.travels.wall-face/2)";

    // The flattenings' refusals of the plain pictures, which hold no side wall (the side wall's own words).
    private const string IceRefusal = "wallsi.png: column 90 of the side wall (columns 90 to 161) holds no drawn pixel.";

    private const string TownRefusal = "wallsr.png: column 90 of the side wall (columns 90 to 161) holds no drawn pixel.";

    /// <summary>
    ///     An attached source publishes exactly one environment while its first scene (map 2) loads, and the scene
    ///     states the dungeon sheet's shade (0.8, 0.5) and the black frame clear; the models of maps 2 and 1 then
    ///     publish nothing more, each holds its plain materials and as many faded ones, every faded one naming the
    ///     published environment, and each map's faded wall face takes its own sheet's table (map 1
    ///     <c>fade/wallsr.png/</c>, map 2 <c>fade/wallsi.png/</c>). Controls that must fail: a second publisher
    ///     replacing the first (it throws), a neighbor model faded with the other sheet, and an unattached source, whose
    ///     map 2 model holds six layer sets and no programmed material.
    /// </summary>
    [Fact]
    public async Task AnAttachedSource_PublishesOneEnvironmentBeforeItsFirstScene()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        var published = new List<ScenePaletteLightEnvironment>();
        source.AttachPaletteLights(published.Add);
        source.AttachPaletteLights(static _ => throw new InvalidOperationException("A second publisher won."));
        var catalog = await source.LoadCatalogResultAsync(token);

        var scene = await source.LoadSceneResultAsync(Entry(catalog.Catalog, MapTwo), token);

        Assert.NotNull(scene);
        var environment = Assert.Single(published);
        Assert.NotNull(scene.Shade);
        Assert.Equal(0.8, scene.Shade.MiddleLevel, 1e-12);
        Assert.Equal(0.5, scene.Shade.FarLevel, 1e-12);
        Assert.Null(scene.FadeRefusal);
        Assert.Empty(scene.Unfaded);
        Assert.Same(TravelsWorldSceneBuilder.FrameClear, scene.Document.ScreenBackground);

        var dungeon = await source.LoadModelAsync(MapTwo, token);
        var town = await source.LoadModelAsync(MapOne, token);
        Assert.NotNull(dungeon);
        Assert.NotNull(town);
        Assert.Single(published);
        AssertDoubled(dungeon, environment.Id);
        AssertDoubled(town, environment.Id);
        Assert.StartsWith("fade/wallsi.png/", FadedWallFace(dungeon).RowTable, StringComparison.Ordinal);
        Assert.StartsWith("fade/wallsr.png/", FadedWallFace(town).RowTable, StringComparison.Ordinal);
        ScenePaletteLightValidation.Validate(dungeon, id => id == environment.Id ? environment : null);

        await using var unattached = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        _ = await unattached.LoadCatalogResultAsync(token);
        var plain = await unattached.LoadModelAsync(MapTwo, token);
        Assert.NotNull(plain);
        Assert.Equal(6, plain.LayerSets.Count);
        Assert.DoesNotContain(plain.Materials, static material => material.Source?.PaletteLight is not null);
    }

    /// <summary>
    ///     The Inspection panel of map 2's scene: the Fog row gives the curve in words with its stops and rule and says
    ///     that it is not the game's, and the Wall picture row names the far wall's columns and rows. Control that must
    ///     fail: an unattached source's Fog row says the scene has none.
    /// </summary>
    [Fact]
    public async Task TheInspection_StatesTheFog()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        source.AttachPaletteLights(static _ => { });
        var catalog = await source.LoadCatalogResultAsync(token);
        var entry = Entry(catalog.Catalog, MapTwo);
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);

        var details = TravelsWorldInspection.DescribeSceneElement(entry, scene, TravelsWorldLegend.MapElement(2));

        Assert.NotNull(details);
        Assert.Contains(new KeyValuePair<string, string>("Fog", FogRow), details.Properties);
        var wallPictureRow = WallPictureRow;
        if (TravelsSceneArt.WallFaceOf(scene.Art.Game, "wallsi.png") != TravelsSceneWallFaceKind.Cut)
        {
            wallPictureRow += "; not flattened: " + IceRefusal;
        }

        Assert.Contains(new KeyValuePair<string, string>("Wall picture", wallPictureRow), details.Properties);

        await using var unattached = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        var plainCatalog = await unattached.LoadCatalogResultAsync(token);
        var plainEntry = Entry(plainCatalog.Catalog, MapTwo);
        var plainScene = await unattached.LoadSceneResultAsync(plainEntry, token);
        Assert.NotNull(plainScene);
        var plainDetails =
            TravelsWorldInspection.DescribeSceneElement(plainEntry, plainScene, TravelsWorldLegend.MapElement(2));
        Assert.NotNull(plainDetails);
        Assert.Contains(new KeyValuePair<string, string>("Fog",
            "none: this scene was opened without its palette light environment"), plainDetails.Properties);
    }

    /// <summary>
    ///     The Inspection panel names the Game lens: off for a scene built without the game's depth scale, with the
    ///     free-roam camera and the derived floor and ceiling tiles; on for the same scene built under it, with the
    ///     game's level view in place of the fitted lens and the game's background in place of the floor and ceiling.
    ///     Controls that must fail: a lens scene described with the turned free-roam camera or the derived tiles (found
    ///     by the open-work inventory, T133); no lens row at all.
    /// </summary>
    [Fact]
    public async Task TheInspection_NamesTheGameLens()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        var catalog = await source.LoadCatalogResultAsync(token);
        var entry = Entry(catalog.Catalog, MapTwo);
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);
        Assert.False(scene.GameLens);

        var off = TravelsWorldInspection.DescribeSceneElement(entry, scene, TravelsWorldLegend.MapElement(2));
        var on = TravelsWorldInspection.DescribeSceneElement(entry, scene with { GameLens = true },
            TravelsWorldLegend.MapElement(2));

        Assert.NotNull(off);
        Assert.NotNull(on);
        Assert.Contains(new KeyValuePair<string, string>("Game lens", "off: a true perspective for roaming"),
            off.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Camera", TravelsSceneCamera.Describe(scene.Art)),
            off.Properties);
        Assert.NotNull(scene.Art.FloorTile.Unevened);
        Assert.Contains(new KeyValuePair<string, string>("Floor and ceiling",
            "derived tiles (" + TravelsSceneLook.TileRecipe + ", evened: " + TravelsSceneLook.EvenedTileRecipe + ")"),
            off.Properties);
        // Design d20 3.7: the eased lens, its thresholds written out here (D4's starting values) so a change to the
        // spot's constants is seen.
        Assert.Contains(new KeyValuePair<string, string>("Game lens",
            "on: at a spot the game puts the player (a cell's back, level, facing a side, at the eye height) walls " +
            "shrink by the game's fixed step a cell, as the game draws them (" + TravelsGameLens.Rule + "); moving " +
            "away, the view eases to a true perspective, fully by a 15-degree turn, a 10-degree look up or down, 36 " +
            "units to the side or 25% of the eye height up or down"), on.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Camera",
            "opens at the game's view of the start cell (level, facing the start's side, the eye where the game puts " +
            "the player); the depth there is the game's own scale, and away from the game's spots it eases to a true " +
            "perspective"), on.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Floor and ceiling",
            "at the game's spots, the game's own background behind the walls; moving away, the floor and ceiling " +
            "tiles (cut by the game's rows: " + TravelsGameLensTiles.Rule + ") show through a 4 x 4 dot pattern as " +
            "the lens eases, and fully where it has eased to a true perspective"), on.Properties);
        Assert.DoesNotContain(on.Properties, static row => row.Key == "Camera" && row.Value.Contains("turned",
            StringComparison.Ordinal));
    }

    /// <summary>
    ///     The Wall picture row states the face of the scene's art, of each kind (the wall tile design; SC-6 of the ice
    ///     rule's tests), each face given through the two seams (<see cref="TravelsSceneArt.MakeWallFace" />,
    ///     <see cref="TravelsSceneArt.WithWallFace" />) so the rows hold whatever the table names: map 2's ice over the
    ///     synthetic courseless side wall (<see cref="TravelsSceneTestPictures.IceSideWall" />) given the ice rule gives
    ///     the flattened ice row, its side columns, its share of the length, its cut, "beside its mirror image, once a
    ///     cell" and "the sheet's own colors", said to be derived; the plain ice given the ice rule keeps its far wall
    ///     and ends with the refusal in its own words; the plain ice given its cut face states no refusal; the town over
    ///     the synthetic brick side wall (<see cref="TravelsSceneTestPictures.SideWall" />) given the brick rule gives
    ///     the flattened brick row with its cut and the repeat <see cref="TravelsSceneLook.FlatWallRepeat" />; the plain
    ///     town given the brick rule keeps its far wall and ends with its refusal. Catches a row left on the cut for a
    ///     flattened face, the brick row on the ice, a refusal left unsaid, and the repeat read from a constant.
    /// </summary>
    [Fact]
    public async Task TheInspection_StatesTheWallPictureOfEachKind()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.DawnstarDirectory();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        var catalog = await source.LoadCatalogResultAsync(token);
        var entry = Entry(catalog.Catalog, MapTwo);
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);
        Assert.Equal(4, scene.Art.Metrics.WallRepeat);
        var element = TravelsWorldLegend.MapElement(2);
        var plain = TravelsSceneTestPictures.Dawnstar(named: false);
        var icePictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var townPictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.SideWall);
        var iceArt = WithFace(icePictures, 2, TravelsSceneWallFaceKind.FlattenedIce);
        var ice = iceArt.WallFace.Ice;
        Assert.NotNull(ice);
        var townArt = WithFace(townPictures, 1, TravelsSceneWallFaceKind.Flattened);
        var town = townArt.WallFace.Edges;
        Assert.NotNull(town);
        var iceRow = string.Create(CultureInfo.InvariantCulture,
            $"wallsi.png side wall (columns 90-161) flattened by this app by its own edges: the near 0.25 of its " +
            $"length, columns {ice.CutFirst}-{ice.CutLast}, beside its mirror image, once a cell, the sheet's own " +
            $"colors (derived, bmt.travels.wall-face/2; the game draws no flat wall)");
        // Since November 20, 2026 the brick face draws the side wall flattened between its own edges (one period).
        var townRow = string.Create(CultureInfo.InvariantCulture,
            $"wallsr.png side wall (columns {town.FreeFirst}-{town.FreeLast}) flattened by this app between its own " +
            $"edges: one brick period, {town.Period} columns from a joint, color evened, " +
            $"{TravelsSceneSideWall.TilePeriods * TravelsSceneLook.FlatWallRepeat} times a cell (derived, " +
            $"bmt.travels.wall-face/2; the game draws no flat wall)");

        Assert.Equal(iceRow, WallPicture(entry, scene with { Art = iceArt }, element));
        Assert.Equal(WallPictureRow + "; not flattened: " + IceRefusal,
            WallPicture(entry, scene with { Art = WithFace(plain, 2, TravelsSceneWallFaceKind.FlattenedIce) },
                element));
        Assert.Equal(WallPictureRow,
            WallPicture(entry, scene with { Art = WithFace(plain, 2, TravelsSceneWallFaceKind.Cut) }, element));
        Assert.Equal(townRow, WallPicture(entry, scene with { Art = townArt }, element));
        Assert.Equal(TownRow + "; not flattened: " + TownRefusal,
            WallPicture(entry, scene with { Art = WithFace(plain, 1, TravelsSceneWallFaceKind.Flattened) }, element));
    }

    /// <summary>A map's art given a face of a kind through the two seams, whatever the table names.</summary>
    private static TravelsSceneArt WithFace(TravelsViewPictures pictures, int map, TravelsSceneWallFaceKind kind)
    {
        var art = TravelsSceneArt.Cut(pictures, map);
        return art.WithWallFace(TravelsSceneArt.MakeWallFace(pictures, art.Wall, kind));
    }

    /// <summary>The Wall picture row of a scene's Inspection.</summary>
    private static string WallPicture(WorldEntry entry, TravelsWorldSceneResult scene, ulong element)
    {
        var details = TravelsWorldInspection.DescribeSceneElement(entry, scene, element);
        Assert.NotNull(details);
        return Assert.Single(details.Properties, static property => property.Key == "Wall picture").Value;
    }

    /// <summary>
    ///     The game's screen (the Faithful mode and <c>classic screen export</c>) reads no wall face, so it pays no
    ///     flattening: the screen world of the synthetic install places map 2's start, which cuts map 2's art and reads
    ///     its wall height, and the art's face is still not made; reading the art's metrics, as a scene does, makes it.
    ///     Catches an art that makes its face when it is cut.
    /// </summary>
    [Fact]
    public void TheGamesScreen_DoesNotMakeTheWallFace()
    {
        using var install = TravelsSceneTestInstalls.DawnstarDirectory();
        var world = TravelsScreenWorld.Open(TravelsViewGame.Dawnstar.Game, install.Root,
            TestContext.Current.CancellationToken);

        _ = world.Start(2);

        var art = world.Art(2);
        Assert.False(art.IsWallFaceMade, "The screen world's art made its wall face.");
        _ = art.Metrics;
        Assert.True(art.IsWallFaceMade, "Reading the metrics did not make the wall face.");
    }

    /// <summary>A catalog entry by identity.</summary>
    internal static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>A model's faded wall face: the material named after the plain wall face, with " (fog)".</summary>
    internal static ScenePaletteLightProgram FadedWallFace(ModelDocument model)
    {
        var name = model.Materials[TravelsSceneDocuments.WallImage].Name + " (fog)";
        var program = Assert.Single(model.Materials, material => material.Name == name).Source?.PaletteLight;
        Assert.NotNull(program);
        return program;
    }

    /// <summary>The first half of the materials plain, the second programmed, every program naming the environment.</summary>
    private static void AssertDoubled(ModelDocument model, string environment)
    {
        var count = model.Materials.Count;
        Assert.Equal(0, count % 2);
        for (var index = 0; index < count; index++)
        {
            var program = model.Materials[index].Source?.PaletteLight;
            if (index < count / 2)
            {
                Assert.Null(program);
                continue;
            }

            Assert.NotNull(program);
            Assert.Equal(environment, program.Environment);
        }

        Assert.Equal(8, model.LayerSets.Count);
    }
}

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the fade on the retail Stormhold and Dawnstar JARs: each sheet's
///     levels against the ratios measured on 2026-11-16 (TRAVELS-3D d9/MEASURE.md section 5: Stormhold 0.82 and 0.56,
///     Dawnstar's ice 0.81 and 0.63, its town brick 0.97 and 0.69, against the reference tile's brightness 135.8,
///     126.9 and 110.1), the wall face's P, one environment within Shared's bounds, every picture faded, and the map 2
///     model validating against it.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsWorldFadeRetailTests
{
    private const string MapTwo = "travels/dungeon/2";

    private const string MapOne = "travels/dungeon/1";

    /// <summary>
    ///     The retail sheets' shades, the fade's one environment and the map 2 model (see the type remarks). The
    ///     measured ratios are two-digit means of an independent reader, so the levels are held within 0.02 and the
    ///     reference brightness within 1.0. The four-digit levels beside them were worked outside this code on
    ///     2026-11-16, from the same pictures by the rule of <see cref="TravelsSceneShade" />'s remarks (every row of
    ///     a piece's columns, opaque pixels only), and are held within 0.0005: a reader that takes other columns or
    ///     rows moves them.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetailSheets_FadeByTheirMeasuredRatios(bool dawnstar)
    {
        var token = TestContext.Current.CancellationToken;
        var root = Root(dawnstar);
        await using var source = TravelsWorldSource.Open(
            dawnstar ? TravelsWorldGame.Dawnstar : TravelsWorldGame.Stormhold, root);
        var published = new List<ScenePaletteLightEnvironment>();
        source.AttachPaletteLights(published.Add);
        var catalog = await source.LoadCatalogResultAsync(token);

        var dungeon = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog.Catalog, MapTwo),
            token);
        var hub = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog.Catalog, MapOne), token);

        Assert.NotNull(dungeon);
        Assert.NotNull(hub);
        Assert.Null(dungeon.FadeRefusal);
        Assert.NotNull(dungeon.Shade);
        Assert.NotNull(hub.Shade);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"dungeon {dungeon.Shade.Sheet}: levels {dungeon.Shade.MiddleLevel:0.######} " +
            $"{dungeon.Shade.FarLevel:0.######}, P {dungeon.Shade.WallFacePicture:0.######}, divisor " +
            $"{dungeon.Shade.WallFaceDivisor:0.######}; hub {hub.Shade.Sheet}: levels " +
            $"{hub.Shade.MiddleLevel:0.######} {hub.Shade.FarLevel:0.######}, P " +
            $"{hub.Shade.WallFacePicture:0.######}, divisor {hub.Shade.WallFaceDivisor:0.######}"));
        var environment = Assert.Single(published);
        // The counts of tables and images follow the install's card pictures and are not pinned: the bound is what
        // the fade needs (the first opt-in run, 2026-11-16, held it on both retail JARs).
        Assert.NotEmpty(environment.Tables);
        // Every table holds one row per 4 units of depth from the eye to the first wholly black row under the
        // camera's lens: ceil(1069.2411 / 4) + 1 = 269 (rule /1: 181).
        Assert.All(environment.Tables, static table => Assert.Equal(269, table.Rows));
        Assert.True(environment.Tables.Sum(static table => (long)table.Content.ByteLength) <=
                    ScenePaletteLightEnvironment.MaximumTableBytes);
        // Every retail picture palettizes: both lists were empty on the first opt-in run and must stay so.
        Assert.Empty(dungeon.Unfaded);
        Assert.Empty(hub.Unfaded);

        if (dawnstar)
        {
            // Ice: B1 126.9, 0.81, 0.63 (Measured). The wall face is the ice side wall flattened by its own edges, the
            // tile followed by its mirror image: P 1.224617 over the picture drawn, worked outside this code by the ice
            // rule's reference script (TRAVELS-3D/walltex/ice-003/ice.txt line 31), and not applied: the face is its
            // own brightness reference, so its factor's divisor is 1 (TRAVELS-3D/walltex/design/RULINGS.md 8.2).
            AssertShade(dungeon.Shade, "wallsi.png", 126.9, 0.81, 0.63);
            Assert.True(dungeon.Shade.WallFaceIsOwnReference, "The ice face is not its own brightness reference.");
            Assert.Equal(1.0, dungeon.Shade.WallFaceDivisor);
            // Worked outside this code: columns 0-35, 36-71 and 72-89 give 126.907, 103.074 and 79.944.
            AssertLevels(dungeon.Shade, 0.8122, 0.6299, 1.224617);
            // Town brick: B1 110.1, 0.97, 0.69 (Measured). The wall face is the side wall flattened and evened toward
            // B1; a brick face is not its own reference, so its divisor is P. Since November 20, 2026 the face draws the side
            // wall flattened by its own edges (TravelsSceneEdgeWall, one period): P 1.04891 is this code's own output for it
            // since recipe /2 of November 29, 2026 (1.17104 under recipe /1, which raised every column's mean to the target), pinned so
            // that a change shows (the one-period tile's P 1.0045, worked outside this code by the wall tile design's
            // script, TRAVELS-3D/walltex/sr-003/sr2.txt line 98, stays checked in TravelsSceneSideWallRetailTests).
            AssertShade(hub.Shade, "wallsr.png", 110.1, 0.97, 0.69);
            Assert.Equal(hub.Shade.WallFacePicture, hub.Shade.WallFaceDivisor);
            // Worked outside this code: 110.072, 106.790 and 75.451.
            AssertLevels(hub.Shade, 0.9702, 0.6855, 1.04891);
        }
        else
        {
            // Stormhold: B1 135.8, 0.82, 0.56 (Measured). Since November 18, 2026 the wall face is the side wall
            // flattened and evened toward B1; a brick face is not its own reference, so its divisor is P. Since
            // November 20, 2026 the face draws the side wall flattened by its own edges: P 0.866794 is this code's own output
            // for it since recipe /2 of November 29, 2026 (0.990588 under recipe /1, which raised every column's mean to the target), pinned so
            // that a change shows (the one-period tile's P 1.0036, worked outside this code by the wall tile design's
            // script, TRAVELS-3D/walltex/sr-003/sr2.txt line 48, stays checked in TravelsSceneSideWallRetailTests).
            AssertShade(dungeon.Shade, "newwallsnok.png", 135.8, 0.82, 0.56);
            Assert.Equal(0.866794, dungeon.Shade.WallFacePicture, 1e-5);
            Assert.Equal(dungeon.Shade.WallFacePicture, dungeon.Shade.WallFaceDivisor);
            Assert.Same(dungeon.Shade, hub.Shade);
            // Worked outside this code: columns 18-35, 36-53 and 54-71 give 135.789, 109.596 and 76.249.
            AssertLevels(dungeon.Shade, 0.8071, 0.5615, 0.866794);
        }

        var model = await source.LoadModelAsync(MapTwo, token);
        Assert.NotNull(model);
        ScenePaletteLightValidation.Validate(model, id => id == environment.Id ? environment : null);
        Assert.Single(published);
    }

    /// <summary>A shade's sheet, reference brightness (within 1.0) and levels (within 0.02).</summary>
    private static void AssertShade(TravelsSceneShade shade, string sheet, double reference, double middle,
        double far)
    {
        Assert.Equal(sheet, shade.Sheet);
        Assert.Equal(reference, shade.Reference, 1.0);
        Assert.Equal(middle, shade.MiddleLevel, 0.02);
        Assert.Equal(far, shade.FarLevel, 0.02);
    }

    /// <summary>A shade's two levels and its wall face's P against values worked outside this code.</summary>
    private static void AssertLevels(TravelsSceneShade shade, double middle, double far, double picture)
    {
        Assert.Equal(middle, shade.MiddleLevel, 0.0005);
        Assert.Equal(far, shade.FarLevel, 0.0005);
        Assert.Equal(picture, shade.WallFacePicture, 0.0005);
    }

    /// <summary>The retail JAR of a game; skips when the opt-in is off or the JAR is not staged.</summary>
    private static string Root(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = dawnstar ? RealAssetPaths.Travels.DawnstarJar() : RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        return jar;
    }
}
