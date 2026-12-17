using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.CLI.Commands;

/// <summary>Generates portraits from a game's original critter sprites or its equipped actor models.</summary>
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
        var fullBody = new Option<bool>("--full-body") { Description = CliText.Get("Cli_ActorThumbnails_FullBody") };
        var loadOrder = LoadOrderOptions.CreateOption();
        loadOrder.Description = CliText.Get("Cli_ActorThumbnails_LoadOrder");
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
        command.Options.Add(fullBody);
        command.Options.Add(loadOrder);
        command.SetAction(async (parsed, token) =>
        {
            try
            {
                var options = new ActorThumbnailBatchOptions(parsed.GetValue(install)!, parsed.GetValue(output)!,
                    parsed.GetValue(size), parsed.GetValue(filter), parsed.GetValue(limit), parsed.GetValue(force),
                    parsed.GetValue(loadOrder), parsed.GetValue(fullBody));
                token.ThrowIfCancellationRequested();
                var result = await RunAsync(options, token).ConfigureAwait(false);
                Console.WriteLine(result.ReportPath);
                Console.WriteLine($"Written: {result.Written} (persistent cache: {result.PersistentCacheHits}); skipped: {result.Skipped}; unsupported: {result.Unsupported}; failed: {result.Failed}.");
                return result.ExitCode;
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

    private static async Task<ActorThumbnailBatchResult> RunAsync(ActorThumbnailBatchOptions options, CancellationToken token)
    {
        var install = ActorThumbnailInstall.ResolveFolder(options.Install, token);
        if (install.InstallRoot is { } root &&
            install.Game is BethesdaGame.Daggerfall or BethesdaGame.Fallout1 or BethesdaGame.Fallout2 or BethesdaGame.Redguard)
        {
            if (options.LoadOrder is { Length: > 0 })
                throw new NotSupportedException(CliText.Get("Cli_ActorThumbnails_ClassicLoadOrder"));

            using var source = ClassicActorThumbnailSource.Open(root, install.Game, options.Size, options.FullBody, token);
            return await ActorThumbnailBatch.RunAsync(options, install.Game, root, [root], source.Actors, source, token,
                    () => source.CanContinue)
                .ConfigureAwait(false);
        }

        if (WindowsNativeCapture.Backend is { } native)
        {
            return await native.GenerateActorThumbnailsAsync(options, install, token).ConfigureAwait(false);
        }

        throw new NotSupportedException(CliText.Get("Cli_ActorThumbnails_WindowsRequired"));
    }
}
