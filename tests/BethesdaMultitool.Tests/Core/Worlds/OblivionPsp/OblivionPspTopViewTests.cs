using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP top view (psp-map-and-picking design R5 and R6; <see cref="OblivionPspTopView" />): the ladder, the
///     map's two pictures in one exclusive group, what the surfaces keep and hide over the synthetic Shelf zone
///     (<see cref="OblivionPspWorldInstancesTestData" />), and the lazy build.
/// </summary>
public sealed class OblivionPspTopViewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The ladder: 64 pixels a unit halved while the finest level passes 8,192^2 samples, levels down to one 512-pixel
    ///     tile, from the footprint's corner. Footprints 86.8 x 106.6 give (64, 5 levels), 54.9 x 26.6 (64, 4), 380 x 320.1
    ///     (16, 5), 8 x 4 (64, 1). A world narrower than the frame's minimum side starts at the widened footprint's corner
    ///     (design review S-8): 0.5 x 0.5 at the origin widens to x and z -0.25 to 0.75. Near misses: a fixed 64 pixels a
    ///     unit gives RhaltaOb_7's 498,312,969 samples, above the budget; an origin at the world's lower corner, (0, 0),
    ///     misplaces the widened footprint by a quarter unit.
    /// </summary>
    [Fact]
    public void Ladder_FollowsTheSampleBudget()
    {
        AssertLadder(new MapRectangle(0, 0, 86.8, 106.6), 64, 5);
        AssertLadder(new MapRectangle(0, 0, 54.9, 26.6), 64, 4);
        AssertLadder(new MapRectangle(0, 0, 380, 320.1), 16, 5);
        AssertLadder(new MapRectangle(0, 0, 8, 4), 64, 1);
        Assert.True(Math.Ceiling(380 * 64.0) * Math.Ceiling(320.1 * 64) > OblivionPspTopView.FinestSampleBudget);

        var widened = OblivionPspWorldFrame.Footprint(System.Numerics.Vector3.Zero, new System.Numerics.Vector3(0.5f));
        var ladder = OblivionPspTopView.Ladder(widened);
        Assert.Equal(new MapPoint(-0.25, -0.25), ladder.Origin);
        Assert.NotEqual(new MapPoint(0, 0), ladder.Origin);
        Assert.Equal((1.0, 1.0), (ladder.Width, ladder.Height));
    }

    /// <summary>
    ///     The map holds [top view (shown, its tile source set), stored picture (hidden, the same raster as before),
    ///     entities, links], the two pictures in one exclusive group (owner call Q4: the top view is the default picture).
    ///     Near miss: <see cref="OblivionPspWorldMapBuilder.Build" /> without a tile source keeps the stored picture alone,
    ///     shown and ungrouped, three layers as before.
    /// </summary>
    [Fact]
    public async Task Map_HasBothPicturesInOneGroup()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "alpha");

        var map = await source.LoadMapAsync(entry, Token);
        var geometry = await source.LoadGeometryAsync(entry, Token);

        Assert.NotNull(map);
        Assert.NotNull(geometry);
        var layers = map.Document.Layers;
        Assert.Equal(new[]
        {
            OblivionPspTopView.TopLayerId, OblivionPspWorldMapBuilder.SurfaceLayerId,
            OblivionPspWorldMapBuilder.EntitiesLayerId, OblivionPspWorldMapBuilder.LinksLayerId
        }, layers.Select(static layer => layer.Id));
        Assert.True(layers[0].Visible);
        Assert.Same(map.TopView, layers[0].TileSource);
        Assert.False(layers[1].Visible);
        Assert.Equal(OblivionPspTopView.PictureGroup, layers[0].ExclusiveGroupId);
        Assert.Equal(OblivionPspTopView.PictureGroup, layers[1].ExclusiveGroupId);
        var stored = Assert.Single(layers[1].Rasters);
        Assert.Equal((map.Picture.Image.Width, map.Picture.Image.Height, map.Picture.Bounds),
            (stored.Image.Width, stored.Image.Height, stored.Bounds));
        Assert.True(map.Picture.Image.Pixels.Span.SequenceEqual(stored.Image.Pixels.Span));

        var bare = OblivionPspWorldMapBuilder.Build(geometry, source, source.CurrentGeneration);
        Assert.Equal(3, bare.Document.Layers.Count);
        Assert.Equal(OblivionPspWorldMapBuilder.SurfaceLayerId, bare.Document.Layers[0].Id);
        Assert.True(bare.Document.Layers[0].Visible);
        Assert.Null(bare.Document.Layers[0].ExclusiveGroupId);
        Assert.Null(bare.TopView);
    }

    /// <summary>
    ///     Shelf's surfaces keep the world's 4 up-facing triangles, the shelf crate's 2 and the flipped crate's 2 (its front
    ///     faces down: kept because it is CULLNONE and the GE draws both sides, design review S-1), and leave out the stash
    ///     (hidden at load: scene.editor) and the clouds (a sky-dome model: scene.ceilings). The topmost surface is the
    ///     crate over the shelf, the ground over the stash and the flipped crate at its place. Near misses: options without
    ///     scene.editor keep the stash's 2 triangles (the crate tops the ground there); without scene.ceilings the clouds
    ///     cover everything; one-sided options drop the flipped crate.
    /// </summary>
    [Fact]
    public async Task TopView_PaintsPlacedObjectsAndHidesEditorAndCeilings()
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "shelf");
        var scene = await source.LoadSceneAsync(entry, Token);
        var parts = await source.LoadPartsAsync(entry, Token);
        Assert.NotNull(scene);
        Assert.NotNull(parts);
        var footprint = OblivionPspWorldFrame.Footprint(scene.Zone.World!.Inf, scene.Zone.World.Sup);
        var options = OblivionPspTopView.Options(footprint);

        var set = await OblivionPspTopView.BuildAsync(scene.Document, parts, footprint, Token);

        Assert.Empty(set.Census.FailedInstances);
        Assert.Equal(8, set.TriangleCount);
        Assert.Equal("CRATE", set.TopAt(new MapPoint(2.5, 1.5))?.Material);
        Assert.Equal("rock", set.TopAt(new MapPoint(2.5, 3.0))?.Material);
        Assert.Equal("CRATE", set.TopAt(new MapPoint(1.5, 3.0))?.Material);
        Assert.Contains(OblivionPspWorldModelBuilder.EditorLayerSet, options.HiddenLayerSets);
        Assert.Contains(SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings), options.HiddenLayerSets);
        Assert.True(options.DrawsBothSides);

        var withEditor = await Build(scene.Document, parts, options with
        {
            HiddenLayerSets = new HashSet<string>(StringComparer.Ordinal)
            {
                SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings)
            }
        });
        Assert.Equal(10, withEditor.TriangleCount);
        Assert.Equal("CRATE", withEditor.TopAt(new MapPoint(2.5, 3.0))?.Material);

        var withCeilings = await Build(scene.Document, parts, options with
        {
            HiddenLayerSets = new HashSet<string>(StringComparer.Ordinal) { OblivionPspWorldModelBuilder.EditorLayerSet }
        });
        Assert.Equal(10, withCeilings.TriangleCount);
        Assert.Equal(OblivionPspWorldInstancesTestData.SkyTexture, withCeilings.TopAt(new MapPoint(2.5, 1.5))?.Material);

        var oneSided = await Build(scene.Document, parts, options with { DrawsBothSides = false });
        Assert.Equal(6, oneSided.TriangleCount);
        Assert.Equal("rock", oneSided.TopAt(new MapPoint(1.5, 3.0))?.Material);
    }

    /// <summary>
    ///     The top view is lazy: the map load builds no part and no surface (its geometry loads for the stored picture
    ///     only); the first tile builds them once; a second tile reuses them.
    /// </summary>
    [Fact]
    public async Task TopView_IsLazy()
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "shelf");

        var map = await source.LoadMapAsync(entry, Token);

        Assert.NotNull(map);
        Assert.NotNull(map.TopView);
        Assert.Equal(0, source.SurfaceBuildCount);
        Assert.Equal(0, source.PartBuildCount);
        Assert.NotNull(await map.TopView.LoadTileAsync(new MapTileKey(0, 0, 0), Token));
        Assert.Equal(1, source.SurfaceBuildCount);
        Assert.Equal(1, source.PartBuildCount);
        Assert.NotNull(await map.TopView.LoadTileAsync(new MapTileKey(0, 0, 0), Token));
        Assert.Equal(1, source.SurfaceBuildCount);
        Assert.Equal(1, source.GeometryLoadCount);
    }

    private static void AssertLadder(MapRectangle footprint, double density, int levels)
    {
        var ladder = OblivionPspTopView.Ladder(footprint);
        Assert.Equal((density, levels), (ladder.FinestPixelsPerUnit, ladder.LevelCount));
        Assert.Equal(new MapPoint(footprint.X, footprint.Y), ladder.Origin);
    }

    private static Task<TopDownSurfaceSet> Build(WorldSceneDocument scene, OblivionPspZoneModelParts parts,
        TopDownBuildOptions options)
    {
        return WorldTopDown.BuildAsync(scene,
            (key, _) => new ValueTask<ModelDocument?>(parts.TryGetModel(key, out var model) ? model : null), options,
            Token);
    }

    private static async Task<WorldEntry> Entry(OblivionPspWorldSource source, string key)
    {
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        return entry;
    }
}
