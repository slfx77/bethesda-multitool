using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Media.Images;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Validated command options; no source, destination, or native resource is opened here.</summary>
internal sealed record ActorThumbnailBatchOptions
{
    internal ActorThumbnailBatchOptions(string install, string output, int size = 512, string? filter = null,
        int? limit = null, bool force = false, string[]? loadOrder = null, bool fullBody = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(install);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 4096);
        if (limit is <= 0) throw new ArgumentOutOfRangeException(nameof(limit), "The actor limit must be positive.");
        Install = Path.GetFullPath(install);
        Output = Path.GetFullPath(output);
        Size = size;
        Filter = filter;
        Limit = limit;
        Force = force;
        LoadOrder = loadOrder?.ToArray();
        FullBody = fullBody;
    }

    internal string Install { get; }
    internal string Output { get; }
    internal int Size { get; }
    internal string? Filter { get; }
    internal int? Limit { get; }
    internal bool Force { get; }
    internal string[]? LoadOrder { get; }

    /// <summary>Whether 3D people are framed whole, head to feet, instead of as portraits.</summary>
    internal bool FullBody { get; }
}

/// <summary>A serial batch's completed item outcomes, including partial success and cancellation.</summary>
internal sealed record ActorThumbnailBatchResult(string ReportPath, int Written, int Skipped, int Unsupported,
    int Failed, bool Canceled, int PersistentCacheHits)
{
    internal int ExitCode => Canceled ? 130 : Failed > 0 ? 1 : Unsupported > 0 ? 2 : 0;
}

/// <summary>Publishes the existing tile producer's pixels serially; it never owns or replaces the producer.</summary>
internal static class ActorThumbnailBatch
{
    /// <summary>Matches the Actors browser's name/editor-ID/FormID policy for both visible actor families.</summary>
    internal static IReadOnlyList<NpcListItem> Select(IEnumerable<NpcListItem> actors, string? filter, int? limit)
    {
        ArgumentNullException.ThrowIfNull(actors);
        if (limit is <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
        var rows = actors.ToArray();
        var matches = NpcActorListPolicy.Filter(rows, NpcActorKind.Npc, false, filter)
            .Concat(NpcActorListPolicy.Filter(rows, NpcActorKind.Creature, false, filter))
            .OrderBy(actor => actor.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(actor => actor.FormId).ThenBy(actor => actor.IsCreature);
        return (limit is { } count ? matches.Take(count) : matches).ToArray();
    }

    /// <summary>
    ///     Uses exact source paths/order, kind and FormID; labels cannot collide or escape the output directory. Whole-body
    ///     tiles end in <c>-body</c>, so they can share a folder with the portraits.
    /// </summary>
    internal static string FileName(NpcListItem actor, IReadOnlyList<string> sources, BethesdaGame game = BethesdaGame.Unknown,
        bool wholeBody = false)
    {
        var identity = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(identity))
        {
            writer.WriteStartArray();
            foreach (var path in sources)
            {
                writer.WriteStringValue(OperatingSystem.IsWindows()
                    ? Path.GetFullPath(path).ToUpperInvariant() : Path.GetFullPath(path));
            }
            writer.WriteEndArray();
            writer.Flush();
        }
        var key = Convert.ToHexStringLower(SHA256.HashData(identity.WrittenSpan))[..16];
        return $"{ActorKind(actor, game)}_{actor.FormId:X8}-{key}{(wholeBody ? "-body" : "")}.png";
    }

    /// <summary>Captures one actor at a time and atomically publishes successful PNGs; a failed item does not discard earlier output.</summary>
    internal static async Task<ActorThumbnailBatchResult> RunAsync(ActorThumbnailBatchOptions options,
        BethesdaGame game, string primary, IReadOnlyList<string> sourcePaths, IEnumerable<NpcListItem> actors,
        IActorTileProducer producer, CancellationToken cancellationToken, Func<bool>? canContinue = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(producer);
        var expectedRecipe = game switch
        {
            BethesdaGame.Fallout1 or BethesdaGame.Fallout2 => ActorThumbnailRecipe.FalloutCritterSprite(options.Size),
            BethesdaGame.Daggerfall => ActorThumbnailRecipe.DaggerfallCreatureSprite(options.Size),
            BethesdaGame.Redguard => options.FullBody
                ? ActorThumbnailRecipe.RedguardWholeModel(options.Size)
                : ActorThumbnailRecipe.RedguardRestMesh(options.Size),
            _ => options.FullBody
                ? ActorThumbnailRecipe.ActorsTabWholeBodyNative(options.Size)
                : ActorThumbnailRecipe.ActorsTabFullNative(options.Size, 1)
        };
        if (producer.Recipe != expectedRecipe)
            throw new ArgumentException("The portrait recipe must match the game and requested size.", nameof(producer));
        cancellationToken.ThrowIfCancellationRequested();
        var selected = Select(actors, options.Filter, options.Limit);
        if (selected.Count == 0) throw new InvalidOperationException("No actors match the requested filter.");
        var wholeBody = expectedRecipe.WholeBody;
        if (selected.Select(actor => FileName(actor, sourcePaths, game, wholeBody))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != selected.Count)
            throw new InvalidDataException("The selected actor source contains duplicate kind/FormID identities.");
        Directory.CreateDirectory(options.Output);
        var reportPath = Path.Combine(options.Output, $"actor-thumbnails-{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}.jsonl");
        await using var reportFile = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await using var report = new StreamWriter(reportFile, new UTF8Encoding(false)) { AutoFlush = true };
        await report.WriteLineAsync(BatchLine(options, game, primary, sourcePaths, producer.Recipe, selected.Count))
            .ConfigureAwait(false);
        var written = 0;
        var persistentCacheHits = 0;
        var skipped = 0;
        var unsupported = 0;
        var failed = 0;
        var processed = 0;
        var canceled = false;
        foreach (var actor in selected)
        {
            var fileName = FileName(actor, sourcePaths, game, wholeBody);
            var destination = Path.Combine(options.Output, fileName);
            Item item;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!options.Force && File.Exists(destination))
                {
                    item = Describe(actor, game, fileName, "skipped-existing", null);
                }
                else
                {
                    if (expectedRecipe.IsNativeActor)
                    {
                        NpcNativeCapturePolicy.ValidateSelection(game, !actor.IsCreature, actor.IsCreature);
                    }
                    var tile = producer.Render(actor, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (tile.Image is not { } image)
                    {
                        item = Describe(actor, game, fileName, "unsupported", tile.ReasonKey ?? "No actor geometry.");
                    }
                    else
                    {
                        if (image.Width != options.Size || image.Height != options.Size)
                            throw new InvalidDataException("The actor tile has an unexpected output size.");
                        await PngExporter.SavePngAsync(image, destination, options.Force, cancellationToken).ConfigureAwait(false);
                        item = Describe(actor, game, fileName, "written", null,
                            tile.PersistentCacheHit ? "persistent-cache" : "rendered");
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                canceled = true;
                item = Describe(actor, game, fileName, "canceled", "Canceled before publication.");
            }
            catch (NotSupportedException error)
            {
                item = Describe(actor, game, fileName, "unsupported", error.Message);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                item = Describe(actor, game, fileName, "failed", $"{error.GetType().Name}: {error.Message}");
            }
            // Report I/O errors stop the batch rather than being misreported as a recoverable actor failure.
            await report.WriteLineAsync(ItemLine(item)).ConfigureAwait(false);
            processed++;
            if (item.Status == "written")
            {
                written++;
                if (item.PixelOrigin == "persistent-cache") persistentCacheHits++;
            }
            else if (item.Status == "skipped-existing") skipped++;
            else if (item.Status == "unsupported") unsupported++;
            else if (item.Status == "failed") failed++;
            if (canceled || canContinue?.Invoke() == false) break;
        }
        canceled |= cancellationToken.IsCancellationRequested;
        var result = new ActorThumbnailBatchResult(reportPath, written, skipped, unsupported, failed, canceled, persistentCacheHits);
        // Cancellation still publishes the summary; no canceled rendering token prevents reporting completed work.
        await report.WriteLineAsync(SummaryLine(selected.Count, processed, result)).ConfigureAwait(false);
        return result;
    }

    /// <summary>Writes the existing batch schema with default JSON escaping and explicit nullable values.</summary>
    private static string BatchLine(ActorThumbnailBatchOptions options, BethesdaGame game, string primary,
        IReadOnlyList<string> sourcePaths, ActorThumbnailRecipe recipe, int selected)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteString("type", "batch");
        writer.WriteNumber("version", 1);
        writer.WriteString("game", game.ToString());
        writer.WriteString(recipe.IsNativeActor ? "primaryPlugin" : "installRoot",
            Path.GetFullPath(primary));
        writer.WriteStartArray("sources");
        foreach (var path in sourcePaths)
        {
            writer.WriteStringValue(path);
        }
        writer.WriteEndArray();
        writer.WriteString("renderer", recipe.Renderer);
        writer.WriteNumber("recipeRevision", recipe.Revision);
        writer.WriteNumber("size", options.Size);
        writer.WriteString("filter", options.Filter);
        if (options.Limit is { } limit)
        {
            writer.WriteNumber("limit", limit);
        }
        else
        {
            writer.WriteNull("limit");
        }
        writer.WriteNumber("selected", selected);
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Preserves the item record's property order and writes absent labels, reasons and pixel origins as null.</summary>
    private static string ItemLine(Item item)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteString("formId", item.FormId);
        writer.WriteString("editorId", item.EditorId);
        writer.WriteString("name", item.Name);
        writer.WriteString("kind", item.Kind);
        writer.WriteString("file", item.File);
        writer.WriteString("status", item.Status);
        writer.WriteString("reason", item.Reason);
        writer.WriteString("pixelOrigin", item.PixelOrigin);
        writer.WriteString("type", item.Type);
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Writes final counters without reflection, including a canceled or incomplete batch.</summary>
    private static string SummaryLine(int selected, int processed, ActorThumbnailBatchResult result)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteString("type", "summary");
        writer.WriteNumber("selected", selected);
        writer.WriteNumber("processed", processed);
        writer.WriteNumber("remaining", selected - processed);
        writer.WriteBoolean("canceled", result.Canceled);
        writer.WriteBoolean("stopped", !result.Canceled && processed < selected);
        writer.WriteNumber("written", result.Written);
        writer.WriteNumber("skipped", result.Skipped);
        writer.WriteNumber("unsupported", result.Unsupported);
        writer.WriteNumber("failed", result.Failed);
        writer.WriteNumber("persistentCacheHits", result.PersistentCacheHits);
        writer.WriteNumber("exitCode", result.ExitCode);
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static Item Describe(NpcListItem actor, BethesdaGame game, string path, string status, string? reason, string? pixelOrigin = null) =>
        new($"0x{actor.FormId:X8}", actor.EditorId, actor.FullName, ActorKind(actor, game), path, status, reason, pixelOrigin);

    private static string ActorKind(NpcListItem actor, BethesdaGame game)
    {
        if (game == BethesdaGame.Redguard) return "actor";
        return actor.IsCreature ? "creature" : "npc";
    }

    private sealed record Item(string FormId, string? EditorId, string? Name, string Kind, string File, string Status,
        string? Reason, string? PixelOrigin)
    {
        public string Type => "item";
    }
}
