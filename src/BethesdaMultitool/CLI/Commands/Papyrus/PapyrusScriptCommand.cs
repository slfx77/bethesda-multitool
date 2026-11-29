using System.CommandLine;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.CLI.Commands.Papyrus;

/// <summary>
///     <c>papyrus script &lt;plugin&gt; &lt;script&gt; [--function F] [--listing]</c>: without a window, the text the
///     records panel's script and fragment links open (VMAD-PAPYRUS-LINK). The plugin gives the Data folder (the folder
///     that holds it) and the game (<see cref="GameDetector" />); the script is found, read and decompiled as
///     <see cref="PapyrusScriptViewer.OpenForPlugin" /> does for the panel. The stated line goes to standard error
///     (with the error prefix when the script or the function did not open) and the text to standard output, so the
///     output can be saved as a source file.
/// </summary>
internal static class PapyrusScriptCommand
{
    /// <summary>Creates the <c>script</c> subcommand of <c>papyrus</c>.</summary>
    internal static Command Create()
    {
        var command = new Command("script", CliText.Get("Cli_PapyrusScriptCommand_Create_command_Help"));
        var pluginArgument = new Argument<string>("plugin")
        {
            Description = CliText.Get("Cli_PapyrusScriptCommand_Create_pluginArgument_Help")
        };
        var scriptArgument = new Argument<string>("script")
        {
            Description = CliText.Get("Cli_PapyrusScriptCommand_Create_scriptArgument_Help")
        };
        var functionOption = new Option<string?>("--function", "-f")
        {
            Description = CliText.Get("Cli_PapyrusScriptCommand_Create_functionOption_Help")
        };
        var listingOption = new Option<bool>("--listing")
        {
            Description = CliText.Get("Cli_PapyrusScriptCommand_Create_listingOption_Help")
        };
        command.Arguments.Add(pluginArgument);
        command.Arguments.Add(scriptArgument);
        command.Options.Add(functionOption);
        command.Options.Add(listingOption);
        command.SetAction((parseResult, _) => Task.FromResult(Execute(
            parseResult.GetValue(pluginArgument)!,
            parseResult.GetValue(scriptArgument)!,
            parseResult.GetValue(functionOption),
            parseResult.GetValue(listingOption),
            Console.Out,
            Console.Error)));
        return command;
    }

    /// <summary>Runs the command.</summary>
    /// <param name="plugin">A plugin in the game's Data folder.</param>
    /// <param name="scriptName">The script name as a record stores it (Fallout 4 and later: its namespace too).</param>
    /// <param name="functionName">The function to print alone (a fragment's); null or empty: the whole script.</param>
    /// <param name="listing">Print the VM listing instead of the source.</param>
    /// <param name="stdout">Receives the source, the function or the listing.</param>
    /// <param name="stderr">Receives the stated line.</param>
    /// <returns>
    ///     0 when the script, and the function asked for, opened; 1 otherwise (a missing plugin, a game without
    ///     Papyrus, a script found nowhere, one the parser refuses, a function the script lacks: the whole source is
    ///     printed then).
    /// </returns>
    internal static int Execute(string plugin, string scriptName, string? functionName, bool listing,
        TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(scriptName);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        var errorPrefix = CliText.Get("Cli_Common_ErrorPrefix");
        if (!File.Exists(plugin))
        {
            stderr.WriteLine($"{errorPrefix} {CliText.Format("Cli_Common_FileNotFound", plugin)}");
            return 1;
        }

        var link = new PapyrusScriptLink(scriptName, string.IsNullOrEmpty(functionName) ? null : functionName);
        var view = PapyrusScriptViewer.OpenForPlugin(plugin, GameDetector.DetectFromFile(plugin).Game, link,
            CliText.Catalog);
        var opened = view.Outcome == PapyrusScriptOutcome.Opened;
        stderr.WriteLine(opened ? view.Message : $"{errorPrefix} {view.Message}");
        var text = listing ? view.Listing : view.FunctionSource ?? view.FullSource;
        if (text is not null)
        {
            stdout.WriteLine(text);
        }

        return opened ? 0 : 1;
    }
}
