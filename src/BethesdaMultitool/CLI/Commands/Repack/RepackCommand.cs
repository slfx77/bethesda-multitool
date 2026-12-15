using System.CommandLine;
using BethesdaMultitool.Core.Repack;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Repack;

/// <summary>
///     CLI command for repacking Xbox 360 Fallout: New Vegas to PC format.
/// </summary>
public static class RepackCommand
{
    /// <summary>Creates the repack command with handled validation and conversion failures returned to the caller.</summary>
    /// <returns>The command with its existing arguments, phase options and asynchronous action.</returns>
    public static Command Create()
    {
        var command = new Command("repack", CliText.Get("Cli_RepackCommand_Create_command_Help"));

        var sourceArg = new Argument<string>("source") { Description = CliText.Get("Cli_RepackCommand_Create_sourceArg_Help") };
        var outputArg = new Argument<string>("output") { Description = CliText.Get("Cli_RepackCommand_Create_outputArg_Help") };

        var videoOpt = new Option<bool>("--video")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_videoOpt_Help"),
            DefaultValueFactory = _ => true
        };
        var musicOpt = new Option<bool>("--music")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_musicOpt_Help"),
            DefaultValueFactory = _ => true
        };
        var bsaOpt = new Option<bool>("--bsa")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_bsaOpt_Help"),
            DefaultValueFactory = _ => true
        };
        var bsaFilesOpt = new Option<string[]>("--bsa-files")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_bsaFilesOpt_Help"),
            AllowMultipleArgumentsPerToken = true
        };
        var menusOpt = new Option<bool>("--menus")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_menusOpt_Help"),
            DefaultValueFactory = _ => true
        };
        var pcMenuDonorOpt = new Option<string?>("--pc-menu-donor")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_pcMenuDonorOpt_Help")
        };
        var esmOpt = new Option<bool>("--esm")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_esmOpt_Help"),
            DefaultValueFactory = _ => true
        };
        var espOpt = new Option<bool>("--esp")
        {
            Description = CliText.Get("Cli_RepackCommand_Create_espOpt_Help"),
            DefaultValueFactory = _ => true
        };
        var verboseOpt = new Option<bool>("-v", "--verbose") { Description = CliText.Get("Cli_RepackCommand_Create_verboseOpt_Help") };

        command.Arguments.Add(sourceArg);
        command.Arguments.Add(outputArg);
        command.Options.Add(videoOpt);
        command.Options.Add(musicOpt);
        command.Options.Add(bsaOpt);
        command.Options.Add(bsaFilesOpt);
        command.Options.Add(menusOpt);
        command.Options.Add(pcMenuDonorOpt);
        command.Options.Add(esmOpt);
        command.Options.Add(espOpt);
        command.Options.Add(verboseOpt);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var source = parseResult.GetValue(sourceArg)!;
            var output = parseResult.GetValue(outputArg)!;
            var bsaFiles = parseResult.GetValue(bsaFilesOpt) ?? [];
            var pcMenuDonor = parseResult.GetValue(pcMenuDonorOpt);
            var verbose = parseResult.GetValue(verboseOpt);

            // Every category runs unless one is named on the command line. Naming categories true
            // (--bsa, --esm true; --bsa-files names --bsa) runs only those; naming one false skips it.
            Option<bool>[] categories = [videoOpt, musicOpt, bsaOpt, menusOpt, esmOpt, espOpt];
            var named = categories.Where(option => parseResult.GetResult(option) is { Implicit: false })
                .ToDictionary(option => option, option => parseResult.GetValue(option));
            if (bsaFiles.Length > 0)
            {
                named.TryAdd(bsaOpt, true);
            }

            var onlyNamed = named.ContainsValue(true);
            bool Runs(Option<bool> option) => named.TryGetValue(option, out var value) ? value : !onlyNamed;

            var processVideo = Runs(videoOpt);
            var processMusic = Runs(musicOpt);
            var processBsa = Runs(bsaOpt);
            var processMenus = Runs(menusOpt);
            var processEsm = Runs(esmOpt);
            var processEsp = Runs(espOpt);

            return await ExecuteAsync(source, output, processVideo, processMusic, processBsa, bsaFiles, processMenus,
                pcMenuDonor, processEsm, processEsp, verbose, cancellationToken);
        });

        return command;
    }

    /// <summary>Validates the source and reports the existing repacker result through the command exit code.</summary>
    /// <param name="source">The source installation folder.</param>
    /// <param name="output">The destination folder.</param>
    /// <param name="processVideo">Whether to process video files.</param>
    /// <param name="processMusic">Whether to process music files.</param>
    /// <param name="processBsa">Whether to process BSA archives.</param>
    /// <param name="bsaFiles">Optional selected archive filenames.</param>
    /// <param name="processMenus">Whether to unpack interface menus.</param>
    /// <param name="pcMenuDonor">Optional PC menu donor path.</param>
    /// <param name="processEsm">Whether to process master plugins.</param>
    /// <param name="processEsp">Whether to process additional plugins.</param>
    /// <param name="verbose">Whether to print individual progress items.</param>
    /// <param name="cancellationToken">The token forwarded to the existing repacker cancellation policy.</param>
    /// <returns>Zero for a successful result; one for rejected input or an unsuccessful result.</returns>
    private static async Task<int> ExecuteAsync(
        string source,
        string output,
        bool processVideo,
        bool processMusic,
        bool processBsa,
        string[] bsaFiles,
        bool processMenus,
        string? pcMenuDonor,
        bool processEsm,
        bool processEsp,
        bool verbose,
        CancellationToken cancellationToken)
    {
        // Validate source folder
        AnsiConsole.MarkupLine("[blue]Validating source folder...[/]");
        var validation = RepackerService.ValidateSourceFolder(source);

        if (!validation.IsValid)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", validation.Message);
            return 1;
        }

        AnsiConsole.MarkupLine("[green]✓[/] {0}", validation.Message);

        // Show source info
        var sourceInfo = RepackerService.GetSourceInfo(source);
        AnsiConsole.MarkupLine("");
        AnsiConsole.MarkupLine("[blue]Source contents:[/]");
        AnsiConsole.MarkupLine("  Video files:  {0}", sourceInfo.VideoFiles);
        AnsiConsole.MarkupLine("  Music files:  {0}", sourceInfo.MusicFiles);
        AnsiConsole.MarkupLine("  BSA files:    {0}", sourceInfo.BsaFiles);
        AnsiConsole.MarkupLine("  Menu files:   {0}", sourceInfo.MenuFiles);
        AnsiConsole.MarkupLine("  ESM files:    {0}", sourceInfo.EsmFiles);
        AnsiConsole.MarkupLine("  ESP files:    {0}", sourceInfo.EspFiles);
        AnsiConsole.MarkupLine("  [bold]Total:        {0}[/]", sourceInfo.TotalFiles);
        AnsiConsole.MarkupLine("");

        // Build options
        var options = new RepackerOptions
        {
            SourceFolder = source,
            OutputFolder = output,
            ProcessVideo = processVideo,
            ProcessMusic = processMusic,
            ProcessBsa = processBsa,
            SelectedBsaFiles = bsaFiles.Length > 0
                ? new HashSet<string>(bsaFiles, StringComparer.OrdinalIgnoreCase)
                : null,
            ProcessMenus = processMenus,
            PcMenuDonorPath = pcMenuDonor,
            ProcessEsm = processEsm,
            ProcessEsp = processEsp
        };

        // Run conversion with progress
        return await AnsiConsole.Progress()
            .AutoClear(false)
            .HideCompleted(false)
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new SpinnerColumn())
            .StartAsync(async ctx =>
            {
                var currentTask = ctx.AddTask("[blue]Starting...[/]", maxValue: 100);
                var lastPhase = RepackPhase.Validating;

                var progress = new Progress<RepackerProgress>(p =>
                {
                    // Update task description when phase changes
                    if (p.Phase != lastPhase)
                    {
                        lastPhase = p.Phase;
                        currentTask.Description = p.Phase switch
                        {
                            RepackPhase.Validating => "[blue]Validating...[/]",
                            RepackPhase.Video => "[yellow]Processing video files...[/]",
                            RepackPhase.Music => "[yellow]Processing music files...[/]",
                            RepackPhase.Bsa => "[yellow]Processing BSA archives...[/]",
                            RepackPhase.Menus => "[yellow]Unpacking interface menus...[/]",
                            RepackPhase.Esm => "[yellow]Processing ESM files...[/]",
                            RepackPhase.Esp => "[yellow]Processing ESP files...[/]",
                            RepackPhase.Complete => p.Success ? "[green]Complete[/]" : "[red]Failed[/]",
                            _ => "[blue]Processing...[/]"
                        };
                    }

                    // Update progress
                    if (p.TotalItems > 0)
                    {
                        currentTask.Value = (double)p.ItemsProcessed / p.TotalItems * 100;
                    }

                    // Verbose output
                    if (verbose && !string.IsNullOrEmpty(p.CurrentItem))
                    {
                        AnsiConsole.MarkupLine("[dim]{0}[/]", Markup.Escape(p.CurrentItem));
                    }
                });

                var result = await RepackerService.RepackAsync(options, progress, cancellationToken);

                currentTask.Value = 100;

                // Show result
                AnsiConsole.MarkupLine("");
                if (result.Success)
                {
                    AnsiConsole.MarkupLine("[green]═══════════════════════════════════════════════════════════════[/]");
                    AnsiConsole.MarkupLine("[green]                    Conversion Complete                        [/]");
                    AnsiConsole.MarkupLine("[green]═══════════════════════════════════════════════════════════════[/]");
                    AnsiConsole.MarkupLine("");
                    AnsiConsole.MarkupLine("  Video files processed:  {0}", result.VideoFilesProcessed);
                    AnsiConsole.MarkupLine("  Music files processed:  {0}", result.MusicFilesProcessed);
                    AnsiConsole.MarkupLine("  BSA files processed:    {0}", result.BsaFilesProcessed);
                    AnsiConsole.MarkupLine("  Menu files extracted:   {0}", result.MenuFilesProcessed);
                    AnsiConsole.MarkupLine("  ESM files processed:    {0}", result.EsmFilesProcessed);
                    AnsiConsole.MarkupLine("  ESP files processed:    {0}", result.EspFilesProcessed);
                    AnsiConsole.MarkupLine("  [bold green]Total:                  {0}[/]", result.TotalFilesProcessed);
                    AnsiConsole.MarkupLine("");
                    AnsiConsole.MarkupLine("[green]Output folder:[/] {0}", Markup.Escape(output));
                    ListUnconverted(result.UnconvertedFiles);
                }
                else if (result.Canceled)
                {
                    AnsiConsole.MarkupLine(
                        "[yellow]Conversion canceled.[/] Phases that finished keep their output in {0}",
                        Markup.Escape(output));
                }
                else
                {
                    AnsiConsole.MarkupLine("[red]═══════════════════════════════════════════════════════════════[/]");
                    AnsiConsole.MarkupLine("[red]                    Conversion Failed                          [/]");
                    AnsiConsole.MarkupLine("[red]═══════════════════════════════════════════════════════════════[/]");
                    AnsiConsole.MarkupLine("");
                    AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(result.Error ?? "Unknown error"));
                }

                return result.Success ? 0 : 1;
            });
    }

    /// <summary>Names the files that the PC game cannot use because their conversion failed.</summary>
    private static void ListUnconverted(IReadOnlyList<string> files)
    {
        const int listed = 100;
        if (files.Count == 0)
        {
            return;
        }

        AnsiConsole.MarkupLine("");
        AnsiConsole.MarkupLine(
            "[yellow]{0} files could not be converted. They are in the output in their Xbox 360 format:[/]", files.Count);
        foreach (var file in files.Take(listed))
        {
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(file));
        }

        if (files.Count > listed)
        {
            AnsiConsole.MarkupLine("  and {0} more", files.Count - listed);
        }
    }
}
