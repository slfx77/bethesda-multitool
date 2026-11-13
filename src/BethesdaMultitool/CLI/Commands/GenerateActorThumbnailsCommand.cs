using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.CLI.Shared;

namespace BethesdaMultitool.CLI.Commands;

/// <summary>Generates equipped actor portraits with the Actors tab's native tile producer.</summary>
internal static class GenerateActorThumbnailsCommand
{
    /// <summary>Registers identical syntax on Windows and portable builds without opening a source.</summary>
    internal static Command Create()
    {
        var command = new Command("generate-actor-thumbnails", CliText.Get("Cli_ActorThumbnails_Description"));
        var install = new Argument<string>("game-install") { Description = CliText.Get("Cli_ActorThumbnails_Install") };
        var output = new Option<string>("--output", "-o") { Required = true, Description = CliText.Get("Cli_ActorThumbnails_Output") };
        var size = new Option<int>("--size") { DefaultValueFactory = _ => 512, Description = CliText.Get("Cli_ActorThumbnails_Size") };
        var filter = new Option<string?>("--filter") { Description = CliText.Get("Cli_ActorThumbnails_Filter") };
        var limit = new Option<int?>("--limit") { Description = CliText.Get("Cli_ActorThumbnails_Limit") };
        var force = new Option<bool>("--force") { Description = CliText.Get("Cli_ActorThumbnails_Force") };
        var loadOrder = LoadOrderOptions.CreateOption();
        size.Validators.Add(result =>
        {
            if (result.Tokens.Count == 1 && int.TryParse(result.Tokens[0].Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var value) && value is < 1 or > 4096)
                result.AddError("Thumbnail size must be between 1 and 4096 pixels.");
        });
        limit.Validators.Add(result =>
        {
            if (result.Tokens.Count == 1 && int.TryParse(result.Tokens[0].Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var value) && value <= 0)
                result.AddError("The actor limit must be positive.");
        });
        command.Arguments.Add(install);
        command.Options.Add(output);
        command.Options.Add(size);
        command.Options.Add(filter);
        command.Options.Add(limit);
        command.Options.Add(force);
        command.Options.Add(loadOrder);
        command.SetAction(async (parsed, token) =>
        {
            try
            {
                var options = new ActorThumbnailBatchOptions(parsed.GetValue(install)!, parsed.GetValue(output)!,
                    parsed.GetValue(size), parsed.GetValue(filter), parsed.GetValue(limit), parsed.GetValue(force),
                    parsed.GetValue(loadOrder));
                token.ThrowIfCancellationRequested();
#if WINDOWS_GUI
                var result = await ActorThumbnailNativeBatch.RunAsync(options, token).ConfigureAwait(false);
                Console.WriteLine(result.ReportPath);
                Console.WriteLine($"Written: {result.Written} (persistent cache: {result.PersistentCacheHits}); skipped: {result.Skipped}; unsupported: {result.Unsupported}; failed: {result.Failed}.");
                return result.ExitCode;
#else
                _ = options;
                Console.Error.WriteLine(CliText.Get("Cli_ActorThumbnails_WindowsRequired"));
                return 2;
#endif
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Console.Error.WriteLine(CliText.Get("Cli_ActorThumbnails_Canceled"));
                return 130;
            }
            catch (NotSupportedException error)
            {
                Console.Error.WriteLine(error.Message);
                return 2;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        });
        return command;
    }
}
