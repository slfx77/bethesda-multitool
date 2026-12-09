using BethesdaMultitool.Core.Worlds.OblivionMobile;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     The map document of a synthetic Oblivion mobile level (<see cref="OblivionMobileWorldTestData" />): its layers, where
///     each raster, marker and footprint lies (hand-computed from the engine projection <c>((u - v) * 16, (u + v) * 8)</c>),
///     that the rasters agree with the grid, and the Inspection text.
/// </summary>
public sealed class OblivionMobileWorldMapDocumentTests
{
    private static readonly string[] AlphaLayers =
    [
        OblivionMobileWorldMapBuilder.ArtLayerId, OblivionMobileWorldMapBuilder.PassabilityLayerId,
        OblivionMobileWorldMapBuilder.LiveArtLayerId, OblivionMobileWorldMapBuilder.GridLayerId,
        OblivionMobileWorldMapBuilder.HalfBlockersLayerId, OblivionMobileWorldMapBuilder.LiveTilesLayerId
    ];

    private static readonly string[] BetaLayers =
    [
        OblivionMobileWorldMapBuilder.PassabilityLayerId, OblivionMobileWorldMapBuilder.GridLayerId,
        OblivionMobileWorldMapBuilder.HalfBlockersLayerId, OblivionMobileWorldMapBuilder.LiveTilesLayerId
    ];

    /// <summary>The inspector gives the side of each retail half-blocker and retains the stored value.</summary>
    [Theory]
    [InlineData(2, "2 (screen-left half blocked, including center)")]
    [InlineData(3, "3 (screen-left half blocked, including center)")]
    [InlineData(4, "4 (screen-right half blocked, including center)")]
    [InlineData(5, "5 (screen-right half blocked, including center)")]
    public void InspectionNamesTheBlockedSide(byte value, string expected)
    {
        Assert.Equal(expected, OblivionMobileWorldInspection.Passability(value));
    }

    /// <summary>The element of tile 7 at cell (2, 0): family 1, cell index 0 * 3 + 2.</summary>
    private const ulong WallElement = (1UL << 56) | 2;

    /// <summary>The element of tile 9 at cell (0, 1): family 1, cell index 1 * 3 + 0.</summary>
    private const ulong UndefinedTileElement = (1UL << 56) | 3;

    /// <summary>The element of the half-cell blocker at cell (0, 1): family 2, cell index 3.</summary>
    private const ulong HalfBlockerElement = (2UL << 56) | 3;

    /// <summary>alpha's live object tiles in the engine's draw walk: (0, 1) before (2, 0).</summary>
    private static readonly ulong[] LiveTileOrder = [UndefinedTileElement, WallElement];

    /// <summary>
    ///     alpha's layers, in order: the background group (the tile art shown, the passability hidden), the live object art,
    ///     the grid, then the two marker layers. Rasters: the background art covers every diamond, (-32, 0, 80, 40); the live
    ///     art is the wall alone, cell (2, 0)'s box (16, 16) moved by dy -24, (16, -8, 32, 40); the passability the grid's
    ///     box. Bounds: their union, (-32, -8, 80, 48). No Shared grid (it cannot describe diamonds); seven grid lines.
    /// </summary>
    [Fact]
    public async Task Alpha_LayersAndRasters_LieWhereTheProjectionPutsThem()
    {
        var (document, _) = await LoadAsync("alpha");

        Assert.Equal(AlphaLayers, document.Layers.Select(static layer => layer.Id));
        var art = Layer(document, OblivionMobileWorldMapBuilder.ArtLayerId);
        var passability = Layer(document, OblivionMobileWorldMapBuilder.PassabilityLayerId);
        Assert.Equal(OblivionMobileWorldMapBuilder.BackgroundGroupId, art.ExclusiveGroupId);
        Assert.Equal(OblivionMobileWorldMapBuilder.BackgroundGroupId, passability.ExclusiveGroupId);
        Assert.True(art.Visible);
        Assert.False(passability.Visible);
        Assert.Equal(new MapRectangle(-32, 0, 80, 40), Raster(document, OblivionMobileWorldMapBuilder.ArtLayerId).Bounds);
        Assert.Equal(new MapRectangle(16, -8, 32, 40),
            Raster(document, OblivionMobileWorldMapBuilder.LiveArtLayerId).Bounds);
        Assert.Equal(new MapRectangle(-32, 0, 80, 40),
            Raster(document, OblivionMobileWorldMapBuilder.PassabilityLayerId).Bounds);
        Assert.Equal(new MapRectangle(-32, -8, 80, 48), document.Bounds);
        Assert.Null(document.Grid);
        Assert.Equal(OblivionMobileWorldFrame.Units, document.Coordinates.Units);

        var lines = Layer(document, OblivionMobileWorldMapBuilder.GridLayerId).Shapes;
        Assert.Equal(7, lines.Count);
        Assert.Equal([new MapPoint(0, 0), new MapPoint(-32, 16)], lines[0].Points);
        Assert.Equal([new MapPoint(0, 0), new MapPoint(48, 24)], lines[4].Points);
    }

    /// <summary>
    ///     The rasters agree with the grid: at each cell's center the background art shows that cell's tile (stone only at
    ///     (2, 1), floor elsewhere) and the passability shows its value (blocked (1, 0) and the half-blocker (0, 1) green, the
    ///     rest slate). The diamond-masked tiles keep a neighbour's art off each center, so a raster placed at any other
    ///     origin reads the wrong cell or nothing.
    /// </summary>
    [Fact]
    public async Task Alpha_Rasters_AgreeWithTheGrid()
    {
        var (document, _) = await LoadAsync("alpha");
        var art = Raster(document, OblivionMobileWorldMapBuilder.ArtLayerId);
        var passability = Raster(document, OblivionMobileWorldMapBuilder.PassabilityLayerId);

        for (var j = 0; j < OblivionMobileWorldTestData.AlphaHeight; j++)
        {
            for (var i = 0; i < OblivionMobileWorldTestData.AlphaWidth; i++)
            {
                var center = OblivionMobileWorldFrame.CellCenter(i, j);
                var expected = (i, j) == (2, 1) ? OblivionMobileWorldTestData.Stone : OblivionMobileWorldTestData.Floor;
                Assert.Equal((expected.R, expected.G, expected.B, (byte)255), Pixel(art, center));
                var blocked = (i, j) is (1, 0) or (0, 1);
                Assert.Equal(blocked ? (byte)176 : (byte)46, Pixel(passability, center).G);
            }
        }
    }

    /// <summary>
    ///     Markers: the live object tiles in the engine's draw walk (tile 9 at (0, 1) first, then the wall at (2, 0)), each at
    ///     its cell's center; the wall carries its art rectangle as its footprint, (-16, -32) to (16, 8) about (32, 24), and
    ///     tile 9 (which the atlas does not define) none; the half-cell blocker at (0, 1), labeled with its value, in the
    ///     category hidden by default.
    /// </summary>
    [Fact]
    public async Task Alpha_Markers_StandAtTheirCells()
    {
        var (document, _) = await LoadAsync("alpha");

        var live = Layer(document, OblivionMobileWorldMapBuilder.LiveTilesLayerId).Markers;
        Assert.Equal(LiveTileOrder, live.Select(static marker => marker.Id));
        var undefined = live[0];
        Assert.Equal(new MapPoint(-16, 16), undefined.Position);
        Assert.Equal("tile 9", undefined.Label);
        Assert.Null(undefined.Footprint);
        var wall = live[1];
        Assert.Equal(new MapPoint(32, 24), wall.Position);
        Assert.Equal("tile 7", wall.Label);
        Assert.Equal(new MapMarkerFootprint(-16, -32, 16, 8), wall.Footprint);
        Assert.All(live, static marker => Assert.Equal(OblivionMobileWorldLegend.LiveTile, marker.CategoryIndex));

        var blocker = Assert.Single(Layer(document, OblivionMobileWorldMapBuilder.HalfBlockersLayerId).Markers);
        Assert.Equal(HalfBlockerElement, blocker.Id);
        Assert.Equal(new MapPoint(-16, 16), blocker.Position);
        Assert.Equal("passability 3", blocker.Label);
        Assert.False(document.Legend.Categories[OblivionMobileWorldLegend.HalfBlocker].VisibleByDefault);
        Assert.True(document.Legend.Categories[OblivionMobileWorldLegend.LiveTile].VisibleByDefault);
    }

    /// <summary>
    ///     Inspection reads the cell back: the wall names its cell, the engine world corner (256, 0), its layer, its tile id,
    ///     its atlas frame (sheet, rectangle, draw offset), the tile ids of both layers at the cell, the cell's passability,
    ///     the source cell index and the level's OMAP record; tile 9 says the atlas defines no such tile and that its cell is
    ///     a half-cell blocker; the blocker itself carries no tile.
    /// </summary>
    [Fact]
    public async Task Alpha_Inspection_ReadsTheCellBack()
    {
        var (document, presentation) = await LoadAsync("alpha");
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);
        Assert.Same(presentation.Elements, elements);

        Assert.True(elements.TryGetTarget(WallElement, out var wallTarget));
        var wall = presentation.Describe!(wallTarget);
        Assert.Equal("tile 7", wall.DisplayName);
        Assert.Equal(
        [
            Property("Category", "Live object layer tiles (the last .jtm layer)"),
            Property("Cell (column i, row j)", "2, 0"),
            Property("World position of the cell's corner", "256, 0 (128 units a cell)"),
            Property("Layer", "tile layer 2 of 2, the live object layer (.jtm layer 2, counting passability as 0)"),
            Property("Tile id", "7"),
            Property("Atlas frame",
                "alpha.cml: /wall.png at (0, 0), 32 x 40, drawn at (0, -24) from the cell's diamond box"),
            Property("Tiles at the cell (layers 1 to 2)", "1, 7"),
            Property("Passability", "0 (open)"),
            Property("Source", "alpha.jtm, cell index 2 (j * 3 + i)"),
            Property("Record", "OMAP 0x4C026849"),
            Property("Element ID", "0x0100000000000002")
        ], wall.Properties);

        Assert.True(elements.TryGetTarget(UndefinedTileElement, out var undefinedTarget));
        var undefined = presentation.Describe(undefinedTarget);
        Assert.Contains(Property("Atlas frame", "none: alpha.cml defines no tile 9"), undefined.Properties);
        Assert.Contains(Property("Passability", "3 (screen-left half blocked, including center)"),
            undefined.Properties);
        Assert.Contains(Property("Tiles at the cell (layers 1 to 2)", "1, 9"), undefined.Properties);

        Assert.True(elements.TryGetTarget(HalfBlockerElement, out var blockerTarget));
        var blocker = presentation.Describe(blockerTarget);
        Assert.Equal("passability 3", blocker.DisplayName);
        Assert.Contains(Property("Category", "Half-cell blockers (passability 2 to 5)"), blocker.Properties);
        Assert.DoesNotContain(blocker.Properties, static property => property.Key == "Tile id");
        Assert.Equal(3, document.Domain.TargetCount);
    }

    /// <summary>
    ///     beta has no atlas: no tile art layer, its passability shown instead (visible, the only background), its live
    ///     tile still a marker whose inspection says why it draws no art.
    /// </summary>
    [Fact]
    public async Task Beta_WithoutAnAtlas_ShowsItsPassabilityAndCells()
    {
        var (document, presentation) = await LoadAsync("beta");

        Assert.Equal(BetaLayers, document.Layers.Select(static layer => layer.Id));
        Assert.True(Layer(document, OblivionMobileWorldMapBuilder.PassabilityLayerId).Visible);
        var tile = Assert.Single(Layer(document, OblivionMobileWorldMapBuilder.LiveTilesLayerId).Markers);
        Assert.Equal(new MapPoint(0, 8), tile.Position);
        Assert.True(presentation.ResolveElements()!.TryGetTarget(tile.Id, out var target));
        Assert.Contains(
            Property("Atlas frame", "none: no tile art (no script loads beta.jtm, so its atlas is unknown (a .jtm never " +
                                    "names its atlas); scripts that do not read: broken.scr)"),
            presentation.Describe!(target).Properties);
    }

    private static async Task<(MapDocument Document, WorldMapPresentation Presentation)> LoadAsync(string stem)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        await using var source = OblivionMobileWorldDocumentSource.Open(install.Root, 1);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-mobile/level/" + stem, out var entry));
        var presentation = await source.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        return (presentation.Document, presentation);
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return document.Layers.Single(layer => layer.Id == id);
    }

    private static MapRaster Raster(MapDocument document, string id)
    {
        return Assert.Single(Layer(document, id).Rasters);
    }

    /// <summary>The raster pixel under a map point (map units are the raster's pixels).</summary>
    private static (byte R, byte G, byte B, byte A) Pixel(MapRaster raster, MapPoint point)
    {
        var x = (int)(point.X - raster.Bounds.X);
        var y = (int)(point.Y - raster.Bounds.Y);
        var pixels = raster.Image.Pixels.Span;
        var offset = (y * raster.Image.Width + x) * 4;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
