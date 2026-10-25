using System.CommandLine;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Diagnostics;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Export;

internal static class ExportNpcCommand
{
    private static readonly Logger Log = Logger.Instance;

    public static Command Create()
    {
        var command = new Command(
            "npc",
            CliText.Get("Cli_ExportNpcCommand_Create_command_Help"));

        var inputArg = new Argument<string>("meshes-archive")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_inputArg_Help")
        };
        var extraMeshesBsaOption = new Option<string[]?>("--extra-meshes-archive", "--extra-meshes-bsa")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_extraMeshesBsaOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var esmOption = new Option<string>("--esm")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_esmOption_Help"),
            Required = true
        };
        var texturesBsaOption = new Option<string[]?>("--textures-archive", "--textures-bsa")
        {
            Description =
                CliText.Get("Cli_ExportNpcCommand_Create_texturesBsaOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var outputOption = new Option<string>("-o", "--output")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_outputOption_Help"),
            Required = true
        };
        var npcOption = new Option<string[]?>("--npc")
        {
            Description =
                CliText.Get("Cli_ExportNpcCommand_Create_npcOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var npcFileOption = new Option<string?>("--npc-file")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_npcFileOption_Help")
        };
        var verboseOption = new Option<bool>("-v", "--verbose")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_verboseOption_Help")
        };
        var dmpOption = new Option<string?>("--dmp")
        {
            Description =
                CliText.Get("Cli_ExportNpcCommand_Create_dmpOption_Help")
        };
        var dmpEquipOption = new Option<bool>("--dmp-equip")
        {
            Description =
                CliText.Get("Cli_ExportNpcCommand_Create_dmpEquipOption_Help")
        };
        var noEgmOption = new Option<bool>("--no-egm")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_noEgmOption_Help")
        };
        var noEgtOption = new Option<bool>("--no-egt")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_noEgtOption_Help")
        };
        var headOnlyOption = new Option<bool>("--head-only")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_headOnlyOption_Help")
        };
        var noEquipOption = new Option<bool>("--no-equip")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_noEquipOption_Help")
        };
        var weaponOption = new Option<bool>("--weapon")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_weaponOption_Help")
        };
        var bindPoseOption = new Option<bool>("--bind-pose")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_bindPoseOption_Help")
        };
        var animOption = new Option<string?>("--anim")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_animOption_Help")
        };
        var noTexturesOption = new Option<bool>("--no-textures")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_noTexturesOption_Help")
        };
        var diagnoseNormalsOption = new Option<bool>("--diagnose-normals")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_diagnoseNormalsOption_Help")
        };
        var noHairOption = new Option<bool>("--no-hair")
        {
            Description = CliText.Get("Cli_ExportNpcCommand_Create_noHairOption_Help")
        };

        command.Arguments.Add(inputArg);
        command.Options.Add(extraMeshesBsaOption);
        command.Options.Add(esmOption);
        command.Options.Add(texturesBsaOption);
        command.Options.Add(outputOption);
        command.Options.Add(npcOption);
        command.Options.Add(npcFileOption);
        command.Options.Add(verboseOption);
        command.Options.Add(dmpOption);
        command.Options.Add(dmpEquipOption);
        command.Options.Add(noEgmOption);
        command.Options.Add(noEgtOption);
        command.Options.Add(headOnlyOption);
        command.Options.Add(noEquipOption);
        command.Options.Add(weaponOption);
        command.Options.Add(bindPoseOption);
        command.Options.Add(animOption);
        command.Options.Add(noTexturesOption);
        command.Options.Add(diagnoseNormalsOption);
        command.Options.Add(noHairOption);

        command.SetAction((parseResult, _) =>
        {
            Log.SetVerbose(parseResult.GetValue(verboseOption));

            if (!NpcExportCommandSupport.TryCreateSettings(
                    parseResult,
                    inputArg,
                    extraMeshesBsaOption,
                    esmOption,
                    texturesBsaOption,
                    outputOption,
                    npcOption,
                    npcFileOption,
                    verboseOption,
                    dmpOption,
                    dmpEquipOption,
                    headOnlyOption,
                    noEquipOption,
                    noEgmOption,
                    noEgtOption,
                    bindPoseOption,
                    animOption,
                    weaponOption,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    out var settings,
                    out var error))
            {
                AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(error ?? "invalid export options"));
                return Task.CompletedTask;
            }

            settings!.NoTextures = parseResult.GetValue(noTexturesOption);
            settings.DiagnoseNormals = parseResult.GetValue(diagnoseNormalsOption);
            settings.NoHair = parseResult.GetValue(noHairOption);
            NpcExportPipeline.Run(settings);
            return Task.CompletedTask;
        });

        return command;
    }
}
