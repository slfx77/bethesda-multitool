using System.IO.Compression;
using System.Text;
using BethesdaMultitool.CLI.Commands.Bsa;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The archive subcommands exit 1 when they print an <c>Error</c> line (before, every one exited 0 whatever it
///     printed), an empty file says that it is empty instead of the BSA fallback's end-of-stream text, and
///     <c>inspect</c> and <c>file-compare</c> take the member whose whole path is the name before the first one that
///     contains it. Run as the CLI runs them (<see cref="ArchiveCommand.Create" />) against a recording console, and
///     three of them through the shipped exe so the code is seen reaching the process (the fourth exe test is
///     in <c>ClassicTextCommandRouteTests</c>).
/// </summary>
/// <remarks>
///     <c>help.lmp</c> is a Dawnstar lump of <c>12.h</c> = <c>TWELVE!!</c>, <c>2.h</c> = <c>TWO</c>,
///     <c>droppeditemsin.dat</c> = <c>DROPPED</c>, <c>itemsin.dat</c> = <c>ITEMS</c>, in that order: a directory of
///     (4 + 8) + (3 + 8) + (18 + 8) + (11 + 8) = 68 bytes, payloads at 68, 76, 79 and 86, 91 bytes in all.
///     <c>notes.txt</c> is 16 bytes no probe claims (<c>[zz]notanarchive</c>): through the archive probe chain it gets
///     the chain's last word, which names the file; the three BSA-only commands read it with the BSA reader itself,
///     whose message names the four bytes it read as the magic.
/// </remarks>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ArchiveCommandFailureTests : IDisposable
{
    private const string EmptyMessage = "'empty.lmp' is empty (0 bytes): there is no archive to read.";

    private readonly string _work =
        Path.Combine(Path.GetTempPath(), "bmt-archive-failure-" + Guid.NewGuid().ToString("N"));

    public ArchiveCommandFailureTests()
    {
        Directory.CreateDirectory(_work);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_work))
            {
                Directory.Delete(_work, recursive: true);
            }
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
        catch (UnauthorizedAccessException)
        {
            // As above.
        }
    }

    /// <summary>
    ///     A missing input is an error line and exit 1 in every subcommand. Near miss: the code set only in the catch,
    ///     which is the site the measured failures went through (the not-found line returned before it).
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("info")]
    [InlineData("extract")]
    [InlineData("find")]
    [InlineData("inspect")]
    [InlineData("rawdump")]
    [InlineData("file-compare")]
    [InlineData("convert")]
    [InlineData("validate")]
    [InlineData("compare")]
    public async Task AMissingInput_IsAnErrorLine_AndExitCodeOne(string subcommand)
    {
        var absent = Path.Combine(_work, "absent.bsa");
        var existing = Write("existing.bin", [0x01, 0x02, 0x03, 0x04]);
        var output = Path.Combine(_work, "out");
        string[] arguments = subcommand switch
        {
            "extract" or "convert" => [subcommand, absent, "-o", output],
            "find" or "inspect" => [subcommand, absent, "x"],
            "rawdump" => [subcommand, absent, "0", "16"],
            "file-compare" => [subcommand, absent, "x", existing],
            "compare" => [subcommand, absent, existing],
            _ => [subcommand, absent]
        };

        var (exitCode, text) = await RunAsync(arguments);

        Assert.Equal(1, exitCode);
        var expected = subcommand == "file-compare" ? "Archive file not found: " : "File not found: ";
        Assert.Contains(expected + absent, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A 0-byte file says that it is empty, with exit 1, and extract creates nothing. Near miss: the code without the
    ///     message (the end-of-stream text, as before), or the message with exit 0.
    /// </summary>
    [Theory]
    [InlineData("list", "Error:")]
    [InlineData("info", "Error parsing archive:")]
    [InlineData("extract", "Error:")]
    public async Task AnEmptyFile_SaysSo_AndExitsOne(string subcommand, string label)
    {
        var empty = Write("empty.lmp", []);
        var output = Path.Combine(_work, "out");
        string[] arguments = subcommand == "extract" ? [subcommand, empty, "-o", output] : [subcommand, empty];

        var (exitCode, text) = await RunAsync(arguments);

        Assert.Equal(1, exitCode);
        Assert.Contains(label + " " + EmptyMessage, text, StringComparison.Ordinal);
        Assert.DoesNotContain("beyond the end of the stream", text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output), "extract created its output directory for an empty file.");
    }

    /// <summary>
    ///     The empty-file refusal keeps the exception type the fallback's read threw, so a caller that catches an
    ///     <see cref="EndOfStreamException" /> (or any <see cref="IOException" />) still does. Near miss: throwing an
    ///     <see cref="InvalidDataException" />, which is no <see cref="IOException" />.
    /// </summary>
    [Fact]
    public void OpeningAnEmptyFile_KeepsTheExceptionTypeCallersCatch()
    {
        var empty = Write("empty.lmp", []);

        var exception = Assert.Throws<EndOfStreamException>(() =>
        {
            using var handle = ArchiveReader.Open(empty);
        });

        Assert.Equal(EmptyMessage, exception.Message);
    }

    /// <summary>
    ///     A file no probe claims prints the chain's last word, which names the file, escaped (the square brackets of
    ///     its name are text, not markup), and exits 1. The BSA reader's "Invalid BSA magic" is gone from this path
    ///     (OPEN-WORDS). Near miss: an unescaped print, which reads <c>[zz]</c> as a style; calling every unreadable
    ///     file empty; the BSA fallback's message, as before.
    /// </summary>
    [Fact]
    public async Task ANonArchive_PrintsTheChainsSentenceEscaped_AndExitsOne()
    {
        var notes = Write("notes [zz].txt", "[zz]notanarchive"u8.ToArray());

        var (exitCode, text) = await RunAsync("list", notes);

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: 'notes [zz].txt' does not open as any archive or disc image this app reads.", text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Invalid BSA magic", text, StringComparison.Ordinal);
        Assert.DoesNotContain("is empty", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The three BSA-only commands exit 1 from their catch. Near miss: their catches left at exit 0.
    /// </summary>
    [Theory]
    [InlineData("compare", "Error comparing BSAs:")]
    [InlineData("validate", "Error during validation:")]
    [InlineData("convert", "Error during conversion:")]
    public async Task ANonBsa_InTheBsaOnlyCommands_ExitsOne(string subcommand, string label)
    {
        var notes = Write("notes.txt", "[zz]notanarchive"u8.ToArray());
        var output = Path.Combine(_work, "out");
        string[] arguments = subcommand switch
        {
            "compare" => [subcommand, notes, Write("notes2.txt", "[zz]notanarchive"u8.ToArray())],
            "convert" => [subcommand, notes, "-o", output],
            _ => [subcommand, notes]
        };

        var (exitCode, text) = await RunAsync(arguments);

        Assert.Equal(1, exitCode);
        Assert.Contains(label, text, StringComparison.Ordinal);
        Assert.Contains("got '[zz]'", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A readable lump: every command that reads it exits 0 and prints no error. Near miss: returning 1 on success;
    ///     for extract, a helper that returns its extracted count (4) instead of its failed count (0).
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("info")]
    [InlineData("find")]
    [InlineData("rawdump")]
    [InlineData("extract")]
    public async Task AReadableLump_EveryCommandExitsZero(string subcommand)
    {
        var lump = Write("help.lmp", HelpLump());
        var output = Path.Combine(_work, "out");
        (string[] Arguments, string Expected) row = subcommand switch
        {
            "list" => (new[] { "list", lump }, "Files: 4 (of 4 total)"),
            "info" => (new[] { "info", lump }, "Archive Info"),
            "find" => (new[] { "find", lump, ".h" }, "Found 2 files matching"),
            "rawdump" => (new[] { "rawdump", lump, "0", "16" }, "Raw dump at offset 0x00000000, 16 bytes:"),
            _ => (new[] { "extract", lump, "-o", output }, "Extracted: 4 files")
        };

        var (exitCode, text) = await RunAsync(row.Arguments);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
        Assert.Contains(row.Expected, text, StringComparison.Ordinal);
        if (subcommand == "extract")
        {
            Assert.Equal("TWELVE!!", await ReadAsciiAsync(Path.Combine(output, "12.h")));
            Assert.Equal("TWO", await ReadAsciiAsync(Path.Combine(output, "2.h")));
            Assert.Equal("DROPPED", await ReadAsciiAsync(Path.Combine(output, "droppeditemsin.dat")));
            Assert.Equal("ITEMS", await ReadAsciiAsync(Path.Combine(output, "itemsin.dat")));
        }
    }

    /// <summary>
    ///     A readable Gamebryo BSA takes the BSA path of <c>extract</c> (the one CorpusTool's extractor and every Gamebryo
    ///     user take) and two of the three BSA-only commands read it (convert's 0 is pinned on the cut BSA below): each
    ///     exits 0. Near miss: a BSA helper that returns its succeeded count (2) instead of its failed count (0);
    ///     <c>compare</c> or <c>validate</c> returning 1 on success.
    /// </summary>
    [Theory]
    [InlineData("extract")]
    [InlineData("compare")]
    [InlineData("validate")]
    public async Task AReadableBsa_EveryBsaCommandExitsZero(string subcommand)
    {
        var bsa = WriteBsa("small.bsa");
        var output = Path.Combine(_work, "out");
        (string[] Arguments, string Expected) row = subcommand switch
        {
            "extract" => (new[] { "extract", bsa, "-o", output }, "Extracted: 2 files"),
            "compare" => (new[] { "compare", bsa, bsa }, "BSA headers are structurally identical"),
            _ => (new[] { "validate", bsa }, "Validation ")
        };

        var (exitCode, text) = await RunAsync(row.Arguments);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
        Assert.Contains(row.Expected, text, StringComparison.Ordinal);
        if (subcommand == "extract")
        {
            Assert.Equal("FIRST MEMBER PAYLOAD", await ReadAsciiAsync(Path.Combine(output, "meshes", "one.nif")));
            Assert.Equal("SECOND MEMBER PAYLOAD", await ReadAsciiAsync(Path.Combine(output, "meshes", "two.nif")));
        }
    }

    /// <summary>
    ///     A BSA member that fails makes <c>extract</c> exit 1 on the BSA path too, and its failure line prints the
    ///     extractor's message as text. The BSA is cut one byte short, so the member stored last has a data range past
    ///     the end of the file (BsaExtractor's range check) and the other is still written. Near miss: a BSA path that
    ///     always returns 0; the failure line printed unescaped, whose <c>[0x..+N]</c> is read as a style and throws.
    /// </summary>
    [Fact]
    public async Task Extract_ABsaMemberThatFails_ExitsOne()
    {
        var bsa = WriteBsa("cut.bsa");
        var bytes = await File.ReadAllBytesAsync(bsa, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(bsa, bytes[..^1], TestContext.Current.CancellationToken);
        var output = Path.Combine(_work, "out");

        var (exitCode, text) = await RunAsync("extract", bsa, "-o", output);

        Assert.Equal(1, exitCode);
        Assert.Contains("Extracted: 1 files", text, StringComparison.Ordinal);
        Assert.Contains("Failed: 1 files", text, StringComparison.Ordinal);
        Assert.Contains("lies outside the", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error:", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The same failing member in <c>validate</c> and <c>convert</c>: both print its failure line as text, go on and
    ///     exit 0 (only <c>extract</c> exits 1 for it). Near miss: the failure line printed unescaped, whose
    ///     <c>[0x..+N]</c> throws inside the markup and ends in the catch with exit 1; a <c>return 1</c> after
    ///     <c>convert</c>'s work.
    /// </summary>
    [Theory]
    [InlineData("validate")]
    [InlineData("convert")]
    public async Task ABsaMemberThatFails_InValidateAndConvert_IsPrintedAndExitsZero(string subcommand)
    {
        var bsa = WriteBsa("cut.bsa");
        var bytes = await File.ReadAllBytesAsync(bsa, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(bsa, bytes[..^1], TestContext.Current.CancellationToken);
        var output = Path.Combine(_work, "out");
        (string[] Arguments, string Expected) row = subcommand == "validate"
            ? (new[] { "validate", bsa }, "Round-trip OK for 1/2 files.")
            : (new[] { "convert", bsa, "-o", output, "--no-ddx", "--no-xma", "--no-nif" }, "Conversion complete");

        var (exitCode, text) = await RunAsync(row.Arguments);

        Assert.Equal(0, exitCode);
        Assert.Contains("Failed: 1 files", text, StringComparison.Ordinal);
        Assert.Contains("lies outside the", text, StringComparison.Ordinal);
        Assert.Contains(row.Expected, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
        if (subcommand == "validate")
        {
            Assert.Contains("Validation PARTIAL", text, StringComparison.Ordinal);
        }
        else
        {
            Assert.True(File.Exists(Path.Combine(output, "cut.bsa")), "convert wrote no output BSA.");
        }
    }

    /// <summary>
    ///     A filter that selects nothing is no error: exit 0, the yellow line, and no output directory. Near miss: a
    ///     <c>return 1</c> at that return (the documented "Still 0" exit).
    /// </summary>
    [Fact]
    public async Task Extract_AFilterThatSelectsNothing_ExitsZero()
    {
        var lump = Write("help.lmp", HelpLump());
        var output = Path.Combine(_work, "out");

        var (exitCode, text) = await RunAsync("extract", lump, "-o", output, "-f", "zzz");

        Assert.Equal(0, exitCode);
        Assert.Contains("No files match the filter criteria.", text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output), "extract created its output directory for an empty selection.");
    }

    /// <summary>
    ///     A content mismatch is a verdict, not an error: <c>file-compare</c> exits 0. Near miss: a <c>return 1</c> at
    ///     the end of <c>RunFileCompare</c> (the documented "Still 0" exit).
    /// </summary>
    [Fact]
    public async Task FileCompare_AContentMismatch_ExitsZero()
    {
        var lump = Write("help.lmp", HelpLump());
        var loose = Write("twx.bin", Encoding.ASCII.GetBytes("TWX"));

        var (exitCode, text) = await RunAsync("file-compare", lump, "2.h", loose);

        Assert.Equal(0, exitCode);
        Assert.Contains("CONTENT MISMATCH", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The BA2 notes of the three BSA-only commands are notes, not errors: exit 0. <c>Ba2Parser.IsBa2File</c> needs
    ///     only the four bytes <c>BTDX</c>. Near miss: a <c>return 1</c> at any of the three note returns.
    /// </summary>
    [Theory]
    [InlineData("compare")]
    [InlineData("validate")]
    [InlineData("convert")]
    public async Task ABa2_InTheBsaOnlyCommands_IsANote_AndExitsZero(string subcommand)
    {
        var ba2 = Write("tiny.ba2", "BTDX"u8.ToArray());
        var output = Path.Combine(_work, "out");
        string[] arguments = subcommand switch
        {
            "compare" => [subcommand, ba2, ba2],
            "convert" => [subcommand, ba2, "-o", output],
            _ => [subcommand, ba2]
        };

        var (exitCode, text) = await RunAsync(arguments);

        Assert.Equal(0, exitCode);
        Assert.Contains("Note:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
    }

    /// <summary>An offset past the end of the file is an error line, exit 1. Near miss: that site left at exit 0.</summary>
    [Fact]
    public async Task RawDump_AnOffsetPastTheEnd_ExitsOne()
    {
        var lump = Write("help.lmp", HelpLump());

        var (exitCode, text) = await RunAsync("rawdump", lump, "1000", "16");

        Assert.Equal(1, exitCode);
        Assert.Contains("Error: Offset 0x000003E8 is beyond file size 91", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The whole path first (any case, either slash), and only then the first path containing the name, in listing
    ///     order. Near miss: the substring rule first (<c>2.h</c> gives <c>12.h</c>, <c>dir\b.txt</c> gives
    ///     <c>xdir\b.txt</c>), or the exact rule alone (<c>.h</c> gives null).
    /// </summary>
    [Fact]
    public void FindMember_PrefersTheWholePath_ThenTheFirstSubstring()
    {
        var twelve = Entry("12.h");
        var two = Entry("2.h");
        var nested = Entry(@"xdir\b.txt");
        var exact = Entry(@"dir\b.txt");
        IReadOnlyList<ArchiveEntry> files = [twelve, two, nested, exact];

        Assert.Same(two, BsaFindCommand.FindMember(files, "2.h"));
        Assert.Same(two, BsaFindCommand.FindMember(files, "2.H"));
        Assert.Same(exact, BsaFindCommand.FindMember(files, @"dir\b.txt"));
        Assert.Same(exact, BsaFindCommand.FindMember(files, "dir/b.txt"));
        Assert.Same(twelve, BsaFindCommand.FindMember(files, ".h"));
        Assert.Null(BsaFindCommand.FindMember(files, "nothing"));
    }

    /// <summary>
    ///     The exact pass compares the WHOLE path, never the file name: in a foldered archive a bare file name still takes
    ///     the substring rule (the stated limit), and the folder path addresses the member. Near miss: an exact pass on
    ///     <see cref="ArchiveEntry.Name" />, which answers <c>com\b.class</c> for <c>b.class</c>.
    /// </summary>
    [Fact]
    public void FindMember_ComparesTheWholePath_NotTheFileName()
    {
        var longer = Entry(@"com\ab.class");
        var shorter = Entry(@"com\b.class");
        IReadOnlyList<ArchiveEntry> files = [longer, shorter];

        Assert.Same(longer, BsaFindCommand.FindMember(files, "b.class"));
        Assert.Same(shorter, BsaFindCommand.FindMember(files, "com/b.class"));
    }

    /// <summary>
    ///     Of two members with the same path the first in listing order answers, as the command always did (the reason
    ///     <c>ArchiveHandle.FindEntry</c>, which keeps the last, is not reused). Near miss: a last-wins lookup.
    /// </summary>
    [Fact]
    public void FindMember_TwoEqualPaths_AnswerTheFirst()
    {
        var first = Entry("dup.txt", offset: 10);
        var second = Entry("dup.txt", offset: 20);
        IReadOnlyList<ArchiveEntry> files = [first, second];

        Assert.Same(first, BsaFindCommand.FindMember(files, "dup.txt"));
        Assert.Same(first, BsaFindCommand.FindMember(files, "DUP.TXT"));
    }

    /// <summary>
    ///     <c>inspect</c> answers the member named exactly: its offset and its bytes. Near miss: the old rule, which
    ///     answered <c>12.h</c> at 68 and <c>droppeditemsin.dat</c> at 79.
    /// </summary>
    [Theory]
    [InlineData("2.h", "0x0000004C (76)", "54 57 4F", "TWELVE")]
    [InlineData("itemsin.dat", "0x00000056 (86)", "49 54 45 4D 53", "DROPPED")]
    [InlineData("ITEMSIN.DAT", "0x00000056 (86)", "49 54 45 4D 53", "DROPPED")]
    public async Task Inspect_AnswersTheMemberNamedExactly(string name, string offset, string hex, string other)
    {
        var lump = Write("help.lmp", HelpLump());

        var (exitCode, text) = await RunAsync("inspect", lump, name);

        Assert.Equal(0, exitCode);
        Assert.Contains(offset, text, StringComparison.Ordinal);
        Assert.Contains(hex, text, StringComparison.Ordinal);
        Assert.DoesNotContain(other, text, StringComparison.Ordinal);
    }

    /// <summary>A name no member equals or contains is an error line, exit 1. Near miss: exit 0 on a miss.</summary>
    [Fact]
    public async Task Inspect_AMemberThatIsNotThere_ExitsOne()
    {
        var lump = Write("help.lmp", HelpLump());

        var (exitCode, text) = await RunAsync("inspect", lump, "absent.xyz");

        Assert.Equal(1, exitCode);
        Assert.Contains("File not found in archive: absent.xyz", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>file-compare</c> addresses the same member <c>inspect</c> does. Near miss: the old contains-only rule
    ///     compares <c>12.h</c> (8 bytes) with the 3-byte file and prints <c>SIZE MISMATCH</c>.
    /// </summary>
    [Fact]
    public async Task FileCompare_AddressesTheMemberNamedExactly()
    {
        var lump = Write("help.lmp", HelpLump());
        var loose = Write("two.bin", Encoding.ASCII.GetBytes("TWO"));

        var (exitCode, text) = await RunAsync("file-compare", lump, "2.h", loose);

        Assert.Equal(0, exitCode);
        Assert.Contains("Extracted file matches archive content exactly", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MISMATCH", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The code reaches the process: the shipped exe exits 1 on an empty lump and prints the message. Near miss: a
    ///     code set in the action and lost before the process exits.
    /// </summary>
    [Fact]
    public async Task AnEmptyLump_ThroughTheShippedExe_ExitsOne()
    {
        var empty = Write("empty.lmp", []);

        var result = await CliExeRunner.RunAsync(["archive", "list", empty], TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode == 1, result.Describe());
        Assert.Contains(EmptyMessage, Flat(result.StandardOutput), StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled", result.StandardError, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>find</c> has no catch: an empty file ends in the runtime's default exception print on stderr, and the
    ///     process exit code is not 0. Measures that limit (the handler's own wording and its exact code are not pinned).
    ///     Near miss: a future catch that prints and returns 0.
    /// </summary>
    [Fact]
    public async Task Find_OnAnEmptyFile_EndsInTheDefaultHandler_ThroughTheShippedExe()
    {
        var empty = Write("empty.lmp", []);

        var result = await CliExeRunner.RunAsync(["archive", "find", empty, "x"], TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode != 0, result.Describe());
        Assert.Contains("is empty (0 bytes)", Flat(result.StandardError), StringComparison.Ordinal);
        Assert.DoesNotContain("Found", Flat(result.StandardOutput), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A member that fails to extract makes <c>archive extract</c> exit 1 while the good members are still written.
    ///     The JAR stores three entries; the first byte of the middle payload is flipped after writing, so its CRC-32 no
    ///     longer matches. Near miss: counting only open failures; a code taken from the extracted count.
    /// </summary>
    [Fact]
    public async Task Extract_AMemberThatFails_ExitsOne_ThroughTheShippedExe()
    {
        var jar = Path.Combine(_work, "three.jar");
        WriteStoredJar(jar, ("good1.txt", "GOODGOOD"), ("bad.txt", "BADBADBA"), ("good2.txt", "FINEFINE"));

        var bytes = await File.ReadAllBytesAsync(jar, TestContext.Current.CancellationToken);
        var at = SingleOccurrence(bytes, Encoding.ASCII.GetBytes("BADBADBA"));
        bytes[at] ^= 0xFF;
        await File.WriteAllBytesAsync(jar, bytes, TestContext.Current.CancellationToken);
        var output = Path.Combine(_work, "extracted");

        var result = await CliExeRunner.RunAsync(["archive", "extract", jar, "-o", output],
            TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode == 1, result.Describe());
        var text = Flat(result.StandardOutput);
        Assert.Contains("Failed: bad.txt", text, StringComparison.Ordinal);
        Assert.Contains("mismatch", text, StringComparison.Ordinal);
        Assert.Contains("Extracted: 2 files", text, StringComparison.Ordinal);
        Assert.Contains("Failed: 1 files", text, StringComparison.Ordinal);
        Assert.Equal("GOODGOOD", await ReadAsciiAsync(Path.Combine(output, "good1.txt")));
        Assert.Equal("FINEFINE", await ReadAsciiAsync(Path.Combine(output, "good2.txt")));
        Assert.False(File.Exists(Path.Combine(output, "bad.txt")), "The member that failed was written.");
    }

    /// <summary>
    ///     A file name holding square brackets, as the retail Arena floppy images' "(Disk 1) [!].ima" do, is printed as
    ///     text: list, info and extract exit 0 and print the name (extract also an output path with brackets). Against
    ///     HEAD cfa1c38e5 each of the three fails: the name went to Spectre as markup, "[!]" is no style, and the
    ///     command printed its Error line and exited 1. Near miss: an escape at one of the sites only.
    /// </summary>
    [Theory]
    [InlineData("list")]
    [InlineData("info")]
    [InlineData("extract")]
    public async Task ABracketedFileName_IsPrintedAsText_AndExitsZero(string subcommand)
    {
        var lump = Write("help (Disk 1) [!].lmp", HelpLump());
        var output = Path.Combine(_work, "out [!]");
        string[] arguments = subcommand == "extract" ? ["extract", lump, "-o", output] : [subcommand, lump];

        var (exitCode, text) = await RunAsync(arguments);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Error", text, StringComparison.Ordinal);
        Assert.Contains("help (Disk 1) [!].lmp", text, StringComparison.Ordinal);
        if (subcommand == "extract")
        {
            Assert.Equal("TWO", await ReadAsciiAsync(Path.Combine(output, "2.h")));
        }
    }

    /// <summary><c>help.lmp</c> (see the class remarks).</summary>
    private static byte[] HelpLump()
    {
        return TravelsWorldTestData.Lump(
        [
            ("12.h", Encoding.ASCII.GetBytes("TWELVE!!")),
            ("2.h", Encoding.ASCII.GetBytes("TWO")),
            ("droppeditemsin.dat", Encoding.ASCII.GetBytes("DROPPED")),
            ("itemsin.dat", Encoding.ASCII.GetBytes("ITEMS"))
        ]);
    }

    /// <summary>
    ///     Where <paramref name="needle" /> occurs in <paramref name="haystack" />, asserting that it occurs exactly once:
    ///     a payload stored as written (no compression), so flipping that byte damages that member and no other.
    /// </summary>
    private static int SingleOccurrence(byte[] haystack, byte[] needle)
    {
        ReadOnlySpan<byte> whole = haystack;
        ReadOnlySpan<byte> value = needle;
        var at = whole.IndexOf(value);
        Assert.True(at >= 0, "The payload is not stored as written.");
        Assert.Equal(-1, whole[(at + 1)..].IndexOf(value));
        return at;
    }

    /// <summary>A listing entry: the folder and the file name split at the last backslash, as the backends list them.</summary>
    private static ArchiveEntry Entry(string path, long offset = 0)
    {
        var separator = path.LastIndexOf('\\');
        var folder = separator >= 0 ? path[..separator] : "";
        var name = path[(separator + 1)..];
        return new ArchiveEntry(path, folder, name, Path.GetExtension(name), 0, offset, false, new object());
    }

    /// <summary>
    ///     Writes a JAR whose members are STORED (no compression), so each payload sits in the file as written. A
    ///     synchronous helper: the async test that calls it is no place for the synchronous ZIP calls (CA1849).
    /// </summary>
    private static void WriteStoredJar(string path, params (string Name, string Payload)[] members)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, payload) in members)
        {
            using var stream = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
            stream.Write(Encoding.ASCII.GetBytes(payload));
        }
    }

    /// <summary>
    ///     Writes a Gamebryo BSA with the production writer (two zlib-compressed members under <c>meshes</c>, the
    ///     shape of <c>MeshArchiveSetTests.WriteBsa</c>) and returns its path.
    /// </summary>
    private string WriteBsa(string fileName)
    {
        var path = Path.Combine(_work, fileName);
        (string Path, byte[] Data)[] files =
        [
            (@"meshes\one.nif", Encoding.ASCII.GetBytes("FIRST MEMBER PAYLOAD")),
            (@"meshes\two.nif", Encoding.ASCII.GetBytes("SECOND MEMBER PAYLOAD"))
        ];
        using var writer = BsaWriter.CreateWithAutoFlags(files.Select(static f => f.Path));
        foreach (var file in files)
        {
            writer.AddFile(file.Path, file.Data);
        }

        writer.Write(path);
        return path;
    }

    private string Write(string fileName, byte[] bytes)
    {
        var path = Path.Combine(_work, fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static async Task<string> ReadAsciiAsync(string path)
    {
        return Encoding.ASCII.GetString(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    private static Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ArchiveCommand.Create(), arguments,
            TestContext.Current.CancellationToken);
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
