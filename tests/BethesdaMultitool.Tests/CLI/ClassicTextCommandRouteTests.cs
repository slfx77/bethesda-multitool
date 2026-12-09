using System.Text;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Which route <c>classic text</c> takes for an input, run as the CLI runs it (<see cref="ClassicCommand.Create" />)
///     against a recording console. A single file is read BY NAME (TEMPLATE.DAT, CITYTXT, .INF, TEXT.RSC, BOKnnnnn.TXT,
///     .QRC, .QBN, and Oblivion PSP's GR.ARC, .sdb and String.db, in any case) or, for a Redguard RTX, by its content
///     under any name; a file that is a classic install packaged as one archive (a J2ME JAR the locator detects) takes
///     the route of its unpacked directory, and an Oblivion PSP UMD image is read as its install (the Oblivion PSP
///     routes: <c>ClassicTextOblivionPspTests</c>); any other file is refused with exit 1 and a message naming what is
///     read. Before, every unrecognized name was parsed as a TEMPLATE.DAT: a JAR printed its compressed bytes under
///     that heading and the command exited 0. Every input here is synthetic.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicTextCommandRouteTests : IDisposable
{
    /// <summary>A small Arena string table in TEMPLATE.DAT's grammar: two entries, three values.</summary>
    private const string TableText = "#0000\r\none&\r\n#0042a\r\ntwo&three&\r\n";

    private readonly ClassicContainerFixture _files = new();

    /// <summary>Unsupported data, a nonnumeric overlay, an unrelated lang.dat and a renamed Arena table.</summary>
    public static TheoryData<string, byte[]> UnreadFiles => new()
    {
        { "npcstrings.dat", [0x00, 0x01, 0x00, 0x02, 0x41, 0x42] },
        { "lang_backup.txt", Encoding.ASCII.GetBytes("1 Hello|") },
        { "lang.dat", Encoding.ASCII.GetBytes("[Info]\r\nName=INTL") },
        { "TEMPLATE.BAK", Encoding.Latin1.GetBytes(TableText) }
    };

    /// <summary>Every other single-file name, its bytes and the lines it prints, in order.</summary>
    public static TheoryData<string, byte[], string[]> SingleFiles => new()
    {
        { "LANG_3.DAT", [0, 1, 0, 7, 0, 3, 65, 0xC0, 0x80], ["Lang3_7", "A\\u0000", "1 entry shown."] },
        { "lang_1.dat", [0, 1, 0xFF, 0xFF, 0, 1, 65], ["Lang1__1", "A", "1 entry shown."] },
        { "lang.dat", [0, 1, 0, 7, 0, 1, 65], ["Lang0_1", "A", "1 entry shown."] },
        { "TEST.INF", ArenaSceneTestData.Inf(), ["TEST.INF", "*TEXT 0", "Hello"] },
        {
            "TEXT.RSC", DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("hello there"))),
            ["TEXT.RSC", "#1000 1 variant(s)", "hello there"]
        },
        {
            "BOK00001.TXT",
            DaggerfallTextFixture.Book("T", "A", "", 1, 1, DaggerfallTextFixture.Page("x")),
            ["BOK00001.TXT", "by A, 1 page(s)", "page 1", "x"]
        },
        {
            "TESTQ000.QRC", DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("quest text"))),
            ["TESTQ000 1 message(s), 0-byte QBN", "#1000", "quest text"]
        },
        {
            "TEST0001.QBN", QuestProgram(),
            [
                "QBN TEST0001: ", "560 bytes, header flags 0x01, symbol table at 506 (1 entries)",
                "operand counts: baked 1.07 table (1.07, 88 opcodes)"
            ]
        },
        {
            "ENGDEMO.RTX",
            RedguardRtxFileTests.Build(("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH"))),
            ["ENGDEMO.RTX", "1 records, 0 voiced", "xtor", "EXAMINE TORCH"]
        }
    };

    /// <inheritdoc />
    public void Dispose()
    {
        _files.Dispose();
    }

    /// <summary>
    ///     A JAR the locator detects as a Travels install is refused exactly as the directory it unpacks to: the same
    ///     "does not read {game} yet" error line, exit 1. Near miss: reading the JAR as a TEMPLATE.DAT (exit 0,
    ///     <c>value(s)</c> and <c>shown.</c> in the output, as before), or refusing it by name (an error line that
    ///     differs from the directory's).
    /// </summary>
    [Theory]
    [InlineData("Stormhold")]
    [InlineData("Dawnstar")]
    public async Task AJarTheLocatorDetects_IsRefusedAsItsUnpackedDirectoryIs(string game)
    {
        var (jar, directory) = Installs(game);
        using (jar)
        using (directory)
        {
            var (jarExit, jarText) = await RunAsync(jar.Root);
            var (directoryExit, directoryText) = await RunAsync(directory.Root);

            Assert.Equal(1, jarExit);
            Assert.Equal(1, directoryExit);
            foreach (var text in new[] { jarText, directoryText })
            {
                Assert.Contains($"'classic text' does not read {game} yet", text, StringComparison.Ordinal);
                Assert.Contains("Arena, Daggerfall, Redguard, Shadowkey, Oblivion mobile, Oblivion PSP, Fallout and Fallout 2 are supported today.",
                    text, StringComparison.Ordinal);
            }

            Assert.Equal(ErrorLine(directoryText), ErrorLine(jarText));
            Assert.DoesNotContain("value(s)", jarText, StringComparison.Ordinal);
            Assert.DoesNotContain("shown.", jarText, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     An archive whose entries carry the install markers of Arena, Daggerfall, Redguard or Fallout 2 is told to pass
    ///     the directory: those games are read from an install directory (Fallout 2 through the mount of its root's
    ///     DATs). Near miss: a guard that names fewer games, which lets the archive path into that game's directory
    ///     reader (for Daggerfall and Redguard the header, then <c>0 entries shown.</c> with exit 0; for Arena and
    ///     Fallout 2 the same or an IO error).
    /// </summary>
    [Theory]
    [InlineData("Arena", new[] { "GLOBAL.BSA", "TEMPLATE.DAT" })]
    [InlineData("Daggerfall", new[] { "ARENA2/ARCH3D.BSA", "ARENA2/MAPS.BSA" })]
    [InlineData("Redguard", new[] { "WORLD.INI", "ENGLISH.RTX" })]
    [InlineData("Fallout2", new[] { "master.dat", "critter.dat", "FALLOUT2.EXE" })]
    public async Task AnArchiveOfAGameReadFromItsDirectory_IsToldToPassTheDirectory(string game, string[] markers)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var marker in markers)
        {
            files[marker] = [0x01];
        }

        using var jar = TravelsWorldTestData.WriteJar(files);

        var (exitCode, text) = await RunAsync(jar.Root);

        Assert.Equal(1, exitCode);
        Assert.Contains($"'classic text' reads {game} from its install directory", text, StringComparison.Ordinal);
        Assert.Contains("Extract it and pass the directory.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("shown.", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Redguard install directory reads its <c>ENGLISH.RTX</c> from the install root (Redguard's loose root is the
    ///     root itself). Near miss: joining the empty loose root as a prefix (<c>\ENGLISH.RTX</c>, which Windows takes as
    ///     the drive root), which prints the header, then <c>0 entries shown.</c>, and exits 0.
    /// </summary>
    [Fact]
    public async Task ARedguardInstallDirectory_ReadsItsEnglishRtx()
    {
        using var install = TravelsWorldTestData.WriteDirectory(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["WORLD.INI"] = [0x01],
            ["ENGLISH.RTX"] = RedguardRtxFileTests.Build(("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH")))
        });

        var (exitCode, text) = await RunAsync(install.Root);

        Assert.Equal(0, exitCode);
        var header = text.Split('\n').Select(static line => line.TrimEnd('\r'))
            .First(static line => line.Length > 0);
        Assert.StartsWith("Redguard ", header, StringComparison.Ordinal);
        AssertInOrder(text, "ENGLISH.RTX", "1 records, 0 voiced", "xtor", "EXAMINE TORCH", "1 entry shown.");
        Assert.DoesNotContain("Error:", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The 1998 demo's game folder (WORLD.INI, a SYSTEM.INI naming ENGDEMO.RTX, and ENGDEMO.RTX) is a Redguard
    ///     install and reads the database its SYSTEM.INI names, also when an ENGLISH.RTX whose line differs lies beside
    ///     it. Near misses: the base install markers (WORLD.INI and ENGLISH.RTX only) make the demo folder nobody's
    ///     install (exit 1); the retail name hard-coded prints "0 entries shown." with exit 0 on the demo folder, and
    ///     the decoy's line beside an ENGLISH.RTX.
    /// </summary>
    /// <param name="decoy">Whether an ENGLISH.RTX with another line lies beside the demo's database.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARedguardDemoDirectory_ReadsTheDatabaseItsSystemIniNames(bool decoy)
    {
        const string systemIni = "[screen]\r\nsmk_interlace=1\r\n[system]\r\nrtx_filename=ENGDEMO.RTX\r\n";
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["WORLD.INI"] = [0x01],
            ["SYSTEM.INI"] = Encoding.ASCII.GetBytes(systemIni),
            ["ENGDEMO.RTX"] = RedguardRtxFileTests.Build(("xtor", RedguardRtxFileTests.Payload("EXAMINE TORCH")))
        };
        if (decoy)
        {
            files["ENGLISH.RTX"] = RedguardRtxFileTests.Build(("xdec", RedguardRtxFileTests.Payload("DECOY LINE")));
        }

        using var install = TravelsWorldTestData.WriteDirectory(files);

        var (exitCode, text) = await RunAsync(install.Root);

        Assert.Equal(0, exitCode);
        var header = text.Split('\n').Select(static line => line.TrimEnd('\r'))
            .First(static line => line.Length > 0);
        Assert.StartsWith("Redguard ", header, StringComparison.Ordinal);
        AssertInOrder(text, "ENGDEMO.RTX", "1 records, 0 voiced", "xtor", "EXAMINE TORCH", "1 entry shown.");
        Assert.DoesNotContain("DECOY LINE", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ENGLISH.RTX", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error:", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A supported install directory is read as before: the TEMPLATE.DAT pass (2 entries), then the archived .INF
    ///     deciphered (1 entry), 3 in all. Near miss: the file-only refusal firing for a directory (exit 1, "reads Arena
    ///     from its install directory"), or the restructured branch skipping the INF pass (2 entries).
    /// </summary>
    [Fact]
    public async Task ASupportedInstallDirectory_IsReadAsBefore()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        install.Write("TEMPLATE.DAT", Encoding.Latin1.GetBytes(ArenaDiscTestData.TemplateText));

        var (exitCode, text) = await RunAsync(install.Root);

        Assert.Equal(0, exitCode);
        var header = text.Split('\n').Select(static line => line.TrimEnd('\r'))
            .First(static line => line.Length > 0);
        Assert.StartsWith("Arena ", header, StringComparison.Ordinal);
        Assert.Contains(install.Root, header, StringComparison.Ordinal);
        AssertInOrder(text, "TEMPLATE.DAT", "#0000a 1 value(s)", "temperate", "#0042 2 value(s)", "first", "second",
            "TEST.INF", "*TEXT 0", "Hello", "3 entries shown.");
        Assert.DoesNotContain("Error:", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A file whose name no reader takes is refused by name, and the message lists what is read. Near miss: sniffing
    ///     the content (the <c>TEMPLATE.BAK</c> row holds a valid table and would print <c>#0000 1 value(s)</c>, exit 0).
    /// </summary>
    [Theory]
    [MemberData(nameof(UnreadFiles))]
    public async Task AFileNoReaderTakes_IsRefusedByName(string fileName, byte[] bytes)
    {
        var path = _files.WriteLoose(fileName, bytes);

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(1, exitCode);
        Assert.Contains($"'classic text' does not read '{fileName}'", text, StringComparison.Ordinal);
        foreach (var named in new[]
                 {
                     "TEMPLATE.DAT", "CITYTXT", ".INF", "TEXT.RSC", "BOKnnnnn.TXT", ".QRC", ".QBN", ".RTX", "GR.ARC",
                     ".sdb", "String.db"
                 })
        {
            Assert.Contains(named, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("value(s)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("shown.", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A JAR the locator does not detect (no profile's markers among its entries) is refused by name. Near miss:
    ///     treating every PKZIP as an install.
    /// </summary>
    [Fact]
    public async Task AJarThatIsNoInstall_IsRefusedByName()
    {
        using var jar = TravelsWorldTestData.WriteJar(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["Elektra.class"] = [0x50, 0x48],
            ["map.lmp"] = [0x50, 0x48]
        });

        var (exitCode, text) = await RunAsync(jar.Root);

        Assert.Equal(1, exitCode);
        Assert.Contains("'classic text' does not read '" + Path.GetFileName(jar.Root) + "'", text,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The two Arena string tables are read by name in any case and print as before, under the printer's heading
    ///     <c>TEMPLATE.DAT</c>. Near miss: an ordinal name comparison (the lower-case rows refused), or the CITYTXT rule
    ///     dropped.
    /// </summary>
    [Theory]
    [InlineData("TEMPLATE.DAT")]
    [InlineData("template.dat")]
    [InlineData("CITYTXT")]
    [InlineData("citytxt")]
    public async Task TheArenaStringTables_AreReadByNameInAnyCase(string fileName)
    {
        var path = _files.WriteLoose(fileName, Encoding.Latin1.GetBytes(TableText));

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(0, exitCode);
        AssertInOrder(text, "TEMPLATE.DAT", "#0000 1 value(s)", "one", "#0042a 2 value(s)", "two", "three",
            "2 entries shown.");
    }

    /// <summary>
    ///     Every other single-file name still reaches its reader, the RTX by its content under a name other than
    ///     ENGLISH.RTX. Near miss: a refusal placed ahead of the name chain or of the RTX content probe; a slip in the
    ///     <c>.QBN</c> branch (the QBN row refused).
    /// </summary>
    [Theory]
    [MemberData(nameof(SingleFiles))]
    public async Task EveryOtherSingleFileName_StillReachesItsReader(string fileName, byte[] bytes, string[] expected)
    {
        var path = _files.WriteLoose(fileName, bytes);

        var (exitCode, text) = await RunAsync(path);

        Assert.Equal(0, exitCode);
        AssertInOrder(text, expected);
        Assert.EndsWith("1 entry shown.", text.TrimEnd(), StringComparison.Ordinal);
        Assert.DoesNotContain("does not read", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The refusal reaches the process: the shipped exe exits 1 on a Stormhold JAR. Near miss: an action that prints
    ///     the refusal and still returns 0 to the process.
    /// </summary>
    [Fact]
    public async Task AJar_ThroughTheShippedExe_ExitsOne()
    {
        using var jar = TravelsWorldTestData.StormholdJar();

        var result = await CliExeRunner.RunAsync(["classic", "text", jar.Root], TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode == 1, result.Describe());
        Assert.Contains("'classic text' does not read Stormhold yet", Flat(result.StandardOutput),
            StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>The JAR and the directory of one synthetic Travels install.</summary>
    private static (TravelsWorldTestData.Install Jar, TravelsWorldTestData.Install Directory) Installs(string game)
    {
        switch (game)
        {
            case "Stormhold":
                return (TravelsWorldTestData.StormholdJar(), TravelsWorldTestData.StormholdDirectory());
            case "Dawnstar":
                return (TravelsWorldTestData.DawnstarJar(), TravelsWorldTestData.DawnstarDirectory());
            default:
                throw new ArgumentOutOfRangeException(nameof(game), game, "No synthetic install for this game.");
        }
    }

    [Fact]
    public async Task OblivionMobile_JarAndDirectoryUseTheSameTablesAndRecordsKeys()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["eso.ver"] = [0x31],
            ["startup.scr"] = [0x31],
            ["lang_0.txt"] = Encoding.Latin1.GetBytes("7 Café|"),
            ["lang_2.txt"] = Encoding.Latin1.GetBytes("7 [Chapter]|"),
            ["lang_notes.txt"] = [0xFF],
            ["lang_0.dat"] = [0],
            ["lang.dat"] = [0]
        };
        using var jar = TravelsWorldTestData.WriteJar(files);
        using var directory = TravelsWorldTestData.WriteDirectory(files);
        foreach (var root in new[] { jar.Root, directory.Root })
        {
            var (exit, text) = await RunAsync(root, "--source", "text");
            Assert.Equal(0, exit);
            AssertInOrder(text, "Lang0_7", "Café", "Lang2_7", "[Chapter]", "2 entries shown.");
            var (filteredExit, filtered) = await RunAsync(root, "--filter", "lang2_7", "--limit", "1");
            Assert.Equal(0, filteredExit);
            Assert.DoesNotContain("Café", filtered, StringComparison.Ordinal);
            AssertInOrder(filtered, "[Chapter]", "1 entry shown.");
        }
    }

    /// <summary>The quest program of <c>DaggerfallQbnDumpWriterTests</c>: five sections and one symbol.</summary>
    private static byte[] QuestProgram()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 4, -1, Hash("prize")), Item(1, 0x02, -1, -1, Hash("other"))],
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("nobody"))],
            [DaggerfallQbnSection.Place] = [Place(0, 2, 0, 17, 0, Hash("castfort"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0")), State(1, true, 7, Hash("s1"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(29, 4, -1, Absent(9), Reference(9, 0), Reference(9, 1), Immediate(1000)),
                ActionRecord(51, 1, 1000, Reference(9, 0)),
                ActionRecord(7, 2, -1, Reference(9, 0), Reference(9, 1), Reference(9, 0), Absent(9, -2), Immediate(5)),
                ActionRecord(28, 2, -1, Reference(9, 1), Reference(3, 0))
            ]
        };
        return Build(sections, [Symbol("gold", 0, 0)]);
    }

    private static Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), ["text", .. arguments],
            TestContext.Current.CancellationToken);
    }

    /// <summary>The single output line that starts with <c>Error:</c>.</summary>
    private static string ErrorLine(string text)
    {
        return Assert.Single(text.Split('\n').Select(static line => line.TrimEnd('\r')),
            static line => line.StartsWith("Error:", StringComparison.Ordinal));
    }

    /// <summary>Asserts that each part occurs in <paramref name="text" />, each after the one before it.</summary>
    private static void AssertInOrder(string text, params string[] parts)
    {
        var from = 0;
        foreach (var part in parts)
        {
            var at = text.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{part}' does not follow position {from} in:\n{text}");
            from = at + part.Length;
        }
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
