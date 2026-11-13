using System.Globalization;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the China 2007-9-10 palette pairs of Oblivion mobile on the build's
///     <c>Unpacked</c> folder: each paired atlas entry recolors exactly the measured pixels of its sheet, the fourteen
///     paired entries are the only ones, and the five levels that place recolored wall tiles draw the game's colors.
/// </summary>
/// <remarks>
///     Every number is Measured by the design's independent Python mirror of the atlas reader, the image loader's rule
///     and the 2D compositor (<c>TestOutput/mobile-20261111/OBL-RECOLOR/design/measure/measure-out.txt</c>),
///     recomputed by the design review; the B3 rows at l01_1 (911, 145), l03_1 (578, 133) and l06_1 (526, 144) are
///     Measured by a point scan instead (<c>TestOutput/mobile-20261111/OBL-DRAWORDER/design/repin_scan-out.txt</c>):
///     one background texel covers each of them alone, so they do not depend on the order in which the background
///     layers are drawn. The English and China 2007-9-20 atlases carry no pair (Measured), so no
///     picture of theirs moves; their controls are the existing retail classes.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileChinaRecolorRetailTests
{
    private const string Build = "2007-9-10";

    /// <summary>
    ///     The paired entries (atlas, entry index in file order, sheet path, pairs, pixels of the sheet whose RGBA the
    ///     pairs change), plus the plain listing of <c>/common_walls.png</c> in <c>l03_l3.cml</c>.
    /// </summary>
    private static readonly (string Atlas, int Entry, string Path, int Pairs, int ChangedPixels)[] EntryRows =
    [
        ("l01_1.cml", 2, "/common_walls.png", 8, 3_885),
        ("l03_l3.cml", 4, "/common_walls.png", 8, 3_885),
        ("l03_l3.cml", 5, "/common_walls.png", 0, 0),
        ("l14_l14.cml", 2, "/common_walls.png", 8, 3_885),
        ("oh_dagon.cml", 0, "/c8.png", 4, 8_755),
        ("oh_dark_deadroth.cml", 0, "/c3.png", 3, 18_040),
        ("oh_dragon.cml", 0, "/c3.png", 2, 12_112),
        ("oh_emperor.cml", 0, "/c1.png", 1, 0),
        ("oh_empguard.cml", 0, "/c4.png", 4, 4_710),
        ("oh_goblin.cml", 0, "/c7.png", 3, 2_394),
        ("oh_jauffre.cml", 0, "/c1.png", 6, 7_301),
        ("oh_mankar.cml", 0, "/c5.png", 5, 2_966),
        ("oh_martyn.cml", 0, "/c1.png", 6, 7_301),
        ("oh_ogreking.cml", 0, "/c8.png", 4, 8_755),
        ("oh_troll.cml", 0, "/c8.png", 4, 8_755)
    ];

    /// <summary>
    ///     One probe per row: the level, its atlas (paired by the scripts), the layer (true for Overlay, the live
    ///     layer), the picture's screen origin and size, a canvas pixel and its expected opaque color. Without the
    ///     pairs every probed pixel shows its stored color, given in the comment above its row.
    /// </summary>
    private static readonly (string Level, string Atlas, bool Overlay, int ScreenX, int ScreenY, int Width, int Height,
        int X, int Y, byte R, byte G, byte B)[] Probes =
        [
            // Stored (32, 64, 96, 255); one covering background texel, so the row holds under either draw order.
            ("l01_1", "l01_1.cml", false, -944, 16, 1_568, 808, 911, 145, 19, 107, 92),
            // Stored (32, 32, 48, 255); the live layer places 8 paired tiles.
            ("l01_1", "l01_1.cml", true, -272, 576, 256, 120, 142, 0, 28, 43, 51),
            // Stored (160, 176, 192, 255); one covering background texel, so the row holds under either draw order.
            ("l03_1", "l03_l3.cml", false, -736, 0, 1_488, 768, 578, 133, 185, 176, 167),
            // A tile of the PLAIN listing (ids 125 to 127): stored colors; the path rule gives (44, 44, 35, 255).
            ("l03_1", "l03_l3.cml", false, -736, 0, 1_488, 768, 894, 32, 32, 32, 48),
            // Stored (32, 32, 48, 255).
            ("l04_1", "l01_1.cml", false, -560, 16, 1_184, 616, 670, 8, 28, 43, 51),
            // Stored (32, 32, 48, 255); one covering background texel, so the row holds under either draw order.
            ("l06_1", "l03_l3.cml", false, -800, -8, 1_536, 848, 526, 144, 44, 44, 35),
            // Stored (32, 32, 48, 255).
            ("l14_1", "l14_l14.cml", false, -224, -48, 448, 272, 222, 0, 44, 44, 35)
        ];

    public static TheoryData<string, int, string, int, int> PairedEntries()
    {
        var data = new TheoryData<string, int, string, int, int>();
        foreach (var (atlas, entry, path, pairs, changed) in EntryRows)
        {
            data.Add(atlas, entry, path, pairs, changed);
        }

        return data;
    }

    /// <summary>
    ///     B1. Each listed entry recolors its sheet: the entry is the measured one (path, 6 bytes per pair), the
    ///     recolored sheet keeps the size and every alpha, and the pixels whose RGBA differ from the stored decode are
    ///     the measured count (0 for <c>oh_emperor</c>, whose one pair matches no palette entry, and for the plain
    ///     listing). Near misses: pairs not applied gives 0 on 13 rows; a rule that rewrites alpha fails the alpha
    ///     check (the transparent entries, 0 and 2, are never finds).
    /// </summary>
    [Theory]
    [MemberData(nameof(PairedEntries))]
    public void China0910_Entry_RecolorsTheMeasuredPixels(
        string atlas, int entry, string path, int pairs, int changedPixels)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = Root();
        var sheet = OblivionMobileAtlas.Parse(File.ReadAllBytes(Path.Combine(root, atlas)), atlas).Sheets[entry];
        Assert.Equal(path, sheet.Path);
        Assert.Equal(OblivionMobileAtlas.PairLength * pairs, sheet.Pairs.Count);

        var file = File.ReadAllBytes(Path.Combine(root, OblivionMobileAtlasPairing.FileNameOf(sheet.Path)));
        var stored = PngImageDecoder.Decode(file);
        var recolored = PngImageDecoder.Decode(sheet.ApplyPalettePairs(file));

        Assert.Equal((stored.Width, stored.Height), (recolored.Width, recolored.Height));
        var before = stored.Pixels;
        var after = recolored.Pixels;
        var changed = 0;
        var alphaChanged = 0;
        for (var k = 0; k < before.Length; k += 4)
        {
            if (before[k + 3] != after[k + 3])
            {
                alphaChanged++;
            }

            if (!before.AsSpan(k, 4).SequenceEqual(after.AsSpan(k, 4)))
            {
                changed++;
            }
        }

        Assert.Equal(0, alphaChanged);
        Assert.Equal(changedPixels, changed);
    }

    /// <summary>
    ///     B2. Over the 31 atlases of the folder, the entries with pairs are exactly B1's fourteen rows with pairs, and
    ///     the pairs total 66. Near miss: a census by sheet path would also name <c>l03_l3.cml</c> entry 5.
    /// </summary>
    [Fact]
    public void China0910_TheFourteenPairedEntries_AreTheOnesListed()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = Root();
        var files = Directory.GetFiles(root, "*.cml");
        Assert.Equal(31, files.Length);

        var found = new List<string>();
        var total = 0;
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var atlas = OblivionMobileAtlas.Parse(File.ReadAllBytes(file), name);
            total += atlas.PairCount;
            for (var k = 0; k < atlas.Sheets.Count; k++)
            {
                if (atlas.Sheets[k].Pairs.Count > 0)
                {
                    found.Add(string.Create(CultureInfo.InvariantCulture, $"{name} {k}"));
                }
            }
        }

        var expected = EntryRows.Where(static row => row.Pairs > 0)
            .Select(static row => string.Create(CultureInfo.InvariantCulture, $"{row.Atlas} {row.Entry}"))
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(14, expected.Length);
        Assert.Equal(expected, found.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(66, total);
    }

    /// <summary>
    ///     B3. The five levels that place recolored wall tiles draw them in the game's colors: each probe's picture
    ///     lies at the measured screen origin with the measured size, and its pixel is the recolored wall color; on
    ///     l03_1 a tile of the plain listing keeps the stored color. Near misses: pairs not applied fails six rows; a
    ///     rule by sheet path fails the l03_1 (894, 32) row.
    /// </summary>
    [Fact]
    public void China0910_FiveLevels_DrawTheRecoloredWalls()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = Root();
        foreach (var (level, atlasName, overlay, screenX, screenY, width, height, x, y, r, g, b) in Probes)
        {
            var mapName = level + ".jtm";
            var map = OblivionMobileTileMap.Parse(File.ReadAllBytes(Path.Combine(root, mapName)), mapName);
            var atlas = OblivionMobileAtlas.Parse(File.ReadAllBytes(Path.Combine(root, atlasName)), atlasName);
            var source = OblivionMobileLevel2DSource.ForMap(map, atlas, sheetPath => LoadSheet(root, sheetPath));

            var placed = source.RenderPlaced(overlay ? Level2DLayer.Overlay : Level2DLayer.Floor);
            Assert.True(placed.HasValue, $"{level} draws no {(overlay ? "Overlay" : "Floor")} picture.");
            var picture = placed.Value;
            Assert.Equal((screenX, screenY, width, height),
                (picture.ScreenX, picture.ScreenY, picture.Render.Width, picture.Render.Height));
            var offset = (y * picture.Render.Width + x) * 4;
            var rgba = picture.Render.Rgba;
            Assert.Equal((r, g, b, (byte)255), (rgba[offset], rgba[offset + 1], rgba[offset + 2], rgba[offset + 3]));
        }
    }

    /// <summary>The build's <c>Unpacked</c> folder; skips when it is not staged.</summary>
    private static string Root()
    {
        var root = RealAssetPaths.Travels.OblivionMobileChinaRoot(Build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Oblivion mobile China 2007-9-10 folder"));
        return root;
    }

    /// <summary>A sheet's bytes from the folder by its file name, or null when the file is missing.</summary>
    private static byte[]? LoadSheet(string root, string sheetPath)
    {
        var file = Path.Combine(root, OblivionMobileAtlasPairing.FileNameOf(sheetPath));
        return File.Exists(file) ? File.ReadAllBytes(file) : null;
    }
}
