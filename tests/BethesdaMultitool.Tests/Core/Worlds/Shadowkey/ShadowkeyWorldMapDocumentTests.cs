using BethesdaMultitool.Core.Worlds.Shadowkey;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Shadowkey;

/// <summary>
///     The map documents of the synthetic application directory (<see cref="ShadowkeyWorldTestData" />): layers, rasters
///     with grid row 0 along the bottom, structured markers at hand-computed positions, trigger footprints, path lines and
///     the inspection text, each pinned against the fixture's literal values.
/// </summary>
public sealed class ShadowkeyWorldMapDocumentTests
{
    private static readonly string[] LayerOrder =
    [
        ShadowkeyWorldMapBuilder.FloorPlanLayerId, ShadowkeyWorldMapBuilder.FloorLayerId,
        ShadowkeyWorldMapBuilder.SolidLayerId, ShadowkeyWorldMapBuilder.CeilingLayerId,
        ShadowkeyWorldMapBuilder.TriggersLayerId, ShadowkeyWorldMapBuilder.PathsLayerId,
        ShadowkeyWorldMapBuilder.PlacementsLayerId, ShadowkeyWorldMapBuilder.ArrivalsLayerId
    ];

    /// <summary>
    ///     alpha's placement labels, by row: the in-game names SetName sets, each followed by its script stem (rows 0 and 1;
    ///     owner card 2026-10-28, choice 5; near misses: the name alone, which a rule appending the stem only where two rows
    ///     of a zone share a name also gives here, "Goblin Chief (monsters\Goblin)", "Goblin Chief (goblin)" and "Cell Door
    ///     (door.s)"), then, unchanged, entity name, instance name, script, entity name and the two start rows.
    /// </summary>
    private static readonly string[] PlacementLabels =
    [
        "Goblin Chief (Goblin)", "Cell Door (door)", "rock", "ghost", "merchant", "coin", "Player start (superseded)",
        "Player start"
    ];

    /// <summary>alpha's placement categories, by row: kinds 2, 11, 1, none, 7 and 3, then the player start twice.</summary>
    private static readonly int[] PlacementCategories =
    [
        ShadowkeyWorldLegend.Creature, ShadowkeyWorldLegend.Door, ShadowkeyWorldLegend.Prop,
        ShadowkeyWorldLegend.Unresolved, ShadowkeyWorldLegend.Merchant, ShadowkeyWorldLegend.Item,
        ShadowkeyWorldLegend.PlayerStart, ShadowkeyWorldLegend.PlayerStart
    ];

    /// <summary>The labels of alpha's path points.</summary>
    private static readonly string[] PathLabels = ["Patrol 0", "Patrol 1", "Patrol 2"];

    /// <summary>
    ///     alpha: the game-colored floor plan (shown), then the three diagnostic rasters (hidden), over the grid's
    ///     rectangle, then triggers, paths, placements and arrivals; the inverted-row grid; eight placements in their
    ///     category at their raw positions (row 4 outside the grid; rows 6 and 7 the player start, the superseded one
    ///     disabled), three triggers in the game's frame (two with their rectangles as footprints and filled areas, labeled
    ///     with the zone their handler loads, the degenerate one a dot), the three points of the one non-empty path joined
    ///     by one line, and beta's arrival, headed a - pi/2 (near miss a + pi/2); bounds wide enough for row 4.
    /// </summary>
    [Fact]
    public async Task Alpha_PlacesEveryRowInItsCategory()
    {
        var (map, _) = await AlphaMapAsync();
        var document = map.Document;

        Assert.Equal(LayerOrder, document.Layers.Select(static layer => layer.Id));
        Assert.True(document.Layers[0].Visible);
        Assert.False(document.Layers[1].Visible);
        Assert.False(document.Layers[2].Visible);
        Assert.False(document.Layers[3].Visible);
        Assert.All(document.Layers.Take(4), static layer =>
        {
            Assert.Equal(ShadowkeyWorldMapBuilder.TerrainGroupId, layer.ExclusiveGroupId);
            var raster = Assert.Single(layer.Rasters);
            Assert.Equal(new MapRectangle(0, -768, 1024, 768), raster.Bounds);
            Assert.Equal((32, 24), (raster.Image.Width, raster.Image.Height));
        });
        Assert.Equal(ShadowkeyWorldMapBuilder.FloorPlanLabel, document.Layers[0].Label);
        Assert.Equal(ShadowkeyWorldMapBuilder.FloorLabel, document.Layers[1].Label);
        Assert.Contains("diagnostic", document.Layers[1].Label, StringComparison.Ordinal);
        Assert.DoesNotContain("unresolved", document.Layers[1].Label, StringComparison.Ordinal);
        Assert.NotNull(document.Grid);
        Assert.True(document.Grid.InvertRows);

        var placements = document.Layers[6].Markers;
        Assert.Equal(PlacementLabels, placements.Select(static marker => marker.Label));
        Assert.Equal(MapMarkerStates.Disabled, placements[6].Flags);
        Assert.Equal(MapMarkerStates.None, placements[7].Flags);
        var startHeading = Math.Tau * ShadowkeyWorldTestData.StartYaw / 65536 - Math.PI / 2;
        Assert.Equal(startHeading, placements[7].Heading!.Value, 12);
        Assert.Equal(-Math.PI / 2, placements[6].Heading!.Value, 12);
        Assert.Equal(PlacementCategories, placements.Select(static marker => marker.CategoryIndex));
        Assert.Equal(new MapPoint(384, -640), placements[0].Position);
        Assert.Equal(new MapPoint(640, -128), placements[1].Position);
        Assert.Equal(new MapPoint(-512, -2000), placements[4].Position);
        Assert.Equal(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 5), placements[5].Id);
        Assert.All(placements, static marker => Assert.Null(marker.Footprint));
        // Headings: the ground yaw of record +Z under 6r51.app's composite (Angle2 0: map +Y; the door's quarter turn:
        // map -X). Near miss: no heading (before 2026-10-27).
        Assert.Equal(Math.PI / 2, placements[0].Heading!.Value, 12);
        Assert.Equal(Math.PI, placements[1].Heading!.Value, 12);
        Assert.NotNull(placements[4].Heading);

        var triggers = document.Layers[4].Markers;
        Assert.Equal(3, triggers.Count);
        Assert.Equal(new MapPoint(256, -128), triggers[0].Position);
        Assert.Equal(new MapMarkerFootprint(-256, -128, 256, 128), triggers[0].Footprint);
        Assert.Equal("gate -> beta", triggers[0].Label);
        Assert.Equal("start -> beta ?", triggers[1].Label);
        Assert.Equal(new MapPoint(768, -512), triggers[1].Position);
        Assert.Equal(new MapMarkerFootprint(-256, -256, 256, 256), triggers[1].Footprint);
        Assert.Equal("Trigger 2", triggers[2].Label);
        Assert.Null(triggers[2].Footprint);
        Assert.Equal(new MapPoint(640, -768), triggers[2].Position);
        Assert.Equal(2, document.Layers[4].Shapes.Count);
        Assert.All(document.Layers[4].Shapes, static shape => Assert.Equal(MapShapeKind.Polygon, shape.Kind));

        var points = document.Layers[5].Markers;
        Assert.Equal(PathLabels, points.Select(static marker => marker.Label));
        Assert.Equal(new MapPoint(512, -512), points[2].Position);
        Assert.Equal(ShadowkeyWorldLegend.PathElement(0, 2), points[2].Id);
        var line = Assert.Single(document.Layers[5].Shapes);
        Assert.Equal(MapShapeKind.Polyline, line.Kind);
        Assert.Equal(3, line.Points.Count);

        var arrival = Assert.Single(document.Layers[7].Markers);
        Assert.Equal(ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.ArrivalFamily, 0), arrival.Id);
        Assert.Equal(new MapPoint(896, -640), arrival.Position);
        Assert.Equal("From beta (trigger)", arrival.Label);
        Assert.Equal(ShadowkeyWorldLegend.Arrival, arrival.CategoryIndex);
        Assert.Equal(startHeading, arrival.Heading!.Value, 12);
        Assert.NotEqual(startHeading + Math.PI, arrival.Heading!.Value, 3);

        Assert.Equal(15, document.Domain.TargetCount);
        Assert.Equal(new MapRectangle(-512, -2000, 1536, 2000), document.Bounds);
        Assert.Equal("shadowkey/zone/alpha", document.Domain.CatalogIdentity);
    }

    /// <summary>
    ///     The rasters put grid row 0 along the map's bottom: at 8 pixels a tile, the raised cell (1, 0) is the bright floor
    ///     (236, 232, 214) at pixel (12, 20), the bottom row band, and the flat cell (1, 2) above it is the dark floor
    ///     (46, 52, 44) at pixel (12, 4); the classic pane's unflipped picture has them the other way round. The solid cell
    ///     (3, 0) is dark at (28, 20) in the solid-cell layer, the open cell (0, 0) light at (4, 20), and the open cell
    ///     (3, 2) light at (28, 4), where the unflipped picture draws the solid cell.
    /// </summary>
    [Fact]
    public async Task TheRasters_PutGridRowZeroAlongTheBottom()
    {
        var (map, _) = await AlphaMapAsync();
        var floor = Assert.Single(map.Document.Layers[1].Rasters).Image;
        var solid = Assert.Single(map.Document.Layers[2].Rasters).Image;

        Assert.Equal((236, 232, 214), Pixel(floor.Pixels.Span, floor.Width, 12, 20));
        Assert.Equal((46, 52, 44), Pixel(floor.Pixels.Span, floor.Width, 12, 4));
        Assert.Equal((32, 34, 46), Pixel(solid.Pixels.Span, solid.Width, 28, 20));
        Assert.Equal((214, 212, 205), Pixel(solid.Pixels.Span, solid.Width, 4, 20));
        // Control: where the unflipped picture has the solid cell, this map has the open cell (3, 2).
        Assert.Equal((214, 212, 205), Pixel(solid.Pixels.Span, solid.Width, 28, 4));
    }

    /// <summary>
    ///     The floor plan draws alpha's two interior floors (cells (1, 1) and (2, 1); every cell lit 0, so row 4) through
    ///     surface 0 (7, 7, 0, 0, 0, texture 0, 128 texels a tile) at 8 pixels a tile, each pixel averaging 16 x 16 texels;
    ///     texture 0 stores its row index r, which the writer's table shows as entry r. Map pixel (12, 12) is picture row 11
    ///     of cell (1, 1): v / 2 over [176, 192), rows 48 to 63: (0, 3 x 17, 127.5 rounded up) = (0, 51, 128). Map pixel
    ///     (15, 15), picture row 8, averages rows 0 to 15, among them the magenta entry 6 (0x0F0F): (16, 0, 137). Border
    ///     cells draw nothing: map pixel (4, 20) (cell (0, 0)) is black, where the hidden floor ramp is not.
    /// </summary>
    [Fact]
    public async Task TheFloorPlan_DrawsTheInteriorFloorsInTheGamesColors()
    {
        var (map, _) = await AlphaMapAsync();
        var plan = Assert.Single(map.Document.Layers[0].Rasters).Image;
        var ramp = Assert.Single(map.Document.Layers[1].Rasters).Image;

        Assert.Equal((0, 51, 128), Pixel(plan.Pixels.Span, plan.Width, 12, 12));
        Assert.Equal((16, 0, 137), Pixel(plan.Pixels.Span, plan.Width, 15, 15));
        Assert.Equal((0, 0, 0), Pixel(plan.Pixels.Span, plan.Width, 4, 20));
        Assert.NotEqual((0, 0, 0), Pixel(ramp.Pixels.Span, ramp.Width, 4, 20));
    }

    /// <summary>
    ///     Without its <c>.ztx</c> a zone has no floor plan layer: the floor ramp is shown first and its label names the
    ///     file it lacks; the other layers are unchanged.
    /// </summary>
    [Fact]
    public async Task AZoneWithoutItsTextures_ShowsTheFloorRamp_NamingTheMissingFile()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        File.Delete(Path.Combine(install.Root, "alpha.ztx"));
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        Assert.Equal(LayerOrder.Skip(1), map.Document.Layers.Select(static layer => layer.Id));
        Assert.True(map.Document.Layers[0].Visible);
        Assert.StartsWith(ShadowkeyWorldMapBuilder.FloorLabel + " (no floor plan: ", map.Document.Layers[0].Label,
            StringComparison.Ordinal);
        Assert.Contains("alpha.ztx", map.Document.Layers[0].Label, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Inspection reads each row back: the door (row 1) with its tile and raw positions, open cell, row, SENT FormID
    ///     (0x49849001, from Python), entity, model, yaw, scale and its <c>.stn</c> lock; row 3's id that entities.txt lacks;
    ///     row 4 outside the grid with its applied Angle0; row 5 on the solid cell; trigger 1 with its tiles and STRG
    ///     FormID (0x4A849001); and path point (0, 2).
    /// </summary>
    [Fact]
    public async Task Describe_ReadsTheRowsBack()
    {
        var (map, entry) = await AlphaMapAsync();
        var presentation = ShadowkeyWorldInspection.MapPresentation(entry, map);
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        var door = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 1));
        // The 2D title is the marker's label (near miss: the in-game name alone, a title built apart from the label).
        Assert.Equal("Cell Door (door)", door.DisplayName);
        Assert.Contains(Property("Script loaded", "yes, from door.s"), door.Properties);
        Assert.Contains(Property("Skin", "1 (SetSkin)"), door.Properties);
        Assert.Contains(Property("Category", "Doors"), door.Properties);
        Assert.Contains(Property("Tile position (x, y, height)", "2.5, 0.5, 0.25"), door.Properties);
        Assert.Contains(Property("Raw position (24.8)", "640, 128, 64"), door.Properties);
        Assert.Contains(Property("Grid cell (column, row)", "2, 0 (open)"), door.Properties);
        Assert.Contains(Property("Source", "alpha.ent row 1"), door.Properties);
        Assert.Contains(Property("Record", "SENT 0x49849001"), door.Properties);
        Assert.Contains(Property("Instance name", "door12"), door.Properties);
        Assert.Contains(Property("Script", "door.s"), door.Properties);
        Assert.Contains(Property("Entity", "id 200: door.s (kind 11, door)"), door.Properties);
        Assert.Contains(Property("Definition record", "SDEF 0x790000C8 (Entity0200)"), door.Properties);
        Assert.Contains(Property("Model", "slot 1, slot1.bin (loaded by the zone)"), door.Properties);
        Assert.Contains(Property("Yaw (Angle2)", "16384 (90 degrees at 65,536 a turn)"), door.Properties);
        Assert.Contains(Property("Scale", "1 (raw 256)"), door.Properties);
        Assert.Contains(Property("Lock (.stn)", "resistDisarm[15]"), door.Properties);
        Assert.Contains(Property("Drawn origin height", "0 (the mesh drawer's -64, 0x10057190)"), door.Properties);
        Assert.DoesNotContain(door.Properties, static property => property.Key == "Mob settle height");

        // The kind-2 goblin stands on the flat cell (1, 2) at its floor 0; the move clamp keeps a moving mob at 128.
        var goblin = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 0));
        Assert.Contains(Property("Scale", "2 (raw 512; SetScale replaces the .ent's 256)"), goblin.Properties);
        Assert.Contains(Property("Skin", "0 (no SetSkin; the creation value is assumed)"), goblin.Properties);
        Assert.Contains(goblin.Properties, static property => property.Key == "Mob settle height" &&
                                                              property.Value.StartsWith("128 (", StringComparison.Ordinal) &&
                                                              property.Value.Contains("stored at it: no", StringComparison.Ordinal));
        Assert.Contains(Property("Element ID", "0x0100000000000001"), door.Properties);

        var ghost = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 3));
        Assert.Contains(Property("Category", "Unresolved placements"), ghost.Properties);
        Assert.Contains(Property("Entity", "id 999, which entities.txt does not hold"), ghost.Properties);
        Assert.DoesNotContain(ghost.Properties, static property => property.Key == "Definition record");
        Assert.DoesNotContain(ghost.Properties, static property => property.Key == "Model");

        var trader = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 4));
        Assert.Contains(trader.Properties, static p => p.Key == "Script loaded" &&
                                                       p.Value.StartsWith("no: the field passes", StringComparison.Ordinal));
        Assert.Contains(Property("Grid cell (column, row)", "outside the grid"), trader.Properties);
        Assert.Contains(Property("Pitch (Angle0), roll (Angle1)",
                "5, 0 (applied: E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1), 6r51.app 0x10073A70)"),
            trader.Properties);
        Assert.DoesNotContain(trader.Properties, static property => property.Key == "Angle0, Angle1");
        // Outside the grid: no settle height.
        Assert.DoesNotContain(trader.Properties, static property => property.Key == "Mob settle height");

        var coin = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 5));
        Assert.Equal("coin", coin.DisplayName);
        Assert.Contains(Property("Grid cell (column, row)", "3, 0 (solid)"), coin.Properties);
        Assert.Contains(Property("Scale", "1 (raw 256)"), coin.Properties);
        Assert.DoesNotContain(coin.Properties, static property => property.Key == "Instance name");

        var start = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, 1));
        Assert.Equal("start -> beta ?", start.DisplayName);
        Assert.Contains(Property("Category", "Trigger zones (.zon)"), start.Properties);
        Assert.Contains(Property("Tiles (x, y)", "columns 2 to 3, rows 1 to 2 (stored 2, 0, 4, 2; the game tests " +
                                                 "x0 <= column < x1, H - y1 <= row < H - y0)"), start.Properties);
        Assert.Contains(start.Properties, static p => p.Key == "On entry" &&
                                                     p.Value.StartsWith("loads beta at its player start", StringComparison.Ordinal) &&
                                                     p.Value.Contains("without case (not read)", StringComparison.Ordinal));
        var gate = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.TriggerFamily, 0));
        Assert.Contains(gate.Properties, static p => p.Key == "On entry" &&
                                                    p.Value.StartsWith("loads beta at feet (300, 200, 0)", StringComparison.Ordinal) &&
                                                    p.Value.Contains("LevelConfirm", StringComparison.Ordinal));

        var player = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 7));
        Assert.Equal("Player start", player.DisplayName);
        Assert.Contains(player.Properties, static p => p.Key == "Player start" &&
                                                      p.Value.Contains("this row is used", StringComparison.Ordinal));
        var superseded = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 6));
        Assert.Contains(Property("Player start", "the last entity-id-1 row wins: this row is superseded by row 7"),
            superseded.Properties);
        // A start row's Angle1 is the camera pitch (+0xA8), reported and not applied: never the placement composite's
        // "applied" Angle0 pitch (review PB-4; retail ffarena row 1 stores Angle1 -50).
        Assert.Contains(Property("Pitch (Angle1), roll (Angle0)", "-50, 0, reported, not applied (camera +0xA8, +0xB2)"),
            superseded.Properties);
        Assert.DoesNotContain(superseded.Properties, static p => p.Key == "Pitch (Angle0), roll (Angle1)");
        Assert.DoesNotContain(player.Properties, static p => p.Key.StartsWith("Pitch (", StringComparison.Ordinal));

        var from = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.ArrivalFamily, 0));
        Assert.Equal("From beta (trigger)", from.DisplayName);
        Assert.Contains(Property("Category", "Arrivals (SetCameraStart)"), from.Properties);
        Assert.Contains(Property("Destination", "Alpha"), from.Properties);
        Assert.Contains(Property("Feet (x, y, z)", "896, 640, 0"), from.Properties);
        Assert.Contains(Property("Eye", "650 (feet + 650, written at the first camera update, posture 1)"), from.Properties);
        Assert.Contains(Property("Source", "alpha.zon row 1"), start.Properties);
        Assert.Contains(Property("Record", "STRG 0x4A849001"), start.Properties);

        var point = Describe(presentation, elements, ShadowkeyWorldLegend.PathElement(0, 2));
        Assert.Contains(Property("Path", "Patrol (3 points)"), point.Properties);
        Assert.Contains(Property("Raw position (24.8)", "512, 512"), point.Properties);
        Assert.Contains(Property("Grid cell (column, row)", "2, 2 (open)"), point.Properties);
        Assert.Contains(Property("Source", "alpha.pth path 0, point 2"), point.Properties);
        Assert.Contains(Property("Element ID", "0x0300000000000002"), point.Properties);
    }

    [Fact]
    public async Task TheMapShowsDefinitionReferencesOnlyWithinTheRecordIdBudget()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        install.Write("entities.txt", "16777215 0 1 !last\n16777216 0 1 !beyond\n"u8.ToArray());
        install.Write("alpha.ent", ShadowkeyWorldTestData.Placements([
            new(128, 128, 0, 0, 256, 16777215, "", ""),
            new(128, 128, 0, 0, 256, 16777216, "", "")
        ]));
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var presentation = ShadowkeyWorldInspection.MapPresentation(entry, map);
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        var last = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 0));
        Assert.Contains(Property("Definition record", "SDEF 0x79FFFFFF (Entity16777215)"), last.Properties);
        var beyond = Describe(presentation, elements, ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, 1));
        Assert.Contains(Property("Entity", "id 16777216: !beyond (kind 1, static prop)"), beyond.Properties);
        Assert.DoesNotContain(beyond.Properties, static property => property.Key == "Definition record");
    }

    private static async Task<(ShadowkeyWorldMapResult Map, WorldEntry Entry)> AlphaMapAsync()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        return (map, entry);
    }

    private static MapInspectionDetails Describe(WorldMapPresentation presentation,
        IWorldElementTargets elements, ulong element)
    {
        Assert.True(elements.TryGetTarget(element, out var target));
        return presentation.Describe!(target);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    private static (int R, int G, int B) Pixel(ReadOnlySpan<byte> rgba, int width, int x, int y)
    {
        var offset = (y * width + x) * 4;
        return (rgba[offset], rgba[offset + 1], rgba[offset + 2]);
    }
}
