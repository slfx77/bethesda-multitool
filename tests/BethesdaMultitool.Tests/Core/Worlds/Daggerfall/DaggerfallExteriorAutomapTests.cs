using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     FALL.EXE's town automap colors (<see cref="DaggerfallExteriorAutomap" />): the 26-byte table code by code, code
///     117's sky entry, the undrawn codes 0, 250 and 251, the location-type gate on record header byte 105, and the game
///     automap layer of an exterior map through PAL.RAW, superseding the diagnostic automap where the game opens a town
///     automap, with its key in a block's Inspection. Since the textured top view (<see cref="DaggerfallExteriorTopView" />)
///     both automaps are hidden under it, one click away (owner call O-1); without a top view the earlier rule holds, the
///     game automap visible where it exists (checked on the map builder directly).
/// </summary>
/// <remarks>
///     The synthetic install is <see cref="DaggerfallWorldTestData" />'s with its PAL.RAW
///     (<see cref="DaggerfallWorldTestData.PalRaw" />, entry i (i &amp; 0x3F, (i &gt;&gt; 2) &amp; 0x3F,
///     63 - (i &amp; 0x3F))). Test City's codes (its remarks): RESIAA07's 19 at image (0, 64), TEMPGAH0's 22 at (84, 74),
///     WALLAL12's 3 at (3, 5) and 7 at (63, 63); TVRNGL03, top right, does not resolve.
/// </remarks>
public sealed class DaggerfallExteriorAutomapTests
{
    private const string CityExterior = "daggerfall/location/17/1/exterior";

    /// <summary>The layers the game automap supersedes while it is visible: the diagnostic automap.</summary>
    private static readonly string[] SupersededByTheGameAutomap = [DaggerfallExteriorMapBuilder.AutomapLayerId];

    /// <summary>The table read from FALL.EXE 1.07 at 0x17A103 (1.0 0x169FD7), codes 0 to 25.</summary>
    private static readonly byte[] Table =
    [
        0x00, 0xF0, 0x4D, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0x65, 0xF0, 0xF0, 0x65, 0xC7, 0x4D,
        0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D
    ];

    /// <summary>The layers of Test City's map with the game automap, in drawing order: the top view first.</summary>
    private static readonly string[] LayersWithGameColors =
    [
        DaggerfallExteriorTopView.TopLayerId, DaggerfallExteriorMapBuilder.AutomapLayerId,
        DaggerfallExteriorMapBuilder.GameColorsLayerId,
        DaggerfallExteriorMapBuilder.BlocksLayerId, DaggerfallExteriorMapBuilder.BuildingsLayerId
    ];

    /// <summary>Codes 1 to 25 take the table's index; code 0, whose byte is 0, is never drawn.</summary>
    [Fact]
    public void GamePaletteIndex_IsTheTableForCodesOneToTwentyFive()
    {
        Assert.Equal(26, DaggerfallExteriorAutomap.GameTableLength);
        Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(0));
        for (var code = 1; code < Table.Length; code++)
        {
            Assert.Equal((code, (byte?)Table[code]), (code, DaggerfallExteriorAutomap.GamePaletteIndex((byte)code)));
        }
    }

    /// <summary>
    ///     Code 117 reads past the table: index 3, the sky entry; 250 and 251 are never drawn (near miss: drawn, 12,744
    ///     differing pixels over the verifier's emulated windows); a code past the table that no block holds, 26, 116 or 118,
    ///     is not modeled and draws nothing here.
    /// </summary>
    [Fact]
    public void GamePaletteIndex_SkyCodeAndUndrawnCodes()
    {
        Assert.Equal(DaggerfallExteriorAutomap.SkyIndex, DaggerfallExteriorAutomap.GamePaletteIndex(117));
        Assert.Equal((byte)3, DaggerfallExteriorAutomap.SkyIndex);
        Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(250));
        Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(251));
        Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(26));
        Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(116));
        Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(118));
        Assert.All(DaggerfallExteriorAutomap.UndrawnCodes,
            static code => Assert.Null(DaggerfallExteriorAutomap.GamePaletteIndex(code)));
    }

    /// <summary>
    ///     The color key holds every code the table draws exactly once, each under the index the table gives it, and code
    ///     117 under the sky entry.
    /// </summary>
    [Fact]
    public void GameColorKey_CoversTheTable()
    {
        var codes = DaggerfallExteriorAutomap.GameColorKey.SelectMany(static key => key.Codes).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 25).Select(static code => (byte)code).Append((byte)117), codes.Order());
        Assert.All(DaggerfallExteriorAutomap.GameColorKey, static key => Assert.All(key.Codes,
            code => Assert.Equal(key.PaletteIndex, DaggerfallExteriorAutomap.GamePaletteIndex(code))));
    }

    /// <summary>
    ///     The gate: FALL.EXE opens the town automap for location types 0, 1, 2, 3, 5, 6 and 8, and refuses 4, 7 and 9 and
    ///     above (sub_27A10).
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(8, true)]
    [InlineData(9, false)]
    [InlineData(10, false)]
    [InlineData(11, false)]
    [InlineData(12, false)]
    [InlineData(13, false)]
    [InlineData(14, false)]
    [InlineData(255, false)]
    public void IsShownInGame_FollowsTheLocationTypeGate(int type, bool shown)
    {
        Assert.Equal(shown, DaggerfallExteriorAutomap.IsShownInGame((byte)type));
    }

    /// <summary>
    ///     With PAL.RAW, Test City's map carries the textured top view first (visible), then the game automap after the
    ///     diagnostic one, all plain checkboxes (no exclusive group, so every raster can be hidden): both automaps hidden
    ///     under the top view, one click away (owner call O-1), the game automap superseding the diagnostic one while it is
    ///     shown and the top view superseding only the building dots (near miss: the visibilities before the top view, the
    ///     game automap visible). Codes 19 and 22 in entry 0x4D,
    ///     3 and 7 in 0xF0, code 0 and the missing block transparent (near miss: the diagnostic layer's dark gray and hues).
    /// </summary>
    [Fact]
    public async Task CityMap_WithPalRaw_KeepsTheGameAutomapUnderTheTopView()
    {
        var map = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 0);

        var layers = map.Document.Layers;
        Assert.Equal(LayersWithGameColors, layers.Select(static layer => layer.Id));
        var game = Layer(map, DaggerfallExteriorMapBuilder.GameColorsLayerId);
        var diagnostic = DiagnosticLayer(map);
        Assert.Equal(DaggerfallExteriorMapBuilder.GameColorsLabel, game.Label);
        Assert.True(Layer(map, DaggerfallExteriorTopView.TopLayerId).Visible);
        Assert.False(diagnostic.Visible);
        Assert.False(game.Visible);
        Assert.All(layers, static layer => Assert.Null(layer.ExclusiveGroupId));
        Assert.Equal(SupersededByTheGameAutomap, game.SupersedesLayerIds);
        Assert.Equal(new[] { DaggerfallExteriorMapBuilder.BuildingsLayerId },
            Layer(map, DaggerfallExteriorTopView.TopLayerId).SupersedesLayerIds);
        Assert.All(layers.Where(static layer => layer.Id is not DaggerfallExteriorMapBuilder.GameColorsLayerId and not
                DaggerfallExteriorTopView.TopLayerId),
            static layer => Assert.Empty(layer.SupersedesLayerIds));
        var raster = Assert.Single(game.Rasters);
        Assert.Equal(new MapRectangle(0, -4096, 8192, 8192), raster.Bounds);
        Assert.Equal(Opaque(0x4D), Pixel(raster, 0, 64));
        Assert.Equal(Opaque(0x4D), Pixel(raster, 84, 74));
        Assert.Equal(Opaque(0xF0), Pixel(raster, 3, 5));
        Assert.Equal(Opaque(0xF0), Pixel(raster, 63, 63));
        Assert.Equal(0, Pixel(raster, 1, 64).A);
        Assert.Equal(0, Pixel(raster, 100, 10).A);
        Assert.NotEqual(Pixel(raster, 0, 64), Pixel(Assert.Single(diagnostic.Rasters), 0, 64));
    }

    /// <summary>
    ///     The gate reads record header byte 105, not the MAPTABLE type: Test City keeps MAPTABLE type 0 (a city, shown) but
    ///     with byte 105 = 4 the game refuses its town automap, so the map has no game layer and nothing supersedes the
    ///     diagnostic automap, which is hidden under the top view (near miss: gating on the MAPTABLE type would add the
    ///     layer). Without PAL.RAW there is no game layer either, and the source says why.
    /// </summary>
    [Fact]
    public async Task CityMap_GameLayer_FollowsHeaderByte105_AndNeedsPalRaw()
    {
        var refused = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 4);
        Assert.DoesNotContain(refused.Document.Layers,
            static layer => layer.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId);
        Assert.False(DiagnosticLayer(refused).Visible);
        Assert.True(Layer(refused, DaggerfallExteriorTopView.TopLayerId).Visible);
        Assert.All(refused.Document.Layers.Where(static layer => layer.Id != DaggerfallExteriorTopView.TopLayerId),
            static layer => Assert.Empty(layer.SupersedesLayerIds));

        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
        var plain = await source.LoadMapAsync(entry, token);
        Assert.NotNull(plain);
        Assert.DoesNotContain(plain.Document.Layers,
            static layer => layer.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId);
        Assert.False(DiagnosticLayer(plain).Visible);
        Assert.Contains("PAL.RAW", source.GamePaletteUnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Which automap exists follows the gate, PAL.RAW read in every row: where FALL.EXE opens a town automap (record
    ///     header byte 105 of 0 or 8) the game layer exists; where it refuses (4, 7 or 9) it does not. With the top view
    ///     (the source's map) both automaps are hidden under it whatever the gate says; without one (the map builder given
    ///     no tile source, as for an exterior no block of which resolves) the earlier rule holds: the game automap visible
    ///     where it exists and the diagnostic one hidden behind it, else the diagnostic automap visible as the only one
    ///     (near miss: hiding the hues whenever PAL.RAW reads would leave a refused location with no automap shown). No
    ///     layer is ever in an exclusive group.
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(8, true)]
    [InlineData(4, false)]
    [InlineData(7, false)]
    [InlineData(9, false)]
    public async Task CityMap_GameAutomapFollowsTheGate_UnderTheTopViewOrAlone(int cityByte105, bool shown)
    {
        var map = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), (byte)cityByte105);

        var game = map.Document.Layers.SingleOrDefault(static layer =>
            layer.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId);
        Assert.Equal(shown, game is not null);
        Assert.False(game?.Visible == true);
        Assert.False(DiagnosticLayer(map).Visible);
        Assert.True(Layer(map, DaggerfallExteriorTopView.TopLayerId).Visible);
        Assert.All(map.Document.Layers, static layer => Assert.Null(layer.ExclusiveGroupId));

        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallWorldTestData.PalRaw(),
            cityByte105: (byte)cityByte105);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var level = await source.LoadExteriorAsync(CityExterior, token);
        Assert.NotNull(level);
        var alone = DaggerfallExteriorMapBuilder.Build(level, source, 0,
            DaggerfallPalRaw.Parse(DaggerfallWorldTestData.PalRaw()), null, null, token).Document.Layers;
        Assert.DoesNotContain(alone, static layer => layer.Id == DaggerfallExteriorTopView.TopLayerId);
        var aloneGame = alone.SingleOrDefault(static layer => layer.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId);
        Assert.Equal(shown, aloneGame?.Visible == true);
        Assert.Equal(!shown,
            Assert.Single(alone, static layer => layer.Id == DaggerfallExteriorMapBuilder.AutomapLayerId).Visible);
    }

    /// <summary>
    ///     A block's Inspection keys the game layer: TEMPGAH0 draws one pixel in houses and palace (0x4D), WALLAL12 two in
    ///     shops and services (0xF0); where the game refuses the automap, the property says why.
    /// </summary>
    [Fact]
    public async Task BlockInspection_ListsWhatTheGameDrawsByColor()
    {
        var shown = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 0);
        var refused = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 4);

        Assert.Equal("Houses and palace (0x4D) 1 px, 4,095 px not drawn", GameColors(shown, 1));
        Assert.Equal("Shops and services (0xF0) 2 px, 4,094 px not drawn", GameColors(shown, 2));
        Assert.Equal("none: FALL.EXE opens no town automap for location type 4 (record header byte 105)",
            GameColors(refused, 1));
    }

    /// <summary>Entry <paramref name="index" /> of the test PAL.RAW, promoted and opaque.</summary>
    private static (int R, int G, int B, int A) Opaque(int index)
    {
        var (red, green, blue) = DaggerfallWorldTestData.PalRawColor(index);
        return (red, green, blue, 255);
    }

    /// <summary>The diagnostic automap layer of an exterior map.</summary>
    private static MapLayer DiagnosticLayer(WorldMapPresentation map)
    {
        return Assert.Single(map.Document.Layers,
            static layer => layer.Id == DaggerfallExteriorMapBuilder.AutomapLayerId);
    }

    /// <summary>A map layer by its identity (review DR-S3: layers are found by id, never by position).</summary>
    private static MapLayer Layer(WorldMapPresentation map, string id)
    {
        return Assert.Single(map.Document.Layers, layer => layer.Id == id);
    }

    private static async Task<WorldMapPresentation> LoadCityMapAsync(byte[] palRaw, byte cityByte105)
    {
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: palRaw, cityByte105: cityByte105);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
        var presentation = await source.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        return presentation;
    }

    /// <summary>The "Automap (game colors)" property of a block marker's details.</summary>
    private static string GameColors(WorldMapPresentation map, int slot)
    {
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, slot, 0),
            out var target));
        Assert.NotNull(map.Describe);
        return Assert.Single(map.Describe(target).Properties,
            static property => property.Key == "Automap (game colors)").Value;
    }

    private static (int R, int G, int B, int A) Pixel(MapRaster raster, int x, int y)
    {
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }
}
