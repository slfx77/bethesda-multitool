using System.Text;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic screen export</c> over synthetic Stormhold and Dawnstar installs (<see cref="TravelsWorldTestData" />
///     with the pattern pictures of <see cref="TravelsViewTestPictures.WithPictures" />, the two-arm graph of
///     <see cref="TravelsWorldTestData.TwoArmRows" />), run in process through the real command action.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected lines.</b> The report lines pinned here were worked out by hand from the specification the design
///         cites (TRAVELS-3D S5 1.2 to 1.4 and 3.1 for the cell read past the south edge, S6 5 to 8 for the columns),
///         never computed by the code under test. Map 2 of the two-arm graph has return code 3 (south), so the wall
///         generator carves cells (17, 30) to (17, 34) (5 deep from cell 17 of the south edge), and its south link is
///         the town, whose column 9 is open in both games' hub patterns.
///     </para>
/// </remarks>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class TravelsScreenCommandTests : IDisposable
{
    private const string Town = "travels/dungeon/1";
    private const string MapTwo = "travels/dungeon/2";
    private const string TownPicture = "travels_dungeon_1_9_9_n_screen.png";
    private const string TownReport = "travels_dungeon_1_9_9_n_screen.txt";
    private const string PassageReport = "travels_dungeon_2_17_34_s_screen.txt";

    // Pixel (72, 0) of the camp's center facing north: column 4 reads (9, 8) to (9, 5), all open, so floor copy 2
    // shows there at its u = 0, v = 0; the test floor's index there is 1, palette entry 1 = (16, 239, 7), opaque.
    private static readonly byte[] FloorEntryOne = [16, 239, 7, 255];

    // The female bandit's pictures at their retail sizes (Measured: TestOutput/mobile-20261111/TRAVELS-3D/measure/
    // pictures-dawnstar.tsv lines 4, 7 and 6), of which Eustacia ahead is composed.
    private static readonly (string Name, int Width, int Height)[] EustaciaPictures =
        [("ban_fem_body.png", 102, 108), ("ban_fem_heads.png", 72, 24), ("ban_fem_gloves.png", 52, 28)];
    private readonly string _work = Directory.CreateTempSubdirectory("bmt-travels-screen-cli-").FullName;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_work, recursive: true);

    /// <summary>
    ///     C1: the camp's center facing north writes a 176 x 156 opaque PNG and a 30-line report (LF, no byte order mark)
    ///     whose lines are the printed ones, in order; the input is released. Pixel (72, 0) is the floor's (0, 0): column
    ///     4 reads (9, 8) to (9, 5), all open in the camp (S6 5.2), so floor copy 2 shows (S6 3 item 3). Control: a
    ///     command that writes the whole 176 x 208 screen, a report that differs from what it prints, or a PNG of
    ///     another buffer (swapped channels, no floor).
    /// </summary>
    /// <param name="folder">Whether the install is the unpacked folder.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stormhold_TownCenter_WritesThePictureAndItsReport(bool folder)
    {
        using var install = StormholdInstall(folder);
        var (exitCode, output) = await Run(install.Root, Town, "9,9", "n");

        Assert.Equal(0, exitCode);
        Assert.Contains("Wrote the view area and its report", output, StringComparison.Ordinal);
        var png = Path.Combine(_work, TownPicture);
        var txt = Path.Combine(_work, TownReport);
        Assert.Equal(new[] { png, txt }.Order(StringComparer.Ordinal),
            Directory.GetFiles(_work).Order(StringComparer.Ordinal));
        Assert.Contains(png, output, StringComparison.Ordinal);

        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(png, Token));
        Assert.Equal((176, 156), (image.Width, image.Height));
        var opaque = 0;
        for (var at = 3; at < image.Pixels.Length; at += 4)
        {
            if (image.Pixels[at] == 255)
            {
                opaque++;
            }
        }

        Assert.Equal(176 * 156, opaque);
        Assert.Equal(FloorEntryOne, image.Pixels[(4 * 72)..(4 * 72 + 4)]);

        var bytes = await File.ReadAllBytesAsync(txt, Token);
        Assert.NotEqual(0xEF, bytes[0]);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        var lines = text[..^1].Split('\n');
        Assert.Equal(30, lines.Length);
        Assert.Equal(
            "Stormhold map 1, cell (9, 9), facing north: the view area of the game's screen, 176 x 156 pixels (x 0 " +
            "to 175, y 0 to 155).", lines[0]);
        Assert.Contains(txt + "  report, 30 lines", output, StringComparison.Ordinal);

        var printed = output.Split('\n').Select(static line => line.TrimEnd('\r')).ToList();
        var first = printed.IndexOf("  " + lines[0]);
        Assert.True(first >= 0, "The report's first line is not printed.");
        Assert.True(first + lines.Length <= printed.Count, "The printed report is cut short.");
        for (var i = 0; i < lines.Length; i++)
        {
            Assert.Equal("  " + lines[i], printed[first + i]);
        }

        if (folder)
        {
            AssertReleased(Path.Combine(install.Root, "geomin.dat"));
            AssertReleased(Path.Combine(install.Root, "newwallsnok.png"));
        }
        else
        {
            AssertReleased(install.Root);
        }
    }

    /// <summary>
    ///     C2: Dawnstar, map 2's south passage end (17, 34) facing south. Column 4's first cell (17, 35) reads the town's
    ///     (9, 0), open; its second, (17, 36), reads the town's (9, 1), stored 0 two cells past the town edge: a gate.
    ///     Column 0 drew piece 8 (the town's rock at (10, 0)), so columns 1 to 4 take halves 1st, 2nd, 1st, 2nd; column
    ///     4 draws the second half, picture columns 18 to 35, at y 8. Control: Stormhold's cell read in Dawnstar (no
    ///     gate: column 4 draws nothing). Precondition, asserted first: every map of the two-arm graph generates under
    ///     Dawnstar's rules (a refused map refuses the whole world before any frame); C5's cases 7 and 9 rest on it too.
    /// </summary>
    [Fact]
    public async Task Dawnstar_ThePassageToTheTown_ShowsTheGate()
    {
        Assert.Equal(TravelsWorldTestData.MapCount,
            TravelsWorldInteriors.Build(TravelsWorldGame.Dawnstar, TravelsWorldTestData.Graph(), Token).GeneratedCount);
        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        var (exitCode, _) = await Run(install.Root, MapTwo, "17,34", "s");

        Assert.Equal(0, exitCode);
        var lines = await ReportLinesAsync(PassageReport);
        Assert.Equal(29, lines.Length);
        Assert.Equal(
            "Column 4, x 72 to 89: gate piece 1 of gate.png at y 8, picture columns 18 to 35, from cell (17, 36) " +
            "(L 0, F 2, front face).", lines[7]);
    }

    /// <summary>
    ///     C3: Stormhold, the same cell and facing. Its cell read clamps to the town's border row at every distance and
    ///     has no gate: column 4's six cells all read the town's (9, 0), open, so nothing is drawn; column 1 stops at
    ///     (18, 36), clamped to the town's (10, 0), rock: piece 9, Stormhold's strip 7 mirrored from 125. Control:
    ///     Dawnstar's gate in Stormhold (column 4 draws a gate).
    /// </summary>
    [Fact]
    public async Task Stormhold_ThePassageToTheTown_ShowsNoGate()
    {
        using var install = StormholdInstall(false);
        var (exitCode, _) = await Run(install.Root, MapTwo, "17,34", "s");

        Assert.Equal(0, exitCode);
        var lines = await ReportLinesAsync(PassageReport);
        Assert.Equal(30, lines.Length);
        Assert.Equal(
            "Column 1, x 18 to 35: wall piece 9 of newwallsnok.png, picture columns 125 down to 108, from cell " +
            "(18, 36) (L -1, F 2, side face).", lines[4]);
        Assert.Equal("Column 4, x 72 to 89: nothing drawn; the background shows.", lines[7]);
    }

    /// <summary>
    ///     C4: a second run with the same outputs is refused and leaves both files as they were. Control: an export that
    ///     publishes with overwrite on.
    /// </summary>
    [Fact]
    public async Task NeverOverwrites()
    {
        using var install = StormholdInstall(false);
        Assert.Equal(0, (await Run(install.Root, Town, "9,9", "n")).ExitCode);
        var png = Path.Combine(_work, TownPicture);
        var txt = Path.Combine(_work, TownReport);
        var pngBefore = await File.ReadAllBytesAsync(png, Token);
        var txtBefore = await File.ReadAllBytesAsync(txt, Token);

        var (exitCode, output) = await Run(install.Root, Town, "9,9", "n");

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: The output exists and is never overwritten: " + png, output, StringComparison.Ordinal);
        Assert.Equal(pngBefore, await File.ReadAllBytesAsync(png, Token));
        Assert.Equal(txtBefore, await File.ReadAllBytesAsync(txt, Token));
        Assert.Equal(2, Directory.GetFiles(_work).Length);
    }

    /// <summary>
    ///     C5: each refusal exits 1 with its exact text and writes nothing: the layout's entry, map 38, a leading zero,
    ///     a semicolon and a blank cell, a cell outside the camp, the camp's rock at (0, 0), a person of Dawnstar's town
    ///     at (12, 6), a folder that is no install, and a Dawnstar install without its pictures. Control: an export that
    ///     opens or writes its output before a refusal (the folder holds a file), or a guard on a blank cell that throws
    ///     an <see cref="ArgumentException" />, which escapes the command's error handling. Cases 7 and 9 (Dawnstar) rest
    ///     on the precondition C2 asserts: every map of the two-arm graph generates under Dawnstar's rules.
    /// </summary>
    /// <param name="index">The case, 0 to 9.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public async Task Refusals_WriteNothing(int index)
    {
        using var install = RefusalInstall(index);
        var (entry, cell, facing) = RefusalArguments(index);

        var (exitCode, output) = await Run(install.Root, entry, cell, facing);

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: " + RefusalText(index, install.Root), output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>
    ///     C6: the parser refuses a facing outside n, e, s and w, a missing <c>--cell</c>, and, in the real command tree,
    ///     a bare <c>--facing</c> or <c>-o</c> followed by another option, each with the root grammar's "requires a value,
    ///     but" error; the complete line parses. Control: an option without <c>Required</c> or without its allowed values
    ///     (no error), or an option that takes the next option as its value (the two bare lines then fail with other
    ///     errors only).
    /// </summary>
    [Fact]
    public void Parse_RefusesAnUnknownFacingAndMissingOptions()
    {
        var command = TravelsScreenCommand.Create();
        Assert.NotEmpty(command.Parse(
            ["export", _work, "--world-entry", Town, "--cell", "9,9", "--facing", "up", "-o", _work]).Errors);
        Assert.NotEmpty(command.Parse(["export", _work, "--world-entry", Town, "--facing", "n", "-o", _work]).Errors);
        Assert.Empty(command.Parse(
            ["export", _work, "--world-entry", Town, "--cell", "9,9", "--facing", "n", "-o", _work]).Errors);

        var cli = Program.CreateCliCommand();
        var bareFacing = cli.Parse(
            ["classic", "screen", "export", _work, "--world-entry", Town, "--cell", "9,9", "--facing", "-o", _work]);
        Assert.Contains(bareFacing.Errors,
            static error => error.Message.Contains("requires a value, but", StringComparison.Ordinal));
        var bareOutput = cli.Parse(
            ["classic", "screen", "export", _work, "--world-entry", Town, "--cell", "9,9", "-o", "--facing", "n"]);
        Assert.Contains(bareOutput.Errors,
            static error => error.Message.Contains("requires a value, but", StringComparison.Ordinal));
        Assert.Empty(cli.Parse(
            ["classic", "screen", "export", _work, "--world-entry", Town, "--cell", "9,9", "--facing", "n", "-o", _work])
            .Errors);
    }

    /// <summary>
    ///     C7: the <c>classic</c> group routes <c>screen export</c> (integrator edit E1). Control: the group without the
    ///     registration line (the parse fails).
    /// </summary>
    [Fact]
    public async Task ClassicCommand_RoutesScreenExport()
    {
        using var install = StormholdInstall(false);
        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["screen", "export", install.Root, "--world-entry", Town, "--cell", "9,9", "--facing", "n", "-o", _work],
            Token);

        Assert.Equal(0, exitCode);
        Assert.Contains("Wrote the view area and its report", output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_work, TownPicture)));
        Assert.True(File.Exists(Path.Combine(_work, TownReport)));
    }

    /// <summary>
    ///     C8: the camp's center facing east names both outputs with <c>e</c> and its report's first line with east (the
    ///     command's facing 2). Control: a facing parser or an output letter that swaps e and w (the outputs would be
    ///     named with <c>w</c>, or the report would say west).
    /// </summary>
    [Fact]
    public async Task Stormhold_FacingEast_NamesTheOutputsAndTheReport()
    {
        using var install = StormholdInstall(false);
        var (exitCode, _) = await Run(install.Root, Town, "9,9", "e");

        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(Path.Combine(_work, "travels_dungeon_1_9_9_e_screen.png")));
        var lines = await ReportLinesAsync("travels_dungeon_1_9_9_e_screen.txt");
        Assert.Equal(
            "Stormhold map 1, cell (9, 9), facing east: the view area of the game's screen, 176 x 156 pixels (x 0 " +
            "to 175, y 0 to 155).", lines[0]);
    }

    /// <summary>
    ///     C9: Dawnstar's town arrival (13, 6) facing west, with the female bandit's three pictures in
    ///     <c>imgfiles.lmp</c>: the cell ahead (12, 6) has bit 32 and is Eustacia's, composed as type 8 with head frame 1
    ///     (TRAVELS-3D S6-slots-dawnstar 7.2, 9.5); the town holds no monster or chest and no other person stands in a
    ///     slot, so the object block is the header and her line, at indices 13 and 14: 29 lines. The install holds no
    ///     object table, which the town's people do not need. Control: the same pictures loose, not in the lump, are
    ///     refused with the store's text and nothing is written (the game's image loader reads the lump).
    /// </summary>
    [Fact]
    public async Task Dawnstar_TownArrival_DrawsEustacia()
    {
        var loose = DawnstarFiles();
        foreach (var (name, width, height) in EustaciaPictures)
        {
            loose[name] = TravelsViewTestPictures.Png(width, height, 0);
        }

        using (var refused = TravelsWorldTestData.WriteDirectory(loose))
        {
            var (refusedExit, refusedOutput) = await Run(refused.Root, Town, "13,6", "w");
            Assert.Equal(1, refusedExit);
            Assert.Contains(
                "Error: Dawnstar draws its objects from ban_fem_body.png, which the install does not hold " +
                "(imgfiles.lmp has no member of that name).", refusedOutput, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(_work));
        }

        using var install = TravelsWorldTestData.WriteDirectory(
            TravelsObjectTestPictures.WithObjectPictures(DawnstarFiles(), TravelsViewGame.Dawnstar, EustaciaPictures));
        var (exitCode, _) = await Run(install.Root, Town, "13,6", "w");

        Assert.Equal(0, exitCode);
        var lines = await ReportLinesAsync("travels_dungeon_1_13_6_w_screen.txt");
        Assert.Equal(29, lines.Length);
        Assert.Equal(
            "Objects as a new game places them, drawn from the game's own pictures by the written slot rules; in " +
            "play monsters move and chests can be emptied. The object slots were compared with the running game " +
            "only in captures of one Dawnstar monster: a figure 36 x 96 at (62, 38), the middle slot's position, " +
            "and, with the monster in the cell ahead, a figure from (43, 48) down to row 155, the near figure's " +
            "place:",
            lines[13]);
        Assert.Equal(
            "- the person ahead (L 0, F 1): Eustacia at cell (12, 6), drawn as monster type 8 with head frame 1: " +
            "ban_fem_body.png frame 0 of 2 at (43, 49); ban_fem_heads.png frame 1 of 3 at (61, 57); " +
            "ban_fem_gloves.png at (43, 129).", lines[14]);
    }

    /// <summary>
    ///     C10: <c>--no-objects</c>, given bare before <c>-o</c>: the camp's center facing north writes its PNG into the
    ///     folder <c>-o</c> names and a 28-line report whose line 13 says the objects were left out and whose line 15
    ///     names them among the layers the picture leaves out; the PNG has the bytes of the export with objects, which
    ///     draws nothing here (no object of the camp stands in a slot, and its people are drawn only straight ahead).
    ///     Control: an option that is ignored gives the 30-line report; one that took <c>-o</c> as its value would
    ///     leave the folder empty. The option's help is read from <c>Resources.resw</c> (integrator edit E1): a missing
    ///     entry gives the key itself as the help, which the first assertion refuses.
    /// </summary>
    [Fact]
    public async Task NoObjects_IsTheWallsReport()
    {
        var export = TravelsScreenCommand.Create().Subcommands.Single(static child => child.Name == "export");
        var help = export.Options.Single(static option => option.Name == "--no-objects").Description;
        Assert.False(string.IsNullOrEmpty(help));
        Assert.DoesNotContain("Cli_TravelsScreenCommand", help, StringComparison.Ordinal);

        using var install = StormholdInstall(false);
        var walls = Path.Combine(_work, "walls");
        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(TravelsScreenCommand.Create(),
            ["export", install.Root, "--world-entry", Town, "--cell", "9,9", "--facing", "n", "--no-objects", "-o", walls],
            Token);

        Assert.Equal(0, exitCode);
        Assert.Contains(Path.Combine(walls, TownReport) + "  report, 28 lines", output, StringComparison.Ordinal);
        var lines = await ReportLinesAsync(Path.Combine("walls", TownReport));
        Assert.Equal(28, lines.Length);
        Assert.Equal(
            "Objects: not drawn (--no-objects); the game draws its monsters, chests and people into this area.",
            lines[13]);
        Assert.Equal("- floor objects, a person ahead and monsters in view (left out: --no-objects);", lines[15]);

        Assert.Equal(0, (await Run(install.Root, Town, "9,9", "n")).ExitCode);
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(_work, TownPicture), Token),
            await File.ReadAllBytesAsync(Path.Combine(walls, TownPicture), Token));
    }

    /// <summary>A Stormhold install's files with its two view pictures, loose.</summary>
    private static Dictionary<string, byte[]> StormholdFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.StormholdFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Stormhold);
    }

    /// <summary>A Dawnstar install's files with its five view pictures in <c>imgfiles.lmp</c>.</summary>
    private static Dictionary<string, byte[]> DawnstarFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Dawnstar);
    }

    /// <summary>A Stormhold install with its pictures, as a JAR or as the unpacked folder.</summary>
    private static TravelsWorldTestData.Install StormholdInstall(bool folder)
    {
        if (folder)
        {
            return TravelsWorldTestData.WriteDirectory(StormholdFiles());
        }

        return TravelsWorldTestData.WriteJar(StormholdFiles());
    }

    /// <summary>The install of a refusal case of C5.</summary>
    private static TravelsWorldTestData.Install RefusalInstall(int index)
    {
        return index switch
        {
            7 => TravelsWorldTestData.WriteDirectory(DawnstarFiles()),
            8 => TravelsWorldTestData.WriteDirectory(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["notes.txt"] = Encoding.ASCII.GetBytes("not a game")
            }),
            9 => TravelsWorldTestData.DawnstarJar(),
            _ => StormholdInstall(false)
        };
    }

    /// <summary>The entry, cell and facing of a refusal case of C5.</summary>
    private static (string Entry, string Cell, string Facing) RefusalArguments(int index)
    {
        return index switch
        {
            0 => ("travels/dungeons", "9,9", "n"),
            1 => ("travels/dungeon/38", "9,9", "n"),
            2 => ("travels/dungeon/02", "9,9", "n"),
            3 => (Town, "9;9", "n"),
            4 => (Town, " ", "n"),
            5 => (Town, "40,0", "n"),
            6 => (Town, "0,0", "n"),
            7 => (Town, "12,6", "n"),
            8 => (Town, "9,9", "n"),
            9 => (Town, "13,6", "w"),
            _ => throw new ArgumentOutOfRangeException(nameof(index), index, "C5 has cases 0 to 9.")
        };
    }

    /// <summary>The exact refusal text of a case of C5 (design 2.11, R1b to R9b).</summary>
    private static string RefusalText(int index, string root)
    {
        return index switch
        {
            0 => "travels/dungeons is the layout of every map; classic screen export draws one map's view: give " +
                 "travels/dungeon/N.",
            1 => "--world-entry takes travels/dungeon/N exactly as the world catalog lists it, N from 1 (the town) to " +
                 "37; travels/dungeon/38 is not one.",
            2 => "--world-entry takes travels/dungeon/N exactly as the world catalog lists it, N from 1 (the town) to " +
                 "37; travels/dungeon/02 is not one.",
            3 => "--cell takes the player's cell as two whole numbers x,y, such as 9,9; 9;9 is not that.",
            4 => "--cell takes the player's cell as two whole numbers x,y, such as 9,9;   is not that.",
            5 => "Cell (40, 0) is outside map 1, which is 19 x 19 cells (x and y from 0 to 18).",
            6 => "The player cannot stand on cell (0, 0) of map 1: it holds rock, and the game refuses a step onto " +
                 "rock, a monster or a person.",
            7 => "The player cannot stand on cell (12, 6) of map 1: it holds a person, and the game refuses a step " +
                 "onto rock, a monster or a person.",
            8 => "A Stormhold or Dawnstar screen reads the game's JAR or the folder it was unpacked into; " + root +
                 " is neither.",
            9 => "Dawnstar draws its view from floor3.png, which the install does not hold (imgfiles.lmp has no member " +
                 "of that name).",
            _ => throw new ArgumentOutOfRangeException(nameof(index), index, "C5 has cases 0 to 9.")
        };
    }

    /// <summary>Invokes <c>screen export</c> through the real command action, writing into the test's folder.</summary>
    private Task<(int ExitCode, string Output)> Run(string input, string entry, string cell, string facing) =>
        SemanticTes3CommandInvoker.InvokeAsync(TravelsScreenCommand.Create(),
            ["export", input, "--world-entry", entry, "--cell", cell, "--facing", facing, "-o", _work], Token);

    /// <summary>The lines of a written report, without the final line feed.</summary>
    private async Task<string[]> ReportLinesAsync(string name)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(_work, name), Token);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        return text[..^1].Split('\n');
    }

    /// <summary>Proves that the export retired its handle on an input file.</summary>
    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
