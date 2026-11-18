using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Export;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Utils;
using Spectre.Console;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>export scripts</c> on a Morrowind (TES3) plugin, from synthetic bytes. Every run writes a TES3 plugin to a
///     file and goes through the route a real plugin takes (<see cref="ExportScriptsCommand.RunAsync" />: the file
///     type, the semantic loader, <c>ExportLoaded</c>), where the loaded game is Unknown before MW-GAME-IDENTITY and
///     only the TES3 flag is set; nothing labels the records. On the tree before MW-SCRIPTS-EXPORT the command reads
///     the parser's empty script list and prints "Exported 0 script(s)", "Source: plugin, Unknown, container byte
///     order unknown"
///     (measured November 17 on Morrowind.esm, MW-GAME-IDENTITY/measure/out-b32/m4-export-scripts.txt), so every
///     Morrowind test here fails there.
///     <para>
///         The plugin (<see cref="WritePlugin" />): the TES3 header (HEDR 1.3, MAST Morrowind.esm), a BOOK, then three
///         SCPT records, numbered 3, 4 and 5 by the scanner (the header is 1):
///         <list type="bullet">
///             <item>
///                 <description>
///                     MW_Quote_Script: SCHD (1 short, 1 float, compiled size 4), SCVR, SCDT, and an SCTX of CR LF
///                     lines holding one 0x92 (Windows-1252 RIGHT SINGLE QUOTATION MARK, as Morrowind.esm's
///                     vampdreamScript stores "clan\x92s"), no trailing NUL.
///                 </description>
///             </item>
///             <item>
///                 <description>
///                     mw_compiled_only: SCHD whose 32-byte name field holds "junk" after the name's zero byte (as
///                     Bloodmoon.esm's script "begin" holds "venRock"), SCDT, no SCTX.
///                 </description>
///             </item>
///             <item><description>con: SCHD and SCTX only; CON is a Windows device name.</description></item>
///         </list>
///     </para>
/// </summary>
public sealed class ExportScriptsMorrowindTests : IDisposable
{
    private const string QuoteName = "MW_Quote_Script";
    private const string CompiledOnlyName = "mw_compiled_only";
    private const string DeviceName = "con";
    private const string PluginName = "MwScripts.esm";
    private const string OtherName = "MW_Other_Script";

    private static readonly byte[] QuoteScdt = [0x01, 0x02, 0x03, 0x04];
    private static readonly byte[] CompiledOnlyScdt = [0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt_export_scripts_mw_{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    ///     The whole command on the written plugin: one .txt per script with SCTX, its bytes the stored bytes; the
    ///     script without SCTX skipped and reported; the device name adjusted; the summary and the manifest naming
    ///     Morrowind. Near misses: the command as it was (0 scripts, "Unknown"); text read as ASCII (0x3F for 0x92),
    ///     written as UTF-8 (E2 80 99) or with LF line ends; an empty file for the script without SCTX; a file named
    ///     con.txt; the name read through all 32 bytes ("mw_compiled_only\0junk").
    /// </summary>
    [Fact]
    public async Task AMorrowindPlugin_ExportsEachStoredSourceTextVerbatim()
    {
        var plugin = WritePlugin("default", withBook: true);
        var outDir = Path.Combine(_root, "default-out");

        var run = await RunAsync(new ExportScriptsCommand.Request { InputPath = plugin, OutputDirectory = outDir });

        Assert.True(run.ExitCode == 0, run.Describe());
        Assert.Equal([QuoteName + ".txt", "_con.txt", "scripts.manifest.json"], FileNames(outDir));

        var quote = await ReadBytesAsync(Path.Combine(outDir, QuoteName + ".txt"));
        Assert.Equal(QuoteSctx(), quote);
        Assert.Single(quote, value => value == 0x92);
        Assert.DoesNotContain(quote, value => value == (byte)'?');
        Assert.Equal(3, Occurrences(quote, "\r\n"u8.ToArray()));
        Assert.Equal(DeviceSctx(), await ReadBytesAsync(Path.Combine(outDir, "_con.txt")));

        Assert.Contains($"Exported 3 script(s) from {PluginName}", run.Output, StringComparison.Ordinal);
        Assert.Contains(
            "Source: plugin, Morrowind, little-endian container, no build label",
            run.Output,
            StringComparison.Ordinal);
        Assert.Contains("Source stored as plugin SCTX (verbatim .txt): 2", run.Output, StringComparison.Ordinal);
        Assert.Contains("Skipped (no file written): 1", run.Output, StringComparison.Ordinal);
        Assert.Contains("bytecode-not-decompiled: 1", run.Output, StringComparison.Ordinal);
        Assert.Contains("Not named after their EditorID: 1", run.Output, StringComparison.Ordinal);
        Assert.Contains("Files written: 2 plus scripts.manifest.json", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Error", run.Error, StringComparison.Ordinal);

        using var manifest = JsonDocument.Parse(await ReadTextAsync(Path.Combine(outDir, "scripts.manifest.json")));
        var root = manifest.RootElement;
        var source = root.GetProperty("source");
        Assert.Equal("plugin", source.GetProperty("kind").GetString());
        Assert.Equal(PluginName, source.GetProperty("fileName").GetString());
        Assert.Equal("Morrowind", source.GetProperty("game").GetString());
        Assert.Equal("little", source.GetProperty("containerEndianness").GetString());
        Assert.Equal(1.3f, source.GetProperty("plugin").GetProperty("version").GetSingle());
        Assert.Equal(
            ["Morrowind.esm"],
            source.GetProperty("plugin").GetProperty("masters").EnumerateArray().Select(master => master.GetString()));
        Assert.Equal(".txt", root.GetProperty("options").GetProperty("extension").GetString());

        var scripts = root.GetProperty("scripts").EnumerateArray().ToList();
        Assert.Equal(
            ["0x00000003", "0x00000004", "0x00000005"],
            scripts.Select(script => script.GetProperty("formId").GetString()));
        Assert.Equal(
            [QuoteName, CompiledOnlyName, DeviceName],
            scripts.Select(script => script.GetProperty("editorId").GetString()));
        Assert.Equal(
            [QuoteName, CompiledOnlyName, "_con"],
            scripts.Select(script => script.GetProperty("stem").GetString()));

        var quoteEntry = scripts[0];
        Assert.Equal(0, quoteEntry.GetProperty("nameAdjustments").GetArrayLength());
        Assert.Equal(2, quoteEntry.GetProperty("variableCount").GetInt32());
        Assert.Equal(4, quoteEntry.GetProperty("compiledSize").GetInt32());
        Assert.Equal(QuoteScdt.Length, quoteEntry.GetProperty("bytecode").GetProperty("byteLength").GetInt32());
        Assert.Equal(Sha256(QuoteScdt), quoteEntry.GetProperty("bytecode").GetProperty("sha256").GetString());
        Assert.Equal("plugin-record", quoteEntry.GetProperty("sourceText").GetProperty("kind").GetString());
        var quoteFile = Assert.Single(quoteEntry.GetProperty("files").EnumerateArray());
        Assert.Equal(QuoteName + ".txt", quoteFile.GetProperty("path").GetString());
        Assert.Equal("stored-source", quoteFile.GetProperty("content").GetString());
        Assert.Equal("plugin-record", quoteFile.GetProperty("provenance").GetString());
        Assert.Equal("windows-1252", quoteFile.GetProperty("encoding").GetString());
        Assert.Equal("crlf", quoteFile.GetProperty("lineEndings").GetString());
        Assert.Equal(QuoteSctx().Length, quoteFile.GetProperty("byteLength").GetInt32());
        Assert.Equal(Sha256(QuoteSctx()), quoteFile.GetProperty("sha256").GetString());
        Assert.Equal(0, quoteFile.GetProperty("unmappedCharacters").GetInt32());
        Assert.False(quoteFile.GetProperty("trailingNulRemoved").GetBoolean());
        Assert.Equal(JsonValueKind.Null, quoteEntry.GetProperty("skipped").ValueKind);
        Assert.Equal("little", quoteEntry.GetProperty("bytecode").GetProperty("endianness").GetString());
        Assert.Equal("not-walked", quoteEntry.GetProperty("bytecode").GetProperty("byteOrderEvidence").GetString());
        Assert.All(scripts, script => Assert.Equal(JsonValueKind.Null, script.GetProperty("scriptType").ValueKind));

        var compiledEntry = scripts[1];
        Assert.Equal(0, compiledEntry.GetProperty("files").GetArrayLength());
        Assert.Equal("bytecode-not-decompiled", compiledEntry.GetProperty("skipped").GetString());
        Assert.Equal("none", compiledEntry.GetProperty("sourceText").GetProperty("kind").GetString());
        Assert.Equal(Sha256(CompiledOnlyScdt), compiledEntry.GetProperty("bytecode").GetProperty("sha256").GetString());

        var deviceEntry = scripts[2];
        Assert.Equal(
            ["reserved-device-name"],
            deviceEntry.GetProperty("nameAdjustments").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(JsonValueKind.Null, deviceEntry.GetProperty("bytecode").ValueKind);
        Assert.Equal("_con.txt", Assert.Single(deviceEntry.GetProperty("files").EnumerateArray())
            .GetProperty("path").GetString());

        var summary = root.GetProperty("summary");
        Assert.Equal(3, summary.GetProperty("scripts").GetInt32());
        Assert.Equal(2, summary.GetProperty("storedSourceFiles").GetInt32());
        Assert.Equal(1, summary.GetProperty("skippedScripts").GetInt32());
        Assert.Equal(2, summary.GetProperty("filesWritten").GetInt32());
    }

    /// <summary>
    ///     The route is chosen by the records' TES3 framing, read from a load of the WRITTEN plugin, whatever its game
    ///     label: true for that load (its label is Unknown before MW-GAME-IDENTITY and Morrowind after; neither is
    ///     pinned), false for a set that only carries the Morrowind label and for a loaded Fallout plugin. Near misses:
    ///     a test of <c>Game == Morrowind</c> (false today for the real load, true for the labeled set).
    /// </summary>
    [Fact]
    public async Task TheRouteFollowsTheTes3Framing_NotTheGameLabel()
    {
        var plugin = WritePlugin("framing", withBook: true);
        using (var loaded = await SemanticFileLoader.LoadAsync(
                   plugin, cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.True(loaded.Records.IsTes3);
            Assert.True(Tes3ScriptSource.Applies(loaded.Records));
            Assert.True(
                Tes3ScriptSource.TryReadScripts(loaded.Records, plugin, out var scripts, out var problem), problem);
            Assert.Equal([QuoteName, CompiledOnlyName, DeviceName], scripts.Select(script => script.EditorId));
            Assert.Equal([3u, 4u, 5u], scripts.Select(script => script.FormId));
        }

        Assert.False(Tes3ScriptSource.Applies(new RecordCollection { Game = BethesdaGame.Morrowind }));

        var fallout = Path.Combine(_root, "framing-fallout", "FalloutNV.esm");
        Directory.CreateDirectory(Path.GetDirectoryName(fallout)!);
        await WriteBytesAsync(fallout, ExportScriptsTestPlugin.Build().Build());
        using var falloutLoad = await SemanticFileLoader.LoadAsync(
            fallout, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(Tes3ScriptSource.Applies(falloutLoad.Records));
    }

    /// <summary>
    ///     A load whose record offsets are not the named file's is refused, not exported: the load of the plugin with a
    ///     BOOK before the scripts, read against the same plugin written without it (every SCPT sits 1 record earlier).
    ///     Near miss: exporting whatever bytes sit at those offsets.
    /// </summary>
    [Fact]
    public async Task AFileThatIsNotTheLoadsFile_IsRefused()
    {
        var pluginWithBook = WritePlugin("offsets-a", withBook: true);
        var pluginWithoutBook = WritePlugin("offsets-b", withBook: false);
        using var loaded = await SemanticFileLoader.LoadAsync(
            pluginWithBook, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(
            Tes3ScriptSource.TryReadScripts(loaded.Records, pluginWithoutBook, out var scripts, out var problem));
        Assert.Null(scripts);
        Assert.Contains("offset", problem, StringComparison.Ordinal);
        Assert.Contains(PluginName, problem, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The name check itself: the same layout with the first script renamed to a name of EQUAL length (every
    ///     offset and signature still matches), so only the comparison of the stored SCHD name with the loaded id can
    ///     refuse it. Near miss: a reader that checks the signature only exports MW_Other_Script's bytes as
    ///     MW_Quote_Script.
    /// </summary>
    [Fact]
    public async Task AScriptRenamedInTheFile_IsRefusedByTheNameCheck()
    {
        var loadedPlugin = WritePlugin("names-a", withBook: true);
        var renamedPlugin = WritePlugin("names-b", withBook: true, quoteName: OtherName);
        Assert.Equal(new FileInfo(loadedPlugin).Length, new FileInfo(renamedPlugin).Length);
        using var loaded = await SemanticFileLoader.LoadAsync(
            loadedPlugin, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(Tes3ScriptSource.TryReadScripts(loaded.Records, renamedPlugin, out var scripts, out var problem));
        Assert.Null(scripts);
        Assert.Contains(
            $"named '{OtherName}' in the file, '{QuoteName}' in the load", problem, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A SCPT that stores a NAME after its SCHD (the loader then takes NAME as the id) is exported, not refused,
    ///     under the loader's id. Near miss: the same load read against the record without NAME whose SCHD names
    ///     another script is still refused.
    /// </summary>
    [Fact]
    public async Task AScriptWithANameSubrecord_KeepsTheLoadersIdAndIsNotRefused()
    {
        var withName = WriteSingleScriptPlugin("name-a", Record("SCPT",
            ("SCHD", MwSchd("mw_schd_script", ScriptHeader(0, 0, 0, 0))),
            ("NAME", Z("mw_name_id")),
            ("SCTX", DeviceSctx())));
        var withoutName = WriteSingleScriptPlugin("name-b", Record("SCPT",
            ("SCHD", MwSchd("mw_other_name", ScriptHeader(0, 0, 0, 0))),
            ("SCTX", DeviceSctx())));
        using var loaded = await SemanticFileLoader.LoadAsync(
            withName, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("mw_name_id", Assert.Single(loaded.Records.GenericRecords, r => r.RecordType == "SCPT").EditorId);

        Assert.True(
            Tes3ScriptSource.TryReadScripts(loaded.Records, withName, out var scripts, out var problem), problem);
        var script = Assert.Single(scripts);
        Assert.Equal("mw_name_id", script.EditorId);
        Assert.NotNull(script.SourceText);
        Assert.Equal(DeviceSctx(), EsmStringUtils.EncodeGameText(script.SourceText));

        Assert.False(Tes3ScriptSource.TryReadScripts(loaded.Records, withoutName, out _, out var refusal));
        Assert.Contains("named 'mw_other_name' in the file", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every byte value of an SCTX comes back as stored: the export item's text, encoded as the writer encodes it,
    ///     is the 256 bytes 0x00 to 0xFF in order. Near misses: an ASCII decode (0x80 to 0xFF read '?'), a Latin-1
    ///     decode (U+0080 encodes back as '?'), a decode that stops at the first zero byte.
    /// </summary>
    [Fact]
    public void EveryByteOfAnSctx_RoundTripsThroughTheExportItem()
    {
        var all = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        var data = Join(
            SubrecordBytes("SCHD", MwSchd("AllBytes", ScriptHeader(0, 0, 0, 0))),
            SubrecordBytes("SCTX", all));
        var record = new GenericEsmRecord { FormId = 9, RecordType = "SCPT", EditorId = "AllBytes", Offset = 0 };

        var script = Tes3ScriptSource.ToScript(record, data);

        Assert.Equal("AllBytes", script.EditorId);
        Assert.NotNull(script.SourceText);
        Assert.Equal(256, script.SourceText.Length);
        Assert.Equal(all, EsmStringUtils.EncodeGameText(script.SourceText));
        Assert.Null(script.CompiledData);
    }

    /// <summary>
    ///     --id (a name, any case; or the scanner's FormID), -f and the refusals act on a Morrowind plugin as on any
    ///     other: one file for the name, none but the manifest for the script without SCTX (skipped), the filter's one
    ///     match, an unmatched id refused with nothing written, and a second run into the same folder refused. Near
    ///     misses: a case-sensitive name; a selection that ignores the Morrowind list.
    /// </summary>
    [Fact]
    public async Task IdFilterAndRefusals_ActOnMorrowindScriptsAsOnAnyPlugin()
    {
        var plugin = WritePlugin("selection", withBook: true);

        var byName = Path.Combine(_root, "by-name");
        var nameRun = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = plugin,
            OutputDirectory = byName,
            Ids = ["mw_quote_script"]
        });
        Assert.True(nameRun.ExitCode == 0, nameRun.Describe());
        Assert.Equal([QuoteName + ".txt", "scripts.manifest.json"], FileNames(byName));
        Assert.Equal(QuoteSctx(), await ReadBytesAsync(Path.Combine(byName, QuoteName + ".txt")));

        var byFormId = Path.Combine(_root, "by-formid");
        var formIdRun = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = plugin,
            OutputDirectory = byFormId,
            Ids = ["0x4"]
        });
        Assert.True(formIdRun.ExitCode == 0, formIdRun.Describe());
        Assert.Equal(["scripts.manifest.json"], FileNames(byFormId));
        Assert.Contains("Skipped (no file written): 1", formIdRun.Output, StringComparison.Ordinal);

        var byFilter = Path.Combine(_root, "by-filter");
        var filterRun = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = plugin,
            OutputDirectory = byFilter,
            Filter = "CON"
        });
        Assert.True(filterRun.ExitCode == 0, filterRun.Describe());
        Assert.Equal(["_con.txt", "scripts.manifest.json"], FileNames(byFilter));

        var unmatchedDir = Path.Combine(_root, "unmatched");
        var unmatched = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = plugin,
            OutputDirectory = unmatchedDir,
            Ids = ["NoSuchScript"]
        });
        Assert.True(unmatched.ExitCode == 1, unmatched.Describe());
        Assert.Contains("NoSuchScript", unmatched.Error, StringComparison.Ordinal);
        Assert.Contains("Nothing was written.", unmatched.Error, StringComparison.Ordinal);
        Assert.False(Directory.Exists(unmatchedDir));

        var again = await RunAsync(new ExportScriptsCommand.Request
        {
            InputPath = plugin,
            OutputDirectory = byName,
            Ids = ["mw_quote_script"]
        });
        Assert.True(again.ExitCode == 1, again.Describe());
        Assert.Contains("already exist", again.Error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Fallout plugin exports as before the dispatch: its SCTX as .gek, its reconstruction beside it, the game
    ///     named FalloutNewVegas. Near miss: a dispatch that takes every plugin (it would read TES3 records at TES4
    ///     offsets and fail, or name the game Morrowind).
    /// </summary>
    [Fact]
    public async Task AFalloutPlugin_ExportsAsBefore()
    {
        var directory = Path.Combine(_root, "fallout");
        Directory.CreateDirectory(directory);
        var plugin = Path.Combine(directory, "FalloutNV.esm");
        await WriteBytesAsync(plugin, ExportScriptsTestPlugin.Build().Build());
        var outDir = Path.Combine(_root, "fallout-out");

        var run = await RunAsync(new ExportScriptsCommand.Request { InputPath = plugin, OutputDirectory = outDir });

        Assert.True(run.ExitCode == 0, run.Describe());
        Assert.Equal(
            ["SmokeAuthoredSCRIPT.gek", "SmokeCompiledOnlySCRIPT.decompiled.gek", "scripts.manifest.json"],
            FileNames(outDir));
        Assert.Equal(
            ExportScriptsTestPlugin.AuthoredSctx(),
            await ReadBytesAsync(Path.Combine(outDir, "SmokeAuthoredSCRIPT.gek")));
        Assert.Contains(
            "Source: plugin, FalloutNewVegas, little-endian container", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Morrowind", run.Output, StringComparison.Ordinal);

        // The manifest's per-script values for a Fallout script are unchanged: the stored type and the walk's
        // evidence (the SCDA opens 1D 00 00 00, the ScriptName anchor).
        using var manifest = JsonDocument.Parse(await ReadTextAsync(Path.Combine(outDir, "scripts.manifest.json")));
        var authored = manifest.RootElement.GetProperty("scripts").EnumerateArray()
            .Single(script => script.GetProperty("formId").GetString() == "0x00005001");
        Assert.Equal("Object", authored.GetProperty("scriptType").GetString());
        Assert.Equal(
            "script-name-anchor",
            authored.GetProperty("bytecode").GetProperty("byteOrderEvidence").GetString());
    }

    /// <summary>The quoted script's SCTX: three CR LF line breaks, one 0x92, no trailing NUL.</summary>
    private static byte[] QuoteSctx()
    {
        var bytes = Encoding.ASCII.GetBytes(
            "Begin MW_Quote_Script\r\nshort count\r\n; The entire clan's eyes\r\nEnd MW_Quote_Script");
        bytes[Array.IndexOf(bytes, (byte)'\'')] = 0x92;
        return bytes;
    }

    private static byte[] DeviceSctx()
    {
        return Encoding.ASCII.GetBytes("Begin con\r\nEnd con");
    }

    /// <summary>The five SCHD counts after the name: shorts, longs, floats, compiled size, locals size.</summary>
    private static byte[] ScriptHeader(uint shorts, uint longs, uint floats, uint compiledSize)
    {
        return Join(U32(shorts), U32(longs), U32(floats), U32(compiledSize), U32((shorts + longs + floats) * 4));
    }

    /// <summary>
    ///     A 52-byte SCHD: the 32-byte name field (the name; with <paramref name="afterZero" />, a zero byte and that
    ///     text), then the counts.
    /// </summary>
    private static byte[] MwSchd(string name, byte[] counts, string afterZero = "")
    {
        var field = new byte[32];
        var stored = Encoding.ASCII.GetBytes(name + (afterZero.Length > 0 ? "\0" + afterZero : ""));
        Array.Copy(stored, field, stored.Length);
        return Join(field, counts);
    }

    private static byte[] SubrecordBytes(string signature, byte[] data)
    {
        return Join(Encoding.ASCII.GetBytes(signature), S32(data.Length), data);
    }

    /// <summary>The plugin of the class remarks, with or without the BOOK before the scripts.</summary>
    private string WritePlugin(string name, bool withBook, string quoteName = QuoteName)
    {
        var hedr = new byte[300];
        Array.Copy(F32(1.3f), 0, hedr, 0, 4);
        var records = new List<byte[]>();
        if (withBook)
        {
            records.Add(Record("BOOK", ("NAME", Z("bk_mw_scripts")), ("FNAM", Z("A Book"))));
        }

        records.Add(Record("SCPT",
            ("SCHD", MwSchd(quoteName, ScriptHeader(1, 0, 1, (uint)QuoteScdt.Length))),
            ("SCVR", Join(Z("count"), Z("timer"))),
            ("SCDT", QuoteScdt),
            ("SCTX", QuoteSctx())));
        records.Add(Record("SCPT",
            ("SCHD", MwSchd(CompiledOnlyName, ScriptHeader(0, 0, 0, (uint)CompiledOnlyScdt.Length), "junk")),
            ("SCDT", CompiledOnlyScdt)));
        records.Add(Record("SCPT",
            ("SCHD", MwSchd(DeviceName, ScriptHeader(0, 0, 0, 0))),
            ("SCTX", DeviceSctx())));
        Array.Copy(S32(records.Count), 0, hedr, 296, 4);

        var header = Record("TES3", ("HEDR", hedr), ("MAST", Z("Morrowind.esm")), ("DATA", new byte[8]));
        var directory = Path.Combine(_root, name);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, PluginName);
        File.WriteAllBytes(path, Join([header, .. records]));
        return path;
    }

    /// <summary>A plugin of the TES3 header and one record, written as MwScripts.esm in its own folder.</summary>
    private string WriteSingleScriptPlugin(string name, byte[] record)
    {
        var hedr = new byte[300];
        Array.Copy(F32(1.3f), 0, hedr, 0, 4);
        Array.Copy(S32(1), 0, hedr, 296, 4);
        var directory = Path.Combine(_root, name);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, PluginName);
        File.WriteAllBytes(path, Join(Record("TES3", ("HEDR", hedr)), record));
        return path;
    }

    private static async Task<CommandRun> RunAsync(ExportScriptsCommand.Request request)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        using var log = new StringWriter();
        var exitCode = await ExportScriptsCommand.RunAsync(
            request,
            CreateConsole(output),
            CreateConsole(error),
            log,
            TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString(), log.ToString());
    }

    private static Task<byte[]> ReadBytesAsync(string path)
    {
        return File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
    }

    private static Task<string> ReadTextAsync(string path)
    {
        return File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
    }

    private static Task WriteBytesAsync(string path, byte[] bytes)
    {
        return File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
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

    private static int Occurrences(byte[] bytes, byte[] value)
    {
        var count = 0;
        for (var index = bytes.AsSpan().IndexOf(value); index >= 0;)
        {
            count++;
            var next = bytes.AsSpan(index + value.Length).IndexOf(value);
            index = next < 0 ? -1 : index + value.Length + next;
        }

        return count;
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error, string Log)
    {
        public string Describe()
        {
            return $"exit={ExitCode}\n--- stdout ---\n{Output}\n--- stderr ---\n{Error}\n--- log ---\n{Log}";
        }
    }
}
