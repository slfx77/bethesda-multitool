using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldTestData;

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
        Assert.Equal(2, document.Layers.Count);
        Assert.Equal(BosLevelWorldMapBuilder.AutomapLayerId, document.Layers[0].Id);
        Assert.Equal(BosLevelWorldMapBuilder.StartsLayerId, document.Layers[1].Id);

        var raster = Assert.Single(document.Layers[0].Rasters);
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

        var markers = document.Layers[1].Markers;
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
        Assert.Equal(2, document.Legend.Categories.Count);
        Assert.Equal(-20, document.Bounds.Y + document.Bounds.Height, 3);
        Assert.Equal(raster.Bounds.Y, document.Bounds.Y, 3);
    }

    /// <summary>
    ///     ⚑ The Inspection panel reads a start back: the default Player1 (placement 2) is where the 3D view opens, at stored
    ///     position (106, 41, 3) and angle 16384, on automap column 23, stored row 0, whose GS alpha 0x40 the game draws; the
    ///     first Player1 (placement 0) is not, and lies two rows south of the automap. Both name how the automap is stored
    ///     and what the static layer shows.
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
        Assert.Equal(BosLevelWorldMapBuilder.StaticNote, properties["Map shows"]);
        Assert.Equal("0x0100000000000002", properties["Element ID"]);

        Assert.True(elements.TryGetTarget(BosLevelWorldMapBuilder.StartElement(0), out var other));
        var first = presentation.Describe(other).Properties.ToDictionary(static pair => pair.Key,
            static pair => pair.Value);
        Assert.Equal("Other Player1 starts (entered from another level)", first["Category"]);
        Assert.Equal("no", first["Opens the 3D view"]);
        Assert.Equal("team=1", first["Properties"]);
        Assert.Equal("column 11, stored row -2: outside the automap", first["Automap texel"]);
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
