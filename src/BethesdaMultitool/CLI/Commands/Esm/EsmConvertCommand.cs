using System.CommandLine;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Formats.Esm.Conversion;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Esm;

/// <summary>
///     Commands for converting Xbox 360 ESM files to PC format.
/// </summary>
public static class EsmConvertCommand
{
    /// <summary>
    ///     Creates the 'convert' command for converting Xbox 360 ESM to PC format.
    /// </summary>
    public static Command CreateConvertCommand()
    {
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_EsmConvertCommand_CreateConvertCommand_inputArg_Help") };
        var outputOpt = new Option<string?>("-o", "--output") { Description = CliText.Get("Cli_EsmConvertCommand_CreateConvertCommand_outputOpt_Help") };
        var verboseOpt = new Option<bool>("-v", "--verbose") { Description = CliText.Get("Cli_EsmConvertCommand_CreateConvertCommand_verboseOpt_Help") };
        var skipLandOpt = new Option<string[]>("--skip-land")
        {
            Description = CliText.Get("Cli_EsmConvertCommand_CreateConvertCommand_skipLandOpt_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var skipTypeOpt = new Option<string[]>("--skip-type")
        {
            Description = CliText.Get("Cli_EsmConvertCommand_CreateConvertCommand_skipTypeOpt_Help"),
            AllowMultipleArgumentsPerToken = true
        };

        var command = new Command("convert", CliText.Get("Cli_EsmConvertCommand_CreateConvertCommand_command_Help"));
        command.Arguments.Add(inputArg);
        command.Options.Add(outputOpt);
        command.Options.Add(verboseOpt);
        command.Options.Add(skipLandOpt);
        command.Options.Add(skipTypeOpt);

        command.SetAction(parseResult =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var output = parseResult.GetValue(outputOpt);
            var verbose = parseResult.GetValue(verboseOpt);

            if (string.IsNullOrEmpty(output))
            {
                output = EnvironmentVariables.Get(EnvironmentVariables.Cli.EsmOutputPath);
            }

            if (string.IsNullOrEmpty(output))
            {
                output = Path.ChangeExtension(input, ".pc.esm");
            }

            Convert(input, output, verbose);
        });

        return command;
    }

    /// <summary>
    ///     Main conversion method.
    /// </summary>
    private static void Convert(string inputPath, string outputPath, bool verbose)
    {
        if (!File.Exists(inputPath))
        {
            AnsiConsole.MarkupLine($"[red]Error: Input file not found: {inputPath}[/]");
            Environment.Exit(1);
            return;
        }

        AnsiConsole.MarkupLine($"[cyan]Converting:[/] {Path.GetFileName(inputPath)}");
        AnsiConsole.MarkupLine($"[cyan]Output:[/] {outputPath}");
        AnsiConsole.MarkupLine("[yellow]Using schema-driven conversion[/]");
        AnsiConsole.WriteLine();

        try
        {
            // Ensure output directory exists
            var outputDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                _ = Directory.CreateDirectory(outputDir);
            }

            var inputData = File.ReadAllBytes(inputPath);

            // Verify it's an Xbox 360 ESM (big-endian)
            var header = EsmParser.ParseFileHeader(inputData);
            if (header == null || !header.IsBigEndian)
            {
                AnsiConsole.MarkupLine("[red]Error: Input file is not a valid Xbox 360 ESM (expected big-endian)[/]");
                Environment.Exit(1);
                return;
            }

            // Enable fallback logging to track schema coverage gaps
            SubrecordSchemaRegistry.ClearFallbackLog();
            SubrecordSchemaRegistry.EnableFallbackLogging = true;

            using var converter = new EsmConverter(inputData, verbose);
            var outputData = converter.ConvertToLittleEndian();

            // Disable logging after conversion
            SubrecordSchemaRegistry.EnableFallbackLogging = false;

            File.WriteAllBytes(outputPath, outputData);

            AnsiConsole.MarkupLine("[green]✓ Conversion complete![/]");
            AnsiConsole.MarkupLine($"  Input size:  {inputData.Length:N0} bytes");
            AnsiConsole.MarkupLine($"  Output size: {outputData.Length:N0} bytes");

            // Show stats
            AnsiConsole.Write(converter.GetStatsSummary());

            // Show fallback usage if any
            PrintFallbackUsage();
        }
        catch (NotSupportedException ex)
        {
            AnsiConsole.MarkupLine($"[red]✗ Conversion failed:[/] {ex.Message}");
            Environment.Exit(1);
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]✗ Conversion failed:[/] {ex.Message}");
            if (verbose)
            {
                AnsiConsole.WriteException(ex);
            }

            Environment.Exit(1);
        }
    }

    /// <summary>
    ///     Prints fallback usage statistics after conversion.
    /// </summary>
    private static void PrintFallbackUsage()
    {
        if (!SubrecordSchemaRegistry.HasFallbackUsage)
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine("[green]✓ No fallback conversions - full schema coverage![/]");
            return;
        }

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[yellow]⚠ Schema fallback usage detected:[/]");
        AnsiConsole.MarkupLine("[dim]These subrecords used fallback conversion instead of explicit schemas.[/]");
        AnsiConsole.WriteLine();

        var table = new Table();
        table.AddColumn("Fallback Type");
        table.AddColumn("Record");
        table.AddColumn("Subrecord");
        table.AddColumn(new TableColumn("Size").RightAligned());
        table.AddColumn(new TableColumn("Count").RightAligned());

        foreach (var (fallbackType, recordType, subrecord, dataLength, count) in SubrecordSchemaRegistry
                     .GetFallbackUsage())
        {
            table.AddRow(
                $"[yellow]{fallbackType}[/]",
                recordType,
                subrecord,
                dataLength.ToString(),
                count.ToString("N0"));
        }

        AnsiConsole.Write(table);

        // Summary by fallback type
        var summary = SubrecordSchemaRegistry.GetFallbackUsage()
            .GroupBy(x => x.FallbackType)
            .Select(g => (Type: g.Key, TotalCount: g.Sum(x => x.Count), UniqueSubrecords: g.Count()))
            .OrderByDescending(x => x.TotalCount)
            .ToList();

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[dim]Summary by fallback type:[/]");
        foreach (var (type, totalCount, uniqueSubrecords) in summary)
        {
            AnsiConsole.MarkupLine(
                $"  [yellow]{type}[/]: {totalCount:N0} occurrences across {uniqueSubrecords} unique subrecord(s)");
        }
    }
}
