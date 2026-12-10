using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Orchestration;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The header census of one opened source: the console format (<see cref="AssetConsoleFormats" />) of every NIF model
///     and DDX texture in its tree, read from each file's first bytes. An instance is an immutable snapshot, kept in memory
///     for the opened source only.
///     <para>
///         <see cref="Run(AssetBrowseSession, IProgress{WorkProgress}, CancellationToken)" /> walks the tree once
///         (iteratively, in tree order) for candidates, then reads each head through
///         <see cref="Vfs.IGameFileSystem.TryReadPrefix" /> at <see cref="ConcurrencyPolicy.DoubleCores" />. A head that
///         comes back, whatever its length, is described; a null answer leaves the node out, so its cell stays blank and
///         it counts as not read. Null comes from a layer with no ranged reader (a BA2), from a Skyrim Special Edition
///         (BSA v105) entry stored compressed and larger than the head (its LZ4 block cannot be cut), and from a damaged
///         entry or an unreadable loose file. No whole file is ever read.
///     </para>
///     <para>
///         The PlayStation 3 test is <see cref="NifPackedPlatformSources.ForSource" />, the rule the extraction uses, and
///         it is asked only for a big-endian NIF. A cancelled census publishes nothing; any other failure (a source
///         retired while it reads) is logged once and ends the run as a cancellation.
///     </para>
/// </summary>
internal sealed class AssetConsoleFormatCensus
{
    /// <summary>How many files are read between two progress reports.</summary>
    internal const int ProgressStep = 100;

    /// <summary>The run's name in the diagnostics panel and the log.</summary>
    private const string RunName = "asset-console-census";

    /// <summary>Makes a snapshot from candidates in tree order and the formats of those whose heads were read.</summary>
    /// <param name="candidates">Every candidate of the source, in tree order.</param>
    /// <param name="formats">The format of each candidate whose head was read; reference-equality keys are applied.</param>
    internal AssetConsoleFormatCensus(IReadOnlyList<AssetNode> candidates,
        IReadOnlyDictionary<AssetNode, AssetConsoleFormat> formats)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(formats);
        Candidates = Array.AsReadOnly(candidates.ToArray());
        var byNode = new Dictionary<AssetNode, AssetConsoleFormat>(formats.Count, ReferenceEqualityComparer.Instance);
        foreach (var (node, format) in formats)
        {
            byNode.Add(node, format);
        }

        Formats = new ReadOnlyDictionary<AssetNode, AssetConsoleFormat>(byNode);
    }

    /// <summary>Every NIF model and DDX texture of the source (<see cref="AssetConsoleFormats.IsCandidate" />), in tree order.</summary>
    internal IReadOnlyList<AssetNode> Candidates { get; }

    /// <summary>How many candidates the source holds.</summary>
    internal int CandidateCount => Candidates.Count;

    /// <summary>The format of every candidate whose head was read, keyed by node reference.</summary>
    internal IReadOnlyDictionary<AssetNode, AssetConsoleFormat> Formats { get; }

    /// <summary>How many candidates could not be read from their first bytes.</summary>
    internal int NotRead => CandidateCount - Formats.Count;

    /// <summary>A node's format, or <see cref="AssetConsoleFormat.None" /> when it is no candidate or was not read.</summary>
    /// <param name="node">Any node.</param>
    /// <returns>The format.</returns>
    internal AssetConsoleFormat FormatOf(AssetNode node) =>
        Formats.TryGetValue(node, out var format) ? format : AssetConsoleFormat.None;

    /// <summary>Reads the census of a source with the extraction's PlayStation 3 rule.</summary>
    /// <param name="session">The opened source; its tree must be prepared or preparable.</param>
    /// <param name="progress">Receives (done, total) at the start, every <see cref="ProgressStep" /> files and at the end.</param>
    /// <param name="cancellationToken">Stops the reads; a cancelled run returns nothing.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="OperationCanceledException">The run was cancelled, or failed and was logged.</exception>
    internal static AssetConsoleFormatCensus Run(AssetBrowseSession session, IProgress<WorkProgress>? progress,
        CancellationToken cancellationToken) =>
        Run(session, IsPs3Source, progress, cancellationToken);

    /// <summary>Reads the census of a source with the caller's PlayStation 3 test (tests pass their own).</summary>
    /// <param name="session">The opened source.</param>
    /// <param name="isPs3Source">Whether a node's source label is a PlayStation 3 install; asked for big-endian NIFs only.</param>
    /// <param name="progress">Receives (done, total) at the start, every <see cref="ProgressStep" /> files and at the end.</param>
    /// <param name="cancellationToken">Stops the reads; a cancelled run returns nothing.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="OperationCanceledException">The run was cancelled, or failed and was logged.</exception>
    internal static AssetConsoleFormatCensus Run(AssetBrowseSession session, Func<string, bool> isPs3Source,
        IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(isPs3Source);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Read(session, isPs3Source, progress, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Logger.Instance.Warn("[AssetConsoleFormatCensus] The header census of {0} stopped: {1}",
                session.SourcePath, error.Message);
            throw new OperationCanceledException("The header census stopped.", error, cancellationToken);
        }
    }

    /// <summary>The candidates under a root, in tree order (folders before files, by name), by an iterative walk.</summary>
    /// <param name="root">The tree root.</param>
    /// <param name="cancellationToken">Observed once per node.</param>
    /// <returns>The candidates.</returns>
    internal static List<AssetNode> CandidatesUnder(AssetNode root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var candidates = new List<AssetNode>();
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = pending.Pop();
            var children = node.Children;
            for (var index = children.Count - 1; index >= 0; index--)
            {
                pending.Push(children[index]);
            }

            if (AssetConsoleFormats.IsCandidate(node))
            {
                candidates.Add(node);
            }
        }

        return candidates;
    }

    /// <summary>The walk and the parallel head reads.</summary>
    private static AssetConsoleFormatCensus Read(AssetBrowseSession session, Func<string, bool> isPs3Source,
        IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        var files = session.FileSystem;
        var candidates = CandidatesUnder(session.Root, cancellationToken);
        var total = candidates.Count;
        var formats = new AssetConsoleFormat[total];
        var done = 0;
        progress?.Report(new WorkProgress(0, total));
        ParallelWork.For(RunName, 0, total, ConcurrencyPolicy.DoubleCores, index =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var node = candidates[index];
            if (files.TryReadPrefix(node.VirtualPath, AssetConsoleFormats.HeadBytes(node)) is { } head)
            {
                formats[index] = AssetConsoleFormats.Describe(node, head.Data, isPs3Source);
            }

            var count = Interlocked.Increment(ref done);
            if (count % ProgressStep == 0 && count != total)
            {
                progress?.Report(new WorkProgress(count, total));
            }
        }, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var read = new Dictionary<AssetNode, AssetConsoleFormat>(total, ReferenceEqualityComparer.Instance);
        for (var index = 0; index < total; index++)
        {
            if (formats[index] != AssetConsoleFormat.None)
            {
                read.Add(candidates[index], formats[index]);
            }
        }

        progress?.Report(new WorkProgress(total, total));
        return new AssetConsoleFormatCensus(candidates, read);
    }

    /// <summary>
    ///     The extraction's rule: a source under the Fallout: New Vegas PlayStation 3 install. Also the Assets preview's
    ///     Model details rule (<see cref="AssetNifPreviewSource.LoadWithDetails" />), so both name a model's form alike.
    /// </summary>
    internal static bool IsPs3Source(string source) => NifPackedPlatformSources.ForSource(source) == NifPackedPlatform.Ps3;
}
