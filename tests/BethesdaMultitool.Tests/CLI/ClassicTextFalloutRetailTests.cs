using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Classic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): F12-TEXT's text of the Fallout builds, <c>classic text</c>'s message files and the
///     Assets previews of a .MSG and a .INT. The counts are pinned on the four builds of Sample/Builds and were measured
///     with a read-only Python reading of those installs with its own DAT readers, never through this C#
///     (TestOutput/matrix-plan-20261116/F12-TEXT/measure/m1_msg_census.py, its output m1_msg_census.out.txt): a mismatch
///     on the first run is a pin to re-measure (and say so), never a test to loosen. The installed Steam games
///     (RealAssetPaths.Classics) are MODDED, so on them only the structure is asserted; the census counted the same
///     message files and entries there as on the corpus's Steam builds.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicTextFalloutRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout1Steam = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string Fallout2Steam = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";
    private const string Killian = @"TEXT\ENGLISH\DIALOG\KILLIAN.MSG";

    private static readonly TimeSpan ExeTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     The message files of each folder and their entries, every copy of a repeated number counted (m1: "DIALOG:" and
    ///     "GAME:" lines of each build). The DIALOG counts are DESIGN-F12's R9 on the CDs (23,126 and 49,883), measured
    ///     again. Near misses: the file lookup (repeated numbers lost: 18 and 692 DIALOG entries on the CDs), a
    ///     line-oriented reader (3,877 and 3,986 DIALOG texts span lines), a recursive listing, the archive's copy over
    ///     the loose one (the Steam builds' GAME folder: 5 and 4 winning copies come from DATA, f2_res.dat and
    ///     patch000.dat).
    /// </summary>
    [Theory]
    [InlineData("fallout1-cd", 621, 23_126, 27, 13_064)]
    [InlineData("fallout1-steam", 621, 23_126, 28, 13_281)]
    [InlineData("fallout2-cd", 802, 49_883, 31, 19_236)]
    [InlineData("fallout2-steam", 802, 49_886, 32, 19_328)]
    public void TheDumpHoldsEveryEntryOfEachFolder(
        string build, int dialogFiles, int dialogEntries, int gameFiles, int gameEntries)
    {
        var (game, root) = Locate(build);
        using var install = FalloutScriptInstall.Open(game, root);

        var files = FalloutTextDump.Files(install, TestContext.Current.CancellationToken).ToList();

        Assert.All(files, static file => Assert.NotNull(file.Lines));
        var dialog = files.Where(static file => Folder(file) == "DIALOG").ToList();
        var gameText = files.Where(static file => Folder(file) == "GAME").ToList();
        Assert.Equal(dialogFiles + gameFiles, files.Count);
        Assert.Equal(dialogFiles, dialog.Count);
        Assert.Equal(dialogEntries, dialog.Sum(static file => file.Lines!.Count));
        Assert.Equal(gameFiles, gameText.Count);
        Assert.Equal(gameEntries, gameText.Sum(static file => file.Lines!.Count));
    }

    /// <summary>
    ///     The look's file, through the Assets table's own read of the opened install: KILLIAN.MSG has 243 lines and
    ///     "Gizmo" keeps 23 of them, from 106 to 1123, among them 272, the option "What do you know about this Gizmo
    ///     character?" of DESIGN-F12's drawing 1 (m1: "KILLIAN.MSG from MASTER.DAT: 18520 bytes, 243 entries; 23 match
    ///     "Gizmo"" on each Fallout build). Near misses: the lookup (no file of the three repeats a Gizmo number, so
    ///     the count holds, but the order is the file's), a case-sensitive filter ("gizmo" keeps 0).
    /// </summary>
    [Theory]
    [InlineData("fallout1-cd")]
    [InlineData("fallout1-steam")]
    public void KilliansTableHas243LinesAnd23HoldGizmo(string build)
    {
        var (_, root) = Locate(build);
        using var session =
            AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(session);

        var lines = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, Killian),
            TestContext.Current.CancellationToken);

        Assert.NotNull(lines);
        Assert.Equal(243, lines.Count);
        var gizmo = FalloutMessageLine.Filter(lines, "gizmo");
        Assert.Equal(23, gizmo.Count);
        Assert.Equal("106", gizmo[0].Number);
        Assert.Equal("1123", gizmo[^1].Number);
        Assert.Contains(gizmo, static line =>
            line.Number == "272" && line.Text == "What do you know about this Gizmo character?");
    }

    /// <summary>Real speech fields with one mounted target and real nonempty fields with no target.</summary>
    [Theory]
    [InlineData("fallout1-cd", "KILLIAN", "243", "Kill65", @"SOUND\SPEECH\KILLN\KILL65.ACM", "CABBOT", "167")]
    [InlineData("fallout1-steam", "KILLIAN", "243", "Kill65", @"SOUND\SPEECH\KILLN\KILL65.ACM", "CABBOT", "167")]
    [InlineData("fallout2-cd", "AHELDER", "103", "aeld1", @"SOUND\SPEECH\ELDER\AELD1.ACM", "AHELDER", "155")]
    [InlineData("fallout2-steam", "AHELDER", "103", "aeld1", @"SOUND\SPEECH\ELDER\AELD1.ACM", "AHELDER", "155")]
    public void MessageSpeechLinksOnlyToAMountedRecording(string build, string stem, string number, string field,
        string target, string missingStem, string missingNumber)
    {
        ArgumentNullException.ThrowIfNull(target);
        var (_, root) = Locate(build);
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: token);
        Assert.NotNull(session);
        var path = $@"TEXT\ENGLISH\DIALOG\{stem}.MSG";
        var lines = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, path), token);
        Assert.NotNull(lines);
        var linked = Assert.Single(lines, row => row.Number == number);
        Assert.Equal(field, linked.Speech);
        Assert.Equal(target, linked.AudioVirtualPath, ignoreCase: true);
        Assert.True(AssetAudioSource.CanPlay(Leaf(session, target)));

        var missingPath = $@"TEXT\ENGLISH\DIALOG\{missingStem}.MSG";
        var absent = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, missingPath), token);
        Assert.NotNull(absent);
        var missing = Assert.Single(absent, row => row.Number == missingNumber);
        Assert.NotEmpty(missing.Speech);
        Assert.Null(missing.AudioVirtualPath);
    }

    /// <summary>
    ///     Every script's Assets listing, read through the opened install's own mount with the context built from that
    ///     mount, is the listing <c>export scripts</c> writes from the install's context, cut as the pane cuts it. A
    ///     consistency check of two readers of SCRIPTS.LST and the message files, not a pin: a context that reads no list,
    ///     or the wrong base, changes every listed script's header line.
    /// </summary>
    [Theory]
    [InlineData("fallout1-cd")]
    [InlineData("fallout1-steam")]
    [InlineData("fallout2-cd")]
    [InlineData("fallout2-steam")]
    public void EveryScriptsAssetsListingIsTheInstallsListing(string build)
    {
        var (game, root) = Locate(build);
        var token = TestContext.Current.CancellationToken;
        using var install = FalloutScriptInstall.Open(game, root);
        using var session = AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: token);
        Assert.NotNull(session);
        Assert.Equal(game, FalloutScriptPreviewSource.Locate(session)?.Game);
        var leaves = Leaves(session.Root)
            .ToDictionary(static node => node.VirtualPath, StringComparer.OrdinalIgnoreCase);
        var differing = new List<string>();
        var compared = 0;
        foreach (var source in install.ListScripts(token))
        {
            if (!install.TryReadScript(source, out var file, out _))
            {
                continue;
            }

            compared++;
            var expected = FalloutRecordDetailBuilder.Cut(FalloutScriptListing.Write(file, install.ListingContext),
                FalloutRecordDetailBuilder.ListingLines, FalloutRecordFixtures.Strings);
            var shown = leaves.TryGetValue(source.Path, out var node)
                ? FalloutScriptPreviewSource.Prepare(session, node, FalloutRecordFixtures.Strings, token).Listing
                : null;
            if (!string.Equals(expected, shown, StringComparison.Ordinal))
            {
                differing.Add(source.Stem);
            }
        }

        Assert.True(compared > 900, compared.ToString(CultureInfo.InvariantCulture));
        Assert.Empty(differing);
    }

    /// <summary>
    ///     The Fallout Steam build's loose DATA folder opened by itself (Explore opens it so: a plain folder, no profile)
    ///     holds KILLIAN.INT; SCRIPTS.LST is in MASTER.DAT beside it. The listing takes the game and the context from the
    ///     install found around the folder: Fallout's table, and SCRIPTS.LST line 46, Killian.int, list 47 (m3: the line
    ///     read from MASTER.DAT; KILLIAN.INT loose in DATA and in MASTER.DAT). Near misses: the sentence that the file does
    ///     not say its game (the profile alone), or "no install" in the header (the folder's own mount as the context).
    /// </summary>
    [Fact]
    public void ALooseDataFoldersScriptIsListedWithTheInstallAroundIt()
    {
        var (_, root) = Locate("fallout1-steam");
        using var session = AssetBrowseSession.OpenFolder(Path.Combine(root, "DATA"));
        Assert.Null(session.Profile);

        var preview = FalloutScriptPreviewSource.Prepare(session, Leaf(session, @"SCRIPTS\KILLIAN.INT"),
            FalloutRecordFixtures.Strings, TestContext.Current.CancellationToken);

        Assert.Equal(FalloutScriptPreviewOutcome.Listing, preview.Outcome);
        Assert.NotNull(preview.Listing);
        Assert.StartsWith("; KILLIAN.INT  Fallout (1997)  opcode table: Fallout (FALLOUTW.EXE 1997)\n",
            preview.Listing, StringComparison.Ordinal);
        Assert.Contains("; SCRIPTS.LST line 46 Killian.int: message list 47 ", preview.Listing,
            StringComparison.Ordinal);
        Assert.DoesNotContain("; no install:", preview.Listing, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Through the shipped exe, <c>classic text &lt;install&gt; -f Gizmo</c> prints every entry of a file whose path
    ///     holds "Gizmo" and the other entries that hold it (m1: "classic text -f Gizmo: 261 entries in 33 files" on each
    ///     Fallout build, "6 entries in 5 files" on each Fallout 2 build), KILLIAN.MSG's header among them on Fallout.
    ///     Near misses: the old refusal (exit 1); a text-only filter (GIZMO.MSG's other entries not printed).
    /// </summary>
    [Theory]
    [InlineData("fallout1-cd", 261)]
    [InlineData("fallout1-steam", 261)]
    [InlineData("fallout2-cd", 6)]
    [InlineData("fallout2-steam", 6)]
    public async Task TheExeFiltersAnInstallsText(string build, int shown)
    {
        var (game, root) = Locate(build);

        var result = await CliExeRunner.RunAsync(["classic", "text", root, "-f", "Gizmo"],
            TestContext.Current.CancellationToken, ExeTimeout);

        Assert.True(result.ExitCode == 0, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.StartsWith(game + " ", text, StringComparison.Ordinal);
        Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $" {shown} entries shown."), text,
            StringComparison.Ordinal);
        if (game == BethesdaGame.Fallout1)
        {
            Assert.Contains(Killian + " entries: 243; from MASTER.DAT", text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The installed Steam games (modded): structure only. Every message file of the install reads, both folders
    ///     hold files, and the exe prints a footer with exit 0.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public async Task AnInstalledGamesTextReads(BethesdaGame installed)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = installed == BethesdaGame.Fallout1
            ? RealAssetPaths.Classics.Fallout1()
            : RealAssetPaths.Classics.Fallout2();
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(installed.ToString()));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        Assert.Equal(installed, game);
        using var install = FalloutScriptInstall.Open(game, root);

        var files = FalloutTextDump.Files(install, TestContext.Current.CancellationToken).ToList();
        var result = await CliExeRunner.RunAsync(["classic", "text", root, "-l", "1"],
            TestContext.Current.CancellationToken, ExeTimeout);

        Assert.All(files, static file => Assert.NotNull(file.Lines));
        Assert.Contains(files, static file => Folder(file) == "DIALOG");
        Assert.Contains(files, static file => Folder(file) == "GAME");
        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.EndsWith(" 1 entry shown.", Flat(result.StandardOutput), StringComparison.Ordinal);
    }

    private static (BethesdaGame Game, string Root) Locate(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(build switch
        {
            "fallout1-cd" => Fallout1Cd,
            "fallout1-steam" => Fallout1Steam,
            "fallout2-cd" => Fallout2Cd,
            _ => Fallout2Steam
        });
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        return (game, root);
    }

    /// <summary>The folder under TEXT\ENGLISH, upper-cased (Fallout 2's DATs spell it "dialog" and "Dialog").</summary>
    private static string Folder(FalloutTextDumpFile file)
    {
        return file.Path.Split('\\')[2].ToUpperInvariant();
    }

    private static AssetNode Leaf(AssetBrowseSession session, string path)
    {
        var node = session.Root;
        foreach (var segment in path.Split('\\'))
        {
            node = Assert.Single(node.Children,
                child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    private static IEnumerable<AssetNode> Leaves(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            if (child.Kind == AssetNodeKind.Folder)
            {
                foreach (var leaf in Leaves(child))
                {
                    yield return leaf;
                }
            }
            else
            {
                yield return child;
            }
        }
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
