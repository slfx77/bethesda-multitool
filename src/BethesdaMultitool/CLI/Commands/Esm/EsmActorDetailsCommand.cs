using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Semantic;

namespace BethesdaMultitool.CLI.Commands.Esm;

/// <summary>Exposes the actor Statistics and Inventory inspection model to portable CLI callers.</summary>
internal static class EsmActorDetailsCommand
{
    /// <summary>Creates an actor-details command that emits JSON to stdout or a new output file.</summary>
    internal static Command Create()
    {
        var command = new Command("actor-details", "Inspect authored actor statistics and eligible inventory candidates as JSON");
        var input = new Argument<string>("actor-source") { Description = "ESM/ESP or DMP source" };
        var actor = new Argument<string>("form-id") { Description = "Actor FormID, decimal or hexadecimal with 0x prefix" };
        var level = new Option<ushort?>("--level") { Description = "Player level for eligible leveled-list candidates (1-65535)" };
        var seed = new Option<uint?>("--seed") { Description = "Generate a repeatable inventory preview using this seed (requires --level)" };
        var output = new Option<string?>("--output") { Description = "Write a new JSON file instead of stdout" };
        command.Arguments.Add(input);
        command.Arguments.Add(actor);
        command.Options.Add(level);
        command.Options.Add(seed);
        command.Options.Add(output);
        command.SetAction(async (parse, cancellationToken) =>
        {
            Logger.SetOutput(Console.Error);
            try
            {
                var actorId = parse.GetValue(actor)!;
                var formId = actorId.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? uint.Parse(actorId.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    : uint.Parse(actorId, CultureInfo.InvariantCulture);
                var playerLevel = parse.GetValue(level);
                var previewSeed = parse.GetValue(seed);
                if (playerLevel == 0) throw new InvalidDataException("Player level must be at least one.");
                if (previewSeed.HasValue && playerLevel is null)
                    throw new InvalidDataException("--seed requires an explicit --level for inventory preview.");
                var sourcePath = Path.GetFullPath(parse.GetValue(input)!);
                using var loaded = await SemanticFileLoader.LoadAsync(sourcePath, cancellationToken: cancellationToken);
                var inspector = new ActorInspector(loaded.Records);
                var detail = inspector.Inspect(formId, false, playerLevel, previewSeed, cancellationToken)
                    ?? inspector.Inspect(formId, true, playerLevel, previewSeed, cancellationToken)
                    ?? throw new InvalidOperationException($"Actor 0x{formId:X8} was not found in the opened source.");
                cancellationToken.ThrowIfCancellationRequested();
                var outputPath = parse.GetValue(output);
                using var stream = outputPath is null ? Console.OpenStandardOutput()
                    : new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
                ActorInspectionJsonWriter.Write(stream, detail, sourcePath, playerLevel);
                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return 130; }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        });
        return command;
    }
}
