using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena map document (<see cref="ArenaWorldMapBuilder" />): every placement the level holds becomes a structured,
///     categorized marker where the game puts it, the legend and the voxel grid ride along, and the plane rasters form one
///     exclusive group.
/// </summary>
public sealed class ArenaWorldMapDocumentTests
{
    /// <summary>The floor plane and the markers layer start visible; the walls and upper planes start hidden.</summary>
    private static readonly bool[] InitialLayerVisibility = [true, false, false, true];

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
    ///     The document carries the shared legend (start points and doors on, flats off), the voxel grid (128-unit cells), the
    ///     level's bounds, the three plane rasters as one exclusive group with FLOR shown first, the markers in their own
    ///     layer, and an inspection domain of the source's generation sized by the markers.
    /// </summary>
    [Fact]
    public void Document_CarriesLegendGridBoundsAndOneExclusivePlaneGroup()
    {
        var planes = ArenaWorldTestData.Planes(4, 3);
        ArenaWorldTestData.Set(planes.Map1, 4, 1, 1, 0xB001);
        var sourceIdentity = new object();

        var document = ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(planes), sourceIdentity, 7).Document;

        Assert.Same(ArenaWorldLegend.Legend, document.Legend);
        Assert.Contains("arena.start", document.Legend.DefaultVisibleIds);
        Assert.Contains("arena.door", document.Legend.DefaultVisibleIds);
        Assert.DoesNotContain("arena.flat", document.Legend.DefaultVisibleIds);
        Assert.DoesNotContain("arena.lock", document.Legend.DefaultVisibleIds);
        Assert.NotNull(document.Grid);
        Assert.Equal(128, document.Grid.CellWidth);
        Assert.Equal(128, document.Grid.CellHeight);
        Assert.Equal(new MapRectangle(0, 0, 512, 384), document.Bounds);
        Assert.Equal(
            new[]
            {
                ArenaWorldMapBuilder.FloorLayerId, ArenaWorldMapBuilder.WallsLayerId, ArenaWorldMapBuilder.UpperLayerId,
                ArenaWorldMapBuilder.MarkersLayerId
            },
            document.Layers.Select(static layer => layer.Id));
        Assert.Equal(InitialLayerVisibility, document.Layers.Select(static layer => layer.Visible));
        Assert.All(document.Layers.Take(3),
            static layer => Assert.Equal(ArenaWorldMapBuilder.PlaneGroupId, layer.ExclusiveGroupId));
        Assert.Null(document.Layers[3].ExclusiveGroupId);
        Assert.Same(sourceIdentity, document.Domain.SourceIdentity);
        Assert.Equal(7, document.Domain.SourceGeneration);
        Assert.Equal(document.Layers.Sum(static layer => layer.Markers.Count), document.Domain.TargetCount);
    }

    /// <summary>A plane the level does not author is not a layer, and the first authored plane is the one shown.</summary>
    [Fact]
    public void AbsentPlanes_AreNotLayers()
    {
        var planes = new ArenaLevelPlanes(2, 2, [], new ushort[4], []);

        var document = ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(planes), new object(), 0).Document;

        Assert.Equal(new[] { ArenaWorldMapBuilder.WallsLayerId, ArenaWorldMapBuilder.MarkersLayerId },
            document.Layers.Select(static layer => layer.Id));
        Assert.True(document.Layers[0].Visible);
    }

    private static void AssertMarker(IReadOnlyList<MapMarker> markers, int category, MapPoint position, string label)
    {
        var marker = Assert.Single(markers, marker => marker.CategoryIndex == category);
        Assert.Equal(position, marker.Position);
        Assert.Equal(label, marker.Label);
    }
}
