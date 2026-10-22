using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The building categories of an exterior map (<see cref="DaggerfallExteriorLegend" />): the class of the code FALL.EXE's
///     town automap draws at a sub-block's origin, else the class its table gives the building type through code type + 1,
///     the legend's PAL.RAW colors for the four classes where the game shows its town automap, and a building's Inspection,
///     pinned against the table as the automap RE and its verifier read it (1.07 0x17A103, 1.0 0x169FD7) and against the
///     synthetic PAL.RAW of <see cref="DaggerfallWorldTestData.PalRaw" />.
/// </summary>
public sealed class DaggerfallExteriorLegendTests
{
    private const string CityExterior = "daggerfall/location/17/1/exterior";

    /// <summary>
    ///     RESIAA07's House1 (type 0x11) in the synthetic install: its sub-block's origin, automap row 23 and column 15, holds
    ///     code 0, so the house takes its type's class.
    /// </summary>
    private const string HouseClass =
        "Houses and palace: code 18 (the building type plus one) is PAL.RAW entry 0x4D in FALL.EXE's town automap table (0x17A103); the sub-block's origin holds code 0, which is skipped by the town automap (sub_27E4F skips 0, 250 and 251)";

    /// <summary>The town automap table, codes 0 to 25.</summary>
    private static readonly byte[] Table =
    [
        0x00, 0xF0, 0x4D, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0xF0, 0x65, 0xF0, 0xF0, 0x65, 0xC7, 0x4D,
        0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D, 0x4D
    ];

    /// <summary>The PAL.RAW entry of each building class, shops to houses.</summary>
    private static readonly byte[] ClassIndices = [0xF0, 0x65, 0xC7, 0x4D];

    /// <summary>The categories that are no building class: the two block categories and the other buildings.</summary>
    private static readonly int[] NotClasses =
        [DaggerfallExteriorLegend.Block, DaggerfallExteriorLegend.MissingBlock, DaggerfallExteriorLegend.OtherBuilding];

    /// <summary>Origin codes the town automap draws in no class (undrawn, the sky code, past the table), and no origin.</summary>
    private static readonly byte?[] NoClassOrigins = [0, 250, 251, 117, 224, null];

    /// <summary>The legend's identities, in order.</summary>
    private static readonly string[] Ids =
    [
        "daggerfall.exterior.block", "daggerfall.exterior.missing-block", "daggerfall.exterior.shop",
        "daggerfall.exterior.guild", "daggerfall.exterior.tavern", "daggerfall.exterior.house",
        "daggerfall.exterior.other-building"
    ];

    /// <summary>The legend's labels, in order: the four classes as the game color key names them.</summary>
    private static readonly string[] Labels =
    [
        "Blocks", "Blocks not in BLOCKS.BSA", "Shops and services", "Guilds and temples", "Taverns", "Houses and palace",
        "Other buildings (no town automap class)"
    ];

    /// <summary>
    ///     Every one of the 256 building type values takes the class the table gives code type + 1: 0xF0 shops and services,
    ///     0x65 guilds and temples, 0xC7 taverns, 0x4D houses and the palace; a type whose code lies past the table (the sky
    ///     entry's 0x74, the undrawn 0xF9 and 0xFA, every other) is another building. Near misses: the palace as a class of
    ///     its own (it shares the houses' category, with houses for sale), taverns grouped with guildhalls and temples (they
    ///     have their own); town types 4 and 23 and ships, once "other", follow the table into shops and houses.
    /// </summary>
    [Fact]
    public void BuildingCategory_IsTheTablesClassOfTheTypePlusOne()
    {
        var byIndex = new Dictionary<byte, int>
        {
            [0xF0] = DaggerfallExteriorLegend.Shop, [0x65] = DaggerfallExteriorLegend.Guild,
            [0xC7] = DaggerfallExteriorLegend.Tavern, [0x4D] = DaggerfallExteriorLegend.House
        };
        for (var value = 0; value < 256; value++)
        {
            var code = value + 1;
            var expected = code < Table.Length ? byIndex[Table[code]] : DaggerfallExteriorLegend.OtherBuilding;
            Assert.Equal((value, expected),
                (value, DaggerfallExteriorLegend.BuildingCategory((DaggerfallBuildingType)value)));
        }

        Assert.Equal(DaggerfallExteriorLegend.House, Category(DaggerfallBuildingType.Palace));
        Assert.Equal(Category(DaggerfallBuildingType.HouseForSale), Category(DaggerfallBuildingType.Palace));
        Assert.Equal(DaggerfallExteriorLegend.Tavern, Category(DaggerfallBuildingType.Tavern));
        Assert.NotEqual(Category(DaggerfallBuildingType.Guildhall), Category(DaggerfallBuildingType.Tavern));
        Assert.Equal(Category(DaggerfallBuildingType.Guildhall), Category(DaggerfallBuildingType.Temple));
        Assert.Equal(DaggerfallExteriorLegend.Shop, Category(DaggerfallBuildingType.Town4));
        Assert.Equal(DaggerfallExteriorLegend.House, Category(DaggerfallBuildingType.Town23));
        Assert.Equal(DaggerfallExteriorLegend.House, Category(DaggerfallBuildingType.Ship));
        Assert.Equal(DaggerfallExteriorLegend.OtherBuilding, Category(DaggerfallBuildingType.Special1));
    }

    /// <summary>
    ///     A building marker takes the class of the code the town automap draws at its sub-block's origin, the color the game
    ///     shows there: GEMSAL03.RMB's gem store and HAL.RMB's temple, each on a house code 19, are houses (near miss: the
    ///     type plus one, a shop and a guild), and a house on the tavern code 16 is a tavern. An origin code the town automap
    ///     draws in no class (an undrawn 0, 250 or 251, the sky code 117, 224 past the table) and an origin outside the block
    ///     leave the type's class: the gem store a shop. A type with no class is another building only where the origin
    ///     gives none either.
    /// </summary>
    [Fact]
    public void MarkerCategory_IsTheClassTheAutomapDrawsAtTheOrigin()
    {
        Assert.Equal(DaggerfallExteriorLegend.House,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.GemStore, 19));
        Assert.Equal(DaggerfallExteriorLegend.Shop, Category(DaggerfallBuildingType.GemStore));
        Assert.Equal(DaggerfallExteriorLegend.House,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.Temple, 19));
        Assert.Equal(DaggerfallExteriorLegend.Guild, Category(DaggerfallBuildingType.Temple));
        Assert.Equal(DaggerfallExteriorLegend.Tavern,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.House1, 16));
        foreach (var origin in NoClassOrigins)
        {
            Assert.Equal((origin, DaggerfallExteriorLegend.Shop),
                (origin, DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.GemStore, origin)));
        }

        Assert.Equal(DaggerfallExteriorLegend.OtherBuilding,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.Special1, 0));
        Assert.Equal(DaggerfallExteriorLegend.Guild,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.Special1, 12));
    }

    /// <summary>
    ///     A sub-block's origin code is its block's automap pixel at row z / 64 and column x / 64: a gem store stored at
    ///     (3,584, 3,136), GEMSAL03.RMB sub-block 18's own origin, reads row 49 and column 56, a house code 19 (near misses:
    ///     the pixel read transposed, row 56 and column 49, holds 9, and with the rows flipped, row 14, holds 16), so its
    ///     marker is a house and its Inspection names both codes. A sub-block stored at x 4,096, outside the block, has no
    ///     origin code and keeps its type's class.
    /// </summary>
    [Fact]
    public void OriginCode_IsTheAutomapPixelUnderTheSubBlocksOrigin()
    {
        var builder = new DaggerfallTestRmbBuilder { Name = "GEMSAL03.RMB" };
        var gems = builder.AddSubBlock(3584, 3136, 0);
        builder.AddExteriorModel(gems, 5090, (0, 0, 0)).SetBuilding(gems, (byte)DaggerfallBuildingType.GemStore, 7);
        var outside = builder.AddSubBlock(4096, 100, 0);
        builder.AddExteriorModel(outside, 5090, (0, 0, 0)).SetBuilding(outside, (byte)DaggerfallBuildingType.GemStore, 7);
        builder.SetAutomap(56, 49, 19).SetAutomap(49, 56, 9).SetAutomap(56, 14, 16);
        var block = DaggerfallRmbBlock.Parse(builder.Build(), "GEMSAL03.RMB");

        var origin = DaggerfallExteriorLegend.OriginCode(block, block.SubRecords[gems]);
        var none = DaggerfallExteriorLegend.OriginCode(block, block.SubRecords[outside]);

        Assert.Equal((byte?)19, origin);
        Assert.Equal(DaggerfallExteriorLegend.House,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.GemStore, origin));
        Assert.Null(none);
        Assert.Equal(DaggerfallExteriorLegend.Shop,
            DaggerfallExteriorLegend.MarkerCategory(DaggerfallBuildingType.GemStore, none));
        Assert.Equal(
            "Houses and palace: code 19 at the sub-block's origin is PAL.RAW entry 0x4D in FALL.EXE's town automap table (0x17A103); the building type plus one, code 9, would give Shops and services, PAL.RAW entry 0xF0",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.GemStore, origin));
    }

    /// <summary>
    ///     With PAL.RAW the four classes take its entries 0xF0, 0x65, 0xC7 and 0x4D (the synthetic PAL.RAW's colors, worked
    ///     out by hand: <see cref="DaggerfallWorldTestData.PalRawColor" />) and the blocks and the other buildings keep
    ///     BMT's hues; without PAL.RAW every category keeps BMT's hue, which on the classes is the near miss (the colors of
    ///     today's legend, which the game draws none of). Order, identities and labels are the same either way, every
    ///     category shown.
    /// </summary>
    [Fact]
    public void Legend_ColorsTheClassesWithPalRawsEntries()
    {
        var game = DaggerfallExteriorLegend.Create(DaggerfallPalRaw.Parse(DaggerfallWorldTestData.PalRaw()));
        var plain = DaggerfallExteriorLegend.Create(null);

        Assert.Equal(Ids, game.Categories.Select(static category => category.Id));
        Assert.Equal(Labels, game.Categories.Select(static category => category.Label));
        Assert.Equal(Ids, plain.Categories.Select(static category => category.Id));
        Assert.All(game.Categories, static category => Assert.True(category.VisibleByDefault, category.Id));
        for (var at = 0; at < ClassIndices.Length; at++)
        {
            var category = DaggerfallExteriorLegend.Shop + at;
            Assert.Equal((byte?)ClassIndices[at], DaggerfallExteriorLegend.ClassPaletteIndex(category));
            Assert.Equal(Swatch(DaggerfallWorldTestData.PalRawColor(ClassIndices[at])), game.Categories[category].Color);
            Assert.NotEqual(game.Categories[category].Color, plain.Categories[category].Color);
        }

        foreach (var category in NotClasses)
        {
            Assert.Null(DaggerfallExteriorLegend.ClassPaletteIndex(category));
            Assert.Equal(plain.Categories[category].Color, game.Categories[category].Color);
        }

        Assert.Equal(DaggerfallExteriorLegend.BlockColor(DaggerfallExteriorLegend.Block),
            game.Categories[DaggerfallExteriorLegend.Block].Color);
    }

    /// <summary>
    ///     A building's Inspection line names its class and the code that gives it, with that code's PAL.RAW entry, or why
    ///     it has none: the palace on its own code 17 at the origin, a tavern whose origin is undrawn or outside the block
    ///     (its type's code 16), the sky code 117, 250 which the town automap skips, and 224 past the table, which the game
    ///     would draw from bytes kept for other uses (near miss: the former text, which said the game draws no code 224).
    /// </summary>
    [Fact]
    public void DescribeClass_NamesTheCodeThatGivesTheClass()
    {
        Assert.Equal(
            "Houses and palace: code 17 at the sub-block's origin, the building type plus one, is PAL.RAW entry 0x4D in FALL.EXE's town automap table (0x17A103)",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.Palace, 17));
        Assert.Equal(
            "Taverns: code 16 (the building type plus one) is PAL.RAW entry 0xC7 in FALL.EXE's town automap table (0x17A103); the sub-block's origin holds code 251, which is skipped by the town automap (sub_27E4F skips 0, 250 and 251)",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.Tavern, 251));
        Assert.Equal(
            "Taverns: code 16 (the building type plus one) is PAL.RAW entry 0xC7 in FALL.EXE's town automap table (0x17A103); the sub-block's origin lies outside its block",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.Tavern, null));
        Assert.Equal(
            "none: code 117 (the building type plus one) is PAL.RAW entry 0x03, the sky entry, no building class; the sub-block's origin holds code 0, which is skipped by the town automap (sub_27E4F skips 0, 250 and 251)",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.Special1, 0));
        Assert.Equal(
            "none: code 250 (the building type plus one) is skipped by the town automap (sub_27E4F skips 0, 250 and 251); the sub-block's origin lies outside its block",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.Special3, null));
        Assert.Equal(
            "none: code 224 (the building type plus one) lies past FALL.EXE's 26-byte table, where the town automap draws the byte at 0x17A103 + 224, data the game keeps for other uses (not modeled; no retail block holds one); the sub-block's origin lies outside its block",
            DaggerfallExteriorLegend.DescribeClass(DaggerfallBuildingType.Special2, null));
    }

    /// <summary>
    ///     Through the world source with PAL.RAW, Test City's map document carries the PAL.RAW legend and its three
    ///     buildings in their classes: RESIAA07's House1 a house, its WeaponSmith a shop, TEMPGAH0's Temple among the guilds
    ///     and temples, each origin on code 0, so by type; the House1's Inspection line names its class with no BMT-hue
    ///     note (near miss: the note the same map prints without PAL.RAW, whose classes show BMT's hues).
    /// </summary>
    [Fact]
    public async Task CityMap_ColorsItsBuildingsByClass()
    {
        var token = TestContext.Current.CancellationToken;
        var game = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 0, 0, token);
        var plain = await LoadCityMapAsync(null, 0, 0, token);

        var legend = game.Document.Legend;
        Assert.Equal(Swatch(DaggerfallWorldTestData.PalRawColor(0x4D)),
            legend.Categories[DaggerfallExteriorLegend.House].Color);
        Assert.Equal(DaggerfallExteriorLegend.Create(null).Categories[DaggerfallExteriorLegend.House].Color,
            plain.Document.Legend.Categories[DaggerfallExteriorLegend.House].Color);
        var buildings = Buildings(game);
        Assert.Equal(DaggerfallExteriorLegend.House, Building(buildings, 0, 0).CategoryIndex);
        Assert.Equal(DaggerfallExteriorLegend.Shop, Building(buildings, 0, 1).CategoryIndex);
        Assert.Equal(DaggerfallExteriorLegend.Guild, Building(buildings, 1, 0).CategoryIndex);
        Assert.Equal("Guilds and temples", legend.Categories[Building(buildings, 1, 0).CategoryIndex].Label);
        Assert.Equal(HouseClass, TownAutomapClass(game, Building(buildings, 0, 0)));
        Assert.Equal(HouseClass + "; drawn here in BMT's hue (the install holds no PAL.RAW)",
            TownAutomapClass(plain, Building(Buildings(plain), 0, 0)));
    }

    /// <summary>
    ///     Through the world source with PAL.RAW, a building whose sub-block origin lies on a code the town automap draws
    ///     takes that code's class: with house code 19 written under RESIAA07's WeaponSmith (type 0x0D, a shop by its type),
    ///     the WeaponSmith is a house, its marker on the game layer's 0x4D pixel in the legend's 0x4D color, and its
    ///     Inspection names both codes (near miss: the type plus one, a shop, whose color is not the pixel's).
    /// </summary>
    [Fact]
    public async Task CityMap_TakesTheClassTheAutomapDrawsUnderTheBuilding()
    {
        var token = TestContext.Current.CancellationToken;
        var map = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 0, 19, token);

        var smith = Building(Buildings(map), 0, 1);
        var raster = Assert.Single(Assert.Single(map.Document.Layers,
            static layer => layer.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId).Rasters);
        var house = DaggerfallWorldTestData.PalRawColor(0x4D);
        Assert.Equal(DaggerfallExteriorLegend.House, smith.CategoryIndex);
        Assert.Equal(DaggerfallExteriorLegend.Shop, Category(DaggerfallBuildingType.WeaponSmith));
        Assert.Equal((house.R, house.G, house.B, (byte)255), PixelUnder(raster, smith.Position));
        Assert.Equal(Swatch(house), map.Document.Legend.Categories[smith.CategoryIndex].Color);
        Assert.NotEqual(Swatch(house), map.Document.Legend.Categories[DaggerfallExteriorLegend.Shop].Color);
        Assert.Equal(
            "Houses and palace: code 19 at the sub-block's origin is PAL.RAW entry 0x4D in FALL.EXE's town automap table (0x17A103); the building type plus one, code 14, would give Shops and services, PAL.RAW entry 0xF0",
            TownAutomapClass(map, smith));
    }

    /// <summary>
    ///     Where FALL.EXE opens no town automap (Test City's record header byte 105 set to 4, a refused type), the building
    ///     classes keep BMT's hues even with PAL.RAW, as the automap does (near miss: PAL.RAW's 0x4D), and the Inspection says
    ///     why.
    /// </summary>
    [Fact]
    public async Task CityMap_WhereTheGameOpensNoTownAutomap_KeepsBmtsHues()
    {
        var token = TestContext.Current.CancellationToken;
        var map = await LoadCityMapAsync(DaggerfallWorldTestData.PalRaw(), 4, 0, token);

        var house = map.Document.Legend.Categories[DaggerfallExteriorLegend.House].Color;
        Assert.Equal(DaggerfallExteriorLegend.Create(null).Categories[DaggerfallExteriorLegend.House].Color, house);
        Assert.NotEqual(Swatch(DaggerfallWorldTestData.PalRawColor(0x4D)), house);
        Assert.Equal(
            HouseClass + "; drawn here in BMT's hue (FALL.EXE opens no town automap for location type 4 (record header byte 105))",
            TownAutomapClass(map, Building(Buildings(map), 0, 0)));
    }

    private static int Category(DaggerfallBuildingType type)
    {
        return DaggerfallExteriorLegend.BuildingCategory(type);
    }

    /// <summary>An exterior map's building markers.</summary>
    private static IReadOnlyList<MapMarker> Buildings(WorldMapPresentation map)
    {
        return Assert.Single(map.Document.Layers,
            static layer => layer.Id == DaggerfallExteriorMapBuilder.BuildingsLayerId).Markers;
    }

    /// <summary>The building marker of a slot's sub-block.</summary>
    private static MapMarker Building(IReadOnlyList<MapMarker> markers, int slot, int ordinal)
    {
        return Assert.Single(markers, marker =>
            DaggerfallExteriorLegend.TryDecode(marker.Id, out _, out var at, out var index) && at == slot &&
            index == ordinal);
    }

    /// <summary>A building marker's "Town automap class" Inspection line.</summary>
    private static string TownAutomapClass(WorldMapPresentation map, MapMarker marker)
    {
        Assert.True(map.ResolveElements()!.TryGetTarget(marker.Id, out var target));
        return Assert.Single(map.Describe!(target).Properties, static property => property.Key == "Town automap class")
            .Value;
    }

    /// <summary>Test City's exterior map, with PAL.RAW or none, its record header byte 105 and the code under the WeaponSmith.</summary>
    private static async Task<WorldMapPresentation> LoadCityMapAsync(byte[]? palRaw, byte cityByte105,
        byte smithOriginCode, CancellationToken cancellationToken)
    {
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: palRaw, cityByte105: cityByte105,
            smithOriginCode: smithOriginCode);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(cancellationToken);
        Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
        var presentation = await source.LoadMapAsync(entry, cancellationToken);
        Assert.NotNull(presentation);
        return presentation;
    }

    /// <summary>The raster's pixel under a map point, from its placement.</summary>
    private static (byte R, byte G, byte B, byte A) PixelUnder(MapRaster raster, MapPoint point)
    {
        var bounds = raster.Bounds;
        var x = (int)Math.Floor((point.X - bounds.X) * raster.Image.Width / bounds.Width);
        var y = (int)Math.Floor((point.Y - bounds.Y) * raster.Image.Height / bounds.Height);
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    private static Vector4 Swatch((byte R, byte G, byte B) color)
    {
        return new Vector4(color.R / 255f, color.G / 255f, color.B / 255f, 1f);
    }
}
