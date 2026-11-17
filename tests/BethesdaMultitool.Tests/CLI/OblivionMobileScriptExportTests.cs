using System.Globalization;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>export scripts</c> over an Oblivion mobile install (its unpacked folder or its JAR): one listing file per OMSC
///     record, no manifest. The install is the record source tests' synthetic one, written here by its own bytes (the
///     locator's markers eso.ver, startup.scr and lang_0.txt; GameProfiles, the Oblivion mobile row):
///     <list type="bullet">
///         <item>
///             <description>
///                 <c>startup.scr</c>: LOADLANG 3 at 7 (38 00 03), LOADSCR "/child.scr" at 10 (1D, 10, ten bytes), RET at
///                 22; 23 bytes.
///             </description>
///         </item>
///         <item>
///             <description><c>child.scr</c>: MSG lang 42 at 7 (27 F0 2A 00 00 00), RET at 13; 14 bytes.</description>
///         </item>
///         <item>
///             <description>
///                 <c>demo.scr</c>: LOADMAP "demo.jtm" "demo.cml" at 7 (08, 8 + "demo.jtm", 8 + "demo.cml": 19 bytes),
///                 RET at 26; 27 bytes.
///             </description>
///         </item>
///     </list>
///     Every script opens with one label: the count 01, the entry {id 1, offset 7} (01 00 07) and the marker 00 01 01, so
///     label 1's code starts at byte 7 and runs to the end of the file. <c>lang_0.txt</c> holds 7 and 9,
///     <c>lang_3.txt</c> 7 and 42 ("Overlay line"); <c>lang_N.txt</c> makes the build 2006-7-14. Expected lines are worked
///     by hand from these bytes and the listing's format (OblivionMobileScriptListing: offsets right-aligned in 7 columns,
///     two spaces, the mnemonic in 13 columns, the operands); they are not read back from the record.
/// </summary>
public sealed class OblivionMobileScriptExportTests : IDisposable
{
    /// <summary>
    ///     The whole of <c>demo.txt</c>, split at LF: five header lines, the label line (27 - 7 = 20 bytes; label 1 is the
    ///     entry), LOADMAP at 7 and RET at 7 + 19 = 26, then the empty string after the final LF. demo.scr has no LOADLANG
    ///     and nothing LOADSCRs it, so no overlay is in force.
    /// </summary>
    private static readonly string[] DemoLines =
    [
        "; demo.scr: Oblivion mobile byte code, listed by BethesdaMultitool in its own notation.",
        "; The game ships this script as byte code only; no source text exists. Mnemonics and operand names are "
        + "BethesdaMultitool's (docs/formats/reference/travels-mobile.md).",
        "; Build: 2006-7-14 (English).",
        "; Text: lang_0.txt only (no overlay in force); a lang id resolves as the record's Lang fields resolve it, one rule "
        + "for the whole script.",
        "; 27 bytes: 1 label, 0 definition blocks, 2 instructions, 0 dead bytes.",
        "label 1 at 7, 20 bytes; entry: the loader calls label 1",
        "      7  LOADMAP      map=\"demo.jtm\", sprites=\"demo.cml\"",
        "     26  RET",
        ""
    ];

    /// <summary>startup.scr's label line and instruction lines: its own overlay 3 is in force (23 - 7 = 16 bytes).</summary>
    private static readonly string[] StartupLines =
    [
        "label 1 at 7, 16 bytes; entry: the loader calls label 1",
        "      7  LOADLANG     file=\"\" (ignored), table=3 (overlay)",
        "     10  LOADSCR      script=\"/child.scr\"",
        "     22  RET"
    ];

    /// <summary>child.scr's two instruction lines: 42 is not in lang_0.txt, so it comes from the inherited overlay 3.</summary>
    private static readonly string[] ChildLines =
    [
        "      7  MSG          text=lang 42 \"Overlay line\", seconds=0, color=0 (black), position=0 (bottom line, centered)",
        "     13  RET"
    ];

    private static readonly string[] AllListings = ["child.txt", "demo.txt", "startup.txt"];

    private static readonly string[] DemoOnly = ["demo.txt"];

    private static readonly string[] StartupOnly = ["startup.txt"];

    private static readonly string[] ListExtension = ["child.lst", "demo.lst", "startup.lst"];

    /// <summary>child.scr's code: MSG with the text reference F0 2A (lang 42), seconds, color and position 0; RET.</summary>
    private static readonly byte[] ChildCode = [0x27, 0xF0, 0x2A, 0x00, 0x00, 0x00, 0x02];

    private static readonly byte[] Sentinel = [0x73, 0x65, 0x6E, 0x74, 0x69, 0x6E, 0x65, 0x6C];

    /// <summary>"; ", U+4E2D, " ", U+1F600, LF in UTF-8 without a BOM.</summary>
    private static readonly byte[] WideBytes = [0x3B, 0x20, 0xE4, 0xB8, 0xAD, 0x20, 0xF0, 0x9F, 0x98, 0x80, 0x0A];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt_om_export_scripts_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    ///     The unpacked folder: exit 0, one file per script and no manifest, demo.txt exactly <see cref="DemoLines" />
    ///     with no BOM, and startup's and child's own lines. Near misses: one script's text written for every record;
    ///     child resolved without the inherited overlay (no "Overlay line"); a BOM (the first byte is not ';'); the
    ///     plugin path's manifest beside the files.
    /// </summary>
    [Fact]
    public async Task FolderInstall_WritesOneListingPerScript()
    {
        var install = WriteInstall("folder");
        var outDir = Path.Combine(_root, "folder-out");

        var run = await RunAsync(new ExportScriptsCommand.Request { InputPath = install, OutputDirectory = outDir });

        Assert.True(run.ExitCode == 0, run.Describe());
        Assert.Equal(AllListings, FileNames(outDir));

        var demoBytes = await File.ReadAllBytesAsync(Path.Combine(outDir, "demo.txt"), TestContext.Current.CancellationToken);
        Assert.Equal((byte)';', demoBytes[0]);
        Assert.Equal(DemoLines, Encoding.UTF8.GetString(demoBytes).Split('\n'));

        var startup = await ReadLinesAsync(Path.Combine(outDir, "startup.txt"));
        Assert.Equal("; startup.scr: Oblivion mobile byte code, listed by BethesdaMultitool in its own notation.", startup[0]);
        Assert.StartsWith("; Text: lang_0.txt, then lang_3.txt (the overlay in force);", startup[3], StringComparison.Ordinal);
        Assert.Equal(StartupLines, startup[5..9]);

        var child = await ReadLinesAsync(Path.Combine(outDir, "child.txt"));
        Assert.Equal("; child.scr: Oblivion mobile byte code, listed by BethesdaMultitool in its own notation.", child[0]);
        Assert.Equal(ChildLines, child[6..8]);

        Assert.Contains("Exported 3 script listing(s) from folder", run.Output, StringComparison.Ordinal);
        Assert.Contains("no manifest", run.Output, StringComparison.Ordinal);
        Assert.Contains("Loading folder", run.Error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The same files as a JAR: the same three listings, demo.txt again exactly <see cref="DemoLines" /> (a JAR and
    ///     its unpacked folder are one install). Near miss: the JAR refused as "not an ESM/ESP plugin" (detected
    ///     ClassicGameData), as before this package.
    /// </summary>
    [Fact]
    public async Task JarInstall_WritesTheSameListings()
    {
        var jar = WriteJar("oblivion.jar");
        var outDir = Path.Combine(_root, "jar-out");

        var run = await RunAsync(new ExportScriptsCommand.Request { InputPath = jar, OutputDirectory = outDir });

        Assert.True(run.ExitCode == 0, run.Describe());
        Assert.Equal(AllListings, FileNames(outDir));
        Assert.Equal(DemoLines, await ReadLinesAsync(Path.Combine(outDir, "demo.txt")));
        Assert.Contains("Exported 3 script listing(s) from oblivion.jar", run.Output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An install marker file of the folder (startup.scr) exports the whole install: the three listings, demo.txt
    ///     again exactly <see cref="DemoLines" />. Any other file of the folder (demo.scr) is no declared artifact of the
    ///     game, so it keeps today's refusal from the file type check: exit 1, "Unrecognized file format: demo.scr",
    ///     nothing loaded or written. Near misses: the marker file refused as before; demo.scr routed by its folder.
    /// </summary>
    [Fact]
    public async Task MarkerFileOfTheFolder_ExportsTheInstall_OtherFilesAreRefused()
    {
        var install = WriteInstall("marker");
        var outDir = Path.Combine(_root, "marker-out");

        var marker = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = Path.Combine(install, "startup.scr"),
            OutputDirectory = outDir
        });

        Assert.True(marker.ExitCode == 0, marker.Describe());
        Assert.Equal(AllListings, FileNames(outDir));
        Assert.Equal(DemoLines, await ReadLinesAsync(Path.Combine(outDir, "demo.txt")));

        var otherOut = Path.Combine(_root, "other-file-out");
        var other = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = Path.Combine(install, "demo.scr"),
            OutputDirectory = otherOut
        });

        Assert.True(other.ExitCode == 1, other.Describe());
        Assert.Contains("Unrecognized file format: demo.scr", other.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", other.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(otherOut));
    }

    /// <summary>
    ///     The records arrive in name order (child, demo, startup), so the writer's targets are child.txt, demo.txt,
    ///     startup.txt in that order. First case (F13): only child.txt, the FIRST target, is in the way: exit 1 naming
    ///     it, demo.txt and startup.txt not written, the sentinel unchanged. Second case: only startup.txt, the LAST
    ///     target, is in the way: exit 1 naming it, child.txt and demo.txt not written, the sentinel unchanged. Then
    ///     --overwrite writes every listing. Near misses: a writer that checks and writes one file at a time (the
    ///     second case finds child.txt and demo.txt; the first case cannot see it); one that checks only the first
    ///     target (the second case exits 0); --overwrite ignored (the last run exits 1).
    /// </summary>
    [Fact]
    public async Task ExistingTarget_RefusesBeforeWritingAnything()
    {
        var install = WriteInstall("conflict");
        var outDir = Path.Combine(_root, "conflict-out");
        Directory.CreateDirectory(outDir);
        var childPath = Path.Combine(outDir, "child.txt");
        await File.WriteAllBytesAsync(childPath, Sentinel, TestContext.Current.CancellationToken);
        var request = new ExportScriptsCommand.Request { InputPath = install, OutputDirectory = outDir };

        var refused = await RunAsync(request);

        Assert.True(refused.ExitCode == 1, refused.Describe());
        Assert.Contains("child.txt", refused.Error, StringComparison.Ordinal);
        Assert.Contains("--overwrite", refused.Error, StringComparison.Ordinal);
        Assert.Equal("", refused.Output);
        Assert.False(File.Exists(Path.Combine(outDir, "demo.txt")));
        Assert.False(File.Exists(Path.Combine(outDir, "startup.txt")));
        Assert.Equal(Sentinel, await File.ReadAllBytesAsync(childPath, TestContext.Current.CancellationToken));

        var lastDir = Path.Combine(_root, "conflict-last-out");
        Directory.CreateDirectory(lastDir);
        var startupPath = Path.Combine(lastDir, "startup.txt");
        await File.WriteAllBytesAsync(startupPath, Sentinel, TestContext.Current.CancellationToken);

        var refusedLast = await RunAsync(new ExportScriptsCommand.Request { InputPath = install, OutputDirectory = lastDir });

        Assert.True(refusedLast.ExitCode == 1, refusedLast.Describe());
        Assert.Contains("startup.txt", refusedLast.Error, StringComparison.Ordinal);
        Assert.Equal("", refusedLast.Output);
        Assert.False(File.Exists(Path.Combine(lastDir, "child.txt")));
        Assert.False(File.Exists(Path.Combine(lastDir, "demo.txt")));
        Assert.Equal(Sentinel, await File.ReadAllBytesAsync(startupPath, TestContext.Current.CancellationToken));

        var overwrite = await RunAsync(request with { Overwrite = true });

        Assert.True(overwrite.ExitCode == 0, overwrite.Describe());
        Assert.Equal(AllListings, FileNames(outDir));
        Assert.Equal(ChildLines, (await ReadLinesAsync(childPath))[6..8]);
    }

    /// <summary>
    ///     --build-label and a --decompiled other than missing belong to plugins and dumps: exit 1 before the install is
    ///     loaded, nothing written. A folder with eso.ver and startup.scr but no text table is no install by the
    ///     locator's markers and keeps today's "directory" refusal. Near misses: the options silently ignored (exit 0);
    ///     the refusal after the load; a folder routed by one marker.
    /// </summary>
    [Fact]
    public async Task PluginOptionsAndNonInstallFolders_AreRefusedBeforeLoading()
    {
        var install = WriteInstall("options");
        var outDir = Path.Combine(_root, "options-out");

        var buildLabel = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = outDir,
            BuildLabel = "x"
        });
        Assert.True(buildLabel.ExitCode == 1, buildLabel.Describe());
        Assert.Contains("--build-label", buildLabel.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", buildLabel.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(outDir));

        var decompiled = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = outDir,
            Decompiled = "all"
        });
        Assert.True(decompiled.ExitCode == 1, decompiled.Describe());
        Assert.Contains("--decompiled all", decompiled.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", decompiled.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(outDir));

        var partial = Path.Combine(_root, "no-text-table");
        WritePartialInstall(partial);
        var notInstall = await RunAsync(new ExportScriptsCommand.Request { InputPath = partial, OutputDirectory = outDir });
        Assert.True(notInstall.ExitCode == 1, notInstall.Describe());
        Assert.Contains("is a directory", notInstall.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Loading", notInstall.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(outDir));
    }

    /// <summary>
    ///     --id (an exact EditorID, any case), -f (a substring) and --ext act as for plugins, with the plugin path's
    ///     error texts: an unmatched id and a filter that matches nothing exit 1 and write nothing. Near misses: --id as
    ///     a substring ("start" would pick startup and exit 0); --id compared with case ("DEMO" would match nothing); the
    ///     ids ignored (three files).
    /// </summary>
    [Fact]
    public async Task IdFilterAndExtension_SelectAndNameAsForPlugins()
    {
        var install = WriteInstall("select");

        var byId = Path.Combine(_root, "id-out");
        var idRun = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = byId,
            Ids = ["DEMO"]
        });
        Assert.True(idRun.ExitCode == 0, idRun.Describe());
        Assert.Equal(DemoOnly, FileNames(byId));

        var byFilter = Path.Combine(_root, "filter-out");
        var filterRun = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = byFilter,
            Filter = "STAR"
        });
        Assert.True(filterRun.ExitCode == 0, filterRun.Describe());
        Assert.Equal(StartupOnly, FileNames(byFilter));

        var byExtension = Path.Combine(_root, "ext-out");
        var extensionRun = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = byExtension,
            Extension = "lst"
        });
        Assert.True(extensionRun.ExitCode == 0, extensionRun.Describe());
        Assert.Equal(ListExtension, FileNames(byExtension));

        var missOut = Path.Combine(_root, "miss-out");
        var unmatched = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = missOut,
            Ids = ["start"]
        });
        Assert.True(unmatched.ExitCode == 1, unmatched.Describe());
        Assert.Contains("--id start: no script with that EditorID in select", unmatched.Error, StringComparison.Ordinal);
        Assert.Contains("Nothing was written.", unmatched.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(missOut));

        var filterMiss = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = install,
            OutputDirectory = missOut,
            Filter = "zzz"
        });
        Assert.True(filterMiss.ExitCode == 1, filterMiss.Describe());
        Assert.Contains("No script EditorID in select contains 'zzz'", filterMiss.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(missOut));
    }

    /// <summary>
    ///     The writer alone: two records whose file names differ only in case are refused before anything is written
    ///     (no directory is created), as are a Windows device name and a record without a Listing; one record is written
    ///     byte for byte (LF kept, no BOM). Near misses: an ordinal name check (A_b.txt and a_B.txt are one file on
    ///     Windows); the first file written before the clash is seen.
    /// </summary>
    [Fact]
    public void Writer_RefusesNamesThatMeetIgnoringCase_AndWritesTextUnchanged()
    {
        var outDir = Path.Combine(_root, "writer-out");

        GenericEsmRecord[] clash = [Script(0x4D000001, "A_b", "; one\n"), Script(0x4D000002, "a_B", "; two\n")];
        var exception = Assert.Throws<InvalidOperationException>(() =>
            OblivionMobileScriptListingWriter.Write(clash, outDir, ".txt", false));
        Assert.Contains("'A_b' and 'a_B'", exception.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(outDir));

        GenericEsmRecord[] device = [Script(0x4D000003, "con", "; three\n")];
        Assert.Throws<InvalidOperationException>(() => OblivionMobileScriptListingWriter.Write(device, outDir, ".txt", false));

        GenericEsmRecord[] noListing =
        [
            new GenericEsmRecord
            {
                FormId = 0x4D000004,
                RecordType = "OMSC",
                EditorId = "plain"
            }
        ];
        Assert.Throws<InvalidOperationException>(() =>
            OblivionMobileScriptListingWriter.Write(noListing, outDir, ".txt", false));
        Assert.False(Directory.Exists(outDir));

        GenericEsmRecord[] one = [Script(0x4D000005, "only", "; a\n  b\n")];
        var summary = OblivionMobileScriptListingWriter.Write(one, outDir, "txt", false);
        var written = Assert.Single(summary.Files);
        Assert.Equal(Path.Combine(Path.GetFullPath(outDir), "only.txt"), written);
        Assert.Equal(Encoding.ASCII.GetBytes("; a\n  b\n"), File.ReadAllBytes(written));

        // Non-ASCII text (a China listing holds Chinese characters): U+4E2D and U+1F600, built from their code points
        // so this file stays ASCII. UTF-8 by hand: U+4E2D = 0100 1110 0010 1101 -> E4 B8 AD; U+1F600 -> F0 9F 98 80.
        // The first byte is 3B (';'), not EF BB BF: no BOM. ASCII would write '?' and Latin-1 one byte per character.
        var wide = "; " + (char)0x4E2D + " " + char.ConvertFromUtf32(0x1F600) + "\n";
        GenericEsmRecord[] china = [Script(0x4D000006, "wide", wide)];
        var wideSummary = OblivionMobileScriptListingWriter.Write(china, Path.Combine(_root, "writer-utf8-out"), ".txt", false);
        Assert.Equal(WideBytes, File.ReadAllBytes(Assert.Single(wideSummary.Files)));
    }

    private static GenericEsmRecord Script(uint formId, string editorId, string listing)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = "OMSC",
            EditorId = editorId,
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [OblivionMobileScriptListingWriter.ListingField] = listing
            }
        };
    }

    private string WriteInstall(string name)
    {
        var root = Path.Combine(_root, name);
        Directory.CreateDirectory(root);
        foreach (var (file, bytes) in InstallFiles())
        {
            File.WriteAllBytes(Path.Combine(root, file), bytes);
        }

        return root;
    }

    /// <summary>Two of the three markers only: eso.ver and startup.scr, no text table.</summary>
    private static void WritePartialInstall(string root)
    {
        Directory.CreateDirectory(root);
        foreach (var (file, bytes) in InstallFiles())
        {
            if (file is "eso.ver" or "startup.scr")
            {
                File.WriteAllBytes(Path.Combine(root, file), bytes);
            }
        }
    }

    private string WriteJar(string name)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (file, bytes) in InstallFiles())
            {
                using var stream = zip.CreateEntry(file, CompressionLevel.Optimal).Open();
                stream.Write(bytes);
            }
        }

        return path;
    }

    private static (string Name, byte[] Bytes)[] InstallFiles()
    {
        return
        [
            ("eso.ver", Encoding.ASCII.GetBytes("2.424\r\n")),
            ("startup.scr", ScriptBytes([0x38, 0x00, 0x03, 0x1D, .. Text8("/child.scr"), 0x02])),
            ("child.scr", ScriptBytes(ChildCode)),
            ("demo.scr", ScriptBytes([0x08, .. Text8("demo.jtm"), .. Text8("demo.cml"), 0x02])),
            ("lang_0.txt", Encoding.ASCII.GetBytes("7 Loading|\r\n9 Exit|")),
            ("lang_3.txt", Encoding.ASCII.GetBytes("7 Loading|\r\n42 Overlay line|"))
        ];
    }

    /// <summary>One label: the count 01, the entry {id 1, offset 7}, the marker 00 01 01, then the code.</summary>
    private static byte[] ScriptBytes(byte[] code)
    {
        return [0x01, 0x01, 0x00, 0x07, 0x00, 0x01, 0x01, .. code];
    }

    private static byte[] Text8(string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        return [(byte)bytes.Length, .. bytes];
    }

    private static async Task<string[]> ReadLinesAsync(string path)
    {
        var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        return text.Split('\n');
    }

    private static async Task<CommandRun> RunAsync(ExportScriptsCommand.Request request)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        using var log = new StringWriter(CultureInfo.InvariantCulture);
        var exitCode = await ExportScriptsCommand.RunAsync(
            request,
            CreateConsole(output),
            CreateConsole(error),
            log,
            TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString(), log.ToString());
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

    private static string[] FileNames(string directory)
    {
        return Directory.GetFiles(directory)
            .Select(path => Path.GetFileName(path))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error, string Log)
    {
        public string Describe()
        {
            return $"exit={ExitCode}\n--- stdout ---\n{Output}\n--- stderr ---\n{Error}\n--- log ---\n{Log}";
        }
    }
}
