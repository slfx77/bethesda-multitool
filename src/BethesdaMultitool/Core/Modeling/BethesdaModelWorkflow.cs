using System.Globalization;
using System.Runtime.ExceptionServices;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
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
///     <para>
///         Debug commands (plan section 5, "Debug commands"): <see cref="ValidateAsync" /> and
///         <see cref="FidelityAsync" /> go through the Shared inspection operation like <see cref="InfoAsync" />, and
///         <see cref="ReadDocumentAsync" /> is BMT's own read path (probe, cache, read and structural validation inside the
///         memory gate) shared by <c>mesh dump</c> and <see cref="PackageAsync" />, because the Shared read lifetime is
///         internal to Shared.
///     </para>
/// </remarks>
public static class BethesdaModelWorkflow
{
    /// <summary>The companion allowance per item: encoded textures and DDX relayout buffers (slice 6).</summary>
    public const long CompanionAllowanceBytes = 256L * 1024 * 1024;

    /// <summary>The writer and preparation workspace reserved per item on top of the source and companions.</summary>
    public const long WriterWorkspaceBytes = 512L * 1024 * 1024;

    /// <summary>The registered Blender writer format.</summary>
    private const string BlendFormat = "blend";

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

    /// <summary>
    ///     Captures the registered readers' and writers' static descriptions for <c>mesh formats</c>, without probing,
    ///     reading, preflighting or locating any tool.
    /// </summary>
    /// <param name="cancellationToken">Cancels between registrations.</param>
    /// <returns>The Shared catalog in registration order.</returns>
    /// <exception cref="InvalidDataException">A registration changed identity or the catalog exceeds its text budget.</exception>
    public static ModelFormatCatalog CreateFormatCatalog(CancellationToken cancellationToken = default)
    {
        return ModelFormatCatalog.Capture(CreateReaders(), CreateWriters(), cancellationToken);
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
    /// <param name="platform">
    ///     The console a big-endian NIF was shipped for (<c>x360</c> or <c>ps3</c>), or null when not established (the
    ///     reader then assumes X360 and says so).
    /// </param>
    /// <returns>The immutable option bag.</returns>
    public static IReadOnlyDictionary<string, string> CreateAppOptions(string? game, string? gameEvidence = null,
        string? platform = null)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(game) && !string.Equals(game, "auto", StringComparison.OrdinalIgnoreCase))
        {
            options[BethesdaModelRegistration.GameOption] = game;
            options[BethesdaModelRegistration.GameEvidenceOption] = gameEvidence ?? "--game " + game;
        }

        if (!string.IsNullOrWhiteSpace(platform))
        {
            options[BethesdaModelRegistration.PlatformOption] = platform;
        }

        return options;
    }

    /// <summary>The inspection request <c>mesh info</c> uses: every registered writer planned with its defaults.</summary>
    /// <param name="item">The planned input; its source stays owned by the caller.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <returns>A pixel-free inspection request.</returns>
    public static ModelInfoRequest CreateInspectionRequest(ModelInputItem item, string? game,
        ModelCompanionResolver? resolver = null, string? platform = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ModelInfoRequest(item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            appOptions: CreateAppOptions(game, platform: platform), companionResolver: resolver);
    }

    /// <summary>
    ///     The request <c>mesh validate</c> uses: the same pixel-free read and structural validation, with no writer
    ///     planned (AWE's pattern).
    /// </summary>
    /// <param name="item">The planned input; its source stays owned by the caller.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <returns>An inspection request with an empty writer list.</returns>
    /// <remarks>
    ///     Success validates the normalized document's structure, not that every source byte is supported (coverage says
    ///     that), that encoded pixels decode, or that a writer can preserve the model.
    /// </remarks>
    public static ModelInfoRequest CreateValidationRequest(ModelInputItem item, string? game,
        ModelCompanionResolver? resolver = null, string? platform = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ModelInfoRequest(item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            writers: Array.Empty<ModelConvertOptions>(), appOptions: CreateAppOptions(game, platform: platform),
            companionResolver: resolver);
    }

    /// <summary>
    ///     The request <c>mesh fidelity</c> uses: one writer, with its plan resolved through the writer's own preparation
    ///     (the read runs with the conversion purpose; no model is written and no tool is started).
    /// </summary>
    /// <param name="item">The planned input; its source stays owned by the caller.</param>
    /// <param name="options">The selected writer and scale.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <returns>A fidelity-resolving inspection request.</returns>
    public static ModelInfoRequest CreateFidelityRequest(ModelInputItem item, ModelConvertOptions options,
        string? game, ModelCompanionResolver? resolver = null, string? platform = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);
        return new ModelInfoRequest(item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            writers: [options], appOptions: CreateAppOptions(game, platform: platform), companionResolver: resolver,
            resolveFidelity: true);
    }

    /// <summary>Inspects one model: a loose file, or one entry of a Bethesda archive.</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and writer planning.</param>
    /// <returns>The Shared inspection result, with any unretired handles already retired.</returns>
    public static Task<ModelInfoResult> InfoAsync(string input, string? entry, string? game, string? platform,
        IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default)
    {
        return InspectAsync(input, entry, dataRoots, memory,
            (item, resolver) => CreateInspectionRequest(item, game, resolver, platform), cancellationToken);
    }

    /// <summary>Validates one model's normalized structure without planning any writer (<c>mesh validate</c>).</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and validation.</param>
    /// <returns>The Shared inspection result with no writer rows; its exit code is 0 or 1 (130 on cancellation).</returns>
    public static Task<ModelInfoResult> ValidateAsync(string input, string? entry, string? game, string? platform,
        IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default)
    {
        return InspectAsync(input, entry, dataRoots, memory,
            (item, resolver) => CreateValidationRequest(item, game, resolver, platform), cancellationToken);
    }

    /// <summary>Resolves one writer's complete fidelity without writing a model (<c>mesh fidelity</c>).</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="format">The registered writer: <c>glb</c> or <c>blend</c>.</param>
    /// <param name="scale">The finite positive multiplier applied after conversion to meters.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading, preparation and resolution.</param>
    /// <returns>The Shared inspection result carrying the one writer's resolved report.</returns>
    public static Task<ModelInfoResult> FidelityAsync(string input, string? entry, string format, double scale,
        string? game, string? platform, IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default)
    {
        var options = new ModelConvertOptions(format, scale);
        return InspectAsync(input, entry, dataRoots, memory,
            (item, resolver) => CreateFidelityRequest(item, options, game, resolver, platform), cancellationToken);
    }

    /// <summary>
    ///     Reads one model through BMT's own read path, for <c>mesh dump</c> and <c>mesh package</c>: probe through the
    ///     registry, then, inside the memory gate, a fresh cache, the opened input, <see cref="ModelReadContext" />, the
    ///     reader's Read and <see cref="SceneValidation.ValidateStructure" />.
    /// </summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="nativeDetail">The native-state retention requested from the reader.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission and reading.</param>
    /// <returns>The read, owning every handle until it is disposed.</returns>
    /// <exception cref="InvalidDataException">
    ///     No reader or several readers recognized the input, or the read or validation failed.
    /// </exception>
    /// <exception cref="NotSupportedException">The input is recognized but outside the reader's scope.</exception>
    /// <exception cref="IOException">Memory admission timed out or the watchdog stopped the read.</exception>
    /// <remarks>
    ///     The read uses <see cref="ModelReadPurpose.Conversion" />, so the document is exactly what a writer receives.
    ///     On any failure the input stream, the cache, the companion source and the input's source are retired, in that
    ///     order, before the failure propagates. A failure the read raised as IO, access, argument, not-supported or
    ///     invalid data keeps its type; any other is reported as <see cref="InvalidDataException" />.
    /// </remarks>
    public static async Task<BethesdaModelRead> ReadDocumentAsync(string input, string? entry, string? game,
        string? platform, IReadOnlyList<string>? dataRoots = null,
        ModelNativeDetail nativeDetail = ModelNativeDetail.Metadata, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(nativeDetail))
        {
            throw new ArgumentOutOfRangeException(nameof(nativeDetail));
        }

        var opened = await OpenSingleAsync(input, entry, cancellationToken).ConfigureAwait(false);
        var handles = new ReadHandles();
        BethesdaTextureCompanions? companions = null;
        try
        {
            companions = OpenTextureCompanions(input, dataRoots);
            var item = opened.Item;
            var candidate = await ModelSourceCandidate.CreateAsync(item.Source, cancellationToken).ConfigureAwait(false);
            var match = SelectReader(CreateReaders().Probe(candidate, cancellationToken), item);
            var reader = match.Registration.Reader;
            var resolver = companions is null ? null : new ModelCompanionResolver(companions.ResolveAsync);
            var appOptions = CreateAppOptions(game, platform: platform);
            var run = await (memory ?? ModelProcessMemoryObserver.CreateGate()).RunAsync(EstimateMemory(item),
                token => ReadGatedAsync(item.Source, reader, handles, nativeDetail, appOptions, resolver, token),
                cancellationToken).ConfigureAwait(false);
            var read = Completed(run, cancellationToken);
            return new BethesdaModelRead(item, read, match.Result.Evidence?.Description, handles.Input!,
                handles.Cache!, companions, opened.Source);
        }
        catch
        {
            try
            {
                await BethesdaModelRead.RetireAsync(handles.Input, handles.Cache, companions, opened.Source)
                    .ConfigureAwait(false);
            }
            catch (Exception retirement) when (retirement is not (OutOfMemoryException or StackOverflowException
                                                   or AccessViolationException))
            {
                // The read's own failure is the one reported; a handle that also failed to close cannot change it.
            }

            throw;
        }
    }

    /// <summary>
    ///     Writes the Blender package (<c>package.zip</c> v2 or v3: manifest, streams, images) for one model without
    ///     running Blender (<c>mesh package</c>): <see cref="ReadDocumentAsync" />, then the registry's Blender preflight
    ///     and plan, then <see cref="ModelBlendWriter.WritePackageAsync" />.
    /// </summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="output">The zip to publish.</param>
    /// <param name="scale">The finite positive multiplier applied after conversion to meters.</param>
    /// <param name="overwrite">Whether an existing zip may be replaced.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="toolSettings">The external tool settings preflight reads; null uses the default store.</param>
    /// <param name="cancellationToken">Cancels reading, planning and packaging.</param>
    /// <returns>The published package.</returns>
    /// <exception cref="IOException">
    ///     The output exists and <paramref name="overwrite" /> is false (checked before reading, and again when
    ///     publishing), or the output names a directory.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The Blender preflight rejected an explicit or saved selection, or an installed Blender whose version is unknown
    ///     or below 5.0 (the only way a missing executable is not simply planned around).
    /// </exception>
    /// <remarks>
    ///     A missing Blender does not block packaging: preflight returns an environment without an executable, planning is
    ///     pure, and the static package entry point neither locates nor runs Blender. The package is staged beside the
    ///     output under a unique hidden name and moved into place, so a failed write never leaves a partial output, and
    ///     the staging file is removed on every outcome.
    /// </remarks>
    public static async Task<BethesdaModelPackage> PackageAsync(string input, string? entry, string output,
        double scale, bool overwrite, string? game, string? platform, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, ExternalToolSettings? toolSettings = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        var destination = Path.GetFullPath(output);
        if (Directory.Exists(destination))
        {
            throw new IOException($"The package path '{destination}' is a directory.");
        }

        if (!overwrite && File.Exists(destination))
        {
            throw new IOException($"The package '{destination}' already exists; pass --overwrite to replace it.");
        }

        var folder = Path.GetDirectoryName(destination)
                     ?? throw new ArgumentException("The package path has no directory.", nameof(output));
        var options = new ModelConvertOptions(BlendFormat, scale);
        await using var read = await ReadDocumentAsync(input, entry, game, platform, dataRoots,
            ModelNativeDetail.Metadata, memory, cancellationToken).ConfigureAwait(false);
        var writers = CreateWriters(toolSettings);
        var environment = await writers.PreflightAsync(options, cancellationToken).ConfigureAwait(false);
        var plan = writers.Plan(read.Document, environment, options, cancellationToken);
        Directory.CreateDirectory(folder);
        var staging = Path.Combine(folder,
            "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".partial");
        try
        {
            await ModelBlendWriter.WritePackageAsync(plan, staging, cancellationToken).ConfigureAwait(false);
            File.Move(staging, destination, overwrite);
        }
        catch (IOException) when (!overwrite && File.Exists(destination))
        {
            throw new IOException($"The package '{destination}' already exists; pass --overwrite to replace it.");
        }
        finally
        {
            DeleteStaging(staging);
        }

        return new BethesdaModelPackage(destination, new FileInfo(destination).Length, plan.Fidelity,
            environment.ExecutablePath is not null);
    }

    /// <summary>Converts a model file, a directory of models, or archive entries through the Shared operation.</summary>
    /// <param name="input">A model file, a directory, or a Bethesda archive.</param>
    /// <param name="entry">For an archive, one entry path; null converts every recognized entry.</param>
    /// <param name="output">A destination directory, or an exact file name for a single input.</param>
    /// <param name="options">The Shared writer, scale and overwrite options.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels planning, reading, writing and external execution.</param>
    /// <returns>The Shared per-item results; returned handles are retired before the sources close.</returns>
    public static async Task<ModelConvertResult> ConvertAsync(string input, string? entry, string output,
        ModelConvertOptions options, string? game, string? platform, IReadOnlyList<string>? dataRoots = null,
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
                _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
                appOptions: CreateAppOptions(game, platform: platform), companionResolver: resolver);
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

    /// <summary>
    ///     Runs one Shared inspection of a single explicitly named model: opens it and its companion source, builds the
    ///     request, executes it and retires the returned handles before the sources close.
    /// </summary>
    private static async Task<ModelInfoResult> InspectAsync(string input, string? entry,
        IReadOnlyList<string>? dataRoots, ModelMemoryGate? memory,
        Func<ModelInputItem, ModelCompanionResolver?, ModelInfoRequest> createRequest,
        CancellationToken cancellationToken)
    {
        await using var opened = await OpenSingleAsync(input, entry, cancellationToken).ConfigureAwait(false);
        await using var companions = OpenTextureCompanions(input, dataRoots);
        var resolver = companions is null ? null : new ModelCompanionResolver(companions.ResolveAsync);
        var request = createRequest(opened.Item, resolver);
        var result = await new ModelInfoOperation(CreateReaders(), CreateWriters(), memory ?? ModelProcessMemoryObserver.CreateGate())
            .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        await RetireAsync(result.UnretiredInput, result.UnretiredCache).ConfigureAwait(false);
        return result;
    }

    /// <summary>Selects the one supported reader or explains why there is none.</summary>
    private static ModelSourceMatch SelectReader(ModelSourceSelection selection, ModelInputItem item)
    {
        var path = item.Source.Reference.Path;
        switch (selection.Kind)
        {
            case ModelSourceSelectionKind.Supported:
                return selection.Matches[0];
            case ModelSourceSelectionKind.NotAModel:
                throw new InvalidDataException($"No registered model reader recognized '{path}'.");
            case ModelSourceSelectionKind.Ambiguous:
                throw new InvalidDataException($"Several model readers recognized '{path}': " +
                                               string.Join(", ", selection.Matches.Select(match => match.FormatId)) +
                                               ".");
            default:
                var unsupported = selection.Matches[0];
                throw new NotSupportedException(
                    $"'{path}' is recognized as {unsupported.FormatId} but not supported: " +
                    (unsupported.Result.Reason ?? "the reader gave no reason."));
        }
    }

    /// <summary>
    ///     The gated part of <see cref="ReadDocumentAsync" />, in the Shared read lifetime's order: a fresh cache, the
    ///     opened input, the context, the read, the coverage identity check and structural validation. Every handle is
    ///     recorded as soon as it exists, so the caller retires it on any outcome.
    /// </summary>
    private static async Task<ModelReadResult> ReadGatedAsync(ModelSourceItem item, IModelSourceReader reader,
        ReadHandles handles, ModelNativeDetail nativeDetail, IReadOnlyDictionary<string, string> appOptions,
        ModelCompanionResolver? resolver, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cache = BethesdaModelRegistration.CreateCache();
        handles.Cache = cache;
        var input = await item.OpenReadAsync(cancellationToken).ConfigureAwait(false);
        handles.Input = input;
        var context = new ModelReadContext(item, input, cache, nativeDetail, appOptions, resolver,
            ModelReadPurpose.Conversion);
        var read = reader.Read(item, context, cancellationToken)
                   ?? throw new InvalidDataException("The model reader returned no document.");
        cancellationToken.ThrowIfCancellationRequested();
        if (!read.Coverage.Source.Equals(item.Reference))
        {
            throw new InvalidDataException("The model reader substituted the source coverage occurrence.");
        }

        SceneValidation.ValidateStructure(read.Document, cancellationToken);
        return read;
    }

    /// <summary>Maps the memory gate's accounting to the read's result or to the failure the shell reports.</summary>
    private static ModelReadResult Completed(ModelMemoryRunResult<ModelReadResult> run,
        CancellationToken cancellationToken)
    {
        if (run.Canceled)
        {
            throw new OperationCanceledException("The model read was canceled.", cancellationToken);
        }

        if (run.MemoryPressure)
        {
            throw new IOException(run.Admitted
                ? "The memory watchdog stopped the model read: available physical memory fell below the reserve."
                : string.Create(CultureInfo.InvariantCulture,
                    $"Memory admission timed out before the model read: {run.Usage.Estimate.RequiredAvailableBytes} " +
                    $"bytes of available physical memory are required."));
        }

        if (run.Failure is { } failure)
        {
            if (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                or InvalidDataException)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }

            throw new InvalidDataException(failure.Message, failure);
        }

        return run.Result ?? throw new InvalidDataException("The model read produced no document.");
    }

    /// <summary>Removes a package staging file; a leftover is harmless and never replaces the write's own outcome.</summary>
    private static void DeleteStaging(string staging)
    {
        try
        {
            if (File.Exists(staging))
            {
                File.Delete(staging);
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // The package outcome stands; a staging file that cannot be removed now is removed by the next cleanup.
        }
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

    /// <summary>
    ///     The handles the gated read opens, recorded as they appear so that the caller can retire them after the gate
    ///     returns, on success (through <see cref="BethesdaModelRead" />) or failure.
    /// </summary>
    private sealed class ReadHandles
    {
        /// <summary>The per-item cache, once created.</summary>
        public IModelReadCacheScope? Cache { get; set; }

        /// <summary>The opened input stream, once opened.</summary>
        public Stream? Input { get; set; }
    }
}
