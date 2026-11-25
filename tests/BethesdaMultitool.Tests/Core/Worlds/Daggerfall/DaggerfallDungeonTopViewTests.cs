using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The textured top views of a Daggerfall dungeon (<see cref="DaggerfallDungeonTopView" />) on the synthetic install's
///     Test Hold (<see cref="DaggerfallWorldTestData" />: N0000000.RDB at grid (0, 0) with the start flag, W0000001.RDB at
///     (1, -1), the absent N0000099.RDB at (0, 1); every model the one-block-unit square ARCH3D 5090 at height 0, the start
///     marker at stored y -64, height 64): the layers, their exclusive group and default (owner call O-2), the storeys, the
///     start storey's rule (review DR-S5), the cut lattice (review DR-N7), the editor set, and the registration with the block
///     grid, which no retail statistic can discriminate (verifier V-4), so it is pinned here.
/// </summary>
public sealed class DaggerfallDungeonTopViewTests
{
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";

    /// <summary>The dungeon map's layers, in drawing order: "All", storeys -1 and 0, then the existing four.</summary>
    private static readonly string[] Layers =
    [
        DaggerfallDungeonTopView.AllLayerId, "daggerfall.dungeon.top.storey.-1", "daggerfall.dungeon.top.storey.0",
        DaggerfallDungeonMapBuilder.BlocksLayerId, DaggerfallDungeonMapBuilder.DrawnObjectsLayerId,
        DaggerfallDungeonMapBuilder.ObjectsLayerId, DaggerfallDungeonMapBuilder.StartLayerId
    ];

    /// <summary>
    ///     Test Hold's map: "All" and one slice per offered storey (the models' storey 0 and the one below it), each with a
    ///     tile source, all in one exclusive group, exactly one visible, the start storey's (0); then blocks, objects and
    ///     start, in no group. The map's bounds hold the ladder (the block squares padded by 512). ⚠ Near misses: no group
    ///     (two rasters shown at once) and "All" as the default.
    /// </summary>
    [Fact]
    public async Task DungeonMap_TopViewLayersAreExclusive_AndOpenOnTheStartStorey()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var layers = map.Document.Layers;
        Assert.Equal(Layers, layers.Select(static layer => layer.Id));
        var tops = layers.Take(3).ToList();
        Assert.All(tops, static layer => Assert.Equal(DaggerfallDungeonTopView.ExclusiveGroupId, layer.ExclusiveGroupId));
        Assert.All(tops, static layer => Assert.IsType<TopDownTileSource>(layer.TileSource));
        Assert.Equal(new[] { false, false, true }, tops.Select(static layer => layer.Visible));
        Assert.All(layers.Skip(3), static layer => Assert.Null(layer.ExclusiveGroupId));
        Assert.Equal("Top view (textures), up to storey 0 (below height 256)", tops[2].Label);
        var ladder = new MapRectangle(-512, -2560, 5120, 7168);
        Assert.True(map.Document.Bounds.Contains(new MapPoint(ladder.X, ladder.Y)));
        Assert.True(map.Document.Bounds.Contains(new MapPoint(ladder.X + ladder.Width, ladder.Y + ladder.Height)));
    }

    /// <summary>
    ///     The storeys come from the drawn models' heights (no mesh read): every model sits at height 0, storey 0, so the map
    ///     offers -1 and 0; the start marker's height 64 is storey 0. Without the marker the start storey is null and the map
    ///     opens on "All" (review DR-S5). ⚠ Near miss: the block-center fallback's height 0 would name storey 0.
    /// </summary>
    [Fact]
    public async Task DungeonTopView_StoreysAndTheStartStoreyNeedTheMarker()
    {
        var token = TestContext.Current.CancellationToken;
        using (var install = DaggerfallWorldTestData.CreateInstall())
        {
            await using var source = DaggerfallWorldSource.Open(install.Root);
            await source.LoadCatalogAsync(token);
            var level = await source.LoadLevelAsync(HoldDungeon, token);
            Assert.NotNull(level);

            var storeys = DaggerfallDungeonTopView.Storeys(level);

            Assert.Equal(new[] { -1, 0 }, storeys.Offered);
            Assert.Equal(0, storeys.Start);
            Assert.Null(storeys.CappedReason);
        }

        using (var install = DaggerfallWorldTestData.CreateInstall(startMarker: false))
        {
            await using var source = DaggerfallWorldSource.Open(install.Root);
            var catalog = await source.LoadCatalogAsync(token);
            var level = await source.LoadLevelAsync(HoldDungeon, token);
            Assert.NotNull(level);
            Assert.Equal(DaggerfallDungeonStartKind.BlockCenter, DaggerfallDungeonSceneBuilder.Start(level).Kind);

            Assert.Null(DaggerfallDungeonTopView.StartStorey(level));
            Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            Assert.True(Assert.Single(map.Document.Layers,
                static layer => layer.Id == DaggerfallDungeonTopView.AllLayerId).Visible);
        }
    }

    /// <summary>
    ///     ⚑ Storeys from object heights, the height sign and the cut's document units, on geometry above height 0 (package
    ///     review PB-S2): two more models in N0000000, at height 300 (stored y -300, storey 1) and 700 (stored y -700,
    ///     storey 2), make the map offer storeys -1 to 2, the start storey still 0. At the height-300 model's square, slice
    ///     0 (cut 256 x 255.5 document units) shows nothing and slice 1 (256 x 511.5) shows it; at the height-700 model's,
    ///     only slice 2 and "All" show it. ⚠ Near misses: the height read with the stored sign (storeys -3 to 0 offered);
    ///     a cut that lost its 256 factor (slice 1 cut at 511.5 document units, below the height-300 model's 76,800, so
    ///     slice 1 shows nothing there); an inclusive or off-by-one storey (slice 0 shows the height-300 model).
    /// </summary>
    [Fact]
    public async Task DungeonTopView_StoreysFromObjectHeights_CutInDocumentUnits()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(holdModels: [(1500, -300, 1500), (1700, -700, 1700)]);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
        var level = await source.LoadLevelAsync(HoldDungeon, token);
        Assert.NotNull(level);

        var storeys = DaggerfallDungeonTopView.Storeys(level);
        var pictures = await source.BuildTopViewsAsync(entry, token);

        Assert.Equal(new[] { -1, 0, 1, 2 }, storeys.Offered);
        Assert.Equal(0, storeys.Start);
        Assert.Null(storeys.CappedReason);
        Assert.Equal(new int?[] { null, -1, 0, 1, 2 }, pictures.Select(static picture => picture.Storey));
        var low = DaggerfallWorldFrame.DungeonPoint(1500, 1500, 0, 0);
        var high = DaggerfallWorldFrame.DungeonPoint(1700, 1700, 0, 0);
        var atLow = new MapPoint(low.X + 0.5, low.Y - 0.5);
        var atHigh = new MapPoint(high.X + 0.5, high.Y - 0.5);
        var all = pictures[0].CreateSet(token);
        var storey0 = pictures[2].CreateSet(token);
        var storey1 = pictures[3].CreateSet(token);
        var storey2 = pictures[4].CreateSet(token);
        Assert.NotNull(all.TopAt(atLow));
        Assert.NotNull(all.TopAt(atHigh));
        Assert.Null(storey0.TopAt(atLow));
        Assert.NotNull(storey1.TopAt(atLow));
        Assert.Null(storey1.TopAt(atHigh));
        Assert.NotNull(storey2.TopAt(atHigh));
        Assert.True(storey0.Census.TrianglesAboveCut > 0);
    }

    /// <summary>
    ///     A span over <see cref="DaggerfallDungeonTopView.MaximumStoreyLayers" /> storeys offers only the start storey and
    ///     says why (package review PB-S2): one more model at height 18,000 (stored y -18,000, storey 70) makes the span -1
    ///     to 70, 72 storeys, so the map offers "All" and storey 0 alone. ⚠ Near miss: offering every storey of the span
    ///     (72 slice layers, past the cap).
    /// </summary>
    [Fact]
    public async Task DungeonTopView_SpanOverTheCap_OffersOnlyTheStartStorey()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(holdModels: [(1500, -18000, 1500)]);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
        var level = await source.LoadLevelAsync(HoldDungeon, token);
        Assert.NotNull(level);

        var storeys = DaggerfallDungeonTopView.Storeys(level);
        var map = await source.LoadMapAsync(entry, token);

        Assert.Equal(new[] { 0 }, storeys.Offered);
        Assert.Equal(0, storeys.Start);
        Assert.NotNull(storeys.CappedReason);
        Assert.Contains("72 storeys (-1 to 70)", storeys.CappedReason, StringComparison.Ordinal);
        Assert.NotNull(map);
        Assert.Equal(new[] { DaggerfallDungeonTopView.AllLayerId, "daggerfall.dungeon.top.storey.0" },
            map.Document.Layers.Where(static layer => layer.ExclusiveGroupId == DaggerfallDungeonTopView.ExclusiveGroupId)
                .Select(static layer => layer.Id));
    }

    /// <summary>
    ///     The storey lattice and its cut (review DR-N7): storey = floor(height / 256), so -0.5 is storey -1 and 256 storey 1;
    ///     slice k keeps what lies below 256 (k + 1) - 0.5 block units, 256 document units a block unit. ⚠ Near miss: a cut at
    ///     256 (k + 1) itself, on the lattice line.
    /// </summary>
    [Fact]
    public void Storey_LatticeAndCut()
    {
        Assert.Equal(-1, DaggerfallDungeonTopView.StoreyOf(-0.5));
        Assert.Equal(0, DaggerfallDungeonTopView.StoreyOf(0));
        Assert.Equal(0, DaggerfallDungeonTopView.StoreyOf(255.9));
        Assert.Equal(1, DaggerfallDungeonTopView.StoreyOf(256));
        Assert.Equal(256 * 255.5, DaggerfallDungeonTopView.Cut(0));
        Assert.Equal(256 * -256.5, DaggerfallDungeonTopView.Cut(-2));
        Assert.NotEqual(256 * 256.0, DaggerfallDungeonTopView.Cut(0));
        Assert.Equal("daggerfall.dungeon.top.storey.-2", DaggerfallDungeonTopView.StoreyLayerId(-2));
    }

    /// <summary>
    ///     The top view walks the 3D view's own scene (review DR-S9): its instances are the dungeon scene's (one identity
    ///     instance of the composed geometry), and its "All" set equals, census and pixels, a set built over the 3D scene
    ///     document with the 3D view's own model read (the content provider).
    /// </summary>
    [Fact]
    public async Task DungeonTopView_IsTheThreeDimensionalScene()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        var level = await source.LoadLevelAsync(HoldDungeon, token);
        Assert.NotNull(scene);
        Assert.NotNull(level);
        var ladder = DaggerfallDungeonTopView.Ladder(level);
        Assert.NotNull(ladder);

        Assert.Equal(scene.Document.Instances, DaggerfallDungeonTopView.Scene(level, source.Content).Instances);
        var all = (await source.BuildTopViewsAsync(entry, token))[0].CreateSet(token);
        var threeDimensional = await WorldTopDown.BuildAsync(scene.Document, source.Content.LoadModelAsync,
            DaggerfallDungeonTopView.Options(ladder), token);

        Assert.Equal(1, all.Census.Instances);
        Assert.Equal(threeDimensional.Census.TrianglesKept, all.Census.TrianglesKept);
        var width = all.Ladder.PixelWidth(5);
        var height = all.Ladder.PixelHeight(5);
        Assert.Equal(TopDownRasterizer.Render(threeDimensional, 5, 0, 0, width, height, token),
            TopDownRasterizer.Render(all, 5, 0, 0, width, height, token));
    }

    /// <summary>
    ///     The top view hides the editor set as the 3D default does: built over the 3D scene with the adapter's hidden sets,
    ///     it lacks exactly the two triangles of W0000001's list-2 square (a list FALL.EXE never loads); built with nothing
    ///     hidden (the flats laid flat in both), it holds them. ⚠ Near miss: <c>scene.editor</c> shown.
    /// </summary>
    [Fact]
    public async Task DungeonTopView_HidesTheEditorSet()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var level = await source.LoadLevelAsync(HoldDungeon, token);
        Assert.NotNull(level);
        var ladder = DaggerfallDungeonTopView.Ladder(level);
        Assert.NotNull(ladder);
        var scene = DaggerfallDungeonTopView.Scene(level, source.Content);

        var hidden = await WorldTopDown.BuildAsync(scene, source.Content.LoadModelAsync,
            DaggerfallDungeonTopView.Options(ladder), token);
        var shown = await WorldTopDown.BuildAsync(scene, source.Content.LoadModelAsync,
            DaggerfallDungeonTopView.Options(ladder) with { HiddenLayerSets = new HashSet<string>() }, token);

        Assert.Empty(hidden.Census.FailedInstances);
        Assert.Equal(2L, shown.Census.TrianglesKept - hidden.Census.TrianglesKept);
        Assert.Equal(0L, hidden.Census.TrianglesOutsideLadder);
    }

    /// <summary>
    ///     ⚑ The top view registers with the block grid by code (RE-26: <see cref="DaggerfallWorldFrame.DungeonPoint" /> and
    ///     <see cref="DaggerfallWorldFrame.BlockBounds" /> in one frame; verifier V-4: no retail statistic tells the grid's
    ///     orientation apart). W0000001's action model at block (200, 0, 1,900) in the slot at grid (1, -1), unrotated, is
    ///     the square from its map point (2,248, 2,196) one block unit east and one north: the "All" set's top there is a
    ///     surface inside BlockBounds(1, -1), while the x-flipped, z-flipped and transposed grid positions show nothing.
    /// </summary>
    [Fact]
    public async Task DungeonTopView_RegistersWithTheBlockGrid()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));

        var pictures = await source.BuildTopViewsAsync(entry, token);

        Assert.Equal(new[] { DaggerfallDungeonTopView.AllLayerId, "daggerfall.dungeon.top.storey.-1",
            "daggerfall.dungeon.top.storey.0" }, pictures.Select(static picture => picture.LayerId));
        Assert.Equal(new[] { false, false, true }, pictures.Select(static picture => picture.IsDefault));
        var all = pictures[0].CreateSet(token);
        var origin = DaggerfallWorldFrame.DungeonPoint(200, 1900, 1, -1);
        Assert.Equal(new MapPoint(2248, 2196), origin);
        var point = new MapPoint(origin.X + 0.5, origin.Y - 0.5);
        Assert.NotNull(all.TopAt(point));
        Assert.True(DaggerfallWorldFrame.BlockBounds(1, -1).Contains(point));
        var flippedX = DaggerfallWorldFrame.DungeonPoint(200, 1900, -1, -1);
        var flippedZ = DaggerfallWorldFrame.DungeonPoint(200, 1900, 1, 1);
        Assert.Null(all.TopAt(new MapPoint(flippedX.X + 0.5, flippedX.Y - 0.5)));
        Assert.Null(all.TopAt(new MapPoint(flippedZ.X + 0.5, flippedZ.Y - 0.5)));
        Assert.Null(all.TopAt(new MapPoint(point.Y, point.X)));
        Assert.Null(pictures[1].CreateSet(token).TopAt(point));
        Assert.NotNull(pictures[2].CreateSet(token).TopAt(point));
    }
}
