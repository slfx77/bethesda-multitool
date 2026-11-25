using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The dots of a Daggerfall map whose top view draws the objects (owner's note on the Daggerfall top views,
///     2026-11-23: "I don't think the model dots are needed if the model itself is rendered"), on the synthetic install
///     (<see cref="DaggerfallWorldTestData" />), read through Shared's own draw plan and hit test
///     (<see cref="MapMarkerDrawPlan" />, <see cref="MapMarkerHitTest" />), which skip a layer that a visible layer
///     supersedes: in Test Hold's dungeon every top-view layer supersedes the models' and flats' dots while the start
///     marker, the blocks and the other objects stay; in Test City's exterior the top view supersedes the building dots
///     while the block markers stay. With the top view hidden the superseded dots draw again.
/// </summary>
public sealed class DaggerfallTopViewDotsTests
{
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";

    private const string CityExterior = "daggerfall/location/17/1/exterior";

    /// <summary>
    ///     Test Hold's map as it opens (the start storey's slice shown): the model's, the flat's and the action model's
    ///     dots are neither drawn nor hit; the light's dot, the start marker and the start block's marker are both. Every
    ///     top-view layer ("All" and each slice) supersedes exactly the drawn objects' layer, which holds those three and
    ///     nothing else. ⚠ Near misses: today's map (the three in the Objects layer, drawn over the top view), a rule that
    ///     drops every dot (the light, the start marker and the block lose theirs), and superseding only "All" (the slice
    ///     the map opens on would still draw them).
    /// </summary>
    [Fact]
    public async Task Dungeon_TopViewsSupersedeTheModelAndFlatDots_OnlyThose()
    {
        var document = await DungeonAsync();
        var visible = Shown(document);

        var drawnLayer = Layer(document, DaggerfallDungeonMapBuilder.DrawnObjectsLayerId);
        Assert.True(drawnLayer.Visible);
        Assert.Equal(
            new[] { DaggerfallDungeonLegend.Model, DaggerfallDungeonLegend.Flat, DaggerfallDungeonLegend.ActionModel }
                .Order(),
            drawnLayer.Markers.Select(static marker => marker.CategoryIndex).Order());
        Assert.All(document.Layers.Where(static layer => layer.TileSource is not null), static layer =>
            Assert.Equal(new[] { DaggerfallDungeonMapBuilder.DrawnObjectsLayerId }, layer.SupersedesLayerIds));
        Assert.Contains(visible, static id => id.StartsWith(DaggerfallDungeonTopView.StoreyLayerPrefix,
            StringComparison.Ordinal));

        foreach (var hidden in drawnLayer.Markers)
        {
            Assert.False(IsDrawn(document, hidden, visible), hidden.Label);
            Assert.False(IsHit(document, hidden, visible), hidden.Label);
        }

        var light = Assert.Single(Layer(document, DaggerfallDungeonMapBuilder.ObjectsLayerId).Markers,
            static marker => marker.CategoryIndex == DaggerfallDungeonLegend.Light);
        var start = Assert.Single(Layer(document, DaggerfallDungeonMapBuilder.StartLayerId).Markers);
        var block = Layer(document, DaggerfallDungeonMapBuilder.BlocksLayerId).Markers[0];
        foreach (var kept in new[] { light, start, block })
        {
            Assert.True(IsDrawn(document, kept, visible), kept.Label);
            Assert.True(IsHit(document, kept, visible), kept.Label);
        }
    }

    /// <summary>
    ///     With every top-view layer hidden, Test Hold's model, flat and action model dots draw and are hit again: hiding
    ///     the picture brings back the dots it superseded. ⚠ Near miss: dots hidden by default rather than superseded (they
    ///     would stay off).
    /// </summary>
    [Fact]
    public async Task Dungeon_WithTheTopViewsHidden_TheDotsDrawAgain()
    {
        var document = await DungeonAsync();
        var visible = Shown(document);
        visible.RemoveWhere(id => Layer(document, id).TileSource is not null);

        foreach (var marker in Layer(document, DaggerfallDungeonMapBuilder.DrawnObjectsLayerId).Markers)
        {
            Assert.True(IsDrawn(document, marker, visible), marker.Label);
            Assert.True(IsHit(document, marker, visible), marker.Label);
        }
    }

    /// <summary>
    ///     Test City's map as it opens (the top view shown): the top view supersedes the building dots, which are neither
    ///     drawn nor hit, and the block markers are both; with the top view hidden the building dots draw again. Built
    ///     without a top view (no layer supersedes them), the buildings show as before. ⚠ Near misses: today's map (the
    ///     building dots drawn over the top view), a rule that drops every dot (the block markers go too), and building
    ///     dots hidden by default (they would not come back with the top view hidden).
    /// </summary>
    [Fact]
    public async Task Exterior_TopViewSupersedesTheBuildingDots()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));

        var map = await source.LoadMapAsync(entry, token);
        var level = await source.LoadExteriorAsync(CityExterior, token);

        Assert.NotNull(map);
        Assert.NotNull(level);
        var document = map.Document;
        var visible = Shown(document);
        Assert.Contains(DaggerfallExteriorTopView.TopLayerId, visible);
        var buildings = Layer(document, DaggerfallExteriorMapBuilder.BuildingsLayerId);
        Assert.True(buildings.Visible);
        Assert.NotEmpty(buildings.Markers);
        Assert.All(buildings.Markers, marker =>
        {
            Assert.False(IsDrawn(document, marker, visible), marker.Label);
            Assert.False(IsHit(document, marker, visible), marker.Label);
        });
        var block = Layer(document, DaggerfallExteriorMapBuilder.BlocksLayerId).Markers[0];
        Assert.True(IsDrawn(document, block, visible));
        Assert.True(IsHit(document, block, visible));

        visible.Remove(DaggerfallExteriorTopView.TopLayerId);
        Assert.All(buildings.Markers, marker => Assert.True(IsDrawn(document, marker, visible), marker.Label));

        var alone = DaggerfallExteriorMapBuilder.Build(level, source, 0, cancellationToken: token).Document;
        Assert.All(alone.Layers, static layer => Assert.Empty(layer.SupersedesLayerIds));
        Assert.Equal(buildings.Markers.Count, Layer(alone, DaggerfallExteriorMapBuilder.BuildingsLayerId).Markers.Count);
    }

    /// <summary>Test Hold's map document as the source builds it.</summary>
    private static async Task<MapDocument> DungeonAsync()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        return map.Document;
    }

    /// <summary>The layers the map opens with: those visible by default.</summary>
    private static HashSet<string> Shown(MapDocument document)
    {
        return document.Layers.Where(static layer => layer.Visible).Select(static layer => layer.Id)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Whether Shared's draw plan draws a marker in a view centered on it, every category shown.</summary>
    private static bool IsDrawn(MapDocument document, MapMarker marker, IReadOnlySet<string> visible)
    {
        var items = new List<MapMarkerDrawItem>();
        MapMarkerDrawPlan.Build(document, new MapViewportState(marker.Position, 1, 2000, 2000), visible, null, true,
            items, TestContext.Current.CancellationToken);
        return items.Any(item => item.Marker.Id == marker.Id);
    }

    /// <summary>Whether Shared's hit test finds a marker at its own position, every category shown.</summary>
    private static bool IsHit(MapDocument document, MapMarker marker, IReadOnlySet<string> visible)
    {
        return MapMarkerHitTest.Query(document, new MapInspectionContext(marker.Position, 2, visible),
            TestContext.Current.CancellationToken).Any(hit => hit.Marker.Id == marker.Id);
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return Assert.Single(document.Layers, layer => layer.Id == id);
    }
}
