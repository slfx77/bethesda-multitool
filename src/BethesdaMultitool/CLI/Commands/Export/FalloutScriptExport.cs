using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Export;

/// <summary>What one Fallout listing export wrote.</summary>
/// <param name="OutputDirectory">The full path written into.</param>
/// <param name="Files">The full path of each listing, in stem order.</param>
/// <param name="Broken">
///     How many scripts carry a condition of a broken spot (a call with too few values, a bodiless procedure, a jump
///     into the bootstrap, a word that is not an instruction and the like).
/// </param>
/// <param name="Harmless">
///     How many scripts' only conditions are harmless: results left on the stack that nothing pops, a string stored as
///     a value.
/// </param>
/// <param name="Unread">How many scripts' tables could not be located (each still has a listing saying why).</param>
/// <param name="Unlisted">How many scripts no SCRIPTS.LST line names.</param>
internal sealed record FalloutScriptExportSummary(
    string OutputDirectory, IReadOnlyList<string> Files, int Broken, int Harmless, int Unread, int Unlisted);

/// <summary>
///     The Fallout (1997) and Fallout 2 (1998) route of <c>export scripts</c>: an install root or its data directory
///     in, one listing per compiled script out (<see cref="FalloutScriptListing" />), named <c>&lt;stem&gt;.txt</c>
///     (or <c>--ext</c>), UTF-8 without a BOM, LF line ends, no manifest. The GAME, and so the opcode table, is the
///     install's, found by the classic locator; a lone <c>.INT</c> is refused, because the file does not say which game
///     it is and the wrong table misnames 18 Fallout call sites without any check firing.
///     <para>
///         New files only: every target is planned before anything is written, and the export refuses, writing
///         nothing, when a target exists, when two scripts' names are equal ignoring case or when a name cannot be a
///         file name on every host. <c>--overwrite</c>, <c>--build-label</c> and a <c>--decompiled</c> other than
///         <c>missing</c> are refused for it; <c>--id</c> names a script by its stem (a FormID is refused), <c>-f</c>
///         narrows to stems containing its text. A broken script is listed with its conditions, never skipped; a
///         script whose tables cannot be located still gets a listing that says why.
///     </para>
/// </summary>
internal static class FalloutScriptExport
{
    /// <summary>The extension when <c>--ext</c> gives none.</summary>
    public const string DefaultExtension = ".txt";

    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    private static readonly string[] DeviceNames = ["CON", "PRN", "AUX", "NUL"];

    /// <summary>Whether a path is a Fallout or Fallout 2 install root or its data directory.</summary>
    /// <param name="path">The command's input.</param>
    /// <param name="game">The install's game.</param>
    /// <param name="root">The install root.</param>
    /// <returns>True for a Fallout install.</returns>
    public static bool IsInstall(string path, out BethesdaGame game, out string root)
    {
        root = string.Empty;
        game = default;
        if (!Directory.Exists(path) || !FalloutScriptInstall.TryLocate(path, out game, out var found))
        {
            return false;
        }

        root = found;
        return true;
    }

    /// <summary>Whether a file is a lone compiled Fallout script, which this route refuses.</summary>
    /// <param name="path">The command's input.</param>
    /// <returns>True for a <c>.INT</c> file.</returns>
    public static bool IsLoneScript(string path)
    {
        return File.Exists(path)
               && string.Equals(Path.GetExtension(path), FalloutScriptInstall.ScriptExtension,
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Runs the route; see the class remarks.</summary>
    /// <param name="root">The install root.</param>
    /// <param name="game">Its game.</param>
    /// <param name="request">The command line.</param>
    /// <param name="extension">The validated <c>--ext</c>, or null.</param>
    /// <param name="decompiled">The validated <c>--decompiled</c>.</param>
    /// <param name="selectors">The validated <c>--id</c> values.</param>
    /// <param name="output">Where the summary goes (stdout).</param>
    /// <param name="error">Where status and error lines go (stderr).</param>
    /// <param name="cancellationToken">Cancels the export between scripts.</param>
    /// <returns>The process exit code.</returns>
    public static int Run(
        string root,
        BethesdaGame game,
        ExportScriptsCommand.Request request,
        string? extension,
        ScriptDecompiledPolicy decompiled,
        IReadOnlyList<ExportScriptsCommand.IdSelector> selectors,
        IAnsiConsole output,
        IAnsiConsole error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(selectors);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (request.BuildLabel is not null)
        {
            return Fail(error, CliText.Format("Cli_FalloutScripts_OptionRefused", "--build-label"));
        }

        if (decompiled != ScriptDecompiledPolicy.Missing)
        {
            return Fail(error, CliText.Format("Cli_FalloutScripts_OptionRefused",
                "--decompiled " + ScriptExportOptions.FormatDecompiledPolicy(decompiled)));
        }

        if (request.Overwrite)
        {
            return Fail(error, CliText.Get("Cli_FalloutScripts_OverwriteRefused"));
        }

        if (selectors.FirstOrDefault(static s => s.FormId is not null) is { } formId)
        {
            return Fail(error, CliText.Format("Cli_FalloutScripts_FormIdRefused", formId.Text));
        }

        // A damaged archive (an InvalidDataException from the mount, the listing or a read) is the command's refusal,
        // never an escaping exception: the install is opened inside the try.
        try
        {
            using var install = FalloutScriptInstall.Open(game, root);
            return Export(install, root, request, extension, selectors, output, error, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or InvalidDataException)
        {
            return Fail(error, CliText.Format("Cli_FalloutScripts_Failed", exception.Message));
        }
    }

    /// <summary>
    ///     The route over an opened install: lists, selects, plans and writes, then prints the summary. A damaged
    ///     archive met while listing or reading is the command's refusal (exit 1), never an escaping exception.
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="root">The install root, for the messages.</param>
    /// <param name="request">The command line.</param>
    /// <param name="extension">The validated <c>--ext</c>, or null.</param>
    /// <param name="selectors">The validated <c>--id</c> values (stems).</param>
    /// <param name="output">Where the summary goes (stdout).</param>
    /// <param name="error">Where status and error lines go (stderr).</param>
    /// <param name="cancellationToken">Cancels the export between scripts.</param>
    /// <returns>The process exit code.</returns>
    public static int Export(
        FalloutScriptInstall install,
        string root,
        ExportScriptsCommand.Request request,
        string? extension,
        IReadOnlyList<ExportScriptsCommand.IdSelector> selectors,
        IAnsiConsole output,
        IAnsiConsole error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(selectors);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var table = FalloutScriptOpcodeTable.For(install.Game);
        var gameName = FalloutScriptOpcodeTable.GameName(install.Game);
        try
        {
            error.WriteLine(CliText.Format("Cli_FalloutScripts_Reading", gameName, root, table.Label));
            var scripts = install.ListScripts(cancellationToken);
            if (scripts.Count == 0)
            {
                return Fail(error, CliText.Format("Cli_FalloutScripts_NoScripts", root));
            }

            var selected = SelectScripts(scripts, selectors, request.Filter, root, error);
            if (selected is null)
            {
                return 1;
            }

            if (!TryPlan(selected, request.OutputDirectory, extension ?? DefaultExtension, error, out var planned))
            {
                return 1;
            }

            var summary = Write(install, planned, cancellationToken);
            output.WriteLine(CliText.Format("Cli_FalloutScripts_Summary", summary.Files.Count, gameName, root,
                summary.OutputDirectory));
            output.WriteLine(CliText.Format("Cli_FalloutScripts_SummaryTable", table.Label));
            output.WriteLine(CliText.Format("Cli_FalloutScripts_SummaryConditions", summary.Broken, summary.Unread));
            output.WriteLine(CliText.Format("Cli_FalloutScripts_SummaryHarmless", summary.Harmless));
            output.WriteLine(CliText.Format("Cli_FalloutScripts_SummaryUnlisted", summary.Unlisted));
            output.WriteLine(CliText.Format("Cli_FalloutScripts_SummaryFiles", summary.Files.Count));
            return 0;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or InvalidDataException)
        {
            return Fail(error, CliText.Format("Cli_FalloutScripts_Failed", exception.Message));
        }
    }

    /// <summary>
    ///     Writes one listing per planned script, reading and listing each in turn (nothing is kept for the whole
    ///     install). Separate from <see cref="Run" /> so a test drives it over a synthetic mount.
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="planned">Each script and its target path, checked by the planner.</param>
    /// <param name="cancellationToken">Cancels between scripts.</param>
    /// <returns>What was written.</returns>
    public static FalloutScriptExportSummary Write(
        FalloutScriptInstall install,
        IReadOnlyList<(FalloutScriptSourceFile Script, string Path)> planned,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(planned);
        var context = install.ListingContext;
        var files = new List<string>(planned.Count);
        int broken = 0, harmless = 0, unread = 0, unlisted = 0;
        var directory = planned.Count > 0 ? Path.GetDirectoryName(planned[0].Path)! : string.Empty;
        if (planned.Count > 0)
        {
            Directory.CreateDirectory(directory);
        }

        foreach (var (script, path) in planned)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string text;
            if (install.TryReadScript(script, out var file, out var why))
            {
                text = FalloutScriptListing.Write(file, context);
                if (file.Conditions.Any(static c => !IsHarmless(c.Kind)))
                {
                    broken++;
                }
                else if (file.Conditions.Count > 0)
                {
                    harmless++;
                }
            }
            else
            {
                var size = install.Read(script.Path)?.Length ?? 0;
                text = FalloutScriptListing.WriteUnread(Path.GetFileName(script.Path), install.Game, size, why);
                unread++;
            }

            if (context.List is { } list && !list.IsListed(script.Stem))
            {
                unlisted++;
            }

            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = Utf8WithoutBom.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
            }

            files.Add(path);
        }

        return new FalloutScriptExportSummary(directory, files, broken, harmless, unread, unlisted);
    }

    /// <summary>The conditions that are no fault: a result nothing pops, a string stored as a value.</summary>
    private static bool IsHarmless(FalloutScriptConditionKind kind)
    {
        return kind is FalloutScriptConditionKind.LeakedResult or FalloutScriptConditionKind.StringValueAsName;
    }

    /// <summary>
    ///     Plans every target before anything is written: <c>&lt;stem&gt;&lt;extension&gt;</c> in the output directory.
    ///     Refuses, writing nothing, a stem that cannot name a file on every host, two stems equal ignoring case, and a
    ///     target that exists.
    /// </summary>
    public static bool TryPlan(
        IReadOnlyList<FalloutScriptSourceFile> scripts,
        string outputDirectory,
        string extension,
        IAnsiConsole error,
        out List<(FalloutScriptSourceFile Script, string Path)> planned)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(error);
        planned = new List<(FalloutScriptSourceFile Script, string Path)>(scripts.Count);
        var directory = Path.GetFullPath(outputDirectory);
        var normalized = ScriptExportFileNamer.NormalizeExtension(extension);
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            if (!IsUsableStem(script.Stem))
            {
                Fail(error, CliText.Format("Cli_FalloutScripts_NameUnusable", script.Path));
                return false;
            }

            var fileName = script.Stem + normalized;
            if (owners.TryGetValue(fileName, out var other))
            {
                Fail(error, CliText.Format("Cli_FalloutScripts_NamesCollide", other, script.Path, fileName));
                return false;
            }

            owners[fileName] = script.Path;
            planned.Add((script, Path.Combine(directory, fileName)));
        }

        var existing = planned.Where(p => File.Exists(p.Path) || Directory.Exists(p.Path)).Select(p => p.Path).ToList();
        if (existing.Count == 0)
        {
            return true;
        }

        Fail(error, CliText.Format("Cli_FalloutScripts_Exists", existing.Count));
        foreach (var path in existing.Take(10))
        {
            error.WriteLine("  " + path);
        }

        return false;
    }

    private static List<FalloutScriptSourceFile>? SelectScripts(
        IReadOnlyList<FalloutScriptSourceFile> scripts,
        IReadOnlyList<ExportScriptsCommand.IdSelector> selectors,
        string? filter,
        string root,
        IAnsiConsole error)
    {
        var matched = new bool[selectors.Count];
        var selected = new List<FalloutScriptSourceFile>();
        foreach (var script in scripts)
        {
            var include = selectors.Count == 0;
            for (var i = 0; i < selectors.Count; i++)
            {
                if (string.Equals(selectors[i].EditorId, script.Stem, StringComparison.OrdinalIgnoreCase))
                {
                    matched[i] = true;
                    include = true;
                }
            }

            if (include && !string.IsNullOrEmpty(filter))
            {
                include = script.Stem.Contains(filter, StringComparison.OrdinalIgnoreCase);
            }

            if (include)
            {
                selected.Add(script);
            }
        }

        var unmatched = selectors.Where((_, i) => !matched[i]).ToList();
        foreach (var selector in unmatched)
        {
            Fail(error, CliText.Format("Cli_FalloutScripts_IdUnmatched", selector.Text, root));
        }

        if (unmatched.Count > 0)
        {
            return null;
        }

        if (selected.Count == 0 && !string.IsNullOrEmpty(filter))
        {
            Fail(error, CliText.Format("Cli_FalloutScripts_FilterEmpty", root, filter));
            return null;
        }

        return selected;
    }

    /// <summary>
    ///     A stem every host can use as a file name: printable, no path or wildcard character, no device name.
    /// </summary>
    private static bool IsUsableStem(string stem)
    {
        if (stem.Length == 0 || stem[^1] is ' ' or '.' || stem[0] == ' ')
        {
            return false;
        }

        foreach (var c in stem)
        {
            if (char.IsControl(c) || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*')
            {
                return false;
            }
        }

        if (DeviceNames.Contains(stem, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return !(stem.Length == 4 && char.IsAsciiDigit(stem[3])
                                  && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                                      || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)));
    }

    private static int Fail(IAnsiConsole error, string message)
    {
        error.MarkupLine($"[red]{Markup.Escape(CliText.Get("Cli_Common_ErrorPrefix"))}[/] {Markup.Escape(message)}");
        return 1;
    }
}
