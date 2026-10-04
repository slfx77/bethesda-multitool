using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Media.Processing.Models;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The <c>mesh census</c> run (plan sections 1 and 9): every command-line input expanded the way <c>mesh convert</c>
///     expands it, every item censused one at a time through one <see cref="MeshCensusOperation" /> per input, and the
///     rows gathered into a <see cref="MeshCensusDocument" />.
/// </summary>
/// <remarks>
///     <para>
///         Inputs, in command-line order: a directory (every file below it, recursively, through
///         <see cref="ModelInputExpansion.DirectoryAsync" /> over a <see cref="FolderAssetSource" />); an archive by the
///         workflow's own rule (<see cref="BethesdaModelWorkflow.IsArchive" />: <c>.bsa</c>, <c>.ba2</c>, and since
///         cut-1c slice 8 an XnGine <c>.bs6</c> or a Redguard <c>.rob</c> recognized by content), opened through the
///         workflow's own opener (<see cref="BethesdaModelWorkflow.OpenArchive" />, the game-aware archive session) and
///         enumerated with <see cref="ModelInputExpansion.ContainerAsync" />, which takes <c>--all</c> or, when it is the
///         only archive, <c>--entry</c>; or a loose file in its folder (<see cref="BethesdaModelWorkflow.OpenLooseFolder" />
///         and <see cref="BethesdaModelWorkflow.LooseFileItem" />). Cut-1c slice 8 made those openers internal (plan
///         Q1, follow-up F1), so the census no longer re-states them.
///     </para>
///     <para>
///         Read context, per input: the <c>--skeleton</c> companion composed over the input's texture companions
///         (<see cref="BethesdaModelWorkflow.OpenTextureCompanions(string, IReadOnlyList{string})" />), and the app options of
///         <see cref="BethesdaModelWorkflow.CreateAppOptions" />, exactly as the sibling commands compose them.
///     </para>
///     <para>
///         Stop rule (Shared's batch rule): once an item's memory admission, memory observation or input retirement
///         fails (<see cref="MeshCensusRecord.StopsCensus" />), every later item, of this input and the next, becomes a
///         NotAttempted row without being probed, and the census exits 1. Caller cancellation throws, so a canceled
///         census returns no document.
///     </para>
/// </remarks>
internal static class MeshCensusWorkflow
{
    /// <summary>Runs the census over the inputs.</summary>
    /// <param name="inputs">The command-line inputs, in order; at least one.</param>
    /// <param name="options">The read context and archive selection.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels enumeration, probing, admission and reading.</param>
    /// <param name="timeProvider">The clock the elapsed times are measured with, or the system clock.</param>
    /// <returns>The census document.</returns>
    /// <exception cref="MeshCensusUsageException">The inputs and the archive selection contradict each other.</exception>
    /// <exception cref="FileNotFoundException">An input does not exist, or the skeleton file does not exist.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled.</exception>
    public static async Task<MeshCensusDocument> RunAsync(IReadOnlyList<string> inputs, MeshCensusOptions options,
        ModelMemoryGate? memory, CancellationToken cancellationToken, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(options);
        var planned = Plan(inputs, options);
        var time = timeProvider ?? TimeProvider.System;
        var started = time.GetTimestamp();
        var registry = BethesdaModelWorkflow.CreateReaders();
        var gate = memory ?? ModelProcessMemoryObserver.CreateGate();
        await using var skeleton = BethesdaSkeletonCompanion.Open(options.Skeleton);
        var appOptions =
            BethesdaModelWorkflow.CreateAppOptions(options.Game, platform: options.Platform, skeleton: skeleton?.Path);
        var run = new Run(registry, gate, appOptions, skeleton, options, time);
        var described = new List<MeshCensusInput>(planned.Count);
        for (var index = 0; index < planned.Count; index++)
        {
            described.Add(await run.CensusInputAsync(index, planned[index].Path, planned[index].Kind, cancellationToken)
                .ConfigureAwait(false));
        }

        return MeshCensusDocument.Create(options, MeshCensusDocument.DescribeReaders(registry), described, run.Records,
            run.Stopped, time.GetElapsedTime(started).TotalSeconds);
    }

    /// <summary>
    ///     Classifies every input (a directory, else an archive by the workflow's rule, else a file), applies the usage
    ///     rules, then requires every input to exist; usage is checked first, so a missing <c>.bsa</c> or <c>.ba2</c>
    ///     without a selection is a usage error (a missing <c>.bs6</c> or <c>.rob</c> has no content to recognize, so it is
    ///     classified as a file and reported missing).
    /// </summary>
    /// <param name="inputs">The command-line inputs.</param>
    /// <param name="options">The archive selection.</param>
    /// <returns>The full paths and kinds, in command-line order.</returns>
    /// <exception cref="MeshCensusUsageException">A usage rule fails.</exception>
    /// <exception cref="FileNotFoundException">An input does not exist.</exception>
    internal static IReadOnlyList<(string Path, MeshCensusInputKind Kind)> Plan(IReadOnlyList<string> inputs,
        MeshCensusOptions options)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(options);
        if (inputs.Count == 0)
        {
            throw new MeshCensusUsageException("mesh census needs at least one input.");
        }

        var planned = new List<(string Path, MeshCensusInputKind Kind)>(inputs.Count);
        foreach (var input in inputs)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                throw new MeshCensusUsageException("A census input is empty.");
            }

            var full = Path.GetFullPath(input);
            var kind = Directory.Exists(full) ? MeshCensusInputKind.Directory
                : BethesdaModelWorkflow.IsArchive(full) ? MeshCensusInputKind.Archive
                : MeshCensusInputKind.File;
            planned.Add((full, kind));
        }

        var archives = planned.Count(static input => input.Kind == MeshCensusInputKind.Archive);
        if (options.Entries.Count > 0 && options.All)
        {
            throw new MeshCensusUsageException("--entry and --all exclude each other.");
        }

        if (options.Entries.Count > 0 && archives != 1)
        {
            throw new MeshCensusUsageException(
                "--entry needs exactly one archive input (" + BethesdaModelWorkflow.ArchiveKinds +
                "); several archives take --all.");
        }

        if (archives > 0 && options.Entries.Count == 0 && !options.All)
        {
            throw new MeshCensusUsageException(
                "An archive input needs --entry naming the models inside it, or --all to census every entry.");
        }

        foreach (var (path, kind) in planned)
        {
            if (kind != MeshCensusInputKind.Directory && !File.Exists(path))
            {
                throw new FileNotFoundException("The census input does not exist.", path);
            }
        }

        return planned;
    }

    /// <summary>Yields one already planned item.</summary>
    private static async IAsyncEnumerable<ModelInputItem> Single(ModelInputItem item,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask.ConfigureAwait(false);
        yield return item;
    }

    /// <summary>
    ///     One census run: the shared read context, the rows in census order and whether an item stopped the census.
    /// </summary>
    private sealed class Run(
        ModelSourceRegistry registry,
        ModelMemoryGate gate,
        IReadOnlyDictionary<string, string> appOptions,
        BethesdaSkeletonCompanion? skeleton,
        MeshCensusOptions options,
        TimeProvider time)
    {
        /// <summary>Every row, in census order.</summary>
        public List<MeshCensusRecord> Records { get; } = [];

        /// <summary>Whether an item stopped the census.</summary>
        public bool Stopped { get; private set; }

        /// <summary>Opens one input, censuses its items in enumeration order and closes it.</summary>
        public async Task<MeshCensusInput> CensusInputAsync(int index, string path, MeshCensusInputKind kind,
            CancellationToken cancellationToken)
        {
            var source = Open(path, kind);
            await using (source.ConfigureAwait(false))
            {
                HashSet<string>? wanted = null;
                IAsyncEnumerable<ModelInputItem> items;
                switch (kind)
                {
                    case MeshCensusInputKind.Directory:
                        items = ModelInputExpansion.DirectoryAsync(source, path, cancellationToken: cancellationToken);
                        break;
                    case MeshCensusInputKind.Archive when options.All:
                        items = ModelInputExpansion.ContainerAsync(source, path, cancellationToken: cancellationToken);
                        break;
                    case MeshCensusInputKind.Archive:
                        var selected = new HashSet<string>(
                            options.Entries.Select(static entry => AssetPath.Normalize(entry.Replace('\\', '/'))),
                            source.PathComparer);
                        wanted = selected;
                        items = ModelInputExpansion.ContainerAsync(source, path,
                            candidate => selected.Contains(candidate.Reference.Path), explicitlyNamed: true,
                            cancellationToken: cancellationToken);
                        break;
                    default:
                        items = Single(BethesdaModelWorkflow.LooseFileItem(source, path), cancellationToken);
                        break;
                }

                await using var companions = BethesdaModelWorkflow.OpenTextureCompanions(path, options.DataRoots);
                var inner = companions is null ? null : new ModelCompanionResolver(companions.ResolveAsync);
                var resolver = skeleton is null ? inner : skeleton.Compose(inner);
                var operation = new MeshCensusOperation(registry, gate, appOptions, resolver, options.Platform, time);
                var found = new HashSet<string>(source.PathComparer);
                var count = 0;
                await foreach (var item in items.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    var record = Stopped
                        ? MeshCensusOperation.NotAttempted(item, index)
                        : await operation.ExecuteAsync(item, index, cancellationToken).ConfigureAwait(false);
                    Records.Add(record);
                    Stopped |= record.StopsCensus;
                    found.Add(item.Source.Reference.Path);
                    count++;
                }

                var missing = wanted is null
                    ? []
                    : options.Entries
                        .Where(entry => !found.Contains(AssetPath.Normalize(entry.Replace('\\', '/'))))
                        .ToList();
                return new MeshCensusInput(path, kind, count, missing);
            }
        }

        /// <summary>
        ///     Opens an input's source: the directory itself, the archive through the workflow's opener (the game-aware
        ///     session), or a loose file's folder through the workflow's loose-file opener.
        /// </summary>
        private static IAssetSource Open(string path, MeshCensusInputKind kind)
        {
            return kind switch
            {
                MeshCensusInputKind.Directory => new FolderAssetSource(path),
                MeshCensusInputKind.Archive => BethesdaModelWorkflow.OpenArchive(path),
                _ => BethesdaModelWorkflow.OpenLooseFolder(path)
            };
        }
    }
}
