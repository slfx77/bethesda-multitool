using System.Text;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Classic;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic text</c> on a Fallout or Fallout 2 install (F12-TEXT), run as the CLI runs it
///     (<see cref="ClassicCommand.Create" />) against a recording console. Before, the game switch's default arm refused
///     both with "does not read Fallout2 yet" and exit 1. The installs are synthetic: the three install markers as empty
///     files (the empty DATs mount as empty layers) and the message files loose in the data folder, which the mount
///     reads first: DIALOG\Twin.MSG (FalloutRecordFixtures.TwinMessages, then 103 whose text spans two stored lines),
///     GAME\Stuff.MSG, and two files that are no message files of a folder: DIALOG\SUB\Deep.MSG and DIALOG\Notes.TXT.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicTextFalloutTests : IDisposable
{
    private const string Twin = FalloutRecordFixtures.TwinMessages + "\r\n{103}{}{First line\r\n   second line}";

    /// <summary>Every entry the install prints, in order, after its header line.</summary>
    private static readonly string[] Everything =
    [
        @"TEXT\ENGLISH\DIALOG\Twin.MSG  entries: 5; from {data}",
        "  100  One",
        "  101, speech tw_101  Two",
        "  100 (2nd)  One again",
        "  102  [laughs] Hi",
        "  103  First line",
        "       second line",
        @"TEXT\ENGLISH\GAME\Stuff.MSG  entries: 1; from {data}",
        "  1  Game text",
        "6 entries shown."
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-fallout-text-{Guid.NewGuid():N}");

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     Each game's install prints its header, then every message file of a folder under TEXT\ENGLISH in path order:
    ///     its path, its entry count and the layer it comes from, then each entry's label (a repeated number's later
    ///     copy "100 (2nd)", a speech field beside the number) and its text, a text's second stored line beneath it.
    ///     Near misses: the old refusal (exit 1); the file lookup (100 once, as "One again"); a recursive listing ("Too
    ///     deep"); the speech field in the text ("[tw_101]"); Markup not escaped ("[laughs]" read as a style, an error).
    /// </summary>
    [Theory]
    [InlineData("Fallout1", "DATA", "MASTER.DAT", "CRITTER.DAT", "FALLOUTW.EXE")]
    [InlineData("Fallout2", "data", "master.dat", "critter.dat", "FALLOUT2.EXE")]
    public async Task AnInstallPrintsEveryEntryOfItsMessageFiles(string game, string data, params string[] markers)
    {
        ArgumentNullException.ThrowIfNull(markers);
        WriteInstall(data, markers);

        var (exitCode, text) = await RunAsync(_root);

        Assert.Equal(0, exitCode);
        Assert.StartsWith(game + " ", FirstLine(text), StringComparison.Ordinal);
        AssertInOrder(text, [.. Everything.Select(line => line.Replace("{data}", data, StringComparison.Ordinal))]);
        Assert.DoesNotContain("Too deep", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Not a message file", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error:", text, StringComparison.Ordinal);
    }

    /// <summary>The install's data folder is read as the install (the parent is the root), as for Daggerfall's ARENA2.</summary>
    [Fact]
    public async Task TheDataFolderIsReadAsItsInstall()
    {
        WriteInstall("data", "master.dat", "critter.dat", "FALLOUT2.EXE");

        var (exitCode, text) = await RunAsync(Path.Combine(_root, "data"));

        Assert.Equal(0, exitCode);
        Assert.StartsWith("Fallout2 ", FirstLine(text), StringComparison.Ordinal);
        Assert.EndsWith("6 entries shown.", text.TrimEnd(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--filter</c> keeps the entries whose label, speech field or text holds it, ignoring case, each under its
    ///     file's header; a file whose path holds it prints every entry. Near misses: a text-only match ("tw_" keeps
    ///     nothing), a case-sensitive one, a header printed for a file none of whose entries is kept.
    /// </summary>
    [Theory]
    [InlineData("TW_", new[] { "Twin.MSG  entries: 5", "  101, speech tw_101  Two", "1 entry shown." }, "Stuff.MSG")]
    [InlineData("2nd", new[] { "Twin.MSG", "  100 (2nd)  One again", "1 entry shown." }, "  100  One")]
    [InlineData("stuff", new[] { "Stuff.MSG  entries: 1", "  1  Game text", "1 entry shown." }, "Twin.MSG")]
    [InlineData("SECOND", new[] { "  103  First line", "       second line", "1 entry shown." }, "  102")]
    public async Task TheFilterKeepsEntriesAndEveryEntryOfAFileItNames(string filter, string[] expected,
        string absent)
    {
        ArgumentNullException.ThrowIfNull(expected);
        WriteInstall("data", "master.dat", "critter.dat", "FALLOUT2.EXE");

        var (exitCode, text) = await RunAsync(_root, "-f", filter);

        Assert.Equal(0, exitCode);
        AssertInOrder(text, expected);
        Assert.DoesNotContain(absent, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--limit</c> stops after N entries, mid-file; <c>--source</c> other than text or all prints none. Near misses:
    ///     a limit counted per file (all of Twin's five), every source treated as text.
    /// </summary>
    [Fact]
    public async Task TheLimitAndTheSourceAreObeyed()
    {
        WriteInstall("data", "master.dat", "critter.dat", "FALLOUT2.EXE");

        var (limitedExit, limited) = await RunAsync(_root, "-l", "2");
        var (booksExit, books) = await RunAsync(_root, "-s", "books");
        var (textExit, onlyText) = await RunAsync(_root, "-s", "text");

        Assert.Equal(0, limitedExit);
        AssertInOrder(limited, "  100  One", "  101, speech tw_101  Two", "2 entries shown.");
        Assert.DoesNotContain("One again", limited, StringComparison.Ordinal);
        Assert.Equal(0, booksExit);
        Assert.DoesNotContain("Twin.MSG", books, StringComparison.Ordinal);
        Assert.EndsWith("0 entries shown.", books.TrimEnd(), StringComparison.Ordinal);
        Assert.Equal(0, textExit);
        Assert.EndsWith("6 entries shown.", onlyText.TrimEnd(), StringComparison.Ordinal);
    }

    /// <summary>Writes the install: the markers as empty files and the message files loose in its data folder.</summary>
    private void WriteInstall(string data, params string[] markers)
    {
        Directory.CreateDirectory(_root);
        foreach (var marker in markers)
        {
            File.WriteAllBytes(Path.Combine(_root, marker), []);
        }

        Write(Path.Combine(data, "TEXT", "ENGLISH", "DIALOG", "Twin.MSG"), Twin);
        Write(Path.Combine(data, "TEXT", "ENGLISH", "GAME", "Stuff.MSG"), "{1}{}{Game text}");
        Write(Path.Combine(data, "TEXT", "ENGLISH", "DIALOG", "SUB", "Deep.MSG"), "{1}{}{Too deep}");
        Write(Path.Combine(data, "TEXT", "ENGLISH", "DIALOG", "Notes.TXT"), "{1}{}{Not a message file}");
    }

    private void Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(text));
    }

    private static Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), ["text", .. arguments],
            TestContext.Current.CancellationToken);
    }

    private static string FirstLine(string text)
    {
        return text.Split('\n').Select(static line => line.TrimEnd('\r')).First(static line => line.Length > 0);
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
}
