using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the flattened side wall (<see cref="TravelsSceneSideWall" />) on the
///     retail wall sheets: Stormhold's <c>newwallsnok.png</c> and Dawnstar's <c>wallsr.png</c> (town brick) are
///     flattened; Dawnstar's <c>wallsi.png</c> (ice) is refused by the guard. Every root that is staged (both Stormhold
///     JARs and the unpacked tree, the Dawnstar JAR and its unpacked tree) is read through
///     <see cref="TravelsPictureStore" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Every pin is Measured by the reference script of the design's rules
///         (TestOutput/mobile-20261111/TRAVELS-3D/walltex/measure/travels_walltex_sr.py, revision 2) in its output
///         TestOutput/mobile-20261111/TRAVELS-3D/walltex/sr-003/sr2.txt, the line given beside each pin; none is this
///         code's output. That script decodes the sheets with Pillow, this code through the product's PNG decoder; the
///         two may differ only in the color under alpha 0, which no step reads (the fill). The digests are SHA-256 of
///         the tile's RGBA bytes, row-major, as the script hashes them; the script's float margins (lines 191 to 211)
///         are all above 1e-6, so they are pinnable (RULINGS.md section 5).
///     </para>
///     <para>
///         <b>Tolerances.</b> A value the script prints to k decimals is asserted within 0.6 of its last digit: the
///         printed value is the double rounded to k decimals.
///     </para>
///     <para>
///         <b>Output.</b> Each test writes the numbers of each root in the script's own form (<c>label: key = value</c>)
///         before it asserts, so a first run that differs can be read line against line with sr2.txt.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsSceneSideWallRetailTests
{
    private const double Six = 6e-7;
    private const double Seven = 6e-8;
    private const double Nine = 6e-10;
    private const double Four = 6e-5;

    // walltex/sr-003/sr2.txt lines 1 to 51 (stormhold-brick).
    private static readonly BrickPins StormholdPins = new()
    {
        Label = "stormhold-brick",
        Sheet = "newwallsnok.png",
        First = 72, // line 1
        Last = 143, // line 1
        NearColumn = 143, // line 1
        FreeColumns = 65, // line 1
        EdgeX = 59.805002, // line 2
        EdgeY = 36.569808, // line 2
        PointX = 58, // line 3
        PointY = 41, // line 3
        Score = 0.0223801, // line 4
        EdgeScore = 0.0073581, // line 5
        Leaders = [(58, 41, 0.0223801), (59, 41, 0.0220381), (60, 41, 0.0215747), (57, 41, 0.0214234),
            (58, 42, 0.0212823)], // line 7
        FilledEntries = 5, // lines 9 and 10
        Target = 135.788682, // line 11
        DNear = 86, // line 12
        DFar = 14, // line 13
        Step = 0.011627907, // line 14
        J = 156, // line 15
        Lags = [(1, 0.097872), (19, -0.003574), (45, 0.003337), (46, 0.003784), (47, 0.003333)], // line 16
        PeriodLag = 46, // line 19
        PeriodLog = 0.534884, // line 23
        Share = 0.783804, // line 25
        DEnd = 50.373416, // line 27
        CutFirst = 108, // line 28
        CutLast = 143, // line 28
        S0 = -0.467836257, // line 29
        S1 = 1.578947368, // line 30
        Height = 175, // line 32
        Width = 46, // line 33
        FitA = 5.041785, // line 36
        FitB = -0.011409, // line 36
        Colors = 12, // line 37
        Levels = 21, // line 38
        GainMin = 0.877494, // line 39
        GainMax = 1.466238, // line 40
        ColorsAfter = 200, // line 45
        P = 1.0036, // line 48
        PRaw = 0.8958, // line 49
        RawSha256 = "9b4666659281b85a835a713010e3f34b87306c2d11537fadb4f3e5665b12b856", // line 50
        TileSha256 = "b4892ee715d7a50fe4780d0748611ec4902450f51eb6b947c004d57d4a73eee3" // line 51
    };

    // walltex/sr-003/sr2.txt lines 52 to 101 (dawnstar-town-brick).
    private static readonly BrickPins TownPins = new()
    {
        Label = "dawnstar-town-brick",
        Sheet = "wallsr.png",
        First = 90, // line 52
        Last = 161, // line 52
        NearColumn = 161, // line 52
        FreeColumns = 68, // line 52
        EdgeX = 81.441390, // line 53
        EdgeY = 36.469620, // line 53
        PointX = 80, // line 54
        PointY = 41, // line 54
        Score = 0.0214163, // line 55
        EdgeScore = 0.0038272, // line 56
        Leaders = [(80, 41, 0.0214163), (81, 41, 0.0210284), (81, 42, 0.0204323), (82, 42, 0.0200912),
            (76, 42, 0.0198547)], // line 58
        FilledEntries = 0, // lines 59 and 60
        Target = 110.071587, // line 61
        DNear = 82, // line 62
        DFar = 10, // line 63
        Step = 0.012195122, // line 64
        J = 172, // line 65
        Lags = [(1, 0.104657), (18, -0.002758), (43, 0.000853), (44, 0.000938), (45, 0.000477),
            (52, 0.003249)], // line 66
        PeriodLag = 44, // line 69
        PeriodLog = 0.536585, // line 73
        Share = 0.695470, // line 75
        DEnd = 47.948805, // line 77
        CutFirst = 127, // line 78
        CutLast = 161, // line 78
        S0 = -0.503067485, // line 79
        S1 = 1.611650485, // line 80
        Height = 172, // line 82
        Width = 44, // line 83
        FitA = 4.935869, // line 86
        FitB = -0.010498, // line 86
        Colors = 14, // line 87
        Levels = 18, // line 88
        GainMin = 0.790778, // line 89
        GainMax = 1.241961, // line 90
        ColorsAfter = 209, // line 95
        P = 1.0045, // line 98
        PRaw = 1.0221, // line 99
        RawSha256 = "73bcb5ff4626537fe3b292209d6ec6bb189e18a381bda2efd17695a9bfaa4ce0", // line 100
        TileSha256 = "cd02e804e66c3073bb1c77fe6b64532af10ad257bf81f2750da014d0a4ae4bc1" // line 101
    };

    // walltex/sr-003/sr2.txt line 108 (dawnstar-ice top-scores).
    private static readonly (int X, int Y, double Score)[] IceLeaders =
        [(65, 45, 0.0038810), (66, 44, 0.0038080), (63, 46, 0.0037945), (64, 45, 0.0037710), (62, 46, 0.0037565)];

    /// <summary>
    ///     Stormhold's <c>newwallsnok.png</c>, columns 72 to 143: its point moved with the fill to (58, 41) (sr2.txt
    ///     line 8), its period is 46 samples, its cut 108 to 143 and its tile 46 x 175; every pin of
    ///     <see cref="StormholdPins" /> and both digests.
    /// </summary>
    [Fact]
    public void Stormhold_FlattensItsSideWall()
    {
        foreach (var root in Roots(dawnstar: false))
        {
            var pictures = TravelsPictureStore.Read(TravelsViewGame.Stormhold, root);
            AssertBrick(StormholdPins, pictures, TravelsViewGame.Stormhold, root);
        }
    }

    /// <summary>
    ///     Dawnstar's town brick <c>wallsr.png</c>, columns 90 to 161: the point (80, 41), the period 44 (the first rule;
    ///     the lobe's maximum 52 is sr2.txt line 70 and its wrap mismatch 3.599 against 2.175, lines 187 and 188), the
    ///     cut 127 to 161, the tile 44 x 172; every pin of <see cref="TownPins" /> and both digests.
    /// </summary>
    [Fact]
    public void DawnstarTown_FlattensItsSideWall()
    {
        foreach (var root in Roots(dawnstar: true))
        {
            var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, root);
            AssertBrick(TownPins, pictures, TravelsViewGame.Dawnstar, root);
        }
    }

    /// <summary>
    ///     Dawnstar's ice <c>wallsi.png</c>, columns 90 to 161: the point (65, 45) scores 0.0038810 (line 105), a sixth
    ///     of the brick sheets', and the period step still finds 12 (line 119): it does not refuse courseless art. The
    ///     guard does: the whole wall's share is 0.389006 (line 125), under one half, and the tile is refused with that
    ///     share in its message.
    /// </summary>
    [Fact]
    public void DawnstarIce_IsRefusedByTheGuard()
    {
        foreach (var root in Roots(dawnstar: true))
        {
            var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, root);
            var sheet = pictures["wallsi.png"];
            var runs = TravelsSceneSideWall.Runs(sheet, 90, 161);
            var edges = TravelsSceneSideWall.EdgePoint(runs);
            var search = TravelsSceneSideWall.FindPoint(runs);
            var edgeScore = TravelsSceneSideWall.Score(runs, edges.X, edges.Y);
            var period = TravelsSceneSideWall.Autocorrelation(runs, search.Point);
            var lag = TravelsSceneSideWall.PeriodLag(period.A.AsSpan());
            var share = TravelsSceneSideWall.WholeWallShare(runs, search.Point);
            var target = TravelsSceneShade.PieceBrightness(sheet, TravelsViewGame.Dawnstar,
                TravelsSceneArt.ReferencePiece);
            var error = Record.Exception(() =>
                TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Dawnstar, "wallsi.png"));
            Write(root, "dawnstar-ice", "sheet", string.Create(CultureInfo.InvariantCulture,
                $"near end column {runs.NearColumn}, free columns {edges.FreeColumns}"));
            Write(root, "dawnstar-ice", "edge-point", string.Create(CultureInfo.InvariantCulture,
                $"{edges.X:F6} {edges.Y:F6}"));
            Write(root, "dawnstar-ice", "point", string.Create(CultureInfo.InvariantCulture,
                $"{search.Point.X} {search.Point.Y}"));
            Write(root, "dawnstar-ice", "score", search.Score.ToString("F7", CultureInfo.InvariantCulture));
            Write(root, "dawnstar-ice", "edge-score", Text(edgeScore, "F7"));
            Write(root, "dawnstar-ice", "top-scores", LeaderText(search));
            Write(root, "dawnstar-ice", "B1", target.ToString("F6", CultureInfo.InvariantCulture));
            Write(root, "dawnstar-ice", "dNear dFar J", string.Create(CultureInfo.InvariantCulture,
                $"{period.DNear} {period.DFar} {period.J}"));
            Write(root, "dawnstar-ice", "Lstar-R-first", Text(lag));
            Write(root, "dawnstar-ice", "share-whole-wall", Text(share, "F6"));
            Write(root, "dawnstar-ice", "tile", error?.Message ?? "made, not refused");

            Assert.Equal(161, runs.NearColumn); // line 102
            Assert.Equal(65, edges.FreeColumns); // line 102
            Assert.Equal(0, runs.FilledEntries); // lines 109 and 110
            Assert.Equal(80.695778, edges.X, Six); // line 103
            Assert.Equal(36.009680, edges.Y, Six); // line 103
            Assert.Equal(new TravelsSceneSideWallPoint(65, 45), search.Point); // line 104
            Assert.Equal(0.0038810, search.Score, Seven); // line 105
            Assert.Equal(0.0012457, Value(edgeScore, "the edges' point's score"), Seven); // line 106
            Assert.Equal((1770, 35), (search.Tried, search.Refined)); // line 107
            AssertLeaders(IceLeaders, search, root);
            Assert.Equal(126.907029, target, Six); // line 111
            Assert.Equal((97, 25, 131), (period.DNear, period.DFar, period.J)); // lines 112, 113, 115
            Assert.Equal(12, lag); // line 119
            Assert.Equal(0.389006, Value(share, "the whole wall's share"), Six); // line 125
            var refusal = Assert.IsType<InvalidDataException>(error);
            Assert.Equal("wallsi.png: the side wall (columns 90 to 161) seen from its point (65, 45) covers 0.389006 " +
                         "of the span of its fitted edges, under one half, so its art is not flattened.",
                refusal.Message);
        }
    }

    private static void AssertBrick(BrickPins pins, TravelsViewPictures pictures, TravelsViewGame game, string root)
    {
        var sheet = pictures[pins.Sheet];
        var runs = TravelsSceneSideWall.Runs(sheet, pins.First, pins.Last);
        var edges = TravelsSceneSideWall.EdgePoint(runs);
        var search = TravelsSceneSideWall.FindPoint(runs);
        var edgeScore = TravelsSceneSideWall.Score(runs, edges.X, edges.Y);
        var period = TravelsSceneSideWall.Autocorrelation(runs, search.Point);
        var label = pins.Label;

        // The numbers before the tile, written first so that a refusal of the tile still leaves them in the output.
        Write(root, label, "sheet", string.Create(CultureInfo.InvariantCulture,
            $"side columns {runs.First}..{runs.Last}, near end column {runs.NearColumn}, free columns " +
            $"{edges.FreeColumns}"));
        Write(root, label, "edge-point", string.Create(CultureInfo.InvariantCulture, $"{edges.X:F6} {edges.Y:F6}"));
        Write(root, label, "point", string.Create(CultureInfo.InvariantCulture,
            $"{search.Point.X} {search.Point.Y}"));
        Write(root, label, "score", search.Score.ToString("F7", CultureInfo.InvariantCulture));
        Write(root, label, "edge-score", Text(edgeScore, "F7"));
        Write(root, label, "points-tried", string.Create(CultureInfo.InvariantCulture,
            $"{search.Tried} coarse, {search.Refined} refined"));
        Write(root, label, "top-scores", LeaderText(search));
        Write(root, label, "filled-reads-in-search", runs.FilledEntries.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "dNear dFar D J", string.Create(CultureInfo.InvariantCulture,
            $"{period.DNear} {period.DFar} {period.Step:F9} {period.J}"));
        Write(root, label, "A (pinned lags)", LagText(pins, period));
        Write(root, label, "Lstar-R-first", Text(TravelsSceneSideWall.PeriodLag(period.A.AsSpan())));

        // The reference script measured one brick period; the scene's tile (TilePeriods) spans that many times the
        // period's log length from the same point and near end.
        var tile = TravelsSceneSideWall.Tile(pictures, game, pins.Sheet, periods: 1);
        var scene = TravelsSceneSideWall.Tile(pictures, game, pins.Sheet);
        Assert.Equal(TravelsSceneSideWall.TilePeriods * tile.PeriodLog, scene.PeriodLog, 1e-12);
        Assert.Equal((tile.PointX, tile.PointY, tile.DNear, tile.CutLast),
            (scene.PointX, scene.PointY, scene.DNear, scene.CutLast));
        Assert.True(scene.CutFirst < tile.CutFirst, $"{label}: the scene's cut starts at {scene.CutFirst}.");
        // Its rows are the near period's (the reference's slopes and height), so the near wall the original screen
        // draws stays inside the tile; the slopes of the whole longer cut would be narrower (2026-11-20).
        Assert.Equal((tile.S0, tile.S1, tile.Height), (scene.S0, scene.S1, scene.Height));
        Assert.True(scene.Clamps <= tile.Clamps * TravelsSceneSideWall.TilePeriods,
            $"{label}: the scene's tile clamps {scene.Clamps} texels, the reference {tile.Clamps}.");
        var rawSha256 = Convert.ToHexStringLower(SHA256.HashData(tile.RawRgba));
        var tileSha256 = Convert.ToHexStringLower(SHA256.HashData(tile.Rgba));
        var colorsAfter = DistinctColors(tile.Rgba);
        var p = TravelsSceneShade.Brightness(tile.Rgba, "the evened tile") / tile.Target;
        var pRaw = TravelsSceneShade.Brightness(tile.RawRgba, "the tile as cut") / tile.Target;
        Write(root, label, "B1", tile.Target.ToString("F6", CultureInfo.InvariantCulture));
        Write(root, label, "PeriodLog", tile.PeriodLog.ToString("F6", CultureInfo.InvariantCulture));
        Write(root, label, "share-whole-wall", tile.WholeWallShare.ToString("F6", CultureInfo.InvariantCulture));
        Write(root, label, "dEnd", tile.DEnd.ToString("F6", CultureInfo.InvariantCulture));
        Write(root, label, "cut", string.Create(CultureInfo.InvariantCulture, $"{tile.CutFirst} {tile.CutLast}"));
        Write(root, label, "s0", tile.S0.ToString("F9", CultureInfo.InvariantCulture));
        Write(root, label, "s1", tile.S1.ToString("F9", CultureInfo.InvariantCulture));
        Write(root, label, "H", tile.Height.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "W", tile.Width.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "flatten-clamps", tile.Clamps.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "flatten-see-through-fills", tile.Fills.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "trend", string.Create(CultureInfo.InvariantCulture,
            $"{tile.FitA:F6} {tile.FitB:F6} (ln column luma = a + b ox)"));
        Write(root, label, "C", tile.Colors.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "n", tile.GainLevels.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "gmin", tile.GainMin.ToString("F6", CultureInfo.InvariantCulture));
        Write(root, label, "gmax", tile.GainMax.ToString("F6", CultureInfo.InvariantCulture));
        Write(root, label, "colors-after", colorsAfter.ToString(CultureInfo.InvariantCulture));
        Write(root, label, "P", p.ToString("F4", CultureInfo.InvariantCulture));
        Write(root, label, "P-raw", pRaw.ToString("F4", CultureInfo.InvariantCulture));
        Write(root, label, "sha256-raw", rawSha256);
        Write(root, label, "sha256-tile", tileSha256);

        Assert.Equal(pins.Sheet, tile.Picture);
        Assert.Equal((pins.First, pins.Last, pins.NearColumn), (tile.First, tile.Last, tile.NearColumn));
        Assert.Equal(pins.FreeColumns, edges.FreeColumns);
        Assert.Equal(pins.EdgeX, tile.EdgeX, Six);
        Assert.Equal(pins.EdgeY, tile.EdgeY, Six);
        Assert.Equal((pins.PointX, pins.PointY), (tile.PointX, tile.PointY));
        Assert.Equal(pins.Score, tile.Score, Seven);
        Assert.Equal(pins.EdgeScore, Value(edgeScore, "the edges' point's score"), Seven);
        Assert.Equal((1770, 35), (search.Tried, search.Refined));
        AssertLeaders(pins.Leaders, search, root);
        Assert.Equal(pins.FilledEntries, runs.FilledEntries);
        Assert.Equal(pins.Target, tile.Target, Six);
        Assert.Equal((pins.DNear, pins.DFar, pins.J), (tile.DNear, tile.DFar, tile.J));
        Assert.Equal(pins.Step, period.Step, Nine);
        foreach (var (lag, value) in pins.Lags)
        {
            Assert.Equal(value, period.A[lag - 1], Six);
        }

        Assert.Equal(pins.PeriodLag, tile.PeriodLag);
        Assert.Equal(pins.PeriodLog, tile.PeriodLog, Six);
        Assert.Equal(pins.Share, tile.WholeWallShare, Six);
        Assert.Equal(pins.DEnd, tile.DEnd, Six);
        Assert.Equal((pins.CutFirst, pins.CutLast), (tile.CutFirst, tile.CutLast));
        Assert.Equal(pins.S0, tile.S0, Nine);
        Assert.Equal(pins.S1, tile.S1, Nine);
        Assert.Equal((pins.Width, pins.Height), (tile.Width, tile.Height));
        Assert.Equal((0, 0), (tile.Clamps, tile.Fills)); // lines 34 and 35, 84 and 85
        Assert.Equal(pins.FitA, tile.FitA, Six);
        Assert.Equal(pins.FitB, tile.FitB, Six);
        Assert.Equal((pins.Colors, pins.Levels), (tile.Colors, tile.GainLevels));
        Assert.Equal(pins.GainMin, tile.GainMin, Six);
        Assert.Equal(pins.GainMax, tile.GainMax, Six);
        Assert.Equal(pins.ColorsAfter, colorsAfter);
        Assert.Equal(pins.P, p, Four);
        Assert.Equal(pins.PRaw, pRaw, Four);
        Assert.True(string.Equals(pins.RawSha256, rawSha256, StringComparison.Ordinal),
            $"{root}: {label} raw tile digest {rawSha256}");
        Assert.True(string.Equals(pins.TileSha256, tileSha256, StringComparison.Ordinal),
            $"{root}: {label} evened tile digest {tileSha256}");
    }

    private static void AssertLeaders((int X, int Y, double Score)[] expected, TravelsSceneSideWallSearch search,
        string root)
    {
        Assert.Equal(expected.Length, search.Leaders.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            var (x, y, score) = expected[index];
            var leader = search.Leaders[index];
            Assert.True((x, y) == (leader.X, leader.Y),
                $"{root}: leader {index} is ({leader.X}, {leader.Y}), not ({x}, {y}).");
            Assert.Equal(score, leader.Score, Seven);
        }
    }

    private static string LeaderText(TravelsSceneSideWallSearch search)
    {
        var parts = new string[search.Leaders.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var leader = search.Leaders[index];
            parts[index] = string.Create(CultureInfo.InvariantCulture, $"{leader.X} {leader.Y}:{leader.Score:F7}");
        }

        return string.Join(", ", parts);
    }

    private static string LagText(BrickPins pins, TravelsSceneSideWallPeriod period)
    {
        var parts = new string[pins.Lags.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var lag = pins.Lags[index].Lag;
            parts[index] = string.Create(CultureInfo.InvariantCulture, $"{lag}:{period.A[lag - 1]:F6}");
        }

        return string.Join(", ", parts);
    }

    private static string Text(int? value)
    {
        if (value is not { } present)
        {
            return "none";
        }

        return present.ToString(CultureInfo.InvariantCulture);
    }

    private static string Text(double? value, string format)
    {
        if (value is not { } present)
        {
            return "none";
        }

        return present.ToString(format, CultureInfo.InvariantCulture);
    }

    private static double Value(double? value, string what)
    {
        Assert.True(value.HasValue, what + " has no value.");
        return value.GetValueOrDefault();
    }

    private static int DistinctColors(byte[] rgba)
    {
        var colors = new HashSet<uint>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            if (rgba[at + 3] != 0)
            {
                colors.Add(((uint)rgba[at] << 24) | ((uint)rgba[at + 1] << 16) | ((uint)rgba[at + 2] << 8) |
                           rgba[at + 3]);
            }
        }

        return colors.Count;
    }

    private static void Write(string root, string label, string key, string value)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(Path.GetFileName(root) + " | " + label + ": " + key + " = " +
                                                        value);
    }

    /// <summary>The game's staged roots (JARs, then the unpacked tree); skips when none is staged.</summary>
    private static List<string> Roots(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        if (dawnstar)
        {
            var dawnstarRoots = new[]
            {
                RealAssetPaths.Travels.DawnstarJar(),
                RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                    "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))
            }.OfType<string>().ToList();
            Assert.SkipWhen(dawnstarRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
            return dawnstarRoots;
        }

        var stormholdRoots = new[]
        {
            RealAssetPaths.Travels.StormholdJar(),
            RealAssetPaths.Travels.StormholdAlternateJar(),
            RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))
        }.OfType<string>().ToList();
        Assert.SkipWhen(stormholdRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        return stormholdRoots;
    }

    /// <summary>The pins of one brick sheet, each from a line of walltex/sr-003/sr2.txt.</summary>
    private sealed record BrickPins
    {
        public required string Label { get; init; }

        public required string Sheet { get; init; }

        public required int First { get; init; }

        public required int Last { get; init; }

        public required int NearColumn { get; init; }

        public required int FreeColumns { get; init; }

        public required double EdgeX { get; init; }

        public required double EdgeY { get; init; }

        public required int PointX { get; init; }

        public required int PointY { get; init; }

        public required double Score { get; init; }

        public required double EdgeScore { get; init; }

        public required (int X, int Y, double Score)[] Leaders { get; init; }

        public required int FilledEntries { get; init; }

        public required double Target { get; init; }

        public required int DNear { get; init; }

        public required int DFar { get; init; }

        public required double Step { get; init; }

        public required int J { get; init; }

        public required (int Lag, double Value)[] Lags { get; init; }

        public required int PeriodLag { get; init; }

        public required double PeriodLog { get; init; }

        public required double Share { get; init; }

        public required double DEnd { get; init; }

        public required int CutFirst { get; init; }

        public required int CutLast { get; init; }

        public required double S0 { get; init; }

        public required double S1 { get; init; }

        public required int Height { get; init; }

        public required int Width { get; init; }

        public required double FitA { get; init; }

        public required double FitB { get; init; }

        public required int Colors { get; init; }

        public required int Levels { get; init; }

        public required double GainMin { get; init; }

        public required double GainMax { get; init; }

        public required int ColorsAfter { get; init; }

        public required double P { get; init; }

        public required double PRaw { get; init; }

        public required string RawSha256 { get; init; }

        public required string TileSha256 { get; init; }
    }
}
