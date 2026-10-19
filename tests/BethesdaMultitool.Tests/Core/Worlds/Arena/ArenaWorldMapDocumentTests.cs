using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;
using BethesdaMultitool.Core.Rendering.TopDown;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena map document (<see cref="ArenaWorldMapBuilder" />): every placement the level holds becomes a structured,
///     categorized marker where the game puts it, the legend and the voxel grid ride along, and the layers are the textured
///     top view, the thin walls, the walls over passages and the markers, each its own checkbox (textured 2D maps design,
///     section 9, slice A2).
/// </summary>
public sealed class ArenaWorldMapDocumentTests
{
    /// <summary>An .INF that makes its level a fog interior (its *CEILING line's third number is 1).</summary>
    private const string FogInf = "@FLOORS\r\n*CEILING 100 0 1\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n";

    /// <summary>The layers of a level with a top view, thin walls and a passage, in document order.</summary>
    private static readonly string[] AllLayers =
    [
        ArenaTopView.TopLayerId, ArenaTopView.ThinWallsLayerId, ArenaTopView.WallOutlinesLayerId,
        ArenaWorldMapBuilder.MarkersLayerId
    ];

    /// <summary>The layer labels, in the same order.</summary>
    private static readonly string[] AllLabels =
    [
        ArenaTopView.TopLayerLabel, ArenaTopView.ThinWallsLayerLabel, ArenaTopView.WallOutlinesLayerLabel, "Markers"
    ];

    /// <summary>The layers of a level that holds nothing but markers.</summary>
    private static readonly string[] MarkersOnly = [ArenaWorldMapBuilder.MarkersLayerId];

    /// <summary>The layers of a level with a door and no top view.</summary>
    private static readonly string[] ThinWallsAndMarkers =
        [ArenaTopView.ThinWallsLayerId, ArenaWorldMapBuilder.MarkersLayerId];

    /// <summary>
    ///     A 4 x 3 interior level (TEST.INF: *LEVELUP is slot 2) with a start point at native (192, 320), a door at (1, 0),
    ///     a *LEVELUP wall at (2, 0), a flat at (3, 2) naming @FLATS index 1, a lock of level 5 at (1, 0) and another off the
    ///     level at (9, 9), a trigger at (2, 1) naming @TEXT 0, and a target at (0, 2). Each lands on its voxel's center
    ///     (x = 128 (4 - c - 1/2), y = 128 (r + 1/2)), the start point on its exact position (512 - 192, 320); the lock off the
    ///     level is counted, not drawn.
    /// </summary>
    [Fact]
    public void Markers_EveryPlacementIsAStructuredMarkerWhereTheGamePutsIt()
    {
        var builder = new ArenaSceneTestData.Map(4, 3);
        builder.StartPoints.Add((192, 320));
        var source = builder.AddLevel();
        source.SetMap1Voxel(1, 0, 0xB001).SetMap1Voxel(2, 0, 0x0303).SetMap1Voxel(3, 2, 0x8001);
        source.Locks.Add((1, 0, 5));
        source.Locks.Add((9, 9, 1));
        source.Triggers.Add((2, 1, 0, -1));
        source.Targets.Add((0, 2));
        var mif = ArenaMifFile.Parse(builder.Build(), "TEST.MIF");
        var level = ArenaWorldTestData.Level(ArenaLevelPlanes.FromMifLevel(mif.Levels[0]), mifLevel: mif.Levels[0],
            starts: mif.StartPoints);

        var result = ArenaWorldMapBuilder.Build(level, new object(), 3);

        Assert.Equal(1, result.OmittedMarkers);
        var markers = result.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(markers.Count, markers.Select(static marker => marker.Id).Distinct().Count());
        AssertMarker(markers, ArenaWorldLegend.Start, new MapPoint(320, 320), "Start point 0");
        AssertMarker(markers, ArenaWorldLegend.Door, new MapPoint(320, 64), "Door");
        AssertMarker(markers, ArenaWorldLegend.LevelUp, new MapPoint(192, 64), "Level up");
        AssertMarker(markers, ArenaWorldLegend.Flat, new MapPoint(64, 320), "Flat 1");
        AssertMarker(markers, ArenaWorldLegend.Lock, new MapPoint(320, 64), "Lock, level 5");
        AssertMarker(markers, ArenaWorldLegend.Trigger, new MapPoint(192, 192), "Trigger, text 0");
        AssertMarker(markers, ArenaWorldLegend.Target, new MapPoint(448, 320), "Target");
        Assert.Equal(7, markers.Count);
        Assert.DoesNotContain(markers, static marker => marker.CategoryIndex == ArenaWorldLegend.Menu);
        var door = markers.Single(static marker => marker.CategoryIndex == ArenaWorldLegend.Door);
        Assert.Equal(new MapMarkerFootprint(-64, -64, 64, 64), door.Footprint);
        Assert.Null(markers.Single(static marker => marker.CategoryIndex == ArenaWorldLegend.Start).Footprint);
    }

    /// <summary>
    ///     A level without its .INF still lists its doors, but no level transition: which wall is *LEVELUP is the .INF's to
    ///     say.
    /// </summary>
    [Fact]
    public void Markers_WithoutTheInf_ListDoorsButNoTransitions()
    {
        var planes = ArenaWorldTestData.Planes(3, 1);
        ArenaWorldTestData.Set(planes.Map1, 3, 0, 0, 0xB001);
        ArenaWorldTestData.Set(planes.Map1, 3, 1, 0, 0x0303);
        var level = ArenaWorldTestData.Level(planes, withInf: false);

        var markers = ArenaWorldMapBuilder.Build(level, new object(), 0).Document.Layers
            .SelectMany(static layer => layer.Markers).ToList();

        Assert.Equal(ArenaWorldLegend.Door, Assert.Single(markers).CategoryIndex);
    }

    /// <summary>
    ///     A 4 x 3 non-fog interior level with a door at (1, 1) and a wall over a wet chasm at (3, 2) carries, in this order
    ///     and in no exclusive group, the textured top view (one raster over the level's bounds at 64 pixels a voxel, 256 x
    ///     192, declared premultiplied), the thin walls, the walls over passages and the markers, every one shown; the shared
    ///     legend (start points and doors on, flats off), the voxel grid (128-unit cells), the level's bounds and an
    ///     inspection domain of the source's generation sized by the markers. Shared draws the grid after the last leading
    ///     layer without markers, the outlines, so it lies over the strokes and under the markers. Near miss: v1's one-member
    ///     exclusive group on the top view would draw the grid right after the top view, under the strokes.
    /// </summary>
    [Fact]
    public async Task Document_CarriesTheTopViewStrokesAndMarkers_InNoExclusiveGroup()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(1, 1, 0xB001).SetMap1Voxel(3, 2, 0x0202).SetFloorVoxel(3, 2, 0x0D00);
        var companions = ArenaSceneTestData.Companions();
        companions["WATERANI.RCI"] = ArenaTopViewTestData.Rci();
        var built = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var level = ArenaWorldTestData.Level(built.Planes);
        using var view = new TopDownTileSource(built.Set.Ladder, _ => Task.FromResult(built.Set),
            finestMinimumViewDensity: 1);
        var sourceIdentity = new object();

        var result = ArenaWorldMapBuilder.Build(level, sourceIdentity, 7, view);
        var document = result.Document;

        Assert.Same(view, result.TopView);
        Assert.Equal(AllLayers, document.Layers.Select(static layer => layer.Id));
        Assert.Equal(AllLabels, document.Layers.Select(static layer => layer.Label));
        Assert.All(document.Layers, static layer => Assert.True(layer.Visible, layer.Id));
        Assert.All(document.Layers, static layer => Assert.Null(layer.ExclusiveGroupId));
        Assert.Empty(document.Layers[0].Rasters);
        Assert.Same(view, document.Layers[0].TileSource);
        Assert.Equal(MapTileSourceState.Building, view.State);
        var raster = await view.LoadTileAsync(new MapTileKey(1, 0, 0),
            TestContext.Current.CancellationToken);
        Assert.NotNull(raster);
        Assert.Equal(MapRasterAlpha.Premultiplied, raster.Alpha);
        Assert.Equal((256, 256), (raster.Image.Width, raster.Image.Height));
        Assert.Equal(new MapRectangle(0, 0, 512, 512), raster.Bounds);
        Assert.Empty(document.Layers[0].Shapes);
        Assert.NotEmpty(document.Layers[1].Shapes);
        Assert.NotEmpty(document.Layers[2].Shapes);
        Assert.Empty(document.Layers[1].Rasters);
        Assert.Equal(1, ArenaTopView.Classify(built.Set, built.Planes, built.Kind).PassageWater);

        Assert.Equal(2, GridAfter(document.Layers));
        Assert.Equal(0, GridAfter([Grouped(document.Layers[0]), .. document.Layers.Skip(1)]));

        Assert.Same(ArenaWorldLegend.Legend, document.Legend);
        Assert.Contains("arena.start", document.Legend.DefaultVisibleIds);
        Assert.Contains("arena.door", document.Legend.DefaultVisibleIds);
        Assert.DoesNotContain("arena.flat", document.Legend.DefaultVisibleIds);
        Assert.DoesNotContain("arena.lock", document.Legend.DefaultVisibleIds);
        Assert.NotNull(document.Grid);
        Assert.Equal(128, document.Grid.CellWidth);
        Assert.Equal(128, document.Grid.CellHeight);
        Assert.Equal(new MapRectangle(0, 0, 512, 384), document.Bounds);
        Assert.Same(sourceIdentity, document.Domain.SourceIdentity);
        Assert.Equal(7, document.Domain.SourceGeneration);
        Assert.Equal(document.Layers.Sum(static layer => layer.Markers.Count), document.Domain.TargetCount);
    }

    /// <summary>
    ///     A layer the level does not hold is not a layer: a level with nothing but air and no top view has the markers alone;
    ///     a door brings the thin walls; a wall over a chasm brings the outlines only in a non-fog interior (a fog interior's
    ///     walls are capped, so nothing is outlined). Near miss: the same chasm wall in the non-fog interior is outlined.
    /// </summary>
    [Fact]
    public void Layers_ThatTheLevelDoesNotHold_AreNotLayers()
    {
        var empty = new ArenaLevelPlanes(2, 2, [], new ushort[4], []);
        var door = ArenaWorldTestData.Planes(2, 2);
        ArenaWorldTestData.Set(door.Map1, 2, 1, 1, 0xB001);
        var passage = ArenaWorldTestData.Planes(2, 2);
        ArenaWorldTestData.Set(passage.Map1, 2, 0, 0, 0x0202);
        ArenaWorldTestData.Set(passage.Floor, 2, 0, 0, 0x0D00);
        var fogInf = ArenaInfFile.ParseText(FogInf, "FOG.INF");
        var fog = new ArenaWorldLevel(ArenaWorldDocument.ForMifLevel("TEST.MIF", 0, "TEST"), passage,
            ArenaMapKind.Interior, "FOG.INF", fogInf, ArenaInfVoxelTextures.FromInf(fogInf), null, null,
            Array.Empty<ArenaMifStartPoint>(), Array.Empty<ArenaWorldCityDoor>());

        var none = Ids(ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(empty), new object(), 0));
        var withDoor = Ids(ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(door), new object(), 0));
        var nonFog = Ids(ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(passage), new object(), 0));
        var inFog = Ids(ArenaWorldMapBuilder.Build(fog, new object(), 0));

        Assert.Equal(MarkersOnly, none);
        Assert.Equal(ThinWallsAndMarkers, withDoor);
        Assert.Contains(ArenaTopView.WallOutlinesLayerId, nonFog);
        Assert.DoesNotContain(ArenaTopView.WallOutlinesLayerId, inFog);
        Assert.Equal(MarkersOnly, inFog);
    }

    private static int GridAfter(IReadOnlyList<MapLayer> layers)
    {
        var position = -1;
        for (var index = 0; index < layers.Count; index++)
        {
            if (layers[index].ExclusiveGroupId is not null)
            {
                position = index;
            }
        }

        if (position >= 0)
        {
            return position;
        }

        while (position + 1 < layers.Count && layers[position + 1].Markers.Count == 0 &&
               layers[position + 1].MarkerSource is null)
        {
            position++;
        }

        return position;
    }

    /// <summary>A copy of a layer in a one-member exclusive group, as design v1 had it.</summary>
    private static MapLayer Grouped(MapLayer layer)
    {
        return new MapLayer(layer.Id, layer.Label, layer.Rasters, layer.Shapes, layer.Visible)
        {
            ExclusiveGroupId = "arena.top-group"
        };
    }

    private static List<string> Ids(ArenaWorldMapResult result)
    {
        return [.. result.Document.Layers.Select(static layer => layer.Id)];
    }

    private static void AssertMarker(IReadOnlyList<MapMarker> markers, int category, MapPoint position, string label)
    {
        var marker = Assert.Single(markers, marker => marker.CategoryIndex == category);
        Assert.Equal(position, marker.Position);
        Assert.Equal(label, marker.Label);
    }
}
