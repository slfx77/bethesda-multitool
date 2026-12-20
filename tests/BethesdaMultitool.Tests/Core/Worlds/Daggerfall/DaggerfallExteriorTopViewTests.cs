using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The textured top view of a Daggerfall exterior (<see cref="DaggerfallExteriorTopView" />) on the synthetic install's
///     Test City (<see cref="DaggerfallWorldTestData" />: 2 x 2 blocks, three resolved, one missing): the map's layers and
///     their default visibility (owner call O-1), the ladder, the agreement of the top view with the 3D view (the same
///     scene instances and the same model read, review DR-S9), and the tile route.
/// </summary>
public sealed class DaggerfallExteriorTopViewTests
{
    private const string CityExterior = "daggerfall/location/17/1/exterior";

    /// <summary>The layers with PAL.RAW and a town automap location (byte 105 = 0), in drawing order.</summary>
    private static readonly string[] LayersWithGameColors =
    [
        DaggerfallExteriorTopView.TopLayerId, DaggerfallExteriorMapBuilder.AutomapLayerId,
        DaggerfallExteriorMapBuilder.GameColorsLayerId, DaggerfallExteriorMapBuilder.BlocksLayerId,
        DaggerfallExteriorMapBuilder.BuildingsLayerId
    ];

    /// <summary>
    ///     With PAL.RAW the map opens on the top view: it is first and visible with a tile source and no raster, both automaps
    ///     are hidden (one click away), and the game automap keeps superseding the diagnostic one while it is shown; the top
    ///     view supersedes the building dots (owner's note, 2026-11-23: it draws the buildings' models). ⚠ Near misses: the
    ///     visibilities before the top view package (the game automap visible, no top view) and the top view before
    ///     TOPVIEW-DOTS-1 (superseding nothing).
    /// </summary>
    [Fact]
    public async Task ExteriorMap_TopViewIsTheDefault()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallWorldTestData.PalRaw());
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var layers = map.Document.Layers;
        Assert.Equal(LayersWithGameColors, layers.Select(static layer => layer.Id));
        Assert.Equal(DaggerfallExteriorTopView.TopLayerLabel, layers[0].Label);
        Assert.IsType<TopDownTileSource>(layers[0].TileSource);
        Assert.Empty(layers[0].Rasters);
        Assert.Equal(new[] { true, false, false, true, true }, layers.Select(static layer => layer.Visible));
        Assert.Equal(new[] { DaggerfallExteriorMapBuilder.AutomapLayerId },
            Layer(layers, DaggerfallExteriorMapBuilder.GameColorsLayerId).SupersedesLayerIds);
        Assert.Equal(new[] { DaggerfallExteriorMapBuilder.BuildingsLayerId }, layers[0].SupersedesLayerIds);
        Assert.All(layers, static layer => Assert.Null(layer.ExclusiveGroupId));
    }

    /// <summary>
    ///     The ladder is the map's default frame (the grid padded by 256: (-256, -4,352, 8,704, 8,704)) in 256-unit tiles, 64
    ///     pixels a tile at the finest of its 7 levels, one pixel an automap pixel (64 units) at level 4. ⚠ Near miss: the
    ///     grid-corner ladder (0, -4,096, 8,192, 8,192), which leaves the ground's one-unit spill south of row 0 outside.
    /// </summary>
    [Fact]
    public async Task ExteriorTopView_LadderIsTheDefaultFrame()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var level = await source.LoadExteriorAsync(CityExterior, token);
        Assert.NotNull(level);

        var ladder = DaggerfallExteriorTopView.Ladder(level.Layout);

        Assert.Equal(new MapRectangle(-256, -4352, 8704, 8704), ladder.Bounds);
        Assert.Equal(DaggerfallExteriorMapBuilder.DefaultFrame(level.Layout), ladder.Bounds);
        Assert.NotEqual(DaggerfallExteriorFrame.AutomapBounds(2, 2), ladder.Bounds);
        Assert.Equal(7, ladder.LevelCount);
        Assert.Equal(0.25, ladder.FinestPixelsPerUnit);
        Assert.Equal(1.0 / 64, ladder.PixelsPerUnit(4));
        Assert.True(DaggerfallExteriorTopView.Offers(level));
    }

    /// <summary>
    ///     The top view walks the 3D view's own scene (review DR-S9): its instances are the exterior scene's, element, key
    ///     and transform, and the set built through the source's top-view route equals, census and pixels, a set built over
    ///     the 3D scene document with the 3D view's own model read (the content provider). Three instances, none failed.
    /// </summary>
    [Fact]
    public async Task ExteriorTopView_IsTheThreeDimensionalScene()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
        var scene = await source.LoadExteriorSceneAsync(entry, token);
        var level = await source.LoadExteriorAsync(CityExterior, token);
        Assert.NotNull(scene);
        Assert.NotNull(level);

        Assert.Equal(scene.Document.Instances, DaggerfallExteriorTopView.Scene(level, source.Content).Instances);
        var picture = Assert.Single(await source.BuildTopViewsAsync(entry, token));
        var threeDimensional = await WorldTopDown.BuildAsync(scene.Document, source.Content.LoadModelAsync,
            DaggerfallExteriorTopView.Options(level.Layout), token);

        var set = picture.CreateSet(token);
        Assert.Equal(DaggerfallExteriorTopView.TopLayerId, picture.LayerId);
        Assert.True(picture.IsDefault);
        Assert.Equal(3, set.Census.Instances);
        Assert.Empty(set.Census.FailedInstances);
        Assert.Equal(threeDimensional.Census.TrianglesKept, set.Census.TrianglesKept);
        Assert.Equal(threeDimensional.Census.Materials.Keys.Order(StringComparer.Ordinal),
            set.Census.Materials.Keys.Order(StringComparer.Ordinal));
        var width = set.Ladder.PixelWidth(4);
        var height = set.Ladder.PixelHeight(4);
        Assert.Equal(TopDownRasterizer.Render(threeDimensional, 4, 0, 0, width, height, token),
            TopDownRasterizer.Render(set, 4, 0, 0, width, height, token));
        Assert.Equal(0L, set.Census.TrianglesOutsideLadder);
    }

    /// <summary>
    ///     The map's top-view layer streams the same set: its tile at level 6 (one pixel a ground tile) is, byte for byte, the
    ///     rasterizer's premultiplied render of the CLI's set over the tile's rectangle.
    /// </summary>
    [Fact]
    public async Task ExteriorTopView_TileIsTheSet()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var tiles = Assert.IsType<TopDownTileSource>(map.Document.Layers[0].TileSource);

        var raster = await tiles.LoadTileAsync(new MapTileKey(6, 0, 0), token);

        Assert.Equal(MapTileSourceState.Ready, tiles.State);
        var set = Assert.Single(await source.BuildTopViewsAsync(entry, token)).CreateSet(token);
        if (raster is null)
        {
            // An empty tile (nothing drawn) is not published; the set must then render nothing there either.
            Assert.All(TopDownRasterizer.Render(set, 6, 0, 0, set.Ladder.PixelWidth(6), set.Ladder.PixelHeight(6), token)
                .Where(static (_, index) => index % 4 == 3), static alpha => Assert.Equal(0, alpha));
            return;
        }

        Assert.Equal(MapRasterAlpha.Premultiplied, raster.Alpha);
        Assert.Equal(TopDownRasterizer.Render(set, 6, 0, 0, raster.Image.Width, raster.Image.Height, token),
            raster.Image.Pixels.ToArray());
    }

    /// <summary>
    ///     Row 0 is south (RE-30: block (row, column) at composed automap row h - 1 - row): Test City's one missing block,
    ///     TVRNGL03 at slot 3 (row 1, column 1), leaves the north-east square (4,096 to 8,192 east, -4,096 to 0 north) empty
    ///     in the top view while the other three squares draw. ⚠ Near misses: rows not inverted put the hole in the
    ///     south-east square, (6,144, 2,048); columns mirrored put it in the north-west one, (2,048, -2,048).
    /// </summary>
    [Fact]
    public async Task ExteriorTopView_RowZeroIsSouth()
    {
        var set = await CitySetAsync(null);

        Assert.Null(set.TopAt(new MapPoint(6144, -2048)));
        Assert.NotNull(set.TopAt(new MapPoint(6144, 2048)));
        Assert.NotNull(set.TopAt(new MapPoint(2048, -2048)));
        Assert.NotNull(set.TopAt(new MapPoint(2048, 2048)));
    }

    /// <summary>
    ///     The ground FALL.EXE leaves to the terrain draws nothing (approximation A-T3: the exterior entry has no terrain):
    ///     RESIAA07 storing tile 0xFF and tile 0x38 (record 56, past the ground set's 56 records) loses exactly those two
    ///     tiles, four triangles, against the same city with every tile 0. ⚠ Near miss: a rule that leaves only 0xFF to the
    ///     terrain draws the 0x38 tile (two triangles fewer), the clause no retail tile witnesses (verifier integration-6).
    /// </summary>
    [Fact]
    public async Task ExteriorTopView_TerrainTilesAreHoles()
    {
        var full = await CitySetAsync(null);
        var holes = await CitySetAsync([(0, 0, 0xFF), (0, 1, 0x38)]);

        Assert.Empty(holes.Census.FailedInstances);
        Assert.Equal(4L, full.Census.TrianglesKept - holes.Census.TrianglesKept);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExteriorTopView_ReportsMissingAssetsOnlyWhenNothingCanBeDrawn(bool missingAssets, bool otherBlocks)
    {
        using var install = DaggerfallWorldTestData.CreateInstall(wilderness: true);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var level = await source.LoadExteriorAsync(CityExterior, token);
        Assert.NotNull(level);
        SceneDiagnostic[] diagnostics = missingAssets
            ? [DaggerfallSceneDiagnostics.Create(DaggerfallRmbSceneDiagnostics.GroundUnresolved,
                    "Ground archive TEXTURE.303 was not found."),
                DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.MeshUnresolved,
                    "ARCH3D mesh 42000 could not be resolved.")]
            : [];
        var empty = new ModelDocument("fixture", "Empty block", [new SceneDefinition("Exterior", [])], [], [],
            diagnostics: diagnostics);
        var emptyKey = DaggerfallExteriorTopView.Scene(level, source.Content).Instances[0].ModelKey;

        Task<TopDownSurfaceSet> Build() => DaggerfallExteriorTopView.BuildAsync(level, source.Content,
            (key, readToken) => otherBlocks && key != emptyKey
                ? source.LoadModelAsync(key, readToken)
                : ValueTask.FromResult<ModelDocument?>(empty), token);

        if (missingAssets && !otherBlocks)
        {
            var error = await Assert.ThrowsAsync<InvalidDataException>(Build);
            Assert.Contains("TEXTURE.303", error.Message, StringComparison.Ordinal);
            Assert.Contains("42000", error.Message, StringComparison.Ordinal);
            return;
        }

        var surface = await Build();
        Assert.Equal(otherBlocks, surface.Census.TrianglesKept > 0);
        Assert.Empty(surface.Census.FailedInstances);
    }

    /// <summary>Test City's top-view set from an install with the wilderness's texture sets and RESIAA07's ground bytes.</summary>
    private static async Task<TopDownSurfaceSet> CitySetAsync(IReadOnlyList<(int Row, int Column, byte Tile)>? ground)
    {
        using var install = DaggerfallWorldTestData.CreateInstall(wilderness: true, residenceGround: ground);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
        return Assert.Single(await source.BuildTopViewsAsync(entry, token)).CreateSet(token);
    }

    private static MapLayer Layer(IReadOnlyList<MapLayer> layers, string id)
    {
        return Assert.Single(layers, layer => layer.Id == id);
    }
}
