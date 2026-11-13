using System.CommandLine;
using BethesdaMultitool.CLI.Rendering.Gltf;
using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Core.Diagnostics;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Export;

internal static class ExportNifCommand
{
    private static readonly Logger Log = Logger.Instance;

    public static Command Create()
    {
        var command = new Command("nif", CliText.Get("Cli_ExportNifCommand_Create_command_Help"));

        var inputArg = new Argument<string>("path")
        {
            Description = CliText.Get("Cli_ExportNifCommand_Create_inputArg_Help")
        };
        var outputOption = new Option<string>("-o", "--output")
        {
            Description = CliText.Get("Cli_ExportNifCommand_Create_outputOption_Help"),
            Required = true
        };
        var dataRootOption = new Option<string[]?>("--data-root")
        {
            Description = CliText.Get("Cli_ExportNifCommand_Create_dataRootOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var texturesBsaOption = new Option<string[]?>("--textures-archive", "--textures-bsa")
        {
            Description = CliText.Get("Cli_ExportNifCommand_Create_texturesBsaOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var verboseOption = new Option<bool>("-v", "--verbose")
        {
            Description = CliText.Get("Cli_ExportNifCommand_Create_verboseOption_Help")
        };

        command.Arguments.Add(inputArg);
        command.Options.Add(outputOption);
        command.Options.Add(dataRootOption);
        command.Options.Add(texturesBsaOption);
        command.Options.Add(verboseOption);

        command.SetAction((parseResult, _) =>
        {
            Log.SetVerbose(parseResult.GetValue(verboseOption));

            var settings = new NifExportSettings
            {
                InputPath = parseResult.GetValue(inputArg)!,
                OutputPath = parseResult.GetValue(outputOption)!,
                DataRoots = parseResult.GetValue(dataRootOption),
                TextureSourcePaths = parseResult.GetValue(texturesBsaOption)
            };

            if (!NifExportPathResolver.TryResolve(settings, out var resolvedSettings, out var error))
            {
                AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(error ?? "invalid export options"));
                return Task.FromResult(1);
            }

            try
            {
                NifExportPipeline.Run(resolvedSettings!);
                return Task.FromResult(0);
            }
            catch (GltfExportValidationException failure)
            {
                AnsiConsole.MarkupLine("[red]FAIL:[/] {0}", Markup.Escape(failure.Message));
                return Task.FromResult(1);
            }
        });

        return command;
    }
}
