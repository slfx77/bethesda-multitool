using System.CommandLine;
using BethesdaMultitool.Core.Analysis;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>
///     Format-agnostic record browsing. Works on ESM, DMP, and ESP files.
///     Equivalent to the GUI's Data Browser tab.
/// </summary>
public static class ListCommand
{
    public static Command Create()
    {
        var command = new Command("list", CliText.Get("Cli_ListCommand_Create_command_Help"));

        var fileArg = new Argument<string>("file") { Description = CliText.Get("Cli_ListCommand_Create_fileArg_Help") };
        var typeOpt = new Option<string?>("-t", "--type")
        {
            Description = CliText.Get("Cli_ListCommand_Create_typeOpt_Help")
        };
        var filterOpt = new Option<string?>("-f", "--filter")
        {
            Description = CliText.Get("Cli_ListCommand_Create_filterOpt_Help")
        };
        var limitOpt = new Option<int>("-l", "--limit")
        {
            Description = CliText.Get("Cli_ListCommand_Create_limitOpt_Help"),
            DefaultValueFactory = _ => 50
        };

        command.Arguments.Add(fileArg);
        command.Options.Add(typeOpt);
        command.Options.Add(filterOpt);
        command.Options.Add(limitOpt);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var filePath = parseResult.GetValue(fileArg)!;
            var type = parseResult.GetValue(typeOpt);
            var filter = parseResult.GetValue(filterOpt);
            var limit = parseResult.GetValue(limitOpt);

            return await RunListAsync(filePath, type, filter, limit, cancellationToken);
        });

        return command;
    }

    private static async Task<int> RunListAsync(string filePath, string? typeFilter,
        string? nameFilter, int limit, CancellationToken cancellationToken)
    {
        try
        {
            if (CliHelpers.ResolveAnalysisInput(filePath, out var analysisPath, cancellationToken) is not { } fileType)
            {
                return 1;
            }

            AnsiConsole.MarkupLine($"[bold]List:[/] [cyan]{Markup.Escape(CliHelpers.InputLabel(filePath))}[/] ({fileType})");

            using var result = await CliProgressRunner.RunWithProgressAsync(
                "Analyzing...",
                (progress, ct) => UnifiedAnalyzer.AnalyzeAsync(analysisPath, progress, ct),
                cancellationToken);

            var entries = RecordFlattener.Flatten(result.Records);

            // Apply filters
            if (!string.IsNullOrEmpty(typeFilter))
            {
                entries = entries.Where(e =>
                    e.Type.Equals(typeFilter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrEmpty(nameFilter))
            {
                entries = entries.Where(e =>
                        (e.EditorId?.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (e.DisplayName?.Contains(nameFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();
            }

            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"[bold]{entries.Count} records[/] match filters");

            if (entries.Count == 0)
            {
                return 0;
            }

            // Display table
            CliTableBuilder.WriteRecordTable(entries, limit);

            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
    }
}
