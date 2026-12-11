using System.CommandLine;
using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     Render command: renders NIF models to PNG sprites.
///     Supports single local file, local directory batch, or archive batch (BSA or BA2, via --archive).
///     Also hosts the 'npc' subcommand for NPC head rendering, the 'classic-world' subcommand for a native
///     offscreen capture of a classic world's 3D scene, and the 'classic-world-compare' subcommand that scores such a
///     capture against an accepted one (the classic capture parity gate).
/// </summary>
public static class RenderCommand
{
    public static Command Create()
    {
        var command = new Command("render", CliText.Get("Cli_RenderCommand_Create_command_Help"));

        var pathArg = new Argument<string>("path")
            { Description = CliText.Get("Cli_RenderCommand_Create_pathArg_Help") };
        var bsaOption = new Option<string?>("--archive", "--bsa")
        {
            Description = CliText.Get("Cli_RenderCommand_Create_bsaOption_Help")
        };
        var outputOption = new Option<string>("-o", "--output")
            { Description = CliText.Get("Cli_RenderCommand_Create_outputOption_Help"), Required = true };
        var ppuOption = new Option<float>("--ppu")
            { Description = CliText.Get("Cli_RenderCommand_Create_ppuOption_Help"), DefaultValueFactory = _ => 1.0f };
        var minSizeOption = new Option<int>("--min-size")
            { Description = CliText.Get("Cli_RenderCommand_Create_minSizeOption_Help"), DefaultValueFactory = _ => 32 };
        var maxSizeOption = new Option<int>("--max-size")
            { Description = CliText.Get("Cli_RenderCommand_Create_maxSizeOption_Help"), DefaultValueFactory = _ => 1024 };
        var parallelismOption = new Option<int>("-j", "--parallelism")
        {
            Description = CliText.Get("Cli_RenderCommand_Create_parallelismOption_Help"),
            DefaultValueFactory = _ => Environment.ProcessorCount
        };
        var texturesBsaOption = new Option<string[]>("--textures-archive", "--textures-bsa")
        {
            Description =
                CliText.Get("Cli_RenderCommand_Create_texturesBsaOption_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var esmOption = new Option<string?>("--esm")
            { Description = CliText.Get("Cli_RenderCommand_Create_esmOption_Help") };
        var isoOption = new Option<bool>("--iso")
        {
            Description = CliText.Get("Cli_RenderCommand_Create_isoOption_Help"),
            DefaultValueFactory = _ => false
        };
        var elevationOption = new Option<float>("--elevation")
        {
            Description = CliText.Get("Cli_RenderCommand_Create_elevationOption_Help"),
            DefaultValueFactory = _ => 30f
        };
        var sideOption = new Option<bool>("--side")
        {
            Description = CliText.Get("Cli_RenderCommand_Create_sideOption_Help"),
            DefaultValueFactory = _ => false
        };
        var trimetricOption = new Option<bool>("--trimetric")
        {
            Description = CliText.Get("Cli_RenderCommand_Create_trimetricOption_Help"),
            DefaultValueFactory = _ => false
        };
        var sizeOption = new Option<int?>("--size")
            { Description = CliText.Get("Cli_RenderCommand_Create_sizeOption_Help") };
        var gpuOption = new Option<bool>("--gpu")
            { Description = CliText.Get("Cli_RenderCommand_Create_gpuOption_Help"), DefaultValueFactory = _ => false };
        var cpuOption = new Option<bool>("--cpu")
            { Description = CliText.Get("Cli_RenderCommand_Create_cpuOption_Help"), DefaultValueFactory = _ => false };

        command.Arguments.Add(pathArg);
        command.Options.Add(bsaOption);
        command.Options.Add(outputOption);
        command.Options.Add(ppuOption);
        command.Options.Add(minSizeOption);
        command.Options.Add(maxSizeOption);
        command.Options.Add(parallelismOption);
        command.Options.Add(texturesBsaOption);
        command.Options.Add(esmOption);
        command.Options.Add(isoOption);
        command.Options.Add(elevationOption);
        command.Options.Add(sideOption);
        command.Options.Add(trimetricOption);
        command.Options.Add(sizeOption);
        command.Options.Add(gpuOption);
        command.Options.Add(cpuOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var isIso = parseResult.GetValue(isoOption);
            var isSide = parseResult.GetValue(sideOption);
            var isTrimetric = parseResult.GetValue(trimetricOption);

            var viewCount = (isIso ? 1 : 0) + (isSide ? 1 : 0) + (isTrimetric ? 1 : 0);
            if (viewCount > 1)
            {
                AnsiConsole.MarkupLine("[red]Error:[/] --iso, --side, and --trimetric are mutually exclusive");
                return;
            }

            var elevationExplicit = parseResult.GetResult(elevationOption) is { Implicit: false };

            var settings = new NifRenderSettings
            {
                Path = parseResult.GetValue(pathArg)!,
                BsaPath = parseResult.GetValue(bsaOption),
                OutputDir = parseResult.GetValue(outputOption)!,
                Render = new RenderParams(
                    parseResult.GetValue(ppuOption),
                    parseResult.GetValue(minSizeOption),
                    parseResult.GetValue(maxSizeOption)),
                Parallelism = parseResult.GetValue(parallelismOption),
                TexturesBsaPaths = ResolveTexturesBsaPaths(
                    parseResult.GetValue(bsaOption),
                    parseResult.GetValue(texturesBsaOption)),
                EsmPath = parseResult.GetValue(esmOption),
                Camera = new CameraConfig
                {
                    Isometric = isIso,
                    ElevationDeg = parseResult.GetValue(elevationOption),
                    ElevationOverridden = elevationExplicit,
                    SideProfile = isSide,
                    Trimetric = isTrimetric
                },
                FixedSize = parseResult.GetValue(sizeOption),
                ForceGpu = parseResult.GetValue(gpuOption),
                ForceCpu = parseResult.GetValue(cpuOption)
            };

            if (settings.BsaPath != null)
            {
                // Archive mode (BSA or BA2): path is an archive-relative prefix
                await RenderNifProcessor.RunBsaBatchAsync(settings, ct);
            }
            else if (Directory.Exists(settings.Path))
            {
                // Local directory batch mode
                await RenderNifProcessor.RunLocalDirectoryAsync(settings, ct);
            }
            else
            {
                // Single local NIF file
                await RenderNifProcessor.RunLocalFileAsync(settings, ct);
            }
        });

        // NPC head rendering subcommand
        command.Subcommands.Add(RenderNpcCommand.Create());
        // The Assets gallery's native NIF adapter and transparent prop framing, without opening a window.
        command.Subcommands.Add(NativeModelCaptureCommand.Create());
        // A classic mesh's Assets gallery tile, without opening a window (Windows GUI build; portable exits 2).
        command.Subcommands.Add(ClassicModelCaptureCommand.Create());
        // Native offscreen capture of a classic world's 3D scene (Windows GUI build; portable exits 2)
        command.Subcommands.Add(ClassicWorldNativeCaptureCommand.Create());
        // Native terrain/material capture with bounded world selection (portable exits 2 without file access).
        command.Subcommands.Add(WorldTerrainNativeCaptureCommand.Create());
        command.Subcommands.Add(WorldTerrainNativeCaptureCommand.CreateWorld());
        // The classic capture parity gate's comparer: a capture against an accepted one (every build; no GPU)
        command.Subcommands.Add(ClassicWorldCaptureCompareCommand.Create());

        return command;
    }

    /// <summary>
    ///     Auto-discovers texture BSAs from the meshes BSA directory when none are explicitly specified.
    /// </summary>
    private static string[] ResolveTexturesBsaPaths(string? bsaPath, string[]? explicitPaths)
    {
        if (explicitPaths is { Length: > 0 })
            return explicitPaths;

        // Auto-detect only when a meshes BSA is specified
        if (string.IsNullOrEmpty(bsaPath) || !File.Exists(bsaPath))
            return [];

        var dir = Path.GetDirectoryName(Path.GetFullPath(bsaPath));
        if (dir == null || !Directory.Exists(dir))
            return [];

        var found = Directory.GetFiles(dir, "*Texture*.bsa")
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (found.Length > 0)
            AnsiConsole.MarkupLine("Auto-detected [green]{0}[/] texture BSA(s) in [cyan]{1}[/]", found.Length, dir);

        return found;
    }
}
