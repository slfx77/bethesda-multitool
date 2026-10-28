using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of FALL.EXE's town automap colors on the retail Steam install: PAL.RAW, the
///     census of every composed exterior (all, and the locations the game opens a town automap in), the gate, three
///     capitals' composed planes through the world source, and the building markers' color classes against the automap
///     pixel under every retail sub-block and Daggerfall's markers.
/// </summary>
/// <remarks>
///     Sources: the automap RE and its independent verifier (TestOutput/automap-colors-re-20261014 and -verify, 2026-10-14;
///     the verifier's figures bind: census B5, gate B4, table B1, palette B6, its <c>v_pins.py</c> plane convention: the
///     composed code plane, row 0 north and column 0 west, and the palette-index plane after the table, 0 where nothing
///     is drawn), every figure recomputed 2026-10-15 by this package's read-only Python pass
///     (TestOutput/automap-colors-layer-20261015/scratch/dagger_census.py, the verifier's own MAPS.BSA and BLOCKS.BSA
///     readers and the RE-30 namer over FALL.EXE's prefix table), which reproduces the verifier's census exactly. PAL.RAW
///     sha256 <c>d31caa26...b06a</c>, 768 bytes, maximum 63.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallExteriorAutomapRetailTests
{
    private const string PalRawSha256 = "d31caa263f49812b3ee1567132cf4bfb98821b6644b021fe87c550fb4a23b06a";

    /// <summary>The automap colors through PAL.RAW, promoted (verifier B6 and the package's pass).</summary>
    private static readonly Dictionary<byte, (byte R, byte G, byte B)> PalRawColors = new()
    {
        [0x03] = (255, 207, 97), [0x4D] = (69, 60, 40), [0x65] = (69, 125, 195), [0xC7] = (85, 117, 48),
        [0xF0] = (190, 85, 24)
    };

    /// <summary>The pixels of each color over the 15,249 composed locations (verifier B5).</summary>
    private static readonly SortedDictionary<byte, long> AllColors = new()
    {
        [0x03] = 12, [0x4D] = 31_085_728, [0x65] = 655_610, [0xC7] = 3_025_701, [0xF0] = 1_590_406
    };

    /// <summary>The same over the 9,371 composed locations the game opens a town automap in.</summary>
    private static readonly SortedDictionary<byte, long> GatedColors = new()
    {
        [0x03] = 12, [0x4D] = 30_465_472, [0x65] = 655_610, [0xC7] = 3_025_701, [0xF0] = 1_584_422
    };

    /// <summary>The codes retail holds: 0 to 4, 6 to 24, 117, 250 and 251 (no 5, no 25).</summary>
    private static readonly byte[] RetailCodes =
    [
        0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 117, 250, 251
    ];

    /// <summary>The four region-0 villages whose WEAPBS00.RMB holds code 117, three pixels each.</summary>
    private static readonly string[] SkyCodeLocations = ["0:77", "0:178", "0:234", "0:249"];

    /// <summary>The layers the game automap supersedes while it is visible: the diagnostic automap.</summary>
    private static readonly string[] SupersededByTheGameLayer = [DaggerfallExteriorMapBuilder.AutomapLayerId];

    /// <summary>Three capitals: document identity, code-plane and index-plane SHA-256, and the index plane's counts.</summary>
    private static readonly (string Id, string Codes, string Indices, Dictionary<byte, int> Counts)[] Capitals =
    [
        ("daggerfall/location/17/1231/exterior", "efd090f94e8b4335b8ff0563d5390254a97c81ae3de18ab1c51816577a1b0997",
            "d24de91b61e4347655c76d40eb0e29fa1f78816dbf652a17943632c8036cb619",
            new Dictionary<byte, int> { [0x00] = 206_857, [0x4D] = 47_591, [0x65] = 809, [0xC7] = 3_290, [0xF0] = 3_597 }),
        ("daggerfall/location/23/601/exterior", "6d14760e5c66d0d336cb33e5cf978fabc433d973105bb1a2867405fe4035dfed",
            "0ce41455a6d3f8822a1aeeedee1f0651fcfc32ce558dd6ce5fafa45acc50cb7c",
            new Dictionary<byte, int> { [0x00] = 212_221, [0x4D] = 44_940, [0x65] = 628, [0xC7] = 2_784, [0xF0] = 1_571 }),
        ("daggerfall/location/20/6/exterior", "f3814bd16c111a2b70d4d0cef200eac33f24d44c0c150309933c48a988e259da",
            "0f059f8690fef99e32ee12e486f2dcc763cb42145e70d235e7884867496eac1a",
            new Dictionary<byte, int> { [0x00] = 210_001, [0x4D] = 48_278, [0x65] = 605, [0xC7] = 1_519, [0xF0] = 1_741 })
    ];

    /// <summary>
    ///     PAL.RAW is the palette measured (768 bytes, its SHA-256, 6-bit) and gives the automap's five colors; the near
    ///     miss ART_PAL.COL differs at every one, by at most 3 a channel.
    /// </summary>
    [Fact]
    public void PalRaw_GivesTheAutomapsColors_ArtPalColIsANearMiss()
    {
        var arena2 = Arena2();
        var bytes = File.ReadAllBytes(Path.Combine(arena2, DaggerfallPalRaw.FileName));
        Assert.Equal(PalRawSha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));

        var palette = DaggerfallPalRaw.Parse(bytes);
        var art = Palette.LoadDaggerfallCol(File.ReadAllBytes(Path.Combine(arena2, "ART_PAL.COL")));

        foreach (var (index, color) in PalRawColors)
        {
            var (red, green, blue, _) = palette.GetEntry(index);
            Assert.Equal((index, color), (index, (red, green, blue)));
            var (artRed, artGreen, artBlue, _) = art.GetEntry(index);
            Assert.NotEqual(color, (artRed, artGreen, artBlue));
            var apart = Math.Max(Math.Abs(artRed - red), Math.Max(Math.Abs(artGreen - green), Math.Abs(artBlue - blue)));
            Assert.InRange(apart, 1, 3);
        }
    }

    /// <summary>
    ///     The census of every composed exterior (15,249 locations, 45,425 slots; the two taverns with an empty header grid
    ///     compose nothing) by the game's colors, all and gated: header byte 105 equals the MAPTABLE type on all 15,251
    ///     locations, 9,373 of them open a town automap (9,371 composed); the retail codes are 0 to 4, 6 to 24, 117, 250 and
    ///     251, code 117 in exactly the four region-0 villages.
    /// </summary>
    [Fact]
    public void Census_OfEveryComposedExterior_EqualsTheVerifiedCensus()
    {
        var arena2 = Arena2();
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
        var blocksPath = Path.Combine(arena2, DaggerfallBlocksFile.FileName);
        var directory = DaggerfallRmbBlockDirectory.Open(blocksPath);
        var blocks = DaggerfallBlocksFile.Open(blocksPath);
        var byEntry = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        var all = new long[256];
        var gated = new long[256];
        int locations = 0, sameType = 0, shown = 0, composed = 0, composedShown = 0, slots = 0;
        var skyLocations = new List<string>();
        for (var region = 0; region < maps.Regions.Count; region++)
        {
            for (var index = 0; index < maps.Regions[region].Locations.Count; index++)
            {
                var location = maps.Regions[region].Locations[index];
                locations++;
                sameType += location.HeaderByte105 == (byte)location.LocationType ? 1 : 0;
                var isShown = DaggerfallExteriorAutomap.IsShownInGame(location);
                shown += isShown ? 1 : 0;
                var layout = DaggerfallExteriorLayout.Create(location, directory);
                if (layout.EmptyReason is not null)
                {
                    continue;
                }

                composed++;
                composedShown += isShown ? 1 : 0;
                var here = new long[256];
                foreach (var slot in layout.Slots)
                {
                    slots++;
                    var entry = slot.EntryName ?? throw new InvalidDataException(slot.Name + " does not resolve.");
                    if (!byEntry.TryGetValue(entry, out var codes))
                    {
                        codes = new long[256];
                        foreach (var code in blocks.ParseRmb(blocks.IndexOf(entry)).AutoMap.Span)
                        {
                            codes[code]++;
                        }

                        byEntry[entry] = codes;
                    }

                    for (var code = 0; code < 256; code++)
                    {
                        here[code] += codes[code];
                    }
                }

                for (var code = 0; code < 256; code++)
                {
                    all[code] += here[code];
                    gated[code] += isShown ? here[code] : 0;
                }

                if (here[DaggerfallExteriorAutomap.SkyCode] > 0)
                {
                    skyLocations.Add(string.Create(CultureInfo.InvariantCulture, $"{region}:{index}"));
                }
            }
        }

        Assert.Equal((15_251, 15_251, 9_373), (locations, sameType, shown));
        Assert.Equal((15_249, 9_371, 45_425), (composed, composedShown, slots));
        Assert.Equal(RetailCodes, Enumerable.Range(0, 256).Where(code => all[code] > 0).Select(static code => (byte)code));
        Assert.Equal(SkyCodeLocations, skyLocations);
        var (allColors, allSkipped) = Colors(all);
        Assert.Equal(AllColors, allColors);
        Assert.Equal(149_703_343L, allSkipped);
        var (gatedColors, gatedSkipped) = Colors(gated);
        Assert.Equal(GatedColors, gatedColors);
        Assert.Equal(126_253_295L, gatedSkipped);
    }

    /// <summary>
    ///     Daggerfall, Wayrest and Sentinel through the world source: each composed code plane and game index plane hash and
    ///     count as the verifier's pins; Daggerfall's map opens on the game layer (visible, in no exclusive group, and
    ///     superseding the diagnostic automap, which is hidden), its tavern code 16 at (256, 256) in 0xC7 and its scenery
    ///     code 251 at (260, 300) transparent. Privateer's Hold (header byte 105 = 4, a refused type) has no game layer and
    ///     opens on the diagnostic automap.
    /// </summary>
    [Fact]
    public async Task Capitals_ComposeAsTheVerifiersPins_AndTheMapCarriesTheGameLayer()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        foreach (var (id, codes, indices, counts) in Capitals)
        {
            var level = await source.LoadExteriorAsync(id, token);
            Assert.NotNull(level);
            var codePlane = DaggerfallExteriorAutomap.CodePlane(level);
            var indexPlane = DaggerfallExteriorAutomap.GameIndexPlane(level);
            Assert.Equal((id, codes), (id, Convert.ToHexStringLower(SHA256.HashData(codePlane))));
            Assert.Equal((id, indices), (id, Convert.ToHexStringLower(SHA256.HashData(indexPlane))));
            Assert.Equal(new SortedDictionary<byte, int>(counts),
                new SortedDictionary<byte, int>(indexPlane.CountBy(static value => value)
                    .ToDictionary(static pair => pair.Key, static pair => pair.Value)));
        }

        Assert.True(catalog.TryGetEntry(Capitals[0].Id, out var daggerfall));
        var map = await source.LoadMapAsync(daggerfall, token);
        Assert.NotNull(map);
        var layer = Assert.Single(map.Document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId);
        // Hidden under the textured top view, one click away (owner call O-1); the top view is the visible default.
        Assert.False(layer.Visible);
        Assert.True(Assert.Single(map.Document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorTopView.TopLayerId).Visible);
        Assert.Null(layer.ExclusiveGroupId);
        Assert.Equal(SupersededByTheGameLayer, layer.SupersedesLayerIds);
        Assert.False(DiagnosticLayer(map.Document).Visible);
        var raster = Assert.Single(layer.Rasters);
        Assert.Equal((512, 512), (raster.Image.Width, raster.Image.Height));
        Assert.Equal((85, 117, 48, 255), Pixel(raster, 256, 256));
        Assert.Equal(0, Pixel(raster, 260, 300).A);
        Assert.Null(source.GamePaletteUnavailableReason);

        Assert.True(catalog.TryGetEntry("daggerfall/location/17/179/exterior", out var hold));
        var holdMap = await source.LoadMapAsync(hold, token);
        Assert.NotNull(holdMap);
        Assert.DoesNotContain(holdMap.Document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId);
        Assert.False(DiagnosticLayer(holdMap.Document).Visible);
        Assert.True(Assert.Single(holdMap.Document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorTopView.TopLayerId).Visible);
    }

    /// <summary>
    ///     Every retail RMB's buildings against the town automap pixel at their sub-block's origin
    ///     (<see cref="DaggerfallExteriorLegend.OriginCode" />, automap row z / 64 and column x / 64 of the block, the pixel
    ///     under the building's marker): of the 9,005 sub-blocks over the 920 RMBs, 25 lie outside their block and 1,805 on a
    ///     code the game leaves undrawn; on the 7,175 left the marker's class color
    ///     (<see cref="DaggerfallExteriorLegend.MarkerCategory" />) is the drawn color on all 7,175, and the code is the
    ///     building type plus one on 7,169 (the automap verifier's C10, a control on this census). Near misses on the same
    ///     pixels: the type plus one alone 7,172 (GEMSAL03.RMB's gem store and the temples of HAL.RMB and KRAVAL00.RMB stand
    ///     on house code 19); the palace a class of its own 7,150; taverns grouped with guildhalls and temples 6,885; the
    ///     origin pixel read transposed 6,757, or with the automap's rows flipped 6,650; BMT's hues (the legend without
    ///     PAL.RAW) 0. Figures: the review pass's census
    ///     (TestOutput/daggerfall-map-colors-20261021/receipts/review_building_classes.json, "blocks"), with the automap
    ///     verifier's own readers.
    /// </summary>
    [Fact]
    public void BuildingClasses_AreTheAutomapsColorAtEverySubBlockOrigin()
    {
        var arena2 = Arena2();
        var palette = DaggerfallPalRaw.Parse(File.ReadAllBytes(Path.Combine(arena2, DaggerfallPalRaw.FileName)));
        var legend = DaggerfallExteriorLegend.Create(palette);
        var hues = DaggerfallExteriorLegend.Create(null);
        var guild = Bytes(legend.Categories[DaggerfallExteriorLegend.Guild].Color);
        var blocks = DaggerfallBlocksFile.Open(Path.Combine(arena2, DaggerfallBlocksFile.FileName));
        int rmbs = 0, subBlocks = 0, outside = 0, undrawn = 0, drawn = 0, typeCodes = 0;
        int equal = 0, typeAlone = 0, palaceOwn = 0, tavernsWithGuilds = 0, transposed = 0, flipped = 0, withHues = 0;
        for (var entry = 0; entry < blocks.Count; entry++)
        {
            if (blocks.TypeAt(entry) != DaggerfallBlockType.Rmb)
            {
                continue;
            }

            rmbs++;
            var block = blocks.ParseRmb(entry);
            foreach (var sub in block.SubRecords)
            {
                subBlocks++;
                if (DaggerfallExteriorLegend.OriginCode(block, sub) is not { } code)
                {
                    outside++;
                    continue;
                }

                if (DaggerfallExteriorAutomap.GamePaletteIndex(code) is not { } index)
                {
                    undrawn++;
                    continue;
                }

                drawn++;
                var (red, green, blue, _) = palette.GetEntry(index);
                var pixel = (red, green, blue);
                var type = block.Buildings[sub.Index].BuildingType;
                var category = DaggerfallExteriorLegend.MarkerCategory(type, code);
                var own = ClassColor(legend, category);
                var (transposedCode, flippedCode) = Misread(block, sub);
                equal += own == pixel ? 1 : 0;
                typeCodes += code == (int)type + 1 ? 1 : 0;
                typeAlone += ClassColor(legend, DaggerfallExteriorLegend.BuildingCategory(type)) == pixel ? 1 : 0;
                palaceOwn += type != DaggerfallBuildingType.Palace && own == pixel ? 1 : 0;
                var tavernGroupColor = category == DaggerfallExteriorLegend.Tavern ? guild : own;
                tavernsWithGuilds += tavernGroupColor == pixel ? 1 : 0;
                transposed += ClassColor(legend, DaggerfallExteriorLegend.MarkerCategory(type, transposedCode)) == pixel
                    ? 1
                    : 0;
                flipped += ClassColor(legend, DaggerfallExteriorLegend.MarkerCategory(type, flippedCode)) == pixel ? 1 : 0;
                withHues += ClassColor(hues, category) == pixel ? 1 : 0;
            }
        }

        Assert.Equal((920, 9_005, 25, 1_805, 7_175), (rmbs, subBlocks, outside, undrawn, drawn));
        Assert.Equal((7_175, 7_169), (equal, typeCodes));
        Assert.Equal((7_172, 7_150, 6_885), (typeAlone, palaceOwn, tavernsWithGuilds));
        Assert.Equal((6_757, 6_650, 0), (transposed, flipped, withHues));
    }

    /// <summary>
    ///     Daggerfall's map through the world source: its legend colors the four building classes with PAL.RAW's entries,
    ///     and of its 647 building markers 603 stand on a pixel the game automap draws (44 on an undrawn code), all 603 in
    ///     their own marker's color. Near misses on the same pixels: the type plus one alone 602 (GEMSAL03.RMB's gem store in
    ///     slot 28, on house pixel (312, 305)); the palace a class of its own 602; taverns grouped with guildhalls and
    ///     temples 583; the origin pixel read transposed 575, or with the automap's rows flipped 563; BMT's hues 0. Figures:
    ///     the review pass's census (TestOutput/daggerfall-map-colors-20261021/receipts/review_building_classes.json,
    ///     "daggerfall").
    /// </summary>
    [Fact]
    public async Task DaggerfallCity_BuildingMarkersStandOnTheirOwnClassColor()
    {
        var arena2 = Arena2();
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        var id = Capitals[0].Id;
        Assert.True(catalog.TryGetEntry(id, out var daggerfall));
        var map = await source.LoadMapAsync(daggerfall, token);
        var level = await source.LoadExteriorAsync(id, token);
        Assert.NotNull(map);
        Assert.NotNull(level);

        var legend = map.Document.Legend;
        Assert.Equal(PalRawColors[0xF0], Bytes(legend.Categories[DaggerfallExteriorLegend.Shop].Color));
        Assert.Equal(PalRawColors[0x65], Bytes(legend.Categories[DaggerfallExteriorLegend.Guild].Color));
        Assert.Equal(PalRawColors[0xC7], Bytes(legend.Categories[DaggerfallExteriorLegend.Tavern].Color));
        Assert.Equal(PalRawColors[0x4D], Bytes(legend.Categories[DaggerfallExteriorLegend.House].Color));
        var raster = Assert.Single(Assert.Single(map.Document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorMapBuilder.GameColorsLayerId).Rasters);
        var buildings = Assert.Single(map.Document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorMapBuilder.BuildingsLayerId).Markers;
        var hues = DaggerfallExteriorLegend.Create(null);
        var guild = Bytes(legend.Categories[DaggerfallExteriorLegend.Guild].Color);
        int drawn = 0, undrawn = 0, equal = 0, typeAlone = 0, palaceOwn = 0, tavernsWithGuilds = 0;
        int transposed = 0, flipped = 0, withHues = 0;
        foreach (var marker in buildings)
        {
            var (red, green, blue, alpha) = PixelUnder(raster, marker.Position);
            if (alpha == 0)
            {
                undrawn++;
                continue;
            }

            drawn++;
            Assert.True(DaggerfallExteriorLegend.TryDecode(marker.Id, out _, out var slot, out var ordinal));
            var parsed = level.Blocks[slot].Block;
            Assert.NotNull(parsed);
            var type = parsed.Block.Buildings[ordinal].BuildingType;
            var pixel = ((byte)red, (byte)green, (byte)blue);
            var own = ClassColor(legend, marker.CategoryIndex);
            var (transposedCode, flippedCode) = Misread(parsed.Block, parsed.Block.SubRecords[ordinal]);
            equal += own == pixel ? 1 : 0;
            typeAlone += ClassColor(legend, DaggerfallExteriorLegend.BuildingCategory(type)) == pixel ? 1 : 0;
            palaceOwn += type != DaggerfallBuildingType.Palace && own == pixel ? 1 : 0;
            var tavernGroupColor = marker.CategoryIndex == DaggerfallExteriorLegend.Tavern ? guild : own;
            tavernsWithGuilds += tavernGroupColor == pixel ? 1 : 0;
            transposed += ClassColor(legend, DaggerfallExteriorLegend.MarkerCategory(type, transposedCode)) == pixel ? 1 : 0;
            flipped += ClassColor(legend, DaggerfallExteriorLegend.MarkerCategory(type, flippedCode)) == pixel ? 1 : 0;
            withHues += ClassColor(hues, marker.CategoryIndex) == pixel ? 1 : 0;
        }

        Assert.Equal((647, 603, 44), (buildings.Count, drawn, undrawn));
        Assert.Equal((603, 602, 602, 583), (equal, typeAlone, palaceOwn, tavernsWithGuilds));
        Assert.Equal((575, 563, 0), (transposed, flipped, withHues));
    }

    /// <summary>A legend category's color in 8-bit channels.</summary>
    private static (byte R, byte G, byte B) ClassColor(MapLegend legend, int category)
    {
        return Bytes(legend.Categories[category].Color);
    }

    /// <summary>
    ///     The automap codes two misreadings of a sub-block's origin take (the near misses): its pixel read transposed (row
    ///     x / 64, column z / 64), and with the automap's rows flipped (row 63 - z / 64); none for an origin outside the
    ///     block.
    /// </summary>
    private static (byte? Transposed, byte? Flipped) Misread(DaggerfallRmbBlock block, DaggerfallRmbSubRecord sub)
    {
        const int units = DaggerfallRmbBlock.UnitsPerBlock / DaggerfallRmbBlock.AutoMapSize;
        const int size = DaggerfallRmbBlock.AutoMapSize;
        if (sub.XPos is < 0 or >= DaggerfallRmbBlock.UnitsPerBlock || sub.ZPos is < 0 or >= DaggerfallRmbBlock.UnitsPerBlock)
        {
            return (null, null);
        }

        var automap = block.AutoMap.Span;
        int row = sub.ZPos / units, column = sub.XPos / units;
        return (automap[column * size + row], automap[(size - 1 - row) * size + column]);
    }

    /// <summary>A straight-alpha color's 8-bit channels, as the map view draws it.</summary>
    private static (byte R, byte G, byte B) Bytes(Vector4 color)
    {
        return ((byte)MathF.Round(color.X * 255), (byte)MathF.Round(color.Y * 255), (byte)MathF.Round(color.Z * 255));
    }

    /// <summary>The raster's pixel under a map point, from its placement.</summary>
    private static (int R, int G, int B, int A) PixelUnder(MapRaster raster, MapPoint point)
    {
        var bounds = raster.Bounds;
        var x = (int)Math.Floor((point.X - bounds.X) * raster.Image.Width / bounds.Width);
        var y = (int)Math.Floor((point.Y - bounds.Y) * raster.Image.Height / bounds.Height);
        Assert.InRange(x, 0, raster.Image.Width - 1);
        Assert.InRange(y, 0, raster.Image.Height - 1);
        return Pixel(raster, x, y);
    }

    /// <summary>The pixels of each drawn palette index, and the pixels not drawn, of a code census.</summary>
    private static (SortedDictionary<byte, long> Colors, long Skipped) Colors(long[] codes)
    {
        var colors = new SortedDictionary<byte, long>();
        long skipped = 0;
        for (var code = 0; code < codes.Length; code++)
        {
            if (codes[code] == 0)
            {
                continue;
            }

            if (DaggerfallExteriorAutomap.GamePaletteIndex((byte)code) is { } index)
            {
                colors[index] = colors.GetValueOrDefault(index) + codes[code];
            }
            else
            {
                skipped += codes[code];
            }
        }

        return (colors, skipped);
    }

    private static (int R, int G, int B, int A) Pixel(MapRaster raster, int x, int y)
    {
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    /// <summary>The diagnostic automap layer of an exterior map.</summary>
    private static MapLayer DiagnosticLayer(MapDocument document)
    {
        return Assert.Single(document.Layers,
            static candidate => candidate.Id == DaggerfallExteriorMapBuilder.AutomapLayerId);
    }

    private static string Arena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "MAPS.BSA")), RealAssetPaths.SkipMessage("MAPS.BSA"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, DaggerfallBlocksFile.FileName)),
            RealAssetPaths.SkipMessage(DaggerfallBlocksFile.FileName));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, DaggerfallPalRaw.FileName)),
            RealAssetPaths.SkipMessage(DaggerfallPalRaw.FileName));
        return arena2;
    }
}
