using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Dialogue;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>Inspects original voice bindings and exports unambiguous audio through the asset service.</summary>
internal static class DialogueAudioCommand
{
    /// <summary>Creates explicit identity options without inferring a plugin from the opened archive name.</summary>
    internal static Command Create()
    {
        var command = new Command("audio", CliText.Get("Cli_DialogueAudioCommand_Create_command_Help"));
        var source = new Argument<string>("source") { Description = CliText.Get("Cli_DialogueAudioCommand_Create_source_Help") };
        var plugin = new Option<string>("--plugin") { Required = true, Description = CliText.Get("Cli_DialogueAudioCommand_Create_plugin_Help") };
        var info = new Option<string?>("--info")
        { Description = CliText.Get("Cli_DialogueAudioCommand_Create_info_Help") };
        var response = new Option<byte?>("--response")
        { Description = CliText.Get("Cli_DialogueAudioCommand_Create_response_Help") };
        var media = new Option<string?>("--media")
        { Description = CliText.Get("Cli_DialogueAudioCommand_Create_media_Help") };
        var voice = new Option<string?>("--voice") { Description = CliText.Get("Cli_DialogueAudioCommand_Create_voice_Help") };
        var provenance = new Option<string?>("--provenance") { Description = CliText.Get("Cli_DialogueAudioCommand_Create_provenance_Help") };
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_DialogueAudioCommand_Create_json_Help") };
        var output = new Option<string?>("--output", "-o") { Description = CliText.Get("Cli_DialogueAudioCommand_Create_output_Help") };
        var overwrite = new Option<bool>("--force") { Description = CliText.Get("Cli_DialogueAudioCommand_Create_overwrite_Help") };
        command.Arguments.Add(source);
        command.Options.Add(plugin);
        command.Options.Add(info);
        command.Options.Add(response);
        command.Options.Add(media);
        command.Options.Add(voice);
        command.Options.Add(provenance);
        command.Options.Add(json);
        command.Options.Add(output);
        command.Options.Add(overwrite);
        command.SetAction(async (result, token) =>
        {
            try
            {
                var identity = ReadIdentity(result.GetValue(plugin)!, result.GetValue(info), result.GetValue(response),
                    result.GetValue(media)) with
                { VoiceType = result.GetValue(voice), Provenance = result.GetValue(provenance) };
                var plan = ExploreSourcePlanner.Create(result.GetValue(source)!, token);
                if (CliHelpers.ReportUnplacedProgram(plan)) { return 1; }
                BethesdaBrowseSource? assets = null;
                return await AssetExportWorkflow.RunAsync(() =>
                    assets = BethesdaBrowseSource.Open(plan),
                    async captureFailure =>
                    {
                        var filesystem = assets!.Session.FileSystem;
                        var index = DialogueAudioIndex.Create(filesystem.EnumerateFiles("sound/voice/"), token);
                        var resolution = index.Resolve(identity);
                        IReadOnlyList<AssetExportResult> exports = [];
                        if (result.GetValue(output) is { } directory && resolution.State == DialogueAudioMatchState.Resolved)
                        {
                            exports = await AssetExportService.ExportRetainedAsync(filesystem, [resolution.Candidates[0].Audio.Path],
                                directory, AssetExportMode.Original, result.GetValue(overwrite), progress: null,
                                expectedProvenance: new Dictionary<string, string>
                                {
                                    [resolution.Candidates[0].Audio.Path] = resolution.Candidates[0].Audio.Source
                                }, captureFailure: captureFailure, cancellationToken: token);
                        }
                        if (result.GetValue(json)) { WriteJson(resolution, exports); }
                        else
                        {
                            Console.WriteLine(resolution.State.ToString().ToLowerInvariant());
                            foreach (var candidate in resolution.Candidates)
                                Console.WriteLine($"{candidate.VoiceType}\t{candidate.Audio.Path}\t{candidate.Audio.Source}");
                            foreach (var export in exports)
                                Console.WriteLine(export.Success ? export.OutputPath : export.Error);
                        }
                        return resolution.State switch
                        {
                            DialogueAudioMatchState.Missing => 3,
                            DialogueAudioMatchState.Ambiguous => 4,
                            _ => exports.All(item => item.Success) ? 0 : 1
                        };
                    }, token);
            }
            catch (OperationCanceledException exception) when (exception.Data[AssetExportWorkflow.RetirementDataKey] is null) { return 130; }
            catch (Exception exception) when (AssetExportWorkflow.IsOrdinaryFailure(exception))
            { Console.Error.WriteLine(exception.Message); return 1; }
        });
        AssetExportCommandRetirement.Retain(command);
        return command;
    }

    /// <summary>Reads the line's identity: an INFO and a response number, or Starfield's media number alone.</summary>
    /// <exception cref="ArgumentException">
    ///     Neither, both or half of an identity is given, or a number is not one.
    /// </exception>
    private static DialogueAudioIdentity ReadIdentity(string plugin, string? info, byte? response, string? media)
    {
        if (media is not null)
        {
            if (info is not null || response is not null)
            { throw new ArgumentException("--media takes the place of --info and --response."); }
            return new DialogueAudioIdentity(plugin, 0, 0)
            {
                MediaId = ReadHexadecimal(media)
                    ?? throw new ArgumentException("--media must be an unsigned hexadecimal WEM File ID.")
            };
        }
        if (info is null || response is not { } number)
        { throw new ArgumentException("Give --info and --response, or --media for Starfield."); }
        return new DialogueAudioIdentity(plugin, ReadHexadecimal(info)
            ?? throw new ArgumentException("--info must be an unsigned hexadecimal FormID."), number);
    }

    /// <summary>Reads an unsigned hexadecimal number with or without its 0x.</summary>
    private static uint? ReadHexadecimal(string text) => uint.TryParse(
        text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.AsSpan(2) : text, NumberStyles.HexNumber,
        CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Writes stable machine fields without requiring reflection-based serialization.</summary>
    private static void WriteJson(DialogueAudioResolution result, IReadOnlyList<AssetExportResult> exports)
    {
        using var output = Console.OpenStandardOutput();
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", 1);
        writer.WriteString("state", result.State.ToString().ToLowerInvariant());
        writer.WriteString("plugin", result.Identity.Plugin);
        if (result.Identity.MediaId is { } mediaId)
        {
            writer.WriteString("mediaId", mediaId.ToString("X8", CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteString("originalInfoFormId",
                result.Identity.OriginalInfoFormId.ToString("X8", CultureInfo.InvariantCulture));
            writer.WriteNumber("response", result.Identity.ResponseNumber);
        }
        writer.WriteStartArray("candidates");
        foreach (var candidate in result.Candidates)
        {
            writer.WriteStartObject();
            writer.WriteString("voiceType", candidate.VoiceType);
            writer.WriteString("path", candidate.Audio.Path.Replace('\\', '/'));
            writer.WriteString("provenance", candidate.Audio.Source);
            writer.WriteStartArray("lipCompanions");
            foreach (var lip in candidate.LipCompanions)
            {
                writer.WriteStartObject();
                writer.WriteString("path", lip.Path.Replace('\\', '/'));
                writer.WriteString("provenance", lip.Source);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("exports");
        foreach (var export in exports)
        {
            writer.WriteStartObject();
            writer.WriteString("path", export.OutputPath);
            writer.WriteBoolean("success", export.Success);
            writer.WriteString("error", export.Error);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
