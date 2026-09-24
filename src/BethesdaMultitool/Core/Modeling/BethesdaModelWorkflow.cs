using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Models;
using Slfx77.Multitool.Media.Processing.Models;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     Composes BMT's model readers with the Shared inspection and conversion operations, the GLB and Blender writers
///     and process memory admission (design section 3; plan section 5). It owns every input source it opens until the
///     operation and any returned unretired handles are finished, and never routes through a legacy exporter.
/// </summary>
/// <remarks>
///     <para>
///         Inputs: a loose model file (its folder is the source), a directory of loose files (conversion only), or a
///         Bethesda archive (<c>.bsa</c>/<c>.ba2</c>) with an entry path; an archive without an entry converts every
///         model entry the readers recognize.
///     </para>
///     <para>
///         Texture companions (plan section 4, "Resolution"): the given data roots, else a Data root inferred by walking
///         up from the input to a folder holding <c>textures</c> (an archive input uses the archive's own folder), are
///         mounted as <see cref="BethesdaTextureCompanions" /> (loose files over archives) and handed to the operation as
///         its companion resolver. Without a data root the Shared default resolver applies (basenames within the input's
///         own source). The workflow owns that source and disposes it after the operation and every returned handle.
///     </para>
/// </remarks>
public static class BethesdaModelWorkflow
{
    /// <summary>The companion allowance per item: encoded textures and DDX relayout buffers (slice 6).</summary>
    public const long CompanionAllowanceBytes = 256L * 1024 * 1024;

    /// <summary>The writer and preparation workspace reserved per item on top of the source and companions.</summary>
    public const long WriterWorkspaceBytes = 512L * 1024 * 1024;

    /// <summary>Creates the registry of BMT model readers.</summary>
    public static ModelSourceRegistry CreateReaders()
    {
        return BethesdaModelRegistration.CreateReaders();
    }

    /// <summary>Registers the Shared GLB and Blender writers; Blender is located through the machine tool settings.</summary>
    /// <param name="settings">The machine-level external tool settings, or null for the default store.</param>
    /// <returns>The writer registry used by both inspection and conversion.</returns>
    public static ModelWriterRegistry CreateWriters(ExternalToolSettings? settings = null)
    {
        return new ModelWriterRegistry([new ModelGlbWriter(), new ModelBlendWriter(settings)]);
    }

    /// <summary>Estimates one item's memory: its source length, the companion allowance and writer workspace.</summary>
    /// <param name="item">The planned input.</param>
    /// <returns>The estimate the Shared memory gate admits against.</returns>
    public static ModelMemoryEstimate EstimateMemory(ModelInputItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ModelMemoryEstimate(item.Source.Entry.Length ?? NifModelReader.MaximumSourceBytes,
            CompanionAllowanceBytes + WriterWorkspaceBytes,
            "Source length (256 MiB NIF bound when unknown), 256 MiB for encoded texture companions and DDX relayout, " +
            "and 512 MiB of writer and image preparation workspace.");
    }

    /// <summary>Builds the app options the BMT readers interpret.</summary>
    /// <param name="game">A game name (<c>fnv</c>, <c>fo3</c>, ...), <c>auto</c>, or null.</param>
    /// <param name="gameEvidence">How the game was established, quoted in the unit evidence.</param>
    /// <returns>The immutable option bag.</returns>
    public static IReadOnlyDictionary<string, string> CreateAppOptions(string? game, string? gameEvidence = null)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(game) && !string.Equals(game, "auto", StringComparison.OrdinalIgnoreCase))
        {
            options[BethesdaModelRegistration.GameOption] = game;
            options[BethesdaModelRegistration.GameEvidenceOption] = gameEvidence ?? "--game " + game;
        }

        return options;
    }

    /// <summary>Inspects one model: a loose file, or one entry of a Bethesda archive.</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and writer planning.</param>
    /// <returns>The Shared inspection result, with any unretired handles already retired.</returns>
    public static async Task<ModelInfoResult> InfoAsync(string input, string? entry, string? game,
        IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default)
    {
        await using var opened = await OpenSingleAsync(input, entry, cancellationToken).ConfigureAwait(false);
        await using var companions = OpenTextureCompanions(input, dataRoots);
        var resolver = companions is null ? null : new ModelCompanionResolver(companions.ResolveAsync);
        var request = new ModelInfoRequest(opened.Item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            appOptions: CreateAppOptions(game), companionResolver: resolver);
        var result = await new ModelInfoOperation(CreateReaders(), CreateWriters(), memory ?? ModelProcessMemoryObserver.CreateGate())
            .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        await RetireAsync(result.UnretiredInput, result.UnretiredCache).ConfigureAwait(false);
        return result;
    }

    /// <summary>Converts a model file, a directory of models, or archive entries through the Shared operation.</summary>
    /// <param name="input">A model file, a directory, or a Bethesda archive.</param>
    /// <param name="entry">For an archive, one entry path; null converts every recognized entry.</param>
    /// <param name="output">A destination directory, or an exact file name for a single input.</param>
    /// <param name="options">The Shared writer, scale and overwrite options.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels planning, reading, writing and external execution.</param>
    /// <returns>The Shared per-item results; returned handles are retired before the sources close.</returns>
    public static async Task<ModelConvertResult> ConvertAsync(string input, string? entry, string output,
        ModelConvertOptions options, string? game, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentNullException.ThrowIfNull(options);
        var full = Path.GetFullPath(input);
        IAssetSource source;
        IAsyncEnumerable<ModelInputItem> inputs;
        if (Directory.Exists(full))
        {
            if (entry is not null)
            {
                throw new ArgumentException("--entry applies to archive inputs only.", nameof(entry));
            }

            source = new FolderAssetSource(full);
            inputs = ModelInputExpansion.DirectoryAsync(source, full, cancellationToken: cancellationToken);
        }
        else if (IsArchive(full))
        {
            source = OpenArchive(full);
            var wanted = entry is null ? null : AssetPath.Normalize(entry.Replace('\\', '/'));
            inputs = ModelInputExpansion.ContainerAsync(source, full,
                wanted is null ? null : candidate => source.PathComparer.Equals(candidate.Reference.Path, wanted),
                explicitlyNamed: wanted is not null, cancellationToken: cancellationToken);
        }
        else
        {
            var opened = await OpenSingleAsync(full, entry, cancellationToken).ConfigureAwait(false);
            source = opened.Source;
            inputs = Single(opened.Item);
        }

        await using (source.ConfigureAwait(false))
        {
            await using var companions = OpenTextureCompanions(full, dataRoots);
            var resolver = companions is null ? null : new ModelCompanionResolver(companions.ResolveAsync);
            var request = new ModelConvertRequest(
                await ModelInputExpansion.CreateRequestAsync(inputs, output, options, cancellationToken: cancellationToken)
                    .ConfigureAwait(false),
                _ => BethesdaModelRegistration.CreateCache(), EstimateMemory, appOptions: CreateAppOptions(game),
                companionResolver: resolver);
            var writers = CreateWriters();
            var result = await new ModelConvertOperation(new ModelOutputPlanner(CreateReaders(), writers), writers,
                memory ?? ModelProcessMemoryObserver.CreateGate()).ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
            await RetireReturnedResourcesAsync(result).ConfigureAwait(false);
            return result;
        }
    }

    /// <summary>Retires every input stream and cache a conversion returned unretired, keeping the first failures.</summary>
    /// <param name="result">The conversion result.</param>
    /// <returns>Completion after every returned resource got a retirement attempt.</returns>
    /// <exception cref="AggregateException">A retirement failed.</exception>
    public static async ValueTask RetireReturnedResourcesAsync(ModelConvertResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<Exception>? failures = null;
        foreach (var item in result.Items)
        {
            try
            {
                await RetireAsync(item.UnretiredInput, item.UnretiredCache).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                (failures ??= []).Add(failure);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException("Model input retirement failed.", failures);
        }
    }

    /// <summary>
    ///     Opens the texture companion source for an input: the explicit data roots, else the inferred one (an archive's own
    ///     folder, or the nearest ancestor of a loose input holding a <c>textures</c> folder), else none.
    /// </summary>
    /// <param name="input">The model file, directory or archive.</param>
    /// <param name="dataRoots">Explicit data roots, or null or empty to infer.</param>
    /// <returns>The companion source the caller owns and disposes, or null when no data root applies.</returns>
    /// <exception cref="DirectoryNotFoundException">An explicit data root does not exist.</exception>
    public static BethesdaTextureCompanions? OpenTextureCompanions(string input, IReadOnlyList<string>? dataRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        if (dataRoots is { Count: > 0 })
        {
            return BethesdaTextureCompanions.OpenDataRoots(dataRoots);
        }

        var full = Path.GetFullPath(input);
        if (IsArchive(full) && File.Exists(full))
        {
            return Path.GetDirectoryName(full) is { Length: > 0 } folder
                ? BethesdaTextureCompanions.OpenDataRoots([folder])
                : null;
        }

        return BethesdaTextureCompanions.TryInferDataRoot(full, out var root)
            ? BethesdaTextureCompanions.OpenDataRoots([root])
            : null;
    }

    /// <summary>Whether a path names a Bethesda archive by extension (the archive itself is opened by content).</summary>
    /// <param name="path">A file path.</param>
    /// <returns>True for <c>.bsa</c> and <c>.ba2</c>.</returns>
    public static bool IsArchive(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".bsa", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".ba2", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Opens one explicitly named model: a loose file in its folder, or one archive entry.</summary>
    private static async Task<OpenedModel> OpenSingleAsync(string input, string? entry, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        var full = Path.GetFullPath(input);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException("The model input must be an existing file.", full);
        }

        if (!IsArchive(full))
        {
            if (entry is not null)
            {
                throw new ArgumentException("--entry applies to archive inputs only.", nameof(entry));
            }

            var folder = new FolderAssetSource(Path.GetDirectoryName(full)!);
            var reference = new AssetReference(folder.Id, Path.GetFileName(full));
            var item = ModelInputItem.File(new ModelSourceItem(folder,
                new AssetEntry(reference, new FileInfo(full).Length, Provenance: full)), full);
            return new OpenedModel(folder, item);
        }

        if (string.IsNullOrWhiteSpace(entry))
        {
            throw new ArgumentException("An archive input needs --entry naming the model inside it.", nameof(entry));
        }

        var archive = OpenArchive(full);
        try
        {
            var wanted = AssetPath.Normalize(entry.Replace('\\', '/'));
            var directory = wanted.Contains('/', StringComparison.Ordinal) ? wanted[..wanted.LastIndexOf('/')] : null;
            await foreach (var candidate in archive.EnumerateAsync(directory, cancellationToken).ConfigureAwait(false))
            {
                if (archive.PathComparer.Equals(candidate.Reference.Path, wanted))
                {
                    var item = ModelInputItem.ContainerEntry(new ModelSourceItem(archive, candidate), full,
                        candidate.Reference.Path, explicitlyNamed: true);
                    return new OpenedModel(archive, item);
                }
            }

            throw new FileNotFoundException($"The archive has no entry '{entry}'.", full);
        }
        catch
        {
            await archive.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Opens an archive as a leased asset source, preferring the game-aware archive session.</summary>
    private static BethesdaBrowseSource OpenArchive(string archivePath)
    {
        var session = AssetBrowseSession.TryOpenGameArchive(archivePath) ?? AssetBrowseSession.OpenArchive(archivePath);
        return new BethesdaBrowseSource(session);
    }

    /// <summary>Yields one already planned item.</summary>
    private static async IAsyncEnumerable<ModelInputItem> Single(ModelInputItem item)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return item;
    }

    /// <summary>Retires a returned input stream and cache.</summary>
    private static async ValueTask RetireAsync(Stream? input, IModelReadCacheScope? cache)
    {
        try
        {
            if (input is not null)
            {
                await input.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            if (cache is not null)
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>An opened source and the one item planned from it; disposing it releases the source.</summary>
    private sealed record OpenedModel(IAssetSource Source, ModelInputItem Item) : IAsyncDisposable
    {
        /// <summary>Releases the source.</summary>
        public ValueTask DisposeAsync()
        {
            return Source.DisposeAsync();
        }
    }
}
