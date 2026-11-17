using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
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

    private const string FogRow =
        "a fade to black with depth from the eye, fitted to how wallsi.png darkens its far walls: full to 288 units, " +
        "0.8 at 432, 0.5 at 576, black from 720 (derived, bmt.travels.distance-fade/1; not the game's: it has no " +
        "fog); the Fog switch under Game's frame turns it off";

    private const string WallPictureRow =
        "wallsi.png columns 72 to 89, rows 30 to 93: the front face 4 cells ahead, repeated 4 times a cell (derived, " +
        "bmt.travels.wall-face/1)";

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
        Assert.Contains(new KeyValuePair<string, string>("Wall picture", WallPictureRow), details.Properties);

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
        var environment = Assert.Single(published);
        // The counts of tables and images follow the install's card pictures and are not pinned: the bound is what
        // the fade needs (the first opt-in run, 2026-11-16, held it on both retail JARs).
        Assert.NotEmpty(environment.Tables);
        Assert.True(environment.Tables.Sum(static table => (long)table.Content.ByteLength) <=
                    ScenePaletteLightEnvironment.MaximumTableBytes);
        // Every retail picture palettizes: both lists were empty on the first opt-in run and must stay so.
        Assert.Empty(dungeon.Unfaded);
        Assert.Empty(hub.Unfaded);

        if (dawnstar)
        {
            // Ice: B1 126.9, 0.81, 0.63 (Measured); the wall face is every opaque pixel of piece 3, so P = B3 / B1.
            AssertShade(dungeon.Shade, "wallsi.png", 126.9, 0.81, 0.63);
            Assert.Equal(dungeon.Shade.FarLevel, dungeon.Shade.WallFacePicture, 1e-12);
            // Worked outside this code: columns 0-35, 36-71 and 72-89 give 126.907, 103.074 and 79.944.
            AssertLevels(dungeon.Shade, 0.8122, 0.6299, 0.6299);
            // Town brick: B1 110.1, 0.97, 0.69 (Measured); the face leaves out x 72's row 24, so P is about B3 / B1.
            AssertShade(hub.Shade, "wallsr.png", 110.1, 0.97, 0.69);
            Assert.Equal(hub.Shade.FarLevel, hub.Shade.WallFacePicture, 0.02);
            // Worked outside this code: 110.072, 106.790 and 75.451; the face (1,152 of the 1,153 pixels) 75.447.
            AssertLevels(hub.Shade, 0.9702, 0.6855, 0.6854);
        }
        else
        {
            // Stormhold: B1 135.8, 0.82, 0.56 (Measured); the wall face is the reference tile itself, P = 1.
            AssertShade(dungeon.Shade, "newwallsnok.png", 135.8, 0.82, 0.56);
            Assert.Equal(1.0, dungeon.Shade.WallFacePicture, 1e-12);
            Assert.Same(dungeon.Shade, hub.Shade);
            // Worked outside this code: columns 18-35, 36-53 and 54-71 give 135.789, 109.596 and 76.249.
            AssertLevels(dungeon.Shade, 0.8071, 0.5615, 1.0);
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
