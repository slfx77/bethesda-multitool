using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The census of one item (plan sections 3 and 4), in the shape of Shared's dump operation: a 64 KiB content probe
///     through the registry, then for the one supporting reader the memory gate (<see cref="ModelMemoryGate.RunAsync" />
///     with <see cref="BethesdaModelWorkflow.EstimateMemory" />) around a full <see cref="ModelReadPurpose.Inspection" />
///     read at <see cref="ModelNativeDetail.Metadata" /> through <see cref="ModelReadLifetime" />, the facts and tags
///     extracted from the document, and the lifetime retired before the next item opens. Only the
///     <see cref="MeshCensusRecord" /> survives the item; no document, coverage or byte buffer does.
/// </summary>
/// <remarks>
///     <para>
///         Verdicts: no reader recognizes the prefix (NotAModel, never read further and never hashed); two or more do
///         (Ambiguous); one declines it in its probe or its read (Unsupported, hashed once under
///         <see cref="MaximumDigestBytes" />); the read fails on corrupt input (Failed, hashed the same way); the gate
///         times out (NotAttempted) or its watchdog stops the read (Failed). Caller cancellation throws, so a canceled
///         census publishes nothing.
///     </para>
///     <para>
///         Stop rule (Shared's batch rule, as <c>ModelConvertOperation</c> applies it): memory admission timing out, the
///         watchdog firing, the gate's own observation failing or the read's input and cache failing to retire marks the
///         row <see cref="MeshCensusRecord.StopsCensus" />, and the workflow attempts nothing after it
///         (<see cref="NotAttempted" />).
///     </para>
///     <para>One item at a time: a second concurrent <see cref="ExecuteAsync" /> throws, as the Shared operations do.</para>
/// </remarks>
internal sealed class MeshCensusOperation
{
    /// <summary>The most bytes the census hashes for an item no reader read: the NIF reader's source bound.</summary>
    public const long MaximumDigestBytes = NifModelReader.MaximumSourceBytes;

    /// <summary>The reason of an item whose memory admission timed out.</summary>
    public const string AdmissionReason = "Memory admission timed out before the full read.";

    /// <summary>The reason of an item whose read the memory watchdog stopped.</summary>
    public const string WatchdogReason = "Memory watchdog stopped the census read.";

    /// <summary>The reason of every item after the one that stopped the census.</summary>
    public const string StoppedReason =
        "Not attempted: an earlier item stopped the census (memory admission, memory observation or input retirement).";

    private const int MaximumReasonCharacters = 2048;

    private static readonly object CacheMarker = new();

    private readonly IReadOnlyDictionary<string, string> _appOptions;
    private readonly ModelMemoryGate _memory;
    private readonly string? _platform;
    private readonly ModelSourceRegistry _readers;
    private readonly ModelCompanionResolver? _resolver;
    private readonly TimeProvider _time;
    private readonly ConditionalWeakTable<IModelReadCacheScope, object> _usedCaches = new();
    private int _running;

    /// <summary>Composes the registry, the memory gate and the read context every item of one input shares.</summary>
    /// <param name="readers">The registered readers (<see cref="BethesdaModelWorkflow.CreateReaders" />).</param>
    /// <param name="memory">The memory admission gate.</param>
    /// <param name="appOptions">The reader options (<see cref="BethesdaModelWorkflow.CreateAppOptions" />).</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The census platform (<c>x360</c>, <c>ps3</c> or null), for the platform-keyed tags.</param>
    /// <param name="timeProvider">The clock the elapsed times are measured with, or the system clock.</param>
    public MeshCensusOperation(ModelSourceRegistry readers, ModelMemoryGate memory,
        IReadOnlyDictionary<string, string> appOptions, ModelCompanionResolver? resolver, string? platform,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(readers);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(appOptions);
        _readers = readers;
        _memory = memory;
        _appOptions = appOptions;
        _resolver = resolver;
        _platform = platform;
        _time = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Censuses one item (see the type summary).</summary>
    /// <param name="item">The planned item; its source stays owned by the caller.</param>
    /// <param name="inputIndex">The index of the command-line input it came from.</param>
    /// <param name="cancellationToken">Cancels probing, admission and reading.</param>
    /// <returns>The item's record.</returns>
    /// <exception cref="InvalidOperationException">Another item is being censused by this operation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled.</exception>
    public async Task<MeshCensusRecord> ExecuteAsync(ModelInputItem item, int inputIndex,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            throw new InvalidOperationException("This census operation already has an active item.");
        }

        try
        {
            return await CensusAsync(item, inputIndex, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    /// <summary>
    ///     The NotAttempted row of an item the census did not probe, because an earlier item stopped it: the item's
    ///     identity only, no reader, key or digest.
    /// </summary>
    /// <param name="item">The planned item.</param>
    /// <param name="inputIndex">The index of the command-line input it came from.</param>
    /// <returns>The row.</returns>
    public static MeshCensusRecord NotAttempted(ModelInputItem item, int inputIndex)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Planned(item, inputIndex) with { Verdict = MeshCensusVerdict.NotAttempted, Reason = StoppedReason };
    }

    /// <summary>The SHA-256 and length of an item's bytes, or nulls when it is longer than the bound.</summary>
    /// <param name="item">The item.</param>
    /// <param name="maximumBytes">The most bytes hashed.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The lowercase digest and the byte length, or nulls past the bound.</returns>
    public static async Task<(string? Sha256, long? Length)> DigestAsync(ModelSourceItem item, long maximumBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var input = await item.OpenReadAsync(cancellationToken).ConfigureAwait(false);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long length = 0;
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            length += read;
            if (length > maximumBytes)
            {
                return (null, null);
            }

            hash.AppendData(buffer, 0, read);
        }

        return (Convert.ToHexStringLower(hash.GetHashAndReset()), length);
    }

    /// <summary>Probes, admits, reads and describes one item.</summary>
    private async Task<MeshCensusRecord> CensusAsync(ModelInputItem item, int inputIndex,
        CancellationToken cancellationToken)
    {
        var started = _time.GetTimestamp();
        var source = item.Source;
        var census = Planned(item, inputIndex);

        ModelSourceSelection selection;
        try
        {
            var candidate = await ModelSourceCandidate.CreateAsync(source, cancellationToken).ConfigureAwait(false);
            selection = _readers.Probe(candidate, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception failure) when (IsOrdinary(failure))
        {
            return census with { Reason = Bound(failure.Message), ElapsedSeconds = Elapsed(started) };
        }

        if (selection.Kind == ModelSourceSelectionKind.NotAModel)
        {
            return census with { Verdict = MeshCensusVerdict.NotAModel, ElapsedSeconds = Elapsed(started) };
        }

        if (selection.Kind == ModelSourceSelectionKind.Ambiguous)
        {
            return census with
            {
                Verdict = MeshCensusVerdict.Ambiguous,
                Reason = Bound("Multiple readers recognized this content: " +
                               string.Join(", ", selection.Matches.Select(static found => found.FormatId))),
                ElapsedSeconds = Elapsed(started)
            };
        }

        var match = selection.Matches[0];
        var probe = match.Result;
        census = census with
        {
            Reader = match.FormatId,
            Confidence = probe.Confidence.ToString(),
            Evidence = probe.Evidence?.Description
        };
        if (selection.Kind == ModelSourceSelectionKind.Unsupported || selection.Reader is not { } reader ||
            !reader.SupportsInspectionWithoutPixelDecoding)
        {
            census = census with
            {
                Verdict = MeshCensusVerdict.Unsupported,
                Reason = Bound(selection.Kind == ModelSourceSelectionKind.Unsupported
                    ? probe.Reason ?? "The reader declined the content."
                    : "This reader has not declared support for inspection without pixel decoding."),
                Key = MeshCensusFacts.KeyWithoutRows(match.FormatId, probe.Evidence?.Description)
            };
            return await CompleteAsync(census, source, started, cancellationToken).ConfigureAwait(false);
        }

        var estimate = BethesdaModelWorkflow.EstimateMemory(item);
        var recognized = census;
        var run = await _memory.RunAsync(estimate,
            token => ReadAsync(recognized, source, reader, probe, token), cancellationToken).ConfigureAwait(false);
        var memory = new MeshCensusMemory(run.Usage.Estimate.RequiredAvailableBytes, run.Usage.PeakPrivateBytes,
            run.Usage.MinimumAvailableBytes);
        var stops = run.MemoryPressure || (run.Failure is not null && !run.Canceled);
        if (run.Result is { } result)
        {
            if (run.Admitted && run.MemoryPressure &&
                result.Verdict is not (MeshCensusVerdict.Supported or MeshCensusVerdict.Unsupported))
            {
                result = result with { Verdict = MeshCensusVerdict.Failed, Reason = WatchdogReason };
            }

            return await CompleteAsync(result with { Memory = memory, StopsCensus = result.StopsCensus || stops },
                source, started, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!run.Admitted && run.MemoryPressure)
        {
            return recognized with
            {
                Verdict = MeshCensusVerdict.NotAttempted,
                Reason = AdmissionReason,
                Key = MeshCensusFacts.KeyWithoutRows(match.FormatId, probe.Evidence?.Description),
                Memory = memory,
                StopsCensus = true,
                ElapsedSeconds = Elapsed(started)
            };
        }

        var reason = run.MemoryPressure
            ? WatchdogReason
            : run.Failure?.Message ?? "The census read returned no result.";
        return recognized with
        {
            Verdict = MeshCensusVerdict.Failed,
            Reason = Bound(reason),
            Key = MeshCensusFacts.KeyWithoutRows(match.FormatId, probe.Evidence?.Description),
            Memory = memory,
            StopsCensus = stops,
            ElapsedSeconds = Elapsed(started)
        };
    }

    /// <summary>The identity part of an item's row: where it came from, before any probe.</summary>
    private static MeshCensusRecord Planned(ModelInputItem item, int inputIndex)
    {
        var source = item.Source;
        return new MeshCensusRecord
        {
            InputIndex = inputIndex,
            Entry = item.RelativePath,
            SourcePath = source.Reference.Path,
            OccurrenceId = source.Reference.OccurrenceId,
            Provenance = source.Entry.Provenance,
            ExplicitlyNamed = item.ExplicitlyNamed,
            Size = source.Length,
            Verdict = MeshCensusVerdict.Failed
        };
    }

    /// <summary>
    ///     The admitted read: the lifetime reads the item for inspection, the facts and tags are extracted, and the
    ///     lifetime is retired; a declined read is Unsupported and a failed one Failed, each with the reader's message.
    /// </summary>
    private async Task<MeshCensusRecord> ReadAsync(MeshCensusRecord recognized, ModelSourceItem source,
        IModelSourceReader reader, ModelProbeResult probe, CancellationToken token)
    {
        var lifetime = new ModelReadLifetime();
        MeshCensusRecord census;
        try
        {
            var read = await lifetime.ReadAsync(source, reader, BethesdaModelRegistration.CreateCache,
                cache => _usedCaches.TryAdd(cache, CacheMarker), ModelNativeDetail.Metadata, _appOptions, _resolver,
                ModelReadPurpose.Inspection, token).ConfigureAwait(false);
            census = Describe(recognized, read, probe);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (NotSupportedException failure)
        {
            census = recognized with
            {
                Verdict = MeshCensusVerdict.Unsupported,
                Reason = Bound(failure.Message),
                Key = MeshCensusFacts.KeyWithoutRows(reader.FormatId, recognized.Evidence)
            };
        }
        catch (Exception failure) when (IsOrdinary(failure))
        {
            census = recognized with
            {
                Verdict = MeshCensusVerdict.Failed,
                Reason = Bound(failure.Message),
                Key = MeshCensusFacts.KeyWithoutRows(reader.FormatId, recognized.Evidence)
            };
        }
        finally
        {
            await lifetime.RetireAsync().ConfigureAwait(false);
        }

        if (lifetime.CleanupFailure is { } cleanup)
        {
            await RetireLeftoversAsync(lifetime).ConfigureAwait(false);
            census = census with
            {
                Reason = Bound(census.Reason is null ? "cleanup: " + cleanup : census.Reason + "; cleanup: " + cleanup),
                StopsCensus = true
            };
        }

        return census;
    }

    /// <summary>The Supported record of one read: its key, variants, digest, census, tags and row counts.</summary>
    private MeshCensusRecord Describe(MeshCensusRecord recognized, ModelReadResult read, ModelProbeResult probe)
    {
        var formatId = recognized.Reader ?? throw new InvalidOperationException("A read record names its reader.");
        var document = read.Document;
        var (key, variants) = MeshCensusFacts.KeyAndVariants(formatId, document, recognized.Evidence);
        var tags = MeshCensusTagger.Tag(formatId, read, probe, _platform, recognized.Size);
        return recognized with
        {
            Verdict = MeshCensusVerdict.Supported,
            Key = key,
            Variants = variants,
            Sha256 = MeshCensusFacts.ReadSha256(document),
            BlockTypes = MeshCensusFacts.BlockTypes(formatId, read.Coverage),
            Tags = tags.SortedTags(),
            Undecidable = tags.SortedUndecidable(),
            Coverage = MeshCensusFacts.Coverage(read.Coverage),
            NativeRows = document.NativeStates.Count,
            SummarizedRows = MeshCensusFacts.SummarizedRows(document),
            Diagnostics = document.Diagnostics.Count
        };
    }

    /// <summary>
    ///     Completes a recognized record: hashes the item (under <see cref="MaximumDigestBytes" />) when the reader left
    ///     no digest or the length unknown, and stamps the elapsed time.
    /// </summary>
    private async Task<MeshCensusRecord> CompleteAsync(MeshCensusRecord census, ModelSourceItem source, long started,
        CancellationToken cancellationToken)
    {
        if (census.Sha256 is null || census.Size is null)
        {
            try
            {
                var (sha256, length) = await DigestAsync(source, MaximumDigestBytes, cancellationToken)
                    .ConfigureAwait(false);
                census = census with { Sha256 = census.Sha256 ?? sha256, Size = census.Size ?? length };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception failure) when (IsOrdinary(failure))
            {
                census = census with
                {
                    Reason = Bound(census.Reason is null
                        ? "digest: " + failure.Message
                        : census.Reason + "; digest: " + failure.Message)
                };
            }
        }

        return census with { ElapsedSeconds = Elapsed(started) };
    }

    /// <summary>Retries the disposal of a lifetime's unretired input and cache.</summary>
    private static async Task RetireLeftoversAsync(ModelReadLifetime lifetime)
    {
        try
        {
            if (lifetime.UnretiredInput is { } input)
            {
                await input.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception failure) when (IsOrdinary(failure))
        {
            // The first failure is already in the record's reason; a second attempt adds nothing.
        }

        try
        {
            if (lifetime.UnretiredCache is { } cache)
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception failure) when (IsOrdinary(failure))
        {
            // As above.
        }
    }

    /// <summary>Seconds elapsed since a timestamp.</summary>
    private double Elapsed(long started)
    {
        return _time.GetElapsedTime(started).TotalSeconds;
    }

    /// <summary>A message bounded to 2,048 characters.</summary>
    private static string Bound(string message)
    {
        return message.Length <= MaximumReasonCharacters ? message : message[..MaximumReasonCharacters] + " [truncated]";
    }

    /// <summary>Leaves exhausted-memory and process-corrupting faults outside item accounting.</summary>
    private static bool IsOrdinary(Exception failure)
    {
        return failure is not (OutOfMemoryException or StackOverflowException or AccessViolationException);
    }
}
