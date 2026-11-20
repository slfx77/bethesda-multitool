using System.Text;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The Fallout route of <c>export scripts</c> over a synthetic install: one listing per script (a broken one too,
///     saying why), new files only, and a lone <c>.INT</c> refused before it is read because it does not say its game.
/// </summary>
public sealed class FalloutScriptExportTests
{
    private static readonly string[] ExpectedStems = ["BROKEN", "HELLO"];

    [Fact]
    public void EveryScriptGetsAListingAndExistingFilesAreRefused()
    {
        var hello = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(1).Int(100).Word(0x811E).Return())
            .Build();
        using var files = new MemoryGameFileSystem("memory",
            (@"SCRIPTS\SCRIPTS.LST", Encoding.Latin1.GetBytes("Hello.int ; a greeter # local_vars=0\r\n")),
            (@"SCRIPTS\HELLO.INT", hello),
            (@"SCRIPTS\BROKEN.INT", new byte[10]),
            (@"TEXT\ENGLISH\DIALOG\Hello.MSG", "{100}{}{Well met.}"u8.ToArray()));
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout1, files);
        var directory = Directory.CreateTempSubdirectory("bmt-fallout-scripts-");
        try
        {
            using var errorText = new StringWriter();
            var error = CreateConsole(errorText);
            var scripts = install.ListScripts(TestContext.Current.CancellationToken);
            Assert.Equal(ExpectedStems, scripts.Select(s => s.Stem));

            Assert.True(FalloutScriptExport.TryPlan(scripts, directory.FullName, ".txt", error, out var planned));
            var summary = FalloutScriptExport.Write(install, planned, TestContext.Current.CancellationToken);

            Assert.Equal(2, summary.Files.Count);
            Assert.Equal(1, summary.Unread);
            Assert.Equal(1, summary.Unlisted);
            var listing = File.ReadAllText(Path.Combine(directory.FullName, "HELLO.txt"));
            Assert.StartsWith("; HELLO.INT  Fallout (1997)  opcode table: Fallout (FALLOUTW.EXE 1997)\n", listing,
                StringComparison.Ordinal);
            Assert.Contains("list 1 #100 \"Well met.\"", listing, StringComparison.Ordinal);
            Assert.Contains("not read:", File.ReadAllText(Path.Combine(directory.FullName, "BROKEN.txt")),
                StringComparison.Ordinal);

            // A second run into the same directory writes nothing: new files only.
            Assert.False(FalloutScriptExport.TryPlan(scripts, directory.FullName, ".txt", error, out _));
            Assert.Contains("2 target file(s) already exist", errorText.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ALoneScriptIsRefusedBecauseItDoesNotSayItsGame()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-fallout-lone-");
        try
        {
            var path = Path.Combine(directory.FullName, "KILLIAN.INT");
            await File.WriteAllBytesAsync(path, FalloutScriptFileTests.Basic(), TestContext.Current.CancellationToken);
            using var outputText = new StringWriter();
            using var errorText = new StringWriter();
            using var log = new StringWriter();
            var exit = await ExportScriptsCommand.RunAsync(
                new ExportScriptsCommand.Request
                {
                    InputPath = path,
                    OutputDirectory = Path.Combine(directory.FullName, "out")
                },
                CreateConsole(outputText), CreateConsole(errorText), log, TestContext.Current.CancellationToken);

            Assert.Equal(1, exit);
            Assert.Contains("KILLIAN.INT is a single Fallout script", errorText.ToString(), StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(directory.FullName, "out")));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ADamagedArchiveIsTheCommandsRefusal()
    {
        // A DAT entry that cannot be inflated surfaces as InvalidDataException from a read: the route prints it as
        // its refusal and exits 1, never letting it escape (fix pass S9).
#pragma warning disable CA2000 // DamagedFileSystem owns and disposes the inner file system
        using var files = new DamagedFileSystem(new MemoryGameFileSystem("memory",
            (@"SCRIPTS\HELLO.INT", FalloutScriptFileTests.Basic())));
#pragma warning restore CA2000
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout1, files);
        var directory = Directory.CreateTempSubdirectory("bmt-fallout-damaged-");
        try
        {
            using var outputText = new StringWriter();
            using var errorText = new StringWriter();
            var exit = FalloutScriptExport.Export(install, "root",
                new ExportScriptsCommand.Request { InputPath = "root", OutputDirectory = directory.FullName }, null, [],
                CreateConsole(outputText), CreateConsole(errorText), TestContext.Current.CancellationToken);

            Assert.Equal(1, exit);
            Assert.Contains("Script export failed: the entry is damaged", errorText.ToString(),
                StringComparison.Ordinal);
            Assert.Empty(outputText.ToString());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static IAnsiConsole CreateConsole(StringWriter writer)
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
        });
        console.Profile.Width = 400;
        return console;
    }

    /// <summary>A mount whose script reads fail as a damaged DAT entry does.</summary>
    private sealed class DamagedFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        /// <inheritdoc />
        public string Label => inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => throw new InvalidDataException("the entry is damaged");

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            throw new InvalidDataException("the entry is damaged");

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose()
        {
            inner.Dispose();
        }
    }
}
