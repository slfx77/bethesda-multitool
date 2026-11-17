using System.Globalization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <c>classic text</c> on the six Oblivion PSP prototype builds, through the
///     shipped exe (<see cref="CliExeRunner" />, never the in-process invoker that swaps the console). Before, each tree
///     exited 1 with "does not read OblivionPsp yet" and each image, GR.ARC or .sdb was refused by name. Every pinned
///     value names its measure file and line key under <c>TestOutput/mobile-20261111/PSP-SDB/measure/</c>: NOTES
///     (NOTES.md), MEAS (sdb-measure.txt), M17 (m1-m7.txt), S15 (s1-s5.txt), J13 (j1-j3.txt), STR-&lt;build&gt;
///     (strings-&lt;build&gt;.txt); the counts are compared with the exe's output folded to single spaces.
/// </summary>
/// <remarks>
///     Cost: each run reads the whole pack and the boot file once for names (13 to 216 MB a pack); the image case reads
///     the 2007-4-27 pack out of its CHD. The wall times are written to the test output, as information only.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicTextOblivionPspRetailTests
{
    private const string UsMember = "English__United_States_.sdb";

    /// <summary>The 2007-4-27 header for the tree (MEAS:177-179 count=1894, heapStrings=1721; S15:519 S2|2007-4-27).</summary>
    private const string April27TreeHeader =
        UsMember + " 1894 keys, 1721 heap strings, 910 named (names from the pack and EBOOT.BIN)";

    /// <summary>
    ///     The 2007-4-27 table ends with 7FE7DA64, whose text is one 0x0D unit and which no name of 5 to 64 characters
    ///     gives (STR-2007-4-27:1894; J13 J3|2007-4-27|7FE7DA64), then the footer with no group separator.
    /// </summary>
    private const string April27Ending = "7FE7DA64: \\r 1894 entries shown.";

    private static readonly TimeSpan TreeTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ImageTimeout = TimeSpan.FromMinutes(15);

    /// <summary>The five language files the read member is compared with (NOTES:14-17; MEAS:212-237).</summary>
    private static readonly string[] OtherMembers =
    [
        "English__Britain_.sdb", "French__Standard_.sdb", "German__Standard_.sdb", "Italian.sdb",
        "Spanish__Traditional_Sort_.sdb"
    ];

    /// <summary>
    ///     Every build's tree prints the profile line, the header of the member read with its key and heap string counts
    ///     and the keys named over the pack and the boot file, the five other language files as identical (the five later
    ///     builds), and a footer counting every key. Sources: keys and heap strings NOTES:21-25 and MEAS count= and
    ///     heapStrings= of each build's United States file (lines 9, 11; 51, 53; 93, 95; 135, 137; 177, 179); June J13
    ///     J1|2006-6-9|String.db and J1|2006-6-9|heap; named and the boot file S15 S2|&lt;build&gt; (lines 85, 174, 289,
    ///     404, 519), June J13 J2|2006-6-9|boot=EBOOT.BIN. Near misses: the old refusal (exit 1); names from the pack only
    ///     (694, 808, 810, 810, 783, M17 M2 lines 21-25); a footer with a group separator (1,894).
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="header">The header, folded to single spaces.</param>
    /// <param name="keys">The key count, which the footer prints.</param>
    /// <param name="languageFiles">Whether the build ships the six language files.</param>
    [Theory]
    [InlineData("2006-6-9", "String.db 1059 keys, 919 heap strings, 234 named (names from the pack and EBOOT.BIN)",
        1059, false)]
    [InlineData("2006-11-21",
        UsMember + " 1167 keys, 1100 heap strings, 773 named (names from the pack and EBOOT.BIN)", 1167, true)]
    [InlineData("2007-1-11",
        UsMember + " 1493 keys, 1395 heap strings, 907 named (names from the pack and BOOT.BIN)", 1493, true)]
    [InlineData("2007-1-31",
        UsMember + " 1496 keys, 1398 heap strings, 909 named (names from the pack and EBOOT.BIN)", 1496, true)]
    [InlineData("2007-2-1",
        UsMember + " 1496 keys, 1398 heap strings, 909 named (names from the pack and EBOOT.BIN)", 1496, true)]
    [InlineData("2007-4-27", April27TreeHeader, 1894, true)]
    public async Task EachTree_PrintsItsHeaderItsMembersAndEveryKey(string date, string header, int keys,
        bool languageFiles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));

        var result = await RunAsync(tree, TreeTimeout);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.StartsWith("OblivionPsp ", text, StringComparison.Ordinal);
        Assert.Contains(header, text, StringComparison.Ordinal);
        if (languageFiles)
        {
            foreach (var member in OtherMembers)
            {
                Assert.Contains(member + ": identical to " + UsMember, text, StringComparison.Ordinal);
            }
        }

        Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $" {keys} entries shown."), text,
            StringComparison.Ordinal);
        WriteTime("tree " + date, result);
    }

    /// <summary>
    ///     The 2007-4-27 tree: after the header the five other members' lines and nothing else, then the first key in
    ///     table order with no name (000169C7 "Rat Room.", STR-2007-4-27:1; no name of 5 or more characters, S15:520
    ///     S2p|2007-4-27|000169C7); a key named only in the boot file (003EA7BD skillup_restoration, S15:522
    ///     S2b|2007-4-27|003EA7BD, M17:135 M7s|2007-4-27|003EA7BD; text STR-2007-4-27:11); a key named in the pack
    ///     (01E0D3BC Hub2_Malif_s1, NOTES:95; text STR-2007-4-27:39); and the escaped 0x0D of the last key before the
    ///     footer. Near misses: the boot file not scanned (003EA7BD unnamed); a raw CR (the last line would read
    ///     <c>7FE7DA64: 1894 entries shown.</c> once folded).
    /// </summary>
    [Fact]
    public async Task April27Tree_PrintsItsKeysInTableOrderWithTheirNames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild("2007-4-27");
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2007-4-27"));

        var result = await RunAsync(tree, TreeTimeout);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        var headerAt = text.IndexOf(April27TreeHeader, StringComparison.Ordinal);
        Assert.True(headerAt >= 0, result.Describe());
        var end = headerAt + April27TreeHeader.Length;
        foreach (var member in OtherMembers)
        {
            var line = member + ": identical to " + UsMember;
            var at = text.IndexOf(line, StringComparison.Ordinal);
            Assert.True(at > headerAt, line);
            end = Math.Max(end, at + line.Length);
        }

        Assert.StartsWith(" 000169C7: Rat Room. ", text[end..], StringComparison.Ordinal);
        Assert.Contains("003EA7BD skillup_restoration: Your Restoration skill increased.", text, StringComparison.Ordinal);
        Assert.Contains("01E0D3BC Hub2_Malif_s1: I need to get out of this place.", text, StringComparison.Ordinal);
        Assert.EndsWith(April27Ending, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The 2007-4-27 tree's GR.ARC by itself has no boot file: no profile line, names from the pack only (783, M17:25
    ///     M2|2007-4-27), and 003EA7BD unnamed (its only stored run of the pack, <c>pHT1</c>, is under five characters:
    ///     M17:58 M3s|2007-4-27|L=4). Near miss: a GR.ARC opened as an install (the profile line first, 910 named).
    /// </summary>
    [Fact]
    public async Task April27PackAlone_NamesFromThePackOnly()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild("2007-4-27");
        var pack = tree is null ? null : Path.Combine(tree, "PSP_GAME", "USRDIR", "GR.ARC");
        Assert.SkipWhen(pack is null || !File.Exists(pack),
            RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2007-4-27 GR.ARC"));

        var result = await RunAsync(pack, TreeTimeout);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.StartsWith(
            UsMember + " 1894 keys, 1721 heap strings, 783 named (names from the pack only: this input has no boot file)",
            text, StringComparison.Ordinal);
        Assert.Contains(" 000169C7: Rat Room. ", text, StringComparison.Ordinal);
        Assert.Contains(" 003EA7BD: Your Restoration skill increased. ", text, StringComparison.Ordinal);
        Assert.EndsWith(April27Ending, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The June 2006 tree reads its one <c>String.db</c> (S15:680) with its own fold: the stored-order line, then the
    ///     first key in table order (F9404F66, STR-2006-6-9:1); <c>main_title</c>'s key unnamed (no stored run, J13
    ///     J2n|2006-6-9|main_title) before three named keys in stored order (J13 J2n lines main_start, main_load,
    ///     net_waiting; STR-2006-6-9:15, 16, 18, 455); and a text whose line feeds print escaped (STR-2006-6-9:700).
    ///     Near misses: the later builds' fold (the three keys unnamed, 0 named); keys sorted (09B4BFEB before F3A72074);
    ///     a raw line feed (folded to a space).
    /// </summary>
    [Fact]
    public async Task JuneTree_PrintsStringDbWithItsOwnNames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild("2006-6-9");
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2006-6-9"));

        var result = await RunAsync(tree, TreeTimeout);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.Contains("(names from the pack and EBOOT.BIN) keys in stored order F9404F66", text, StringComparison.Ordinal);
        AssertInOrder(text, " F3A72074: MAIN MENU ", " F3BA8CD4 main_start: Start ", " AA57CC92 main_load: Load ",
            " 09B4BFEB net_waiting: WAITING ");
        Assert.Contains("Tutorial: Combat\\nPress } to perform a light attack\\nPress", text, StringComparison.Ordinal);
        Assert.EndsWith(" 1059 entries shown.", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The 2007-4-27 UMD image (the corpus CHD, or a staged .iso) prints, from the header on, exactly what its tree
    ///     prints: the boot file is found inside the image. Only the profile line, which names the input, differs. Near
    ///     miss: the image refused by name, as before; the image's pack opened without its boot file (783 named). Both
    ///     wall times are written to the test output.
    /// </summary>
    [Fact]
    public async Task April27Image_PrintsWhatItsTreePrints()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string build = "The Elder Scrolls Travels - Oblivion (2007-4-27, PSP - Prototype)";
        var tree = RealAssetPaths.Travels.OblivionPspBuild("2007-4-27");
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2007-4-27"));
        var image = RealAssetPaths.DiscMedia(build, "iND-TESTO270407.iso");
        Assert.SkipWhen(image is null, RealAssetPaths.SkipMessage(build + " disc image"));

        var fromTree = await RunAsync(tree, TreeTimeout);
        var fromImage = await RunAsync(image, ImageTimeout);

        Assert.True(fromTree.ExitCode == 0, fromTree.Describe());
        Assert.True(fromImage.ExitCode == 0, fromImage.Describe());
        var treeText = Flat(fromTree.StandardOutput);
        var imageText = Flat(fromImage.StandardOutput);
        Assert.StartsWith("OblivionPsp ", imageText, StringComparison.Ordinal);
        var treeAt = treeText.IndexOf(April27TreeHeader, StringComparison.Ordinal);
        var imageAt = imageText.IndexOf(April27TreeHeader, StringComparison.Ordinal);
        Assert.True(treeAt >= 0, fromTree.Describe());
        Assert.True(imageAt >= 0, fromImage.Describe());
        Assert.Equal(treeText[treeAt..], imageText[imageAt..]);
        WriteTime("tree 2007-4-27", fromTree);
        WriteTime("image " + Path.GetFileName(image), fromImage);
    }

    private static Task<CliExeRunner.Result> RunAsync(string input, TimeSpan timeout)
    {
        return CliExeRunner.RunAsync(["classic", "text", input], TestContext.Current.CancellationToken, timeout);
    }

    /// <summary>Writes a run's wall time to the test output (information; nothing is asserted on it).</summary>
    private static void WriteTime(string what, CliExeRunner.Result result)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"classic text, {what}: {result.Elapsed.TotalSeconds:F1} s"));
    }

    /// <summary>Asserts that each part occurs in <paramref name="text" />, each after the one before it.</summary>
    private static void AssertInOrder(string text, params string[] parts)
    {
        var from = 0;
        foreach (var part in parts)
        {
            var at = text.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{part}' does not follow position {from}.");
            // The output's lines are flattened with one space between them: a part's closing space may open the next
            // part (two entries on neighboring lines).
            from = part.EndsWith(' ') ? at + part.Length - 1 : at + part.Length;
        }
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
