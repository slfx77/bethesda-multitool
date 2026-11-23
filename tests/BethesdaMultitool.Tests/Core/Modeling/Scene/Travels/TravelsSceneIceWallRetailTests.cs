using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the flattened ice wall (<see cref="TravelsSceneIceWall" />) on the
///     retail wall sheets: Dawnstar's ice <c>wallsi.png</c> is flattened by the ice rule; Stormhold's
///     <c>newwallsnok.png</c> and Dawnstar's town brick <c>wallsr.png</c> are refused by it as art that draws courses.
///     Every root that is staged (both Stormhold JARs and the unpacked tree, the Dawnstar JAR and its unpacked tree) is
///     read through <see cref="TravelsPictureStore" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Every pin is Measured by the reference script of the ice rule
///         (TestOutput/mobile-20261111/TRAVELS-3D/walltex/measure/travels_icewall_sr.py) in its output
///         TestOutput/mobile-20261111/TRAVELS-3D/walltex/ice-003/ice.txt, the line given beside each pin ("ICE n");
///         none is this code's output. The two digests were first computed by that script, from Pillow's decoding of
///         the sheet; this test is the first time the C# is compared with them. The script and this code may differ only
///         in the color under alpha 0, which no step reads (the fill), so the sheet's own digest is not pinned. The
///         script's float margins (ICE 37 to 42: the least 4.556e-03, at W) are all above 1e-6, so the digests are
///         pinnable (RULINGS.md section 8).
///     </para>
///     <para>
///         <b>Tolerances.</b> A value the script prints to 6 or 7 decimals is asserted within 0.6 of its last digit; a
///         distance or length printed to 9 decimals within 1e-6.
///     </para>
///     <para>
///         <b>Output.</b> Each test writes the numbers of each root in the script's own form (<c>label: key = value</c>)
///         before it asserts, so a first run that differs can be read line against line with ice.txt.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsSceneIceWallRetailTests
{
    private const string Label = "dawnstar-ice-flat";
    private const string IceSheet = "wallsi.png";
    private const double Six = 6e-7;
    private const double Seven = 6e-8;
    private const double Micro = 1e-6;

    // ICE 19: the sheet column each tile column reads, ox 0 (the near end) first.
    private static readonly int[] ColumnsRead =
    [
        161, 160, 159, 158, 157, 156, 155, 154, 153, 153, 152, 151, 150, 149, 148, 147, 147, 146, 145, 144, 143, 143,
        142, 141, 140, 140, 139, 138, 138, 137, 136, 136, 135, 134, 134, 133, 132, 132, 131, 130, 130, 129, 129, 128,
        127
    ];

    /// <summary>
    ///     Dawnstar's ice <c>wallsi.png</c>, columns 90 to 161: the edges meet at column 81.195778 (the fit's 80.695778
    ///     plus one half), the brick share 0.389006 sends it to the ice rule, the tile is 45 x 176 from columns 127 to
    ///     161 and its picture 90 x 176 with 50 colors; every pin of ICE 1 to 33 that the C# can show, and both digests.
    /// </summary>
    [Fact]
    public void DawnstarIce_IsFlattenedByItsEdges()
    {
        foreach (var root in Roots(dawnstar: true))
        {
            var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, root);
            var sheet = pictures[IceSheet];
            var runs = TravelsSceneSideWall.Runs(sheet, 90, 161);
            var edges = TravelsSceneSideWall.EdgePoint(runs);
            Write(root, "sheet", string.Create(CultureInfo.InvariantCulture,
                $"{sheet.Width} x {sheet.Height}, side columns {runs.First}..{runs.Last}, near end column " +
                $"{runs.NearColumn}, free columns {edges.FreeColumns}"));
            Write(root, "edge-index", string.Create(CultureInfo.InvariantCulture, $"{edges.X:F6} {edges.Y:F6}"));

            var tile = TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Dawnstar, IceSheet);
            var columns = new int[tile.TileWidth];
            for (var ox = 0; ox < columns.Length; ox++)
            {
                columns[ox] = TravelsSceneIceWall.Column(runs, tile.EdgeColumn, tile.DNear, tile.DEnd, tile.TileWidth,
                    ox);
            }

            var tileSha256 = Convert.ToHexStringLower(SHA256.HashData(tile.TileRgba));
            var pairSha256 = Convert.ToHexStringLower(SHA256.HashData(tile.Rgba));
            Write(root, "edge-column", string.Create(CultureInfo.InvariantCulture,
                $"{tile.EdgeColumn:F9}; ey {tile.EdgeRow:F9}"));
            Write(root, "brick-point", string.Create(CultureInfo.InvariantCulture,
                $"{tile.BrickPointX} {tile.BrickPointY}"));
            Write(root, "brick-score", tile.BrickScore.ToString("F7", CultureInfo.InvariantCulture));
            Write(root, "brick-share", tile.BrickShare.ToString("F6", CultureInfo.InvariantCulture));
            Write(root, "near-run", string.Create(CultureInfo.InvariantCulture,
                $"{runs.Top(tile.NearColumn)} {runs.Bottom(tile.NearColumn)}"));
            Write(root, "dNear", tile.DNear.ToString("F9", CultureInfo.InvariantCulture));
            Write(root, "dFar", tile.DFar.ToString("F9", CultureInfo.InvariantCulture));
            Write(root, "logLength", tile.LogLength.ToString("F9", CultureInfo.InvariantCulture));
            Write(root, "tileShare", tile.TileShare.ToString("F6", CultureInfo.InvariantCulture));
            Write(root, "tileLog", tile.TileLog.ToString("F9", CultureInfo.InvariantCulture));
            Write(root, "dEnd", tile.DEnd.ToString("F9", CultureInfo.InvariantCulture));
            Write(root, "H", tile.Height.ToString(CultureInfo.InvariantCulture));
            Write(root, "W", tile.TileWidth.ToString(CultureInfo.InvariantCulture));
            Write(root, "columns-read", string.Join(", ", columns));
            Write(root, "cut", string.Create(CultureInfo.InvariantCulture, $"{tile.CutFirst} {tile.CutLast}"));
            Write(root, "flatten-clamps", tile.Clamps.ToString(CultureInfo.InvariantCulture));
            Write(root, "flatten-fills", tile.Fills.ToString(CultureInfo.InvariantCulture));
            Write(root, "picture", string.Create(CultureInfo.InvariantCulture, $"{tile.Width} x {tile.Height}"));
            Write(root, "C-tile", string.Create(CultureInfo.InvariantCulture, $"{tile.Colors} (the pair)"));
            Write(root, "sha256-tile", tileSha256);
            Write(root, "sha256-pair", pairSha256);

            Assert.Equal((231, 176), (sheet.Width, sheet.Height)); // ICE 1
            Assert.Equal(IceSheet, tile.Picture);
            Assert.Equal((90, 161, 161), (tile.First, tile.Last, tile.NearColumn)); // ICE 1
            Assert.Equal(65, tile.FreeColumns); // ICE 1
            Assert.Equal(80.695778, edges.X, Six); // ICE 2
            Assert.Equal(36.009680, edges.Y, Six); // ICE 2
            Assert.Equal(81.195777628, tile.EdgeColumn, Micro); // ICE 4
            Assert.Equal(36.009680307, tile.EdgeRow, Micro); // ICE 4
            Assert.Equal((65, 45), (tile.BrickPointX, tile.BrickPointY)); // ICE 5
            Assert.Equal(0.0038810, tile.BrickScore, Seven); // ICE 6
            Assert.Equal(0.389006, tile.BrickShare, Six); // ICE 7
            Assert.Equal((0, 175), (runs.Top(tile.NearColumn), runs.Bottom(tile.NearColumn))); // ICE 9
            Assert.Equal(80.804222372, tile.DNear, Micro); // ICE 10
            Assert.Equal(8.804222372, tile.DFar, Micro); // ICE 11
            Assert.Equal(2.216797800, tile.LogLength, Micro); // ICE 12
            Assert.Equal(0.25, tile.TileShare); // ICE 13
            Assert.Equal(0.554199450, tile.TileLog, Micro); // ICE 14
            Assert.Equal(46.424613005, tile.DEnd, Micro); // ICE 15
            Assert.Equal(176, tile.Height); // ICE 16
            Assert.Equal(45, tile.TileWidth); // ICE 18
            Assert.Equal(ColumnsRead, columns); // ICE 19
            Assert.Equal((127, 161), (tile.CutFirst, tile.CutLast)); // ICE 20
            Assert.Equal(0, tile.Clamps); // ICE 21
            Assert.Equal(0, tile.Fills); // ICE 22
            Assert.True(tile.Mirrored, "The picture is not the mirrored pair."); // ICE 23
            Assert.Equal((90, 176), (tile.Width, tile.Height)); // ICE 23
            Assert.Equal(4 * 45 * 176, tile.TileRgba.Length);
            Assert.Equal(4 * 90 * 176, tile.Rgba.Length);
            Assert.Equal(50, tile.Colors); // ICE 24 (the pair: 50)
            for (var at = 3; at < tile.Rgba.Length; at += 4)
            {
                Assert.Equal(255, (int)tile.Rgba[at]);
            }

            for (var at = 3; at < tile.TileRgba.Length; at += 4)
            {
                Assert.Equal(255, (int)tile.TileRgba[at]);
            }

            Assert.True(
                string.Equals("6eda5b38d89d6c90f59abea99bc92854572a6eeefa66fc6d71ddcc1818d14a92", tileSha256,
                    StringComparison.Ordinal), $"{root}: tile digest {tileSha256}"); // ICE 32
            Assert.True(
                string.Equals("6c7d22a62c2cb5cb3451ea123c0d61d8d866a10c0a3644848b7b0ab6a99f16ea", pairSha256,
                    StringComparison.Ordinal), $"{root}: pair digest {pairSha256}"); // ICE 33
        }
    }

    /// <summary>
    ///     Stormhold's brick <c>newwallsnok.png</c>, columns 72 to 143: seen from its brick point (58, 41) its side wall
    ///     covers 0.783804 of its fitted span (ICE 60 and 61), so the ice rule refuses it with the whole sentence of
    ///     ICE 63.
    /// </summary>
    [Fact]
    public void StormholdBrick_IsRefusedByTheIceRule()
    {
        foreach (var root in Roots(dawnstar: false))
        {
            var pictures = TravelsPictureStore.Read(TravelsViewGame.Stormhold, root);
            var error = Record.Exception(() =>
                TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Stormhold, "newwallsnok.png"));
            Write(root, "stormhold-brick-icerule", "refusal", error?.Message ?? "made, not refused");

            var refusal = Assert.IsType<InvalidDataException>(error);
            Assert.Equal("newwallsnok.png: the side wall (columns 72 to 143) seen from its brick point (58, 41) covers " +
                         "0.783804 of the span of its fitted edges, one half or more, so its art draws brick " +
                         "courses: it takes the brick rule, not the ice rule.", refusal.Message); // ICE 63
        }
    }

    /// <summary>
    ///     Dawnstar's town brick <c>wallsr.png</c>, columns 90 to 161: seen from its brick point (80, 41) its side wall
    ///     covers 0.695470 of its fitted span (ICE 66 and 67), so the ice rule refuses it with the whole sentence of
    ///     ICE 69.
    /// </summary>
    [Fact]
    public void DawnstarTownBrick_IsRefusedByTheIceRule()
    {
        foreach (var root in Roots(dawnstar: true))
        {
            var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, root);
            var error = Record.Exception(() =>
                TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Dawnstar, "wallsr.png"));
            Write(root, "dawnstar-town-brick-icerule", "refusal", error?.Message ?? "made, not refused");

            var refusal = Assert.IsType<InvalidDataException>(error);
            Assert.Equal("wallsr.png: the side wall (columns 90 to 161) seen from its brick point (80, 41) covers " +
                         "0.695470 of the span of its fitted edges, one half or more, so its art draws brick " +
                         "courses: it takes the brick rule, not the ice rule.", refusal.Message); // ICE 69
        }
    }

    private static void Write(string root, string key, string value)
    {
        Write(root, Label, key, value);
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
}
