using System.CommandLine;

namespace BethesdaMultitool.CLI.Commands.Export;

internal static class ExportCommand
{
    public static Command Create()
    {
        var command = new Command("export", CliText.Get("Cli_ExportCommand_Create_command_Help"));
        command.Subcommands.Add(ExportNifCommand.Create());
        command.Subcommands.Add(ExportNpcCommand.Create());
        command.Subcommands.Add(ExportCreatureCommand.Create());
        command.Subcommands.Add(ExportScriptsCommand.Create());
        return command;
    }
}
