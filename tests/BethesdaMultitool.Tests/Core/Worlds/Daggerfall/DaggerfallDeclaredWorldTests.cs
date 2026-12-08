using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     DF-DEMO-DETECT S6 to S8 on synthetic installs: the world map of an install whose WOODS.WLD declares and tiles to
///     its own size (a 3 x 2 world, the 1996 demos' 28 x 25 in miniature) is drawn in that frame; an overlay of another
///     size is not drawn and says why; such an install's wildernesses are listed with the stated reason; and an install
///     the 1995 demos' way (TEXT.RSC beside FALL.EXE, no MAPS.BSA) gets the world map of the overlays it ships, with no
///     place and the reason. Every file is written by test fixtures from the layouts the readers document
///     (<see cref="DaggerfallDeclaredWorldFixture" />, <see cref="DaggerfallMapsFixture" />,
///     <see cref="DaggerfallWorldTestData" />).
/// </summary>
public sealed class DaggerfallDeclaredWorldTests
{
    /// <summary>The stored climate value under the farm (its map column 1 is stored column 2).</summary>
    private const byte FarmClimate = 231;

    /// <summary>
    ///     The map view's width in DIPs in the 1,920 x 1,080 look window: retail's map fits it at 1.341 DIPs a pixel.
    /// </summary>
    private const double FitWidth = 1491.5;

    /// <summary>
    ///     The map view's height in DIPs in the look window: the 1996 demos' map fits it at 30.384 DIPs a pixel.
    /// </summary>
    private const double FitHeight = 844;

    /// <summary>
    ///     A 3 x 2 world: WOODS.WLD with heights 10 y + x + 1, CLIMATE.PAK and POLITIC.PAK of 4 x 2 values (the farm's
    ///     stored cell 231 and 147 in fills of 223 and 64), and MAPS.BSA holding one location, Test Farm, in region 19
    ///     at map pixel (1, 0): longitude 192 and latitude 192 (row H - 1 - 192 / 128 = 0; the retail frame would put
    ///     it on row 498).
    /// </summary>
    private static DaggerfallWorldTestData.Install DeclaredInstall(byte[]? politic = null)
    {
        var install = new DaggerfallWorldTestData.Install();
        install.Write("ARENA2/WOODS.WLD",
            DaggerfallDeclaredWorldFixture.Woods(3, 2, static (x, y) => (byte)(10 * y + x + 1)));
        install.Write("ARENA2/CLIMATE.PAK", DaggerfallDeclaredWorldFixture.Pak(4, 2, 223, (2, 0, FarmClimate)));
        install.Write("ARENA2/POLITIC.PAK", politic ?? DaggerfallDeclaredWorldFixture.Pak(4, 2, 64, (2, 0, 147)));
        install.Write("ARENA2/MAPS.BSA", DaggerfallMapsFixture.Archive(new Dictionary<int,
            IReadOnlyList<DaggerfallMapsFixture.Location>>
        {
            [19] = [DaggerfallMapsFixture.Make("Test Farm", 192, 192, 3, 300)]
        }));
        return install;
    }

    /// <summary>
    ///     S6: the 3 x 2 world map's document lies over (-1, 0, 4, 2), the heightmap over (0, 0, 3, 2) with pixel (0,
    ///     1) at 11 (a transposed or retail-width index reads another byte), both overlays over (-1, 0, 4, 2), and Test
    ///     Farm's marker at the center of map pixel (1, 0), over the climate overlay's stored column 2 holding 231, and
    ///     the map-pixel grid bounded to the world's (0, 0, 3, 2) while the overlays keep column -1: at fit its lines run
    ///     from column 0 to 3 and row 0 to 2 and its six labels name the six pixels. Near miss: the retail frame places
    ///     the marker on row 498, outside the document, and draws the overlays over (-1, 0, 1,001, 500); bounds taken
    ///     from the document rectangle would line and label column -1 over the overlays' stored column 0.
    /// </summary>
    [Fact]
    public async Task WorldMap_OfADeclaredWorld_IsDrawnInItsOwnFrame()
    {
        using var install = DeclaredInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        var document = map.Document;
        Assert.Equal(new MapRectangle(-1, 0, 4, 2), document.Bounds);
        var elevation = Assert.Single(document.Layers[0].Rasters);
        Assert.Equal(new MapRectangle(0, 0, 3, 2), elevation.Bounds);
        Assert.Equal((3, 2), (elevation.Image.Width, elevation.Image.Height));
        Assert.Equal((11, 11, 11), Rgb(elevation, 0, 1));
        var climate = Assert.Single(document.Layers[1].Rasters);
        Assert.Equal(new MapRectangle(-1, 0, 4, 2), climate.Bounds);
        Assert.Equal(new MapRectangle(-1, 0, 4, 2), Assert.Single(document.Layers[2].Rasters).Bounds);
        var farm = Assert.Single(document.Layers[3].Markers);
        Assert.Equal("Test Farm", farm.Label);
        Assert.Equal(new MapPoint(1.5, 0.5), farm.Position);
        Assert.Equal(DaggerfallWorldMapBuilder.LocationsLayerId, document.Layers[3].Id);
        Assert.Equal("Locations", document.Layers[3].Label);
        var hue = VoxelHue(FarmClimate);
        Assert.Equal(hue, Rgb(climate, 2, 0));
        Assert.NotEqual(hue, Rgb(climate, 1, 0));
        var grid = document.Grid;
        Assert.NotNull(grid);
        Assert.Equal(new MapGridCellRange(0, 0, 3, 2), grid.CellBounds);
        Assert.False(grid.Contains(new MapGridCell(-1, 0)));
        Assert.True(grid.Contains(new MapGridCell(2, 1)));
        var labels = new List<MapGridLabel>();
        var plan = MapGridDrawPlan.Build(grid, MapViewportState.Fit(document.Bounds, FitWidth, FitHeight), labels);
        Assert.Equal(MapGridLineState.Drawn, plan.Lines);
        Assert.Equal((0L, 3L, 0L, 2L),
            (plan.FirstColumnLine, plan.LastColumnLine, plan.FirstRowLine, plan.LastRowLine));
        Assert.Equal(6, labels.Count);
        Assert.DoesNotContain(labels, static label => label.Cell.Column < 0);
    }

    /// <summary>
    ///     S6: an overlay whose size is not the world's (W + 1) x H is not drawn, its layer saying so with both sizes
    ///     (a 5 x 2 POLITIC.PAK over the 3 x 2 world, which needs 4 x 2); the fitting CLIMATE.PAK is still drawn. Near
    ///     miss: stretching or clipping the overlay over the world.
    /// </summary>
    [Fact]
    public async Task WorldMap_AnOverlayOfAnotherSize_IsNotDrawn_AndSaysWhy()
    {
        using var install = DeclaredInstall(DaggerfallDeclaredWorldFixture.Pak(5, 2, 64));
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        var politic = map.Document.Layers[2];
        Assert.Equal(DaggerfallWorldMapBuilder.PoliticLayerId, politic.Id);
        Assert.Empty(politic.Rasters);
        Assert.Equal(
            "POLITIC.PAK: not shown, its 5 x 2 values do not fit the 3 x 2 world, which needs 4 x 2", politic.Label);
        Assert.Single(map.Document.Layers[1].Rasters);
    }

    /// <summary>
    ///     S7: a location of an install whose WOODS.WLD declares another size lists its wilderness with no view and the
    ///     stated reason (the terrain build is FALL.EXE 1.07's over the 1,000 x 500 map); the retail-sized fixture's
    ///     wildernesses keep both views with no reason (the control).
    /// </summary>
    [Fact]
    public async Task Wilderness_OfADeclaredWorld_IsListedWithTheReason()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = DeclaredInstall();
        install.Write("ARENA2/REGFLAT.BIN", DaggerfallTerrainFixture.RegFlat());
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var wilderness = Assert.Single(catalog.Entries,
            static entry => entry.Id.EndsWith("/wilderness", StringComparison.Ordinal));
        Assert.Equal(WorldCapabilities.None, wilderness.Capabilities);
        Assert.Equal("the wilderness is FALL.EXE 1.07's terrain build over the 1,000 x 500 WOODS.WLD; this " +
                     "install's WOODS.WLD declares 3 x 2, which is not modeled", wilderness.UnavailableReason);

        using var retail = DaggerfallWorldTestData.CreateInstall(rasters: true, wilderness: true);
        await using var retailSource = DaggerfallWorldSource.Open(retail.Root);
        var retailCatalog = await retailSource.LoadCatalogAsync(token);
        var retailWildernesses = retailCatalog.Entries
            .Where(static entry => entry.Id.EndsWith("/wilderness", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(4, retailWildernesses.Count);
        Assert.All(retailWildernesses, static entry =>
        {
            Assert.Null(entry.UnavailableReason);
            Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities);
        });
    }

    /// <summary>
    ///     S8 (owner decision D2): an install the 1995 demos' way (FALL.EXE beside an ARENA2 holding ARCH3D.BSA,
    ///     TEXT.RSC, retail-sized CLIMATE.PAK and POLITIC.PAK and the loose MAPTABLE.058 and MAPINDEX.058, no MAPS.BSA)
    ///     lists the world map alone, which draws the two overlays over (-1, 0, 1,001, 500) (the climate shown: there
    ///     is no WOODS.WLD, whose layer says so) and holds no place, its locations layer naming MAPS.BSA's absence, the
    ///     loose tables and why they do not read (no Z.CFG names their region, DF95-REGION-TABLES); its map-pixel
    ///     grid is bounded to retail's 1,000 x 500 pixels, so at fit the plan draws no line (the former 401-line clamp
    ///     drew a pale square). Near miss: the same ARENA2 without FALL.EXE is no detected install and its catalog load
    ///     still fails for want of MAPS.BSA.
    /// </summary>
    [Fact]
    public async Task An1995ShapedInstall_ShowsTheOverlaysItShipsAndNoPlace()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new DaggerfallWorldTestData.Install();
        install.Write("ARENA2/ARCH3D.BSA", [0, 0]);
        install.Write("ARENA2/TEXT.RSC", [0, 0]);
        install.Write("ARENA2/CLIMATE.PAK", DaggerfallWorldTestData.Pak(223));
        install.Write("ARENA2/POLITIC.PAK", DaggerfallWorldTestData.Pak(64));
        install.Write("ARENA2/MAPTABLE.058", new byte[52]);
        install.Write("ARENA2/MAPINDEX.058", new byte[52]);
        install.Write("FALL.EXE", "MZ"u8.ToArray());
        await using var source = DaggerfallWorldSource.Open(install.Root);

        var catalog = await source.LoadCatalogAsync(token);
        var map = await source.LoadWorldMapAsync(token);

        var world = Assert.Single(catalog.Entries);
        Assert.Equal(DaggerfallWorldIds.World, world.Id);
        Assert.Equal(WorldCapabilities.Map2D, world.Capabilities);
        Assert.Single(catalog.Groups);
        var layers = map.Document.Layers;
        Assert.Empty(layers[0].Rasters);
        Assert.Equal("WOODS.WLD: not shown, the install holds no WOODS.WLD", layers[0].Label);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, Assert.Single(layers[1].Rasters).Bounds);
        Assert.True(layers[1].Visible);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, Assert.Single(layers[2].Rasters).Bounds);
        Assert.Empty(layers[3].Markers);
        Assert.Equal("Locations: none, the install holds no MAPS.BSA; MAPINDEX.058, MAPTABLE.058 do not read: no " +
                     "Z.CFG beside ARENA2 names their region", layers[3].Label);
        var grid = map.Document.Grid;
        Assert.NotNull(grid);
        Assert.Equal(new MapGridCellRange(0, 0, 1000, 500), grid.CellBounds);
        var fit = MapViewportState.Fit(map.Document.Bounds, FitWidth, FitHeight);
        Assert.Equal(1.341, fit.Scale, 3);
        var gridLabels = new List<MapGridLabel>();
        Assert.Equal(MapGridLineState.Unresolved, MapGridDrawPlan.Build(grid, fit, gridLabels).Lines);
        Assert.Empty(gridLabels);

        using var bare = new DaggerfallWorldTestData.Install();
        bare.Write("ARENA2/ARCH3D.BSA", [0, 0]);
        bare.Write("ARENA2/TEXT.RSC", [0, 0]);
        await using var undetected = DaggerfallWorldSource.Open(bare.Root);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await undetected.LoadCatalogAsync(token));
    }

    /// <summary>The RGB of a raster's pixel.</summary>
    private static (int R, int G, int B) Rgb(MapRaster raster, int x, int y)
    {
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
    }

    /// <summary>The overlay's diagnostic hue of a value, as the classic map pane draws it.</summary>
    private static (int R, int G, int B) VoxelHue(byte value)
    {
        var (red, green, blue) = VoxelLayerRasterizer.ColorFor(value);
        return (red, green, blue);
    }
}
