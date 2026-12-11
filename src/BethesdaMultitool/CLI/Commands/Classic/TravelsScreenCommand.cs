using System.CommandLine;
using BethesdaMultitool.Core.Worlds.Travels;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic screen</c>: the first-person view of Stormhold or Dawnstar. One child, <c>export</c>, writes the view
///     area of the game's screen and its report (<see cref="TravelsScreenExport" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Errors.</b> A refusal (an <see cref="IOException" />, <see cref="InvalidDataException" />,
///         <see cref="InvalidOperationException" /> or <see cref="NotSupportedException" />) prints <c>Error:</c> and its
///         text and returns exit code 1, as the other <c>classic</c> commands do; the guard repeats the private one of
///         the classic command group. Every help text is a <c>Cli_TravelsScreenCommand_*</c> resource entry.
///     </para>
/// </remarks>
internal static class TravelsScreenCommand
{
    /// <summary>The <c>screen</c> command with its one child, <c>export</c>.</summary>
    /// <returns>The command.</returns>
    public static Command Create()
    {
        var command = new Command("screen", CliText.Get("Cli_TravelsScreenCommand_Create_command_Help"));
        command.Subcommands.Add(CreateExportCommand());
        return command;
    }

    /// <summary>The <c>export</c> command: one map, cell and facing to a PNG and its report.</summary>
    /// <returns>The command.</returns>
    private static Command CreateExportCommand()
    {
        var command = new Command("export",
            CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_inputArg_Help")
        };
        var worldEntryOption = new Option<string>("--world-entry")
        {
            Description = CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_worldEntryOption_Help"),
            Required = true
        };
        var cellOption = new Option<string>("--cell")
        {
            Description = CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_cellOption_Help"),
            Required = true
        };
        var facingOption = new Option<string>("--facing")
        {
            Description = CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_facingOption_Help"),
            Required = true
        };
        facingOption.AcceptOnlyFromAmong("n", "e", "s", "w");
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-screens"
        };
        var noObjectsOption = new Option<bool>("--no-objects")
        {
            Description = CliText.Get("Cli_TravelsScreenCommand_CreateExportCommand_noObjectsOption_Help")
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(worldEntryOption);
        command.Options.Add(cellOption);
        command.Options.Add(facingOption);
        command.Options.Add(outputOption);
        command.Options.Add(noObjectsOption);
        command.SetAction((parseResult, cancellationToken) => Guarded(() => Print(TravelsScreenExport.Export(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(worldEntryOption)!,
            parseResult.GetValue(cellOption)!,
            parseResult.GetValue(facingOption)!,
            parseResult.GetValue(outputOption)!,
            !parseResult.GetValue(noObjectsOption),
            cancellationToken))));
        return command;
    }

    /// <summary>Runs an action and turns a refusal into an error line and exit code 1.</summary>
    /// <param name="action">The action.</param>
    /// <returns>0, or 1 after a refusal.</returns>
    internal static Task<int> Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
                                       or NotSupportedException or UnauthorizedAccessException)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
            return Task.FromResult(1);
        }

        return Task.FromResult(0);
    }

    /// <summary>Prints the two paths and every line of the report.</summary>
    /// <param name="result">What the export wrote.</param>
    private static void Print(TravelsScreenExportResult result)
    {
        AnsiConsole.MarkupLine("[green]Wrote the view area and its report[/]");
        AnsiConsole.MarkupLine("  {0}  [grey]Game screen (view area) 176x156[/]", Markup.Escape(result.PicturePath));
        AnsiConsole.MarkupLine("  {0}  [grey]report, {1} lines[/]", Markup.Escape(result.ReportPath),
            result.Report.Length);
        foreach (var line in result.Report)
        {
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(line));
        }
    }
}
