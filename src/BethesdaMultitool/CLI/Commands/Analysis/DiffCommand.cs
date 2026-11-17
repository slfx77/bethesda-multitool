using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>
///     Format-agnostic record comparison. Works on any combination of ESM, DMP, ESP files.
///     Compares parsed records by FormID across two files.
///     <para>
///         Each side is resolved on its own by the resolver <c>stats</c>, <c>list</c> and <c>show</c> use
///         (<see cref="CliHelpers.ResolveAnalysisInput" />): a plugin, a dump, a game's program, an install folder
///         or a disc image, so two classic installs given as folders compare like two plugins, and a folder may face a
///         file. A side the resolver refuses prints its sentence and exits 1.
///     </para>
/// </summary>
public static class DiffCommand
{
    public static Command Create()
    {
        var command = new Command("diff", CliText.Get("Cli_DiffCommand_Create_command_Help"));

        var fileAArg = new Argument<string>("fileA") { Description = CliText.Get("Cli_DiffCommand_Create_fileAArg_Help") };
        var fileBArg = new Argument<string>("fileB") { Description = CliText.Get("Cli_DiffCommand_Create_fileBArg_Help") };
        var typeOpt = new Option<string?>("-t", "--type")
        {
            Description = CliText.Get("Cli_DiffCommand_Create_typeOpt_Help")
        };
        var filterOpt = new Option<string?>("-f", "--filter")
        {
            Description = CliText.Get("Cli_DiffCommand_Create_filterOpt_Help")
        };
        var formIdOpt = new Option<string?>("--formid")
        {
            Description = CliText.Get("Cli_DiffCommand_Create_formIdOpt_Help")
        };
        var limitOpt = new Option<int>("-l", "--limit")
        {
            Description = CliText.Get("Cli_DiffCommand_Create_limitOpt_Help"),
            DefaultValueFactory = _ => 20
        };

        command.Arguments.Add(fileAArg);
        command.Arguments.Add(fileBArg);
        command.Options.Add(typeOpt);
        command.Options.Add(filterOpt);
        command.Options.Add(formIdOpt);
        command.Options.Add(limitOpt);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var fileA = parseResult.GetValue(fileAArg)!;
            var fileB = parseResult.GetValue(fileBArg)!;
            var type = parseResult.GetValue(typeOpt);
            var filter = parseResult.GetValue(filterOpt);
            var formIdStr = parseResult.GetValue(formIdOpt);
            var limit = parseResult.GetValue(limitOpt);

            return await RunDiffAsync(fileA, fileB, type, filter, formIdStr, limit, cancellationToken);
        });

        return command;
    }

    private static async Task<int> RunDiffAsync(string fileA, string fileB,
        string? typeFilter, string? nameFilter, string? formIdStr, int limit,
        CancellationToken cancellationToken)
    {
        // Side A at 0, side B at 1; both are disposed in the finally, also when the other side throws.
        var results = new UnifiedAnalysisResult?[2];
        try
        {
            // Each side resolves on its own, through the one resolver of stats, list and show, which prints the
            // reason ("File not found", "Unsupported analysis directory", what a program's data was looked for as)
            // before it returns null. A side it places elsewhere (an install folder's master, a wrapper's data
            // folder) is analyzed at that place and named, in the heading, by the input as given.
            if (CliHelpers.ResolveAnalysisInput(fileA, out var analysisPathA, cancellationToken) is not { } fileTypeA)
            {
                return 1;
            }

            if (CliHelpers.ResolveAnalysisInput(fileB, out var analysisPathB, cancellationToken) is not { } fileTypeB)
            {
                return 1;
            }

            // Parsed after both sides resolve, inside the try: a missing side is reported first, and a malformed
            // value prints "Error: <message>" through the catch below instead of escaping as an exception.
            uint? targetFormId = null;
            if (!string.IsNullOrEmpty(formIdStr))
            {
                targetFormId = formIdStr.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? Convert.ToUInt32(formIdStr, 16)
                    : uint.Parse(formIdStr, NumberStyles.HexNumber);
            }

            var (labelA, labelB) = SideLabels(fileA, fileB);
            AnsiConsole.MarkupLine(
                $"[bold]Diff:[/] [cyan]{Markup.Escape(labelA)}[/] ({fileTypeA}) vs " +
                $"[cyan]{Markup.Escape(labelB)}[/] ({fileTypeB})");

            // Analyze both files
            await AnsiConsole.Progress()
                .Columns(
                    new TaskDescriptionColumn(),
                    new ProgressBarColumn(),
                    new PercentageColumn(),
                    new SpinnerColumn())
                .StartAsync(async ctx =>
                {
                    var taskA = ctx.AddTask($"Analyzing {Markup.Escape(labelA)}...", maxValue: 100);
                    var progressA = new Progress<AnalysisProgress>(p =>
                    {
                        taskA.Description = $"A: {p.Phase}";
                        taskA.Value = p.PercentComplete;
                    });

                    results[0] = await UnifiedAnalyzer.AnalyzeAsync(analysisPathA, progressA, cancellationToken);

                    var taskB = ctx.AddTask($"Analyzing {Markup.Escape(labelB)}...", maxValue: 100);
                    var progressB = new Progress<AnalysisProgress>(p =>
                    {
                        taskB.Description = $"B: {p.Phase}";
                        taskB.Value = p.PercentComplete;
                    });

                    results[1] = await UnifiedAnalyzer.AnalyzeAsync(analysisPathB, progressB, cancellationToken);
                });

            var loadedA = results[0] ?? throw new InvalidOperationException("Side A was not analyzed.");
            var loadedB = results[1] ?? throw new InvalidOperationException("Side B was not analyzed.");
            var flatA = RecordFlattener.Flatten(loadedA.Records);
            var flatB = RecordFlattener.Flatten(loadedB.Records);

            // Apply filters
            if (!string.IsNullOrEmpty(typeFilter))
            {
                flatA = flatA.Where(r => r.Type.Equals(typeFilter, StringComparison.OrdinalIgnoreCase)).ToList();
                flatB = flatB.Where(r => r.Type.Equals(typeFilter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrEmpty(nameFilter))
            {
                flatA = flatA.Where(r =>
                        (r.EditorId?.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (r.DisplayName?.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
                flatB = flatB.Where(r =>
                        (r.EditorId?.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (r.DisplayName?.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
            }

            if (targetFormId.HasValue)
            {
                flatA = flatA.Where(r => r.FormId == targetFormId.Value).ToList();
                flatB = flatB.Where(r => r.FormId == targetFormId.Value).ToList();
            }

            WritePositionalIdsWarning(loadedA, loadedB, flatA, flatB);

            // Build lookups
            var lookupA = flatA.GroupBy(r => r.FormId).ToDictionary(g => g.Key, g => g.First());
            var lookupB = flatB.GroupBy(r => r.FormId).ToDictionary(g => g.Key, g => g.First());

            var allFormIds = lookupA.Keys.Union(lookupB.Keys).OrderBy(x => x).ToList();

            // Classify differences
            var onlyInA = new List<RecordFlattener.FlatRecord>();
            var onlyInB = new List<RecordFlattener.FlatRecord>();
            var changed = new List<(RecordFlattener.FlatRecord A, RecordFlattener.FlatRecord B)>();
            var same = 0;

            foreach (var fid in allFormIds)
            {
                var hasA = lookupA.TryGetValue(fid, out var recA);
                var hasB = lookupB.TryGetValue(fid, out var recB);

                if (hasA && !hasB)
                {
                    onlyInA.Add(recA!);
                }
                else if (!hasA && hasB)
                {
                    onlyInB.Add(recB!);
                }
                else if (hasA && hasB)
                {
                    // Compare key fields
                    if (recA!.EditorId != recB!.EditorId ||
                        recA.DisplayName != recB.DisplayName ||
                        recA.Type != recB.Type)
                    {
                        changed.Add((recA, recB));
                    }
                    else
                    {
                        same++;
                    }
                }
            }

            // Display summary
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine("[bold]Summary:[/]");
            AnsiConsole.MarkupLine($"  File A records (filtered): {flatA.Count}");
            AnsiConsole.MarkupLine($"  File B records (filtered): {flatB.Count}");
            AnsiConsole.MarkupLine($"  [green]Identical:[/] {same}");
            AnsiConsole.MarkupLine($"  [yellow]Only in A:[/] {onlyInA.Count}");
            AnsiConsole.MarkupLine($"  [cyan]Only in B:[/] {onlyInB.Count}");
            AnsiConsole.MarkupLine($"  [red]Changed:[/] {changed.Count}");

            // Show details
            if (onlyInA.Count > 0)
            {
                AnsiConsole.WriteLine();
                AnsiConsole.MarkupLine($"[yellow bold]Only in {Markup.Escape(labelA)}:[/]");
                CliTableBuilder.WriteRecordTable(onlyInA, limit);
            }

            if (onlyInB.Count > 0)
            {
                AnsiConsole.WriteLine();
                AnsiConsole.MarkupLine($"[cyan bold]Only in {Markup.Escape(labelB)}:[/]");
                CliTableBuilder.WriteRecordTable(onlyInB, limit);
            }

            if (changed.Count > 0)
            {
                AnsiConsole.WriteLine();
                AnsiConsole.MarkupLine("[red bold]Changed records:[/]");
                var table = new Table();
                table.AddColumn("FormID");
                table.AddColumn("Type");
                table.AddColumn("EditorID (A)");
                table.AddColumn("EditorID (B)");
                table.AddColumn("Name (A)");
                table.AddColumn("Name (B)");

                foreach (var (a, b) in changed.Take(limit))
                {
                    table.AddRow(
                        $"0x{a.FormId:X8}",
                        Markup.Escape(a.Type),
                        Markup.Escape(a.EditorId ?? ""),
                        Markup.Escape(b.EditorId ?? ""),
                        Markup.Escape(a.DisplayName ?? ""),
                        Markup.Escape(b.DisplayName ?? ""));
                }

                AnsiConsole.Write(table);
                if (changed.Count > limit)
                {
                    AnsiConsole.MarkupLine($"[grey]... {changed.Count - limit} more[/]");
                }
            }

            // Type breakdown
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine("[bold]Type breakdown:[/]");
            var typeSummary = new Dictionary<string, (int countA, int countB)>();

            foreach (var r in flatA)
            {
                if (!typeSummary.TryGetValue(r.Type, out var existing))
                {
                    existing = (0, 0);
                }

                typeSummary[r.Type] = (existing.countA + 1, existing.countB);
            }

            foreach (var r in flatB)
            {
                if (!typeSummary.TryGetValue(r.Type, out var existing))
                {
                    existing = (0, 0);
                }

                typeSummary[r.Type] = (existing.countA, existing.countB + 1);
            }

            var typeTable = new Table();
            typeTable.AddColumn("Type");
            typeTable.AddColumn(new TableColumn("File A").RightAligned());
            typeTable.AddColumn(new TableColumn("File B").RightAligned());
            typeTable.AddColumn(new TableColumn("Delta").RightAligned());

            foreach (var (type, (countA, countB)) in typeSummary.OrderByDescending(x =>
                         Math.Abs(x.Value.countA - x.Value.countB)))
            {
                var delta = countB - countA;
                var deltaStr = delta switch
                {
                    > 0 => $"[green]+{delta}[/]",
                    < 0 => $"[red]{delta}[/]",
                    _ => "[grey]0[/]"
                };

                typeTable.AddRow(Markup.Escape(type), countA.ToString(), countB.ToString(), deltaStr);
            }

            AnsiConsole.Write(typeTable);

            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
        finally
        {
            results[1]?.Dispose();
            results[0]?.Dispose();
        }
    }

    /// <summary>
    ///     The two sides' labels: each input's <see cref="CliHelpers.InputLabel" />. When the two are equal (two
    ///     builds' <c>GR.ARC</c>) and the inputs are different paths, each is followed by the name of the nearest
    ///     folder above it where the two paths differ ("GR.ARC (build-a)"), so the lists say which side; the same path
    ///     keeps its plain label on both sides.
    /// </summary>
    /// <param name="fileA">The first input as given.</param>
    /// <param name="fileB">The second input as given.</param>
    /// <returns>The labels of A and B.</returns>
    private static (string A, string B) SideLabels(string fileA, string fileB)
    {
        var labelA = CliHelpers.InputLabel(fileA);
        var labelB = CliHelpers.InputLabel(fileB);
        if (!string.Equals(labelA, labelB, StringComparison.Ordinal))
        {
            return (labelA, labelB);
        }

        var folderA = Path.GetDirectoryName(Path.GetFullPath(TrimSeparators(fileA)));
        var folderB = Path.GetDirectoryName(Path.GetFullPath(TrimSeparators(fileB)));
        while (folderA is not null && folderB is not null)
        {
            var nameA = Path.GetFileName(folderA);
            var nameB = Path.GetFileName(folderB);
            if (!string.Equals(nameA, nameB, StringComparison.OrdinalIgnoreCase))
            {
                return ($"{labelA} ({nameA})", $"{labelB} ({nameB})");
            }

            folderA = Path.GetDirectoryName(folderA);
            folderB = Path.GetDirectoryName(folderB);
        }

        return (labelA, labelB);
    }

    private static string TrimSeparators(string path)
    {
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    /// <summary>
    ///     Prints one warning line when the compared (filtered) records hold a type its classic record source numbers
    ///     by position (<see cref="ClassicPositionalIds" />) and the two sides are not the same loaded source: such
    ///     records pair by position across builds, not by identity. Nothing else changes, the exit code included.
    /// </summary>
    private static void WritePositionalIdsWarning(UnifiedAnalysisResult resultA, UnifiedAnalysisResult resultB,
        List<RecordFlattener.FlatRecord> flatA, List<RecordFlattener.FlatRecord> flatB)
    {
        // The same loaded source on both sides (a folder against itself, or against the pack inside it, which loads
        // as the install that holds it: both results carry the install root) pairs every record with itself.
        if (resultA.FilePath.Length > 0 && resultB.FilePath.Length > 0 &&
            string.Equals(Path.GetFullPath(resultA.FilePath), Path.GetFullPath(resultB.FilePath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return;
        }

        var types = ClassicPositionalIds.TypesAmong(resultA.Records.Game, flatA.Select(static r => r.Type))
            .Concat(ClassicPositionalIds.TypesAmong(resultB.Records.Game, flatB.Select(static r => r.Type)))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (types.Count == 0)
        {
            return;
        }

        AnsiConsole.MarkupLine("[yellow]" + Markup.Escape(CliText.Format("Cli_DiffCommand_PositionalIds",
            string.Join(", ", types))) + "[/]");
    }
}
