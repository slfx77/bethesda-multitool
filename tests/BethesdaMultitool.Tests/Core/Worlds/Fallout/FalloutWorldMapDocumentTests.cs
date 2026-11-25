using BethesdaMultitool.Core.Worlds.Fallout;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     The Fallout map document (<see cref="FalloutWorldMapBuilder" />) and its presentation
///     (<see cref="FalloutWorldInspection" />) over the synthetic Fallout 1 install's ALPHA, elevation 0
///     (<see cref="FalloutWorldTestData" />): the four pictures where the frame says the tiles and objects are, the markers
///     the decoded objects and the header make, the tile inspection that stands in for a grid, and the descriptions.
/// </summary>
public sealed class FalloutWorldMapDocumentTests
{
    private static readonly string[] LayerOrder =
    [
        FalloutWorldMapBuilder.FloorLayerId, FalloutWorldMapBuilder.ObjectsPictureLayerId,
        FalloutWorldMapBuilder.RoofLayerId, FalloutWorldMapBuilder.EverythingLayerId,
        FalloutWorldMapBuilder.GridLayerId, FalloutWorldMapBuilder.ExitsLayerId,
        FalloutWorldMapBuilder.DrawnObjectsLayerId, FalloutWorldMapBuilder.ObjectsLayerId,
        FalloutWorldMapBuilder.StartLayerId
    ];

    private static readonly bool[] LayerVisibility = [false, true, false, false, false, true, true, true, true];

    private static readonly MapGridCell[] AlphaCells = [new(10, 20), new(11, 20), new(12, 20)];

    /// <summary>
    ///     The layers come in drawing order, the four pictures one exclusive group with "Floor and objects" shown first and
    ///     the lattice off; every picture is placed over the same crop: the tiles and the rock, (4800, -662) to (4975, -543),
    ///     widened by the source's 8-pixel margin, at full size (192 x 136). The domain counts the 9 markers and the 3 drawn
    ///     tiles; the walls and other objects start hidden in the legend.
    /// </summary>
    [Fact]
    public async Task Layers_ComeInDrawingOrder_OverOneCrop()
    {
        var presentation = await LoadAlphaAsync();
        var document = presentation.Document;

        Assert.Equal(LayerOrder, document.Layers.Select(static layer => layer.Id));
        Assert.Equal(LayerVisibility, document.Layers.Select(static layer => layer.Visible));
        Assert.All(document.Layers.Take(4), static layer =>
        {
            Assert.Equal(FalloutWorldMapBuilder.PictureGroupId, layer.ExclusiveGroupId);
            var raster = Assert.Single(layer.Rasters);
            Assert.Equal(new MapRectangle(4792, -670, 192, 136), raster.Bounds);
            Assert.Equal((192, 136), (raster.Image.Width, raster.Image.Height));
        });
        Assert.Equal(202, document.Layers[4].Shapes.Count);
        Assert.Null(document.Grid);
        Assert.Equal(12, document.Domain.TargetCount);
        Assert.Equal("fallout/map/alpha/elevation/0", document.Domain.CatalogIdentity);
        Assert.False(document.Legend.Categories[FalloutWorldLegend.Wall].VisibleByDefault);
        Assert.False(document.Legend.Categories[FalloutWorldLegend.Other].VisibleByDefault);
        Assert.True(document.Legend.Categories[FalloutWorldLegend.Critter].VisibleByDefault);
    }

    /// <summary>
    ///     The pictures agree with the frame: tile (10, 20)'s centre is the floor art's red in "Floor tiles"; the hidden floor
    ///     (11, 20) is not drawn; the roof on (12, 20) draws green 96 pixels above its cell in "Roof tiles" only; at the
    ///     rock's anchor (4928, -580) "Floor tiles" shows the floor and "Floor and objects" and "Everything" the rock's blue,
    ///     its sprite's bottom centre standing exactly where its marker does.
    /// </summary>
    [Fact]
    public async Task Pictures_PutTilesAndObjectsWhereTheFrameSays()
    {
        var presentation = await LoadAlphaAsync();
        var layers = presentation.Document.Layers;
        var floor = layers[0];
        var objects = layers[1];
        var roof = layers[2];
        var everything = layers[3];
        var rockAnchor = FalloutWorldFrame.HexAnchor(FalloutWorldTestData.RockHex);
        var roofCenter = FalloutWorldFrame.TileCenter(12, 20);
        var lifted = new MapPoint(roofCenter.X, roofCenter.Y - 96);

        Assert.Equal((255, 0, 0, 255), Pixel(floor, FalloutWorldFrame.TileCenter(10, 20)));
        Assert.Equal(0, Pixel(floor, FalloutWorldFrame.TileCenter(11, 20)).A);
        Assert.Equal((0, 255, 0, 255), Pixel(roof, lifted));
        Assert.Equal(0, Pixel(floor, lifted).A);
        Assert.Equal(0, Pixel(roof, FalloutWorldFrame.TileCenter(12, 20)).A);
        Assert.Equal((255, 0, 0, 255), Pixel(floor, rockAnchor));
        Assert.Equal((0, 0, 255, 255), Pixel(objects, rockAnchor));
        Assert.Equal((0, 0, 255, 255), Pixel(everything, rockAnchor));
        var rock = presentation.Document.Layers.SelectMany(static layer => layer.Markers)
            .Single(static marker => marker.Id == FalloutWorldLegend.ObjectElement(0, 0));
        Assert.Equal(rockAnchor, rock.Position);
    }

    /// <summary>
    ///     Every placed object of elevation 0 is a marker at its anchor with its prototype's name and family's category; the
    ///     exit grids are labeled by their destinations (map 1 is GAMMA; -2 names no map); the hidden rock is disabled; the
    ///     misc object without a prototype file takes its list line's name; the header's start stands on hex 8025. The rock,
    ///     the only object whose frame the pictures draw, is in the drawn objects' layer; the other five are not drawn.
    /// </summary>
    [Fact]
    public async Task Markers_AreTheDecodedObjectsAndTheHeadersStart()
    {
        var presentation = await LoadAlphaAsync();
        var layers = presentation.Document.Layers;
        var exits = layers.Single(static layer => layer.Id == FalloutWorldMapBuilder.ExitsLayerId).Markers;
        var objects = layers.Single(static layer => layer.Id == FalloutWorldMapBuilder.ObjectsLayerId).Markers;
        var drawn = layers.Single(static layer => layer.Id == FalloutWorldMapBuilder.DrawnObjectsLayerId).Markers;
        var start = Assert.Single(layers.Single(static layer => layer.Id == FalloutWorldMapBuilder.StartLayerId).Markers);

        Assert.Equal(FalloutWorldLegend.StartElement(0), start.Id);
        Assert.Equal(new MapPoint(4832, -556), start.Position);
        Assert.Equal(FalloutWorldMarkers.StartLabel, start.Label);
        Assert.Equal(FalloutWorldLegend.Start, start.CategoryIndex);

        Assert.Equal(2, exits.Count);
        Assert.Equal((FalloutWorldLegend.ObjectElement(0, 4), new MapPoint(4688, -520), "Exit to GAMMA, elevation 2"),
            (exits[0].Id, exits[0].Position, exits[0].Label));
        Assert.Equal((FalloutWorldLegend.ObjectElement(0, 5), new MapPoint(4640, -508), "Exit grid (destination map -2)"),
            (exits[1].Id, exits[1].Position, exits[1].Label));
        Assert.All(exits, static marker => Assert.Equal(FalloutWorldLegend.ExitGrid, marker.CategoryIndex));

        AssertObject(Assert.Single(drawn), 0, "Rock", FalloutWorldLegend.Scenery, new MapPoint(4928, -580), false);
        Assert.Equal(5, objects.Count);
        AssertObject(objects[0], 1, "Rat", FalloutWorldLegend.Critter, new MapPoint(4880, -568), false);
        AssertObject(objects[1], 2, "Ammo box", FalloutWorldLegend.Item, FalloutWorldFrame.HexAnchor(40 * 200 + 27),
            false);
        AssertObject(objects[2], 3, "Wall", FalloutWorldLegend.Wall, FalloutWorldFrame.HexAnchor(40 * 200 + 29), false);
        AssertObject(objects[3], 6, "Rock", FalloutWorldLegend.Scenery, FalloutWorldFrame.HexAnchor(40 * 200 + 35), true);
        AssertObject(objects[4], 7, "00000012.pro", FalloutWorldLegend.Other, FalloutWorldFrame.HexAnchor(40 * 200 + 37),
            false);
    }

    /// <summary>
    ///     Sprites, not dots (owner's note, 2026-11-23): the rock, whose frame "Floor and objects" draws (its blue at its
    ///     anchor), has its dot in the drawn objects' layer, which "Floor and objects" and "Everything" supersede; the other
    ///     layer keeps a dot for each object no picture draws: the rat, the ammo box, the wall and the misc object, whose
    ///     art lists the install does not hold, and the hidden rock, whose art does resolve. Through Shared's own draw plan
    ///     and hit test over the layers the map opens with, the rock's dot is neither drawn nor hit while the rat's and an
    ///     exit grid's are both. Near misses: today's map (one "Placed objects" layer, the rock's dot drawn over its
    ///     sprite), a rule that drops every object's dot (the rat's goes too), and a rule that asks only whether the art
    ///     resolves (the hidden rock, flag 0x1, would move to the superseded layer though nothing draws it).
    /// </summary>
    [Fact]
    public async Task DrawnObjects_AreSupersededByThePicturesThatDrawThem()
    {
        var presentation = await LoadAlphaAsync();
        var document = presentation.Document;
        var layers = document.Layers;
        var drawn = Layer(document, FalloutWorldMapBuilder.DrawnObjectsLayerId);
        var objects = Layer(document, FalloutWorldMapBuilder.ObjectsLayerId);
        var exits = Layer(document, FalloutWorldMapBuilder.ExitsLayerId);
        var rockAnchor = FalloutWorldFrame.HexAnchor(FalloutWorldTestData.RockHex);
        var shown = Shown(document);

        Assert.True(drawn.Visible);
        Assert.Equal(FalloutWorldMapBuilder.DrawnObjectsLabel, drawn.Label);
        var rock = Assert.Single(drawn.Markers);
        Assert.Equal(FalloutWorldLegend.ObjectElement(0, 0), rock.Id);
        Assert.Equal((0, 0, 255, 255), Pixel(layers[1], rockAnchor));
        Assert.Equal(FalloutWorldMapBuilder.ObjectsLabel, objects.Label);
        Assert.Equal(new[] { 1, 2, 3, 6, 7 }.Select(static ordinal => FalloutWorldLegend.ObjectElement(0, ordinal)),
            objects.Markers.Select(static marker => marker.Id));
        Assert.Equal(new[] { FalloutWorldMapBuilder.DrawnObjectsLayerId },
            Layer(document, FalloutWorldMapBuilder.ObjectsPictureLayerId).SupersedesLayerIds);
        Assert.Equal(new[] { FalloutWorldMapBuilder.DrawnObjectsLayerId },
            Layer(document, FalloutWorldMapBuilder.EverythingLayerId).SupersedesLayerIds);
        Assert.Empty(Layer(document, FalloutWorldMapBuilder.FloorLayerId).SupersedesLayerIds);
        Assert.Empty(Layer(document, FalloutWorldMapBuilder.RoofLayerId).SupersedesLayerIds);

        Assert.False(IsDrawn(document, rock, shown));
        Assert.False(IsHit(document, rock, shown));
        var rat = objects.Markers[0];
        Assert.True(IsDrawn(document, rat, shown));
        Assert.True(IsHit(document, rat, shown));
        Assert.True(IsDrawn(document, exits.Markers[0], shown));
    }

    /// <summary>
    ///     A picture that draws no object brings the dots back: with "Floor tiles" or "Roof tiles" shown instead of
    ///     "Floor and objects", the rock's dot draws and is hit. Near miss: the drawn objects' dots hidden by default
    ///     instead of superseded (they would stay off).
    /// </summary>
    /// <param name="picture">The picture shown instead of "Floor and objects".</param>
    [Theory]
    [InlineData(FalloutWorldMapBuilder.FloorLayerId)]
    [InlineData(FalloutWorldMapBuilder.RoofLayerId)]
    public async Task APictureWithoutObjects_LeavesTheDotsDrawn(string picture)
    {
        var presentation = await LoadAlphaAsync();
        var document = presentation.Document;
        var shown = Shown(document);
        shown.Remove(FalloutWorldMapBuilder.ObjectsPictureLayerId);
        shown.Add(picture);
        var rock = Assert.Single(Layer(document, FalloutWorldMapBuilder.DrawnObjectsLayerId).Markers);

        Assert.True(IsDrawn(document, rock, shown));
        Assert.True(IsHit(document, rock, shown));
    }

    /// <summary>
    ///     The inspection stands in for a grid: away from any marker a click picks the drawn tile under it (a map-cell
    ///     result), an empty tile picks nothing, and at the rock's anchor the rock's marker wins. The tile's description names
    ///     its art (TILES.LST index 2, floor02.frm), its hidden bit, its words and elevation, and outlines its bitmap; the
    ///     hover line names floor and roof.
    /// </summary>
    [Fact]
    public async Task Inspection_PicksMarkersFirst_ThenTheDrawnTile()
    {
        var presentation = await LoadAlphaAsync();
        var document = presentation.Document;
        var inspection = presentation.ResolveInspection();
        var describe = presentation.Describe;
        var hover = presentation.DescribeHover;
        Assert.NotNull(inspection);
        Assert.NotNull(describe);
        Assert.NotNull(hover);
        var elements = Assert.IsType<MaterializedMarkerTargets>(presentation.ResolveElements());
        Assert.Equal(AlphaCells, Enumerable.Range(0, elements.CellCount).Select(index =>
        {
            Assert.True(elements.TryGetCell(new InspectionTarget(document.Domain, elements.MarkerCount + index),
                out var cell));
            return cell;
        }));

        var tile = Assert.Single(inspection.Query(Context(document, FalloutWorldFrame.TileCenter(10, 20)),
            TestContext.Current.CancellationToken));
        Assert.Equal(InspectionHitKind.MapCell, tile.Kind);
        var details = describe(tile.Target);
        Assert.Equal("Tile 10, 20", details.DisplayName);
        Assert.Contains(Property("Floor", "art index 2 (floor02.frm)"), details.Properties);
        Assert.Contains(Property("Roof", "none (art index 1: no roof)"), details.Properties);
        Assert.Contains(Property("Words (roof, floor)", "0x0001, 0x0002"), details.Properties);
        Assert.Contains(Property("Elevation", "0 (Ground)"), details.Properties);
        Assert.Equal(FalloutWorldFrame.TileBounds(10, 20), details.Bounds);
        Assert.Equal("Tile 10, 20: floor floor02.frm, roof none", hover(tile.Target));

        var hidden = Assert.Single(inspection.Query(Context(document, FalloutWorldFrame.TileCenter(11, 20)),
            TestContext.Current.CancellationToken));
        Assert.Contains(Property("Floor", "art index 2 (floor02.frm), hidden (bit 12: the floor renderer skips it)"),
            describe(hidden.Target).Properties);
        var roof = Assert.Single(inspection.Query(Context(document, FalloutWorldFrame.TileCenter(12, 20)),
            TestContext.Current.CancellationToken));
        Assert.Contains(Property("Roof", "art index 3 (roof03.frm), drawn 96 pixels above the cell"),
            describe(roof.Target).Properties);
        Assert.Empty(inspection.Query(Context(document, FalloutWorldFrame.TileCenter(30, 30)),
            TestContext.Current.CancellationToken));

        // With "Floor tiles" shown: the pictures with objects supersede the rock's dot (see the drawn-objects tests).
        var hits = inspection.Query(Context(document, FalloutWorldFrame.HexAnchor(FalloutWorldTestData.RockHex),
                FalloutWorldMapBuilder.ObjectsPictureLayerId, FalloutWorldMapBuilder.EverythingLayerId),
            TestContext.Current.CancellationToken);
        Assert.Equal(InspectionHitKind.MapMarker, hits[0].Kind);
        Assert.True(elements.TryGetElementId(hits[0].Target, out var id));
        Assert.Equal(FalloutWorldLegend.ObjectElement(0, 0), id);
    }

    /// <summary>
    ///     A placed object's description reads its record back: the prototype (id, family, list line and file, name), its
    ///     FPRO record (domain 0x52 for scenery), hex, elevation, rotation, art, flags and source; the rat its inventory; an
    ///     exit grid its destination (map 1 is GAMMA; hex 12345 is column 145, row 61); one to map -2 says the value is no
    ///     map index; the start the header's fields.
    /// </summary>
    [Fact]
    public async Task Descriptions_ReadTheRecordsBack()
    {
        var presentation = await LoadAlphaAsync();
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        var rock = Describe(presentation, elements, FalloutWorldLegend.ObjectElement(0, 0));
        Assert.Equal("Rock", rock.DisplayName);
        Assert.Contains(Property("Category", "Scenery"), rock.Properties);
        Assert.Contains(Property("Prototype", "0x02000001 (scenery, line 1: 00000001.pro) Rock"), rock.Properties);
        Assert.Contains(Property("Record", "FPRO 0x52000001"), rock.Properties);
        Assert.Contains(Property("Hex (column, row)", "8021 (21, 40)"), rock.Properties);
        Assert.Contains(Property("Elevation", "0 (Ground)"), rock.Properties);
        Assert.Contains(Property("Art", "0x02000000 (rock.frm), frame 0"), rock.Properties);
        Assert.Contains(Property("Flags", "0x00000000"), rock.Properties);
        Assert.Contains(Property("Source", "ALPHA.MAP elevation 0 object 0"), rock.Properties);
        Assert.Contains(Property("Anchor (screen pixels)", "4928, -580"), rock.Properties);

        var rat = Describe(presentation, elements, FalloutWorldLegend.ObjectElement(0, 1));
        Assert.Contains(Property("Rotation", "2"), rat.Properties);
        Assert.Contains(Property("Inventory", "stacks 1, items 3"), rat.Properties);
        Assert.Contains(Property("Art", "0x01000000 (its list names no file)"), rat.Properties);

        var exit = Describe(presentation, elements, FalloutWorldLegend.ObjectElement(0, 4));
        Assert.Contains(Property("Prototype", "0x05000010 (misc, line 16: 00000016.pro) Exit Grid"), exit.Properties);
        Assert.Contains(Property("Destination", "map 1 (GAMMA), hex 12345 (145, 61), elevation 2, rotation 0"),
            exit.Properties);
        var nowhere = Describe(presentation, elements, FalloutWorldLegend.ObjectElement(0, 5));
        Assert.Contains(Property("Destination",
                "map -2 (not a map index; its meaning is not established), hex -1, elevation 0, rotation 0"),
            nowhere.Properties);
        var hidden = Describe(presentation, elements, FalloutWorldLegend.ObjectElement(0, 6));
        Assert.Contains(Property("Flags", "0x00000001 (hidden: not drawn)"), hidden.Properties);

        var start = Describe(presentation, elements, FalloutWorldLegend.StartElement(0));
        Assert.Equal(FalloutWorldMarkers.StartLabel, start.DisplayName);
        Assert.Contains(Property("Hex (column, row)", "8025 (25, 40)"), start.Properties);
        Assert.Contains(Property("Rotation", "3"), start.Properties);
        Assert.Contains(Property("Source", "ALPHA.MAP header (+20 hex, +24 elevation, +28 rotation)"), start.Properties);
    }

    /// <summary>
    ///     EPSILON's one object names a prototype no list resolves, so the object walk fails: the map still shows its tile
    ///     (the floor art at (1, 1)), places no object marker, and its object layer's label says why.
    /// </summary>
    [Fact]
    public async Task AMapWhoseObjectsDoNotDecode_StillShowsItsTiles()
    {
        using var install = FalloutWorldTestData.CreateFallout1Install();
        await using var source = FalloutWorldDocumentSource.OpenFallout1(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("fallout/map/epsilon", out var entry));

        var presentation = await source.LoadMapAsync(entry, token);

        Assert.NotNull(presentation);
        var objects = presentation.Document.Layers.Single(static layer => layer.Id == FalloutWorldMapBuilder.ObjectsLayerId);
        Assert.StartsWith("Placed objects: none decoded (EPSILON.MAP: ", objects.Label, StringComparison.Ordinal);
        Assert.Contains("0x00000099", objects.Label, StringComparison.Ordinal);
        Assert.Empty(objects.Markers);
        Assert.Equal((255, 0, 0, 255), Pixel(presentation.Document.Layers[0], FalloutWorldFrame.TileCenter(1, 1)));
    }

    /// <summary>ALPHA's default elevation (0) as the host loads it; the presentation outlives the source and the install.</summary>
    private static async Task<WorldMapPresentation> LoadAlphaAsync()
    {
        using var install = FalloutWorldTestData.CreateFallout1Install();
        await using var source = FalloutWorldDocumentSource.OpenFallout1(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("fallout/map/alpha", out var entry));
        var presentation = await source.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        return presentation;
    }

    private static void AssertObject(MapMarker marker, int ordinal, string label, int category, MapPoint position,
        bool disabled)
    {
        Assert.Equal(FalloutWorldLegend.ObjectElement(0, ordinal), marker.Id);
        Assert.Equal(label, marker.Label);
        Assert.Equal(category, marker.CategoryIndex);
        Assert.Equal(position, marker.Position);
        Assert.Equal(disabled, (marker.Flags & MapMarkerStates.Disabled) != 0);
    }

    private static MapInspectionDetails Describe(WorldMapPresentation presentation, IWorldElementTargets elements,
        ulong id)
    {
        Assert.True(elements.TryGetTarget(id, out var target), "the bridge numbers 0x" + id.ToString("X16"));
        return presentation.Describe!(target);
    }

    private static MapInspectionContext Context(MapDocument document, MapPoint point, params string[] hidden)
    {
        return new MapInspectionContext(point, 2,
            document.Layers.Select(static layer => layer.Id).Except(hidden).ToHashSet(StringComparer.Ordinal));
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

    private static (int R, int G, int B, int A) Pixel(MapLayer layer, MapPoint point)
    {
        var raster = Assert.Single(layer.Rasters);
        var x = (int)Math.Floor((point.X - raster.Bounds.X) * raster.Image.Width / raster.Bounds.Width);
        var y = (int)Math.Floor((point.Y - raster.Bounds.Y) * raster.Image.Height / raster.Bounds.Height);
        Assert.InRange(x, 0, raster.Image.Width - 1);
        Assert.InRange(y, 0, raster.Image.Height - 1);
        var pixels = raster.Image.Pixels.Span;
        var at = (y * raster.Image.Width + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
