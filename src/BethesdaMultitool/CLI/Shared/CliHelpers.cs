using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games.Sources;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>
///     Shared utility methods for CLI commands.
/// </summary>
internal static class CliHelpers
{
    /// <summary>
    ///     <see cref="ResolveAnalysisInputOn" />, printing to the standard console.
    /// </summary>
    internal static AnalysisFileType? ResolveAnalysisInput(string path, out string analysisPath,
        CancellationToken cancellationToken = default) =>
        ResolveAnalysisInputOn(path, out analysisPath, AnsiConsole.Console, cancellationToken);

    /// <summary>
    ///     Resolves an analysis input for the format-agnostic commands (stats/list/show). Returns
    ///     the detected type, or null after printing an error when the path names nothing analyzable.
    ///     <para>
    ///         The input is normally a file, but a classic pre-plugin-era game has no single file to
    ///         point at — its install directory is the unit, so a directory a game profile claims is
    ///         accepted too. Explore's marker-confirmed wrappers (Arena's ARENA, Daggerfall's DF\DAGGER)
    ///         resolve to their data child, and a game's program (FalloutNV.exe, default.xex, FALL.EXE) or
    ///         install folder resolves, through the same planner, to its master or classic root once the
    ///         game's data confirms it, with one line naming what was found. Folders of plugins without one
    ///         game's master, unrelated directories, programs no data confirms and missing paths remain
    ///         errors.
    ///     </para>
    /// </summary>
    /// <param name="path">The selected file, program or install directory.</param>
    /// <param name="analysisPath">
    ///     The reader input; unchanged except for an accepted wrapper, program or install folder.
    /// </param>
    /// <param name="console">
    ///     Where the found line and the errors are printed: a command whose standard output is a document
    ///     (<c>esm records</c>) passes one that writes to standard error.
    /// </param>
    /// <param name="cancellationToken">Cancels the existing bounded source-planner discovery.</param>
    /// <returns>The detected type, or null after reporting an unsupported directory, program or missing file.</returns>
    internal static AnalysisFileType? ResolveAnalysisInputOn(string path, out string analysisPath,
        IAnsiConsole console, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(console);
        analysisPath = path;
        var fileType = FileTypeDetector.Detect(path);
        if (fileType == AnalysisFileType.ClassicGameData)
        {
            return fileType;
        }

        if (File.Exists(path))
        {
            if (fileType != AnalysisFileType.Unknown || ExecutableFormats.Detect(path) == ExecutableFormat.None)
            {
                return fileType;
            }

            var program = ExploreSourcePlanner.Create(path, cancellationToken);
            if (PlacedAnalysisPath(program) is { } target)
            {
                analysisPath = target;
                ReportFound(program.Resolution, console);
                return program.AnalysisType;
            }

            ReportNotFound(program.Resolution, path, console);
            return null;
        }

        if (Directory.Exists(path))
        {
            var plan = ExploreSourcePlanner.Create(path, cancellationToken);
            if (plan.AnalysisType == AnalysisFileType.ClassicGameData && plan.AnalysisPath is { } root)
            {
                analysisPath = root;
                return AnalysisFileType.ClassicGameData;
            }

            if (plan.AnalysisType == AnalysisFileType.EsmFile &&
                plan.Resolution is { Kind: GameSourceKind.Install } &&
                plan.AnalysisPath is { } master)
            {
                analysisPath = master;
                ReportFound(plan.Resolution, console);
                return AnalysisFileType.EsmFile;
            }

            console.MarkupLine($"[red]{Markup.Escape(CliText.Get("Cli_Common_ErrorPrefix"))}[/] " +
                Markup.Escape(CliText.Format("Cli_Common_UnsupportedAnalysisDirectory", path)));
            return null;
        }

        console.MarkupLine($"[red]{Markup.Escape(CliText.Get("Cli_Common_ErrorPrefix"))}[/] " +
            Markup.Escape(CliText.Format("Cli_Common_FileNotFound", path)));
        return null;
    }

    /// <summary>
    ///     For the commands that open their source through <see cref="ExploreSourcePlanner" /> and
    ///     <c>BethesdaBrowseSource</c> (<c>assets list</c>, <c>assets export</c>, <c>dialogue audio</c>,
    ///     <c>dialogue audio-catalog</c>): when the plan is a program that no game data confirms, prints the
    ///     resolver's sentence as an error exactly as <see cref="ResolveAnalysisInput" /> does for <c>stats</c>,
    ///     <c>list</c> and <c>show</c> (the same rule, <see cref="PlacedAnalysisPath" />, and the same line,
    ///     <see cref="ReportNotFound" />) and returns true: the caller then exits 1, as those commands do, without
    ///     opening the program as an archive. False for every other plan, a program placed at its install included,
    ///     which the caller opens as before.
    /// </summary>
    /// <param name="plan">The planner's plan of the command's source.</param>
    /// <returns>True when the sentence was printed.</returns>
    internal static bool ReportUnplacedProgram(ExploreSourcePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Resolution is not { Input: GameSourceInput.Executable } resolution ||
            PlacedAnalysisPath(plan) is not null)
        {
            return false;
        }

        ReportNotFound(resolution, plan.SourcePath);
        return true;
    }

    /// <summary>
    ///     The record source a plan places, or null when it places none (for a program: no game data confirmed it).
    /// </summary>
    /// <param name="plan">The planner's plan.</param>
    /// <returns>The analysis path when the plan names one with a known type, else null.</returns>
    private static string? PlacedAnalysisPath(ExploreSourcePlan plan)
    {
        return plan.AnalysisType != AnalysisFileType.Unknown ? plan.AnalysisPath : null;
    }

    /// <summary>Prints the one line naming the game a program or install folder resolved to, if any.</summary>
    /// <param name="resolution">The planner's resolution, or null.</param>
    /// <param name="console">Where the line is printed; the standard console when null.</param>
    private static void ReportFound(GameSourceResolution? resolution, IAnsiConsole? console = null)
    {
        if (resolution is not null && GameSourceText.FoundLine(resolution, CliText.Catalog) is { } line)
        {
            (console ?? AnsiConsole.Console).MarkupLine(Markup.Escape(line));
        }
    }

    /// <summary>Prints, as an error, the one sentence saying what a program's data was looked for as.</summary>
    /// <param name="resolution">The planner's resolution, or null.</param>
    /// <param name="path">The program, named when no sentence applies.</param>
    /// <param name="console">Where the sentence is printed; the standard console when null.</param>
    private static void ReportNotFound(GameSourceResolution? resolution, string path, IAnsiConsole? console = null)
    {
        var sentence = resolution is null ? null : GameSourceText.Sentence(resolution, CliText.Catalog);
        (console ?? AnsiConsole.Console).MarkupLine($"[red]{Markup.Escape(CliText.Get("Cli_Common_ErrorPrefix"))}[/] " +
            Markup.Escape(sentence ?? path));
    }

    /// <summary>
    ///     Display label for an analysis input — the file name, or the directory name when the
    ///     input is a classic install root (whose trailing separator would otherwise print empty).
    /// </summary>
    internal static string InputLabel(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(name) ? path : name;
    }

    /// <summary>
    ///     Captures Spectre.Console output to a plain-text string (no ANSI escape codes).
    ///     Used for file export — eliminates the need for duplicate plain-text rendering methods.
    /// </summary>
    internal static string CaptureSpectreOutput(Action<IAnsiConsole> render)
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            // CI profile enrichers can re-enable ANSI even when explicitly disabled above.
            // File captures must retain their plain-text contract in every host environment.
            Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
        });
        render(console);
        return writer.ToString();
    }

    internal static string FormatSize(long bytes)
    {
        return bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
            < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024.0):F1} MB",
            _ => $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB"
        };
    }

    internal static string FormatSize(uint bytes)
    {
        return FormatSize((long)bytes);
    }

    internal static uint? ParseFormId(string? formIdStr)
    {
        if (string.IsNullOrWhiteSpace(formIdStr))
        {
            return null;
        }

        var str = formIdStr.Trim();
        if (str.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            str = str[2..];
        }

        return uint.TryParse(str, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result)
            ? result
            : null;
    }

    /// <summary>
    ///     Resolves a dump-path argument that may be a single file or a directory of .dmp files.
    ///     A path to an existing file yields just that file (full path); a directory is enumerated
    ///     for *.dmp, excluding test-host hangdumps. Returns null when the path exists as neither,
    ///     and an empty list when the directory holds no matching dumps. Ordering is by full path
    ///     (ordinal, case-insensitive) unless <paramref name="orderByLastWriteTime" /> is set, in
    ///     which case dumps are ordered oldest-capture-first by LastWriteTimeUtc.
    /// </summary>
    internal static List<string>? DiscoverDumps(
        string input, SearchOption searchOption, bool orderByLastWriteTime = false)
    {
        if (File.Exists(input))
        {
            return [Path.GetFullPath(input)];
        }

        if (!Directory.Exists(input))
        {
            return null;
        }

        var files = Directory.EnumerateFiles(input, "*.dmp", searchOption)
            .Where(p => !Path.GetFileName(p).Contains("hangdump", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFullPath);

        return orderByLastWriteTime
            ? files.OrderBy(f => new FileInfo(f).LastWriteTimeUtc).ToList()
            : files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static string CsvEscape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
