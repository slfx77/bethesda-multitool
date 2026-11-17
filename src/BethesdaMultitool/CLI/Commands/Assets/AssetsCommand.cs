using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.AssetBrowse;

namespace BethesdaMultitool.CLI.Commands.Assets;

/// <summary>Exposes source browsing and selected export operations independently of the Windows GUI.</summary>
internal static class AssetsCommand
{
    /// <summary>Creates catalog and export commands using the same source and conversion service as Explore.</summary>
    /// <returns>The assets command group.</returns>
    internal static Command Create()
    {
        var root = new Command("assets", CliText.Get("Cli_AssetsCommand_Create_root_Help"));
        root.Subcommands.Add(CreateList());
        root.Subcommands.Add(CreateExport());
        return root;
    }

    /// <summary>Creates metadata enumeration without decoding payloads.</summary>
    private static Command CreateList()
    {
        var command = new Command("list", CliText.Get("Cli_AssetsCommand_CreateList_command_Help"));
        var source = new Argument<string>("source") { Description = CliText.Get("Cli_AssetsCommand_CreateList_source_Help") };
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_AssetsCommand_CreateList_json_Help") };
        command.Arguments.Add(source);
        command.Options.Add(json);
        command.SetAction(async (result, token) =>
        {
            try
            {
                // A canceled listing ends in the OperationCanceledException catch below (130), from the planner as
                // from the enumeration.
                var plan = ExploreSourcePlanner.Create(result.GetValue(source)!, token);
                if (CliHelpers.ReportUnplacedProgram(plan))
                {
                    return 1;
                }

                // The action owns the source; disposing it disposes its session once.
                await using var browse = BethesdaBrowseSource.Open(plan);
                var session = browse.Session;
                if (result.GetValue(json))
                {
                    using var output = Console.OpenStandardOutput();
                    using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
                    writer.WriteStartArray();
                    foreach (var entry in session.FileSystem.EnumerateFiles())
                    {
                        token.ThrowIfCancellationRequested();
                        writer.WriteStartObject();
                        writer.WriteString("path", entry.Path.Replace('\\', '/'));
                        writer.WriteNumber("size", entry.Size);
                        writer.WriteString("source", entry.Source);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }
                else
                {
                    foreach (var entry in session.FileSystem.EnumerateFiles())
                    {
                        token.ThrowIfCancellationRequested();
                        Console.WriteLine(entry.Path.Replace('\\', '/'));
                    }
                }
                return 0;
            }
            catch (OperationCanceledException) { return 130; }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        });
        return command;
    }

    /// <summary>Creates explicit selected extraction or DDX conversion without silently broadening the input.</summary>
    private static Command CreateExport()
    {
        var command = new Command("export", CliText.Get("Cli_AssetsCommand_CreateExport_command_Help"));
        var source = new Argument<string>("source") { Description = CliText.Get("Cli_AssetsCommand_CreateExport_source_Help") };
        var paths = new Option<string[]>("--path") { Description = CliText.Get("Cli_AssetsCommand_CreateExport_paths_Help"), AllowMultipleArgumentsPerToken = true };
        var directory = new Option<string>("--directory") { Description = CliText.Get("Cli_AssetsCommand_CreateExport_directory_Help") };
        var exclude = new Option<string[]>("--exclude") { Description = CliText.Get("Cli_AssetsCommand_CreateExport_exclude_Help"), AllowMultipleArgumentsPerToken = true };
        var output = new Option<string>("--output", "-o") { Required = true, Description = CliText.Get("Cli_AssetsCommand_CreateExport_output_Help") };
        var convert = new Option<bool>("--ddx") { Description = CliText.Get("Cli_AssetsCommand_CreateExport_convert_Help") };
        var overwrite = new Option<bool>("--force") { Description = CliText.Get("Cli_AssetsCommand_CreateExport_overwrite_Help") };
        command.Arguments.Add(source);
        command.Options.Add(paths);
        command.Options.Add(directory);
        command.Options.Add(exclude);
        command.Options.Add(output);
        command.Options.Add(convert);
        command.Options.Add(overwrite);
        command.SetAction(async (result, token) =>
        {
            try
            {
                // The token keeps a canceled request at 130 before any planning, as RunAsync's own check did when
                // the planner ran inside the source factory.
                var plan = ExploreSourcePlanner.Create(result.GetValue(source)!, token);
                if (CliHelpers.ReportUnplacedProgram(plan))
                {
                    return 1;
                }

                BethesdaBrowseSource? ownedSource = null;
                return await AssetExportWorkflow.RunAsync(() =>
                    ownedSource = BethesdaBrowseSource.Open(plan),
                    async captureFailure =>
                    {
                        var session = ownedSource!.Session;
                        var selection = new Slfx77.Multitool.Core.Browsing.AssetSelection(session.SourcePath, StringComparer.OrdinalIgnoreCase);
                        var explicitPaths = result.GetValue(paths) ?? [];
                        foreach (var path in explicitPaths) { selection.SetSelected(path, true); }
                        if (result.GetValue(directory) is { } folder) { selection.SetSelected(folder, true); }
                        foreach (var path in result.GetValue(exclude) ?? []) { selection.SetSelected(path, false); }
                        var selected = session.FileSystem.EnumerateFiles().Where(entry => selection.IsSelected(entry.Path))
                            .Where(entry => !result.GetValue(convert) || entry.Path.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase))
                            .Select(entry => entry.Path)
                            .Concat(explicitPaths.Where(selection.IsSelected)).ToArray();
                        if (selected.Length == 0)
                        {
                            Console.Error.WriteLine("Select files with --path or a subtree with --directory (use . for the source root).");
                            return 2;
                        }
                        var results = await AssetExportService.ExportRetainedAsync(session.FileSystem, selected, result.GetValue(output)!,
                            result.GetValue(convert) ? AssetExportMode.DdxToDds : AssetExportMode.Original,
                            result.GetValue(overwrite), progress: null, expectedProvenance: null, captureFailure,
                            cancellationToken: token);
                        foreach (var item in results)
                        {
                            if (item.Success) { Console.WriteLine(item.OutputPath); }
                            else { Console.Error.WriteLine($"{item.VirtualPath}: {item.Error}"); }
                        }
                        return results.All(item => item.Success) ? 0 : 1;
                    }, token);
            }
            catch (OperationCanceledException exception) when (exception.Data[AssetExportWorkflow.RetirementDataKey] is null) { return 130; }
            catch (Exception exception) when (AssetExportWorkflow.IsOrdinaryFailure(exception))
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        });
        AssetExportCommandRetirement.Retain(command);
        return command;
    }
}
