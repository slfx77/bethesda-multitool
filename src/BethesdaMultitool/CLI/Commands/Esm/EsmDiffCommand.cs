using System.CommandLine;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Esm;

/// <summary>
///     Unified command for comparing and diffing ESM files.
/// </summary>
public static class EsmDiffCommand
{
    /// <summary>
    ///     Creates the unified 'diff' command that accepts --xbox, --converted, --pc (at least 2 required).
    ///     Automatically routes to two-way or three-way diff based on provided options.
    /// </summary>
    public static Command CreateUnifiedDiffCommand()
    {
        var command = new Command("diff", CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_command_Help"));

        var xboxOption = new Option<string?>("--xbox")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_xboxOption_Help") };
        var convertedOption = new Option<string?>("--converted")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_convertedOption_Help") };
        var pcOption = new Option<string?>("--pc")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_pcOption_Help") };
        var formIdOption = new Option<string?>("-f", "--formid")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_formIdOption_Help") };
        var typeOption = new Option<string?>("-t", "--type")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_typeOption_Help") };
        var limitOption = new Option<int>("-l", "--limit")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_limitOption_Help"), DefaultValueFactory = _ => 5 };
        var bytesOption = new Option<int>("-b", "--bytes")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_bytesOption_Help"), DefaultValueFactory = _ => 64 };
        var showBytesOption = new Option<bool>("--show-bytes")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_showBytesOption_Help"), DefaultValueFactory = _ => true };
        var semanticOption = new Option<bool>("--semantic")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_semanticOption_Help") };
        var headerOption = new Option<bool>("--header")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_headerOption_Help") };
        var statsOption = new Option<bool>("--stats")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_statsOption_Help") };
        var outputOption = new Option<string?>("-o", "--output")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateUnifiedDiffCommand_outputOption_Help") };

        command.Options.Add(xboxOption);
        command.Options.Add(convertedOption);
        command.Options.Add(pcOption);
        command.Options.Add(formIdOption);
        command.Options.Add(typeOption);
        command.Options.Add(limitOption);
        command.Options.Add(bytesOption);
        command.Options.Add(showBytesOption);
        command.Options.Add(semanticOption);
        command.Options.Add(headerOption);
        command.Options.Add(statsOption);
        command.Options.Add(outputOption);

        command.SetAction(parseResult =>
        {
            var xboxPath = parseResult.GetValue(xboxOption);
            var convertedPath = parseResult.GetValue(convertedOption);
            var pcPath = parseResult.GetValue(pcOption);
            var formIdStr = parseResult.GetValue(formIdOption);
            var recordType = parseResult.GetValue(typeOption);
            var limit = parseResult.GetValue(limitOption);
            var maxBytes = parseResult.GetValue(bytesOption);
            var showBytes = parseResult.GetValue(showBytesOption);
            var showSemantic = parseResult.GetValue(semanticOption);
            var headerOnly = parseResult.GetValue(headerOption);
            var showStats = parseResult.GetValue(statsOption);
            var outputDir = parseResult.GetValue(outputOption);

            // Count how many files are provided
            var fileCount = 0;
            if (!string.IsNullOrEmpty(xboxPath)) fileCount++;
            if (!string.IsNullOrEmpty(convertedPath)) fileCount++;
            if (!string.IsNullOrEmpty(pcPath)) fileCount++;

            if (fileCount < 2)
            {
                AnsiConsole.MarkupLine("[red]ERROR:[/] At least two of --xbox, --converted, --pc are required.");
                AnsiConsole.MarkupLine("  [dim]Example: diff --xbox x.esm --pc p.esm[/]");
                AnsiConsole.MarkupLine("  [dim]Example: diff --xbox x.esm --converted c.esm --pc p.esm[/]");
                return 1;
            }

            if (fileCount == 3)
            {
                // Three-way diff
                return EsmDiffThreeWayCommand.RunThreeWayDiff(xboxPath!, convertedPath!, pcPath!, formIdStr,
                    recordType, limit, maxBytes, showBytes, showSemantic);
            }

            // Two-way diff - determine which two files and their labels
            string fileA, fileB, labelA, labelB;

            if (!string.IsNullOrEmpty(xboxPath) && !string.IsNullOrEmpty(convertedPath))
            {
                fileA = xboxPath;
                fileB = convertedPath;
                labelA = "Xbox 360";
                labelB = "Converted";
            }
            else if (!string.IsNullOrEmpty(xboxPath) && !string.IsNullOrEmpty(pcPath))
            {
                fileA = xboxPath;
                fileB = pcPath;
                labelA = "Xbox 360";
                labelB = "PC";
            }
            else // converted and pc
            {
                fileA = convertedPath!;
                fileB = pcPath!;
                labelA = "Converted";
                labelB = "PC";
            }

            // If no specific mode requested and no formid/type, default to stats mode
            if (!headerOnly && string.IsNullOrEmpty(formIdStr) && string.IsNullOrEmpty(recordType))
            {
                showStats = true;
            }

            // Adjust limit for stats mode
            if (showStats && limit == 5)
            {
                limit = 100;
            }

            return EsmDiffUnifiedCommand.RunTwoWayDiff(fileA, fileB, labelA, labelB, headerOnly, showStats,
                showSemantic, formIdStr, recordType, limit, maxBytes, showBytes, outputDir);
        });

        return command;
    }

    /// <summary>
    ///     Creates the 'diff3' command for three-way comparison: Xbox 360 → Converted → PC reference.
    ///     (Backward compatibility alias)
    /// </summary>
    public static Command CreateDiff3Command()
    {
        return CreateDiff3CommandCore("diff3", CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_Help1"));
    }

    private static Command CreateDiff3CommandCore(string name, string description)
    {
        var command = new Command(name, description);

        var xboxOption = new Option<string>("--xbox")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_xboxOption_Help"), Arity = ArgumentArity.ExactlyOne };
        var convertedOption = new Option<string>("--converted")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_convertedOption_Help"), Arity = ArgumentArity.ExactlyOne };
        var pcOption = new Option<string>("--pc")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_pcOption_Help"), Arity = ArgumentArity.ExactlyOne };
        var formIdOption = new Option<string?>("-f", "--formid")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_formIdOption_Help") };
        var typeOption = new Option<string?>("-t", "--type")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_typeOption_Help") };
        var limitOption = new Option<int>("-l", "--limit")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_limitOption_Help"), DefaultValueFactory = _ => 5 };
        var bytesOption = new Option<int>("-b", "--bytes")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_bytesOption_Help"), DefaultValueFactory = _ => 64 };
        var showBytesOption = new Option<bool>("--show-bytes")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_showBytesOption_Help"), DefaultValueFactory = _ => true };
        var semanticOption = new Option<bool>("--semantic")
            { Description = CliText.Get("Cli_EsmDiffCommand_CreateDiff3CommandCore_semanticOption_Help") };

        command.Options.Add(xboxOption);
        command.Options.Add(convertedOption);
        command.Options.Add(pcOption);
        command.Options.Add(formIdOption);
        command.Options.Add(typeOption);
        command.Options.Add(limitOption);
        command.Options.Add(bytesOption);
        command.Options.Add(showBytesOption);
        command.Options.Add(semanticOption);

        command.SetAction(parseResult =>
        {
            var xboxPath = parseResult.GetValue(xboxOption)!;
            var convertedPath = parseResult.GetValue(convertedOption)!;
            var pcPath = parseResult.GetValue(pcOption)!;
            var formIdStr = parseResult.GetValue(formIdOption);
            var recordType = parseResult.GetValue(typeOption);
            var limit = parseResult.GetValue(limitOption);
            var maxBytes = parseResult.GetValue(bytesOption);
            var showBytes = parseResult.GetValue(showBytesOption);
            var showSemantic = parseResult.GetValue(semanticOption);

            return EsmDiffThreeWayCommand.RunThreeWayDiff(xboxPath, convertedPath, pcPath, formIdStr, recordType,
                limit, maxBytes, showBytes, showSemantic);
        });

        return command;
    }
}
