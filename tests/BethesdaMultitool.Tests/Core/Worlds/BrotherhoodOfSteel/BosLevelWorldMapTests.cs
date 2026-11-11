using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldTestData;
using Instances = BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldInstancesTestData;
using Objects = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneObjectFixture;
using Weapons = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneActorWeaponsFixture;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Brotherhood of Steel level map over the synthetic tree (<see cref="BosLevelWorldTestData" />, whose TST world
///     carries a 40 x 30 direct automap): the automap raster placed where the game draws it, north up, in the scene's frame,
///     and the Player1 starts as markers, described by the Inspection panel.
/// </summary>
public sealed class BosLevelWorldMapTests
{
    /// <summary>World units per automap texel, from the float 0.12 the draw loads.</summary>
    private const double UnitsPerTexel = 1.0 / 0.12f;

    /// <summary>
    ///     ⚑ TST's map: the entry offers both views; the document shares the scene's frame; the automap's center is the
    ///     union of the element boxes WITH the origin, (77.1, 160.2) (⛔ without it the y center would be 162.2); the raster
    ///     covers (West, -North, 40 / 0.12, 30 / 0.12) with West = cx - 20 / 0.12 and North = cy + 15 / 0.12 (trunc(30 / 2)
    ///     rows below the center, 15 above), and its first image row is the stored TOP row (index 2, the north edge), its last
    ///     the stored row 0 (index 1), the layer alpha 253 for GS alpha 0x40 and 0 for the transparent index 0. The two
    ///     Player1 placements are markers in placement order, the default one in the opening category facing -pi / 2 on the
    ///     map (world heading +y), and the bounds take in the first one, below the automap's south edge.
    /// </summary>
    [Fact]
    public async Task Map_PlacesTheAutomapWhereTheGameDrawsIt()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 5);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities);

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var document = map.Document;
        Assert.Equal(5, document.Domain.SourceGeneration);
        Assert.Equal(LevelId, document.Domain.CatalogIdentity);
        Assert.True(document.Coordinates.HasSameFrame(BosLevelWorldFrame.Coordinates(LevelId)));
        Assert.Equal(BosAutomapForm.Ps2Direct, map.Automap.Form);
        Assert.Equal(AutomapIndices(), map.Automap.Indices);
        Assert.Equal((-66f + 220.2f) * 0.5f, map.Placement.CenterX);
        Assert.Equal((0f + 320.4f) * 0.5f, map.Placement.CenterY);
        Assert.NotEqual((4f + 320.4f) * 0.5f, map.Placement.CenterY);
        var automapLayer = BosLevelWorldMapBuilder.Layer(document, BosLevelWorldMapBuilder.AutomapLayerId);
        var startsLayer = BosLevelWorldMapBuilder.Layer(document, BosLevelWorldMapBuilder.StartsLayerId);
        Assert.NotNull(automapLayer);
        Assert.NotNull(startsLayer);

        var raster = Assert.Single(automapLayer.Rasters);
        var west = map.Placement.CenterX - 20 * UnitsPerTexel;
        var north = map.Placement.CenterY + 15 * UnitsPerTexel;
        Assert.Equal(west, raster.Bounds.X, 3);
        Assert.Equal(-north, raster.Bounds.Y, 3);
        Assert.Equal(40 * UnitsPerTexel, raster.Bounds.Width, 3);
        Assert.Equal(30 * UnitsPerTexel, raster.Bounds.Height, 3);
        Assert.Equal((AutomapWidth, AutomapHeight), (raster.Image.Width, raster.Image.Height));
        var pixels = raster.Image.Pixels.ToArray();
        Assert.Equal((20, 180, 14, 253), Pixel(pixels, 0, 0));
        Assert.Equal((10, 190, 7, 253), Pixel(pixels, 0, AutomapHeight - 1));
        Assert.Equal((0, 200, 0, 0), Pixel(pixels, 35, 0));

        var markers = startsLayer.Markers;
        Assert.Equal(2, markers.Count);
        Assert.Equal(BosLevelWorldMapBuilder.StartElement(0), markers[0].Id);
        Assert.Equal(new MapPoint(10, -20), markers[0].Position);
        Assert.Equal("Player1", markers[0].Label);
        Assert.Equal(BosLevelWorldMapBuilder.OtherStartCategory, markers[0].CategoryIndex);
        Assert.Equal(0x0100_0000_0000_0002UL, markers[1].Id);
        Assert.Equal(new MapPoint(106, -41), markers[1].Position);
        Assert.Equal("Player1 from OTHER_1", markers[1].Label);
        Assert.Equal(BosLevelWorldMapBuilder.OpeningStartCategory, markers[1].CategoryIndex);
        Assert.Equal(-Math.PI / 2, markers[1].Heading ?? double.NaN, 9);
        Assert.Equal(2, document.Domain.TargetCount);
        Assert.Equal(7, document.Legend.Categories.Count);
        Assert.Equal(-20, document.Bounds.Y + document.Bounds.Height, 3);
        Assert.Equal(raster.Bounds.Y, document.Bounds.Y, 3);
    }

    /// <summary>
    ///     ⚑ TST's map carries the raster layers (bos-map-layers, design 3.A.7; owner call O-1): bos.top, bos.lighting,
    ///     bos.height, bos.automap, then the marker layers bos.starts, bos.objects and bos.actors (bos-level-instances) in
    ///     that order; the four rasters in the exclusive group bos.raster, the top view visible and the other three hidden,
    ///     the three marker layers visible and in no group (TST places no drawn-class record, so the object and actor layers
    ///     are empty); the top view, lighting and height streamed (a tile source each, the height one painting heights), the
    ///     automap a placed raster with the bounds above; the result carries the tile sources. ⛔ Near miss: the builder
    ///     without tile sources (the null path) keeps the automap alone, visible and in no group, with the marker layers.
    /// </summary>
    [Fact]
    public async Task Map_HasTheRasterLayersInOneGroup()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 5);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var layers = map.Document.Layers;
        Assert.Equal([BosLevelWorldTopView.TopLayerId, BosLevelWorldTopView.LightingLayerId,
                BosLevelWorldTopView.HeightLayerId, BosLevelWorldMapBuilder.AutomapLayerId,
                BosLevelWorldMapBuilder.StartsLayerId, BosLevelWorldMapBuilder.ObjectsLayerId,
                BosLevelWorldMapBuilder.ActorsLayerId],
            layers.Select(static layer => layer.Id));
        Assert.All(layers.Take(4),
            static layer => Assert.Equal(BosLevelWorldTopView.RasterGroupId, layer.ExclusiveGroupId));
        Assert.All(layers.Skip(4), static layer => Assert.Null(layer.ExclusiveGroupId));
        Assert.Equal([true, false, false, false, true, true, true], layers.Select(static layer => layer.Visible));
        Assert.Empty(layers[5].Markers);
        Assert.Empty(layers[6].Markers);
        Assert.NotNull(map.Tiles);
        Assert.Same(map.Tiles.Top, layers[0].TileSource);
        Assert.Same(map.Tiles.Lighting, layers[1].TileSource);
        Assert.Same(map.Tiles.Height, layers[2].TileSource);
        Assert.Equal([TopDownPaint.Surface, TopDownPaint.Surface, TopDownPaint.Height],
            map.Tiles.All.Select(static tiles => tiles.Paint));
        Assert.Null(layers[3].TileSource);
        var raster = Assert.Single(layers[3].Rasters);
        Assert.Equal(BosLevelWorldFrame.AutomapBounds(map.Placement), raster.Bounds);
        Assert.Equal(BosLevelWorldTopView.TopLayerLabel, layers[0].Label);

        var level = await source.LoadLevelAsync(LevelId, token);
        Assert.NotNull(level);
        var bare = BosLevelWorldMapBuilder.Build(level, source, 5, token);
        Assert.Equal([BosLevelWorldMapBuilder.AutomapLayerId, BosLevelWorldMapBuilder.StartsLayerId,
                BosLevelWorldMapBuilder.ObjectsLayerId, BosLevelWorldMapBuilder.ActorsLayerId],
            bare.Document.Layers.Select(static layer => layer.Id));
        Assert.True(bare.Document.Layers[0].Visible);
        Assert.Null(bare.Document.Layers[0].ExclusiveGroupId);
        Assert.Null(bare.Tiles);
    }

    /// <summary>
    ///     ⚑ The Inspection panel reads a start back: the default Player1 (placement 2) is where the 3D view opens, at stored
    ///     position (106, 41, 3) and angle 16384, on automap column 23, stored row 0, whose GS alpha 0x40 the game draws; the
    ///     first Player1 (placement 0) is not, and lies two rows south of the automap. Both name how the automap is stored,
    ///     what the map's layers show (review D-7: the layers note, the top view's actors stated) and what the automap layer
    ///     shows. ⛔ Near miss: the automap-only note the map gave before the raster layers.
    /// </summary>
    [Fact]
    public async Task Map_DescribesTheStarts()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldDocumentSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var presentation = await source.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        Assert.True(elements.TryGetTarget(BosLevelWorldMapBuilder.StartElement(2), out var opening));
        var details = presentation.Describe!(opening);

        Assert.Equal("Player1 from OTHER_1", details.DisplayName);
        var properties = details.Properties.ToDictionary(static pair => pair.Key, static pair => pair.Value);
        Assert.Equal("Start the 3D view opens at", properties["Category"]);
        Assert.Equal("2", properties["Placement"]);
        Assert.Equal("106, 41, 3", properties["Position (x, y, z)"]);
        Assert.Equal("16384 (90 degrees from +x toward +y)", properties["Angle"]);
        Assert.Equal("from=OTHER_1; default=1", properties["Properties"]);
        Assert.Equal("yes", properties["Opens the 3D view"]);
        Assert.Equal("column 23, stored row 0 (row 0 south), GS alpha 64: drawn", properties["Automap texel"]);
        Assert.Equal("PS2 PSMT4, 40 x 30 texels, one direct PSMT4 transfer (16-color CLUT)", properties["Automap"]);
        Assert.Equal(BosLevelWorldMapBuilder.LayersNote, properties["Map shows"]);
        Assert.NotEqual(BosLevelWorldMapBuilder.StaticNote, properties["Map shows"]);
        Assert.Contains(BosLevelWorldTopView.ActorsNote, properties["Map shows"], StringComparison.Ordinal);
        Assert.Equal(BosLevelWorldMapBuilder.StaticNote, properties["Automap layer shows"]);
        Assert.Equal("0x0100000000000002", properties["Element ID"]);

        Assert.True(elements.TryGetTarget(BosLevelWorldMapBuilder.StartElement(0), out var other));
        var first = presentation.Describe(other).Properties.ToDictionary(static pair => pair.Key,
            static pair => pair.Value);
        Assert.Equal("Other Player1 starts (entered from another level)", first["Category"]);
        Assert.Equal("no", first["Opens the 3D view"]);
        Assert.Equal("team=1", first["Properties"]);
        Assert.Equal("column 11, stored row -2: outside the automap", first["Automap texel"]);
    }

    /// <summary>
    ///     The 3D view's "Not drawn" line (review D-7): actors stand at frame 0 of their rest animation (S9c), not in a bind
    ///     pose, and the automap is one of the 2D layers. ⛔ Near miss: the former text, "(bind pose)" and "the game's automap
    ///     is the 2D view".
    /// </summary>
    [Fact]
    public void NotDrawn_NamesTheRestPoseAndTheLayers()
    {
        Assert.Equal(
            "the actors' animation past frame 0 of their rest animation, the environment reflection, the water's ripple; " +
            "the placement markers are non-drawing nodes (scene.markers); the game's automap is one of the 2D layers",
            BosLevelWorldInspection.NotDrawn);
        Assert.DoesNotContain("bind pose", BosLevelWorldInspection.NotDrawn, StringComparison.Ordinal);
        Assert.DoesNotContain("is the 2D view", BosLevelWorldInspection.NotDrawn, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The object and actor markers (bos-level-instances, design 4.B.4): one per placement that passes the
    ///     placed-object pass's record checks, carrying its 3D instance's identity: the crate (object 4, world-object
    ///     category, at (400, -200) on the map, labeled by its name) and the missing-mesh record (object 8: it passes the
    ///     record checks; whether its mesh draws is the scene's to say) on bos.objects, the gunslinger (actor 9) on
    ///     bos.actors; the legend has 7 categories and the inspection domain counts every marker (2 starts + 3). The map's
    ///     bounds take in the crate east of the automap's rectangle (review D-14). ⛔ Near misses: the meshless (5),
    ///     loose-item (6, class 3 with +0xC0 = 2) and debris (7, class 12) placements have no marker; the automap's own
    ///     rectangle ends west of the crate; the map load reads no model (the level's element table is still unset).
    /// </summary>
    [Fact]
    public async Task Map_MarksTheObjectsAndActors_WithTheirInstanceIds()
    {
        using var install = Instances.CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 5);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var document = map.Document;
        var objects = BosLevelWorldMapBuilder.Layer(document, BosLevelWorldMapBuilder.ObjectsLayerId);
        var actors = BosLevelWorldMapBuilder.Layer(document, BosLevelWorldMapBuilder.ActorsLayerId);
        Assert.NotNull(objects);
        Assert.NotNull(actors);
        Assert.Equal([0x0200_0000_0000_0004UL, 0x0200_0000_0000_0008UL], objects.Markers.Select(static m => m.Id));
        Assert.Equal([Objects.CrateName, Instances.MissingName], objects.Markers.Select(static m => m.Label));
        Assert.All(objects.Markers,
            static marker => Assert.Equal(BosLevelWorldMapBuilder.WorldObjectCategory, marker.CategoryIndex));
        Assert.Equal(new MapPoint(Instances.CrateX, -200), objects.Markers[0].Position);
        var actor = Assert.Single(actors.Markers);
        Assert.Equal(BosLevelWorldIds.ActorElement(Instances.Gunslinger), actor.Id);
        Assert.Equal(Weapons.GunslingerName, actor.Label);
        Assert.Equal(BosLevelWorldMapBuilder.ActorCategory, actor.CategoryIndex);
        Assert.Equal(new MapPoint(100, -150), actor.Position);
        foreach (var absent in new[] { Instances.Invisible, Instances.LooseItem, Instances.Debris })
        {
            Assert.DoesNotContain(objects.Markers, marker => marker.Id == BosLevelWorldIds.ObjectElement(absent));
        }

        Assert.Equal(7, document.Legend.Categories.Count);
        Assert.Equal(5, document.Domain.TargetCount);
        var automap = BosLevelWorldFrame.AutomapBounds(map.Placement);
        Assert.True(automap.X + automap.Width < Instances.CrateX);
        Assert.Equal(Instances.CrateX, document.Bounds.X + document.Bounds.Width, 3);
        Assert.Null(map.Level.Elements);
    }

    /// <summary>
    ///     ⚑ The height layer starts Gray (owner note of 2026-10-28: Gray the default) at the source's generation, and the
    ///     surface layers carry no look. ⛔ Near misses: a per-game default (the World tab gives every game but New Vegas
    ///     Green); a look on a surface source.
    /// </summary>
    [Fact]
    public async Task Map_HeightTiles_StartGray()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 5);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(map.Tiles);
        Assert.Same(TopDownHeightLook.Gray, map.Tiles.Height.HeightLook);
        Assert.Equal(5, map.Tiles.Height.Generation);
        Assert.Null(map.Tiles.Top.HeightLook);
        Assert.Null(map.Tiles.Lighting.HeightLook);
    }

    /// <summary>
    ///     ⚑ The Maps pane's choice reaches the height layer alone: <see cref="TopDownHeightLook.ApplyTo" /> changes one source
    ///     (its generation 5 to 6, its look Colorful) and leaves the top view and the lighting at generation 5; the same
    ///     look again changes none. ⛔ Near misses: applying to every tile source (a surface source refuses a look); a
    ///     choice found by another layer id.
    /// </summary>
    [Fact]
    public async Task Map_ApplyLook_ChangesTheHeightLayerOnly()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 5);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.NotNull(map.Tiles);

        Assert.Equal(1, TopDownHeightLook.ApplyTo(map.Document, TopDownHeightLook.Colorful));

        Assert.Same(TopDownHeightLook.Colorful, map.Tiles.Height.HeightLook);
        Assert.Equal(6, map.Tiles.Height.Generation);
        Assert.Equal(5, map.Tiles.Top.Generation);
        Assert.Equal(5, map.Tiles.Lighting.Generation);
        Assert.Equal(0, TopDownHeightLook.ApplyTo(map.Document, TopDownHeightLook.Colorful));
        Assert.Equal(0, TopDownHeightLook.ApplyTo(null, TopDownHeightLook.Amber));
        Assert.Equal(6, map.Tiles.Height.Generation);
    }

    /// <summary>
    ///     The legend categories of the drawn classes (0 actor, 1 world object, 2 weapon, 3 item, 13 trap) and the refusal
    ///     of any other class.
    /// </summary>
    [Fact]
    public void CategoryOf_FollowsTheClass()
    {
        Assert.Equal([2, 3, 4, 5, 6], new uint[] { 0, 1, 2, 3, 13 }.Select(BosLevelWorldMapBuilder.CategoryOf));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosLevelWorldMapBuilder.CategoryOf(12));
    }

    /// <summary>The identities of start markers decode back to their placement; any other identity does not.</summary>
    [Fact]
    public void StartElement_RoundTrips()
    {
        Assert.True(BosLevelWorldMapBuilder.TryDecodeStart(BosLevelWorldMapBuilder.StartElement(191), out var index));
        Assert.Equal(191, index);
        Assert.False(BosLevelWorldMapBuilder.TryDecodeStart(BosLevelWorldIds.GeometryElement, out _));
        Assert.False(BosLevelWorldMapBuilder.TryDecodeStart(0x0200_0000_0000_0001UL, out _));
    }

    private static (int R, int G, int B, int A) Pixel(byte[] rgba, int x, int y)
    {
        var at = (y * AutomapWidth + x) * 4;
        return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
    }
}
