using System.Globalization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) of <c>diff</c> on two Oblivion PSP prototype builds given as FOLDERS,
///     through the shipped exe (<see cref="CliExeRunner" />, never the in-process invoker that swaps the console).
///     Before, each folder exited 1 with "File not found"
///     (TestOutput/mobile-20261111/PSP-SDB-RECORDS/look-035t/diff-0201-0427.txt lines 1 and 2). The pinned summary is
///     the one the Mobile session measured with the same two builds' GR.ARC files and <c>-t OPST</c>:
///     TestOutput/mobile-20261111/PSP-SDB-RECORDS/look-035t/diff-arc.txt lines 6 to 11 (File A 1496, File B 1894,
///     Identical 1250, Only in A 10, Only in B 408, Changed 236), its command at
///     PSP-SDB-RECORDS/package/PACKAGE.md line 265 and its reading at line 274 and STATUS.txt line 20; it equals the
///     arithmetic of PSP-SDB/measure/s1-s5.txt line 674 (1,486 common keys, 20 changed names plus 216 changed
///     EditorIDs) with the key counts of lines 404 and 519 (1,496 and 1,894). A GR.ARC inside a build is read as part
///     of the install that holds it (ClassicGameAnalyzer locates the install root), so the folder and its pack give
///     the same records.
/// </summary>
/// <remarks>
///     Cost: each run reads two packs and two boot files once for names (the Mobile session timed the pack pair at
///     1.91 s, PACKAGE.md line 46). The wall times are written to the test output, as information only.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DiffCommandOblivionPspRetailTests
{
    private const string EarlierBuild = "2007-2-1";
    private const string LaterBuild = "2007-4-27";

    /// <summary>The summary of diff-arc.txt lines 6 to 11, folded to single spaces.</summary>
    private const string Summary =
        "Summary: File A records (filtered): 1496 File B records (filtered): 1894 Identical: 1250 Only in A: 10 " +
        "Only in B: 408 Changed: 236";

    private static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     The two build folders print the heading with both folder names and the measured summary, exit 0; their two
    ///     GR.ARC files print the same summary. Near misses: today's refusal (exit 1, "File not found: ...2007-2-1, PSP
    ///     - Prototype)"); a folder route that reads other records than the pack inside it (a summary other than the
    ///     pack pair's); the sides swapped (Only in A 408, Only in B 10).
    /// </summary>
    [Fact]
    public async Task TwoBuildFolders_GiveTheSummaryMeasuredOnTheirPacks()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var earlier = RealAssetPaths.Travels.OblivionPspBuild(EarlierBuild);
        var later = RealAssetPaths.Travels.OblivionPspBuild(LaterBuild);
        Assert.SkipWhen(earlier is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + EarlierBuild));
        Assert.SkipWhen(later is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + LaterBuild));

        var folders = await RunAsync(earlier, later);
        var packs = await RunAsync(PackOf(earlier), PackOf(later));

        Assert.True(folders.ExitCode == 0, folders.Describe());
        var folderText = Flat(folders.StandardOutput);
        Assert.Contains(
            "Diff: " + Path.GetFileName(earlier) + " (ClassicGameData) vs " + Path.GetFileName(later) +
            " (ClassicGameData)", folderText, StringComparison.Ordinal);
        Assert.Contains(Summary, folderText, StringComparison.Ordinal);
        Assert.DoesNotContain("File not found", folderText, StringComparison.Ordinal);
        Assert.True(packs.ExitCode == 0, packs.Describe());
        Assert.Contains(Summary, Flat(packs.StandardOutput), StringComparison.Ordinal);
        WriteTime("folders", folders);
        WriteTime("packs", packs);
    }

    private static string PackOf(string build)
    {
        return Path.Combine(build, "PSP_GAME", "USRDIR", "GR.ARC");
    }

    private static Task<CliExeRunner.Result> RunAsync(string a, string b)
    {
        return CliExeRunner.RunAsync(["diff", a, b, "-t", "OPST"], TestContext.Current.CancellationToken, RunTimeout);
    }

    /// <summary>Writes a run's wall time to the test output (information; nothing is asserted on it).</summary>
    private static void WriteTime(string what, CliExeRunner.Result result)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"diff -t OPST, {what}: {result.Elapsed.TotalSeconds:F1} s"));
    }

    /// <summary>The exe's output, its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
