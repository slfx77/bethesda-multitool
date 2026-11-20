using System.Globalization;
using System.Text;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The route <c>dialogue tree</c> and <c>dialogue stats</c> take for a Fallout install (DESIGN-F12 P3a, M10): its
///     own words ("Script", "Node", never "Quest"), listed scripts first and the unlisted ones under their own heading
///     with list and number only; and every other input keeps its route (a file, a folder the locator does not know).
/// </summary>
public sealed class FalloutDialogueRouteTests
{
    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static readonly string[] Markers = ["master.dat", "critter.dat", "FALLOUT2.EXE"];

    private static readonly string[] LoadOrder = ["FalloutNV.esm"];

    private static readonly string[] ExpectedTree =
    [
        "Script Test  list 1  a tester  (Fallout 2)",
        "  procedures: 2; with a line: 1, reached: 1; steps: 1; more reached only as a choice: 0",
        "  Node start",
        "    1   \"Hello.\"",
        "Not named in SCRIPTS.LST",
        "Script STRAY  not in SCRIPTS.LST: list and message numbers only, never a text  (Fallout 2)",
        "  procedures: 2; with a line: 1, reached: 1; steps: 1; more reached only as a choice: 0",
        "  Node start",
        "    1   list 1, message 102"
    ];

    [Fact]
    public void AFileAndAnUnknownFolderKeepTheirRoutes()
    {
        // The route is taken only for a directory the classic locator identifies as Fallout or Fallout 2. Near miss: a
        // route that claims every folder would take Morrowind's Data Files from the existing route.
        var directory = Directory.CreateTempSubdirectory("bmt-fallout-route-");
        try
        {
            var file = Path.Combine(directory.FullName, "Plugin.esm");
            File.WriteAllBytes(file, [0x54, 0x45, 0x53, 0x34]);

            Assert.False(FalloutDialogueRoute.TryLocate(file, out _, out _));
            Assert.False(FalloutDialogueRoute.TryLocate(directory.FullName, out _, out _));
            Assert.False(FalloutDialogueRoute.TryLocate(Path.Combine(directory.FullName, "missing"), out _, out _));
            Assert.False(FalloutDialogueRoute.RefuseInstall(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void AFalloutFolderTakesTheRouteOnlyWithoutALoadOrder()
    {
        // S3: a directory holding the Fallout 2 markers (master.dat, critter.dat, FALLOUT2.EXE) takes the route; with
        // an explicit --load-order it keeps the plugin route. --allow-missing-masters is not consulted by the route
        // (without a load order it is ignored there; the plugin route threw on it). Control: the same directory
        // without its markers is no install.
        var directory = Directory.CreateTempSubdirectory("bmt-fallout-markers-");
        try
        {
            Assert.False(FalloutDialogueRoute.TakesTree(directory.FullName, null));
            foreach (var marker in Markers)
            {
                File.WriteAllBytes(Path.Combine(directory.FullName, marker), []);
            }

            Assert.True(FalloutDialogueRoute.TryLocate(directory.FullName, out var game, out _));
            Assert.Equal(BethesdaGame.Fallout2, game);
            Assert.True(FalloutDialogueRoute.TakesTree(directory.FullName, null));
            Assert.True(FalloutDialogueRoute.TakesTree(directory.FullName, []));
            Assert.False(FalloutDialogueRoute.TakesTree(directory.FullName, LoadOrder));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void TheTreeUsesItsOwnWordsAndGroupsTheUnlistedScripts()
    {
        // Near miss: the GECK writer's "Quest:" words, or an unlisted script given its list's text.
        using var files = Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var lines = FalloutDialogueRoute.Tree(install, null, null, null, Strings,
            TestContext.Current.CancellationToken, out var error);

        Assert.Null(error);
        Assert.Equal(ExpectedTree, lines);
        Assert.DoesNotContain(lines, line => line.Contains("Quest", StringComparison.Ordinal));
    }

    [Fact]
    public void OneScriptIsChosenByItsFileNameAndAnUnknownNameWritesNothing()
    {
        using var files = Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var one = FalloutDialogueRoute.Tree(install, null, null, "test", Strings,
            TestContext.Current.CancellationToken, out var error);
        var none = FalloutDialogueRoute.Tree(install, null, null, "KILLIAN", Strings,
            TestContext.Current.CancellationToken, out var missing);

        Assert.Null(error);
        Assert.Equal("Script Test  list 1  a tester  (Fallout 2)", one[0]);
        Assert.DoesNotContain(one, line => line.StartsWith("Script STRAY", StringComparison.Ordinal));
        Assert.Empty(none);
        Assert.Equal("No script named KILLIAN in this install (a file name such as KILLIAN, ignoring case); "
                     + "nothing was written.", missing);
    }

    [Fact]
    public void TheStatisticsCountEveryScript()
    {
        using var files = Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var statistics = FalloutDialogueRoute.Statistics(install, Strings, TestContext.Current.CancellationToken);

        Assert.Equal((2, 2, 1, 1), (statistics.Scripts, statistics.WithConversation, statistics.Listed,
            statistics.Unlisted));
        Assert.StartsWith("Fallout 2 at C:\\Games: scripts: 2; not read: 0",
            FalloutDialogueText.WriteStatistics(statistics, BethesdaGame.Fallout2, @"C:\Games", Strings)[0],
            StringComparison.Ordinal);
    }

    private static MemoryGameFileSystem Files()
    {
        var script = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Return())
            .Build();
        return new MemoryGameFileSystem("memory",
            (@"SCRIPTS\SCRIPTS.LST", Encoding.Latin1.GetBytes("Test.int ; a tester # local_vars=0\r\n")),
            (@"SCRIPTS\TEST.INT", script),
            (@"SCRIPTS\STRAY.INT", script),
            (@"TEXT\ENGLISH\DIALOG\Test.MSG", "{102}{}{Hello.}"u8.ToArray()));
    }
}
