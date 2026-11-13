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
        int? limit = null, bool force = false, string[]? loadOrder = null)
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
    }

    internal string Install { get; }
    internal string Output { get; }
    internal int Size { get; }
    internal string? Filter { get; }
    internal int? Limit { get; }
    internal bool Force { get; }
    internal string[]? LoadOrder { get; }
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
    private static readonly JsonSerializerOptions ReportJson = new(JsonSerializerDefaults.Web);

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

    /// <summary>Uses exact source paths/order, kind and FormID; labels cannot collide or escape the output directory.</summary>
    internal static string FileName(NpcListItem actor, IReadOnlyList<string> sources)
    {
        var identity = JsonSerializer.Serialize(sources.Select(path => OperatingSystem.IsWindows()
            ? Path.GetFullPath(path).ToUpperInvariant() : Path.GetFullPath(path)).ToArray());
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..16];
        return $"{(actor.IsCreature ? "creature" : "npc")}_{actor.FormId:X8}-{key}.png";
    }

    /// <summary>Captures one actor at a time and atomically publishes successful PNGs; a failed item does not discard earlier output.</summary>
    internal static async Task<ActorThumbnailBatchResult> RunAsync(ActorThumbnailBatchOptions options,
        BethesdaGame game, string primary, IReadOnlyList<string> sourcePaths, IEnumerable<NpcListItem> actors,
        IActorTileProducer producer, CancellationToken cancellationToken, Func<bool>? canContinue = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(producer);
        if (producer.Recipe != ActorThumbnailRecipe.ActorsTabFullNative(options.Size, 1))
            throw new ArgumentException("The batch requires the Actors tab's complete native portrait recipe.", nameof(producer));
        cancellationToken.ThrowIfCancellationRequested();
        var selected = Select(actors, options.Filter, options.Limit);
        if (selected.Count == 0) throw new InvalidOperationException("No actors match the requested filter.");
        if (selected.Select(actor => FileName(actor, sourcePaths)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != selected.Count)
            throw new InvalidDataException("The selected actor source contains duplicate kind/FormID identities.");
        Directory.CreateDirectory(options.Output);
        var reportPath = Path.Combine(options.Output, $"actor-thumbnails-{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}.jsonl");
        await using var reportFile = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await using var report = new StreamWriter(reportFile, new UTF8Encoding(false)) { AutoFlush = true };
        await report.WriteLineAsync(JsonSerializer.Serialize(new
        {
            type = "batch", version = 1, game = game.ToString(), primaryPlugin = Path.GetFullPath(primary),
            sources = sourcePaths, renderer = producer.Recipe.Renderer, recipeRevision = producer.Recipe.Revision,
            size = options.Size, filter = options.Filter, limit = options.Limit, selected = selected.Count
        }, ReportJson)).ConfigureAwait(false);
        var written = 0;
        var persistentCacheHits = 0;
        var skipped = 0;
        var unsupported = 0;
        var failed = 0;
        var processed = 0;
        var canceled = false;
        foreach (var actor in selected)
        {
            var fileName = FileName(actor, sourcePaths);
            var destination = Path.Combine(options.Output, fileName);
            Item item;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!options.Force && File.Exists(destination))
                {
                    item = Describe(actor, fileName, "skipped-existing", null);
                }
                else
                {
                    NpcNativeCapturePolicy.ValidateSelection(game, !actor.IsCreature, actor.IsCreature);
                    var tile = producer.Render(actor, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (tile.Image is not { } image)
                    {
                        item = Describe(actor, fileName, "unsupported", tile.ReasonKey ?? "No actor geometry.");
                    }
                    else
                    {
                        if (image.Width != options.Size || image.Height != options.Size)
                            throw new InvalidDataException("The native actor tile has an unexpected output size.");
                        await PngExporter.SavePngAsync(image, destination, options.Force, cancellationToken).ConfigureAwait(false);
                        item = Describe(actor, fileName, "written", null,
                            tile.PersistentCacheHit ? "persistent-cache" : "rendered");
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                canceled = true;
                item = Describe(actor, fileName, "canceled", "Canceled before publication.");
            }
            catch (NotSupportedException error)
            {
                item = Describe(actor, fileName, "unsupported", error.Message);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                item = Describe(actor, fileName, "failed", $"{error.GetType().Name}: {error.Message}");
            }
            // Report I/O errors stop the batch rather than being misreported as a recoverable actor failure.
            await report.WriteLineAsync(JsonSerializer.Serialize(item, ReportJson)).ConfigureAwait(false);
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
        await report.WriteLineAsync(JsonSerializer.Serialize(new
        {
            type = "summary", selected = selected.Count, processed, remaining = selected.Count - processed, canceled,
            stopped = !canceled && processed < selected.Count,
            result.Written, result.Skipped, result.Unsupported, result.Failed, result.PersistentCacheHits, result.ExitCode
        }, ReportJson)).ConfigureAwait(false);
        return result;
    }

    private static Item Describe(NpcListItem actor, string path, string status, string? reason, string? pixelOrigin = null) =>
        new($"0x{actor.FormId:X8}", actor.EditorId, actor.FullName, actor.IsCreature ? "creature" : "npc", path, status, reason, pixelOrigin);

    private sealed record Item(string FormId, string? EditorId, string? Name, string Kind, string File, string Status,
        string? Reason, string? PixelOrigin)
    {
        public string Type => "item";
    }
}
