using System.CommandLine;
using System.CommandLine.Parsing;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Export;

/// <summary>
///     <c>export scripts &lt;input&gt; -o &lt;dir&gt;</c>: writes every SCPT script of an ESM/ESP plugin or a DMP
///     memory dump as its own file, plus one <c>scripts.manifest.json</c> (see <see cref="ScriptExportWriter" />).
///     <list type="bullet">
///         <item>
///             <description>
///                 Author-written SCTX (stored in the plugin, or recovered from the dump) goes to
///                 <c>&lt;EditorID&gt;.gek</c> VERBATIM: the Windows-1252 bytes the record holds, no BOM, line
///                 endings as stored, no header and nothing appended.
///             </description>
///         </item>
///         <item>
///             <description>
///                 A reconstruction decompiled from SCDA goes to a SEPARATE <c>&lt;EditorID&gt;.decompiled.gek</c>
///                 that opens with <c>;</c> comment lines saying what it is (plugin or dump, FormID, build label,
///                 bytecode byte order). By default (<c>--decompiled missing</c>) only for a script that has no
///                 source text; <c>all</c> writes one beside every source file, <c>none</c> never.
///             </description>
///         </item>
///         <item>
///             <description>
///                 The extension defaults to <c>.gek</c> for Fallout: New Vegas and Fallout 3 (one GECK script
///                 language; the community convention and the VS Code grammar key on it) and <c>.txt</c> for
///                 every other game; <c>--ext</c> overrides it.
///             </description>
///         </item>
///     </list>
///     <para>
///         An Oblivion mobile install (its JAR, the folder it was unpacked into, or one of that folder's install marker
///         files: eso.ver, startup.scr, lang_0.txt, lang_0.dat or lang.dat) is taken too: each OMSC record's <c>Listing</c> field, the script as a listing in
///         BethesdaMultitool's own notation, goes to <c>&lt;EditorID&gt;.txt</c> (or <c>--ext</c>), UTF-8 without a
///         BOM, the text unchanged, and no manifest is written (each listing's header names its build and text
///         tables). <c>--build-label</c> and a <c>--decompiled</c> other than <c>missing</c> are refused for it
///         before the install is loaded; see <see cref="OblivionMobileScriptListingWriter" /> for the writer's refusals.
///     </para>
///     <para>
///         A Redguard install is taken the same way: each object's script in a map (<c>ROBJ</c>) goes to
///         <c>&lt;map&gt;_&lt;object&gt;.txt</c>, as the record's <c>Listing</c> field shows it. An object whose script
///         does nothing has none.
///     </para>
///     <para>
///         A Shadowkey application directory, install marker or ZIP exports the original Simkin bytes in
///         install-relative paths. Use the SSIM record's FormID or EditorID to select an individual script.
///     </para>
///     <para>
///         A Fallout (1997) or Fallout 2 (1998) install, or its data directory, is taken too: each compiled script
///         (<c>SCRIPTS\*.INT</c>) goes to its listing, the install's game choosing the opcode table, new files only;
///         a lone <c>.INT</c> is refused, because it does not say which game it is. See
///         <see cref="FalloutScriptExport" />.
///     </para>
///     <para>
///         Selection: each <c>--id</c> is a FormID when it starts with <c>0x</c>, otherwise an EditorID matched
///         exactly, ignoring case; every script matching any <c>--id</c> is exported (a memory dump can hold the
///         same FormID twice), and <c>-f</c> narrows the result to EditorIDs containing its text. Without either,
///         every script is exported.
///     </para>
///     <para>
///         Exit codes: 0 when the export was written; 1 for a missing or unsupported input, an <c>--id</c> that
///         matches no script, a <c>-f</c> that matches nothing, a target that already exists without
///         <c>--overwrite</c> (nothing is written then), an invalid <c>--ext</c>/<c>--decompiled</c>/<c>--id</c>
///         value that reached the runner, or an I/O failure; 130 when cancelled. An invalid option value on the
///         command line is a parse error. <see cref="Logger" /> output and errors go to stderr; the summary goes
///         to stdout with every data-derived value escaped.
///     </para>
/// </summary>
internal static partial class ExportScriptsCommand
{
    /// <summary>The <c>--decompiled</c> default.</summary>
    internal const string DefaultDecompiledPolicy = "missing";

    private static readonly ListingRoute OblivionMobileRoute = new(
        BethesdaGame.OblivionMobile,
        OblivionMobileRecordSource.ScriptRecordType,
        "an Oblivion mobile listing names its build in its header",
        "an Oblivion mobile script is written as its listing",
        "no manifest (each listing's header names its build and text tables)");

    private static readonly ListingRoute RedguardRoute = new(
        BethesdaGame.Redguard,
        RedguardMapRecordSource.ObjectRecordType,
        "a Redguard script is written as its listing",
        "a Redguard script is written as its listing",
        "no manifest");

    /// <summary>Creates the <c>scripts</c> subcommand of <c>export</c>.</summary>
    internal static Command Create()
    {
        var command = new Command(
            "scripts",
            CliText.Get("Cli_ExportScriptsCommand_Create_command_Help"));

        var inputArgument = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_inputArgument_Help")
        };
        var outputOption = new Option<string>("-o", "--output")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_outputOption_Help"),
            Required = true
        };
        var extensionOption = new Option<string?>("--ext")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_extensionOption_Help")
        };
        extensionOption.Validators.Add(ValidateExtension);
        var decompiledOption = new Option<string>("--decompiled")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_decompiledOption_Help"),
            DefaultValueFactory = _ => DefaultDecompiledPolicy,
            HelpName = "missing|all|none"
        };
        decompiledOption.Validators.Add(ValidateDecompiledPolicy);
        var idOption = new Option<string[]>("--id")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_idOption_Help"),
            HelpName = "0xFormID|EditorID"
        };
        idOption.Validators.Add(ValidateIds);
        var filterOption = new Option<string?>("-f", "--filter")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_filterOption_Help")
        };
        var overwriteOption = new Option<bool>("--overwrite")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_overwriteOption_Help")
        };
        var buildLabelOption = new Option<string?>("--build-label")
        {
            Description = CliText.Get("Cli_ExportScriptsCommand_Create_buildLabelOption_Help")
        };

        command.Arguments.Add(inputArgument);
        command.Options.Add(outputOption);
        command.Options.Add(extensionOption);
        command.Options.Add(decompiledOption);
        command.Options.Add(idOption);
        command.Options.Add(filterOption);
        command.Options.Add(overwriteOption);
        command.Options.Add(buildLabelOption);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var request = new Request
            {
                InputPath = parseResult.GetValue(inputArgument)!,
                OutputDirectory = parseResult.GetValue(outputOption)!,
                Extension = parseResult.GetValue(extensionOption),
                Decompiled = parseResult.GetValue(decompiledOption) ?? DefaultDecompiledPolicy,
                Ids = parseResult.GetValue(idOption) ?? [],
                Filter = parseResult.GetValue(filterOption),
                Overwrite = parseResult.GetValue(overwriteOption),
                BuildLabel = parseResult.GetValue(buildLabelOption)
            };
            var log = parseResult.InvocationConfiguration?.Error ?? Console.Error;
            return await RunAsync(request, AnsiConsole.Console, CliConsoles.Stderr, log, cancellationToken);
        });

        return command;
    }

    /// <summary>
    ///     Validates the request, loads the input through <see cref="SemanticFileLoader" /> and runs
    ///     <see cref="ExportLoaded" />. <see cref="Logger" /> output of the whole run goes to <paramref name="log" />.
    /// </summary>
    /// <param name="request">The parsed command line.</param>
    /// <param name="output">Where the summary goes (stdout).</param>
    /// <param name="error">Where status and error lines go (stderr).</param>
    /// <param name="log">The <see cref="Logger" /> sink for this run (stderr).</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The process exit code.</returns>
    internal static async Task<int> RunAsync(
        Request request,
        IAnsiConsole output,
        IAnsiConsole error,
        TextWriter log,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(log);

        // Scoped to this call's async context: every log line of the run, the parse's included, is stderr.
        Logger.SetOutput(log);

        // Options first, so a malformed request fails before a multi-GB input is read.
        if (!TryValidate(request, out var validated, out var problem))
        {
            WriteError(error, problem);
            return 1;
        }

        if (Directory.Exists(request.InputPath))
        {
            var classicGame = ClassicGameLocator.DetectFromDirectory(request.InputPath)?.Game;
            if (classicGame == BethesdaGame.Shadowkey)
            {
                return await ExportShadowkeyAsync(Path.GetFullPath(request.InputPath), false, request, validated, output, error, cancellationToken);
            }

            if (classicGame == BethesdaGame.OblivionMobile)
            {
                return await ExportListingsAsync(OblivionMobileRoute,
                    Path.GetFullPath(request.InputPath), request, validated, output, error, cancellationToken);
            }

            if (classicGame == BethesdaGame.Redguard)
            {
                return await ExportListingsAsync(RedguardRoute,
                    Path.GetFullPath(request.InputPath), request, validated, output, error, cancellationToken);
            }

            // A Fallout or Fallout 2 install (or its data directory): its game, never a script, chooses the table.
            if (FalloutScriptExport.IsInstall(request.InputPath, out var falloutGame, out var falloutRoot))
            {
                return FalloutScriptExport.Run(falloutRoot, falloutGame, request, validated.Extension,
                    validated.Decompiled, validated.Selectors, output, error, cancellationToken);
            }

            WriteError(error, $"{request.InputPath} is a directory; pass an ESM/ESP plugin or a DMP memory dump.");
            return 1;
        }

        if (FalloutScriptExport.IsLoneScript(request.InputPath))
        {
            WriteError(error, CliText.Format("Cli_FalloutScripts_SingleFile", Path.GetFileName(request.InputPath)));
            return 1;
        }

        var inputPath = Path.GetFullPath(request.InputPath);
        if (!File.Exists(inputPath))
        {
            WriteError(error, $"Input file not found: {inputPath}");
            return 1;
        }

        AnalysisFileType fileType;
        try
        {
            fileType = SemanticFileLoader.ResolveSemanticFileType(inputPath);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException
                                              or IOException or UnauthorizedAccessException)
        {
            WriteError(error, exception.Message);
            return 1;
        }

        if (fileType == AnalysisFileType.ClassicGameData)
        {
            var archiveGame = ClassicGameLocator.DetectFromArchive(inputPath)?.Game;
            var marker = archiveGame is null ? ClassicGameLocator.DetectRootForFile(inputPath) : null;
            var game = archiveGame ?? marker?.Profile.Game;
            if (game == BethesdaGame.Shadowkey)
            {
                return await ExportShadowkeyAsync(marker?.Root ?? inputPath, archiveGame is not null, request,
                    validated, output, error, cancellationToken);
            }

            if (game == BethesdaGame.OblivionMobile)
            {
                return await ExportListingsAsync(
                    OblivionMobileRoute, inputPath, request, validated, output, error, cancellationToken);
            }

            if (game == BethesdaGame.Redguard)
            {
                return await ExportListingsAsync(
                    RedguardRoute, inputPath, request, validated, output, error, cancellationToken);
            }
        }

        if (!IsSupportedInput(fileType))
        {
            WriteError(
                error,
                $"{Path.GetFileName(inputPath)} is not an ESM/ESP plugin or a DMP memory dump (detected {fileType}); " +
                "scripts can only be exported from those.");
            return 1;
        }

        // A second run into the same directory is the usual conflict. Catch it before the load, which for a
        // memory dump takes minutes; the writer still checks every target before it writes anything.
        if (FindManifestConflict(request.OutputDirectory, request.Overwrite) is { } conflict)
        {
            WriteConflict(error, conflict);
            return 1;
        }

        error.MarkupLine($"Loading {Markup.Escape(Path.GetFileName(inputPath))}...");
        UnifiedAnalysisResult loaded;
        try
        {
            loaded = await SemanticFileLoader.LoadAsync(
                inputPath,
                new SemanticFileLoadOptions { FileType = fileType },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception exception)
        {
            WriteError(error, $"Could not load {Path.GetFileName(inputPath)}: {exception.Message}");
            return 1;
        }

        using (loaded)
        {
            return ExportLoaded(loaded, request, output, error, DateTimeOffset.UtcNow).ExitCode;
        }
    }

    /// <summary>
    ///     Selects the scripts of an already-loaded input and writes the export. Separate from
    ///     <see cref="RunAsync" /> so a caller holding a parse (a test sharing a cached retail master) runs the
    ///     same selection, source description and writer as the command. Does not dispose
    ///     <paramref name="loaded" />.
    /// </summary>
    /// <param name="loaded">The loaded plugin or memory dump.</param>
    /// <param name="request">The command line; <see cref="Request.InputPath" /> is used only when the result
    ///     carries no path of its own.</param>
    /// <param name="output">Where the summary goes.</param>
    /// <param name="error">Where error lines go.</param>
    /// <param name="createdUtc">Recorded as the manifest's <c>createdUtc</c>.</param>
    internal static Outcome ExportLoaded(
        UnifiedAnalysisResult loaded,
        Request request,
        IAnsiConsole output,
        IAnsiConsole error,
        DateTimeOffset createdUtc)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!TryValidate(request, out var validated, out var problem))
        {
            WriteError(error, problem);
            return Outcome.Failed;
        }

        var inputPath = string.IsNullOrWhiteSpace(loaded.FilePath) ? request.InputPath : loaded.FilePath;
        var inputName = Path.GetFileName(inputPath);
        if (!IsSupportedInput(loaded.FileType))
        {
            WriteError(error, $"{inputName} is not an ESM/ESP plugin or a DMP memory dump (detected {loaded.FileType}).");
            return Outcome.Failed;
        }

        // A Morrowind (TES3) load keeps its SCPT records as generic records; Tes3ScriptSource reads their stored bytes.
        var isTes3 = Tes3ScriptSource.Applies(loaded.Records);
        IReadOnlyList<ScriptRecord> scripts = loaded.Records.Scripts;
        if (isTes3)
        {
            if (!Tes3ScriptSource.TryReadScripts(loaded.Records, inputPath, out var tes3Scripts, out var tes3Problem))
            {
                WriteError(error, tes3Problem);
                return Outcome.Failed;
            }

            scripts = tes3Scripts;
        }

        var selection = SelectScripts(scripts, validated.Selectors, request.Filter);
        if (ReportSelectionMisses(error, selection.UnmatchedIds, selection.Scripts.Count, request.Filter,
                validated.Selectors.Count > 0, inputName))
        {
            return Outcome.Failed;
        }

        var isMemoryDump = loaded.FileType == AnalysisFileType.Minidump;
        var game = isTes3 ? Tes3ScriptSource.Game : loaded.Records.Game;
        ScriptExportSource source;
        try
        {
            source = ScriptExportSource.Describe(inputPath, loaded.RawResult, game, isMemoryDump, request.BuildLabel);
            if (isTes3)
            {
                source = Tes3ScriptSource.DescribePlugin(source);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WriteError(error, $"Could not read {inputName} to describe it: {exception.Message}");
            return Outcome.Failed;
        }

        var options = new ScriptExportOptions
        {
            Extension = validated.Extension ?? ScriptExportFileNamer.DefaultExtension(game),
            Decompiled = validated.Decompiled,
            Overwrite = request.Overwrite,
            ToolVersion = CliConsoles.ToolVersion
        };

        ScriptExportSummary summary;
        try
        {
            summary = ScriptExportWriter.Write(
                selection.Scripts,
                source,
                options,
                request.OutputDirectory,
                loaded.Resolver.GetEditorId,
                createdUtc);
        }
        catch (ScriptExportConflictException conflict)
        {
            WriteConflict(error, conflict);
            return Outcome.Failed;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or ArgumentException or InvalidOperationException)
        {
            WriteError(error, $"Script export failed: {exception.Message}");
            return Outcome.Failed;
        }

        WriteSummary(output, summary, source, options);
        return new Outcome(0, summary);
    }

    /// <summary>
    ///     Parses one <c>--id</c> value: <c>0x</c> followed by 1 to 8 hex digits is a FormID, anything else an
    ///     EditorID (surrounding spaces ignored).
    /// </summary>
    internal static bool TryParseId(
        string? text,
        [NotNullWhen(true)] out IdSelector? selector,
        [NotNullWhen(false)] out string? problem)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            selector = null;
            problem = "--id needs a value: a FormID with 0x prefix (0x00168CFC) or an EditorID.";
            return false;
        }

        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            var digits = trimmed.AsSpan(2);
            if (digits.Length is < 1 or > 8
                || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var formId))
            {
                selector = null;
                problem = $"--id '{text}' is not a FormID: after 0x give 1 to 8 hex digits (e.g. 0x00168CFC).";
                return false;
            }

            selector = new IdSelector(trimmed, formId, null);
            problem = null;
            return true;
        }

        selector = new IdSelector(trimmed, null, trimmed);
        problem = null;
        return true;
    }

    /// <summary>
    ///     The scripts to export, in input order: those matching any selector (all scripts when there is none),
    ///     narrowed to EditorIDs containing <paramref name="filter" /> (case-insensitive) when it is set. A
    ///     selector is unmatched when no script of the whole input matches it, whatever the filter keeps.
    /// </summary>
    internal static Selection SelectScripts(
        IReadOnlyList<ScriptRecord> scripts,
        IReadOnlyList<IdSelector> selectors,
        string? filter)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(selectors);

        var (selected, unmatched) = SelectByIdAndFilter(
            scripts, static script => script.FormId, static script => script.EditorId, selectors, filter);
        return new Selection(selected, unmatched);
    }

    /// <summary>
    ///     The selection rule of <see cref="SelectScripts" /> over any record shape: the items matching any selector (all
    ///     of them when there is none), in input order, narrowed to EditorIDs containing <paramref name="filter" />
    ///     (case-insensitive); a selector is unmatched when no item of the whole input matches it.
    /// </summary>
    private static (List<T> Selected, List<IdSelector> Unmatched) SelectByIdAndFilter<T>(
        IReadOnlyList<T> items,
        Func<T, uint> formIdOf,
        Func<T, string?> editorIdOf,
        IReadOnlyList<IdSelector> selectors,
        string? filter)
    {
        var matched = new bool[selectors.Count];
        var selected = new List<T>();
        foreach (var item in items)
        {
            var formId = formIdOf(item);
            var editorId = editorIdOf(item);
            var include = selectors.Count == 0;
            for (var i = 0; i < selectors.Count; i++)
            {
                if (selectors[i].Matches(formId, editorId))
                {
                    matched[i] = true;
                    include = true;
                }
            }

            if (include && !string.IsNullOrEmpty(filter))
            {
                include = editorId?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;
            }

            if (include)
            {
                selected.Add(item);
            }
        }

        var unmatched = new List<IdSelector>();
        for (var i = 0; i < selectors.Count; i++)
        {
            if (!matched[i])
            {
                unmatched.Add(selectors[i]);
            }
        }

        return (selected, unmatched);
    }

    /// <summary>
    ///     The route of a game whose script records hold their listing (Oblivion mobile's OMSC, Redguard's ROBJ):
    ///     refuses the options that apply to plugins and dumps only, loads the install through
    ///     <see cref="SemanticFileLoader" /> and writes each selected record's listing with
    ///     <see cref="OblivionMobileScriptListingWriter" />. A record without a listing is no script. Selection and its
    ///     errors are the plugin path's.
    /// </summary>
    /// <param name="route">The game, its script records and what is said about it.</param>
    /// <param name="inputPath">The full path of the JAR, the install folder or one of its marker files.</param>
    /// <param name="request">The command line.</param>
    /// <param name="validated">Its validated extension, policy and selectors.</param>
    /// <param name="output">Where the summary goes (stdout).</param>
    /// <param name="error">Where status and error lines go (stderr).</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The process exit code.</returns>
    private static async Task<int> ExportListingsAsync(
        ListingRoute route,
        string inputPath,
        Request request,
        ValidatedRequest validated,
        IAnsiConsole output,
        IAnsiConsole error,
        CancellationToken cancellationToken)
    {
        if (request.BuildLabel is not null)
        {
            WriteError(error, $"--build-label applies to plugins and memory dumps only; {route.NoBuildLabel}.");
            return 1;
        }

        if (validated.Decompiled != ScriptDecompiledPolicy.Missing)
        {
            WriteError(error, $"--decompiled {ScriptExportOptions.FormatDecompiledPolicy(validated.Decompiled)} applies " +
                              $"to plugins and memory dumps only; {route.NoDecompiled}.");
            return 1;
        }

        var inputName = Path.GetFileName(Path.TrimEndingDirectorySeparator(inputPath));
        error.MarkupLine($"Loading {Markup.Escape(inputName)}...");
        UnifiedAnalysisResult loaded;
        try
        {
            loaded = await SemanticFileLoader.LoadAsync(
                inputPath,
                new SemanticFileLoadOptions { FileType = AnalysisFileType.ClassicGameData },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception exception)
        {
            WriteError(error, $"Could not load {inputName}: {exception.Message}");
            return 1;
        }

        using (loaded)
        {
            if (loaded.Records.Game != route.Game)
            {
                WriteError(error, $"{inputName} is not an ESM/ESP plugin or a DMP memory dump (detected {loaded.FileType}); " +
                                  "scripts can only be exported from those.");
                return 1;
            }

            var scripts = loaded.Records.GenericRecords
                .Where(record => record.RecordType == route.RecordType &&
                                 record.Fields.ContainsKey(OblivionMobileScriptListingWriter.ListingField))
                .ToList();
            var (selected, unmatched) = SelectByIdAndFilter(
                scripts, static record => record.FormId, static record => record.EditorId, validated.Selectors,
                request.Filter);
            if (ReportSelectionMisses(error, unmatched, selected.Count, request.Filter, validated.Selectors.Count > 0,
                    inputName))
            {
                return 1;
            }

            OblivionMobileListingExportSummary summary;
            try
            {
                summary = OblivionMobileScriptListingWriter.Write(
                    selected,
                    request.OutputDirectory,
                    validated.Extension ?? OblivionMobileScriptListingWriter.DefaultExtension,
                    request.Overwrite);
            }
            catch (ScriptExportConflictException conflict)
            {
                WriteConflict(error, conflict);
                return 1;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                  or ArgumentException or InvalidOperationException)
            {
                WriteError(error, $"Script export failed: {exception.Message}");
                return 1;
            }

            WriteListingSummary(output, summary, inputName, route.Manifest);
            return 0;
        }
    }

    /// <summary>
    ///     Writes the selection errors (an <c>--id</c> that matched nothing; a <c>-f</c> that left nothing) and says
    ///     whether there was one; the texts are the same for plugins, dumps and Oblivion mobile installs.
    /// </summary>
    private static bool ReportSelectionMisses(
        IAnsiConsole error,
        IReadOnlyList<IdSelector> unmatchedIds,
        int selectedCount,
        string? filter,
        bool anySelector,
        string inputName)
    {
        if (unmatchedIds.Count > 0)
        {
            foreach (var unmatched in unmatchedIds)
            {
                WriteError(error, unmatched.FormId is { } formId
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"--id {unmatched.Text}: no script with FormID 0x{formId:X8} in {inputName}.")
                    : $"--id {unmatched.Text}: no script with that EditorID in {inputName} (an EditorID must match " +
                      "exactly, ignoring case; -f matches a substring).");
            }

            error.MarkupLine("Nothing was written.");
            return true;
        }

        if (selectedCount == 0 && !string.IsNullOrEmpty(filter))
        {
            WriteError(
                error,
                $"No script EditorID in {inputName} contains '{filter}'" +
                (anySelector ? " among the scripts --id selected" : "") +
                "; nothing was written.");
            return true;
        }

        return false;
    }

    private static void WriteListingSummary(
        IAnsiConsole output, OblivionMobileListingExportSummary summary, string inputName, string manifest)
    {
        output.MarkupLine(
            $"Exported [bold]{Count(summary.Files.Count)}[/] script listing(s) from {Markup.Escape(inputName)} " +
            $"to {Markup.Escape(summary.OutputDirectory)}");
        output.MarkupLine(
            "  Content: each script's listing, a disassembly in BethesdaMultitool notation (the game ships byte code only)");
        output.MarkupLine(
            $"  Files written: {Count(summary.Files.Count)}; {manifest}");
    }

    /// <summary>A game whose script records hold their listing.</summary>
    /// <param name="Game">The game.</param>
    /// <param name="RecordType">Its script records' type.</param>
    /// <param name="NoBuildLabel">Why <c>--build-label</c> is refused.</param>
    /// <param name="NoDecompiled">Why <c>--decompiled</c> is refused.</param>
    /// <param name="Manifest">What the summary says about the manifest.</param>
    private sealed record ListingRoute(
        BethesdaGame Game, string RecordType, string NoBuildLabel, string NoDecompiled, string Manifest);

    private static bool IsSupportedInput(AnalysisFileType fileType)
    {
        return fileType is AnalysisFileType.EsmFile or AnalysisFileType.Minidump;
    }

    private static bool TryValidate(
        Request request,
        [NotNullWhen(true)] out ValidatedRequest? validated,
        [NotNullWhen(false)] out string? problem)
    {
        validated = null;
        if (string.IsNullOrWhiteSpace(request.OutputDirectory))
        {
            problem = "--output needs a directory.";
            return false;
        }

        string? extension = null;
        if (request.Extension is not null)
        {
            if (!TryNormalizeExtension(request.Extension, out var normalized, out problem))
            {
                return false;
            }

            extension = normalized;
        }

        if (!ScriptExportOptions.TryParseDecompiledPolicy(request.Decompiled, out var policy))
        {
            problem = DecompiledPolicyProblem(request.Decompiled);
            return false;
        }

        var selectors = new List<IdSelector>(request.Ids.Count);
        foreach (var id in request.Ids)
        {
            if (!TryParseId(id, out var selector, out problem))
            {
                return false;
            }

            selectors.Add(selector);
        }

        validated = new ValidatedRequest(extension, policy, selectors);
        problem = null;
        return true;
    }

    private static bool TryNormalizeExtension(
        string extension,
        [NotNullWhen(true)] out string? normalized,
        [NotNullWhen(false)] out string? problem)
    {
        try
        {
            normalized = ScriptExportFileNamer.NormalizeExtension(extension);
            problem = null;
            return true;
        }
        catch (ArgumentException)
        {
            normalized = null;
            problem = $"--ext '{extension}' is not a usable extension: give 1 to 16 ASCII letters, digits, '_' or '-' " +
                      "after one optional leading dot (e.g. .gek or txt).";
            return false;
        }
    }

    private static string DecompiledPolicyProblem(string? value)
    {
        return $"--decompiled '{value}' is not one of: missing, all, none.";
    }

    private static void ValidateExtension(OptionResult result)
    {
        foreach (var token in result.Tokens)
        {
            if (!TryNormalizeExtension(token.Value, out _, out var problem))
            {
                result.AddError(problem);
            }
        }
    }

    private static void ValidateDecompiledPolicy(OptionResult result)
    {
        foreach (var token in result.Tokens)
        {
            if (!ScriptExportOptions.TryParseDecompiledPolicy(token.Value, out _))
            {
                result.AddError(DecompiledPolicyProblem(token.Value));
            }
        }
    }

    private static void ValidateIds(OptionResult result)
    {
        foreach (var token in result.Tokens)
        {
            if (!TryParseId(token.Value, out _, out var problem))
            {
                result.AddError(problem);
            }
        }
    }

    /// <summary>The manifest target when it is in the way, as the writer would report it; otherwise null.</summary>
    private static ScriptExportConflictException? FindManifestConflict(string outputDirectory, bool overwrite)
    {
        var manifestPath = Path.Combine(Path.GetFullPath(outputDirectory), ScriptExportWriter.ManifestFileName);
        return Directory.Exists(manifestPath) || (!overwrite && File.Exists(manifestPath))
            ? new ScriptExportConflictException([manifestPath])
            : null;
    }

    private static void WriteConflict(IAnsiConsole error, ScriptExportConflictException conflict)
    {
        WriteError(error, conflict.Message);
        const int listed = 10;
        foreach (var path in conflict.ConflictingPaths.Take(listed))
        {
            error.MarkupLine($"  {Markup.Escape(path)}");
        }

        if (conflict.ConflictingPaths.Count > listed)
        {
            error.MarkupLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  ... and {conflict.ConflictingPaths.Count - listed:N0} more"));
        }

        error.MarkupLine("Pass --overwrite to replace them, or choose another --output directory.");
    }

    private static void WriteError(IAnsiConsole error, string message)
    {
        error.MarkupLine($"[red]Error:[/] {Markup.Escape(message)}");
    }

    private static void WriteSummary(
        IAnsiConsole output,
        ScriptExportSummary summary,
        ScriptExportSource source,
        ScriptExportOptions options)
    {
        var extension = summary.Extension;
        var decompiledExtension = ScriptExportFileNamer.DecompiledInfix + extension;
        var renamed = summary.Entries.Count(entry => entry.NameAdjustments.Count > 0);

        output.MarkupLine(
            $"Exported [bold]{Count(summary.ScriptCount)}[/] script(s) from {Markup.Escape(source.FileName)} " +
            $"to {Markup.Escape(summary.OutputDirectory)}");
        output.MarkupLine($"  Source: {Markup.Escape(DescribeSource(source))}");
        output.MarkupLine(
            $"  Source stored as plugin SCTX (verbatim {Markup.Escape(extension)}): {Count(summary.StoredSourceFiles)}");
        output.MarkupLine(
            $"  Captured source, recovered from the dump (verbatim {Markup.Escape(extension)}): " +
            Count(summary.CapturedSourceFiles));
        output.MarkupLine(
            $"  Decompiled reconstructions ({Markup.Escape(decompiledExtension)}, --decompiled " +
            $"{ScriptExportOptions.FormatDecompiledPolicy(options.Decompiled)}): {Count(summary.DecompiledFiles)}");
        output.MarkupLine($"  Skipped (no file written): {Count(summary.SkippedScripts)}");
        foreach (var reason in summary.Entries
                     .Where(entry => entry.SkipReason is not null)
                     .GroupBy(entry => entry.SkipReason!, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            output.MarkupLine($"    {Markup.Escape(reason.Key)}: {Count(reason.Count())}");
        }

        output.MarkupLine($"  Not named after their EditorID: {Count(renamed)} (see nameAdjustments in the manifest)");
        output.MarkupLine($"  Files written: {Count(summary.FilesWritten)} plus {ScriptExportWriter.ManifestFileName}");
        output.MarkupLine($"  Manifest: {Markup.Escape(summary.ManifestPath)}");
        if (source.IsMemoryDump)
        {
            output.MarkupLine($"  [yellow]Note:[/] {Markup.Escape(ScriptExportSource.PartialCaptureNote)}");
        }
    }

    private static string DescribeSource(ScriptExportSource source)
    {
        var kind = source.IsMemoryDump ? "memory dump (partial capture)" : "plugin";
        var byteOrder = source.ContainerEndianness is { } endianness
            ? endianness + "-endian container"
            : "container byte order unknown";
        var build = source.BuildLabel is { } label
            ? $"build '{label}' ({source.BuildLabelSource})"
            : "no build label";
        var dumpBuild = source.IsMemoryDump && source.DumpBuildType is { } buildType ? $", {buildType}" : "";
        return $"{kind}, {source.Game}, {byteOrder}{dumpBuild}, {build}";
    }

    private static string Count(int value)
    {
        return value.ToString("N0", CultureInfo.InvariantCulture);
    }

    /// <summary>The parsed command line.</summary>
    internal sealed record Request
    {
        /// <summary>The ESM/ESP or DMP to read, or an Oblivion mobile JAR, install folder or install marker file.</summary>
        public required string InputPath { get; init; }

        /// <summary>The directory to write into.</summary>
        public required string OutputDirectory { get; init; }

        /// <summary>The <c>--ext</c> value, or null for the game's default.</summary>
        public string? Extension { get; init; }

        /// <summary>The <c>--decompiled</c> value: missing, all or none.</summary>
        public string Decompiled { get; init; } = DefaultDecompiledPolicy;

        /// <summary>The <c>--id</c> values.</summary>
        public IReadOnlyList<string> Ids { get; init; } = [];

        /// <summary>The <c>-f</c> EditorID substring, or null.</summary>
        public string? Filter { get; init; }

        /// <summary>Whether existing files may be replaced.</summary>
        public bool Overwrite { get; init; }

        /// <summary>The <c>--build-label</c> value, or null.</summary>
        public string? BuildLabel { get; init; }
    }

    /// <summary>One parsed <c>--id</c>: a FormID or an EditorID.</summary>
    /// <param name="Text">The value as given (trimmed).</param>
    /// <param name="FormId">The FormID for a <c>0x</c> value; null for an EditorID.</param>
    /// <param name="EditorId">The EditorID to match exactly, ignoring case; null for a FormID.</param>
    internal sealed record IdSelector(string Text, uint? FormId, string? EditorId)
    {
        /// <summary>Whether <paramref name="script" /> is the one this selector names.</summary>
        public bool Matches(ScriptRecord script)
        {
            return Matches(script.FormId, script.EditorId);
        }

        /// <summary>Whether a record with this FormID and EditorID is the one this selector names.</summary>
        internal bool Matches(uint formId, string? editorId)
        {
            return FormId is { } selected
                ? formId == selected
                : string.Equals(editorId, EditorId, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The scripts selected for export and the selectors that matched none.</summary>
    internal sealed record Selection(IReadOnlyList<ScriptRecord> Scripts, IReadOnlyList<IdSelector> UnmatchedIds);

    /// <summary>What one export run returned.</summary>
    /// <param name="ExitCode">The process exit code.</param>
    /// <param name="Summary">What was written; null when the export failed.</param>
    internal sealed record Outcome(int ExitCode, ScriptExportSummary? Summary)
    {
        /// <summary>A failed run: exit code 1 and no summary.</summary>
        public static Outcome Failed { get; } = new(1, null);
    }

    private sealed record ValidatedRequest(
        string? Extension,
        ScriptDecompiledPolicy Decompiled,
        IReadOnlyList<IdSelector> Selectors);
}
