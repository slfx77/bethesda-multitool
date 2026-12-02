using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the in-game map layer (<c>travels.game-map</c>) on the retail JARs,
///     against the large in-game map of the running games: five 17 x 17 windows of map 2 captured on 2026-11-15 and
///     decoded cell by cell.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is compared.</b> The layer's shipped picture of map 2, raster 1 of the layout document (every retail
///         map is generated, so raster i is map i + 1), read at byte <c>(y * 35 + x) * 4</c> for cell (x, y) and turned
///         into the decoder's letters. Only the raster is read: the comparison pins the picture's orientation, its
///         bounds and the builder's wiring against the running games. <see cref="TravelsGameMap.Values" /> and
///         <see cref="TravelsGameMap.Color" /> serve only the wrong-rule controls.
///     </para>
///     <para>
///         <b>The window rule</b> is the test's own (TRAVELS-3D spec/S5-edges-gates.md 1.6; p6 READ-stormhold.md 2.1;
///         p6 VERIFY-dawnstar.md section 2; emulator/COMPARE-MAP.md lines 12-13): window column c and row r, 0 to 16
///         with the player at (8, 8), sample at player (x, y) facing north (x + c - 8, y + r - 8), south
///         (x - (c - 8), y - (r - 8)), east (x - (r - 8), y + (c - 8)) and west (x + (r - 8), y - (c - 8)). Only cells
///         inside the map (0 to 34 on both axes) are compared, and never the center, which the game paints green for
///         the player.
///     </para>
///     <para>
///         <b>The windows</b> are Measured: the decoder's "observed" blocks, rows r = 0 to 16 and characters c = 0 to
///         16, # black, . white, B blue, M red, P the player. Dated pointer: TRAVELS-3D/emulator/map-decode-*.txt,
///         2026-11-15; retained record: docs/formats/reference/travels-mobile.md, section "Stormhold and Dawnstar: the
///         in-game map". The decoder's own counts (255, 221, 238, 238 and 238 cells) include the player's cell; the
///         counts asserted here, without it (254, 220, 237, 237 and 237), are derived. The captures were compared with
///         the written rules' expectation through the mirrors, not with this layer; this test is the layer's first
///         comparison with them.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsGameMapRetailTests
{
    private const string Layout = "travels/dungeons";
    private const string GameMapLayer = "travels.game-map";
    private const int MapId = 2;
    private const int MapSize = 35;
    private const int Side = 17;
    private const int Half = 8;

    /// <summary>
    ///     Stormhold map 2 at (17, 28) facing north, launch sh-003 frame <c>022-map-18.png</c>
    ///     (<c>map-decode-sh-003-022-objects.txt</c> lines 8-24); its two blue cells are the chests at (14, 27) and
    ///     (24, 29).
    /// </summary>
    private static readonly Window StormholdNorth = new("sh-003 022-map-18", 17, 28, 'N', 254,
    [
        "#....####...#.###",
        "##.######........",
        "##.######...####.",
        "##.######...#####",
        "##.##############",
        ".................",
        "..###############",
        "..#..B###########",
        "........P#####...",
        "###...##.#####.B.",
        "###...##.#####...",
        "###...##.########",
        "########.########",
        "########.########",
        "########.########",
        "########.########",
        "########.########"
    ], null);

    /// <summary>
    ///     Dawnstar map 2's four windows: launch 010 frames <c>016-map-a.png</c> at (17, 30) facing north and
    ///     <c>023-map-b.png</c> at (17, 29) facing west (<c>map-decode-ds-010-016.txt</c> and <c>-010-023.txt</c> lines
    ///     8-24), launch 011 frames <c>004-map-w1.png</c> at (16, 29) and <c>006-map-w2.png</c> at (15, 29), both
    ///     facing west (<c>map-decode-ds-011-w1.txt</c> lines 8-24, <c>-011-w2.txt</c> lines 9-25). Their one blue cell
    ///     is the chest on the special cell (17, 24). In the last, window (8, 7), cell (14, 29), is red: a monster the
    ///     game's view pass had seen (decoder line 48), which a new game's objects never are, so the layer draws it
    ///     white. Not used: launch 011's w3 to w5, whose logs assume a step that did not happen (COMPARE-MAP.md lines
    ///     26-28).
    /// </summary>
    private static readonly Window[] DawnstarWindows =
    [
        new("010 016-map-a", 17, 30, 'N', 220,
        [
            ".................",
            "######.....######",
            "######..B..######",
            "######.....######",
            "#################",
            "##...############",
            "##...############",
            ".........########",
            "########P########",
            "########.########",
            "########.########",
            "########.########",
            "########.########",
            "########.########",
            "########.########",
            "########.########",
            "########.########"
        ], null),
        new("010 023-map-b", 17, 29, 'W', 237,
        [
            "########.######.#",
            "########.######.#",
            "########...####.#",
            "########...####.#",
            "########...####.#",
            "########.######.#",
            "########.###....#",
            "########.###....#",
            "........P###.B..#",
            "############....#",
            "############....#",
            "###############.#",
            "###############.#",
            "###############.#",
            "###############..",
            "###############..",
            "###############.."
        ], null),
        new("011 004-map-w1", 16, 29, 'W', 237,
        [
            "########.###..#.#",
            "########.######.#",
            "########.######.#",
            "########...####.#",
            "########...####.#",
            "########...####.#",
            "########.######.#",
            "########.###....#",
            "########P###....#",
            ".........###.B..#",
            "############....#",
            "############....#",
            "###############.#",
            "###############.#",
            "###############.#",
            "###############..",
            "###############.."
        ], null),
        new("011 006-map-w2", 15, 29, 'W', 237,
        [
            "######.....#..#.#",
            "########.###..#.#",
            "########.######.#",
            "########.######.#",
            "########...####.#",
            "########...####.#",
            "########...####.#",
            "########M######.#",
            "########P###....#",
            "########.###....#",
            ".........###.B..#",
            "############....#",
            "############....#",
            "###############.#",
            "###############.#",
            "###############.#",
            "###############.."
        ], new Difference(8, 7, 14, 29, 'M', '.'))
    ];

    /// <summary>
    ///     Stormhold's shipped map-2 picture shows what the running game showed: 254 cells compared, none different.
    ///     The picture lies on map 2's footprint, 35 x 35. Controls, each of which must find a difference: the window
    ///     read mirrored (north: (x - (c - 8), y + (r - 8))); the picture read transposed (the letter of cell (y, x)
    ///     taken for (x, y)).
    /// </summary>
    [Fact]
    public async Task Stormhold_ThePicture_IsTheRunningGamesWindow()
    {
        var result = await LoadAsync(false);
        var letters = Letters(ShippedRaster(result));

        AssertMatches(StormholdNorth, letters);
        Assert.NotEmpty(Compare(StormholdNorth, Mirrored, letters).Differences);
        Assert.NotEmpty(Compare(StormholdNorth, Sample, Transposed(letters)).Differences);
    }

    /// <summary>
    ///     Dawnstar's shipped map-2 picture shows what the running game showed in four windows: 220, 237, 237 and 237
    ///     cells compared; none different in the first three; in the fourth exactly one, window (8, 7), cell (14, 29),
    ///     red in the game and white in the layer. Controls, each of which must find a difference in every window: the
    ///     window read mirrored (west: (x + (r - 8), y + (c - 8))); the picture read transposed; Dawnstar's merge with
    ///     bit 8 tested before 4 (the stored 24 of (17, 24), the chest on the special cell, then reads 8 where the game
    ///     showed blue); unflagged monsters drawn red (2 added wherever the object grid has bit 2 on a cell that is not
    ///     rock: the monster start keys (12, 29), (19, 24) and (23, 22), which the game showed open, turn red).
    /// </summary>
    [Fact]
    public async Task Dawnstar_ThePicture_IsTheRunningGamesWindows()
    {
        var result = await LoadAsync(true);
        var letters = Letters(ShippedRaster(result));
        var objects = result.Objects.Map(MapId);
        var grid = objects.Grid;
        Assert.NotNull(grid);
        var eightFirst = LettersOf(EightBeforeFour(grid));
        var monstersRed = LettersOf(MonstersMarked(TravelsGameMap.Values(BethesdaGame.Dawnstar, objects), grid));

        foreach (var window in DawnstarWindows)
        {
            AssertMatches(window, letters);
            Assert.NotEmpty(Compare(window, Mirrored, letters).Differences);
            Assert.NotEmpty(Compare(window, Sample, Transposed(letters)).Differences);
            var wrongMerge = Compare(window, Sample, eightFirst).Differences;
            Assert.Contains(wrongMerge, static difference => (difference.X, difference.Y) == (17, 24) &&
                                                             difference.Observed == 'B' && difference.Shown == '8');
            Assert.Contains(Compare(window, Sample, monstersRed).Differences,
                static difference => difference.Shown == 'M' && difference.Observed == '.');
        }
    }

    /// <summary>
    ///     A window's literal is 17 rows of 17 letters with the player at its center; the layer's letters match it on
    ///     exactly the derived count of compared cells, with no difference or the one difference the window names.
    /// </summary>
    private static void AssertMatches(Window window, char[] letters)
    {
        Assert.Equal(Side, window.Rows.Length);
        Assert.All(window.Rows, static row => Assert.Equal(Side, row.Length));
        Assert.Equal('P', window.Rows[Half][Half]);

        var comparison = Compare(window, Sample, letters);

        Assert.True(window.Compared == comparison.Compared, string.Create(CultureInfo.InvariantCulture,
            $"{window.Name}: {comparison.Compared} cells compared, {window.Compared} expected"));
        if (window.Expected is { } expected)
        {
            Assert.Equal(expected, Assert.Single(comparison.Differences));
        }
        else
        {
            Assert.Empty(comparison.Differences);
        }
    }

    /// <summary>The game's window rule: the cell window column c and row r sample at a player's cell and facing.</summary>
    private static (int X, int Y) Sample(char facing, int x, int y, int c, int r)
    {
        return facing switch
        {
            'N' => (x + c - Half, y + r - Half),
            'S' => (x - (c - Half), y - (r - Half)),
            'E' => (x - (r - Half), y + (c - Half)),
            'W' => (x + (r - Half), y - (c - Half)),
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "Not a facing.")
        };
    }

    /// <summary>The control's wrong rule: the window mirrored left to right (north and west, the facings captured).</summary>
    private static (int X, int Y) Mirrored(char facing, int x, int y, int c, int r)
    {
        return facing switch
        {
            'N' => (x - (c - Half), y + (r - Half)),
            'W' => (x + (r - Half), y + (c - Half)),
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "No mirrored rule for this facing.")
        };
    }

    /// <summary>
    ///     Compares a window with a map's letters (index <c>y * 35 + x</c>) through a sampling rule: every window cell
    ///     but the center whose sampled cell lies inside the map.
    /// </summary>
    private static Comparison Compare(Window window, Func<char, int, int, int, int, (int X, int Y)> sample,
        char[] letters)
    {
        var differences = new List<Difference>();
        var compared = 0;
        for (var r = 0; r < Side; r++)
        {
            for (var c = 0; c < Side; c++)
            {
                if (c == Half && r == Half)
                {
                    continue;
                }

                var (x, y) = sample(window.Facing, window.X, window.Y, c, r);
                if (x is < 0 or >= MapSize || y is < 0 or >= MapSize)
                {
                    continue;
                }

                compared++;
                var observed = window.Rows[r][c];
                var shown = letters[y * MapSize + x];
                if (observed != shown)
                {
                    differences.Add(new Difference(c, r, x, y, observed, shown));
                }
            }
        }

        return new Comparison(compared, differences);
    }

    /// <summary>
    ///     The layer's shipped picture of map 2: raster 1 of the layer's 37 (every retail map is generated), on map 2's
    ///     footprint, 35 x 35, opaque.
    /// </summary>
    private static MapRaster ShippedRaster(TravelsWorldMapResult result)
    {
        var layer = result.Document.Layers.Single(static candidate => candidate.Id == GameMapLayer);
        Assert.Equal(37, layer.Rasters.Count);
        var raster = layer.Rasters[1];
        var placed = result.Layout.Map(MapId);
        Assert.NotNull(placed);
        Assert.Equal(TravelsWorldFrame.Footprint(placed), raster.Bounds);
        Assert.Equal((MapSize, MapSize), (raster.Image.Width, raster.Image.Height));
        Assert.Equal(MapRasterAlpha.Opaque, raster.Alpha);
        return raster;
    }

    /// <summary>A raster's letters, cell (x, y) at index <c>y * 35 + x</c> from byte <c>(y * 35 + x) * 4</c>.</summary>
    private static char[] Letters(MapRaster raster)
    {
        var pixels = raster.Image.Pixels.Span;
        var letters = new char[MapSize * MapSize];
        for (var y = 0; y < MapSize; y++)
        {
            for (var x = 0; x < MapSize; x++)
            {
                var at = (y * MapSize + x) * 4;
                letters[y * MapSize + x] = Letter(pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
            }
        }

        return letters;
    }

    /// <summary>
    ///     The decoder's letter of a color: # black, . white, B blue, M red, 8 the special cell's (204, 0, 255), which
    ///     the decoder's expected blocks write for that cell. No compared window reaches a special cell (Stormhold map
    ///     2's (4, 21) lies outside its window, Dawnstar map 2's (17, 24) holds the chest), but a wrong merge makes one,
    ///     and it must compare as a letter. Any other color fails the test.
    /// </summary>
    private static char Letter(byte red, byte green, byte blue, byte alpha)
    {
        return (red, green, blue, alpha) switch
        {
            (0, 0, 0, 255) => '#',
            (255, 255, 255, 255) => '.',
            (0, 0, 255, 255) => 'B',
            (255, 0, 0, 255) => 'M',
            (204, 0, 255, 255) => '8',
            _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"({red}, {green}, {blue}, {alpha}) is none of the in-game map's colors."))
        };
    }

    /// <summary>The same letters read transposed: the letter of cell (y, x) taken for cell (x, y).</summary>
    private static char[] Transposed(char[] letters)
    {
        var transposed = new char[letters.Length];
        for (var y = 0; y < MapSize; y++)
        {
            for (var x = 0; x < MapSize; x++)
            {
                transposed[y * MapSize + x] = letters[x * MapSize + y];
            }
        }

        return transposed;
    }

    /// <summary>
    ///     The letters of map values in the engine's order (byte <c>35 * x + y</c>), drawn by the games' shared draw
    ///     (<see cref="TravelsGameMap.Color" />).
    /// </summary>
    private static char[] LettersOf(byte[] values)
    {
        var letters = new char[MapSize * MapSize];
        for (var y = 0; y < MapSize; y++)
        {
            for (var x = 0; x < MapSize; x++)
            {
                var (red, green, blue) = TravelsGameMap.Color(values[MapSize * x + y]);
                letters[y * MapSize + x] = Letter(red, green, blue, 255);
            }
        }

        return letters;
    }

    /// <summary>
    ///     The control's wrong Dawnstar merge, test-local: rock first, then bit 8 BEFORE any of 4, 16 or 32, over the
    ///     object grid.
    /// </summary>
    private static byte[] EightBeforeFour(TravelsInteriorGrid grid)
    {
        var cells = grid.Cells;
        var values = new byte[cells.Length];
        for (var at = 0; at < cells.Length; at++)
        {
            values[at] = EightBeforeFourValue(cells[at]);
        }

        return values;
    }

    /// <summary>One stored cell under the control's wrong merge: rock, then 8, then any of 4, 16 or 32, else empty.</summary>
    private static byte EightBeforeFourValue(byte stored)
    {
        if ((stored & 1) != 0)
        {
            return 1;
        }

        if ((stored & 8) != 0)
        {
            return 8;
        }

        return (stored & (4 | 16 | 32)) != 0 ? (byte)4 : (byte)0;
    }

    /// <summary>
    ///     The control's wrong rule, test-local: the layer's Dawnstar values with 2 added wherever the object grid has
    ///     bit 2 on a cell that is not rock, as if every monster had been seen.
    /// </summary>
    private static byte[] MonstersMarked(byte[] values, TravelsInteriorGrid grid)
    {
        var cells = grid.Cells;
        for (var at = 0; at < cells.Length; at++)
        {
            if ((cells[at] & 2) != 0 && (cells[at] & 1) == 0)
            {
                values[at] |= 2;
            }
        }

        return values;
    }

    /// <summary>The retail layout document, loaded as Explore loads it; skips without the gate or the JAR.</summary>
    private static async Task<TravelsWorldMapResult> LoadAsync(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = dawnstar ? RealAssetPaths.Travels.DawnstarJar() : RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        var token = TestContext.Current.CancellationToken;
        await using var source = dawnstar
            ? TravelsWorldDocumentSource.OpenDawnstar(jar, 0)
            : TravelsWorldDocumentSource.OpenStormhold(jar, 0);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(Layout, out var layout));
        var result = await source.Source.LoadMapAsync(layout, token);
        Assert.NotNull(result);
        return result;
    }

    /// <summary>One captured window: its frame, the player's cell and facing, its letters and what it must give.</summary>
    /// <param name="Name">The launch and frame.</param>
    /// <param name="X">The player's column.</param>
    /// <param name="Y">The player's row.</param>
    /// <param name="Facing">N, S, E or W.</param>
    /// <param name="Compared">The cells compared: the decoder's count less the center (derived).</param>
    /// <param name="Rows">The observed letters, row r = 0 to 16, character c = 0 to 16.</param>
    /// <param name="Expected">The one difference the window must show, or null for none.</param>
    private sealed record Window(string Name, int X, int Y, char Facing, int Compared, string[] Rows,
        Difference? Expected);

    /// <summary>A window cell where the observed letter and the shown one differ.</summary>
    /// <param name="C">The window column.</param>
    /// <param name="R">The window row.</param>
    /// <param name="X">The map column sampled.</param>
    /// <param name="Y">The map row sampled.</param>
    /// <param name="Observed">The running game's letter.</param>
    /// <param name="Shown">The letter compared with it.</param>
    private sealed record Difference(int C, int R, int X, int Y, char Observed, char Shown);

    /// <summary>A window's comparison: the cells compared and the differences.</summary>
    /// <param name="Compared">The cells compared.</param>
    /// <param name="Differences">The differences, in row then column order.</param>
    private sealed record Comparison(int Compared, IReadOnlyList<Difference> Differences);
}
