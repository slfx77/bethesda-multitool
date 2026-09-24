using System.Runtime.ExceptionServices;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     One model read through BMT's own debug read path (<see cref="BethesdaModelWorkflow.ReadDocumentAsync" />, plan
///     section 5, "Debug commands"): the structurally validated document, its source coverage and the probe's evidence.
///     It holds the input stream, the per-item cache, the texture companion source and the input's asset source until it
///     is disposed.
/// </summary>
/// <remarks>
///     The document owns its geometry and image bytes, so a consumer (the dumper, the Blender packager) needs no source.
///     The handles stay open anyway so that retirement happens once, after every consumer finished, in the Shared read
///     lifetime's order: the input stream, the cache, the companion source, then the input's own source. Every handle
///     gets its attempt even when an earlier one fails.
/// </remarks>
public sealed class BethesdaModelRead : IAsyncDisposable
{
    private IAsyncDisposable? _companions;
    private IModelReadCacheScope? _cache;
    private Stream? _input;
    private IAsyncDisposable? _source;

    /// <summary>Takes ownership of every handle of a completed read.</summary>
    /// <param name="item">The planned input item.</param>
    /// <param name="read">The reader's validated result.</param>
    /// <param name="formatEvidence">The probe's evidence description, if any.</param>
    /// <param name="input">The opened input stream.</param>
    /// <param name="cache">The per-item cache the read used.</param>
    /// <param name="companions">The texture companion source, or null when none was opened.</param>
    /// <param name="source">The asset source the input item belongs to.</param>
    internal BethesdaModelRead(ModelInputItem item, ModelReadResult read, string? formatEvidence, Stream input,
        IModelReadCacheScope cache, BethesdaTextureCompanions? companions, IAsyncDisposable source)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(source);
        Item = item;
        Document = read.Document;
        Coverage = read.Coverage;
        FormatEvidence = formatEvidence;
        CompanionSourceId = companions?.Id;
        _input = input;
        _cache = cache;
        _companions = companions;
        _source = source;
    }

    /// <summary>The planned input item (file or archive entry).</summary>
    public ModelInputItem Item { get; }

    /// <summary>The document, already checked by <see cref="SceneValidation.ValidateStructure" />.</summary>
    public ModelDocument Document { get; }

    /// <summary>The reader's census and classification of the source.</summary>
    public ModelSourceCoverage Coverage { get; }

    /// <summary>The probe's evidence description, for example <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>.</summary>
    public string? FormatEvidence { get; }

    /// <summary>The id of the input's asset source (process-local for an archive).</summary>
    public string InputSourceId => Item.Source.Reference.SourceId;

    /// <summary>The id of the texture companion source (a GUID per open), or null when none was opened.</summary>
    public string? CompanionSourceId { get; }

    /// <summary>Retires the input stream, the cache, the companion source and the input's source, in that order.</summary>
    /// <returns>Completion after every handle got its attempt.</returns>
    /// <exception cref="IOException">Several handles failed to close (the first failure is the inner exception).</exception>
    public async ValueTask DisposeAsync()
    {
        var (input, cache, companions, source) = (_input, _cache, _companions, _source);
        (_input, _cache, _companions, _source) = (null, null, null, null);
        await RetireAsync(input, cache, companions, source).ConfigureAwait(false);
    }

    /// <summary>
    ///     Retires read handles in the Shared read lifetime's order (input stream, cache, companion source, then the input's
    ///     source), attempting every one. A single failure is rethrown unchanged; several become one
    ///     <see cref="IOException" /> naming them all, with the first as its inner exception.
    /// </summary>
    /// <param name="input">The input stream, or null.</param>
    /// <param name="cache">The per-item cache, or null.</param>
    /// <param name="companions">The companion source, or null.</param>
    /// <param name="source">The input's asset source, or null.</param>
    /// <returns>Completion after every attempt.</returns>
    internal static async ValueTask RetireAsync(Stream? input, IModelReadCacheScope? cache,
        IAsyncDisposable? companions, IAsyncDisposable? source)
    {
        List<Exception>? failures = null;
        failures = await AttemptAsync(input, failures).ConfigureAwait(false);
        failures = await AttemptAsync(cache, failures).ConfigureAwait(false);
        failures = await AttemptAsync(companions, failures).ConfigureAwait(false);
        failures = await AttemptAsync(source, failures).ConfigureAwait(false);
        if (failures is null)
        {
            return;
        }

        if (failures.Count == 1)
        {
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        }

        throw new IOException(
            "Several model read handles failed to close: " + string.Join("; ", failures.Select(f => f.Message)),
            failures[0]);
    }

    /// <summary>Disposes one handle, recording an ordinary failure instead of stopping the sequence.</summary>
    private static async ValueTask<List<Exception>?> AttemptAsync(IAsyncDisposable? handle, List<Exception>? failures)
    {
        if (handle is null)
        {
            return failures;
        }

        try
        {
            await handle.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not (OutOfMemoryException or StackOverflowException
                                            or AccessViolationException))
        {
            (failures ??= []).Add(failure);
        }

        return failures;
    }
}
