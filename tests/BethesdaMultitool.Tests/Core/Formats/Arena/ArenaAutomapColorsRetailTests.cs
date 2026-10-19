using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of ACD.EXE's automap colors on the retail Steam install: AUTOMAP.IMG's palette,
///     the census of every shipped level at full intensity, the pinned levels' index planes, the level markers' agreement
///     with the automap's wall ids, and the world viewer's layer.
/// </summary>
/// <remarks>
///     <para>
///         <b>Sources.</b> The automap RE and its independent verifier (TestOutput/automap-colors-re-20261014 and -verify,
///         2026-10-14; the verifier's figures bind): both cell readers emulated over every retail cell, the census by world
///         CORRECTED by the verifier (interiors 0x35 253,094, 0x95 129, 0x97 86, where the investigator's .INF parser
///         reported 253,098 / 127 / 84), and the index-plane convention of its <c>v_pins.py</c>: width x depth bytes, 0xFF
///         where nothing is drawn, row 0 north, image column x showing voxel column width - 1 - x. Every figure here was
///         recomputed 2026-10-15 by this package's read-only Python pass
///         (TestOutput/automap-colors-layer-20261015/scratch/arena_census.py and arena_markers.py, over the verifier's own
///         retail readers and its rule model, which equals the emulated game on every retail cell), reproducing the
///         verifier's census exactly.
///     </para>
///     <para>
///         <b>Populations.</b> The .MIF levels are read as the game reads them, loose files first and GLOBAL.BSA second (550
///         files, 726 levels: 271 interiors through their own .INF, 455 city-kind levels through TCN.INF, WILD.MIF among
///         them; every city .INF carries the same ids). The wilderness is the 70 SHIPPED chunks read from GLOBAL.BSA
///         directly, through TWN.INF, as the top view's census reads them: the game writes WILD001..004.RMD loose when the
///         player leaves a city, and on the played install the verifier read those loose copies shadow the archived ones,
///         giving its loose-first figures (0x30 34,210, 0xB4 29,764, 0x94 24, none 222,722). The shipped chunks give 0x30
///         34,768, 0xB4 31,972, 0x94 24 and none 219,956 (the package's Python pass, both populations).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaAutomapColorsRetailTests
{
    /// <summary>The SHA-256 of the GLOBAL.BSA the figures were measured on (16,802,136 bytes).</summary>
    private const string GlobalArchiveSha256 = "345385c1565d9ca73e2d59d71a422498135485e2d01d4df66355ed804209042d";

    /// <summary>AUTOMAP.IMG (64,780 bytes, in GLOBAL.BSA on the Steam install), the investigator's and verifier's.</summary>
    private const string AutomapImgSha256 = "9871b3d762f3f5cf15c3e054af053848e8d2b5c6e9cd862127154530b5103b41";

    /// <summary>Its 768 palette bytes.</summary>
    private const string AutomapPaletteSha256 = "b9c2c75ab0ccfa61acab4d193ff7c44df831e0c04d72c8071285d35745e3061d";

    private const string MifExtension = ".MIF";
    private const string RmdExtension = ".RMD";
    private const byte None = ArenaAutomapColors.Undrawn;

    /// <summary>The colors the automap draws on retail at full intensity, the near miss PAL.COL differs at every one.</summary>
    private static readonly byte[] DrawnIndices = [0x30, 0x35, 0x4A, 0x94, 0x95, 0x97, 0xB4, 0xD4, 0xF4];

    /// <summary>AUTOMAP.IMG's colors promoted to 8 bits (the investigator's table 2.7, recomputed).</summary>
    private static readonly Dictionary<byte, (byte R, byte G, byte B)> PaletteColors = new()
    {
        [0x05] = (170, 130, 81), [0x30] = (109, 69, 32), [0x35] = (130, 89, 48), [0x38] = (142, 101, 60),
        [0x3C] = (158, 117, 73), [0x4A] = (146, 0, 0), [0x86] = (195, 69, 36), [0x8D] = (227, 36, 16),
        [0x94] = (255, 0, 0), [0x95] = (0, 105, 0), [0x96] = (247, 255, 0), [0x97] = (0, 0, 255),
        [0xA6] = (146, 117, 93), [0xAD] = (125, 130, 134), [0xB4] = (109, 138, 174), [0xC6] = (113, 85, 60),
        [0xCD] = (69, 60, 48), [0xD4] = (20, 40, 40), [0xE6] = (113, 81, 48), [0xED] = (105, 81, 56),
        [0xF4] = (97, 85, 60)
    };

    /// <summary>The 271 interior levels, 520,721 cells (verifier, corrected).</summary>
    private static readonly SortedDictionary<byte, int> InteriorCensus = new()
    {
        [0x35] = 253_094, [0x4A] = 2_318, [0x94] = 5_602, [0x95] = 129, [0x97] = 86, [0xB4] = 15_822, [0xD4] = 5_999,
        [0xF4] = 35_172, [None] = 202_499
    };

    /// <summary>The 455 city-kind levels, 517,389 cells.</summary>
    private static readonly SortedDictionary<byte, int> CityCensus = new()
    {
        [0x35] = 89_991, [0x4A] = 5_698, [0xB4] = 15_888, [0xF4] = 10_384, [None] = 395_428
    };

    /// <summary>The 70 shipped chunks (GLOBAL.BSA), 286,720 cells.</summary>
    private static readonly SortedDictionary<byte, int> ChunkCensus = new()
    {
        [0x30] = 34_768, [0x94] = 24, [0xB4] = 31_972, [None] = 219_956
    };

    /// <summary>The pinned levels: counts by color and the index plane's SHA-256 (v_pins convention).</summary>
    private static readonly Dictionary<string, (Dictionary<byte, int> Counts, string Sha256)> Pins = new()
    {
        ["START.MIF L0"] = (new Dictionary<byte, int>
        {
            [0x35] = 1_494, [0x4A] = 14, [0x95] = 1, [0xB4] = 264, [0xF4] = 41, [None] = 686
        }, "ca3635f371eaafb3928f7b4ecee18731b0751895dc8a0141c65e5f3e2f639ce0"),
        ["IMPERIAL.MIF L0"] = (new Dictionary<byte, int>
        {
            [0x35] = 4_489, [0x4A] = 183, [0xB4] = 396, [None] = 11_316
        }, "dd3ddb9fbeae93209cafc77d2803b827baa297d64f1ebb401672ec4a66b6ab26"),
        ["BLANK.MIF L0"] = (new Dictionary<byte, int>
        {
            [0x35] = 205, [0x4A] = 269, [0xF4] = 10_384, [None] = 5_526
        }, "e1f962f22a3e5193837bceeb913d897518cb4ab61e6125d1a53d8e3ed005dad9"),
        ["42026882.MIF L0"] = (new Dictionary<byte, int>
        {
            [0x35] = 6_121, [0x4A] = 36, [0x94] = 373, [0x95] = 1, [0x97] = 1, [0xB4] = 5, [0xD4] = 183, [0xF4] = 761,
            [None] = 2_519
        }, "b984fe7aa1b3e724fb4c9df69af552faea5e6c121115a98597e6954039e023e4"),
        ["42026882.MIF L1"] = (new Dictionary<byte, int>
        {
            [0x35] = 6_167, [0x4A] = 13, [0x94] = 525, [0x95] = 1, [0x97] = 1, [0xD4] = 253, [0xF4] = 589, [None] = 2_451
        }, "f0448dde58ec362847b187d66e4ce95ec5fa9aa47d42d4cfdefb628776ac41d6"),
        ["WILD010.RMD"] = (new Dictionary<byte, int>
        {
            [0x30] = 343, [0x94] = 1, [None] = 3_752
        }, "f7b21e68c1f060d8e3d2bb5ab104f7169928dfb2b010e7ea22864bf48a5c248e")
    };

    /// <summary>
    ///     The palette is AUTOMAP.IMG's own, read loose first then from GLOBAL.BSA (the bytes the RE measured, its 768
    ///     palette bytes and every drawn color of table 2.7), and the near miss PAL.COL differs at every index the retail
    ///     automap draws (0x94 is red here, (78, 61, 48) through PAL.COL).
    /// </summary>
    [Fact]
    public void Palette_IsAutomapImgsOwn_NotPalCol()
    {
        var root = RequireInstall();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var image = library.ReadFile(ArenaAutomapPalette.FileName, out _);
        Assert.NotNull(image);
        Assert.Equal((64_780, AutomapImgSha256), (image.Length, Convert.ToHexStringLower(SHA256.HashData(image))));

        var palette = ArenaAutomapPalette.TryRead(library, out var reason);

        Assert.NotNull(palette);
        Assert.Null(reason);
        Assert.Equal(AutomapPaletteSha256, Convert.ToHexStringLower(SHA256.HashData(palette.Vga6Bit)));
        foreach (var (index, color) in PaletteColors)
        {
            Assert.Equal((index, color), (index, palette.ColorOf(index)));
        }

        var game = Palette.LoadArenaCol(library.ReadFile(ArenaLevelLibrary.PaletteName, out _) ??
                                        throw new FileNotFoundException("The install holds no PAL.COL."));
        foreach (var index in DrawnIndices)
        {
            var (red, green, blue, _) = game.GetEntry(index);
            Assert.NotEqual((red, green, blue), palette.ColorOf(index));
        }

        var (pcRed, pcGreen, pcBlue, _) = game.GetEntry(0x94);
        Assert.Equal(((byte)78, (byte)61, (byte)48), (pcRed, pcGreen, pcBlue));
    }

    /// <summary>
    ///     The census of every shipped level at full intensity (see the remarks) equals the verifier's corrected census:
    ///     interiors, city-kind levels and the shipped chunks, color by color, with 520,721, 517,389 and 286,720 cells.
    /// </summary>
    [Fact]
    public async Task Census_OfEveryShippedLevel_EqualsTheVerifiedCensus()
    {
        var root = await RequireMeasuredInstallAsync();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var ids = new Dictionary<string, ArenaAutomapIds>(StringComparer.OrdinalIgnoreCase);
        var interiors = new SortedDictionary<byte, int>();
        var cities = new SortedDictionary<byte, int>();
        int interiorLevels = 0, cityLevels = 0;
        foreach (var (_, level) in MifLevels(library))
        {
            var kind = ArenaLevelLibrary.KindOf(level);
            var plane = ArenaAutomapColors.IndexPlane(ArenaLevelPlanes.FromMifLevel(level), kind,
                Ids(library, ids, ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null)));
            Add(kind == ArenaMapKind.Interior ? interiors : cities, plane);
            interiorLevels += kind == ArenaMapKind.Interior ? 1 : 0;
            cityLevels += kind == ArenaMapKind.City ? 1 : 0;
        }

        var chunks = new SortedDictionary<byte, int>();
        var chunkCount = 0;
        var wilderness = Ids(library, ids, ArenaLevelLibrary.InfFileName(null, ArenaMapKind.Wilderness, null));
        foreach (var (_, chunk) in ShippedChunks(root))
        {
            Add(chunks, ArenaAutomapColors.IndexPlane(ArenaLevelPlanes.FromRmd(chunk), ArenaMapKind.Wilderness,
                wilderness));
            chunkCount++;
        }

        Assert.Equal((271, 455, 70), (interiorLevels, cityLevels, chunkCount));
        Assert.Equal(InteriorCensus, interiors);
        Assert.Equal(520_721, interiors.Values.Sum());
        Assert.Equal(CityCensus, cities);
        Assert.Equal(517_389, cities.Values.Sum());
        Assert.Equal(ChunkCensus, chunks);
        Assert.Equal(286_720, chunks.Values.Sum());
    }

    /// <summary>
    ///     The pinned levels' counts and index planes (see the remarks): START.MIF level 0, the Imperial City, BLANK.MIF level
    ///     0, both levels of 42026882.MIF (DAGOTH1/2.INF, whose texture lines precede any section header: each level holds
    ///     exactly one *LEVELUP wall, id 28, and one *LEVELDOWN wall, id 27; a header-gated id count, 17 / 16, would show
    ///     no stairs) and the chunk WILD010.RMD, one of the three that place the dungeon entrance flat (ITEM 15).
    /// </summary>
    [Fact]
    public async Task PinnedLevels_MatchTheirIndexPlanes()
    {
        var root = await RequireMeasuredInstallAsync();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var ids = new Dictionary<string, ArenaAutomapIds>(StringComparer.OrdinalIgnoreCase);
        var planes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (name, level) in MifLevels(library))
        {
            if (!Pins.ContainsKey(name))
            {
                continue;
            }

            var kind = ArenaLevelLibrary.KindOf(level);
            planes[name] = ArenaAutomapColors.IndexPlane(ArenaLevelPlanes.FromMifLevel(level), kind,
                Ids(library, ids, ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null)));
        }

        var wild = ShippedChunks(root).Single(static pair => pair.Name == "WILD010.RMD").Chunk;
        planes["WILD010.RMD"] = ArenaAutomapColors.IndexPlane(ArenaLevelPlanes.FromRmd(wild), ArenaMapKind.Wilderness,
            Ids(library, ids, ArenaLevelLibrary.InfFileName(null, ArenaMapKind.Wilderness, null)));

        foreach (var (name, (counts, sha256)) in Pins)
        {
            Assert.True(planes.ContainsKey(name), name + " was not read.");
            var plane = planes[name];
            Assert.Equal(new SortedDictionary<byte, int>(counts), ArenaAutomapColors.Census(plane));
            Assert.Equal((name, sha256), (name, Convert.ToHexStringLower(SHA256.HashData(plane))));
        }

        var dagoth = Ids(library, ids, "DAGOTH1.INF");
        Assert.Equal(((byte)28, (byte)27), (dagoth.LevelUp, dagoth.LevelDown));
    }

    /// <summary>
    ///     The level markers follow the automap's wall ids (0000:3825) on every shipped .MIF level: 129 *LEVELUP and 86
    ///     *LEVELDOWN markers on exactly the automap's 0x95 and 0x97 cells, 5,522 menu walls (the automap's 75 interior and
    ///     5,447 city menu walls) and 2,494 doors. The near miss, the former high byte &amp; 0x7F id, finds 5,504 menu walls:
    ///     it misses the 18 of BLANK.MIF level 0, whose low bytes are 0x40 or more.
    /// </summary>
    [Fact]
    public async Task Markers_FollowTheAutomapsWallIds()
    {
        var root = await RequireMeasuredInstallAsync();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var ids = new Dictionary<string, ArenaAutomapIds>(StringComparer.OrdinalIgnoreCase);
        var textures = new Dictionary<string, ArenaInfVoxelTextures>(StringComparer.OrdinalIgnoreCase);
        var counts = new Dictionary<ArenaVoxelMarkerKind, int>();
        int highByteMenus = 0, blankMenus = 0, mismatchedCells = 0;
        foreach (var (name, level) in MifLevels(library))
        {
            var kind = ArenaLevelLibrary.KindOf(level);
            var infName = ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null);
            if (!textures.TryGetValue(infName, out var index))
            {
                index = library.ResolveTextures(null, kind, infName, out _) ??
                        throw new FileNotFoundException("The install holds no " + infName + ".");
                textures[infName] = index;
            }

            var planes = ArenaLevelPlanes.FromMifLevel(level);
            var markers = ArenaLevelMarkers.Transitions(planes, index, TestContext.Current.CancellationToken);
            foreach (var marker in markers)
            {
                counts[marker.Kind] = counts.GetValueOrDefault(marker.Kind) + 1;
            }

            blankMenus += name == "BLANK.MIF L0" ? markers.Count(static m => m.Kind == ArenaVoxelMarkerKind.Menu) : 0;
            highByteMenus += HighByteMenuWalls(planes, index);
            var plane = ArenaAutomapColors.IndexPlane(planes, kind, Ids(library, ids, infName));
            mismatchedCells += Mismatches(planes, plane, markers);
        }

        Assert.Equal((129, 86, 5_522, 2_494),
            (counts[ArenaVoxelMarkerKind.LevelUp], counts[ArenaVoxelMarkerKind.LevelDown],
                counts[ArenaVoxelMarkerKind.Menu], counts[ArenaVoxelMarkerKind.Door]));
        Assert.Equal(0, mismatchedCells);
        Assert.Equal((5_504, 18), (highByteMenus, blankMenus));
    }

    /// <summary>
    ///     The world viewer's START.MIF map carries the game's automap layer, hidden, and its raster's colors are the census'
    ///     (1,494 gray, 264 water, 41 platforms, 14 doors, 1 *LEVELUP wall, 686 transparent cells) through AUTOMAP.IMG's
    ///     palette.
    /// </summary>
    [Fact]
    public async Task WorldViewer_StartMif_CarriesTheGamesAutomapLayer()
    {
        var root = await RequireMeasuredInstallAsync();
        var token = TestContext.Current.CancellationToken;
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif("START.MIF"), out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var layer = Assert.Single(map.Document.Layers, static candidate =>
            candidate.Id == ArenaWorldMapBuilder.AutomapLayerId);
        Assert.False(layer.Visible);
        var image = Assert.Single(layer.Rasters).Image;
        Assert.Equal((50, 50), (image.Width, image.Height));
        var colors = ColorCounts(image);

        Assert.Equal(1_494, colors[Opaque(0x35)]);
        Assert.Equal(264, colors[Opaque(0xB4)]);
        Assert.Equal(41, colors[Opaque(0xF4)]);
        Assert.Equal(14, colors[Opaque(0x4A)]);
        Assert.Equal(1, colors[Opaque(0x95)]);
        Assert.Equal(686, colors[((byte)0, (byte)0, (byte)0, (byte)0)]);
    }

    /// <summary>How many pixels of an image take each RGBA value.</summary>
    private static Dictionary<(byte R, byte G, byte B, byte A), int> ColorCounts(DecodedImage image)
    {
        var colors = new Dictionary<(byte R, byte G, byte B, byte A), int>();
        var pixels = image.Pixels.Span;
        for (var offset = 0; offset + 3 < pixels.Length; offset += 4)
        {
            var key = (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
            colors[key] = colors.GetValueOrDefault(key) + 1;
        }

        return colors;
    }

    /// <summary>Every level of every .MIF, loose first then GLOBAL.BSA, named "FILE.MIF Ln".</summary>
    private static IEnumerable<(string Name, ArenaMifLevel Level)> MifLevels(ArenaLevelLibrary library)
    {
        foreach (var file in library.ListFiles(MifExtension))
        {
            var bytes = library.ReadFile(file.Name, out _) ??
                        throw new FileNotFoundException("The Arena install no longer holds " + file.Name + ".");
            var map = ArenaMifFile.Parse(bytes, file.Name);
            for (var index = 0; index < map.Levels.Count; index++)
            {
                yield return (string.Create(CultureInfo.InvariantCulture,
                    $"{file.Name.ToUpperInvariant()} L{index}"), map.Levels[index]);
            }
        }
    }

    /// <summary>The 70 chunks GLOBAL.BSA holds, read from the archive directly (see the remarks), in name order.</summary>
    private static List<(string Name, ArenaRmdFile Chunk)> ShippedChunks(string root)
    {
        using var archive = ArchiveReader.Open(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName));
        var names = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.ListFiles().Where(static candidate =>
                     candidate.Name.EndsWith(RmdExtension, StringComparison.OrdinalIgnoreCase)))
        {
            names.TryAdd(entry.Name, entry.FullPath);
        }

        var chunks = new List<(string Name, ArenaRmdFile Chunk)>(names.Count);
        foreach (var (name, fullPath) in names)
        {
            var bytes = archive.ReadFile(fullPath) ??
                        throw new InvalidDataException("GLOBAL.BSA would not read " + name + ".");
            chunks.Add((name.ToUpperInvariant(), ArenaRmdFile.Parse(bytes, name)));
        }

        return chunks;
    }

    /// <summary>A .INF's automap ids, read once.</summary>
    private static ArenaAutomapIds Ids(ArenaLevelLibrary library, Dictionary<string, ArenaAutomapIds> cache,
        string infName)
    {
        if (cache.TryGetValue(infName, out var ids))
        {
            return ids;
        }

        var inf = library.ResolveInf(infName) ?? throw new FileNotFoundException("The install holds no " + infName + ".");
        ids = ArenaAutomapIds.FromInf(ArenaInfVoxelTextures.FromInf(inf), ArenaFlatItems.FromInf(inf));
        cache[infName] = ids;
        return ids;
    }

    /// <summary>Counts an index plane's cells into a census.</summary>
    private static void Add(SortedDictionary<byte, int> census, byte[] plane)
    {
        foreach (var (value, count) in ArenaAutomapColors.Census(plane))
        {
            census[value] = census.GetValueOrDefault(value) + count;
        }
    }

    /// <summary>
    ///     The cells where the automap's transition colors and the markers disagree: a 0x95 cell without a *LEVELUP marker,
    ///     a 0x97 cell without a *LEVELDOWN marker, or such a marker on a cell of another color.
    /// </summary>
    private static int Mismatches(ArenaLevelPlanes planes, byte[] plane, List<ArenaVoxelMarker> markers)
    {
        var up = markers.Where(static m => m.Kind == ArenaVoxelMarkerKind.LevelUp)
            .Select(static m => (m.Column, m.Row)).ToHashSet();
        var down = markers.Where(static m => m.Kind == ArenaVoxelMarkerKind.LevelDown)
            .Select(static m => (m.Column, m.Row)).ToHashSet();
        var mismatches = 0;
        for (var row = 0; row < planes.Depth; row++)
        {
            for (var x = 0; x < planes.Width; x++)
            {
                var cell = (planes.Width - 1 - x, row);
                var value = plane[row * planes.Width + x];
                mismatches += (value == ArenaAutomapColors.LevelUpColor) == up.Contains(cell) ? 0 : 1;
                mismatches += (value == ArenaAutomapColors.LevelDownColor) == down.Contains(cell) ? 0 : 1;
            }
        }

        return mismatches;
    }

    /// <summary>The menu walls the former rule finds: solid walls whose (high byte &amp; 0x7F) - 1 is a *MENU slot.</summary>
    private static int HighByteMenuWalls(ArenaLevelPlanes planes, ArenaInfVoxelTextures textures)
    {
        var found = 0;
        foreach (var word in planes.Map1.AsSpan(0, Math.Min(planes.Map1.Length, planes.Width * planes.Depth)))
        {
            if (ArenaSceneAssembler.Classify(word) != ArenaVoxelKind.Wall)
            {
                continue;
            }

            var slot = ((word & 0x7F00) >> 8) - 1;
            if (textures.LevelUpIndex != slot && textures.LevelDownIndex != slot &&
                ArenaLevelMarkers.MenuId(textures, slot) is not null)
            {
                found++;
            }
        }

        return found;
    }

    private static (byte R, byte G, byte B, byte A) Opaque(byte index)
    {
        var (red, green, blue) = PaletteColors[index];
        return (red, green, blue, byte.MaxValue);
    }

    /// <summary>Skips unless Bucket-B runs and the Arena install with GLOBAL.BSA is present.</summary>
    private static string RequireInstall()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage(ArenaLevelLibrary.GlobalArchiveName));
        return root;
    }

    /// <summary>The install, its GLOBAL.BSA the one the figures were measured on.</summary>
    private static async Task<string> RequireMeasuredInstallAsync()
    {
        var root = RequireInstall();
        await using var stream = File.OpenRead(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName));
        var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, TestContext.Current.CancellationToken));
        Assert.Equal(GlobalArchiveSha256, actual);
        return root;
    }
}
