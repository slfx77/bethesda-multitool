using System.Globalization;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <c>classic map info</c> and <c>classic map export --world-entry
///     oblivion-mobile/level/STEM</c> on the three staged Oblivion mobile builds (English 2006-7-14, China 2007-9-20 and
///     China 2007-9-10), each as its JAR and as its unpacked folder. The expected sizes, screen origins and opaque pixel
///     counts were measured by an independent Python reading of the same files (2026-11-12); the English and China
///     2007-9-20 builds give identical rows.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileMapCommandRetailTests
{
    private const string EnglishBuild = "The Elder Scrolls Travels - Oblivion (2006-7-14, J2ME - Final)";

    /// <summary>
    ///     The pictures of every level of the English and China 2007-9-20 builds, one row a level:
    ///     <c>stem|picture X Y W H|...|composed X Y W H OPAQUE</c>, in the order the export writes them.
    /// </summary>
    private static readonly string[] EnglishLevels =
    [
        "l01_1|floor -944 16 1568 808|overlay -272 576 256 120|walls -944 0 1648 824|composed -944 16 1568 808 623120",
        "l01_r|walls -16 0 32 16",
        "l02_1|floor -304 8 688 472|overlay -96 152 374 106|walls -432 0 960 480|composed -304 8 688 472 168305",
        "l03_1|floor -736 0 1488 768|overlay 320 434 32 79|walls -848 0 1664 832|composed -736 0 1488 768 619478",
        "l04_1|floor -560 16 1184 616|overlay -320 112 800 360|walls -624 0 1264 632|composed -560 16 1184 616 392263",
        "l05_1|floor -443 -1 923 537|overlay -355 146 787 258|walls -560 0 1120 560|composed -443 -1 923 537 277320",
        "l06_1|floor -800 -8 1536 848|overlay -112 156 504 514|walls -848 0 1680 840|composed -800 -8 1536 848 677973",
        "l06_a|overlay -16 0 32 16|walls -16 0 32 16|composed -16 0 32 16 288",
        "l06_b|overlay -16 0 32 16|walls -16 0 32 16|composed -16 0 32 16 288",
        "l07_1|floor -315 44 817 596|overlay -200 109 604 405|walls -544 0 1312 656|composed -315 44 817 596 265455",
        "l08_1|floor -656 56 1392 680|overlay -448 56 1072 496|walls -800 0 1648 824|composed -656 56 1392 680 567332",
        "l09_1|floor -792 64 1712 808|overlay -304 202 648 342|walls -832 0 1744 872|composed -792 64 1712 808 705946",
        "l10_1|floor -384 24 896 536|overlay -336 24 806 450|walls -512 0 1184 592|composed -384 24 896 536 243039",
        "l11_1|floor -560 -48 1296 736|overlay 300 216 20 11|walls -640 0 1376 688|composed -560 -48 1296 736 501720",
        "l12_1|floor -832 0 1248 760|overlay -560 168 622 404|walls -832 0 1520 760|composed -832 0 1248 760 512337",
        "l13_clrl|floor -272 -32 496 320|overlay -256 16 392 215|walls -352 0 624 312|composed -272 -32 496 320 105471",
        "l14_1|floor -224 -48 448 272|overlay -192 0 328 120|walls -240 0 480 240|composed -224 -48 448 272 72094"
    ];

    /// <summary>The pictures of every level of the China 2007-9-10 build, in the grammar of <see cref="EnglishLevels" />.</summary>
    private static readonly string[] China0910Levels =
    [
        "end_1|floor -416 0 656 632|overlay -48 64 154 112|walls -528 0 1264 632|composed -416 0 656 632 141520",
        "l01_1|floor -944 16 1568 808|overlay -272 576 256 120|walls -944 0 1648 824|composed -944 16 1568 808 623120",
        "l01_r|overlay -16 0 32 16|walls -16 0 32 16|composed -16 0 32 16 288",
        "l02_1|floor -304 8 688 472|overlay -96 152 374 106|walls -432 0 960 480|composed -304 8 688 472 168388",
        "l03_1|floor -736 0 1488 768|overlay 320 434 32 79|walls -848 0 1664 832|composed -736 0 1488 768 619478",
        "l04_1|floor -560 16 1184 616|overlay -320 112 800 360|walls -624 0 1264 632|composed -560 16 1184 616 392205",
        "l05_1|floor -443 -1 917 537|overlay -355 146 778 258|walls -560 0 1120 560|composed -443 -1 917 537 274647",
        "l06_1|floor -800 -8 1536 848|overlay -112 156 504 514|walls -848 0 1680 840|composed -800 -8 1536 848 677973",
        "l06_a|overlay -16 0 32 16|walls -16 0 32 16|composed -16 0 32 16 286",
        "l06_b|overlay -16 0 32 16|walls -16 0 32 16|composed -16 0 32 16 288",
        "l07_1|floor -315 64 805 576|overlay -200 109 592 403|walls -544 0 1312 656|composed -315 64 805 576 259496",
        "l08_1|floor -656 56 1392 680|overlay -448 56 1072 496|walls -800 0 1648 824|composed -656 56 1392 680 567261",
        "l09_1|floor -792 64 1712 808|overlay -304 202 648 342|walls -832 0 1744 872|composed -792 64 1712 808 704989",
        "l10_1|floor -384 24 896 536|overlay -336 24 806 450|walls -512 0 1184 592|composed -384 24 896 536 243028",
        "l11_1|floor -560 -48 1296 736|overlay 298 215 20 11|walls -640 0 1376 688|composed -560 -48 1296 736 501740",
        "l12_1|floor -832 0 1248 760|overlay -560 168 622 404|walls -832 0 1520 760|composed -832 0 1248 760 512344",
        "l13_clrl|floor -272 -32 496 320|overlay -256 16 392 215|walls -352 0 624 312|composed -272 -32 496 320 105471",
        "l14_1|floor -224 -48 448 272|overlay -192 0 328 120|walls -240 0 480 240|composed -224 -48 448 272 72094"
    ];

    /// <summary>Three listing lines of the English and China 2007-9-20 builds.</summary>
    private static readonly string[] EnglishListing =
    [
        "oblivion-mobile/level/l01_1: 44 x 59 cells, tile layers 4, atlas l01_1.cml, placed tiles 2435, tile art yes",
        "oblivion-mobile/level/l01_r: 1 x 1 cells, tile layers 1, atlas none, placed tiles 1, tile art no",
        "oblivion-mobile/level/l12_1: 43 x 52 cells, tile layers 4, atlas l12_l12.cml, placed tiles 2367, tile art yes"
    ];

    /// <summary>Three listing lines of the China 2007-9-10 build.</summary>
    private static readonly string[] China0910Listing =
    [
        "oblivion-mobile/level/end_1: 46 x 33 cells, tile layers 4, atlas l13_clrl.cml, placed tiles 407, tile art yes",
        "oblivion-mobile/level/l01_r: 1 x 1 cells, tile layers 1, atlas l01_1.cml, placed tiles 1, tile art yes",
        "oblivion-mobile/level/l12_1: 43 x 52 cells, tile layers 4, atlas l12_l12.cml, placed tiles 2374, tile art yes"
    ];

    /// <summary>Every staged build, as its JAR and as its unpacked folder.</summary>
    public static TheoryData<string, bool> Builds() => new()
    {
        { "2006-7-14", false }, { "2006-7-14", true }, { "2007-9-20", false }, { "2007-9-20", true },
        { "2007-9-10", false }, { "2007-9-10", true }
    };

    /// <summary>
    ///     The exe lists each build's levels with exit 0, from the JAR and from the folder alike. Near miss: the JAR and its
    ///     folder listing differently (each build runs both).
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public async Task Info_ListsEachBuildsLevels(string build, bool folder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Install(build, folder);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(What(build, folder)));
        var china0910 = build == "2007-9-10";

        var result = await CliExeRunner.RunAsync(["classic", "map", "info", path!], TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.Contains(china0910
            ? ": Oblivion mobile install, 18 levels, 18 with tile art"
            : ": Oblivion mobile install, 17 levels, 16 with tile art", text, StringComparison.Ordinal);
        Assert.Equal(china0910 ? 18 : 17, Occurrences(text, "oblivion-mobile/level/"));
        foreach (var line in china0910 ? China0910Listing : EnglishListing)
        {
            Assert.Contains(line, text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     <c>-e STEM</c> prints the detail Explore &gt; Maps shows, as the world retail tests pin it. Neither level places a
    ///     palette-paired tile, so neither detail depends on how the 2007-9-10 pairs are drawn.
    /// </summary>
    [Theory]
    [InlineData("2006-7-14", "l01_1",
        "l01_1.jtm, 44 x 59 cells, 5 layers, atlas l01_1.cml, live object tiles 18, half-cell blockers 0, loaded by l01_1.scr l01_1b.scr l01_1c.scr, OMAP 0x4C0F598B")]
    [InlineData("2007-9-10", "end_1",
        "end_1.jtm, 46 x 33 cells, 5 layers, atlas l13_clrl.cml, live object tiles 3, half-cell blockers 0, loaded by end_16.scr, OMAP 0x4C1DD8C7")]
    public async Task Info_OneLevel_PrintsTheDetail(string build, string stem, string detail)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Install(build, false);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(build, false)));

        var result = await CliExeRunner.RunAsync(["classic", "map", "info", jar!, "-e", stem],
            TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.Contains(detail, Flat(result.StandardOutput), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every level of every build writes the measured pictures: names in order, sizes, screen origins, the composed
    ///     picture's opaque pixel count, and what a level without a floor or without art says. The opaque counts follow
    ///     the sheets' alpha alone (every sheet is a palette PNG with tRNS), so no pixel color is pinned. Near misses: the
    ///     overlay left out of the composed picture (l01_1 would count the floor's 622871 opaque pixels, not 623120); the
    ///     overlay written as the floor of a 1 x 1 room (l06_a would list a floor); an empty picture for l01_r of 2006-7-14.
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public void Export_EveryLevel_WritesTheMeasuredPictures(string build, bool folder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Install(build, folder);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(What(build, folder)));
        var output = Directory.CreateTempSubdirectory("bmt-oblivion-mobile-retail-").FullName;
        try
        {
            foreach (var row in build == "2007-9-10" ? China0910Levels : EnglishLevels)
            {
                var fields = row.Split('|');
                var stem = fields[0];
                var layers = OblivionMobileMapCommandSupport.Export(path!, "oblivion-mobile/level/" + stem, null, "textures",
                    null, output, TestContext.Current.CancellationToken);

                Assert.Equal(fields.Length - 1, layers.Count);
                for (var index = 1; index < fields.Length; index++)
                {
                    var parts = fields[index].Split(' ');
                    var picture = parts[0];
                    var x = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    var y = int.Parse(parts[2], CultureInfo.InvariantCulture);
                    var width = int.Parse(parts[3], CultureInfo.InvariantCulture);
                    var height = int.Parse(parts[4], CultureInfo.InvariantCulture);
                    var layer = layers[index - 1];
                    Assert.EndsWith("_" + picture + ".png", layer.Path, StringComparison.Ordinal);
                    Assert.Equal((width, height), (layer.Width, layer.Height));
                    Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"screen origin ({x}, {y})"), layer.Report,
                        StringComparison.Ordinal);
                    var image = PngImageDecoder.Decode(File.ReadAllBytes(layer.Path));
                    Assert.Equal((width, height), (image.Width, image.Height));
                    if (picture == "composed")
                    {
                        Assert.Equal(int.Parse(parts[5], CultureInfo.InvariantCulture), OpaquePixels(image.Pixels));
                    }
                }

                var walls = layers.Single(static written => written.Path.EndsWith("_walls.png", StringComparison.Ordinal));
                if (!row.Contains("|overlay ", StringComparison.Ordinal))
                {
                    Assert.Contains(
                        "no tile art: no script loads l01_r.jtm, so its atlas is unknown (a .jtm never names its atlas)",
                        walls.Report, StringComparison.Ordinal);
                }
                else if (!row.Contains("|floor ", StringComparison.Ordinal))
                {
                    Assert.Contains("no floor picture: the .jtm has no background tile layer", walls.Report,
                        StringComparison.Ordinal);
                }
            }
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    /// <summary>
    ///     l01_r through the exe: the 2006 orphan writes its passability alone and says why; the 2007-9-10 room, which its
    ///     scripts pair, writes overlay, walls and composed and says it has no floor. Near miss: an empty art picture
    ///     written for the level without an atlas.
    /// </summary>
    [Theory]
    [InlineData("2006-7-14", 1, "no tile art: no script loads l01_r.jtm")]
    [InlineData("2007-9-10", 3, "no floor picture: the .jtm has no background tile layer")]
    public async Task ThroughTheShippedExe_L01R_WritesWhatExists(string build, int files, string said)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Install(build, false);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(build, false)));
        var output = Directory.CreateTempSubdirectory("bmt-oblivion-mobile-retail-exe-").FullName;
        try
        {
            var result = await CliExeRunner.RunAsync(
                ["classic", "map", "export", jar!, "-o", output, "--world-entry", "oblivion-mobile/level/l01_r"],
                TestContext.Current.CancellationToken);

            Assert.True(result.ExitCode == 0, result.Describe());
            Assert.Equal(files, Directory.GetFiles(output, "*.png").Length);
            var text = Flat(result.StandardOutput);
            Assert.Contains(said, text, StringComparison.Ordinal);
            Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"Wrote {files} image(s)"), text,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    private static string? Install(string build, bool folder) => build switch
    {
        "2006-7-14" => folder
            ? RealAssetPaths.SampleDirectory(Path.Combine("Builds", EnglishBuild, "Unpacked"))
            : RealAssetPaths.Travels.OblivionMobileJar(),
        _ => folder ? RealAssetPaths.Travels.OblivionMobileChinaRoot(build) : RealAssetPaths.Travels.OblivionMobileChinaJar(build)
    };

    private static string What(string build, bool folder)
    {
        return "Oblivion mobile " + build + (folder ? " unpacked folder" : " JAR");
    }

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0;
             at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static int OpaquePixels(byte[] rgba)
    {
        var count = 0;
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] == 255)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
