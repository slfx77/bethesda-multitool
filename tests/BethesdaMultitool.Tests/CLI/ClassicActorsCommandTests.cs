using System.Text;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic actors export</c> over a synthetic Dawnstar folder, run in process through the real command action.
/// </summary>
/// <remarks>
///     <para>
///         <b>The install.</b> Dawnstar's markers (<c>ESGame.class</c>, <c>datfiles.lmp</c>, <c>imgfiles.lmp</c>), its
///         lump holding one <c>monstersin.dat</c>: <see cref="TravelsObjectTestData.Monsters" /> with one type, "M1",
///         whose stat byte 14 is 101, and its column 0 (the Id, byte 8 of the file: a 4-byte count, then the name as a
///         2-byte length and 2 bytes) set to 1, because the record source refuses a row whose Id is 0 (its row ordinal is
///         the Id less 1). <c>charin.dat</c> is left out (Dawnstar's markers do not need it, and a placeholder does not
///         parse). The bandit's four pictures are lump members written by <see cref="TravelsObjectTestPictures.WithObjectPictures" />:
///         palette PNGs whose pixel (u, v) is entry 1 + u mod 5, transparent where (u + 2 v) mod 7 is 3, entry i being
///         (16 i, 255 - 16 i, 7 i).
///     </para>
///     <para>
///         <b>Expected values</b> (review finding 8, worked by hand from TravelsObjectArt's Dawnstar tables). Type 1: body
///         frame 0 of 2, head frame 0 of 3, no part. The body sheet 4 x 3 gives frames 2 wide at (43, 48): x 43 and 44,
///         y 48 to 50; the head sheet 3 x 2 frames 1 wide at (66, 55): x 66, y 55 and 56. The body's (1, 1) is
///         transparent ((1 + 2) mod 7 = 3), every other pixel used is opaque, so the near PNG is x 43 to 66, y 48 to 56:
///         24 x 9. Its (0, 0) is the body's (0, 0), entry 1: (16, 239, 7, 255); (1, 0) the body's (1, 0), entry 2:
///         (32, 223, 14, 255); (1, 1) transparent; (23, 7) the head's (0, 0), entry 1. The middle and far PNGs are the
///         whole pictures, 2 x 2 and 1 x 1.
///     </para>
/// </remarks>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicActorsCommandTests : IDisposable
{
    private const string Monster = "MONSTER_M1";

    /// <summary>The byte of <c>monstersin.dat</c> that holds the first row's column 0 (4 + 2 + 2).</summary>
    private const int FirstIdByte = 8;

    private static readonly byte[] Placeholder = [0x50, 0x48];

    private static readonly byte[] EntryOne = [16, 239, 7, 255];

    private static readonly byte[] EntryTwo = [32, 223, 14, 255];

    private static readonly byte[] Transparent = [0, 0, 0, 0];

    private static readonly string[] ExpectedFiles =
        ["MONSTER_M1.txt", "MONSTER_M1_far.png", "MONSTER_M1_mid.png", "MONSTER_M1_near.png", "actors.txt"];

    private static readonly (string Name, int Width, int Height)[] BanditPictures =
    [
        ("ban_male_body.png", 4, 3),
        ("ban_male_heads.png", 3, 2),
        ("ban_male_mid.png", 2, 2),
        ("ban_male_far.png", 1, 1)
    ];

    private readonly string _work = Directory.CreateTempSubdirectory("bmt-classic-actors-cli-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_work, recursive: true);

    /// <summary>
    ///     <c>-e MONSTER_M1</c> writes exactly the near, middle and far PNGs, the actor's text and the index, whose one line
    ///     is "MONSTER_M1: drawn"; the near PNG is the cropped figure of the remarks. Controls: body frame 1 ((0, 0) would
    ///     be the body's (2, 0), entry 3: (48, 207, 21, 255)); an uncropped near PNG (176 x 156); a figure on an opaque
    ///     background ((1, 1) opaque).
    /// </summary>
    [Fact]
    public async Task Dawnstar_ExportsOneMonstersPictures()
    {
        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());

        var (exitCode, output) = await Run(install.Root, "-e", Monster);

        Assert.Equal(0, exitCode);
        Assert.Contains("Wrote the actors' pictures", output, StringComparison.Ordinal);
        Assert.Contains("MONSTER_M1: drawn", output, StringComparison.Ordinal);
        Assert.Equal(ExpectedFiles,
            Directory.GetFiles(_work).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal));

        var near = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, "MONSTER_M1_near.png"), Token));
        Assert.Equal((24, 9), (near.Width, near.Height));
        Assert.Equal(EntryOne, Pixel(near.Pixels, near.Width, 0, 0));
        Assert.Equal(EntryTwo, Pixel(near.Pixels, near.Width, 1, 0));
        Assert.Equal(Transparent, Pixel(near.Pixels, near.Width, 1, 1));
        Assert.Equal(EntryOne, Pixel(near.Pixels, near.Width, 23, 7));
        var mid = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, "MONSTER_M1_mid.png"), Token));
        Assert.Equal((2, 2), (mid.Width, mid.Height));
        var far = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, "MONSTER_M1_far.png"), Token));
        Assert.Equal((1, 1), (far.Width, far.Height));

        Assert.Equal("MONSTER_M1: drawn\n", await File.ReadAllTextAsync(Path.Combine(_work, "actors.txt"), Token));
        var bytes = await File.ReadAllBytesAsync(Path.Combine(_work, "MONSTER_M1.txt"), Token);
        Assert.NotEqual(0xEF, bytes[0]);
        var lines = Encoding.UTF8.GetString(bytes).Split('\n');
        Assert.Equal("M1", lines[0]);
        Assert.StartsWith("Near: as Dawnstar draws monster type 1 in the cell straight ahead: ", lines[1],
            StringComparison.Ordinal);
        Assert.Contains("Id (not read by the game): 1", lines);
        Assert.Contains("HitPoints: 101", lines);
    }

    /// <summary>
    ///     A second identical run is refused with the first output's path and changes no file. Control: an export that
    ///     publishes with overwrite on.
    /// </summary>
    [Fact]
    public async Task NeverOverwrites()
    {
        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        Assert.Equal(0, (await Run(install.Root, "-e", Monster)).ExitCode);
        var near = Path.Combine(_work, "MONSTER_M1_near.png");
        var before = await File.ReadAllBytesAsync(near, Token);

        var (exitCode, output) = await Run(install.Root, "-e", Monster);

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: The output exists and is never overwritten: " + near, output, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllBytesAsync(near, Token));
        Assert.Equal(ExpectedFiles.Length, Directory.GetFiles(_work).Length);
    }

    /// <summary>
    ///     Every output path is checked before any file is written: with only actors.txt, the last file the export
    ///     plans, already in the folder, the export is refused with that path, actors.txt keeps its bytes and stays the
    ///     folder's only file. Control: an export that checks each path just before writing it (it would write the three
    ///     PNG files and the actor's text first).
    /// </summary>
    [Fact]
    public async Task AnExistingLastOutput_RefusesBeforeAnyWrite()
    {
        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        var index = Path.Combine(_work, ClassicActorsCommand.IndexName);
        await File.WriteAllBytesAsync(index, Placeholder, Token);

        var (exitCode, output) = await Run(install.Root, "-e", Monster);

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: The output exists and is never overwritten: " + index, output, StringComparison.Ordinal);
        Assert.Equal(Placeholder, await File.ReadAllBytesAsync(index, Token));
        Assert.Equal(index, Assert.Single(Directory.GetFiles(_work)));
    }

    /// <summary>
    ///     An EditorID no actor has is refused with its text and nothing is written. Control: an export of every actor
    ///     when the entry matches none.
    /// </summary>
    [Fact]
    public async Task AnUnknownEntry_IsRefused()
    {
        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());

        var (exitCode, output) = await Run(install.Root, "-e", "MONSTER_X");

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: No actor has the EditorID MONSTER_X.", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>
    ///     In the real command tree a bare <c>-e</c> followed by <c>-o</c> and a missing <c>-o</c> are parse errors; the
    ///     complete line parses. Controls: <c>-o</c> not required; <c>-e</c> taking <c>-o</c> as its value.
    /// </summary>
    [Fact]
    public void Parse_RefusesABareEntryAndAMissingOutput()
    {
        var cli = Program.CreateCliCommand();

        var bareEntry = cli.Parse(["classic", "actors", "export", _work, "-e", "-o", _work]);
        Assert.Contains(bareEntry.Errors,
            static error => error.Message.Contains("requires a value, but", StringComparison.Ordinal));
        Assert.NotEmpty(cli.Parse(["classic", "actors", "export", _work]).Errors);
        Assert.Empty(cli.Parse(["classic", "actors", "export", _work, "-o", _work, "-e", Monster]).Errors);
    }

    /// <summary>
    ///     The <c>classic</c> group routes <c>actors export</c>, and every help text of the command is read from
    ///     <c>Resources.resw</c>: a missing entry gives the key itself as the help, which this refuses. Controls: the
    ///     group without the registration line (the parse fails); a missing resource entry.
    /// </summary>
    [Fact]
    public async Task ClassicCommand_RoutesActorsExport()
    {
        var actors = ClassicActorsCommand.Create();
        var export = actors.Subcommands.Single(static child => child.Name == "export");
        string?[] helps =
        [
            actors.Description,
            export.Description,
            export.Arguments.Single().Description,
            .. export.Options.Select(static option => option.Description)
        ];
        Assert.All(helps, static help =>
        {
            Assert.False(string.IsNullOrEmpty(help));
            Assert.DoesNotContain("Cli_ClassicActorsCommand", help, StringComparison.Ordinal);
        });

        using var install = TravelsWorldTestData.WriteDirectory(DawnstarFiles());
        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["actors", "export", install.Root, "-o", _work, "-e", Monster], Token);

        Assert.Equal(0, exitCode);
        Assert.Contains("Wrote the actors' pictures", output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_work, "actors.txt")));
    }

    /// <summary>The synthetic Dawnstar folder of the remarks.</summary>
    private static Dictionary<string, byte[]> DawnstarFiles()
    {
        var monsters = TravelsObjectTestData.Monsters(1);
        monsters[FirstIdByte] = 1;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["ESGame.class"] = Placeholder,
            ["datfiles.lmp"] = TravelsWorldTestData.Lump([("monstersin.dat", monsters)]),
            ["imgfiles.lmp"] = TravelsWorldTestData.Lump([("icon.png", Placeholder)])
        };
        return TravelsObjectTestPictures.WithObjectPictures(files, TravelsViewGame.Dawnstar, BanditPictures);
    }

    /// <summary>The four bytes of pixel (x, y) of decoded RGBA pixels of a width.</summary>
    private static byte[] Pixel(byte[] pixels, int width, int x, int y)
    {
        var at = 4 * (y * width + x);
        return pixels[at..(at + 4)];
    }

    /// <summary>Invokes <c>export</c> through the real command action, writing into the test's folder.</summary>
    private Task<(int ExitCode, string Output)> Run(string input, params string[] options) =>
        SemanticTes3CommandInvoker.InvokeAsync(ClassicActorsCommand.Create(), ["export", input, "-o", _work, .. options],
            Token);
}
